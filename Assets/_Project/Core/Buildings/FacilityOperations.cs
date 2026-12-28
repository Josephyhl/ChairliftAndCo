using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// How the facilities operate (Step 7.8, D81): service points, their servers and times, how long guests wait before giving
    /// up, and the automatic staff each facility gets from its configuration. Provisional figures; every one can be changed.
    /// </summary>
    public sealed class FacilityOperationsSettings
    {
        /// <summary>Simulated seconds to sell one day ticket, at a lodge window or a ticket machine.</summary>
        public double TicketSeconds { get; set; } = 45.0;

        /// <summary>Ticket machines a new ticket office gets (the owner may change each office's count).</summary>
        public int DefaultTicketMachines { get; set; } = 4;

        /// <summary>The most machines one office can hold.</summary>
        public int MaxTicketMachines { get; set; } = 12;

        /// <summary>Staffed ticket windows in the base lodge.</summary>
        public int LodgeTicketWindows { get; set; } = 1;

        /// <summary>A guest in a ticket line this long gives up and goes home without paying.</summary>
        public double TicketMaxWaitSeconds { get; set; } = 1800.0;

        /// <summary>The shortest a guest waits for a ticket before giving up (the least patient guest); the most patient waits <see cref="TicketMaxWaitSeconds"/>.</summary>
        public double TicketMinWaitSeconds { get; set; } = 900.0;

        /// <summary>Simulated seconds to fit and hand over one rental set.</summary>
        public double RentalSeconds { get; set; } = 120.0;

        /// <summary>Rental counters (each with an automatic attendant) in the base lodge and in a rental shop.</summary>
        public int LodgeRentalCounters { get; set; } = 2;

        public int ShopRentalCounters { get; set; } = 4;

        /// <summary>A guest in a rental line this long gives up and goes home.</summary>
        public double RentalMaxWaitSeconds { get; set; } = 2400.0;

        /// <summary>The shortest a guest waits for rental gear before giving up; the most patient waits <see cref="RentalMaxWaitSeconds"/>.</summary>
        public double RentalMinWaitSeconds { get; set; } = 1200.0;

        /// <summary>Dining-room seats one floor attendant looks after (automatic floor staff = seats ÷ this, rounded up).</summary>
        public int SeatsPerFloorStaff { get; set; } = 32;

        public void Validate()
        {
            if (!(TicketSeconds > 0.0) || !(RentalSeconds > 0.0) || double.IsInfinity(TicketSeconds) || double.IsInfinity(RentalSeconds))
                throw new ArgumentException("Service times must be positive.");
            if (!(TicketMinWaitSeconds > 0.0) || !(TicketMaxWaitSeconds >= TicketMinWaitSeconds) || !(RentalMinWaitSeconds > 0.0) || !(RentalMaxWaitSeconds >= RentalMinWaitSeconds)
                || double.IsInfinity(TicketMaxWaitSeconds) || double.IsInfinity(RentalMaxWaitSeconds))
                throw new ArgumentException("Waits need 0 < shortest ≤ longest.");
            if (DefaultTicketMachines < 1 || MaxTicketMachines < DefaultTicketMachines) throw new ArgumentException("An office needs 1 ≤ default ≤ most machines.");
            if (LodgeTicketWindows < 1 || LodgeRentalCounters < 1 || ShopRentalCounters < 1) throw new ArgumentException("Every service point needs a server.");
            if (SeatsPerFloorStaff < 1) throw new ArgumentException("Seats per floor attendant must be positive.");
        }
    }

    /// <summary>What happened to a guest in a <see cref="ServiceQueue"/>.</summary>
    public enum ServiceEventKind
    {
        /// <summary>A server took the guest (its wait ends).</summary>
        Started,

        /// <summary>Service finished: the order is fulfilled (and paid, by the caller).</summary>
        Completed,

        /// <summary>Waited the longest it would and left the line: nothing served, nothing paid.</summary>
        Abandoned,

        /// <summary>Its turn came but the resource it needs is gone (no set left): taken out of the line for the caller to redirect.</summary>
        Unavailable,
    }

    /// <summary>One change in a service queue, at its exact simulated time.</summary>
    public readonly struct ServiceEvent
    {
        public ServiceEvent(ServiceEventKind kind, int guestId, double seconds, double waitedSeconds)
        {
            Kind = kind;
            GuestId = guestId;
            Seconds = seconds;
            WaitedSeconds = waitedSeconds;
        }

        public ServiceEventKind Kind { get; }
        public int GuestId { get; }
        public double Seconds { get; }

        /// <summary>Time in line before it was started, gave up or found nothing left.</summary>
        public double WaitedSeconds { get; }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0} guest {1} at {2:0.0} s (waited {3:0.0} s)", Kind, GuestId, Seconds, WaitedSeconds);
    }

    /// <summary>
    /// A first-in, first-out line in front of <see cref="Servers"/> servers working at once, each taking <see cref="ServiceSeconds"/>
    /// per guest (Step 7.8, D81). Time is the simulation's: events carry the exact second they happen, however coarse the steps
    /// of <see cref="Advance"/>, so throughput depends only on servers and service time. A guest is in the line or being served
    /// at most once; one who waits <see cref="MaxWaitSeconds"/> without being started leaves. The caller may refuse to start a
    /// guest whose resource is gone; it is then taken out of the line as <see cref="ServiceEventKind.Unavailable"/>.
    /// </summary>
    public sealed class ServiceQueue
    {
        readonly List<(int guest, double joined, double patience)> _line = new List<(int guest, double joined, double patience)>();
        readonly List<(int guest, double started, double ends, double waited)> _busy = new List<(int, double, double, double)>();
        int _servers;
        double _clock = double.NegativeInfinity;

        public ServiceQueue(int servers, double serviceSeconds, double maxWaitSeconds)
        {
            if (!(serviceSeconds > 0.0) || double.IsInfinity(serviceSeconds)) throw new ArgumentOutOfRangeException(nameof(serviceSeconds), serviceSeconds, "A service takes a positive time.");
            if (!(maxWaitSeconds > 0.0)) throw new ArgumentOutOfRangeException(nameof(maxWaitSeconds), maxWaitSeconds, "The longest wait must be positive.");
            Servers = servers;
            ServiceSeconds = serviceSeconds;
            MaxWaitSeconds = maxWaitSeconds;
        }

        /// <summary>Servers working at once. Fewer than those busy lets the busy ones finish; no new start until one is free.</summary>
        public int Servers
        {
            get => _servers;
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value), value, "Servers cannot be negative.");
                _servers = value;
            }
        }

        public double ServiceSeconds { get; }
        public double MaxWaitSeconds { get; }

        /// <summary>Guests in line, not yet served.</summary>
        public int Waiting => _line.Count;

        /// <summary>Guests being served now.</summary>
        public int InService => _busy.Count;

        public int Served { get; private set; }
        public int Abandoned { get; private set; }
        public int Unavailable { get; private set; }

        /// <summary>Waits of everyone started so far.</summary>
        public double TotalWaitSeconds { get; private set; }

        public int Started { get; private set; }
        public double LongestWaitSeconds { get; private set; }
        public double AverageWaitSeconds => Started > 0 ? TotalWaitSeconds / Started : 0.0;

        /// <summary>Whether the guest is in the line or being served.</summary>
        public bool Contains(int guestId) => _line.Exists(w => w.guest == guestId) || _busy.Exists(b => b.guest == guestId);

        public bool IsWaiting(int guestId) => _line.Exists(w => w.guest == guestId);

        /// <summary>
        /// Joins the back of the line at <paramref name="now"/>, waiting at most <paramref name="patienceSeconds"/> (Step 7.8
        /// balancing: each guest its own; <see cref="MaxWaitSeconds"/> when not given). A guest already here is refused.
        /// </summary>
        public void Join(int guestId, double now, double patienceSeconds = double.NaN)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            if (Contains(guestId)) throw new InvalidOperationException("Guest " + guestId + " is already in this line.");
            double patience = double.IsNaN(patienceSeconds) ? MaxWaitSeconds : patienceSeconds;
            if (!(patience > 0.0)) throw new ArgumentOutOfRangeException(nameof(patienceSeconds), patienceSeconds, "A guest waits a positive time.");
            _line.Add((guestId, now, patience));
        }

        /// <summary>Takes a waiting guest out of the line (it goes elsewhere); false when it is not waiting here.</summary>
        public bool Leave(int guestId)
        {
            int i = _line.FindIndex(w => w.guest == guestId);
            if (i < 0) return false;
            _line.RemoveAt(i);
            return true;
        }

        /// <summary>Everyone waiting, in line order, and empties the line (a closed service point); those being served finish.</summary>
        public List<(int guest, double joined, double patience)> TakeLine()
        {
            var all = new List<(int guest, double joined, double patience)>(_line);
            _line.Clear();
            return all;
        }

        /// <summary>A new operating day (Step 8.3): time starts at 0 again, the line is empty and the day's figures are zero.</summary>
        public void StartDay()
        {
            if (_busy.Count > 0 || _line.Count > 0) throw new InvalidOperationException("Guests are still in this line.");
            _clock = double.NegativeInfinity;
            Served = Abandoned = Unavailable = Started = 0;
            TotalWaitSeconds = LongestWaitSeconds = 0.0;
        }

        /// <summary>Empties the line and the servers (Step 8.3: everyone is sent home at night); true when the guest was here.</summary>
        internal bool Drop(int guestId) => _line.RemoveAll(w => w.guest == guestId) + _busy.RemoveAll(b => b.guest == guestId) > 0;

        /// <summary>
        /// The wait a guest joining now would have before a server takes it, with fixed service times and nobody giving up:
        /// every guest ahead goes to the earliest free server. Infinite without servers.
        /// </summary>
        public double EstimatedWait(double now)
        {
            if (_servers <= 0) return double.PositiveInfinity;
            var free = FreeTimes(now);
            foreach (var w in _line)
            {
                int k = Earliest(free);
                free[k] = Math.Max(free[k], w.joined) + ServiceSeconds;
            }

            return Math.Max(0.0, free[Earliest(free)] - now);
        }

        List<double> FreeTimes(double now)
        {
            var free = new List<double>();
            var ends = new List<double>();
            foreach (var b in _busy) ends.Add(b.ends);
            ends.Sort();
            for (int i = 0; i < _servers; i++) free.Add(i < ends.Count ? Math.Max(now, ends[i]) : now);
            return free;
        }

        static int Earliest(List<double> free)
        {
            int k = 0;
            for (int i = 1; i < free.Count; i++)
                if (free[i] < free[k])
                    k = i;
            return k;
        }

        /// <summary>
        /// Runs the line up to <paramref name="now"/>: services ending by then complete, free servers take the next guests in line
        /// (at the second a server came free, never before the guest joined), and guests who waited the longest leave. A start the
        /// <paramref name="canStart"/> callback refuses takes that guest out as unavailable. Events in time order.
        /// </summary>
        public List<ServiceEvent> Advance(double now, Func<int, bool> canStart = null)
        {
            var events = new List<ServiceEvent>();
            while (true)
            {
                // The next thing to happen: a service ending, the front guest starting, or the front guest giving up.
                int endAt = -1;
                for (int i = 0; i < _busy.Count; i++)
                    if (endAt < 0 || _busy[i].ends < _busy[endAt].ends || (_busy[i].ends == _busy[endAt].ends && _busy[i].guest < _busy[endAt].guest))
                        endAt = i;
                double nextEnd = endAt >= 0 ? _busy[endAt].ends : double.PositiveInfinity;
                double start = double.PositiveInfinity, giveUp = double.PositiveInfinity;
                int quitter = -1;
                if (_line.Count > 0)
                {
                    // Anyone in the line may run out of patience first, not only the guest at the front.
                    for (int i = 0; i < _line.Count; i++)
                    {
                        double at = _line[i].joined + _line[i].patience;
                        if (at < giveUp)
                        {
                            giveUp = at;
                            quitter = i;
                        }
                    }

                    if (_busy.Count < _servers) start = Math.Max(_clock, _line[0].joined);
                }

                double first = Math.Min(nextEnd, Math.Min(start, giveUp));
                if (double.IsPositiveInfinity(first) || first > now) break;
                if (nextEnd <= first)
                {
                    // An end first: a server freed at the same second can take the next guest.
                    var b = _busy[endAt];
                    _busy.RemoveAt(endAt);
                    _clock = Math.Max(_clock, b.ends);
                    Served++;
                    events.Add(new ServiceEvent(ServiceEventKind.Completed, b.guest, b.ends, b.waited));
                    continue;
                }

                if (start <= giveUp)
                {
                    var w = _line[0];
                    _line.RemoveAt(0);
                    _clock = Math.Max(_clock, start);
                    double waited = start - w.joined;
                    if (canStart != null && !canStart(w.guest))
                    {
                        Unavailable++;
                        events.Add(new ServiceEvent(ServiceEventKind.Unavailable, w.guest, start, waited));
                        continue;
                    }

                    _busy.Add((w.guest, start, start + ServiceSeconds, waited));
                    Started++;
                    TotalWaitSeconds += waited;
                    LongestWaitSeconds = Math.Max(LongestWaitSeconds, waited);
                    events.Add(new ServiceEvent(ServiceEventKind.Started, w.guest, start, waited));
                    continue;
                }

                var q = _line[quitter];
                _line.RemoveAt(quitter);
                _clock = Math.Max(_clock, giveUp);
                Abandoned++;
                LongestWaitSeconds = Math.Max(LongestWaitSeconds, q.patience);
                events.Add(new ServiceEvent(ServiceEventKind.Abandoned, q.guest, giveUp, q.patience));
            }

            return events;
        }

        /// <summary>"4 servers · 2 serving · 5 waiting · next wait 1 min · 34 served · avg wait 38 s · 0 gave up".</summary>
        public string Describe(double now, string servers = "servers") => string.Format(CultureInfo.InvariantCulture,
            "{0} {1} · {2} serving · {3} waiting · next wait {4} · {5} served · avg wait {6}{7}",
            _servers, servers, InService, Waiting, Wait(EstimatedWait(now)), Served, Wait(AverageWaitSeconds), Abandoned > 0 ? " · " + Abandoned + " gave up" : "");

        /// <summary>"45 s", "3 min", "—" (no server).</summary>
        public static string Wait(double seconds)
        {
            if (double.IsInfinity(seconds) || double.IsNaN(seconds)) return "—";
            return seconds < 59.5 ? Math.Round(seconds).ToString("0", CultureInfo.InvariantCulture) + " s" : Math.Round(seconds / 60.0).ToString("0", CultureInfo.InvariantCulture) + " min";
        }
    }

    /// <summary>
    /// How long a guest waits in a facility's line before giving up (Step 7.8 balancing): the guest's own patience (its lift
    /// patience, an attribute of every guest) placed within the guests' range sets where it falls within the facility's range,
    /// so a patient guest is patient everywhere and each facility keeps its own scale.
    /// </summary>
    public static class ServicePatience
    {
        /// <summary>
        /// <paramref name="guestPatience"/> within [<paramref name="guestLeast"/>, <paramref name="guestMost"/>] mapped onto
        /// [<paramref name="least"/>, <paramref name="most"/>]; clamped to that range.
        /// </summary>
        public static double Of(double guestPatience, double guestLeast, double guestMost, double least, double most)
        {
            double share = guestMost > guestLeast ? (guestPatience - guestLeast) / (guestMost - guestLeast) : 0.5;
            if (double.IsNaN(share)) share = 0.5;
            share = Math.Clamp(share, 0.0, 1.0);
            return least + share * (most - least);
        }
    }

    /// <summary>The automatic staff of one facility (Step 7.8, D81): counts by role, from its configuration; no wages yet (M8).</summary>
    public readonly struct FacilityStaff
    {
        public FacilityStaff(int administrators, int ticketClerks, int rentalAttendants, int kitchenStaff, int floorStaff)
        {
            Administrators = administrators;
            TicketClerks = ticketClerks;
            RentalAttendants = rentalAttendants;
            KitchenStaff = kitchenStaff;
            FloorStaff = floorStaff;
        }

        public int Administrators { get; }
        public int TicketClerks { get; }
        public int RentalAttendants { get; }
        public int KitchenStaff { get; }
        public int FloorStaff { get; }
        public int Total => Administrators + TicketClerks + RentalAttendants + KitchenStaff + FloorStaff;

        /// <summary>"10 (1 ticket clerk, 2 rental, 4 kitchen, 3 floor)", "1 (1 administrator)", "0 (automated)".</summary>
        public string Describe()
        {
            var parts = new List<string>();
            if (Administrators > 0) parts.Add(Administrators + " administrator" + (Administrators == 1 ? "" : "s"));
            if (TicketClerks > 0) parts.Add(TicketClerks + " ticket clerk" + (TicketClerks == 1 ? "" : "s"));
            if (RentalAttendants > 0) parts.Add(RentalAttendants + " rental");
            if (KitchenStaff > 0) parts.Add(KitchenStaff + " kitchen");
            if (FloorStaff > 0) parts.Add(FloorStaff + " floor");
            return Total.ToString(CultureInfo.InvariantCulture) + " (" + (parts.Count > 0 ? string.Join(", ", parts) : "automated") + ")";
        }
    }

    /// <summary>
    /// Automatic staffing (Step 7.8, D81, owner 2026-12-28): staff follow from each facility's configuration and are never hired,
    /// scheduled or managed by the player. A ticket office has exactly one administrator (its machines sell the tickets); the
    /// lodge has a clerk per ticket window, an attendant per rental counter, a cook per kitchen station and floor staff for its
    /// seats; a restaurant has cooks and floor staff; a rental shop an attendant per counter; a parking lot is automated. Lifts
    /// keep their own operation. The counts are kept for wages in M8.
    /// </summary>
    public static class FacilityStaffing
    {
        public static FacilityStaff Of(FacilitySite site, FacilityOperationsSettings ops, RestaurantSettings food)
        {
            if (site == null) throw new ArgumentNullException(nameof(site));
            ops ??= new FacilityOperationsSettings();
            food ??= new RestaurantSettings();
            int floor = site.Spec.Seats > 0 ? (site.Spec.Seats + ops.SeatsPerFloorStaff - 1) / ops.SeatsPerFloorStaff : 0;
            switch (site.Kind)
            {
                case FacilityKind.Lodge:
                    return new FacilityStaff(0, ops.LodgeTicketWindows, ops.LodgeRentalCounters, food.KitchenStationsOf(site.Spec), floor);
                case FacilityKind.Restaurant:
                    return new FacilityStaff(0, 0, 0, food.KitchenStationsOf(site.Spec), floor);
                case FacilityKind.TicketOffice:
                    return new FacilityStaff(1, 0, 0, 0, 0);
                case FacilityKind.RentalShop:
                    return new FacilityStaff(0, 0, ops.ShopRentalCounters, 0, 0);
                default:
                    return new FacilityStaff(0, 0, 0, 0, 0);
            }
        }

        /// <summary>Every facility's staff in plan order, and the total.</summary>
        public static int Total(FacilityPlan plan, FacilityOperationsSettings ops, RestaurantSettings food)
        {
            int n = 0;
            if (plan != null)
                foreach (var site in plan.Sites)
                    n += Of(site, ops, food).Total;
            return n;
        }
    }

    /// <summary>How a guest's turn at a ticket window or rental desk ended (Step 7.8).</summary>
    public enum PointEventKind
    {
        /// <summary>Served: ticket sold or set handed over, and paid.</summary>
        Served,

        /// <summary>Waited the longest it would: left without being served or paying.</summary>
        Abandoned,

        /// <summary>Its service point closed and no other could take it.</summary>
        Closed,

        /// <summary>Nothing left to give it anywhere (no rental set).</summary>
        NothingLeft,
    }

    /// <summary>The end of a guest's turn at a ticket window or rental desk (Step 7.8).</summary>
    public readonly struct PointEvent
    {
        public PointEvent(PointEventKind kind, int guestId, FacilitySite site, double seconds, double waitedSeconds, long dollars = 0)
        {
            Kind = kind;
            GuestId = guestId;
            Site = site;
            Seconds = seconds;
            WaitedSeconds = waitedSeconds;
            Dollars = dollars;
        }

        public PointEventKind Kind { get; }
        public int GuestId { get; }

        /// <summary>The building of the service point (null when none could take the guest).</summary>
        public FacilitySite Site { get; }

        public double Seconds { get; }
        public double WaitedSeconds { get; }

        /// <summary>What it paid (served only).</summary>
        public long Dollars { get; }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0} guest {1} at {2} ({3:0} s, waited {4:0} s)", Kind, GuestId, Site?.Name ?? "—", Seconds, WaitedSeconds);
    }

    /// <summary>What a completed service was (Step 7.8): the events M8 will post.</summary>
    public enum ServiceKind
    {
        DayTicket,
        PassScan,
        Rental,
        RentalReturn,
        Meal,

        /// <summary>A car parked for a fee (Step 8.6); free parking is not listed.</summary>
        Parking,
    }

    /// <summary>
    /// One completed service (Step 7.8), kept for the ledger of M8: what, for whom, where, when, the price charged (0 for a pass
    /// scan or a return) and how long the guest waited for it. The service point posted it as it completed (<see cref="ServiceLedger"/>).
    /// </summary>
    public readonly struct CompletedService
    {
        public CompletedService(ServiceKind kind, int guestId, FacilitySite site, double seconds, long dollars, double waitedSeconds)
        {
            Kind = kind;
            GuestId = guestId;
            Site = site;
            Seconds = seconds;
            Dollars = dollars;
            WaitedSeconds = waitedSeconds;
        }

        public ServiceKind Kind { get; }
        public int GuestId { get; }
        public FacilitySite Site { get; }
        public double Seconds { get; }
        public long Dollars { get; }
        public double WaitedSeconds { get; }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0} guest {1} at {2} ${3} (waited {4})", Kind, GuestId, Site?.Name ?? "—", Dollars, ServiceQueue.Wait(WaitedSeconds));
    }
}
