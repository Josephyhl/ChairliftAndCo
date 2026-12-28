using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// How restaurants serve (Step 7.4, D77). Provisional figures, balanced with the ledger in M8: a meal is $20 and its
    /// ingredients $7, a guest sits for 30 minutes and waits in line at most 15 minutes before leaving hungry.
    /// </summary>
    public sealed class RestaurantSettings
    {
        /// <summary>What a guest pays for a meal (the design's reference price).</summary>
        public long MealDollars { get; set; } = 20;

        /// <summary>What the ingredients of one prepared meal cost, paid when the food is prepared at opening.</summary>
        public long IngredientDollars { get; set; } = 7;

        /// <summary>Time at the table, from sitting down to leaving.</summary>
        public double MealSeconds { get; set; } = 1800.0;

        /// <summary>A guest in line for this long without a seat leaves hungry.</summary>
        public double MaxWaitSeconds { get; set; } = 900.0;

        /// <summary>Walking speed between the restaurant and where the guest came from (each way).</summary>
        public double WalkMetersPerSecond { get; set; } = 1.2;

        public void Validate()
        {
            if (MealDollars < 0 || IngredientDollars < 0) throw new ArgumentException("Prices must not be negative.");
            if (!(MealSeconds > 0.0) || double.IsInfinity(MealSeconds)) throw new ArgumentException("The meal time must be positive.");
            if (!(MaxWaitSeconds >= 0.0) || double.IsInfinity(MaxWaitSeconds)) throw new ArgumentException("The longest wait must be finite and not negative.");
            if (!(WalkMetersPerSecond > 0.0) || double.IsInfinity(WalkMetersPerSecond)) throw new ArgumentException("The walking speed must be positive.");
        }
    }

    /// <summary>What happened when a hungry guest looked for a meal.</summary>
    public enum MealOutcome
    {
        /// <summary>Took a free seat and bought a meal.</summary>
        Seated,

        /// <summary>Every room with food was full: waits in line at the nearest one.</summary>
        Queued,

        /// <summary>Every restaurant it could reach had sold out (or not opened): leaves hungry.</summary>
        SoldOut,

        /// <summary>No restaurant within reach.</summary>
        NoRestaurant,
    }

    /// <summary>What happened to a guest at a restaurant later on (Step 7.4).</summary>
    public enum MealEventKind
    {
        /// <summary>Was in line and got a seat (and bought the meal).</summary>
        Seated,

        /// <summary>Finished eating and walked back.</summary>
        Finished,

        /// <summary>Was in line when the food ran out: leaves hungry.</summary>
        SoldOut,

        /// <summary>Waited in line too long: leaves hungry.</summary>
        WaitedTooLong,

        /// <summary>The restaurant closed (end of the day, or demolished) while the guest was in line.</summary>
        Closed,
    }

    /// <summary>A guest's visit to a restaurant changing (Step 7.4): seated from the line, finished, or gave up.</summary>
    public readonly struct MealEvent
    {
        public MealEvent(MealEventKind kind, int guestId, Restaurant restaurant, double seconds, double waitedSeconds = 0.0)
        {
            Kind = kind;
            GuestId = guestId;
            Restaurant = restaurant;
            Seconds = seconds;
            WaitedSeconds = waitedSeconds;
        }

        public MealEventKind Kind { get; }
        public int GuestId { get; }
        public Restaurant Restaurant { get; }

        /// <summary>When it happened (simulation seconds after opening).</summary>
        public double Seconds { get; }

        /// <summary>Time in line before it happened (0 when not from the line).</summary>
        public double WaitedSeconds { get; }

        /// <summary>The guest leaves without a meal.</summary>
        public bool Hungry => Kind == MealEventKind.SoldOut || Kind == MealEventKind.WaitedTooLong || Kind == MealEventKind.Closed;

        /// <summary>"Base Lodge sold out", "waited 15 min at Restaurant 1", "Restaurant 1 closed".</summary>
        public string Reason => Kind switch
        {
            MealEventKind.SoldOut => Restaurant.Name + " sold out while it waited",
            MealEventKind.WaitedTooLong => "waited " + Duration(WaitedSeconds) + " for a seat at " + Restaurant.Name,
            MealEventKind.Closed => Restaurant.Name + " closed while it waited",
            MealEventKind.Seated => "seated at " + Restaurant.Name + " after " + Duration(WaitedSeconds),
            _ => "ate at " + Restaurant.Name,
        };

        internal static string Duration(double seconds)
        {
            long minutes = (long)Math.Round(Math.Max(0.0, seconds) / 60.0);
            return minutes.ToString(CultureInfo.InvariantCulture) + " min";
        }
    }

    /// <summary>A restaurant a guest can reach, and the walk there.</summary>
    public readonly struct RestaurantChoice
    {
        public RestaurantChoice(Restaurant restaurant, double walkMeters)
        {
            Restaurant = restaurant;
            WalkMeters = walkMeters;
        }

        public Restaurant Restaurant { get; }
        public double WalkMeters { get; }
    }

    /// <summary>The result of a hungry guest looking for a meal (Step 7.4).</summary>
    public sealed class MealVisit
    {
        internal MealVisit(MealOutcome outcome, Restaurant restaurant, double endsAt, IReadOnlyList<Restaurant> passedFull)
        {
            Outcome = outcome;
            Restaurant = restaurant;
            EndsAt = endsAt;
            PassedFull = passedFull;
        }

        public MealOutcome Outcome { get; }

        /// <summary>Where it sat, queued or found the food gone; null with no restaurant in reach.</summary>
        public Restaurant Restaurant { get; }

        /// <summary>When a seated guest is back where it came from (walk, meal, walk); NaN otherwise.</summary>
        public double EndsAt { get; }

        /// <summary>Nearer restaurants with food that were full, so the guest went on to another (or queued).</summary>
        public IReadOnlyList<Restaurant> PassedFull { get; }

        /// <summary>"seated at Restaurant 1 (Base Lodge full)", "queued at Base Lodge", "Base Lodge sold out", "no restaurant in reach".</summary>
        public string Describe()
        {
            string passed = PassedFull.Count == 0 ? "" : " (" + string.Join(", ", Names(PassedFull)) + " full)";
            return Outcome switch
            {
                MealOutcome.Seated => "seated at " + Restaurant.Name + passed,
                MealOutcome.Queued => "queued at " + Restaurant.Name + passed,
                MealOutcome.SoldOut => Restaurant.Name + " sold out",
                _ => "no restaurant in reach",
            };
        }

        static IEnumerable<string> Names(IReadOnlyList<Restaurant> list)
        {
            foreach (var r in list) yield return r.Name;
        }
    }

    /// <summary>
    /// One restaurant's day (Step 7.4, D77): the dining room's seats, the meals the owner prepares per day, and what became of
    /// them. Food is prepared at opening (ingredients paid then, with the day's staff and energy), each meal sold to a seated
    /// guest, and what is left at closing is wasted; so prepared = sold + left (+ wasted after closing).
    /// </summary>
    public sealed class Restaurant
    {
        readonly List<InLineEntry> _line = new List<InLineEntry>();
        readonly Dictionary<int, double> _endsAt = new Dictionary<int, double>();
        int _mealsPerDay;

        internal Restaurant(DiningRoom room, int mealsPerDay)
        {
            Room = room;
            _mealsPerDay = mealsPerDay;
        }

        public DiningRoom Room { get; }
        public FacilitySite Site => Room.Site;
        public string Name => Site.Name;
        public int Seats => Room.Seats;

        /// <summary>The owner's setting: meals prepared each day (applies from the next opening).</summary>
        public int MealsPerDay
        {
            get => _mealsPerDay;
            set
            {
                if (value < 0) throw new ArgumentOutOfRangeException(nameof(value), value, "Meals per day cannot be negative.");
                _mealsPerDay = value;
            }
        }

        /// <summary>Whether it opened today (food prepared, staff paid) and has not closed.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>Meals prepared today.</summary>
        public int Prepared { get; private set; }

        /// <summary>Meals sold today.</summary>
        public int Sold { get; private set; }

        /// <summary>Meals thrown away at closing.</summary>
        public int Wasted { get; private set; }

        /// <summary>Meals still to sell.</summary>
        public int Left => IsOpen ? Prepared - Sold : 0;

        /// <summary>Guests in line for a seat.</summary>
        public int Waiting => _line.Count;

        /// <summary>Hungry guests who would have eaten here but found it full and went on (to another restaurant or its line).</summary>
        public int SentElsewhere { get; private set; }

        /// <summary>Guests who left hungry from here: food gone, waited too long, or closed while they waited.</summary>
        public int LeftHungry { get; private set; }

        /// <summary>The longest wait in line today.</summary>
        public double LongestWaitSeconds { get; private set; }

        public long MealRevenue { get; private set; }
        public long IngredientCost { get; private set; }
        public long OperatingCost { get; private set; }

        /// <summary>Meal revenue less ingredients and the day's staff and energy.</summary>
        public long Profit => MealRevenue - IngredientCost - OperatingCost;

        /// <summary>Whether the guest sits here now.</summary>
        public bool IsSeated(int guestId) => _endsAt.ContainsKey(guestId);

        /// <summary>When a seated guest is back where it came from, or NaN.</summary>
        public double EndsAt(int guestId) => _endsAt.TryGetValue(guestId, out double t) ? t : double.NaN;

        public bool InLine(int guestId) => _line.Exists(w => w.GuestId == guestId);

        /// <summary>"40 meals · 12 sold · 28 left · 64 seats, 9 in use · 2 waiting".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} meals · {1} sold · {2} · {3} seats, {4} in use{5}{6}",
            IsOpen ? Prepared : MealsPerDay, Sold, IsOpen ? Left + " left" : Wasted + " wasted", Seats, Room.InUse,
            _line.Count > 0 ? " · " + _line.Count + " waiting" : "", SentElsewhere > 0 ? " · " + SentElsewhere + " sent elsewhere" : "");

        internal void Open(long operatingDollars, RestaurantSettings s, Funds funds)
        {
            IsOpen = true;
            Prepared = _mealsPerDay;
            Sold = Wasted = SentElsewhere = LeftHungry = 0;
            LongestWaitSeconds = 0.0;
            MealRevenue = 0;
            IngredientCost = Prepared * s.IngredientDollars;
            OperatingCost = operatingDollars;
            funds?.Charge(IngredientCost + OperatingCost, string.Format(CultureInfo.InvariantCulture, "{0}: {1} meals prepared, staff and energy", Name, Prepared));
        }

        internal bool HasFood => IsOpen && Prepared - Sold > 0;

        internal double Seat(int guestId, double now, double walkSeconds, RestaurantSettings s, Funds funds)
        {
            if (Room.Take(guestId) < 0) throw new InvalidOperationException(Name + " has no free seat.");
            Sold++;
            MealRevenue += s.MealDollars;
            funds?.Receive(s.MealDollars, Name + ": meal");
            double ends = now + s.MealSeconds + walkSeconds;
            _endsAt[guestId] = ends;
            return ends;
        }

        internal void Queue(int guestId, double now, double walkSeconds) => _line.Add(new InLineEntry(guestId, now, walkSeconds));

        internal void PassedOver() => SentElsewhere++;

        internal void Hungry() => LeftHungry++;

        /// <summary>Guests done eating leave, then the line moves into the freed seats; the line leaves when food runs out or the wait is too long.</summary>
        internal void Advance(double now, RestaurantSettings s, Funds funds, List<MealEvent> events)
        {
            if (_endsAt.Count > 0)
            {
                var done = new List<int>();
                foreach (var kv in _endsAt)
                    if (kv.Value <= now) done.Add(kv.Key);
                done.Sort();
                foreach (int id in done)
                {
                    _endsAt.Remove(id);
                    Room.Release(id);
                    events.Add(new MealEvent(MealEventKind.Finished, id, this, now));
                }
            }

            while (_line.Count > 0)
            {
                var w = _line[0];
                double waited = Math.Max(0.0, now - w.Since);
                if (!HasFood)
                {
                    _line.RemoveAt(0);
                    LeftHungry++;
                    events.Add(new MealEvent(IsOpen ? MealEventKind.SoldOut : MealEventKind.Closed, w.GuestId, this, now, waited));
                    continue;
                }

                if (Room.IsFull) break;
                _line.RemoveAt(0);
                LongestWaitSeconds = Math.Max(LongestWaitSeconds, waited);
                Seat(w.GuestId, now, w.WalkSeconds, s, funds);
                events.Add(new MealEvent(MealEventKind.Seated, w.GuestId, this, now, waited));
            }

            for (int i = 0; i < _line.Count; i++)
            {
                double waited = now - _line[i].Since;
                if (waited < s.MaxWaitSeconds) continue;
                int id = _line[i].GuestId;
                _line.RemoveAt(i--);
                LeftHungry++;
                LongestWaitSeconds = Math.Max(LongestWaitSeconds, waited);
                events.Add(new MealEvent(MealEventKind.WaitedTooLong, id, this, now, waited));
            }
        }

        /// <summary>Closing: what is left is wasted and the line goes home hungry; seated guests finish their meal.</summary>
        internal void Close(double now, List<MealEvent> events)
        {
            if (!IsOpen) return;
            Wasted = Prepared - Sold;
            IsOpen = false;
            foreach (var w in _line)
            {
                LeftHungry++;
                events.Add(new MealEvent(MealEventKind.Closed, w.GuestId, this, now, Math.Max(0.0, now - w.Since)));
            }

            _line.Clear();
        }

        /// <summary>Demolished: everyone inside or in line leaves (seated guests have eaten; the line leaves hungry).</summary>
        internal void Evict(double now, List<MealEvent> events)
        {
            var seated = new List<int>(_endsAt.Keys);
            seated.Sort();
            foreach (int id in seated)
            {
                Room.Release(id);
                events.Add(new MealEvent(MealEventKind.Finished, id, this, now));
            }

            _endsAt.Clear();
            foreach (var w in _line) events.Add(new MealEvent(MealEventKind.Closed, w.GuestId, this, now, Math.Max(0.0, now - w.Since)));
            _line.Clear();
            IsOpen = false;
        }

        readonly struct InLineEntry
        {
            public InLineEntry(int guestId, double since, double walkSeconds)
            {
                GuestId = guestId;
                Since = since;
                WalkSeconds = walkSeconds;
            }

            public int GuestId { get; }
            public double Since { get; }
            public double WalkSeconds { get; }
        }
    }

    /// <summary>
    /// The resort's restaurants (Step 7.4, D77): one for each facility with a dining room, kept in step with the plan. At opening
    /// each prepares its meals for the day and pays its ingredients and its day's staff and energy; at closing the rest is wasted.
    /// A hungry guest takes a free seat at the nearest restaurant it can reach that still has food; when that one is full it
    /// goes on to the next with a free seat, and only when every room with food is full does it wait in line at the nearest
    /// one. A guest who finds the food gone everywhere, or waits too long, leaves hungry. More capacity means another
    /// restaurant: seats are the limit.
    /// </summary>
    public sealed class Restaurants
    {
        readonly DiningRoomSet _rooms = new DiningRoomSet();
        readonly List<Restaurant> _all = new List<Restaurant>();
        readonly List<MealEvent> _pending = new List<MealEvent>();
        Funds _funds;
        double _now;

        public Restaurants(RestaurantSettings settings = null)
        {
            Settings = settings ?? new RestaurantSettings();
            Settings.Validate();
        }

        public RestaurantSettings Settings { get; }
        public DiningRoomSet Rooms => _rooms;
        public IReadOnlyList<Restaurant> All => _all;

        /// <summary>Whether the day has opened and not closed: restaurants built meanwhile open at once.</summary>
        public bool DayOpen { get; private set; }

        public int Seats => _rooms.Seats;

        /// <summary>Meals prepared each day for a new restaurant of <paramref name="spec"/> (provisional: lodge 60, restaurant 40).</summary>
        public static int DefaultMealsPerDay(FacilitySpec spec) => spec.Kind == FacilityKind.Lodge ? 60 : spec.Seats * 5 / 8;

        public Restaurant Of(int siteId)
        {
            foreach (var r in _all)
                if (r.Site.Id == siteId)
                    return r;
            return null;
        }

        public int Prepared => Sum(r => r.Prepared);
        public int Sold => Sum(r => r.Sold);
        public int Wasted => Sum(r => r.Wasted);
        public int Left => Sum(r => r.Left);
        public int SentElsewhere => Sum(r => r.SentElsewhere);
        public int LeftHungry => Sum(r => r.LeftHungry);
        public int Waiting => Sum(r => r.Waiting);
        public int InUse => Sum(r => r.Room.InUse);

        public long Profit
        {
            get
            {
                long p = 0;
                foreach (var r in _all) p += r.Profit;
                return p;
            }
        }

        int Sum(Func<Restaurant, int> f)
        {
            int n = 0;
            foreach (var r in _all) n += f(r);
            return n;
        }

        /// <summary>Adds a restaurant for each new dining room (opened at once while the day is open) and drops removed ones (their guests leave).</summary>
        public void Sync(FacilityPlan plan)
        {
            _rooms.Sync(plan);
            var keep = new List<Restaurant>();
            foreach (var room in _rooms.Rooms)
            {
                Restaurant r = null;
                foreach (var x in _all)
                    if (ReferenceEquals(x.Room, room))
                        r = x;
                if (r == null)
                {
                    r = new Restaurant(room, DefaultMealsPerDay(room.Site.Spec));
                    if (DayOpen) r.Open(room.Site.Spec.DailyDollars, Settings, _funds);
                }

                keep.Add(r);
            }

            foreach (var r in _all)
                if (!keep.Contains(r))
                    r.Evict(_now, _pending);
            _all.Clear();
            _all.AddRange(keep);
        }

        /// <summary>Opens the day: every restaurant prepares its meals and pays ingredients, staff and energy (charged to <paramref name="funds"/>).</summary>
        public void OpenDay(Funds funds, double now = 0.0)
        {
            _funds = funds;
            _now = now;
            DayOpen = true;
            foreach (var r in _all) r.Open(r.Site.Spec.DailyDollars, Settings, funds);
        }

        /// <summary>Closes the day: the food left is wasted and the lines go home hungry (returned as events).</summary>
        public List<MealEvent> CloseDay(double now)
        {
            _now = now;
            var events = new List<MealEvent>(_pending);
            _pending.Clear();
            foreach (var r in _all) r.Close(now, events);
            DayOpen = false;
            return events;
        }

        /// <summary>
        /// A hungry guest looks for a meal among <paramref name="choices"/> (the restaurants it can reach and the walks there): a free
        /// seat at the nearest with food, else at the next with a free seat (the full ones it passed count as sending it
        /// elsewhere), else the line of the nearest with food; with no food anywhere it leaves hungry.
        /// </summary>
        public MealVisit Visit(int guestId, IReadOnlyList<RestaurantChoice> choices, double now)
        {
            if (guestId <= 0) throw new ArgumentOutOfRangeException(nameof(guestId), guestId, "Guest ids start at 1.");
            _now = now;
            var order = new List<RestaurantChoice>();
            if (choices != null)
                foreach (var c in choices)
                    if (c.Restaurant != null && _all.Contains(c.Restaurant))
                        order.Add(c);
            if (order.Count == 0) return new MealVisit(MealOutcome.NoRestaurant, null, double.NaN, Array.Empty<Restaurant>());
            order.Sort((a, b) => a.WalkMeters != b.WalkMeters ? a.WalkMeters.CompareTo(b.WalkMeters) : a.Restaurant.Site.Id.CompareTo(b.Restaurant.Site.Id));
            var passed = new List<Restaurant>();
            RestaurantChoice? line = null;
            foreach (var c in order)
            {
                if (!c.Restaurant.HasFood) continue;
                line ??= c;
                if (c.Restaurant.Room.IsFull)
                {
                    passed.Add(c.Restaurant);
                    continue;
                }

                foreach (var p in passed) p.PassedOver();
                double ends = c.Restaurant.Seat(guestId, now, 2.0 * c.WalkMeters / Settings.WalkMetersPerSecond, Settings, _funds);
                return new MealVisit(MealOutcome.Seated, c.Restaurant, ends, passed);
            }

            if (line == null)
            {
                order[0].Restaurant.Hungry();
                return new MealVisit(MealOutcome.SoldOut, order[0].Restaurant, double.NaN, Array.Empty<Restaurant>());
            }

            var at = line.Value;
            passed.Remove(at.Restaurant);
            foreach (var p in passed) p.PassedOver();
            at.Restaurant.Queue(guestId, now, 2.0 * at.WalkMeters / Settings.WalkMetersPerSecond);
            return new MealVisit(MealOutcome.Queued, at.Restaurant, double.NaN, passed);
        }

        /// <summary>Moves every restaurant to <paramref name="now"/>: meals end, lines move into freed seats, and guests give up; events in restaurant order.</summary>
        public List<MealEvent> Advance(double now)
        {
            _now = now;
            var events = new List<MealEvent>(_pending);
            _pending.Clear();
            foreach (var r in _all) r.Advance(now, Settings, _funds, events);
            return events;
        }

        /// <summary>"2 restaurants · 100 meals · 61 sold · 39 left · 160 seats, 24 in use · 3 waiting · 5 sent elsewhere · 2 left hungry".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} restaurant{1} · {2} meals · {3} sold · {4} · {5} seats, {6} in use{7}{8}{9}",
            _all.Count, _all.Count == 1 ? "" : "s", Prepared, Sold, DayOpen ? Left + " left" : Wasted + " wasted", Seats, InUse,
            Waiting > 0 ? " · " + Waiting + " waiting" : "", SentElsewhere > 0 ? " · " + SentElsewhere + " sent elsewhere" : "",
            LeftHungry > 0 ? " · " + LeftHungry + " left hungry" : "");
    }
}
