using System;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;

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

    /// <summary>What a kind of facility costs to build and to run for a day, whole dollars.</summary>
    public sealed class FacilityCost
    {
        public FacilityCost(long buildDollars, long dailyDollars = 0)
        {
            BuildDollars = buildDollars;
            DailyDollars = dailyDollars;
        }

        public long BuildDollars { get; set; }

        /// <summary>A day open: wages and energy together (wages are never a separate cost, owner 2026-12-28).</summary>
        public long DailyDollars { get; set; }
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

        /// <summary>The season, how passes sell and how often their holders come (Step 8.4).</summary>
        public SeasonPassSettings Passes { get; set; } = new SeasonPassSettings();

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

        /// <summary>Costs by <see cref="FacilityKind"/> (lodge, ticket office, rental shop, restaurant, parking lot).</summary>
        public FacilityCost[] Facilities { get; set; } =
        {
            new FacilityCost(150_000, 400),
            new FacilityCost(15_000),
            new FacilityCost(35_000),
            new FacilityCost(60_000, 250),
            new FacilityCost(20_000),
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
            if (Passes == null) throw new ArgumentException("Season pass settings are needed.");
            Passes.Validate();
            if (IngredientDollars < 0) throw new ArgumentException("Ingredients must not cost less than nothing.");
            if (RentalUpkeepDollars < 0) throw new ArgumentException("Rental upkeep must not cost less than nothing.");
            if (LunchMoneyDollars < 0) throw new ArgumentException("Lunch money must not be negative.");
            if (Lifts == null || Trails == null) throw new ArgumentException("Lift and trail costs are needed.");
            Lifts.Validate();
            Trails.Validate();
            if (Facilities == null || Facilities.Length != FacilityCatalog.Count) throw new ArgumentException("A cost is needed for each of the " + FacilityCatalog.Count + " facility kinds.");
            for (int i = 0; i < Facilities.Length; i++)
                if (Facilities[i] == null || Facilities[i].BuildDollars < 0 || Facilities[i].DailyDollars < 0)
                    throw new ArgumentException("The " + FacilityCatalog.Get((FacilityKind)i).Name.ToLowerInvariant() + " needs costs that are not negative.");
        }
    }
}
