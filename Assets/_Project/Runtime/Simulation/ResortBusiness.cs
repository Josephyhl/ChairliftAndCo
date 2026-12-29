using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Guests;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ChairliftCo.Runtime.Simulation
{
    /// <summary>Where the business stands (Step 8.3).</summary>
    public enum DayPhase
    {
        /// <summary>Between days: the player builds, sets prices, looks after the snow and opens the next day; the night passes when they let it (M10).</summary>
        Planning,

        /// <summary>The operating day runs.</summary>
        Open,
    }

    /// <summary>A stretch of days to report on (Step 8.9); all but the first cover finished days.</summary>
    public enum ReportPeriod
    {
        /// <summary>The day running or being planned, as far as it has come.</summary>
        Today,
        LastDay,

        /// <summary>The last seven finished days.</summary>
        Week,

        /// <summary>The calendar month the last finished day is in, so far.</summary>
        Month,

        /// <summary>The season the last finished day is in, so far.</summary>
        Season,

        /// <summary>Everything since the start.</summary>
        All,
    }

    /// <summary>
    /// Runs the resort day by day (Step 8.3, D86): the player plans while time stands still, opens the day, guests come by the
    /// demand of that morning's prices and reputation, and once the last has gone home the day is closed and the next one
    /// planned. Prices are locked for the day when it opens. It only puts the parts together: how many come is
    /// <see cref="DemandModel"/> and <see cref="SeasonPasses"/>, what they do <see cref="GuestTraffic"/>, what it earns the ledger.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(60)] // after GuestTraffic ran the frame's ticks
    [AddComponentMenu("Chairlift & Co./Resort Business")]
    public sealed class ResortBusiness : MonoBehaviour
    {
        [SerializeField] SimulationClockDriver clock;
        [SerializeField] ResortGuests guests;
        [SerializeField] GuestTraffic traffic;
        [Tooltip("Open the first day as soon as there is something to ski, instead of waiting for the player.")]
        [SerializeField] bool openAtStart = true;
        [Tooltip("Open the next day as soon as one closes, without a planning period.")]
        [SerializeField] bool autoContinue;
        [Tooltip("Snow falls, melts and wears, and trails need enough of it (M10). Off: every trail is always well covered and groomed.")]
        [SerializeField] bool simulateSnow = true;

        readonly List<BusinessDay> _days = new List<BusinessDay>();
        PriceList _prices;
        Reputation _reputation;
        Awareness _awareness;
        ResortAppeal _appeal;
        List<ResortAppeal> _appeals;
        double _openShare;
        long _surveyed;
        SeasonPasses _passes;
        bool _held, _watching;
        readonly AssetRegister _assets = new AssetRegister();
        readonly Solvency _solvency = new Solvency();
        Bank _bank;
        bool _sandboxUsed;
        SeasonCalendar _calendar;
        WeatherSequence _weather;
        MountainOperations _operations;
        IMountainConditions _always;
        WeatherForecast _forecast;
        Func<int, DayWeather> _fixedWeather;
        DemandModifiers? _fixedModifiers;

        public SimulationClockDriver Clock { get => clock; set => clock = value; }
        public ResortGuests Guests { get => guests; set => guests = value; }
        public GuestTraffic Traffic { get => traffic; set => traffic = value; }
        public bool OpenAtStart { get => openAtStart; set => openAtStart = value; }
        public bool AutoContinue { get => autoContinue; set => autoContinue = value; }

        /// <summary>Whether the next day opens by itself once one has closed: not when the player has to decide something first.</summary>
        public bool OpensByItself => autoContinue && SeasonEnded == null && (Funds.Unlimited || _solvency.State == SolvencyState.Sound) && traffic.FacilityTool.FoodBlocker == null;

        /// <summary>The resort's cash and ledger: those the building tools spend from.</summary>
        public Funds Funds => traffic != null && traffic.FacilityTool != null ? traffic.FacilityTool.Funds : null;

        public EconomySettings Economy => Funds?.Settings;

        public DayPhase Phase { get; private set; } = DayPhase.Planning;

        /// <summary>The day being planned or run, from 1: the ledger's.</summary>
        public int Day => Funds != null ? Funds.Ledger.Day : 1;

        /// <summary>The prices for the next day that opens; change them at any time.</summary>
        public PriceList Prices => _prices ??= Economy.ReferencePrices.Copy();

        /// <summary>The prices of the day running (or the last one), locked when it opened; null before the first.</summary>
        public PriceList Posted { get; private set; }

        public Reputation Reputation => _reputation ??= new Reputation(Economy.Demand);

        /// <summary>Season passes: who holds one, what they cost and what they have earned (Step 8.4).</summary>
        public SeasonPasses Passes => _passes ??= new SeasonPasses(Economy.Passes, guests.Seed, Calendar);

        /// <summary>Which date each operating day is, and when the winters begin and end (Step 9.1).</summary>
        public SeasonCalendar Calendar => _calendar ??= new SeasonCalendar(Economy.Region.Season);

        /// <summary>Whether there is real snow (M10); set before the first day. Without it every trail is always groomed and nothing melts.</summary>
        public bool SimulateSnow { get => simulateSnow; set => simulateSnow = value; }

        /// <summary>
        /// The mountain by day and night: its snow and all that is done to it (M10). Null without <see cref="SimulateSnow"/> and until the map is up; the
        /// first winter begins when it is first asked for.
        /// </summary>
        public MountainOperations Operations
        {
            get
            {
                if (_operations != null || !simulateSnow || traffic == null || traffic.TrailTool == null || traffic.Terrain == null || traffic.Terrain.Query == null) return _operations;
                var query = traffic.Terrain.Query;
                _operations = new MountainOperations(Funds, traffic.TrailTool.Network, () => traffic.Graph, Garage(), query, query.HeightAt(traffic.Graph.Base.Point), Calendar, WeatherOfDate, traffic.Day.OpensAtHour, traffic.Terrain.Mountain?.ReservoirAt);
                _operations.StartSeason(Day);
                traffic.Mountain = _operations;
                return _operations;
            }
        }

        /// <summary>The snowcats park at the northwest corner of the base pad, beside the trails and out of the guests' way.</summary>
        MapPoint Garage()
        {
            var site = traffic.Terrain.Mountain?.BaseSite;
            return site != null ? new MapPoint(site.Pad.MinEast + 6.0, site.Pad.MaxNorth - 6.0) : traffic.Graph.Base.Point;
        }

        /// <summary>What the mountain is like now, for whatever draws it (M10, D109).</summary>
        public IMountainConditions Mountain => Operations ?? (_always ??= new SampleMountainConditions(traffic.TrailTool.Network, p => traffic.Terrain.Query.HeightAt(p)) { Everywhere = SnowCondition.Groomed });

        /// <summary>The winter the day being planned or run is in, from 1.</summary>
        public int Season => Calendar.SeasonOf(Day);

        /// <summary>
        /// The winter that has just ended, until the player goes on to the next one (<see cref="ContinueToNextSeason"/>); else null.
        /// Until then no day opens. The summer in between is skipped: nothing is earned, charged or owed for it, interest included.
        /// </summary>
        public SeasonSummary SeasonEnded { get; private set; }

        /// <summary>The finished season <paramref name="season"/> (or the current one so far) in figures; null before its first day is over.</summary>
        public SeasonSummary SummaryOf(int season) => SeasonSummary.Of(Calendar, season, _days, Funds.Ledger);

        /// <summary>
        /// Goes on to the next winter (Step 9.1): the resort, the cash, the loans, the reputation and everything built stay as they
        /// are; last winter's passes have run out and its snow is gone. False when no season has just ended.
        /// </summary>
        public bool ContinueToNextSeason()
        {
            if (SeasonEnded == null) return false;
            SeasonEnded = null;
            _operations?.StartSeason(Day);
            return true;
        }

        /// <summary>What the player built and what it is still worth (Step 8.8).</summary>
        public AssetRegister Assets => _assets;

        /// <summary>Borrowing and repaying (Step 8.10).</summary>
        public Bank Bank => _bank ??= new Bank(Funds);

        /// <summary>Whether the bills can be paid (Step 8.10): <see cref="Core.Economy.Solvency.State"/> is worst when the game is over.</summary>
        public Solvency Solvency => _solvency;

        public bool Bankrupt => _solvency.State == SolvencyState.Bankrupt;

        /// <summary>The cash that borrowing or selling buildings can still bring.</summary>
        public long WithinReach
        {
            get
            {
                long sellable = 0;
                var tool = traffic.FacilityTool;
                foreach (var site in tool.Plan.Sites)
                    if (tool.SaleBlocker(site) == null)
                        sellable += Funds.Ledger.BookOf(LedgerSource.Of(site));
                return Bank.WithinReach(sellable);
            }
        }

        /// <summary>What to know about cash below zero, or that it is about to be; null while all is well.</summary>
        public string CashWarning()
        {
            if (Funds.Unlimited) return null;
            string warning = _solvency.Describe(Funds.BalanceCents, WithinReach, Economy.Financing);
            if (warning != null || LastDay == null || Phase == DayPhase.Open) return warning;
            long bills = LastDay.Report.CashOutCents - LastDay.Report.CapitalCents - LastDay.Report.Of(LedgerCategory.LoanRepaid);
            return Funds.BalanceCents < bills ? "Cash is less than the last day's bills (" + Money.Format(bills) + "): the next day has to earn them." : null;
        }

        /// <summary>Where the resort stands against its first objective (Step 8.10), with the cash of this moment.</summary>
        public GoalStatus Goal => GoalStatus.Of(_days, Funds.BalanceCents, Funds.Ledger.DebtCents, Economy.Goal);

        /// <summary>The day the objective was reached, or 0. It is reached once and the game goes on.</summary>
        public int GoalMetOnDay { get; private set; }

        /// <summary>Whether the objective is judged: not once the sandbox was on.</summary>
        public bool GoalCounts => !_sandboxUsed && !Funds.Unlimited;

        /// <summary>Goes on without limits on spending or cash below zero (after a bankruptcy too). There is no way back but starting over.</summary>
        public void EnterSandbox()
        {
            _sandboxUsed = true;
            Funds.Unlimited = true;
        }

        /// <summary>Whether this scene can be loaded again: it has to be in the build's scene list, as the starter resort is.</summary>
        public bool CanStartOver => SceneUtility.GetBuildIndexByScenePath(gameObject.scene.path) >= 0;

        /// <summary>Starts the scenario from its beginning by loading the scene again.</summary>
        public void StartOver()
        {
            if (CanStartOver) SceneManager.LoadScene(gameObject.scene.path);
        }

        /// <summary>Set, every day has these instead of its own calendar and weather, and calm air (tests and trials that compare like with like).</summary>
        public DemandModifiers? FixedModifiers
        {
            get => _fixedModifiers;
            set
            {
                _fixedModifiers = value;
                WeatherChanged();
            }
        }

        /// <summary>
        /// What the calendar and the weather do to the demand of <paramref name="day"/> (Steps 9.5 and 9.8). The weather is known up to
        /// today; what it will do later the player is not told here.
        /// </summary>
        public DemandModifiers ModifiersOn(int day)
        {
            var impact = day <= Day ? ImpactOn(day) : (WeatherImpact?)null;
            if (!FixedModifiers.HasValue) return new DemandModifiers(BusyDay(day).Factor, impact?.Factor ?? ExpectedOn(day)?.Factor ?? 1.0);
            return impact?.Closed == true ? new DemandModifiers(FixedModifiers.Value.Calendar, 0.0) : FixedModifiers.Value;
        }

        /// <summary>What the weather of <paramref name="day"/> does to its demand, and whether it closes the resort (Step 9.8).</summary>
        public WeatherImpact ImpactOn(int day) => Economy.Weather.Of(WeatherOn(day), WeatherBefore(day));

        /// <summary>What the wind of <paramref name="day"/> will do to <paramref name="lift"/> while it is open (Step 9.8).</summary>
        public LiftWindDay WindOn(int day, BuiltLift lift) => LiftWindDay.Of(Economy.LiftWind, lift.Preset, GustsOf(WeatherOn(day)), traffic.Day.CloseSeconds);

        Func<double, double> GustsOf(DayWeather weather)
        {
            double opens = traffic.Day.OpensAtHour;
            return seconds => weather.GustAt(opens + seconds / 3600.0);
        }

        /// <summary>What kind of day it is: its weekday or holiday, and how busy that is (Step 9.5).</summary>
        public CalendarDay BusyDay(int day) => Economy.Region.BusyDays.On(Calendar.DateOf(day));

        /// <summary>Set, days have the weather this gives instead of the region's own (tests and trials that compare like with like).</summary>
        public Func<int, DayWeather> FixedWeather
        {
            get => _fixedWeather;
            set
            {
                _fixedWeather = value;
                WeatherChanged();
            }
        }

        void WeatherChanged()
        {
            _forecast = null;
            if (_days.Count == 0 && Phase == DayPhase.Planning) _operations?.StartSeason(Day); // the first winter with this weather from its start
        }

        /// <summary>
        /// What is known now about the weather of a day to come (Step 9.9): null for today and the past, which have their weather, beyond a week, and
        /// beyond the winter. Looking changes nothing.
        /// </summary>
        public DayForecast ExpectedOn(int day) => SeasonEnded != null ? null : (_forecast ??= new WeatherForecast(Economy.Forecast, Economy.Region.Climate, Economy.Weather, Calendar, guests.Seed, WeatherOn)).Of(Day, day);

        /// <summary>The weather of operating day <paramref name="day"/> (Step 9.7). For days still to come it is what will be: the player is only shown a forecast.</summary>
        public DayWeather WeatherOn(int day) => FixedWeather?.Invoke(day) ?? (FixedModifiers.HasValue ? DayWeather.Calm : Weather.On(day));

        /// <summary>What the player may count on for a day: its weather up to today, then the likeliest of the forecast (Step 9.9).</summary>
        public DayWeather LikelyOn(int day) => day <= Day ? WeatherOn(day) : ExpectedOn(day)?.Likely ?? WeatherOn(Day);

        /// <summary>The weather of the date before it, on a winter's first day too.</summary>
        public DayWeather WeatherBefore(int day) => FixedWeather?.Invoke(day - 1) ?? (FixedModifiers.HasValue ? DayWeather.Calm : Weather.Before(day));

        DayWeather WeatherOfDate(int day, int daysBefore) =>
            daysBefore <= 0 ? WeatherOn(day) : FixedWeather?.Invoke(day - daysBefore) ?? (FixedModifiers.HasValue ? DayWeather.Calm : Weather.Before(day, daysBefore));

        WeatherSequence Weather => _weather ??= new WeatherSequence(Economy.Region.Climate, guests.Seed, Calendar);

        /// <summary>The hour of the day (24 hours, with fractions).</summary>
        public double Hour => Phase == DayPhase.Planning && Operations != null ? Operations.HourOfDay : traffic.Day.OpensAtHour + (Phase == DayPhase.Open ? traffic.ServiceSeconds / 3600.0 : 0.0);

        /// <summary>The weather of the date it is now: in the evening still that of the day that has ended.</summary>
        public DayWeather WeatherNow => Phase == DayPhase.Planning && Operations != null ? Operations.Weather : WeatherOn(SeasonEnded != null ? Day - 1 : Day);

        /// <summary>The day the player plans: this one until it opens, then the next.</summary>
        public int PlannedDay => Phase == DayPhase.Open ? Day + 1 : Day;

        /// <summary>The forecast the day running (or the last one) opened with; null before the first.</summary>
        public DemandForecast TodaysForecast { get; private set; }

        /// <summary>Every finished day, in order.</summary>
        public IReadOnlyList<BusinessDay> Days => _days;

        public BusinessDay LastDay => _days.Count > 0 ? _days[_days.Count - 1] : null;

        /// <summary>Raised when a day has opened, and when one has closed.</summary>
        public event Action<ResortBusiness> PhaseChanged;

        /// <summary>How much faster than a day of skiing the night goes by at the same speed: at 100× it takes a minute.</summary>
        public const double NightPace = 10.0;

        /// <summary>
        /// Whether hours without guests lie ahead of the next opening: the evening and the night, or a day the weather keeps the resort shut. The player
        /// watches them (<see cref="TimePasses"/>), skips them (<see cref="SkipToMorning"/>) or just opens the next day: the snow, the water and the bill
        /// come out the same.
        /// </summary>
        public bool IsNight => Phase == DayPhase.Planning && SeasonEnded == null && Operations != null && Operations.Hours < Operations.OpeningOf(Day);

        /// <summary>Whether time passes now, by day or by night; set it to stop the clock or let it go on.</summary>
        public bool TimePasses
        {
            get => Phase == DayPhase.Open ? clock != null && !clock.IsPaused : _watching && IsNight;
            set
            {
                if (Phase == DayPhase.Planning) _watching = value && IsNight && MayOpen;
                else if (clock != null && value) clock.Resume();
                else if (clock != null) clock.Pause();
            }
        }

        /// <summary>Whether there are lifts and trails enough, but every trail is closed now (Step 10.9): the resort cannot open like this.</summary>
        public bool NoTrailOpen => Operations != null && traffic.AllTrailsClosed;

        /// <summary>Raised when the player has let the night pass: it is opening time.</summary>
        public event Action<ResortBusiness> MorningCame;

        /// <summary>Goes to the next opening at once; false when it is that late already, or a bill is overdue.</summary>
        public bool SkipToMorning()
        {
            if (!PassNight(double.PositiveInfinity)) return false;
            MorningCame?.Invoke(this);
            return true;
        }

        /// <summary>Works through the night up to <paramref name="hours"/> (of <see cref="MountainOperations.Hours"/>). Its bill comes in the morning; true then.</summary>
        public bool PassNight(double hours)
        {
            if (!IsNight || !MayOpen) return false;
            _operations.RunTo(Math.Min(hours, _operations.OpeningOf(Day)));
            if (IsNight) return false;
            _operations.Pay("night", 0.0);
            _watching = false;
            return true;
        }

        /// <summary>The visitors to expect on the day being planned, at the planned prices with what is open now.</summary>
        public DemandForecast Forecast() => ForecastFor(PlannedDay);

        /// <summary>The same for any day from now on, as if nothing but the date changed until then (Step 9.5).</summary>
        public DemandForecast ForecastFor(int day)
        {
            _ = Operations; // the snow decides what is open
            var offer = traffic.Offer();
            return DemandModel.Forecast(offer, Prices, Reputation.Score, Economy, ModifiersOn(day), PassForecastFor(day, offer), OrdinaryDemand);
        }

        /// <summary>
        /// What draws guests to the resort with everything it has running, and the demand that belongs to it once it is known (Step 9.6).
        /// </summary>
        public ResortAppeal Appeal
        {
            get
            {
                Survey();
                return _appeal;
            }
        }

        /// <summary>How far word of what there is has got around (Step 9.6).</summary>
        public Awareness Awareness => _awareness ??= new Awareness(Economy.Region.Market.StartingDemand, Economy.Region.Appeal.AwarenessShare);

        /// <summary>
        /// The part of the demand that what is open now can hold on to (0–1): a lift or a lodge closed by the player keeps guests away
        /// at once, not a fifth more each day (Step 9.6).
        /// </summary>
        public double OpenShare
        {
            get
            {
                Survey();
                return _openShare;
            }
        }

        /// <summary>Guests on an ordinary day with what is open now (Step 9.6).</summary>
        public double OrdinaryDemand => Awareness.Demand * OpenShare;

        /// <summary>The appeal at the end of a finished day, that of the inherited resort for day 0, and of now for a day that is not over.</summary>
        public ResortAppeal AppealAfter(int day) => day < Appeals.Count ? Appeals[Math.Max(0, day)] : Appeal;

        List<ResortAppeal> Appeals => _appeals ??= new List<ResortAppeal> { ResortAppeal.Of(Economy.Region.Appeal.Reference, Economy.Region.Appeal, Economy.Region.Market) };

        /// <summary>Looks at the resort again when something was built, torn down, opened or closed.</summary>
        void Survey()
        {
            _ = Operations;
            long stamp = traffic.MeasureStamp();
            if (_appeal != null && stamp == _surveyed) return;
            _surveyed = stamp;
            var region = Economy.Region;
            _appeal = ResortAppeal.Of(traffic.Measure(true), region.Appeal, region.Market);
            double open = ResortAppeal.Of(traffic.Measure(false), region.Appeal, region.Market).Target;
            _openShare = _appeal.Target > 0.0 ? Math.Min(1.0, open / _appeal.Target) : 0.0;
        }

        /// <summary>Sets the next day's ticket price, whole dollars from 0 (a free day) to the highest allowed; returns the price set.</summary>
        public long SetTicketPrice(long dollars) => Prices.TicketDollars = Math.Clamp(dollars, 0, Economy.HighestPrices.TicketDollars);

        /// <summary>Sets the price of a season pass from the next day on; passes sold already keep theirs. Returns the price set.</summary>
        public long SetPassPrice(long dollars) => Prices.PassDollars = Math.Clamp(dollars, 0, Economy.HighestPrices.PassDollars);

        /// <summary>Sets the price of a meal at every restaurant from the next day on; returns the price set.</summary>
        public long SetMealPrice(long dollars) => Prices.MealDollars = Math.Clamp(dollars, 0, Economy.HighestPrices.MealDollars);

        /// <summary>Sets the price of a rental set from the next day on (Step 8.6); returns the price set.</summary>
        public long SetRentalPrice(long dollars) => Prices.RentalDollars = Math.Clamp(dollars, 0, Economy.HighestPrices.RentalDollars);

        /// <summary>Sets the fee for a car's day in any lot from the next day on (Step 8.6), 0 for free parking; returns the fee set.</summary>
        public long SetParkingFee(long dollars) => Prices.ParkingDollars = Math.Clamp(dollars, 0, Economy.HighestPrices.ParkingDollars);

        /// <summary>The pass sales and passholder visits to expect at the planned prices.</summary>
        public PassForecast PassForecast() => PassForecastFor(PlannedDay, traffic.Offer());

        PassForecast PassForecastFor(int day, ResortOffer offer) => Passes.Forecast(day, offer, Prices, Reputation.Score, Economy, ModifiersOn(day), Crowd);

        /// <summary>The resort's ordinary demand against that of the one the player took over (Step 9.4).</summary>
        double Crowd => OrdinaryDemand / Economy.Region.Market.StartingDemand;

        /// <summary>Holds the resort in its planning period until the first day is opened.</summary>
        public void Hold()
        {
            if (_held || traffic == null) return;
            _held = true;
            if (Phase == DayPhase.Open) return;
            traffic.EndDay();
            if (clock != null) clock.Pause();
        }

        /// <summary>Whether no bill is overdue: until it is paid no day opens and no night passes.</summary>
        bool MayOpen => Funds.Unlimited || _solvency.MayOpen(Funds.BalanceCents, WithinReach);

        /// <summary>
        /// Opens the day: locks the planned prices, draws the day's visitors from the demand they make and starts the clock at
        /// opening. False while a day is running, while bills are overdue, after a bankruptcy (Step 8.10), or between two winters
        /// until the player goes on (Step 9.1). A day the weather keeps the resort closed (Step 9.8), or without a trail that may open (Step 10.9), is over at once, without guests.
        /// </summary>
        public bool OpenDay()
        {
            if (Phase == DayPhase.Open || SeasonEnded != null || traffic == null || guests == null || Funds == null) return false;
            _sandboxUsed |= Funds.Unlimited;
            if (!MayOpen) return false;
            PassNight(double.PositiveInfinity);
            _held = true;
            var mountain = Operations;
            var economy = Economy;
            traffic.FacilityTool.Plan.OpenDay(); // buildings the owner opened or closed
            Posted = Prices.Copy();
            guests.Settings.Needs.Prices = Posted;
            guests.Settings.Needs.ReferencePrices = economy.ReferencePrices;
            int day = Day;
            TodaysForecast = Forecast();
            int passholders = Passes.OpenDay(day, TodaysForecast.Offer, Posted, Reputation.Score, economy, Funds.Ledger, TodaysForecast.Modifiers, Crowd, DemandModel.Swing(guests.Seed, day, economy.Demand));
            int visitors = DemandModel.Visitors(TodaysForecast, guests.Seed, day, economy.Demand, passholders);
            guests.StartDay(day, new VisitorDay(visitors, passholders, Posted.TicketDollars, Posted.RentalDollars, economy.ReferencePrices.TicketDollars, economy.LunchMoneyDollars, TodaysForecast.RenterFactor));
            var weather = WeatherOn(day);
            traffic.SetWind(GustsOf(weather), economy.LiftWind);
            traffic.StartDay();
            bool shut = ImpactOn(day).Closed || NoTrailOpen;
            ChargeTheDay(0.0, shut);
            if (shut)
            {
                // Nobody drives up and no rope turns: the upkeep is owed, the passes earn their day, the interest runs.
                Settle(traffic.Visitors(), 0.0, true);
                return true;
            }

            if (mountain == null) OperatingExpenses.ChargeGrooming(Trails, traffic.OpenTrails(), Funds, 0.0); // else the snowcats have been paid for
            else mountain.GuestsHere = true;
            Phase = DayPhase.Open;
            if (clock != null)
            {
                clock.StartDay();
                clock.Resume();
            }

            PhaseChanged?.Invoke(this);
            return true;
        }

        /// <summary>
        /// Closes the day once the last guest has gone: the reputation takes in what they thought, the day joins the history and
        /// the ledger moves on to the next one. Each day closes once; false when none is over.
        /// </summary>
        public bool CloseDay()
        {
            if (Phase != DayPhase.Open || !traffic.DayOver) return false;
            Settle(traffic.Visitors(), traffic.ServiceSeconds, false);
            return true;
        }

        /// <summary>The evening's accounts of a day that ran, or of one the weather or the snow kept <paramref name="shut"/>.</summary>
        void Settle(VisitorStats visitors, double seconds, bool shut)
        {
            ChargeTheDay(seconds, shut);
            OperatingExpenses.ChargeLiftRunning(Lifts, Funds, seconds);
            if (Operations != null)
            {
                Operations.Pay("day", seconds);
                Operations.GuestsHere = false;
            }

            _assets.CloseDay(Funds.Ledger, Economy, Stands, seconds);
            Passes.CloseDay(Day, Funds.Ledger);
            Bank.CloseDay(seconds);
            Reputation.EndDay(visitors.Opinions);
            Awareness.EndDay(Appeal.Target);
            Appeals.Add(Appeal);
            _days.Add(new BusinessDay(Day, Posted, TodaysForecast, visitors, Reputation.Score, Passes.SoldToday, Passes.Holders,
                FinancialReport.Of(Funds.Ledger, Day, Day))
            {
                Weather = WeatherOn(Day),
                Impact = ImpactOn(Day),
                Closure = !shut ? DayClosure.None : ImpactOn(Day).Closed ? DayClosure.Weather : DayClosure.NoTrail,
                HeldHours = Lifts.Sum(l => l.Operation.HeldSeconds) / 3600.0,
                SlowHours = Lifts.Sum(l => l.Operation.SlowSeconds) / 3600.0,
            });
            traffic.EndDay();
            Phase = DayPhase.Planning;
            if (clock != null) clock.Pause();
            _sandboxUsed |= Funds.Unlimited;
            if (!Funds.Unlimited) _solvency.EndDay(Funds.BalanceCents, WithinReach, Economy.Financing);
            if (GoalMetOnDay == 0 && GoalCounts && Goal.Met) GoalMetOnDay = Day;
            if (Calendar.IsLastOfSeason(Day)) SeasonEnded = SummaryOf(Calendar.SeasonOf(Day));
            Funds.Ledger.StartDay(Day + 1);
            PhaseChanged?.Invoke(this);
            if (OpensByItself) OpenDay();
        }

        /// <summary>The accounts of a period (Step 8.9), read from the ledger; null when no day of it is finished yet.</summary>
        public FinancialReport Report(ReportPeriod period)
        {
            var ledger = Funds.Ledger;
            if (period == ReportPeriod.Today) return FinancialReport.Of(ledger, Day, Day);
            if (LastDay == null) return null;
            int last = LastDay.Day;
            return FinancialReport.Of(ledger, period switch
            {
                ReportPeriod.LastDay => last,
                ReportPeriod.Week => Math.Max(1, last - 6),
                ReportPeriod.Month => Calendar.FirstOfMonth(last),
                ReportPeriod.Season => Calendar.FirstDayOf(Calendar.SeasonOf(last)),
                _ => 1,
            }, last);
        }

        IReadOnlyList<BuiltLift> Lifts => traffic.LiftTool != null ? traffic.LiftTool.Lifts.Lifts : Array.Empty<BuiltLift>();
        IReadOnlyList<BuiltTrail> Trails => traffic.TrailTool != null ? traffic.TrailTool.Network.Trails : Array.Empty<BuiltTrail>();

        /// <summary>Whether what was paid for is still there.</summary>
        bool Stands(LedgerSource source) => source.Kind switch
        {
            LedgerSourceKind.Facility => traffic.FacilityTool.Plan.Find(source.Id) != null,
            LedgerSourceKind.Lift => traffic.LiftTool != null && traffic.LiftTool.Lifts.Find(source.Id) != null,
            LedgerSourceKind.Trail or LedgerSourceKind.Snowmaking => traffic.TrailTool != null && traffic.TrailTool.Network.Find(source.Id) != null,
            _ => true,
        };

        /// <summary>
        /// The day's fixed costs (Steps 8.7, 8.8): facilities, lift and trail upkeep and overhead. All of them at opening, and at
        /// closing those of what was built or enlarged meanwhile.
        /// </summary>
        void ChargeTheDay(double seconds, bool shut)
        {
            var tool = traffic.FacilityTool;
            OperatingExpenses.ChargeFacilities(tool.Plan, Funds, tool.TicketWindows.Operations, tool.Restaurants.Settings, seconds, shut);
            OperatingExpenses.ChargeUpkeep(Lifts, Trails, Funds, seconds);
        }

        /// <summary>Runs one whole day at once without the clock (tests and simulations), going on to the next winter when one has ended; returns it.</summary>
        public BusinessDay RunDay(long ticksPerStep = 3000)
        {
            bool auto = autoContinue;
            autoContinue = false;
            ContinueToNextSeason();
            if (Phase == DayPhase.Planning && !OpenDay()) throw new InvalidOperationException("The day cannot be opened.");
            if (Phase == DayPhase.Open) // else the weather kept the resort closed and the day is over already
            {
                while (!traffic.DayOver) traffic.AdvanceTicks(ticksPerStep);
                CloseDay();
            }

            autoContinue = auto;
            return LastDay;
        }

        void OnDestroy() => _operations?.Dispose();

        void Awake() => Hold();

        void Start() => Hold();

        void Update()
        {
            if (traffic == null) return;
            if (Phase == DayPhase.Open)
            {
                CloseDay();
                return;
            }

            if (_watching && PassNight(_operations.Hours + Time.unscaledDeltaTime * (clock != null ? clock.Speed : 1.0) * NightPace / 3600.0)) MorningCame?.Invoke(this);
            if (openAtStart && _days.Count == 0 && ResortReady() && traffic.Offer().Skiable) OpenDay();
        }

        /// <summary>Whether the map is up and what the scene builds on it stands.</summary>
        bool ResortReady()
        {
            var terrain = traffic.Terrain;
            if (terrain == null || terrain.Query == null || traffic.FacilityTool == null) return false;
            var builder = terrain.GetComponent<DemoResortBuilder>();
            return builder == null || !builder.isActiveAndEnabled || !builder.BuildOnStart || !terrain.Mountain.IsDemo || builder.LastReport != null;
        }
    }
}
