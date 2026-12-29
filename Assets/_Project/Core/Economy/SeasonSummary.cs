using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Seasons;

namespace ChairliftCo.Core.Economy
{
    /// <summary>One calendar month of a season in figures (Step 9.1).</summary>
    public sealed class SeasonMonth
    {
        internal SeasonMonth(DateTime firstDate, IReadOnlyList<BusinessDay> days, FinancialReport report)
        {
            FirstDate = firstDate;
            Days = days;
            Report = report;
            foreach (var day in days)
            {
                Guests += day.Visitors.Admitted;
                if (day.Closure != DayClosure.Preseason) OpenDays++;
            }
        }

        /// <summary>The first operating date in it.</summary>
        public DateTime FirstDate { get; }

        /// <summary>"November".</summary>
        public string Name => FirstDate.ToString("MMMM", CultureInfo.InvariantCulture);

        public IReadOnlyList<BusinessDay> Days { get; }
        public FinancialReport Report { get; }

        /// <summary>Guests admitted.</summary>
        public int Guests { get; }

        /// <summary>Its days since the opening (Step 10.13).</summary>
        public int OpenDays { get; }
    }

    /// <summary>
    /// A winter looked back on (Step 9.1): guests, money and mood over its days, and the same month by month. Read from the days
    /// and the ledger, kept nowhere else.
    /// </summary>
    public sealed class SeasonSummary
    {
        SeasonSummary(int season, string name, IReadOnlyList<BusinessDay> days, FinancialReport report)
        {
            Season = season;
            Name = name;
            Days = days;
            Report = report;
        }

        public int Season { get; }

        /// <summary>"2026–27".</summary>
        public string Name { get; }

        /// <summary>The finished days of the season, in order.</summary>
        public IReadOnlyList<BusinessDay> Days { get; }

        public FinancialReport Report { get; }
        public IReadOnlyList<SeasonMonth> Months { get; private set; }

        /// <summary>Guests admitted all season.</summary>
        public int Guests { get; private set; }

        /// <summary>Came and did not get in.</summary>
        public int Lost { get; private set; }

        public double GuestsPerDay => Days.Count > PreseasonDays ? Guests / (double)(Days.Count - PreseasonDays) : 0.0;

        /// <summary>Snow and rain of the season's days (Step 9.8), cm and mm.</summary>
        public int SnowCm { get; private set; }

        public int RainMm { get; private set; }

        /// <summary>Days before the opening (Step 10.13); as many as <see cref="Days"/> when it never opened.</summary>
        public int PreseasonDays { get; private set; }

        /// <summary>Days after it on which the resort stayed closed.</summary>
        public int ClosedDays { get; private set; }

        /// <summary>The day the season was opened, or 0.</summary>
        public int OpenedOn => PreseasonDays < Days.Count ? Days[PreseasonDays].Day : 0;

        public int PowderDays { get; private set; }

        /// <summary>Hours the lifts stood on wind hold, all lifts together.</summary>
        public double HeldHours { get; private set; }

        /// <summary>Guests the weather brought, less those it kept away.</summary>
        public double ByWeather { get; private set; }

        /// <summary>The day with the most guests admitted.</summary>
        public BusinessDay Busiest { get; private set; }

        /// <summary>Mean satisfaction of everyone admitted, or NaN without any.</summary>
        public double Satisfaction { get; private set; } = double.NaN;

        /// <summary>The reputation on the season's last evening.</summary>
        public double Reputation { get; private set; }

        /// <summary>What the bank is owed at the end.</summary>
        public long DebtCents { get; private set; }

        public int PassesSold { get; private set; }

        /// <summary>People whose pass ends with the season.</summary>
        public int Holders { get; private set; }

        /// <summary>Sums up the finished days of <paramref name="season"/>; null when there are none.</summary>
        public static SeasonSummary Of(SeasonCalendar calendar, int season, IReadOnlyList<BusinessDay> all, Ledger ledger)
        {
            if (calendar == null) throw new ArgumentNullException(nameof(calendar));
            if (ledger == null) throw new ArgumentNullException(nameof(ledger));
            int first = calendar.FirstDayOf(season), last = calendar.LastDayOf(season);
            var days = new List<BusinessDay>();
            foreach (var day in all) if (day.Day >= first && day.Day <= last) days.Add(day);
            if (days.Count == 0) return null;
            var end = days[days.Count - 1];
            var s = new SeasonSummary(season, calendar.NameOf(season), days, FinancialReport.Of(ledger, first, end.Day)) { DebtCents = ledger.DebtCents, Reputation = end.Reputation, Holders = end.Passholders };
            double happy = 0.0;
            foreach (var day in days)
            {
                s.Guests += day.Visitors.Admitted;
                s.Lost += day.Visitors.LostTotal;
                s.PassesSold += day.PassesSold;
                s.SnowCm += day.Weather?.SnowCm ?? 0;
                s.RainMm += day.Weather?.RainMm ?? 0;
                if (day.Closure == DayClosure.Preseason) s.PreseasonDays++;
                else
                {
                    if (day.Closed) s.ClosedDays++;
                    if (day.Impact.PowderDay) s.PowderDays++;
                }

                s.HeldHours += day.HeldHours;
                s.ByWeather += day.Forecast.ByWeather;
                if (day.Visitors.Admitted > 0) happy += day.Visitors.AverageSatisfaction * day.Visitors.Admitted;
                if (s.Busiest == null || day.Visitors.Admitted > s.Busiest.Visitors.Admitted) s.Busiest = day;
            }

            if (s.Guests > 0) s.Satisfaction = happy / s.Guests;
            var months = new List<SeasonMonth>();
            for (int i = 0; i < days.Count;)
            {
                int from = calendar.FirstOfMonth(days[i].Day);
                var month = new List<BusinessDay>();
                while (i < days.Count && calendar.FirstOfMonth(days[i].Day) == from) month.Add(days[i++]);
                months.Add(new SeasonMonth(calendar.DateOf(month[0].Day), month, FinancialReport.Of(ledger, month[0].Day, month[month.Count - 1].Day)));
            }

            s.Months = months;
            return s;
        }
    }
}
