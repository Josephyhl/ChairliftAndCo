using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Seasons
{
    /// <summary>
    /// When a map's winters run (Step 9.1, D97), from the first day of preparing to the last of skiing. Defaults: November to the end of March, as in
    /// New Hampshire; most resorts there open around Thanksgiving, this one when it is ready (Step 10.13, D111).
    /// </summary>
    public sealed class SeasonSettings
    {
        /// <summary>The year in which the first winter of a new game opens.</summary>
        public int FirstYear { get; set; } = 2026;

        /// <summary>The first day of the season.</summary>
        public DateRule Opens { get; set; } = DateRule.On(11, 1);

        /// <summary>The last day of the season, included; before <see cref="Opens"/> in the year, it is in the year after.</summary>
        public DateRule Closes { get; set; } = DateRule.On(3, 31);

        public void Validate()
        {
            if (Opens == null || Closes == null) throw new ArgumentException("A season needs an opening and a closing date.");
            if (FirstYear < 1900 || FirstYear > 9000) throw new ArgumentException("The first year is between 1900 and 9000.");
        }

        /// <summary>A season of exactly <paramref name="days"/> days from January 2 on (tests and trials).</summary>
        public static SeasonSettings OfLength(int days) => new SeasonSettings { Opens = DateRule.On(1, 2), Closes = DateRule.On(1, 2).Plus(days - 1) };
    }

    /// <summary>
    /// The game's calendar (Step 9.1, D97): which date each operating day is. Operating days count on from 1 through every winter;
    /// the day after a season's last is the first of the next, so summers take no time and cost nothing. A pure calculation.
    /// </summary>
    public sealed class SeasonCalendar
    {
        readonly List<int> _firstDays = new List<int> { 1 }; // by season; the last entry is that of the season not reached yet

        public SeasonCalendar(SeasonSettings settings = null)
        {
            Settings = settings ?? new SeasonSettings();
            Settings.Validate();
        }

        public SeasonSettings Settings { get; }

        /// <summary>The first date of season <paramref name="season"/> (from 1).</summary>
        public DateTime OpeningOf(int season) => Settings.Opens.In(YearOf(season));

        /// <summary>The last date of the season.</summary>
        public DateTime ClosingOf(int season)
        {
            var opening = OpeningOf(season);
            var closing = Settings.Closes.In(YearOf(season));
            return closing < opening ? Settings.Closes.In(YearOf(season) + 1) : closing;
        }

        int YearOf(int season)
        {
            if (season < 1) throw new ArgumentOutOfRangeException(nameof(season), season, "Seasons count from 1.");
            return Settings.FirstYear + season - 1;
        }

        /// <summary>Days in the season: 151 or so, whatever that year's dates give.</summary>
        public int DaysIn(int season) => (ClosingOf(season) - OpeningOf(season)).Days + 1;

        /// <summary>The number of the season's first operating day.</summary>
        public int FirstDayOf(int season)
        {
            while (_firstDays.Count < season) _firstDays.Add(_firstDays[_firstDays.Count - 1] + DaysIn(_firstDays.Count));
            return _firstDays[season - 1];
        }

        public int LastDayOf(int season) => FirstDayOf(season) + DaysIn(season) - 1;

        /// <summary>The season operating day <paramref name="day"/> falls in, from 1.</summary>
        public int SeasonOf(int day)
        {
            if (day < 1) throw new ArgumentOutOfRangeException(nameof(day), day, "Operating days count from 1.");
            int season = 1;
            while (LastDayOf(season) < day) season++;
            return season;
        }

        /// <summary>The day's place in its season, from 1.</summary>
        public int DayOfSeason(int day) => day - FirstDayOf(SeasonOf(day)) + 1;

        public bool IsLastOfSeason(int day) => day == LastDayOf(SeasonOf(day));

        /// <summary>Operating days left in the season after this one.</summary>
        public int DaysLeftAfter(int day) => LastDayOf(SeasonOf(day)) - day;

        public DateTime DateOf(int day)
        {
            int season = SeasonOf(day);
            return OpeningOf(season).AddDays(day - FirstDayOf(season));
        }

        /// <summary>The operating day on <paramref name="date"/>, or null outside the seasons.</summary>
        public int? DayOn(DateTime date)
        {
            for (int season = Math.Max(1, date.Year - Settings.FirstYear); season <= date.Year - Settings.FirstYear + 1; season++)
                if (date.Date >= OpeningOf(season) && date.Date <= ClosingOf(season))
                    return FirstDayOf(season) + (date.Date - OpeningOf(season)).Days;
            return null;
        }

        /// <summary>The first operating day of the calendar month <paramref name="day"/> is in, within its season.</summary>
        public int FirstOfMonth(int day) => Math.Max(FirstDayOf(SeasonOf(day)), day - DateOf(day).Day + 1);

        /// <summary>"2026–27", or "2027" for a season within one year.</summary>
        public string NameOf(int season)
        {
            int from = OpeningOf(season).Year, to = ClosingOf(season).Year;
            return from == to ? from.ToString(CultureInfo.InvariantCulture) : string.Format(CultureInfo.InvariantCulture, "{0}–{1:00}", from, to % 100);
        }

        /// <summary>"Thu, Nov 26": the date in words, with the year when <paramref name="year"/> is asked for.</summary>
        public string Describe(int day, bool year = false) => DateOf(day).ToString(year ? "ddd, MMM d, yyyy" : "ddd, MMM d", CultureInfo.InvariantCulture);
    }
}
