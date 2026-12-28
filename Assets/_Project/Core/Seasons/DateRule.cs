using System;

namespace ChairliftCo.Core.Seasons
{
    /// <summary>
    /// A date that comes back every year (Step 9.1): a fixed one ("March 31") or a weekday of a month ("the fourth Thursday of
    /// November"), a number of days before or after it if wanted.
    /// </summary>
    public sealed class DateRule
    {
        readonly int _month, _day, _nth, _offset;
        readonly DayOfWeek _weekday;

        DateRule(int month, int day, int nth, DayOfWeek weekday, int offset)
        {
            if (month < 1 || month > 12) throw new ArgumentOutOfRangeException(nameof(month), month, "Months are 1–12.");
            _month = month;
            _day = day;
            _nth = nth;
            _weekday = weekday;
            _offset = offset;
        }

        /// <summary>The same day of the same month each year; February 29 is the 28th in other years.</summary>
        public static DateRule On(int month, int day)
        {
            if (day < 1 || day > DateTime.DaysInMonth(2000, Math.Clamp(month, 1, 12))) throw new ArgumentOutOfRangeException(nameof(day), day, "No such day.");
            return new DateRule(month, day, 0, default, 0);
        }

        /// <summary>The <paramref name="nth"/> (1–4) <paramref name="weekday"/> of a month.</summary>
        public static DateRule Nth(int nth, DayOfWeek weekday, int month)
        {
            if (nth < 1 || nth > 4) throw new ArgumentOutOfRangeException(nameof(nth), nth, "Every month has the first four.");
            return new DateRule(month, 0, nth, weekday, 0);
        }

        /// <summary>The same rule <paramref name="days"/> later (earlier when negative).</summary>
        public DateRule Plus(int days) => new DateRule(_month, _day, _nth, _weekday, _offset + days);

        public DateTime In(int year)
        {
            DateTime at;
            if (_nth > 0)
            {
                at = new DateTime(year, _month, 1);
                at = at.AddDays(((int)_weekday - (int)at.DayOfWeek + 7) % 7 + 7 * (_nth - 1));
            }
            else at = new DateTime(year, _month, Math.Min(_day, DateTime.DaysInMonth(year, _month)));

            return at.AddDays(_offset);
        }
    }
}
