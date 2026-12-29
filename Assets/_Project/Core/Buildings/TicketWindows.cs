using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>How a guest was admitted (Step 7.5).</summary>
    public enum AdmissionKind
    {
        /// <summary>Bought a day ticket at a window.</summary>
        DayTicket,

        /// <summary>Season pass scanned at a window: admitted without a sale.</summary>
        SeasonPass,
    }

    /// <summary>One guest's admission for the day (Step 7.5): who, how, what it paid, when and at which window.</summary>
    public sealed class AdmissionRecord
    {
        internal AdmissionRecord(int number, int guestId, AdmissionKind kind, long dollars, double seconds, FacilitySite window)
        {
            Number = number;
            GuestId = guestId;
            Kind = kind;
            Dollars = dollars;
            Seconds = seconds;
            Window = window;
        }

        /// <summary>From 1, in the order guests were admitted.</summary>
        public int Number { get; }

        public int GuestId { get; }
        public AdmissionKind Kind { get; }

        /// <summary>What it paid: the ticket price, 0 for a pass.</summary>
        public long Dollars { get; }

        /// <summary>When (simulation seconds after opening).</summary>
        public double Seconds { get; }

        /// <summary>The ticket window's building.</summary>
        public FacilitySite Window { get; }

        /// <summary>A paid visit: a day ticket sold (it stays paid if the guest leaves early; nothing is refunded).</summary>
        public bool Paid => Kind == AdmissionKind.DayTicket;

        /// <summary>"#12 guest 31 day ticket $75 at Base Lodge" or "#13 guest 7 season pass at Ticket office 2".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "#{0} guest {1} {2} at {3}", Number, GuestId,
            Kind == AdmissionKind.DayTicket ? "day ticket $" + Dollars.ToString(CultureInfo.InvariantCulture) : "season pass", Window.Name);

        public override string ToString() => Describe();
    }

    /// <summary>
    /// One place that sells tickets (Step 7.8, D81): the base lodge's staffed window(s), or a ticket office whose automated
    /// machines sell (one administrator looks after them). Its line is a <see cref="ServiceQueue"/>: one server per window or
    /// machine, <see cref="FacilityOperationsSettings.TicketSeconds"/> per sale, so the machine count sets the throughput.
    /// </summary>
    public sealed partial class TicketPoint
    {
        internal readonly Dictionary<int, long> Prices = new Dictionary<int, long>();

        internal TicketPoint(FacilitySite site, int servers, FacilityOperationsSettings ops)
        {
            Site = site;
            _servers = servers;
            Queue = new ServiceQueue(servers, ops.TicketSeconds, ops.TicketMaxWaitSeconds);
        }

        public FacilitySite Site { get; }
        public string Name => Site.Name;
        public ServiceQueue Queue { get; }

        int _servers;

        /// <summary>A larger building (Step 8.7): the new windows or machines sell at once, sales under way and the line go on.</summary>
        internal void Enlarge(int servers)
        {
            if (servers <= _servers) return;
            Queue.Servers += servers - _servers;
            _servers = servers;
        }

        /// <summary>A ticket office's machines (or the lodge's windows): the servers of its line, by the building's size.</summary>
        public int Machines => Queue.Servers;

        public bool IsOffice => Site.Kind == FacilityKind.TicketOffice;

        /// <summary>Whether its building still stands (a removed one finishes the sales it started, then goes).</summary>
        public bool IsOpen { get; internal set; } = true;

        /// <summary>"4 machines · 2 serving · 3 waiting · next wait 1 min · 34 served · avg wait 38 s".</summary>
        public string Describe(double now) => Queue.Describe(now, IsOffice ? (Machines == 1 ? "machine" : "machines") : (Machines == 1 ? "window" : "windows"));
    }

    /// <summary>
    /// The resort's ticket windows (Step 7.5, D78): one in the base lodge and one in each ticket office, kept in step with the
    /// plan. Every admitted guest gets exactly one admission record for its visit, at the window that has admitted the fewest
    /// so far (the lodge first on a tie): a day guest buys its ticket there (paid once, never refunded), a passholder has its
    /// pass scanned without a sale. Service is immediate; lines and staff at the windows come with Step 7.8.
    /// </summary>
    public sealed partial class TicketWindows
    {
        readonly List<FacilitySite> _windows = new List<FacilitySite>();
        readonly List<AdmissionRecord> _records = new List<AdmissionRecord>();
        readonly Dictionary<int, AdmissionRecord> _byGuest = new Dictionary<int, AdmissionRecord>();
        readonly Dictionary<int, int> _admittedAt = new Dictionary<int, int>();
        readonly List<TicketPoint> _points = new List<TicketPoint>();
        readonly List<(int guest, double joined, double patience, long price)> _displaced = new List<(int guest, double joined, double patience, long price)>();
        FacilityPlan _plan;
        int _planVersion = -1;

        public TicketWindows(FacilityOperationsSettings ops = null)
        {
            Operations = ops ?? new FacilityOperationsSettings();
            Operations.Validate();
        }

        public FacilityOperationsSettings Operations { get; }

        /// <summary>Every ticket point with a line (Step 7.8): open ones in plan order, then removed ones still finishing a sale.</summary>
        public IReadOnlyList<TicketPoint> Points => _points;

        public TicketPoint PointOf(int siteId)
        {
            foreach (var p in _points)
                if (p.Site.Id == siteId)
                    return p;
            return null;
        }

        /// <summary>Guests waiting in every ticket line.</summary>
        public int Waiting
        {
            get
            {
                int n = 0;
                foreach (var p in _points) n += p.Queue.Waiting;
                return n;
            }
        }

        /// <summary>Guests who left a ticket line without being served today.</summary>
        public int GaveUp { get; private set; }

        /// <summary>Windows and machines there were when the last of them gave up: with more by now, that line has been dealt with.</summary>
        public int ServersWhenGivenUp { get; private set; }

        /// <summary>The ticket point the guest is in line at or being served by, or null.</summary>
        public TicketPoint InLineAt(int guestId)
        {
            foreach (var p in _points)
                if (p.Queue.Contains(guestId))
                    return p;
            return null;
        }

        /// <summary>Buildings with a ticket window, in plan order.</summary>
        public IReadOnlyList<FacilitySite> Windows => _windows;

        /// <summary>Every admission today, in order.</summary>
        public IReadOnlyList<AdmissionRecord> Records => _records;

        /// <summary>Day tickets sold today (paid visits).</summary>
        public int PaidVisits { get; private set; }

        /// <summary>Season passes scanned today.</summary>
        public int PassesScanned { get; private set; }

        /// <summary>Ticket sales today, whole dollars.</summary>
        public long TicketRevenue { get; private set; }

        /// <summary>Whether <paramref name="spec"/> has a ticket window (the lodge and ticket offices).</summary>
        public static bool SellsTickets(FacilitySpec spec) => spec.Kind == FacilityKind.Lodge || spec.Kind == FacilityKind.TicketOffice;

        /// <summary>The guest's admission today, or null.</summary>
        public AdmissionRecord Of(int guestId) => _byGuest.TryGetValue(guestId, out var r) ? r : null;

        /// <summary>Admissions at the window of building <paramref name="siteId"/> today.</summary>
        public int AdmittedAt(int siteId) => _admittedAt.TryGetValue(siteId, out int n) ? n : 0;

        /// <summary>Keeps one window per lodge and ticket office in the plan; records stay (a demolished window's sales were made).</summary>
        public void Sync(FacilityPlan plan)
        {
            if (ReferenceEquals(plan, _plan) && plan != null && plan.Version == _planVersion) return;
            _plan = plan;
            _planVersion = plan != null ? plan.Version : -1;
            _windows.Clear();
            if (plan != null)
                foreach (var site in plan.Sites)
                    if (site.IsOpen && SellsTickets(site.Spec))
                        _windows.Add(site);

            var open = new List<TicketPoint>();
            foreach (var site in _windows)
            {
                int servers = (site.Kind == FacilityKind.Lodge ? Operations.LodgeTicketWindows : Operations.DefaultTicketMachines) + site.Added.TicketServers;
                var point = _points.Find(p => ReferenceEquals(p.Site, site)) ?? new TicketPoint(site, servers, Operations);
                point.Enlarge(servers);
                point.IsOpen = true;
                open.Add(point);
            }

            var closing = new List<TicketPoint>();
            foreach (var p in _points)
            {
                if (open.Contains(p)) continue;
                p.IsOpen = false;
                foreach (var w in p.Queue.TakeLine()) _displaced.Add((w.guest, w.joined, w.patience, p.Prices.TryGetValue(w.guest, out long d) ? d : 0));
                if (p.Queue.InService > 0) closing.Add(p);
            }

            _points.Clear();
            _points.AddRange(open);
            _points.AddRange(closing);
        }

        /// <summary>
        /// A day guest joins the ticket line with the shortest expected wait (Step 7.8; plan order on a tie) to buy a ticket for
        /// <paramref name="dollars"/>, paid when the sale completes. Returns the point, or null without an open one. A guest
        /// already admitted or in a line is refused.
        /// </summary>
        public TicketPoint Join(int guestId, double now, long dollars, double patienceSeconds = double.NaN)
        {
            if (_byGuest.ContainsKey(guestId)) throw new InvalidOperationException("Guest " + guestId + " was already admitted today.");
            if (InLineAt(guestId) != null) throw new InvalidOperationException("Guest " + guestId + " is already in a ticket line.");
            TicketPoint best = null;
            double bestWait = double.PositiveInfinity;
            foreach (var p in _points)
            {
                if (!p.IsOpen) continue;
                double wait = p.Queue.EstimatedWait(now);
                if (best == null || wait < bestWait)
                {
                    best = p;
                    bestWait = wait;
                }
            }

            if (best == null) return null;
            best.Queue.Join(guestId, now, patienceSeconds);
            best.Prices[guestId] = dollars;
            return best;
        }

        /// <summary>
        /// Runs every ticket line to <paramref name="now"/> (Step 7.8): a completed sale makes the guest's admission record and is
        /// paid into <paramref name="funds"/>; a guest who waited the longest leaves unpaid; guests of a removed point move to the
        /// line with the shortest wait (keeping their place in time), or leave when there is none. Events in time order.
        /// </summary>
        public List<PointEvent> Advance(double now, Funds funds)
        {
            var events = new List<PointEvent>();
            if (_displaced.Count > 0)
            {
                foreach (var d in _displaced)
                {
                    var to = Join(d.guest, d.joined, d.price, d.patience);
                    if (to == null) events.Add(new PointEvent(PointEventKind.Closed, d.guest, null, now, Math.Max(0.0, now - d.joined)));
                }

                _displaced.Clear();
            }

            foreach (var p in new List<TicketPoint>(_points))
            {
                foreach (var e in p.Queue.Advance(now))
                {
                    if (e.Kind == ServiceEventKind.Completed)
                    {
                        long price = p.Prices.TryGetValue(e.GuestId, out long d) ? d : 0;
                        p.Prices.Remove(e.GuestId);
                        var record = Record(e.GuestId, AdmissionKind.DayTicket, price, e.Seconds, p.Site, funds);
                        events.Add(new PointEvent(PointEventKind.Served, e.GuestId, p.Site, e.Seconds, e.WaitedSeconds, record.Dollars));
                    }
                    else if (e.Kind == ServiceEventKind.Abandoned)
                    {
                        p.Prices.Remove(e.GuestId);
                        GaveUp++;
                        ServersWhenGivenUp = 0;
                        foreach (var open in _points)
                            if (open.IsOpen) ServersWhenGivenUp += open.Machines;
                        events.Add(new PointEvent(PointEventKind.Abandoned, e.GuestId, p.Site, e.Seconds, e.WaitedSeconds));
                    }
                }

                if (!p.IsOpen && p.Queue.InService == 0 && p.Queue.Waiting == 0) _points.Remove(p);
            }

            events.Sort((a, b) => a.Seconds != b.Seconds ? a.Seconds.CompareTo(b.Seconds) : a.GuestId.CompareTo(b.GuestId));
            return events;
        }

        /// <summary>
        /// Admits a guest (Step 7.5): one record per visit at the least busy window; a day ticket sells for
        /// <paramref name="ticketDollars"/> (received into <paramref name="funds"/>), a pass is scanned for free. Returns the
        /// record, or null when there is no ticket window. A second admission of the same guest is refused.
        /// </summary>
        public AdmissionRecord Admit(int guestId, AdmissionKind kind, long ticketDollars, double seconds, Funds funds)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            if (ticketDollars < 0) throw new ArgumentOutOfRangeException(nameof(ticketDollars), ticketDollars, "A price cannot be negative.");
            if (_byGuest.ContainsKey(guestId)) throw new InvalidOperationException("Guest " + guestId + " was already admitted today (" + _byGuest[guestId].Describe() + ").");
            if (_windows.Count == 0) return null;
            if (InLineAt(guestId) != null) throw new InvalidOperationException("Guest " + guestId + " is in a ticket line.");
            FacilitySite window = null;
            foreach (var w in _windows)
                if (window == null || AdmittedAt(w.Id) < AdmittedAt(window.Id))
                    window = w;
            return Record(guestId, kind, ticketDollars, seconds, window, funds);
        }

        AdmissionRecord Record(int guestId, AdmissionKind kind, long ticketDollars, double seconds, FacilitySite window, Funds funds)
        {
            if (_byGuest.ContainsKey(guestId)) throw new InvalidOperationException("Guest " + guestId + " was already admitted today.");
            long dollars = kind == AdmissionKind.DayTicket ? ticketDollars : 0;
            var record = new AdmissionRecord(_records.Count + 1, guestId, kind, dollars, seconds, window);
            _records.Add(record);
            _byGuest[guestId] = record;
            _admittedAt[window.Id] = AdmittedAt(window.Id) + 1;
            if (record.Paid)
            {
                PaidVisits++;
                if (ServiceLedger.Post(funds, ServiceKind.DayTicket, guestId, window, dollars, seconds)) TicketRevenue += dollars;
            }
            else PassesScanned++;

            return record;
        }

        /// <summary>A new operating day (Step 8.3): no admissions yet, empty lines, the day's figures at zero.</summary>
        public void StartDay()
        {
            foreach (var p in _points)
            {
                p.Queue.StartDay();
                p.Prices.Clear();
            }

            _records.Clear();
            _byGuest.Clear();
            _admittedAt.Clear();
            _displaced.Clear();
            PaidVisits = PassesScanned = GaveUp = ServersWhenGivenUp = 0;
            TicketRevenue = 0;
        }

        /// <summary>Takes a guest out of its ticket line without a sale (Step 8.3: sent home at night).</summary>
        public void Drop(int guestId)
        {
            foreach (var p in _points)
                if (p.Queue.Drop(guestId))
                    p.Prices.Remove(guestId);
            _displaced.RemoveAll(d => d.guest == guestId);
        }

        /// <summary>"46 tickets sold $3,450 · 38 passes scanned · Base Lodge 50 · Ticket office 1 34"; "no ticket window" without one.</summary>
        public string Describe()
        {
            if (_windows.Count == 0 && _records.Count == 0) return "no ticket window";
            var parts = new List<string>
            {
                string.Format(CultureInfo.InvariantCulture, "{0} ticket{1} sold {2} · {3} pass{4} scanned", PaidVisits, PaidVisits == 1 ? "" : "s",
                    Funds.Format(TicketRevenue), PassesScanned, PassesScanned == 1 ? "" : "es"),
            };
            foreach (var w in _windows) parts.Add(w.Name + " " + AdmittedAt(w.Id).ToString(CultureInfo.InvariantCulture));
            if (Waiting > 0) parts.Add(Waiting + " in line");
            if (GaveUp > 0) parts.Add(GaveUp + " gave up waiting");
            return string.Join(" · ", parts);
        }
    }
}
