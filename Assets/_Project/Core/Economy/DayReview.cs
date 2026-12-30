using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Weather;
using static ChairliftCo.Core.Languages.Speech;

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

        /// <summary>One sentence about the day, and whether it is about something that went wrong.</summary>
        public readonly struct Line
        {
            public readonly string Text;
            public readonly bool Bad;

            public Line(string text, bool bad = false)
            {
                (Text, Bad) = (text, bad);
            }
        }

        /// <param name="name">What to call a day by its number; "day 3" unless given.</param>
        public static List<string> Of(BusinessDay day, BusinessDay before = null, Func<int, string> name = null) => Lines(day, before, name).ConvertAll(line => line.Text);

        /// <param name="name">What to call a day by its number; "day 3" unless given.</param>
        public static List<Line> Lines(BusinessDay day, BusinessDay before = null, Func<int, string> name = null)
        {
            string Name(int number, bool first) => name != null ? name(number) : first ? T("Day {0}", N(number)) : T("day {0}", N(number));
            var r = day.Report ?? throw new ArgumentException("The day has no report.", nameof(day));
            var v = day.Visitors;
            var lines = new List<Line>();
            void Say(string text) => lines.Add(new Line(text));
            void Complain(string text) => lines.Add(new Line(text, true));
            long profit = r.OperatingProfitCents;
            Say(profit < 0
                ? T("{0} lost {1}: {2} earned, {3} spent on running the resort.", Name(day.Day, true), M(profit), M(r.RevenueCents), M(r.ExpenseCents))
                : T("{0} made {1}: {2} earned, {3} spent on running the resort.", Name(day.Day, true), M(profit), M(r.RevenueCents), M(r.ExpenseCents)));

            if (before?.Report != null)
            {
                var changes = new List<(string name, long cents)>();
                for (int i = 0; i < LedgerCategories.Count; i++)
                {
                    var c = (LedgerCategory)i;
                    var section = LedgerCategories.Section(c);
                    if (section != LedgerSection.Revenue && section != LedgerSection.OperatingExpense) continue;
                    long change = (r.Of(c) - before.Report.Of(c)) * LedgerCategories.ProfitSign(c);
                    if (Math.Abs(change) >= Noticeable) changes.Add((T(LedgerCategories.Name(c)).ToLowerInvariant(), change));
                }

                changes.Sort((a, b) => Math.Abs(b.cents).CompareTo(Math.Abs(a.cents)));
                var parts = new List<string>();
                for (int i = 0; i < changes.Count && i < 4; i++) parts.Add(T("{0} {1}|a change of money", changes[i].name, Signed(changes[i].cents)));
                string moved = Signed(profit - before.Report.OperatingProfitCents), then = Name(before.Day, false);
                int guests = v.Admitted - before.Visitors.Admitted;
                string came = guests == 0 ? T("as many guests") : guests > 0 ? T("{0} more guests", N(guests)) : T("{0} fewer guests", N(-guests));
                Say(parts.Count == 0 ? T("Profit {0} against {1}, with {2}.", moved, then, came) : T("Profit {0} against {1}, with {2}: {3}.", moved, then, came, Clauses(parts)));
            }

            string owed = T("The fixed costs of {0} are owed all the same.", M(FixedCents(r)));
            if (day.Closure == DayClosure.NoTrail)
            {
                Complain(Together(T("The resort stayed closed: no trail was open."), owed));
                return lines;
            }

            if (day.Closure == DayClosure.ByChoice)
            {
                Complain(Together(T("The resort stayed closed, as you decided."), owed));
                return lines;
            }

            if (day.Closed)
            {
                Complain(Together(T("The weather kept the resort closed ({0}). About {1:0} guests would have come.",
                    day.Impact.Closure == WeatherClosure.Snow ? T("{0} cm of snow", N(day.Weather.SnowCm)) : T("{0} mm of rain", N(day.Weather.RainMm)), day.KeptAway), owed));
                return lines;
            }

            int needed = BreakEvenGuests(day);
            if (needed > 0) Say(T("Fixed costs were {0}. A guest left {1} after food and gear, so about {2} guests pay for a day; {3} came in.", M(FixedCents(r)), M(PerGuestCents(day)), N(needed), N(v.Admitted)));
            else if (v.Admitted == 0) Complain(T("Nobody came in, and the fixed costs of {0} are owed all the same.", M(FixedCents(r))));
            else Complain(T("Guests left less than their food and gear cost: raise prices or prepare less food."));

            if (day.KeptAway >= 1.0) Complain(T("About {0:0} stayed away because of the weather.", day.KeptAway));
            else if (day.Forecast.ByWeather >= 1.0) Say(day.Impact.PowderDay ? T("The weather brought about {0:0} more: a powder day.", day.Forecast.ByWeather) : T("The weather brought about {0:0} more.", day.Forecast.ByWeather));
            if (day.HeldHours >= 0.1) Complain(T("The lifts stood on wind hold for {0:0.0} hours.", day.HeldHours));
            if (day.Forecast.PricedOut >= 1.0) Complain(T("About {0:0} stayed away because of the prices.", day.Forecast.PricedOut));
            if (day.Forecast.PutOff >= 1.0) Complain(T("About {0:0} stayed away because of the reputation ({1:0} of 100).", day.Forecast.PutOff, day.Forecast.Reputation));
            foreach (var lost in v.Lost) Complain(T("{0} came and went home: {1}.", N(lost.Value), Retell(lost.Key)));
            if (v.MealsMissed > 0) Complain(T("{0} wanted a meal and got none: sold out or too long a line.", N(v.MealsMissed)));
            if (v.MealsTooDear > 0) Complain(T("{0} found the meal too dear.", N(v.MealsTooDear)));
            if (r.Of(LedgerCategory.FoodWaste) >= Noticeable) Complain(T("{0} of food was thrown away: prepare fewer meals.", M(r.Of(LedgerCategory.FoodWaste))));
            foreach (var s in r.Segments)
            {
                if (!s.Facility.HasValue || s.ResultCents > -Noticeable) continue;
                string building = Named(s.Name), tickets = s.TicketCents > 0 ? M(s.TicketCents) : null;
                if (s.RevenueCents > 0) Complain(tickets == null ? T("{0} cost {1} more than it sold.", building, M(s.ResultCents)) : T("{0} cost {1} more than it sold, besides {2} of day tickets.", building, M(s.ResultCents), tickets));
                else Say(tickets == null ? T("{0} cost {1} and earned nothing of its own.", building, M(s.ExpenseCents)) : T("{0} cost {1} and earned nothing of its own, besides {2} of day tickets.", building, M(s.ExpenseCents), tickets));
            }

            if (r.CapitalCents > 0) Say(T("You invested {0}: it left the cash at once and counts as an expense bit by bit.", M(r.CapitalCents)));
            return lines;
        }
    }
}
