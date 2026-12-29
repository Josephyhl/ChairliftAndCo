using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// How restaurants serve (Step 7.4, D77): a guest sits for 30 minutes and waits in line 5 to 20 minutes before leaving
    /// hungry. Prices and costs are not here but in <see cref="EconomySettings"/> (Step 8.0).
    /// </summary>
    public sealed class RestaurantSettings
    {
        /// <summary>Time at the table, from sitting down to leaving.</summary>
        public double MealSeconds { get; set; } = 1800.0;

        /// <summary>The most patient guest waits this long in line for a seat or the kitchen, then leaves hungry (Step 7.8 balancing: 5–20 min).</summary>
        public double MaxWaitSeconds { get; set; } = 1200.0;

        /// <summary>The least patient guest waits this long.</summary>
        public double MinWaitSeconds { get; set; } = 300.0;

        /// <summary>Walking speed between the restaurant and where the guest came from (each way).</summary>
        public double WalkMetersPerSecond { get; set; } = 1.2;

        /// <summary>Kitchen stations of the base lodge and of a restaurant (Step 7.8): orders prepared at once, each by a cook.</summary>
        public int LodgeKitchenStations { get; set; } = 4;

        public int RestaurantKitchenStations { get; set; } = 3;

        /// <summary>Simulated seconds a kitchen station takes to plate and hand over one order (Step 7.8); the meal is paid then.</summary>
        public double OrderSeconds { get; set; } = 60.0;

        /// <summary>Kitchen stations of a building with a dining room (0 without one).</summary>
        public int KitchenStationsOf(FacilitySpec spec) =>
            spec == null || !spec.HasDiningRoom ? 0 : spec.Kind == FacilityKind.Lodge ? LodgeKitchenStations : RestaurantKitchenStations;

        public void Validate()
        {
            if (!(MealSeconds > 0.0) || double.IsInfinity(MealSeconds)) throw new ArgumentException("The meal time must be positive.");
            if (!(MinWaitSeconds >= 0.0) || !(MaxWaitSeconds >= MinWaitSeconds) || double.IsInfinity(MaxWaitSeconds)) throw new ArgumentException("Waits need 0 ≤ shortest ≤ longest, finite.");
            if (!(WalkMetersPerSecond > 0.0) || double.IsInfinity(WalkMetersPerSecond)) throw new ArgumentException("The walking speed must be positive.");
            if (LodgeKitchenStations < 1 || RestaurantKitchenStations < 1) throw new ArgumentException("A kitchen needs a station.");
            if (!(OrderSeconds >= 0.0) || double.IsInfinity(OrderSeconds)) throw new ArgumentException("The order time must be finite and not negative.");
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
        /// <summary>Was in line and got a seat and a kitchen station (the meal is now being plated).</summary>
        Seated,

        /// <summary>The kitchen handed over the meal and the guest paid for it (Step 7.8: charged at fulfillment).</summary>
        Served,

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
        public MealEvent(MealEventKind kind, int guestId, Restaurant restaurant, double seconds, double waitedSeconds = 0.0, long dollars = 0)
        {
            Dollars = dollars;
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

        /// <summary>What the guest paid (served only).</summary>
        public long Dollars { get; }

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
    /// them. Food is prepared at opening (ingredients paid then), each meal sold to a seated
    /// guest, and what is left at closing is wasted; so prepared = sold + left (+ wasted after closing). Ingredients are an
    /// expense when eaten or wasted, not when bought (Step 8.5), so a day's profit holds exactly the food of that day.
    /// </summary>
    public sealed partial class Restaurant
    {
        readonly List<InLineEntry> _line = new List<InLineEntry>();
        readonly Dictionary<int, double> _endsAt = new Dictionary<int, double>();
        readonly Dictionary<int, (double at, double waited, long dollars)> _handover = new Dictionary<int, (double at, double waited, long dollars)>();
        double[] _stationFree;
        int _defaultMeals;
        int _mealsPerDay;
        long _ingredientDollars;

        internal Restaurant(DiningRoom room, int mealsPerDay, int stations)
        {
            Room = room;
            _mealsPerDay = _defaultMeals = mealsPerDay;
            _stationFree = new double[Math.Max(1, stations)];
            for (int i = 0; i < _stationFree.Length; i++) _stationFree[i] = double.NegativeInfinity;
        }

        /// <summary>
        /// A larger kitchen (Step 8.7): the new stations cook at once, orders and guests go on as they were. A restaurant still at
        /// the usual number of meals prepares the new usual number from the next opening; one the owner set stays as set.
        /// </summary>
        internal void Enlarge(int stations, int defaultMeals)
        {
            int had = _stationFree.Length;
            if (stations > had)
            {
                Array.Resize(ref _stationFree, stations);
                for (int i = had; i < stations; i++) _stationFree[i] = double.NegativeInfinity;
            }

            if (defaultMeals <= _defaultMeals) return;
            if (_mealsPerDay == _defaultMeals) _mealsPerDay = defaultMeals;
            _defaultMeals = defaultMeals;
        }

        /// <summary>Kitchen stations, each staffed automatically by a cook (Step 7.8).</summary>
        public int Stations => _stationFree.Length;

        /// <summary>Stations plating an order at <paramref name="now"/>.</summary>
        public int StationsBusy(double now)
        {
            int n = 0;
            foreach (double t in _stationFree)
                if (t > now) n++;
            return n;
        }

        internal bool HasStation(double now)
        {
            foreach (double t in _stationFree)
                if (t <= now) return true;
            return false;
        }

        /// <summary>Meals handed over and paid today.</summary>
        public int Served { get; private set; }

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

        /// <summary>Whether it opened today (food prepared) and has not closed.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>Meals prepared today.</summary>
        public int Prepared { get; private set; }

        /// <summary>Meals sold today.</summary>
        public int Sold { get; private set; }

        /// <summary>Meals thrown away: what was left at closing (or when the restaurant was demolished), and any plated but never handed over.</summary>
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

        /// <summary>The meals it prepares until the owner says otherwise.</summary>
        public int UsualMeals => _defaultMeals;

        public long MealRevenue { get; private set; }

        /// <summary>What today's ingredients cost to buy, at opening: cash, not yet an expense.</summary>
        public long FoodBought { get; private set; }

        /// <summary>Ingredients expensed so far (Step 8.5): of every meal handed over and every meal wasted.</summary>
        public long IngredientCost => (Served + Wasted) * _ingredientDollars;

        /// <summary>The part of it that was thrown away.</summary>
        public long WasteCost => Wasted * _ingredientDollars;

        /// <summary>
        /// What the food earned: meal revenue less ingredients used and wasted. The building's day (wages, energy, upkeep) is one
        /// cost of the whole facility, charged by <see cref="OperatingExpenses"/> (Step 8.7).
        /// </summary>
        public long FoodResult => MealRevenue - IngredientCost;

        /// <summary>Whether the guest sits here now.</summary>
        public bool IsSeated(int guestId) => _endsAt.ContainsKey(guestId);

        /// <summary>When a seated guest is back where it came from, or NaN.</summary>
        public double EndsAt(int guestId) => _endsAt.TryGetValue(guestId, out double t) ? t : double.NaN;

        public bool InLine(int guestId) => _line.Exists(w => w.GuestId == guestId);

        /// <summary>Whether the guest's meal is still being plated.</summary>
        public bool AwaitsMeal(int guestId) => _handover.ContainsKey(guestId);

        /// <summary>"40 meals · 12 sold · 28 left · 64 seats, 9 in use · 2 waiting".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} meals · {1} sold · {2} · {3} seats, {4} in use{5}{6}",
            IsOpen ? Prepared : MealsPerDay, Sold, IsOpen ? Left + " left" : Wasted + " wasted", Seats, Room.InUse,
            _line.Count > 0 ? " · " + _line.Count + " waiting" : "", SentElsewhere > 0 ? " · " + SentElsewhere + " sent elsewhere" : "");

        /// <summary>"52 sold · 8 wasted · 3 left hungry · sales $1,040 − food $420 = $620" (Step 8.5): the day so far, or the last one.</summary>
        public string DescribeResult() => string.Format(CultureInfo.InvariantCulture, "{0} sold · {1}{2} · sales {3} − food {4} = {5}",
            Sold, IsOpen ? Left + " left" : Wasted + " wasted", LeftHungry > 0 ? " · " + LeftHungry + " left hungry" : "",
            Funds.Format(MealRevenue), Funds.Format(IngredientCost), Funds.Format(FoodResult));

        internal void Open(EconomySettings economy, Funds funds, double now)
        {
            IsOpen = true;
            Prepared = _mealsPerDay;
            Sold = Served = Wasted = SentElsewhere = LeftHungry = 0;
            LongestWaitSeconds = 0.0;
            MealRevenue = 0;
            _ingredientDollars = economy.IngredientDollars;
            FoodBought = Prepared * _ingredientDollars;
            if (funds == null) return;
            var source = LedgerSource.Of(Site);
            funds.Charge(LedgerCategory.FoodPurchase, FoodBought, source, string.Format(CultureInfo.InvariantCulture, "{0}: ingredients for {1} meals", Name, Prepared), funds.Ledger.Today("food bought:" + Site.Id.ToString(CultureInfo.InvariantCulture)), now);
        }

        /// <summary>A new operating day (Step 8.3), before opening: empty seats and line, free stations, the day's figures at zero.</summary>
        internal void StartDay()
        {
            if (_endsAt.Count > 0 || _line.Count > 0) throw new InvalidOperationException("Guests are still at " + Name + ".");
            IsOpen = false;
            Prepared = Sold = Served = Wasted = SentElsewhere = LeftHungry = 0;
            LongestWaitSeconds = 0.0;
            MealRevenue = FoodBought = 0;
            for (int i = 0; i < _stationFree.Length; i++) _stationFree[i] = double.NegativeInfinity;
        }

        /// <summary>
        /// Expenses the ingredients of <paramref name="meals"/> wasted meals (Step 8.5). They were paid for at opening, so no cash
        /// moves; <paramref name="what"/> tells one waste of the day from another.
        /// </summary>
        void Waste(int meals, Funds funds, double now, string what)
        {
            if (meals <= 0) return;
            Wasted += meals;
            funds?.Ledger.Post(LedgerCategory.FoodWaste, Money.Cents(meals * _ingredientDollars), LedgerSource.Of(Site), string.Format(CultureInfo.InvariantCulture, "{0}: {1} meals wasted", Name, meals),
                funds.Ledger.Today("food wasted:" + Site.Id.ToString(CultureInfo.InvariantCulture) + what), now);
        }

        /// <summary>Takes a guest out of its seat or the line (Step 8.3: sent home at night); a meal not handed over is not sold, and wasted once the kitchen has closed.</summary>
        internal void Drop(int guestId, Funds funds, double now)
        {
            _line.RemoveAll(w => w.GuestId == guestId);
            if (_handover.Remove(guestId))
            {
                Sold--;
                if (!IsOpen) Waste(1, funds, now, ":" + guestId.ToString(CultureInfo.InvariantCulture));
            }

            if (_endsAt.Remove(guestId)) Room.Release(guestId);
        }

        internal bool HasFood => IsOpen && Prepared - Sold > 0;

        /// <summary>
        /// Starts a guest's meal (Step 7.8): a seat, a kitchen station and one meal are reserved together, so none is given twice;
        /// the station plates it for <see cref="RestaurantSettings.OrderSeconds"/>, then hands it over and the guest pays
        /// (<see cref="MealEventKind.Served"/>). The guest is back where it came from after the meal and the walks.
        /// </summary>
        internal double Seat(int guestId, double now, double walkSeconds, RestaurantSettings s, long dollars, double waited = 0.0)
        {
            int station = -1;
            for (int i = 0; i < _stationFree.Length; i++)
                if (_stationFree[i] <= now && (station < 0 || _stationFree[i] < _stationFree[station]))
                    station = i;
            if (station < 0) throw new InvalidOperationException(Name + " has no free kitchen station.");
            if (!HasFood) throw new InvalidOperationException(Name + " has no meal left.");
            if (Room.Take(guestId) < 0) throw new InvalidOperationException(Name + " has no free seat.");
            Sold++;
            _stationFree[station] = now + s.OrderSeconds;
            _handover[guestId] = (now + s.OrderSeconds, waited, dollars);
            double ends = now + s.OrderSeconds + s.MealSeconds + walkSeconds;
            _endsAt[guestId] = ends;
            return ends;
        }

        internal void Queue(int guestId, double now, double walkSeconds, double patienceSeconds, long dollars) =>
            _line.Add(new InLineEntry(guestId, now, walkSeconds, patienceSeconds, dollars));

        internal void PassedOver() => SentElsewhere++;

        internal void Hungry() => LeftHungry++;

        /// <summary>Guests done eating leave, then the line moves into the freed seats; the line leaves when food runs out or the wait is too long.</summary>
        internal void Advance(double now, RestaurantSettings s, Funds funds, List<MealEvent> events)
        {
            if (_handover.Count > 0)
            {
                var ready = new List<int>();
                foreach (var kv in _handover)
                    if (kv.Value.at <= now) ready.Add(kv.Key);
                ready.Sort();
                foreach (int id in ready)
                {
                    var h = _handover[id];
                    _handover.Remove(id);
                    Served++;
                    if (ServiceLedger.Post(funds, ServiceKind.Meal, id, Site, h.dollars, h.at)) MealRevenue += h.dollars;
                    // The meal is eaten: its ingredients, paid for at opening, become an expense with the sale (Step 8.5).
                    funds?.Ledger.Post(LedgerCategory.Ingredients, Money.Cents(_ingredientDollars), LedgerSource.Of(Site), Name + ": ingredients of a meal", funds.Ledger.Today(ServiceLedger.KeyOf(ServiceKind.Meal, id, h.at) + ":food"), h.at);
                    events.Add(new MealEvent(MealEventKind.Served, id, this, h.at, h.waited, h.dollars));
                }
            }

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

                if (Room.IsFull || !HasStation(now)) break;
                _line.RemoveAt(0);
                LongestWaitSeconds = Math.Max(LongestWaitSeconds, waited);
                Seat(w.GuestId, now, w.WalkSeconds, s, w.Dollars, waited);
                events.Add(new MealEvent(MealEventKind.Seated, w.GuestId, this, now, waited));
            }

            for (int i = 0; i < _line.Count; i++)
            {
                double waited = now - _line[i].Since;
                double patience = double.IsNaN(_line[i].Patience) ? s.MaxWaitSeconds : _line[i].Patience;
                if (waited < patience) continue;
                int id = _line[i].GuestId;
                _line.RemoveAt(i--);
                LeftHungry++;
                LongestWaitSeconds = Math.Max(LongestWaitSeconds, waited);
                events.Add(new MealEvent(MealEventKind.WaitedTooLong, id, this, now, waited));
            }
        }

        /// <summary>Closing: what is left is wasted and the line goes home hungry; seated guests finish their meal.</summary>
        internal void Close(double now, Funds funds, List<MealEvent> events)
        {
            if (!IsOpen) return;
            Waste(Prepared - Sold, funds, now, "");
            IsOpen = false;
            foreach (var w in _line)
            {
                LeftHungry++;
                events.Add(new MealEvent(MealEventKind.Closed, w.GuestId, this, now, Math.Max(0.0, now - w.Since)));
            }

            _line.Clear();
        }

        /// <summary>Demolished: everyone inside or in line leaves (seated guests have eaten; the line leaves hungry).</summary>
        internal void Evict(double now, Funds funds, List<MealEvent> events)
        {
            var seated = new List<int>(_endsAt.Keys);
            seated.Sort();
            foreach (int id in seated)
            {
                Room.Release(id);
                // A guest still waiting for its meal goes without (and pays nothing); one already served has eaten.
                events.Add(new MealEvent(_handover.ContainsKey(id) ? MealEventKind.Closed : MealEventKind.Finished, id, this, now));
            }

            _endsAt.Clear();
            Sold -= _handover.Count; // meals not yet handed over are not sold
            Waste(IsOpen ? Prepared - Sold : _handover.Count, funds, now, ":demolished");
            _handover.Clear();
            foreach (var w in _line) events.Add(new MealEvent(MealEventKind.Closed, w.GuestId, this, now, Math.Max(0.0, now - w.Since)));
            _line.Clear();
            IsOpen = false;
        }

        readonly struct InLineEntry
        {
            public InLineEntry(int guestId, double since, double walkSeconds, double patience, long dollars)
            {
                Dollars = dollars;
                GuestId = guestId;
                Since = since;
                WalkSeconds = walkSeconds;
                Patience = patience;
            }

            /// <summary>How long this guest waits (NaN: the settings' longest).</summary>
            public double Patience { get; }

            /// <summary>The meal price when it joined: what it will pay.</summary>
            public long Dollars { get; }

            public int GuestId { get; }
            public double Since { get; }
            public double WalkSeconds { get; }
        }
    }

    /// <summary>
    /// The resort's restaurants (Step 7.4, D77): one for each facility with a dining room, kept in step with the plan. At opening
    /// each prepares its meals for the day and pays its ingredients; at closing the rest is wasted.
    /// A hungry guest takes a free seat at the nearest restaurant it can reach that still has food; when that one is full it
    /// goes on to the next with a free seat, and only when every room with food is full does it wait in line at the nearest
    /// one. A guest who finds the food gone everywhere, or waits too long, leaves hungry. More capacity means a
    /// larger one (Step 8.7) or another: seats are the limit.
    /// </summary>
    public sealed partial class Restaurants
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

        /// <summary>The prices and costs in force: those of the cash the day was opened with (Step 8.0).</summary>
        public EconomySettings Economy => _funds?.Settings ?? (_defaults ??= new EconomySettings());

        EconomySettings _defaults;

        public DiningRoomSet Rooms => _rooms;
        public IReadOnlyList<Restaurant> All => _all;

        /// <summary>Whether the day has opened and not closed: restaurants built meanwhile open at once.</summary>
        public bool DayOpen { get; private set; }

        public int Seats => _rooms.Seats;

        /// <summary>Meals prepared each day with this many seats until the owner says otherwise: about one a seat (lodge 100, restaurant 60).</summary>
        public static int DefaultMealsPerDay(int seats) => (seats + 5) / 10 * 10;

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

        /// <summary>
        /// Whether so many more meals than at the last opening are ordered for the next one, at the restaurants that open then, that
        /// everybody who left hungry could have had one.
        /// </summary>
        public bool OrderedEnough => Sum(r => r.Site.OpensNext ? Math.Max(0, r.MealsPerDay - r.Prepared) : 0) >= Math.Max(1, LeftHungry);

        /// <summary>Seats there were when the last guest gave up waiting for a meal: with more by now, that line has been dealt with.</summary>
        public int SeatsWhenGivenUp { get; private set; }

        int OpenSeats => Sum(r => r.IsOpen ? r.Seats : 0);
        public int Waiting => Sum(r => r.Waiting);
        public int InUse => Sum(r => r.Room.InUse);

        /// <summary>What the food of every restaurant earned: <see cref="Restaurant.FoodResult"/>.</summary>
        public long FoodResult
        {
            get
            {
                long p = 0;
                foreach (var r in _all) p += r.FoodResult;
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
                int stations = Settings.KitchenStationsOf(room.Site.Spec) + room.Site.Added.KitchenStations, meals = DefaultMealsPerDay(room.Seats);
                if (r == null)
                {
                    r = new Restaurant(room, meals, stations);
                    if (DayOpen) r.Open(Economy, _funds, _now);
                }
                else r.Enlarge(stations, meals);

                keep.Add(r);
            }

            foreach (var r in _all)
                if (!keep.Contains(r))
                    r.Evict(_now, _funds, _pending);
            _all.Clear();
            _all.AddRange(keep);
        }

        /// <summary>A new operating day (Step 8.3), before opening: every restaurant empty and its figures at zero.</summary>
        public void StartDay()
        {
            foreach (var r in _all) r.StartDay();
            _pending.Clear();
            _now = 0.0;
            DayOpen = false;
            SeatsWhenGivenUp = 0;
        }

        /// <summary>Takes a guest out of wherever it eats or waits to (Step 8.3: sent home at night).</summary>
        public void Drop(int guestId)
        {
            foreach (var r in _all) r.Drop(guestId, _funds, _now);
        }

        /// <summary>Opens the day: every restaurant the owner has open (Step 8.8) prepares its meals and pays their ingredients (charged to <paramref name="funds"/>).</summary>
        public void OpenDay(Funds funds, double now = 0.0)
        {
            _funds = funds;
            _now = now;
            DayOpen = true;
            foreach (var r in _all)
                if (r.Site.IsOpen)
                    r.Open(Economy, funds, now);
        }

        /// <summary>Closes the day: the food left is wasted and the lines go home hungry (returned as events).</summary>
        public List<MealEvent> CloseDay(double now)
        {
            _now = now;
            var events = new List<MealEvent>(_pending);
            _pending.Clear();
            if (Waiting > 0) SeatsWhenGivenUp = OpenSeats;
            foreach (var r in _all) r.Close(now, _funds, events);
            DayOpen = false;
            return events;
        }

        /// <summary>
        /// A hungry guest looks for a meal among <paramref name="choices"/> (the restaurants it can reach and the walks there): a free
        /// seat at the nearest with food, else at the next with a free seat (the full ones it passed count as sending it
        /// elsewhere), else the line of the nearest with food; with no food anywhere it leaves hungry. In a line it waits at most
        /// <paramref name="patienceSeconds"/> (the settings' longest when not given). It pays <paramref name="dollars"/> (the price it
        /// was quoted; the reference price when not given) at the handover.
        /// </summary>
        public MealVisit Visit(int guestId, IReadOnlyList<RestaurantChoice> choices, double now, double patienceSeconds = double.NaN, long? dollars = null)
        {
            long price = dollars ?? Economy.ReferencePrices.MealDollars;
            if (price < 0) throw new ArgumentOutOfRangeException(nameof(dollars), dollars, "A price cannot be negative.");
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
                double walk = 2.0 * c.WalkMeters / Settings.WalkMetersPerSecond;
                if (!c.Restaurant.HasStation(now))
                {
                    // Seats and food, but every station is plating: a short wait in this line, not a walk to another restaurant.
                    c.Restaurant.Queue(guestId, now, walk, patienceSeconds, price);
                    return new MealVisit(MealOutcome.Queued, c.Restaurant, double.NaN, passed);
                }

                double ends = c.Restaurant.Seat(guestId, now, walk, Settings, price);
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
            at.Restaurant.Queue(guestId, now, 2.0 * at.WalkMeters / Settings.WalkMetersPerSecond, patienceSeconds, price);
            return new MealVisit(MealOutcome.Queued, at.Restaurant, double.NaN, passed);
        }

        /// <summary>Moves every restaurant to <paramref name="now"/>: meals end, lines move into freed seats, and guests give up; events in restaurant order.</summary>
        public List<MealEvent> Advance(double now)
        {
            _now = now;
            var events = new List<MealEvent>(_pending);
            _pending.Clear();
            foreach (var r in _all) r.Advance(now, Settings, _funds, events);
            if (events.Exists(e => e.Kind == MealEventKind.WaitedTooLong)) SeatsWhenGivenUp = OpenSeats;
            return events;
        }

        /// <summary>"2 restaurants · 100 meals · 61 sold · 39 left · 160 seats, 24 in use · 3 waiting · 5 sent elsewhere · 2 left hungry".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} restaurant{1} · {2} meals · {3} sold · {4} · {5} seats, {6} in use{7}{8}{9}",
            _all.Count, _all.Count == 1 ? "" : "s", Prepared, Sold, DayOpen ? Left + " left" : Wasted + " wasted", Seats, InUse,
            Waiting > 0 ? " · " + Waiting + " waiting" : "", SentElsewhere > 0 ? " · " + SentElsewhere + " sent elsewhere" : "",
            LeftHungry > 0 ? " · " + LeftHungry + " left hungry" : "");
    }
}
