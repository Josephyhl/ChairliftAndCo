using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// How the resort stands against its first objective (Step 8.10; design §2): the last seven operating days together with a profit,
    /// cash of its own and content guests. Judged from the finished days, so nothing extra is recorded; days before a season's opening do not count (Step 10.13).
    /// </summary>
    public sealed class GoalStatus
    {
        GoalStatus()
        {
        }

        public GoalSettings Settings { get; private set; }

        /// <summary>Finished days judged, at most as many as the goal needs.</summary>
        public int Days { get; private set; }

        public int FromDay { get; private set; }

        /// <summary>Operating profit of those days together.</summary>
        public long ProfitCents { get; private set; }

        /// <summary>Cash less what is owed to the bank.</summary>
        public long OwnCashCents { get; private set; }

        /// <summary>Mean satisfaction of the guests who left in those days; NaN without any.</summary>
        public double Satisfaction { get; private set; }

        public bool EnoughDays => Days >= Settings.Days;
        public bool ProfitMet => ProfitCents > Money.Cents(Settings.ProfitDollars);
        public bool CashMet => OwnCashCents >= Money.Cents(Settings.CashDollars);
        public bool SatisfactionMet => Satisfaction >= Settings.Satisfaction;
        public bool Met => EnoughDays && ProfitMet && CashMet && SatisfactionMet;

        public static GoalStatus Of(IReadOnlyList<BusinessDay> days, long cashCents, long debtCents, GoalSettings settings)
        {
            var s = new GoalStatus { Settings = settings ?? throw new ArgumentNullException(nameof(settings)), OwnCashCents = cashCents - debtCents };
            double sum = 0.0;
            int guests = 0;
            for (int i = days.Count - 1; i >= 0 && s.Days < settings.Days; i--)
            {
                var day = days[i];
                if (day.Closure == DayClosure.Preseason) continue;
                s.Days++;
                s.FromDay = day.Day;
                s.ProfitCents += day.Report.OperatingProfitCents;
                if (day.Visitors.Admitted == 0) continue;
                sum += day.Visitors.AverageSatisfaction * day.Visitors.Admitted;
                guests += day.Visitors.Admitted;
            }

            s.Satisfaction = guests > 0 ? sum / guests : double.NaN;
            return s;
        }

        /// <summary>The goal and each of its three parts: where it stands and what is missing.</summary>
        public List<string> Describe()
        {
            string Part(bool met, string what, string missing) => (met ? "✓ " : "✗ ") + what + (met ? "" : ": " + missing);
            string N(double n) => n.ToString("0", CultureInfo.InvariantCulture);
            string profitGoal = Settings.ProfitDollars == 0 ? "a profit" : "more than " + Funds.Format(Settings.ProfitDollars) + " of profit";
            return new List<string>
            {
                string.Format(CultureInfo.InvariantCulture, "Goal: {0} operating days with {1}, {2} of your own cash and satisfaction of {3}", Settings.Days, profitGoal, Funds.Format(Settings.CashDollars), N(Settings.Satisfaction)),
                Part(EnoughDays, Days.ToString(CultureInfo.InvariantCulture) + " of " + Settings.Days.ToString(CultureInfo.InvariantCulture) + " days", "keep going"),
                Part(ProfitMet, "Operating profit " + Money.Format(ProfitCents), "it must be more than " + Funds.Format(Settings.ProfitDollars)),
                Part(CashMet, "Cash less loans " + Money.Format(OwnCashCents), Money.Format(Money.Cents(Settings.CashDollars) - OwnCashCents) + " missing"),
                Part(SatisfactionMet, double.IsNaN(Satisfaction) ? "Satisfaction: nobody came yet" : "Satisfaction " + N(Satisfaction), "below " + N(Settings.Satisfaction)),
            };
        }
    }
}
