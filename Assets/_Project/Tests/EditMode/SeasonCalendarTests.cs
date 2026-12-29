using System;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Seasons;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 9.1: which date each operating day is, through leap years and from one winter into the next.</summary>
    public sealed class SeasonCalendarTests
    {
        [TestCase(2026, 151)]
        [TestCase(2027, 152)] // February 2028 has 29 days
        public void AWinter_BeginsInNovember_WithTimeToGetReady(int year, int days)
        {
            var calendar = new SeasonCalendar(new SeasonSettings { FirstYear = year });
            Assert.AreEqual((new DateTime(year, 11, 1), new DateTime(year + 1, 3, 31), days), (calendar.OpeningOf(1), calendar.ClosingOf(1), calendar.DaysIn(1)));
        }

        [TestCase(2024, "2024-11-28", "2025-03-31", 124)]
        [TestCase(2025, "2025-11-27", "2026-03-31", 125)]
        [TestCase(2026, "2026-11-26", "2027-03-31", 126)]
        [TestCase(2027, "2027-11-25", "2028-03-31", 128)] // February 2028 has 29 days
        [TestCase(2028, "2028-11-23", "2029-03-31", 129)]
        public void ASeason_CanRunFromThanksgiving_ToTheEndOfMarch(int year, string opens, string closes, int days)
        {
            var calendar = new SeasonCalendar(new SeasonSettings { FirstYear = year, Opens = DemoResortFixture.Thanksgiving });
            Assert.AreEqual(DateTime.Parse(opens), calendar.OpeningOf(1));
            Assert.AreEqual(DayOfWeek.Thursday, calendar.OpeningOf(1).DayOfWeek);
            Assert.AreEqual(DateTime.Parse(closes), calendar.ClosingOf(1));
            Assert.AreEqual(days, calendar.DaysIn(1));
            Assert.AreEqual(DateTime.Parse(closes), calendar.DateOf(days), "the closing date is still a ski day");
        }

        [Test]
        public void TheLeapDay_IsAnOperatingDay_OnlyInALeapYear()
        {
            var calendar = new SeasonCalendar();
            Assert.IsNotNull(calendar.DayOn(new DateTime(2028, 2, 29)));
            Assert.AreEqual(new DateTime(2028, 3, 1), calendar.DateOf(calendar.DayOn(new DateTime(2028, 2, 29)).Value + 1));
            Assert.AreEqual(new DateTime(2027, 3, 1), calendar.DateOf(calendar.DayOn(new DateTime(2027, 2, 28)).Value + 1));
        }

        [Test]
        public void OperatingDays_CountOnThroughTheYears_AndSkipTheSummers()
        {
            var calendar = new SeasonCalendar();
            Assert.AreEqual((1, 1), (calendar.SeasonOf(1), calendar.DayOfSeason(1)));
            Assert.AreEqual(new DateTime(2027, 1, 1), calendar.DateOf(calendar.DayOn(new DateTime(2026, 12, 31)).Value + 1), "a new year within a winter");
            Assert.IsTrue(calendar.IsLastOfSeason(151));
            Assert.AreEqual(0, calendar.DaysLeftAfter(151));
            Assert.AreEqual((2, 1), (calendar.SeasonOf(152), calendar.DayOfSeason(152)));
            Assert.AreEqual(new DateTime(2027, 11, 1), calendar.DateOf(152), "the day after March 31 is the next November 1");
            Assert.AreEqual((152, 303, 304), (calendar.FirstDayOf(2), calendar.LastDayOf(2), calendar.FirstDayOf(3)));

            var before = DateTime.MinValue;
            for (int day = 1; day <= 1_000; day++)
            {
                var date = calendar.DateOf(day);
                Assert.Greater(date, before);
                Assert.AreEqual(day, calendar.DayOn(date), "a date is one operating day and back");
                before = date;
            }

            Assert.IsNull(calendar.DayOn(new DateTime(2027, 7, 4)));
            Assert.IsNull(calendar.DayOn(new DateTime(2026, 10, 31)));
            Assert.IsNull(calendar.DayOn(new DateTime(2020, 1, 15)), "before the game began");
        }

        [Test]
        public void Months_StartOnTheirFirst_OrWithTheSeason()
        {
            var calendar = new SeasonCalendar();
            Assert.AreEqual(1, calendar.FirstOfMonth(3));
            int december = calendar.DayOn(new DateTime(2026, 12, 1)).Value;
            Assert.AreEqual(december, calendar.FirstOfMonth(december));
            Assert.AreEqual(december, calendar.FirstOfMonth(december + 30));
            Assert.AreEqual(152, calendar.FirstOfMonth(155), "not back into the winter before");
            Assert.AreEqual(1, new SeasonCalendar(new SeasonSettings { Opens = DemoResortFixture.Thanksgiving }).FirstOfMonth(3), "November starts with the season");
        }

        [Test]
        public void Names_AreWhatThePlayerReads()
        {
            var calendar = new SeasonCalendar();
            Assert.AreEqual("2026–27", calendar.NameOf(1));
            Assert.AreEqual("Sun, Nov 1", calendar.Describe(1));
            Assert.AreEqual("Sun, Nov 1, 2026", calendar.Describe(1, true));
            Assert.AreEqual("2099–00", new SeasonCalendar(new SeasonSettings { FirstYear = 2099 }).NameOf(1));
        }

        [Test]
        public void OtherMaps_CanHaveOtherSeasons()
        {
            var south = new SeasonCalendar(new SeasonSettings { Opens = DateRule.On(6, 15), Closes = DateRule.On(9, 30) });
            Assert.AreEqual(108, south.DaysIn(1));
            Assert.AreEqual("2026", south.NameOf(1));
            Assert.AreEqual(7, new SeasonCalendar(SeasonSettings.OfLength(7)).DaysIn(3));
            Assert.Throws<ArgumentException>(() => new SeasonCalendar(new SeasonSettings { Opens = null }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SeasonCalendar().SeasonOf(0));
        }

        [Test]
        public void DateRules_FindFixedAndMovableDays()
        {
            Assert.AreEqual(new DateTime(2027, 1, 18), DateRule.Nth(3, DayOfWeek.Monday, 1).In(2027));
            Assert.AreEqual(new DateTime(2027, 1, 16), DateRule.Nth(3, DayOfWeek.Monday, 1).Plus(-2).In(2027));
            Assert.AreEqual(new DateTime(2027, 1, 1), DateRule.On(12, 31).Plus(1).In(2026), "over the turn of the year");
        }
    }
}
