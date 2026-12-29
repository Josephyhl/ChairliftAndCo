using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// One rental counter and its stock of ski and board sets (Step 7.6): the base lodge's desk or a rental shop. Every set is
    /// in exactly one place, so available + out = sets at all times, and rented today = out + returned.
    /// </summary>
    public sealed partial class RentalDesk
    {
        internal RentalDesk(FacilitySite site, int sets, int counters = 1, FacilityOperationsSettings ops = null)
        {
            Site = site;
            Sets = sets;
            Available = sets;
            ops = ops ?? new FacilityOperationsSettings();
            _counters = Math.Max(1, counters);
            Queue = new ServiceQueue(_counters, ops.RentalSeconds, ops.RentalMaxWaitSeconds);
        }

        /// <summary>The line at its counters (Step 7.8): one server per counter, a fitting takes <see cref="FacilityOperationsSettings.RentalSeconds"/>.</summary>
        public ServiceQueue Queue { get; }

        /// <summary>Counters fitting guests at once (automatic staff, one attendant each).</summary>
        public int Counters => Queue.Servers;

        public FacilitySite Site { get; }
        public string Name => Site.Name;

        /// <summary>Sets the desk owns.</summary>
        public int Sets { get; private set; }

        /// <summary>A larger desk (Step 8.7): new sets go on the racks, new counters open at once; sets out and the line stay as they are.</summary>
        internal void Enlarge(int sets, int counters)
        {
            if (sets > Sets)
            {
                Available += sets - Sets;
                Sets = sets;
            }

            if (counters > _counters)
            {
                Queue.Servers += counters - _counters;
                _counters = counters;
            }
        }

        int _counters;

        /// <summary>Sets on the racks, ready to rent.</summary>
        public int Available { get; private set; }

        /// <summary>Sets out with guests now.</summary>
        public int Out => Sets - Available;

        /// <summary>Sets rented today.</summary>
        public int RentedToday { get; private set; }

        /// <summary>Sets brought back today.</summary>
        public int Returned { get; private set; }

        /// <summary>Rental sales here today, whole dollars.</summary>
        public long Revenue { get; internal set; }

        /// <summary>Tuning and wear of the sets that came back today, whole dollars (Step 8.6).</summary>
        public long UpkeepCost { get; internal set; }

        /// <summary>Whether its building still stands; a demolished desk rents nothing but still takes its sets back.</summary>
        public bool IsOpen { get; internal set; } = true;

        internal void RentOne()
        {
            if (Available <= 0) throw new InvalidOperationException(Name + " has no set left.");
            Available--;
            RentedToday++;
        }

        internal void StartDay()
        {
            Queue.StartDay();
            RentedToday = Returned = 0;
            Revenue = UpkeepCost = 0;
        }

        internal void ReturnOne()
        {
            if (Out <= 0) throw new InvalidOperationException(Name + " has no set out.");
            Available++;
            Returned++;
        }

        /// <summary>"2 counters · 1 serving · 3 waiting · next wait 4 min · …": its line.</summary>
        public string DescribeLine(double now) => Queue.Describe(now, Counters == 1 ? "counter" : "counters");

        /// <summary>"38 of 60 sets available · 22 rented · 4 returned".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} of {1} sets available · {2} rented · {3} returned", Available, Sets, RentedToday, Returned);
    }

    /// <summary>
    /// The resort's rental desks (Step 7.6, D79): the base lodge's and one per rental shop, kept in step with the plan. A guest
    /// without its own gear rents a set on arrival at the desk with the most sets left (the lodge first on a tie), paying once,
    /// and brings it back to the same desk when it leaves; a return is never a second sale. When every open desk is out of
    /// sets, guests who need one cannot be admitted.
    /// Step 7.8 (D81) gives each desk a line at its counters: a guest joins the desk with sets and the shortest expected wait,
    /// a set is taken off the rack when a counter starts fitting it (so a set is never promised twice), and it pays when the
    /// fitting is done. A desk that runs dry sends the guests reaching its counter to another desk with sets (once), or away.
    /// </summary>
    public sealed partial class Rentals
    {
        public Rentals(FacilityOperationsSettings ops = null)
        {
            Operations = ops ?? new FacilityOperationsSettings();
            Operations.Validate();
        }

        public FacilityOperationsSettings Operations { get; }

        /// <summary>Counters a desk has by building (lodge <see cref="FacilityOperationsSettings.LodgeRentalCounters"/>, shop <see cref="FacilityOperationsSettings.ShopRentalCounters"/>).</summary>
        public int CountersOf(FacilitySpec spec) => spec.Kind == FacilityKind.Lodge ? Operations.LodgeRentalCounters : Operations.ShopRentalCounters;

        readonly Dictionary<int, long> _prices = new Dictionary<int, long>();
        readonly HashSet<int> _redirected = new HashSet<int>();
        readonly List<(int guest, double joined, double patience)> _displaced = new List<(int guest, double joined, double patience)>();
        readonly Dictionary<int, double> _patience = new Dictionary<int, double>();

        /// <summary>Guests waiting at every desk.</summary>
        public int Waiting => Sum(d => d.Queue.Waiting);

        /// <summary>Guests who left a rental line without a set today (waited too long, or no set anywhere).</summary>
        public int GaveUp { get; private set; }

        /// <summary>Counters there were when the last guest gave up waiting: with more by now, that line has been dealt with.</summary>
        public int CountersWhenGivenUp { get; private set; }

        /// <summary>The desk the guest is in line at or being fitted by, or null.</summary>
        public RentalDesk InLineAt(int guestId)
        {
            foreach (var d in _desks)
                if (d.Queue.Contains(guestId))
                    return d;
            return null;
        }
        /// <summary>Sets a new desk owns by building (lodge 60, rental shop 120); upgrades add to them.</summary>
        public static int SetsOf(FacilitySpec spec) => spec.Kind == FacilityKind.Lodge ? 60 : spec.Kind == FacilityKind.RentalShop ? 120 : 0;

        readonly List<RentalDesk> _desks = new List<RentalDesk>();
        readonly Dictionary<int, RentalDesk> _rentedFrom = new Dictionary<int, RentalDesk>();
        readonly HashSet<int> _rentedToday = new HashSet<int>();
        FacilityPlan _plan;
        int _planVersion = -1;

        /// <summary>Every desk that has been built, open ones first in plan order, then demolished ones that still have sets out.</summary>
        public IReadOnlyList<RentalDesk> Desks => _desks;

        public int Sets => Sum(d => d.IsOpen ? d.Sets : 0);

        /// <summary>Sets ready to rent at open desks.</summary>
        public int Available => Sum(d => d.IsOpen ? d.Available : 0);

        /// <summary>Sets out with guests now (at any desk, demolished ones included).</summary>
        public int Out => Sum(d => d.Out);

        /// <summary>Sets rented today; always <see cref="Out"/> + <see cref="Returned"/>.</summary>
        public int RentedToday { get; private set; }

        /// <summary>Sets brought back today.</summary>
        public int Returned { get; private set; }

        /// <summary>Rental sales today, whole dollars (one per set rented; returns are free).</summary>
        public long Revenue { get; private set; }

        int Sum(Func<RentalDesk, int> f)
        {
            int n = 0;
            foreach (var d in _desks) n += f(d);
            return n;
        }

        /// <summary>The desk the guest has a set from now, or null.</summary>
        public RentalDesk RentedFrom(int guestId) => _rentedFrom.TryGetValue(guestId, out var d) ? d : null;

        public RentalDesk Of(int siteId)
        {
            foreach (var d in _desks)
                if (d.Site.Id == siteId)
                    return d;
            return null;
        }

        /// <summary>Adds a desk for each new lodge or rental shop; a demolished one closes (it rents nothing, sets out still come back).</summary>
        public void Sync(FacilityPlan plan)
        {
            if (ReferenceEquals(plan, _plan) && plan != null && plan.Version == _planVersion) return;
            _plan = plan;
            _planVersion = plan != null ? plan.Version : -1;
            var open = new List<RentalDesk>();
            if (plan != null)
            {
                foreach (var site in plan.Sites)
                {
                    int sets = SetsOf(site.Spec);
                    if (sets == 0 || !site.IsOpen) continue;
                    RentalDesk desk = null;
                    foreach (var d in _desks)
                        if (ReferenceEquals(d.Site, site))
                            desk = d;
                    int counters = CountersOf(site.Spec) + site.Added.RentalCounters;
                    sets += site.Added.RentalSets;
                    desk ??= new RentalDesk(site, sets, counters, Operations);
                    desk.Enlarge(sets, counters);
                    open.Add(desk);
                }
            }

            var closed = new List<RentalDesk>();
            foreach (var d in _desks)
            {
                if (open.Contains(d)) continue;
                _displaced.AddRange(d.Queue.TakeLine());
                if (d.Out > 0 || d.Queue.InService > 0) closed.Add(d);
            }
            foreach (var d in open) d.IsOpen = true;
            foreach (var d in closed) d.IsOpen = false;
            _desks.Clear();
            _desks.AddRange(open);
            _desks.AddRange(closed);
        }

        /// <summary>
        /// Rents a set to <paramref name="guestId"/> at the open desk with the most sets left (the lodge first on a tie) for
        /// <paramref name="dollars"/>, received into <paramref name="funds"/>. Returns the desk, or null when every open desk is out
        /// of sets. A guest rents at most one set a day.
        /// </summary>
        public RentalDesk Rent(int guestId, long dollars, Funds funds)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            if (dollars < 0) throw new ArgumentOutOfRangeException(nameof(dollars), dollars, "A price cannot be negative.");
            if (_rentedToday.Contains(guestId)) throw new InvalidOperationException("Guest " + guestId + " already rented a set today.");
            if (InLineAt(guestId) != null) throw new InvalidOperationException("Guest " + guestId + " is in a rental line.");
            RentalDesk best = null;
            foreach (var d in _desks)
                if (d.IsOpen && d.Available > 0 && (best == null || d.Available > best.Available))
                    best = d;
            if (best == null) return null;
            best.RentOne();
            RentedToday++;
            _rentedFrom[guestId] = best;
            _rentedToday.Add(guestId);
            if (ServiceLedger.Post(funds, ServiceKind.Rental, guestId, best.Site, dollars, 0.0)) Sold(best, dollars);
            return best;
        }

        /// <summary>
        /// The guest joins the rental line with the shortest expected wait among open desks with sets on the rack (the most sets
        /// on a tie) to rent for <paramref name="dollars"/>, paid when the fitting is done. Returns the desk, or null when no open
        /// desk has a set. A guest rents at most one set a day and stands in one line.
        /// </summary>
        public RentalDesk Join(int guestId, double now, long dollars, double patienceSeconds = double.NaN)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            if (dollars < 0) throw new ArgumentOutOfRangeException(nameof(dollars), dollars, "A price cannot be negative.");
            if (_rentedToday.Contains(guestId)) throw new InvalidOperationException("Guest " + guestId + " already rented a set today.");
            if (InLineAt(guestId) != null) throw new InvalidOperationException("Guest " + guestId + " is already in a rental line.");
            var best = Best(now, null);
            if (best == null) return null;
            best.Queue.Join(guestId, now, patienceSeconds);
            _prices[guestId] = dollars;
            _patience[guestId] = patienceSeconds;
            return best;
        }

        RentalDesk Best(double now, RentalDesk not)
        {
            RentalDesk best = null;
            double bestWait = double.PositiveInfinity;
            foreach (var d in _desks)
            {
                if (!d.IsOpen || d.Available <= 0 || ReferenceEquals(d, not)) continue;
                double wait = d.Queue.EstimatedWait(now);
                if (best == null || wait < bestWait || (wait == bestWait && d.Available > best.Available))
                {
                    best = d;
                    bestWait = wait;
                }
            }

            return best;
        }

        /// <summary>
        /// Runs every rental line to <paramref name="now"/> (Step 7.8): a counter that comes free takes a set off its rack for the
        /// next guest; a finished fitting is paid into <paramref name="funds"/>; a guest who waited the longest leaves without a
        /// set; a guest reaching a dry desk (or one whose desk was removed) moves once to another desk with sets, keeping the time
        /// it joined, or leaves when there is none. Events in time order.
        /// </summary>
        public List<PointEvent> Advance(double now, Funds funds)
        {
            var events = new List<PointEvent>();
            foreach (var d in _displaced)
                Move(d.guest, d.joined, now, null, events);
            _displaced.Clear();

            // A desk processed earlier may take a guest moved from a later one: go round until nothing moves.
            for (int pass = 0; pass < 4; pass++)
            {
                bool moved = false;
                foreach (var desk in new List<RentalDesk>(_desks))
                {
                    var d = desk;
                    foreach (var e in d.Queue.Advance(now, g => Take(d, g)))
                    {
                        if (e.Kind == ServiceEventKind.Completed)
                        {
                            long price = _prices.TryGetValue(e.GuestId, out long p) ? p : 0;
                            _prices.Remove(e.GuestId);
                            if (ServiceLedger.Post(funds, ServiceKind.Rental, e.GuestId, d.Site, price, e.Seconds)) Sold(d, price);
                            events.Add(new PointEvent(PointEventKind.Served, e.GuestId, d.Site, e.Seconds, e.WaitedSeconds, price));
                        }
                        else if (e.Kind == ServiceEventKind.Abandoned)
                        {
                            _prices.Remove(e.GuestId);
                            GaveUp++;
                            CountersWhenGivenUp = Sum(o => o.IsOpen ? o.Counters : 0);
                            events.Add(new PointEvent(PointEventKind.Abandoned, e.GuestId, d.Site, e.Seconds, e.WaitedSeconds));
                        }
                        else if (e.Kind == ServiceEventKind.Unavailable)
                        {
                            moved |= Move(e.GuestId, e.Seconds - e.WaitedSeconds, e.Seconds, d, events);
                        }
                    }

                    if (!d.IsOpen && d.Out == 0 && d.Queue.InService == 0 && d.Queue.Waiting == 0) _desks.Remove(d);
                }

                if (!moved) break;
            }

            events.Sort((a, b) => a.Seconds != b.Seconds ? a.Seconds.CompareTo(b.Seconds) : a.GuestId.CompareTo(b.GuestId));
            return events;
        }

        void Sold(RentalDesk desk, long dollars)
        {
            desk.Revenue += dollars;
            Revenue += dollars;
        }

        bool Take(RentalDesk desk, int guestId)
        {
            if (!desk.IsOpen || desk.Available <= 0) return false;
            desk.RentOne();
            RentedToday++;
            _rentedFrom[guestId] = desk;
            _rentedToday.Add(guestId);
            return true;
        }

        bool Move(int guestId, double joined, double at, RentalDesk from, List<PointEvent> events)
        {
            var to = _redirected.Contains(guestId) ? null : Best(at, from);
            if (to != null)
            {
                _redirected.Add(guestId);
                to.Queue.Join(guestId, joined, _patience.TryGetValue(guestId, out double patience) ? patience : double.NaN);
                return true;
            }

            _prices.Remove(guestId);
            GaveUp++;
            events.Add(new PointEvent(from != null && from.IsOpen ? PointEventKind.NothingLeft : PointEventKind.Closed, guestId, from?.Site, at, Math.Max(0.0, at - joined)));
            return false;
        }

        /// <summary>
        /// The guest brings its set back to the desk it came from: free, never a second sale. The desk tunes it for the next guest,
        /// which costs the resort its upkeep once (Step 8.6). Returns that desk, or null without a set out.
        /// </summary>
        public RentalDesk Return(int guestId, Funds funds = null, double seconds = 0.0)
        {
            if (!_rentedFrom.TryGetValue(guestId, out var desk)) return null;
            _rentedFrom.Remove(guestId);
            desk.ReturnOne();
            Returned++;
            if (funds != null)
            {
                long upkeep = funds.Settings.RentalUpkeepDollars;
                if (funds.Charge(LedgerCategory.RentalMaintenance, upkeep, LedgerSource.Of(desk.Site), desk.Name + ": a set tuned", funds.Ledger.Today("rental upkeep:" + guestId.ToString(CultureInfo.InvariantCulture)), seconds)) desk.UpkeepCost += upkeep;
            }

            if (!desk.IsOpen && desk.Out == 0 && desk.Queue.InService == 0 && desk.Queue.Waiting == 0) _desks.Remove(desk);
            return desk;
        }

        /// <summary>A new operating day (Step 8.3): every set is back on its rack, empty lines, the day's figures at zero.</summary>
        public void StartDay()
        {
            if (Out > 0) throw new InvalidOperationException(Out + " sets are still out.");
            foreach (var d in _desks) d.StartDay();
            _prices.Clear();
            _redirected.Clear();
            _displaced.Clear();
            _patience.Clear();
            _rentedFrom.Clear();
            _rentedToday.Clear();
            RentedToday = Returned = GaveUp = CountersWhenGivenUp = 0;
            Revenue = 0;
        }

        /// <summary>Takes a guest out of its rental line without a sale (Step 8.3: sent home at night); a set being fitted is <see cref="Return"/>ed first.</summary>
        public void Drop(int guestId)
        {
            foreach (var d in _desks) d.Queue.Drop(guestId);
            _prices.Remove(guestId);
            _displaced.RemoveAll(d => d.guest == guestId);
        }

        /// <summary>"22 rented $880 · 18 out · 4 returned · 162 of 180 sets available · Base Lodge 40/60 · Rental shop 2 120/120"; "no rental desk" without one.</summary>
        public string Describe()
        {
            if (_desks.Count == 0) return "no rental desk";
            var parts = new List<string>
            {
                string.Format(CultureInfo.InvariantCulture, "{0} rented {1} · {2} out · {3} returned · {4} of {5} sets available",
                    RentedToday, Funds.Format(Revenue), Out, Returned, Available, Sets),
            };
            if (Waiting > 0) parts.Add(Waiting + " in line");
            if (GaveUp > 0) parts.Add(GaveUp + " left without a set");
            foreach (var d in _desks) parts.Add(d.Name + " " + d.Available.ToString(CultureInfo.InvariantCulture) + "/" + d.Sets.ToString(CultureInfo.InvariantCulture) + (d.IsOpen ? "" : " (closed)"));
            return string.Join(" · ", parts);
        }
    }
}
