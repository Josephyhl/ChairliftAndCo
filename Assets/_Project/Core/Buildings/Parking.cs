using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>One parking lot's spaces today (Step 7.7): every space is free or holds one guest's car.</summary>
    public sealed partial class ParkingLotSpaces
    {
        readonly HashSet<int> _cars = new HashSet<int>();

        internal ParkingLotSpaces(FacilitySite site, int spaces)
        {
            Site = site;
            Spaces = spaces;
        }

        public FacilitySite Site { get; }
        public string Name => Site.Name;
        public int Spaces { get; private set; }

        /// <summary>More of the lot opened (Step 8.7); the cars in it stay where they are.</summary>
        internal void Enlarge(int spaces) => Spaces = Math.Max(Spaces, spaces);

        /// <summary>Cars parked now.</summary>
        public int Used => _cars.Count;

        public int Free => Spaces - Used;
        public bool IsFull => Used >= Spaces;

        /// <summary>Cars that parked here today.</summary>
        public int ParkedToday { get; private set; }

        /// <summary>Fees paid here today, whole dollars (Step 8.6).</summary>
        public long Revenue { get; internal set; }

        /// <summary>Cars that came here first, found it full and went on to another lot.</summary>
        public int SentElsewhere { get; internal set; }

        /// <summary>Whether its lot still exists; a removed lot takes no new cars, but those parked still drive out.</summary>
        public bool IsOpen { get; internal set; } = true;

        internal void StartDay()
        {
            ParkedToday = 0;
            SentElsewhere = 0;
            Revenue = 0;
        }

        internal bool Holds(int guestId) => _cars.Contains(guestId);

        internal void Park(int guestId)
        {
            if (IsFull) throw new InvalidOperationException(Name + " is full.");
            _cars.Add(guestId);
            ParkedToday++;
        }

        internal bool Leave(int guestId) => _cars.Remove(guestId);

        /// <summary>"303 of 400 spaces free · 97 parked today".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} of {1} spaces free · {2} parked today{3}", Free, Spaces, ParkedToday,
            SentElsewhere > 0 ? " · " + SentElsewhere + " sent elsewhere" : "");
    }

    /// <summary>
    /// The resort's parking (Step 7.7, D80): every parking lot of the plan (the inherited Base Lot and any built since) and its
    /// spaces, one car per guest until guests come in parties. An arriving guest parks at the lot nearest the base with a free
    /// space; when that one is full it goes on to the next lot of the resort; when every lot is full it cannot park, is not
    /// admitted and leaves a bad review. A departing guest's car frees its space.
    /// </summary>
    public sealed partial class Parking
    {
        /// <summary>Spaces a new lot has open: half of the 400 marked on its 80 × 180 m (D75); its two upgrades open the rest (Step 8.7).</summary>
        public static int SpacesOf(FacilitySpec spec) => spec.Kind == FacilityKind.ParkingLot ? 200 : 0;

        readonly List<ParkingLotSpaces> _lots = new List<ParkingLotSpaces>();
        readonly Dictionary<int, ParkingLotSpaces> _carOf = new Dictionary<int, ParkingLotSpaces>();
        FacilityPlan _plan;
        int _planVersion = -1;
        MapPoint? _base;

        /// <summary>Open lots nearest the base first, then removed lots that still have cars in them.</summary>
        public IReadOnlyList<ParkingLotSpaces> Lots => _lots;

        public int Spaces => Sum(l => l.IsOpen ? l.Spaces : 0);
        public int Used => Sum(l => l.Used);

        /// <summary>Free spaces in open lots.</summary>
        public int Free => Sum(l => l.IsOpen ? l.Free : 0);

        public bool HasOpenLot
        {
            get
            {
                foreach (var l in _lots)
                    if (l.IsOpen)
                        return true;
                return false;
            }
        }

        /// <summary>Whether an arriving car can park somewhere.</summary>
        public bool HasSpace => Free > 0;

        /// <summary>Cars parked today.</summary>
        public int ParkedToday { get; private set; }

        /// <summary>Parking fees paid today, whole dollars.</summary>
        public long Revenue { get; private set; }

        /// <summary>Cars that found their first lot full and parked at another.</summary>
        public int SentToAnotherLot { get; private set; }

        /// <summary>Arrivals turned away because every lot was full.</summary>
        public int TurnedAwayFull { get; private set; }

        int Sum(Func<ParkingLotSpaces, int> f)
        {
            int n = 0;
            foreach (var l in _lots) n += f(l);
            return n;
        }

        public ParkingLotSpaces Of(int siteId)
        {
            foreach (var l in _lots)
                if (l.Site.Id == siteId)
                    return l;
            return null;
        }

        /// <summary>The lot the guest's car is in, or null.</summary>
        public ParkingLotSpaces CarOf(int guestId) => _carOf.TryGetValue(guestId, out var l) ? l : null;

        /// <summary>
        /// Keeps one entry per parking lot of the plan, ordered by the walk from its gate to <paramref name="basePoint"/> (the base
        /// pad's center; plan order without one); a removed lot takes no new cars until its last car has left.
        /// </summary>
        public void Sync(FacilityPlan plan, MapPoint? basePoint = null)
        {
            if (ReferenceEquals(plan, _plan) && plan != null && plan.Version == _planVersion && Equals(basePoint, _base)) return;
            _plan = plan;
            _planVersion = plan != null ? plan.Version : -1;
            _base = basePoint;
            var open = new List<ParkingLotSpaces>();
            if (plan != null)
            {
                foreach (var site in plan.Sites)
                {
                    int spaces = SpacesOf(site.Spec);
                    if (spaces == 0 || !site.IsOpen) continue;
                    ParkingLotSpaces lot = null;
                    foreach (var l in _lots)
                        if (ReferenceEquals(l.Site, site))
                            lot = l;
                    spaces += site.Added.ParkingSpaces;
                    lot ??= new ParkingLotSpaces(site, spaces);
                    lot.Enlarge(spaces);
                    open.Add(lot);
                }
            }

            if (basePoint.HasValue)
            {
                var b = basePoint.Value;
                open.Sort((x, y) =>
                {
                    int c = Walk(x.Site, b).CompareTo(Walk(y.Site, b));
                    return c != 0 ? c : x.Site.Id.CompareTo(y.Site.Id);
                });
            }

            var closed = new List<ParkingLotSpaces>();
            foreach (var l in _lots)
                if (!open.Contains(l) && l.Used > 0)
                    closed.Add(l);
            foreach (var l in open) l.IsOpen = true;
            foreach (var l in closed) l.IsOpen = false;
            _lots.Clear();
            _lots.AddRange(open);
            _lots.AddRange(closed);
        }

        static double Walk(FacilitySite site, MapPoint b)
        {
            var p = site.Footprint.ApproachPoint;
            return Math.Sqrt((p.East - b.East) * (p.East - b.East) + (p.North - b.North) * (p.North - b.North));
        }

        /// <summary>
        /// Parks <paramref name="guestId"/>'s car at the open lot nearest the base with a free space; every full lot nearer the base
        /// counts as having sent it elsewhere. Returns the lot, or null when every lot is full (nothing changes then). The day's fee
        /// (Step 8.6; 0 is free) is paid into <paramref name="funds"/> once, as the car takes its space; driving off is free.
        /// </summary>
        public ParkingLotSpaces Park(int guestId, long feeDollars = 0, Funds funds = null, double seconds = 0.0)
        {
            if (feeDollars < 0) throw new ArgumentOutOfRangeException(nameof(feeDollars), feeDollars, "A fee cannot be negative.");
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            if (_carOf.ContainsKey(guestId)) throw new InvalidOperationException("Guest " + guestId + " has already parked.");
            var passed = new List<ParkingLotSpaces>();
            foreach (var l in _lots)
            {
                if (!l.IsOpen) continue;
                if (l.IsFull)
                {
                    passed.Add(l);
                    continue;
                }

                l.Park(guestId);
                _carOf[guestId] = l;
                ParkedToday++;
                if (passed.Count > 0) SentToAnotherLot++;
                foreach (var p in passed) p.SentElsewhere++;
                if (feeDollars > 0 && ServiceLedger.Post(funds, ServiceKind.Parking, guestId, l.Site, feeDollars, seconds))
                {
                    l.Revenue += feeDollars;
                    Revenue += feeDollars;
                }

                return l;
            }

            return null;
        }

        /// <summary>A new operating day (Step 8.3): the day's figures at zero; the lots are empty once everyone has left.</summary>
        public void StartDay()
        {
            if (Used > 0) throw new InvalidOperationException(Used + " cars are still parked.");
            foreach (var l in _lots) l.StartDay();
            ParkedToday = SentToAnotherLot = TurnedAwayFull = 0;
            Revenue = 0;
        }

        /// <summary>Notes an arrival turned away because every lot was full.</summary>
        public void TurnedAway() => TurnedAwayFull++;

        /// <summary>The guest drives off: its space is freed. Returns the lot, or null without a car parked.</summary>
        public ParkingLotSpaces Leave(int guestId)
        {
            if (!_carOf.TryGetValue(guestId, out var lot)) return null;
            _carOf.Remove(guestId);
            lot.Leave(guestId);
            if (!lot.IsOpen && lot.Used == 0) _lots.Remove(lot);
            return lot;
        }

        /// <summary>"97 parked · 3 to another lot · 2 turned away (full) · 303 of 400 spaces free · Base Lot 303/400"; "no parking lot" without one.</summary>
        public string Describe()
        {
            if (_lots.Count == 0) return "no parking lot";
            var parts = new List<string>
            {
                string.Format(CultureInfo.InvariantCulture, "{0} parked · {1} to another lot · {2} turned away (full) · {3} of {4} spaces free",
                    ParkedToday, SentToAnotherLot, TurnedAwayFull, Free, Spaces),
            };
            if (Revenue > 0) parts.Add("fees " + Funds.Format(Revenue));
            foreach (var l in _lots) parts.Add(l.Name + " " + l.Free.ToString(CultureInfo.InvariantCulture) + "/" + l.Spaces.ToString(CultureInfo.InvariantCulture) + (l.IsOpen ? "" : " (removed)"));
            return string.Join(" · ", parts);
        }
    }
}
