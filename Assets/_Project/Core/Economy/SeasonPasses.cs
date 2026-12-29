using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Seasons;

namespace ChairliftCo.Core.Economy
{
    /// <summary>How season passes sell and how often their holders come (Step 8.4). Gameplay defaults, all configurable.</summary>
    public sealed class SeasonPassSettings
    {
        /// <summary>Holders a new game starts with: their passes were sold, and paid for, before the player came.</summary>
        public int InheritedHolders { get; set; } = 40;

        /// <summary>Passes sold on a season's first day at the reference prices and a neutral reputation; fewer as the season runs out.</summary>
        public double SalesPerDay { get; set; } = 3.0;

        /// <summary>
        /// Days of skiing that make a pass worth its price, those of a winter that opens around Thanksgiving; in a shorter season all of its days. Whoever
        /// opens later sells fewer (Step 10.13).
        /// </summary>
        public int FullSeasonDays { get; set; } = 130;

        /// <summary>How strongly sales fall as a pass gets dearer: sales × (price ÷ fair price)^−elasticity.</summary>
        public double PriceElasticity { get; set; } = 1.5;

        /// <summary>Share of the holders who buy again when a new season starts, at a fair price and a neutral reputation.</summary>
        public double RenewalShare { get; set; } = 0.6;

        /// <summary>Share of the holders who come on a day.</summary>
        public double VisitShare { get; set; } = 0.35;

        public void Validate()
        {
            if (InheritedHolders < 0) throw new ArgumentException("Passholders cannot be fewer than none.");
            if (FullSeasonDays < 1) throw new ArgumentException("A full season has at least one day.");
            foreach (double v in new[] { SalesPerDay, PriceElasticity })
                if (!(v >= 0.0) || double.IsInfinity(v)) throw new ArgumentException("Season pass settings must be finite and not negative.");
            foreach (double v in new[] { RenewalShare, VisitShare })
                if (!(v >= 0.0 && v <= 1.0)) throw new ArgumentException("Season pass shares are between 0 and 1.");
        }
    }

    /// <summary>What a day's pass price does (Step 8.4).</summary>
    public readonly struct PassForecast
    {
        public PassForecast(double sales, double visits, double ordinaryVisits, int holders, int dayOfSeason, int seasonDays, double daysToPayBack)
        {
            Sales = sales;
            Visits = visits;
            OrdinaryVisits = ordinaryVisits;
            Holders = holders;
            DayOfSeason = dayOfSeason;
            SeasonDays = seasonDays;
            DaysToPayBack = daysToPayBack;
        }

        /// <summary>Passes expected to sell that morning (renewals included on the day a season opens).</summary>
        public double Sales { get; }

        /// <summary>Holders expected to come that day.</summary>
        public double Visits { get; }

        /// <summary>Holders who would come on an ordinary day without a parking fee (Step 9.4): their part of the region's demand.</summary>
        public double OrdinaryVisits { get; }

        /// <summary>Holders now.</summary>
        public int Holders { get; }

        public int DayOfSeason { get; }
        public int SeasonDays { get; }

        /// <summary>Days of skiing after which a pass is cheaper than day tickets (infinite when tickets are free).</summary>
        public double DaysToPayBack { get; }

        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} holders · {1:0.0} expected to sell · {2:0} expected to ski · pays off after {3} · day {4} of {5}",
            Holders, Sales, Visits, double.IsInfinity(DaysToPayBack) ? "never" : DaysToPayBack.ToString("0.#", CultureInfo.InvariantCulture) + " days", DayOfSeason, SeasonDays);
    }

    /// <summary>
    /// The resort's season passes (Step 8.4, D87). A pass is paid once, when it is bought, and that cash is owed to its holder until
    /// earned: each day of the season that is left when it is sold earns an equal part, the last day whatever rounding left over
    /// (<see cref="LedgerCategory.PassSales"/>, then <see cref="LedgerCategory.PassRevenue"/>). Holders come as often as they like
    /// and never pay for admission again. Passes end with their season (<see cref="SeasonCalendar"/>, Step 9.1); part of the holders
    /// buy the next one. How many sell
    /// follows the pass price against the day ticket, the reputation and the days left.
    /// </summary>
    public sealed partial class SeasonPasses
    {
        /// <summary>Passes sold on one day at one price.</summary>
        sealed class Batch
        {
            public int Count, FirstDay, LastDay;
            public long PriceCents;

            /// <summary>What one pass has earned by the end of <paramref name="day"/>: equal parts, and all of it on the last day.</summary>
            public long EarnedBy(int day)
            {
                if (day < FirstDay) return 0;
                if (day >= LastDay) return PriceCents;
                return PriceCents * (day - FirstDay + 1) / (LastDay - FirstDay + 1);
            }
        }

        readonly List<Batch> _batches = new List<Batch>();
        readonly int _seed;
        readonly SeasonCalendar _calendar;
        int _soldNumber, _openedDay, _closedDay, _season = 1;

        /// <param name="calendar">When the seasons run.</param>
        public SeasonPasses(SeasonPassSettings settings, int seed, SeasonCalendar calendar = null)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            settings.Validate();
            _seed = seed;
            _calendar = calendar ?? new SeasonCalendar();
            Holders = settings.InheritedHolders;
        }

        public SeasonPassSettings Settings { get; }

        /// <summary>People with a valid pass.</summary>
        public int Holders { get; private set; }

        /// <summary>Passes sold since the game began.</summary>
        public int Sold => _soldNumber;

        /// <summary>Passes sold on the last day opened, renewals included.</summary>
        public int SoldToday { get; private set; }

        /// <summary>Whether <paramref name="day"/> would be the first open one of a season after the first: last season's passes have run out.</summary>
        bool Renews(int day) => _calendar.SeasonOf(day) > _season;

        /// <summary>What to expect on <paramref name="day"/> at these prices and this reputation.</summary>
        /// <param name="crowd">The resort's ordinary demand against that of the resort the player took over (Step 9.4): the more people come, the more passes sell.</param>
        public PassForecast Forecast(int day, ResortOffer offer, PriceList prices, double reputation, EconomySettings economy, DemandModifiers? modifiers = null, double crowd = 1.0)
        {
            double interest = Interest(offer, prices, reputation, economy);
            int length = _calendar.DaysIn(_calendar.SeasonOf(day));
            double left = Math.Min(1.0, (_calendar.DaysLeftAfter(day) + 1) / (double)Math.Min(length, Settings.FullSeasonDays));
            bool renews = Renews(day);
            double sales = Settings.SalesPerDay * crowd * interest * left + (renews ? Math.Min(Holders, Holders * Settings.RenewalShare * interest * left) : 0.0);
            double holders = renews ? sales : Holders + (_openedDay < day ? sales : 0.0);
            double visits = offer.Skiable ? holders * Math.Min(1.0, VisitShare(prices, economy, modifiers)) : 0.0;
            return new PassForecast(sales, visits, offer.Skiable ? holders * Settings.VisitShare : 0.0, Holders, _calendar.DayOfSeason(day), length, prices.TicketDollars > 0 ? prices.PassDollars / (double)prices.TicketDollars : double.PositiveInfinity);
        }

        /// <summary>The share of holders who come on a day: a parking fee keeps some of them away (Step 8.6), the ticket price none.</summary>
        double VisitShare(PriceList prices, EconomySettings economy, DemandModifiers? modifiers) =>
            Settings.VisitShare * DemandModel.ParkingFactor(prices.ParkingDollars, economy.ReferencePrices, economy.Demand) * (modifiers ?? DemandModifiers.Neutral).Factor;

        /// <summary>
        /// How much a pass appeals, 1 at the reference prices and a neutral reputation. Its price is weighed against the day ticket:
        /// a fair pass costs as many tickets as at the reference prices, and free entry sells none. Passes sell to people who come, so
        /// tickets that keep visitors away cost pass sales too.
        /// </summary>
        double Interest(ResortOffer offer, PriceList prices, double reputation, EconomySettings economy)
        {
            if (!offer.Skiable || prices.TicketDollars <= 0) return 0.0;
            var reference = economy.ReferencePrices;
            double fair = reference.PassDollars * (double)prices.TicketDollars / reference.TicketDollars;
            return DemandModel.PriceFactor(prices.PassDollars, fair, Settings.PriceElasticity, economy.Demand)
                * Math.Min(1.0, DemandModel.PriceFactor(prices.TicketDollars, reference.TicketDollars, economy.Demand))
                * DemandModel.ReputationFactor(reputation, economy.Demand);
        }

        /// <summary>
        /// Opens <paramref name="day"/>: a new season ends the old passes, the morning's passes are sold and their cash posted, one
        /// entry each. Returns how many holders come. Each day opens once.
        /// </summary>
        /// <param name="swing">How busy the day is against what was expected (<see cref="DemandModel.Swing"/>).</param>
        public int OpenDay(int day, ResortOffer offer, PriceList prices, double reputation, EconomySettings economy, Ledger ledger, DemandModifiers? modifiers = null, double crowd = 1.0, double swing = 1.0)
        {
            if (day <= _openedDay) throw new InvalidOperationException("Day " + day.ToString(CultureInfo.InvariantCulture) + " has been opened for passes already.");
            var random = DeterministicRandom.ForItem(_seed, RandomStreams.SeasonPasses, (ulong)day);
            double soldDraw = random.NextDouble(), visitDraw = random.NextDouble();
            var forecast = Forecast(day, offer, prices, reputation, economy, modifiers, crowd);
            if (Renews(day)) Holders = 0;
            _season = _calendar.SeasonOf(day);
            _openedDay = day;
            SoldToday = Whole(forecast.Sales, soldDraw);
            if (SoldToday > 0)
            {
                long cents = Money.Cents(prices.PassDollars);
                for (int i = 0; i < SoldToday; i++)
                {
                    string number = (++_soldNumber).ToString(CultureInfo.InvariantCulture);
                    ledger.Post(LedgerCategory.PassSales, cents, LedgerSource.Passes, "Season pass " + number + " sold", "pass:" + number, 0.0);
                }

                _batches.Add(new Batch { Count = SoldToday, FirstDay = day, LastDay = day + _calendar.DaysLeftAfter(day), PriceCents = cents });
                Holders += SoldToday;
            }

            if (!offer.Skiable) return 0;
            return Math.Min(Math.Min(Holders, economy.Region.Market.DailyCap), Whole(Holders * VisitShare(prices, economy, modifiers) * swing, visitDraw));
        }

        /// <summary>Ends <paramref name="day"/>: every pass earns its part of that day, one entry in the ledger. Returns it in cents; a second close earns nothing.</summary>
        public long CloseDay(int day, Ledger ledger)
        {
            if (day <= _closedDay) return 0;
            _closedDay = day;
            long earned = 0;
            foreach (var b in _batches) earned += b.Count * (b.EarnedBy(day) - b.EarnedBy(day - 1));
            ledger.Post(LedgerCategory.PassRevenue, earned, LedgerSource.Passes, "Season passes, day " + _calendar.DayOfSeason(day).ToString(CultureInfo.InvariantCulture) + " of " + _calendar.DaysIn(_calendar.SeasonOf(day)).ToString(CultureInfo.InvariantCulture), "passes earned:d" + day.ToString(CultureInfo.InvariantCulture));
            _batches.RemoveAll(b => b.LastDay <= day);
            return earned;
        }

        /// <summary>A whole number that averages <paramref name="expected"/>.</summary>
        static int Whole(double expected, double draw)
        {
            int whole = (int)Math.Floor(expected);
            return draw < expected - whole ? whole + 1 : whole;
        }
    }
}
