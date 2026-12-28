using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Seasons;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Weekdays and holidays (Step 9.5): dates from the real year, and a holiday takes the weekday's place.</summary>
    public sealed class DemandCalendarTests
    {
        static readonly DemandCalendar Busy = new ResortRegion().BusyDays;

        static CalendarDay On(int year, int month, int day) => Busy.On(new DateTime(year, month, day));

        [Test]
        public void Weekdays_HaveTheirFactors()
        {
            // An ordinary week: Mon, Jan 4 to Sun, Jan 10, 2027.
            var week = Enumerable.Range(4, 7).Select(d => On(2027, 1, d)).ToArray();
            CollectionAssert.AreEqual(new[] { 0.90, 0.65, 0.75, 0.80, 1.15, 1.80, 1.50 }, week.Select(d => d.Factor));
            CollectionAssert.AreEqual(new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" }, week.Select(d => d.Name));
            CollectionAssert.AreEqual(new[] { false, false, false, false, false, true, true }, week.Select(d => d.IsWeekend));
            Assert.IsTrue(week.All(d => d.Holiday == null));
        }

        [TestCase(2026, "Thanksgiving", "2026-11-26", "2026-11-27", 1.50)]
        [TestCase(2027, "Thanksgiving", "2027-11-25", "2027-11-26", 1.50)]
        [TestCase(2028, "Thanksgiving", "2028-11-23", "2028-11-24", 1.50)]
        [TestCase(2026, "Christmas", "2026-12-24", "2026-12-30", 2.00)]
        [TestCase(2026, "New Year", "2026-12-31", "2027-01-01", 2.00)]
        [TestCase(2027, "MLK Weekend", "2027-01-16", "2027-01-18", 2.20)]
        [TestCase(2028, "MLK Weekend", "2028-01-15", "2028-01-17", 2.20)]
        [TestCase(2027, "Presidents' Day Weekend", "2027-02-13", "2027-02-15", 2.20)]
        [TestCase(2028, "Presidents' Day Weekend", "2028-02-19", "2028-02-21", 2.20)]
        public void Holidays_FallOnTheYearsOwnDates(int year, string name, string from, string to, double factor)
        {
            DateTime first = DateTime.Parse(from), last = DateTime.Parse(to);
            for (var date = first; date <= last; date = date.AddDays(1))
            {
                var day = Busy.On(date);
                Assert.AreEqual((name, factor), (day.Name, day.Factor), date.ToString("d")); // the weekday does not come on top
            }

            Assert.AreNotEqual(name, Busy.On(first.AddDays(-1)).Name);
            Assert.AreNotEqual(name, Busy.On(last.AddDays(1)).Name);
            Assert.AreEqual(year, first.Year);
        }

        [Test]
        public void AWinter_HasSeventeenHolidays_AndEveryDayOneFactor()
        {
            var calendar = new SeasonCalendar();
            for (int season = 1; season <= 4; season++)
            {
                var days = Enumerable.Range(calendar.FirstDayOf(season), calendar.DaysIn(season)).Select(d => Busy.On(calendar.DateOf(d))).ToList();
                Assert.AreEqual(17, days.Count(d => d.Holiday != null), "2 + 7 + 2 + 3 + 3");
                foreach (var day in days)
                    CollectionAssert.Contains(day.Holiday != null ? new[] { day.Holiday.Factor } : new[] { Busy.Weekdays[(int)day.Date.DayOfWeek] }, day.Factor);
                TestContext.WriteLine(calendar.NameOf(season) + ": " + days.Count + " days, " + days.Average(d => d.Factor).ToString("0.000") + " of an ordinary day on average");
            }
        }

        [Test]
        public void AnotherMap_CanHaveOtherBusyDays()
        {
            var busy = new DemandCalendar
            {
                Weekdays = new[] { 2.0, 1.0, 1.0, 1.0, 1.0, 1.0, 2.0 },
                Holidays = new List<HolidayPeriod> { new HolidayPeriod("Carnival", DateRule.On(2, 28), 3, 3.0) },
            };
            busy.Validate();
            Assert.AreEqual(3.0, busy.On(new DateTime(2027, 3, 2)).Factor);
            Assert.AreEqual(1.0, busy.On(new DateTime(2027, 3, 3)).Factor, "a Wednesday");
            Assert.AreEqual(3.0, busy.On(new DateTime(2028, 3, 1)).Factor);
            Assert.AreEqual("Thursday", busy.On(new DateTime(2028, 3, 2)).Name, "one day less in a leap year");
            busy.Holidays.Add(new HolidayPeriod("Nothing", DateRule.On(1, 1), 0, 1.0));
            Assert.Throws<ArgumentException>(busy.Validate);
            busy.Holidays.Clear();
            busy.Weekdays[3] = double.NaN;
            Assert.Throws<ArgumentException>(busy.Validate);
        }

        [Test]
        public void AFeast_BringsMoreDayGuestsAndPassholders_AndTheFactorsAddUp()
        {
            var economy = new EconomySettings();
            var offer = new ResortOffer(1, 1200.0, 3, 2);
            var prices = economy.ReferencePrices.Copy();
            prices.TicketDollars = 90;
            prices.ParkingDollars = 10;
            var passes = new SeasonPasses(economy.Passes, 8, new SeasonCalendar());
            DemandForecast For(double calendar, double weather)
            {
                var modifiers = new DemandModifiers(calendar, weather);
                return DemandModel.Forecast(offer, prices, 82.0, economy, modifiers, passes.Forecast(5, offer, prices, 82.0, economy, modifiers));
            }

            var ordinary = For(1.0, 1.0);
            var feast = For(2.2, 1.0);
            Assert.AreEqual(2.2 * ordinary.Expected, feast.Expected, 1e-9);
            Assert.AreEqual(2.2 * ordinary.PassVisits, feast.PassVisits, 1e-9);
            Assert.AreEqual(ordinary.Baseline, feast.Baseline, "the resort itself is as attractive as before");
            foreach (var f in new[] { ordinary, feast, For(0.65, 1.3) })
                Assert.AreEqual(f.Expected + f.PassVisits, f.Baseline + f.ByPrices + f.ByReputation + f.ByCalendar + f.ByWeather, 1e-9, f.Describe());
            Assert.Less(feast.ByPrices, 0.0);
            Assert.Greater(feast.ByReputation, 0.0);
            Assert.AreEqual(ordinary.ByPrices, feast.ByPrices, 1e-9);
        }
    }
}
