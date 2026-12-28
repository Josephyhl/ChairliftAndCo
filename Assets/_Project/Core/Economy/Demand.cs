using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Randomness;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// How many people come and why (Step 8.3, D86). Gameplay defaults, every one can be changed: what the resort offers draws
    /// visitors, the price scales them by a constant elasticity, and reputation scales them by how past guests liked it.
    /// </summary>
    public sealed class DemandSettings
    {
        /// <summary>Day visitors a day even the smallest open resort draws at the reference prices.</summary>
        public double BaseVisitors { get; set; } = 15.0;

        /// <summary>More for each open lift with a way down.</summary>
        public double VisitorsPerLift { get; set; } = 20.0;

        /// <summary>More for each 1,000 riders per hour those lifts carry.</summary>
        public double VisitorsPerThousandRiders { get; set; } = 25.0;

        /// <summary>More for each run skiable from an open lift.</summary>
        public double VisitorsPerRun { get; set; } = 12.0;

        /// <summary>More for each level of difficulty among those runs (something for everyone).</summary>
        public double VisitorsPerDifficulty { get; set; } = 6.0;

        /// <summary>Visitors change by (price ÷ reference price) to the power of minus this (design default 1.3).</summary>
        public double PriceElasticity { get; set; } = 1.3;

        /// <summary>The price never scales visitors below or above these; a free day has the most.</summary>
        public double MinPriceFactor { get; set; } = 0.25;

        public double MaxPriceFactor { get; set; } = 2.0;

        /// <summary>Reputation of a new game, and the reputation at which it neither draws nor deters (0–100).</summary>
        public double StartReputation { get; set; } = 75.0;

        public double NeutralReputation { get; set; } = 75.0;

        /// <summary>Visitors gained or lost per point of reputation above or below neutral, as a share.</summary>
        public double ReputationPerPoint { get; set; } = 0.015;

        public double MinReputationFactor { get; set; } = 0.3;
        public double MaxReputationFactor { get; set; } = 1.4;

        /// <summary>How far one day's guests move the reputation toward what they thought of it (0–1).</summary>
        public double ReputationShare { get; set; } = 0.25;

        /// <summary>Share of day visitors who need rental gear (that of the guest profiles): only they mind its price (Step 8.6).</summary>
        public double RenterShare { get; set; } = 0.55;

        /// <summary>
        /// A parking fee this high is weighed at half its amount when deciding to come, a small one hardly at all and a large one
        /// nearly in full: fee² ÷ (fee + this).
        /// </summary>
        public double ParkingNotice { get; set; } = 10.0;

        /// <summary>A day varies by up to this share either way (seeded, the same for the same day whatever the price).</summary>
        public double DailyVariation { get; set; } = 0.08;


        public void Validate()
        {
            foreach (double v in new[] { BaseVisitors, VisitorsPerLift, VisitorsPerThousandRiders, VisitorsPerRun, VisitorsPerDifficulty, PriceElasticity, ReputationPerPoint })
                if (!(v >= 0.0) || double.IsInfinity(v)) throw new ArgumentException("Demand settings must be finite and not negative.");
            if (!(MinPriceFactor >= 0.0) || !(MaxPriceFactor >= MinPriceFactor) || double.IsInfinity(MaxPriceFactor)) throw new ArgumentException("The price factor needs 0 ≤ least ≤ most.");
            if (!(MinReputationFactor >= 0.0) || !(MaxReputationFactor >= MinReputationFactor) || double.IsInfinity(MaxReputationFactor)) throw new ArgumentException("The reputation factor needs 0 ≤ least ≤ most.");
            foreach (double r in new[] { StartReputation, NeutralReputation })
                if (!(r >= 0.0 && r <= 100.0)) throw new ArgumentException("Reputation is in 0–100.");
            if (!(ReputationShare >= 0.0 && ReputationShare <= 1.0)) throw new ArgumentException("The reputation share is between 0 and 1.");
            if (!(RenterShare >= 0.0 && RenterShare <= 1.0)) throw new ArgumentException("The renters' share is between 0 and 1.");
            if (!(ParkingNotice >= 0.0) || double.IsInfinity(ParkingNotice)) throw new ArgumentException("The parking notice must be finite and not negative.");
            if (!(DailyVariation >= 0.0 && DailyVariation < 1.0)) throw new ArgumentException("The daily variation is in [0, 1).");
        }
    }

    /// <summary>What the resort has open for skiers: what draws them before price and reputation (Step 8.3).</summary>
    public readonly struct ResortOffer
    {
        public ResortOffer(int lifts, double ridersPerHour, int runs, int difficulties)
        {
            Lifts = lifts;
            RidersPerHour = ridersPerHour;
            Runs = runs;
            Difficulties = difficulties;
        }

        /// <summary>Open lifts with a way down from the top.</summary>
        public int Lifts { get; }

        /// <summary>Riders per hour those lifts can carry together.</summary>
        public double RidersPerHour { get; }

        /// <summary>Runs skiable from the top of an open lift.</summary>
        public int Runs { get; }

        /// <summary>Levels of difficulty among them.</summary>
        public int Difficulties { get; }

        /// <summary>Whether there is anything to ski: without it nobody comes.</summary>
        public bool Skiable => Lifts > 0 && Runs > 0;

        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} lift{1} ({2:#,0} riders/h) · {3} run{4} of {5} difficult{6}",
            Lifts, Lifts == 1 ? "" : "s", RidersPerHour, Runs, Runs == 1 ? "" : "s", Difficulties, Difficulties == 1 ? "y" : "ies");
    }

    /// <summary>What the calendar and the weather do to demand: neutral until those systems exist (M9).</summary>
    public readonly struct DemandModifiers
    {
        public static readonly DemandModifiers Neutral = new DemandModifiers(1.0, 1.0);

        public DemandModifiers(double calendar, double weather)
        {
            Calendar = calendar;
            Weather = weather;
        }

        public double Calendar { get; }
        public double Weather { get; }
        public double Factor => Calendar * Weather;
    }

    /// <summary>One day's expected day visitors, factor by factor, so the player can see what moves it (Step 8.3).</summary>
    public sealed class DemandForecast
    {
        internal DemandForecast(ResortOffer offer, double draw, long priceDollars, double priceFactor, double renterFactor, double extrasFactor, double reputation, double reputationFactor, DemandModifiers modifiers)
        {
            Offer = offer;
            Draw = draw;
            PriceDollars = priceDollars;
            PriceFactor = priceFactor;
            RenterFactor = renterFactor;
            ExtrasFactor = extrasFactor;
            Reputation = reputation;
            ReputationFactor = reputationFactor;
            Modifiers = modifiers;
        }

        public ResortOffer Offer { get; }

        /// <summary>Visitors what is open would draw at the reference price and a neutral reputation.</summary>
        public double Draw { get; }

        /// <summary>The price visitors weigh: a day ticket.</summary>
        public long PriceDollars { get; }

        /// <summary>What the ticket price does to visitors.</summary>
        public double PriceFactor { get; }

        /// <summary>What the rental price does to those who need gear (Step 8.6).</summary>
        public double RenterFactor { get; }

        /// <summary>What the rental price and the parking fee do to visitors together (Step 8.6): 1 at the reference prices.</summary>
        public double ExtrasFactor { get; }
        public double Reputation { get; }
        public double ReputationFactor { get; }
        public DemandModifiers Modifiers { get; }

        /// <summary>Day visitors expected, before the day's own variation.</summary>
        public double Expected => Draw * PriceFactor * ExtrasFactor * ReputationFactor * Modifiers.Factor;

        /// <summary>Visitors who stay away because of the prices of ticket, gear and parking (0 at or below the reference prices).</summary>
        public double PricedOut => Math.Max(0.0, 1.0 - PriceFactor * ExtrasFactor) * Draw * ReputationFactor * Modifiers.Factor;

        /// <summary>Visitors who stay away because of the reputation (0 at or above neutral).</summary>
        public double PutOff => Math.Max(0.0, 1.0 - ReputationFactor) * Draw * PriceFactor * ExtrasFactor * Modifiers.Factor;

        /// <summary>"112 expected: 113 drawn × 1.00 price ($75) × 0.99 reputation (74)".</summary>
        public string Describe()
        {
            string line = string.Format(CultureInfo.InvariantCulture, "{0:0} expected: {1:0} drawn × {2:0.00} price ({3}) × {4:0.00} reputation ({5:0})",
                Expected, Draw, PriceFactor, Funds.Format(PriceDollars), ReputationFactor, Reputation);
            if (ExtrasFactor != 1.0) line += string.Format(CultureInfo.InvariantCulture, " × {0:0.00} gear and parking", ExtrasFactor);
            return Modifiers.Factor != 1.0 ? line + string.Format(CultureInfo.InvariantCulture, " × {0:0.00} calendar and weather", Modifiers.Factor) : line;
        }
    }

    /// <summary>
    /// Day-visitor demand (Step 8.3, D86): draw × price × reputation × calendar × weather. The draw adds up what is open; the
    /// price factor is clamp((price ÷ reference)^−elasticity); the last two are neutral until M9. A pure calculation: the same
    /// inputs give the same visitors.
    /// </summary>
    public static class DemandModel
    {
        /// <summary>Visitors drawn by what is open, at the reference price and a neutral reputation.</summary>
        public static double Draw(ResortOffer offer, DemandSettings s) => !offer.Skiable ? 0.0
            : s.BaseVisitors + s.VisitorsPerLift * offer.Lifts + s.VisitorsPerThousandRiders * offer.RidersPerHour / 1000.0 + s.VisitorsPerRun * offer.Runs + s.VisitorsPerDifficulty * offer.Difficulties;

        /// <summary>How a price scales visitors against <paramref name="referenceDollars"/>; free entry has the most.</summary>
        public static double PriceFactor(double dollars, double referenceDollars, DemandSettings s) => PriceFactor(dollars, referenceDollars, s.PriceElasticity, s);

        /// <summary>The same with an <paramref name="elasticity"/> of its own, within the same bounds.</summary>
        public static double PriceFactor(double dollars, double referenceDollars, double elasticity, DemandSettings s)
        {
            if (!(referenceDollars > 0.0)) throw new ArgumentOutOfRangeException(nameof(referenceDollars), referenceDollars, "The reference price must be positive.");
            if (!(dollars > 0.0)) return s.MaxPriceFactor;
            return Math.Clamp(Math.Pow(dollars / referenceDollars, -elasticity), s.MinPriceFactor, s.MaxPriceFactor);
        }

        /// <summary>
        /// What the rental price does to visitors who need gear (Step 8.6): they weigh it with the reference ticket, so $60 instead
        /// of $40 is $135 instead of $115 for the day.
        /// </summary>
        public static double RenterFactor(double rentalDollars, PriceList reference, DemandSettings s) =>
            PriceFactor(reference.TicketDollars + rentalDollars, reference.TicketDollars + reference.RentalDollars, s);

        /// <summary>What a parking fee does to everyone who comes by car, passholders too (Step 8.6): it adds to the day's price as far as it is noticed.</summary>
        public static double ParkingFactor(double feeDollars, PriceList reference, DemandSettings s) =>
            feeDollars > 0.0 ? PriceFactor(reference.TicketDollars + feeDollars * feeDollars / (feeDollars + s.ParkingNotice), reference.TicketDollars, s) : 1.0;

        public static double ReputationFactor(double reputation, DemandSettings s) =>
            Math.Clamp(1.0 + s.ReputationPerPoint * (reputation - s.NeutralReputation), s.MinReputationFactor, s.MaxReputationFactor);

        /// <summary>The visitors to expect with these prices, this reputation and what is open.</summary>
        public static DemandForecast Forecast(ResortOffer offer, PriceList prices, double reputation, EconomySettings economy, DemandModifiers? modifiers = null)
        {
            var s = economy.Demand;
            var reference = economy.ReferencePrices;
            double renters = RenterFactor(prices.RentalDollars, reference, s);
            double extras = (1.0 - s.RenterShare + s.RenterShare * renters) * ParkingFactor(prices.ParkingDollars, reference, s);
            return new DemandForecast(offer, Draw(offer, s), prices.TicketDollars, PriceFactor(prices.TicketDollars, reference.TicketDollars, s), renters, extras,
                reputation, ReputationFactor(reputation, s), modifiers ?? DemandModifiers.Neutral);
        }

        /// <summary>
        /// The day visitors who set out on <paramref name="day"/>: the forecast with that day's own variation, a whole number. The
        /// variation depends on the seed and the day alone, so two prices on the same day are compared like for like.
        /// </summary>
        public static int Visitors(DemandForecast forecast, int seed, int day, DemandSettings s)
        {
            var random = DeterministicRandom.ForItem(seed, RandomStreams.Demand, (ulong)day);
            double swing = random.NextDouble() + random.NextDouble() - 1.0; // −1 to 1, mostly near 0
            return Math.Max(0, (int)Math.Round(forecast.Expected * (1.0 + s.DailyVariation * swing), MidpointRounding.AwayFromZero));
        }
    }

    /// <summary>
    /// What people say about the resort, 0–100 (Step 8.3): each evening it moves part of the way toward what the day's guests
    /// thought on leaving, and it counts from the next morning.
    /// </summary>
    public sealed class Reputation
    {
        readonly DemandSettings _settings;

        public Reputation(DemandSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            Score = settings.StartReputation;
        }

        public double Score { get; private set; }

        /// <summary>The change made by the last day.</summary>
        public double LastChange { get; private set; }

        /// <summary>Ends a day whose guests left with these satisfactions; without any, nothing changes.</summary>
        public double EndDay(IReadOnlyList<double> satisfactions)
        {
            LastChange = 0.0;
            if (satisfactions == null || satisfactions.Count == 0) return Score;
            double sum = 0.0;
            foreach (double s in satisfactions) sum += s;
            double before = Score;
            Score = Math.Clamp(Score + _settings.ReputationShare * (sum / satisfactions.Count - Score), 0.0, 100.0);
            LastChange = Score - before;
            return Score;
        }
    }
}
