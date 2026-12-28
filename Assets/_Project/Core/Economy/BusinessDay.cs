using System;
using System.Globalization;
using ChairliftCo.Core.Guests;

namespace ChairliftCo.Core.Economy
{
    /// <summary>One finished operating day (Step 8.3): the prices it was run at, who was expected and came, and what they thought.</summary>
    public sealed class BusinessDay
    {
        public BusinessDay(int day, PriceList prices, DemandForecast forecast, VisitorStats visitors, double reputation)
        {
            Day = day;
            Prices = prices ?? throw new ArgumentNullException(nameof(prices));
            Forecast = forecast ?? throw new ArgumentNullException(nameof(forecast));
            Visitors = visitors ?? throw new ArgumentNullException(nameof(visitors));
            Reputation = reputation;
        }

        /// <summary>From 1.</summary>
        public int Day { get; }

        /// <summary>The prices posted that morning, in force all day.</summary>
        public PriceList Prices { get; }

        public DemandForecast Forecast { get; }
        public VisitorStats Visitors { get; }

        /// <summary>The reputation that evening: it counts from the next morning.</summary>
        public double Reputation { get; }

        /// <summary>"Day 3: 118 came · …  · reputation 76".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "Day {0}: {1} · reputation {2:0}", Day, Visitors.Describe(), Reputation);

        public override string ToString() => Describe();
    }
}
