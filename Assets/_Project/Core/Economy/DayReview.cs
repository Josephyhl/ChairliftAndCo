using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Weather;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// Says in plain words why a finished day made or lost money (Step 8.9): the result, what changed since the day before, how many
    /// guests the fixed costs need, who stayed away or went home and why, and which buildings do not pay for themselves. Every
    /// figure comes from the day's report and visitors.
    /// </summary>
    public static class DayReview
    {
        /// <summary>Changes smaller than this are not worth a mention, cents.</summary>
        const long Noticeable = 50_00;

        /// <summary>The amount without its sign, to the nearest dollar.</summary>
        static string M(long cents) => Money.Format(Money.Cents(Money.Dollars(Math.Abs(cents) + 50)));

        static string Signed(long cents) => (cents < 0 ? "−" : "+") + M(cents);

        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Costs a day has whoever comes: buildings, lifts, trails, overhead and depreciation. Food and rental upkeep go with the
        /// guests.
        /// </summary>
        public static long FixedCents(FinancialReport r) => r.ExpenseCents - r.Of(LedgerCategory.Ingredients) - r.Of(LedgerCategory.FoodWaste) - r.Of(LedgerCategory.RentalMaintenance);

        /// <summary>What one admitted guest left over that day after the food and gear it used, cents; 0 without guests.</summary>
        public static long PerGuestCents(BusinessDay day) => day.Visitors.Admitted > 0 ? (day.Report.OperatingProfitCents + FixedCents(day.Report)) / day.Visitors.Admitted : 0;

        /// <summary>Guests needed to cover that day's fixed costs at what each left over; 0 when a guest left nothing.</summary>
        public static int BreakEvenGuests(BusinessDay day)
        {
            long each = PerGuestCents(day);
            return each > 0 ? (int)Math.Ceiling(FixedCents(day.Report) / (double)each) : 0;
        }

        /// <param name="name">What to call a day by its number; "day 3" unless given.</param>
        public static List<string> Of(BusinessDay day, BusinessDay before = null, Func<int, string> name = null)
        {
            string Name(int number, bool first) => name != null ? name(number) : (first ? "Day " : "day ") + N(number);
            var r = day.Report ?? throw new ArgumentException("The day has no report.", nameof(day));
            var v = day.Visitors;
            var lines = new List<string>();
            long profit = r.OperatingProfitCents;
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1} {2}: {3} earned, {4} spent on running the resort.", Name(day.Day, true), profit < 0 ? "lost" : "made", M(profit), M(r.RevenueCents), M(r.ExpenseCents)));

            if (before?.Report != null)
            {
                var changes = new List<(string name, long cents)>();
                for (int i = 0; i < LedgerCategories.Count; i++)
                {
                    var c = (LedgerCategory)i;
                    var section = LedgerCategories.Section(c);
                    if (section != LedgerSection.Revenue && section != LedgerSection.OperatingExpense) continue;
                    long change = (r.Of(c) - before.Report.Of(c)) * LedgerCategories.ProfitSign(c);
                    if (Math.Abs(change) >= Noticeable) changes.Add((LedgerCategories.Name(c).ToLowerInvariant(), change));
                }

                changes.Sort((a, b) => Math.Abs(b.cents).CompareTo(Math.Abs(a.cents)));
                var parts = new List<string>();
                for (int i = 0; i < changes.Count && i < 4; i++) parts.Add(changes[i].name + " " + Signed(changes[i].cents));
                long moved = profit - before.Report.OperatingProfitCents;
                int guests = v.Admitted - before.Visitors.Admitted;
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Profit {0} against {1}, with {2}{3}.", Signed(moved), Name(before.Day, false),
                    guests == 0 ? "as many guests" : N(Math.Abs(guests)) + (guests > 0 ? " more guests" : " fewer guests"), parts.Count > 0 ? ": " + string.Join(", ", parts) : ""));
            }

            if (day.Closure == DayClosure.NoTrail)
            {
                lines.Add("The resort stayed closed: no trail was open. The fixed costs of " + M(FixedCents(r)) + " are owed all the same.");
                return lines;
            }

            if (day.Closure == DayClosure.ByChoice)
            {
                lines.Add("The resort stayed closed, as you decided. The fixed costs of " + M(FixedCents(r)) + " are owed all the same.");
                return lines;
            }

            if (day.Closed)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "The weather kept the resort closed ({0}). About {1:0} guests would have come. The fixed costs of {2} are owed all the same.",
                    day.Impact.Closure == WeatherClosure.Snow ? N(day.Weather.SnowCm) + " cm of snow" : N(day.Weather.RainMm) + " mm of rain", day.KeptAway, M(FixedCents(r))));
                return lines;
            }

            int needed = BreakEvenGuests(day);
            if (needed > 0)
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Fixed costs were {0}. A guest left {1} after food and gear, so about {2} guests pay for a day; {3} came in.", M(FixedCents(r)), M(PerGuestCents(day)), needed, v.Admitted));
            else if (v.Admitted == 0) lines.Add("Nobody came in, and the fixed costs of " + M(FixedCents(r)) + " are owed all the same.");
            else lines.Add("Guests left less than their food and gear cost: raise prices or prepare less food.");

            if (day.KeptAway >= 1.0) lines.Add(string.Format(CultureInfo.InvariantCulture, "About {0:0} stayed away because of the weather.", day.KeptAway));
            else if (day.Forecast.ByWeather >= 1.0) lines.Add(string.Format(CultureInfo.InvariantCulture, "The weather brought about {0:0} more{1}.", day.Forecast.ByWeather, day.Impact.PowderDay ? ": a powder day" : ""));
            if (day.HeldHours >= 0.1) lines.Add(string.Format(CultureInfo.InvariantCulture, "The lifts stood on wind hold for {0:0.0} hours.", day.HeldHours));
            if (day.Forecast.PricedOut >= 1.0) lines.Add(string.Format(CultureInfo.InvariantCulture, "About {0:0} stayed away because of the prices.", day.Forecast.PricedOut));
            if (day.Forecast.PutOff >= 1.0) lines.Add(string.Format(CultureInfo.InvariantCulture, "About {0:0} stayed away because of the reputation ({1:0} of 100).", day.Forecast.PutOff, day.Forecast.Reputation));
            foreach (var lost in v.Lost) lines.Add(N(lost.Value) + " came and went home: " + lost.Key + ".");
            if (v.MealsMissed > 0) lines.Add(N(v.MealsMissed) + " wanted a meal and got none: sold out or too long a line.");
            if (v.MealsTooDear > 0) lines.Add(N(v.MealsTooDear) + " found the meal too dear.");
            if (r.Of(LedgerCategory.FoodWaste) >= Noticeable) lines.Add(M(r.Of(LedgerCategory.FoodWaste)) + " of food was thrown away: prepare fewer meals.");
            foreach (var s in r.Segments)
                if (s.Facility.HasValue && s.ResultCents <= -Noticeable)
                    lines.Add(s.Name + (s.RevenueCents > 0 ? " cost " + M(s.ResultCents) + " more than it sold" : " cost " + M(s.ExpenseCents) + " and earned nothing of its own") + (s.TicketCents > 0 ? ", besides " + M(s.TicketCents) + " of day tickets." : "."));
            if (r.CapitalCents > 0) lines.Add("You invested " + M(r.CapitalCents) + ": it left the cash at once and counts as an expense bit by bit.");
            return lines;
        }
    }
}
