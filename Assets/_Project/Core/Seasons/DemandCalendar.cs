using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Seasons
{
    /// <summary>A holiday that fills the slopes for some days (Step 9.5): from the date its rule gives in a year on.</summary>
    public sealed class HolidayPeriod
    {
        public HolidayPeriod(string name, DateRule from, int days, double factor)
        {
            Name = name;
            From = from;
            Days = days;
            Factor = factor;
        }

        public string Name { get; }

        /// <summary>Its first day in a year.</summary>
        public DateRule From { get; }

        /// <summary>How many days it lasts; it may run into the next year.</summary>
        public int Days { get; }

        /// <summary>Demand on each of its days against an ordinary day.</summary>
        public double Factor { get; }

        public bool Contains(DateTime date)
        {
            for (int year = date.Year - 1; year <= date.Year; year++) // the one that began last year may still be on
            {
                int since = (date.Date - From.In(year)).Days;
                if (since >= 0 && since < Days) return true;
            }

            return false;
        }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Name)) throw new ArgumentException("A holiday needs a name.");
            if (From == null) throw new ArgumentException(Name + " needs a first day.");
            if (Days < 1 || Days > 60) throw new ArgumentException(Name + " lasts 1–60 days.");
            if (!(Factor > 0.0) || double.IsInfinity(Factor)) throw new ArgumentException(Name + " needs a factor above 0.");
        }
    }

    /// <summary>What the calendar does to one day's demand (Step 9.5).</summary>
    public readonly struct CalendarDay
    {
        public CalendarDay(DateTime date, double factor, HolidayPeriod holiday)
        {
            Date = date;
            Factor = factor;
            Holiday = holiday;
        }

        public DateTime Date { get; }

        /// <summary>Demand against an ordinary day: that of the holiday, or of the weekday when there is none.</summary>
        public double Factor { get; }

        /// <summary>The holiday it belongs to, or null.</summary>
        public HolidayPeriod Holiday { get; }

        public bool IsWeekend => Date.DayOfWeek == DayOfWeek.Saturday || Date.DayOfWeek == DayOfWeek.Sunday;

        /// <summary>What makes the day what it is: "Thanksgiving", "Saturday".</summary>
        public string Name => Holiday != null ? Holiday.Name : Date.ToString("dddd", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// How busy each day of the week and each holiday is (Step 9.5, D100). A holiday takes the weekday's place, it never comes on top of it. Belongs to
    /// the map: other regions have other holidays.
    /// </summary>
    public sealed class DemandCalendar
    {
        /// <summary>Demand by day of the week against an ordinary day, from Sunday (0) to Saturday (6).</summary>
        public double[] Weekdays { get; set; } = { 1.50, 0.90, 0.65, 0.75, 0.80, 1.15, 1.80 };

        /// <summary>The holidays; where two overlap the first in the list counts.</summary>
        public List<HolidayPeriod> Holidays { get; set; } = new List<HolidayPeriod>
        {
            new HolidayPeriod("Thanksgiving", DateRule.Nth(4, DayOfWeek.Thursday, 11), 2, 1.50),
            new HolidayPeriod("Christmas", DateRule.On(12, 24), 7, 2.00),
            new HolidayPeriod("New Year", DateRule.On(12, 31), 2, 2.00),
            new HolidayPeriod("MLK Weekend", DateRule.Nth(3, DayOfWeek.Monday, 1).Plus(-2), 3, 2.20),
            new HolidayPeriod("Presidents' Day Weekend", DateRule.Nth(3, DayOfWeek.Monday, 2).Plus(-2), 3, 2.20),
        };

        public CalendarDay On(DateTime date)
        {
            foreach (var holiday in Holidays)
                if (holiday.Contains(date)) return new CalendarDay(date, holiday.Factor, holiday);
            return new CalendarDay(date, Weekdays[(int)date.DayOfWeek], null);
        }

        public void Validate()
        {
            if (Weekdays == null || Weekdays.Length != 7) throw new ArgumentException("A week has seven days.");
            foreach (double factor in Weekdays)
                if (!(factor >= 0.0) || double.IsInfinity(factor)) throw new ArgumentException("A weekday's factor must be finite and not negative.");
            if (Holidays == null) throw new ArgumentException("The holidays may be empty, not missing.");
            foreach (var holiday in Holidays) holiday.Validate();
        }
    }
}
