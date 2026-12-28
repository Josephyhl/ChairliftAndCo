using System;
using System.Globalization;
using ChairliftCo.Core.Guests;

namespace ChairliftCo.Core.Economy
{
    /// <summary>One finished operating day (Step 8.3): the prices it was run at, who was expected and came, and what they thought.</summary>
    public sealed class BusinessDay
    {
        public BusinessDay(int day, PriceList prices, DemandForecast forecast, VisitorStats visitors, double reputation, int passesSold = 0, int passholders = 0,
            FinancialReport report = null)
        {
            Report = report;
            Day = day;
            Prices = prices ?? throw new ArgumentNullException(nameof(prices));
            Forecast = forecast ?? throw new ArgumentNullException(nameof(forecast));
            Visitors = visitors ?? throw new ArgumentNullException(nameof(visitors));
            Reputation = reputation;
            PassesSold = passesSold;
            Passholders = passholders;
        }

        /// <summary>From 1.</summary>
        public int Day { get; }

        /// <summary>The prices posted that morning, in force all day.</summary>
        public PriceList Prices { get; }

        public DemandForecast Forecast { get; }
        public VisitorStats Visitors { get; }

        /// <summary>The reputation that evening: it counts from the next morning.</summary>
        public double Reputation { get; }

        /// <summary>Season passes sold that morning (Step 8.4).</summary>
        public int PassesSold { get; }

        /// <summary>The day's accounts (Step 8.9).</summary>
        public FinancialReport Report { get; }

        /// <summary>People with a valid pass that day.</summary>
        public int Passholders { get; }

        /// <summary>"Day 3: 118 came · … · 2 season passes sold · reputation 76".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "Day {0}: {1}{2} · reputation {3:0}", Day, Visitors.Describe(),
            PassesSold > 0 ? " · " + PassesSold.ToString(CultureInfo.InvariantCulture) + (PassesSold == 1 ? " season pass sold" : " season passes sold") : "", Reputation);

        public override string ToString() => Describe();
    }
}
