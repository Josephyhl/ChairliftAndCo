using System;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// What the resort charges its guests, whole dollars (Step 8.0, D83). The one place a price is kept: the defaults here are
    /// the design's reference prices, and guests, services and demand all read the list in force.
    /// </summary>
    public sealed class PriceList
    {
        /// <summary>A day ticket (the design's reference price).</summary>
        public long TicketDollars { get; set; } = 75;

        /// <summary>A season pass: six day tickets at the reference prices.</summary>
        public long PassDollars { get; set; } = 450;

        /// <summary>A day's ski or board set.</summary>
        public long RentalDollars { get; set; } = 40;

        /// <summary>A meal at any restaurant of the resort.</summary>
        public long MealDollars { get; set; } = 20;

        /// <summary>A car's day in a parking lot; 0 is free parking.</summary>
        public long ParkingDollars { get; set; } = 0;

        public PriceList Copy() => (PriceList)MemberwiseClone();

        public void Validate()
        {
            if (TicketDollars < 0 || PassDollars < 0 || RentalDollars < 0 || MealDollars < 0 || ParkingDollars < 0) throw new ArgumentException("Prices must not be negative.");
        }
    }

    /// <summary>
    /// One size of a kind of facility (Step 8.7): what it costs to reach, what it adds, and its day. The wages of its automatic
    /// staff come on top by head count (<see cref="EconomySettings.WageDollars"/>), always as part of the facility's daily cost.
    /// </summary>
    public sealed class FacilityLevel
    {
        public FacilityLevel(string name, long upgradeDollars, long fixedDollars, long runningDollars, FacilityCapacity adds = default)
        {
            Name = name;
            UpgradeDollars = upgradeDollars;
            FixedDollars = fixedDollars;
            RunningDollars = runningDollars;
            Adds = adds;
        }

        /// <summary>"Small", "Medium", "Large".</summary>
        public string Name { get; set; }

        /// <summary>Paid once to enlarge the facility from the size before; 0 for the first size (it is built).</summary>
        public long UpgradeDollars { get; set; }

        /// <summary>Upkeep, insurance and heating for a day, open or closed.</summary>
        public long FixedDollars { get; set; }

        /// <summary>Energy and supplies of a day open.</summary>
        public long RunningDollars { get; set; }

        /// <summary>Capacity on top of the size before; nothing for the first size (its figures are the kind's own).</summary>
        public FacilityCapacity Adds { get; set; }
    }

    /// <summary>What a kind of facility costs to build, and its sizes from small to large (Step 8.7).</summary>
    public sealed class FacilityCost
    {
        public FacilityCost(long buildDollars, params FacilityLevel[] levels)
        {
            BuildDollars = buildDollars;
            Levels = levels;
        }

        public long BuildDollars { get; set; }
        public FacilityLevel[] Levels { get; set; }

        /// <summary>Size <paramref name="level"/>, from 1.</summary>
        public FacilityLevel At(int level) => Levels[level - 1];
    }

    /// <summary>Borrowing, short cash and selling buildings (Step 8.10). Gameplay defaults; every one can be changed.</summary>
    public sealed class FinancingSettings
    {
        /// <summary>What the bank lends a resort that has built nothing yet.</summary>
        public long CreditDollars { get; set; } = 75_000;

        /// <summary>And this share of what the player's lifts, trails and buildings are still worth.</summary>
        public double CreditShare { get; set; } = 0.5;

        /// <summary>Interest a day on what is owed at closing, as a share: 0.3 % a day is $30 on $10,000.</summary>
        public double DailyInterest { get; set; } = 0.003;

        /// <summary>Interest a day on cash below zero at closing: dearer than a loan, so borrowing in time pays.</summary>
        public double OverdraftInterest { get; set; } = 0.01;

        /// <summary>What a building the player built sells for, as a share of what it is still worth.</summary>
        public double SaleShare { get; set; } = 0.5;

        /// <summary>Days in a row that may close below zero before the bills must be paid: one leaves a planning period and a day to recover.</summary>
        public int GraceDays { get; set; } = 1;

        public void Validate()
        {
            if (CreditDollars < 0) throw new ArgumentException("The credit limit must not be negative.");
            foreach (double share in new[] { CreditShare, SaleShare })
                if (!(share >= 0.0 && share <= 1.0)) throw new ArgumentException("Credit and sale shares are between 0 and 1.");
            foreach (double rate in new[] { DailyInterest, OverdraftInterest })
                if (!(rate >= 0.0 && rate <= 1.0)) throw new ArgumentException("Interest a day is between 0 and 1.");
            if (GraceDays < 0) throw new ArgumentException("The days of grace must not be negative.");
        }
    }

    /// <summary>The first objective (design §2, Step 8.10): what the last few operating days have to show together.</summary>
    public sealed class GoalSettings
    {
        /// <summary>Operating days in a row that are judged together.</summary>
        public int Days { get; set; } = 7;

        /// <summary>Their operating profit together must be more than this.</summary>
        public long ProfitDollars { get; set; } = 0;

        /// <summary>Cash at the end, less what is owed to the bank: a loan does not reach the goal.</summary>
        public long CashDollars { get; set; } = 50_000;

        /// <summary>Mean satisfaction of all guests who left in those days, 0–100.</summary>
        public double Satisfaction { get; set; } = 75.0;

        public void Validate()
        {
            if (Days < 1) throw new ArgumentException("The goal needs at least one day.");
            if (!(Satisfaction >= 0.0 && Satisfaction <= 100.0)) throw new ArgumentException("The goal's satisfaction is in 0–100.");
        }
    }

    /// <summary>
    /// The economic balance of a game in one place (Step 8.0, D83): starting cash, reference prices, and what building, food and
    /// running the resort cost. Everything that moves money reads it through <see cref="Funds.Settings"/>; no other class
    /// keeps a price or a cost. All figures are gameplay defaults, not industry figures, and every one can be changed.
    /// </summary>
    public sealed class EconomySettings
    {
        /// <summary>The scenario's available cash (design §2).</summary>
        public const long DefaultStartingCash = 50_000;

        public long StartingCashDollars { get; set; } = DefaultStartingCash;

        /// <summary>The reference prices: what a new game charges, and what demand compares the player's prices with.</summary>
        public PriceList ReferencePrices { get; set; } = new PriceList();

        /// <summary>
        /// The most the player can ask (the least is 0: free). A ticket stops where its price factor reaches the least it can be:
        /// beyond that a dearer ticket would lose nobody.
        /// </summary>
        public PriceList HighestPrices { get; set; } = new PriceList { TicketDollars = 220, PassDollars = 1_500, RentalDollars = 150, MealDollars = 80, ParkingDollars = 50 };

        /// <summary>How many visitors come, by what is open, the price and the reputation (Step 8.3).</summary>
        public DemandSettings Demand { get; set; } = new DemandSettings();

        /// <summary>Where the map is and when its ski season runs (M9).</summary>
        public ResortRegion Region { get; set; } = new ResortRegion();

        /// <summary>What the weather does to the demand, and when it closes the resort (Step 9.8).</summary>
        public WeatherEffects Weather { get; set; } = new WeatherEffects();

        /// <summary>What the wind does to each kind of lift (Step 9.8).</summary>
        public LiftWindSettings LiftWind { get; set; } = new LiftWindSettings();

        /// <summary>How far ahead the weather is forecast, and how surely (Step 9.9).</summary>
        public ForecastSettings Forecast { get; set; } = new ForecastSettings();

        /// <summary>How snow falls, melts and wears, and how much of it a trail needs (M10).</summary>
        public SnowSettings Snow { get; set; } = new SnowSettings();

        /// <summary>What snow guns and the reservoir do and cost (Steps 10.5 and 10.6).</summary>
        public SnowmakingSettings Snowmaking { get; set; } = new SnowmakingSettings();

        /// <summary>What snowcats do and cost (Step 10.7).</summary>
        public GroomingSettings Grooming { get; set; } = new GroomingSettings();

        /// <summary>How passes sell and how often their holders come (Step 8.4).</summary>
        public SeasonPassSettings Passes { get; set; } = new SeasonPassSettings();

        /// <summary>What the bank lends and what happens when cash runs out (Step 8.10).</summary>
        public FinancingSettings Financing { get; set; } = new FinancingSettings();

        /// <summary>The first objective (Step 8.10).</summary>
        public GoalSettings Goal { get; set; } = new GoalSettings();

        /// <summary>Ingredients of one prepared meal.</summary>
        public long IngredientDollars { get; set; } = 7;

        /// <summary>Tuning and wear of a ski or board set each time it comes back (Step 8.6).</summary>
        public long RentalUpkeepDollars { get; set; } = 5;

        /// <summary>
        /// What each visitor brings for lunch on top of its profile's budget (Step 8.5). With it most can pay the reference price
        /// after ticket and gear, so the meal price decides who eats more than empty pockets do.
        /// </summary>
        public long LunchMoneyDollars { get; set; } = 30;

        /// <summary>Lift construction and upkeep.</summary>
        public LiftCostSettings Lifts { get; set; } = new LiftCostSettings();

        /// <summary>Trail construction and upkeep.</summary>
        public TrailCostSettings Trails { get; set; } = new TrailCostSettings();

        /// <summary>
        /// The resort's own fixed costs each day (Step 8.8): administration, insurance, the access road. $2,500 until the M9 gate; with twice the
        /// guests of M8 and a winter twice as long, $6,000 keeps what the inherited resort earns on an average day where it was (D106).
        /// </summary>
        public long OverheadDollars { get; set; } = 6_000;

        /// <summary>
        /// The part of all fixed costs that is owed on a day before the season's opening (D116): the overhead and the upkeep of closed buildings, lifts and trails.
        /// Hardly anybody works yet, and a new game has to come through a whole November without a guest.
        /// </summary>
        public double PreseasonCostShare { get; set; } = 0.05;

        /// <summary>What is owed before the opening of a daily cost of <paramref name="dollars"/>, whole dollars.</summary>
        public long BeforeOpening(long dollars) => (long)Math.Round(dollars * PreseasonCostShare, MidpointRounding.AwayFromZero);

        /// <summary>Operating days over which a lift, a trail or a facility built by the player loses its price (Step 8.8); a winter has about 126.</summary>
        public int LiftLifeDays { get; set; } = 600;

        public int TrailLifeDays { get; set; } = 900;
        public int FacilityLifeDays { get; set; } = 900;

        public int LifeDaysOf(LedgerSourceKind kind) => kind == LedgerSourceKind.Lift ? LiftLifeDays : kind == LedgerSourceKind.Trail ? TrailLifeDays : FacilityLifeDays;

        /// <summary>One employee's day (Step 8.7). Staff come with each facility's size and are paid through its daily cost: nobody is hired and there is no payroll.</summary>
        public long WageDollars { get; set; } = 120;

        /// <summary>Costs and sizes by <see cref="FacilityKind"/> (lodge, ticket office, rental shop, restaurant, parking lot).</summary>
        public FacilityCost[] Facilities { get; set; } =
        {
            new FacilityCost(150_000,
                new FacilityLevel("Small", 0, 250, 250),
                new FacilityLevel("Medium", 30_000, 330, 350, new FacilityCapacity(seats: 48, kitchenStations: 2, ticketServers: 1, rentalCounters: 1, rentalSets: 30)),
                new FacilityLevel("Large", 45_000, 420, 450, new FacilityCapacity(seats: 48, kitchenStations: 2, ticketServers: 1, rentalCounters: 1, rentalSets: 30))),
            new FacilityCost(15_000,
                new FacilityLevel("Small", 0, 40, 60),
                new FacilityLevel("Medium", 8_000, 50, 90, new FacilityCapacity(ticketServers: 4)),
                new FacilityLevel("Large", 12_000, 60, 120, new FacilityCapacity(ticketServers: 4))),
            new FacilityCost(35_000,
                new FacilityLevel("Small", 0, 80, 60),
                new FacilityLevel("Medium", 20_000, 110, 90, new FacilityCapacity(rentalCounters: 2, rentalSets: 80)),
                new FacilityLevel("Large", 28_000, 140, 120, new FacilityCapacity(rentalCounters: 2, rentalSets: 100))),
            new FacilityCost(60_000,
                new FacilityLevel("Small", 0, 100, 120),
                new FacilityLevel("Medium", 25_000, 130, 170, new FacilityCapacity(seats: 32, kitchenStations: 2)),
                new FacilityLevel("Large", 30_000, 160, 220, new FacilityCapacity(seats: 32, kitchenStations: 2))),
            new FacilityCost(20_000,
                new FacilityLevel("Small", 0, 60, 40),
                new FacilityLevel("Medium", 10_000, 80, 60, new FacilityCapacity(parkingSpaces: 100)),
                new FacilityLevel("Large", 10_000, 100, 80, new FacilityCapacity(parkingSpaces: 100))),
        };

        public FacilityCost Of(FacilityKind kind) => Facilities[(int)kind];

        /// <summary>Throws <see cref="ArgumentException"/> naming the first invalid value.</summary>
        public void Validate()
        {
            if (StartingCashDollars < 0) throw new ArgumentException("Starting cash must not be negative.");
            if (ReferencePrices == null) throw new ArgumentException("Reference prices are needed.");
            ReferencePrices.Validate();
            if (HighestPrices == null) throw new ArgumentException("Highest prices are needed.");
            HighestPrices.Validate();
            if (ReferencePrices.TicketDollars == 0) throw new ArgumentException("The reference ticket price must be positive: demand compares prices with it.");
            if (Demand == null) throw new ArgumentException("Demand settings are needed.");
            Demand.Validate();
            if (ReferencePrices.PassDollars == 0) throw new ArgumentException("The reference pass price must be positive: pass sales compare prices with it.");
            if (Region == null) throw new ArgumentException("A region is needed.");
            Region.Validate();
            if (Weather == null || LiftWind == null) throw new ArgumentException("The weather needs its effects on demand and lifts.");
            Weather.Validate();
            LiftWind.Validate();
            if (Forecast == null) throw new ArgumentException("Forecast settings are needed.");
            Forecast.Validate();
            if (Snow == null) throw new ArgumentException("Snow settings are needed.");
            Snow.Validate();
            if (Snowmaking == null) throw new ArgumentException("Snowmaking settings are needed.");
            Snowmaking.Validate();
            if (Grooming == null) throw new ArgumentException("Grooming settings are needed.");
            Grooming.Validate();
            if (Passes == null) throw new ArgumentException("Season pass settings are needed.");
            Passes.Validate();
            if (Financing == null || Goal == null) throw new ArgumentException("Financing and goal settings are needed.");
            Financing.Validate();
            Goal.Validate();
            if (IngredientDollars < 0) throw new ArgumentException("Ingredients must not cost less than nothing.");
            if (RentalUpkeepDollars < 0) throw new ArgumentException("Rental upkeep must not cost less than nothing.");
            if (LunchMoneyDollars < 0) throw new ArgumentException("Lunch money must not be negative.");
            if (Lifts == null || Trails == null) throw new ArgumentException("Lift and trail costs are needed.");
            Lifts.Validate();
            Trails.Validate();
            if (Facilities == null || Facilities.Length != FacilityCatalog.Count) throw new ArgumentException("A cost is needed for each of the " + FacilityCatalog.Count + " facility kinds.");
            if (OverheadDollars < 0) throw new ArgumentException("Overhead must not be negative.");
            if (!(PreseasonCostShare >= 0.0 && PreseasonCostShare <= 1.0)) throw new ArgumentException("What is owed before the opening is a share between 0 and 1.");
            if (LiftLifeDays < 1 || TrailLifeDays < 1 || FacilityLifeDays < 1) throw new ArgumentException("A useful life is at least one day.");
            if (WageDollars < 0) throw new ArgumentException("Wages must not be negative.");
            for (int i = 0; i < Facilities.Length; i++)
            {
                string name = "The " + FacilityCatalog.Get((FacilityKind)i).Name.ToLowerInvariant();
                var f = Facilities[i];
                if (f == null || f.BuildDollars < 0) throw new ArgumentException(name + " needs costs that are not negative.");
                if (f.Levels == null || f.Levels.Length == 0) throw new ArgumentException(name + " needs a first size.");
                for (int k = 0; k < f.Levels.Length; k++)
                {
                    var l = f.Levels[k];
                    if (l == null || string.IsNullOrWhiteSpace(l.Name) || l.UpgradeDollars < 0 || l.FixedDollars < 0 || l.RunningDollars < 0 || l.Adds.IsNegative)
                        throw new ArgumentException(name + "'s size " + (k + 1) + " needs a name, and costs and capacity that are not negative.");
                }
            }
        }
    }
}
