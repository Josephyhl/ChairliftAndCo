using System;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 10.13: every winter begins closed, and the player opens it when the resort is ready.</summary>
    public sealed class PreseasonTests
    {
        static readonly DayWeather Frost = new DayWeather(-9, -4), Mild = new DayWeather(3, 9), Storm = new DayWeather(-9, -4, snowCm: 80);

        DemoResortFixture _resort;

        [TearDown]
        public void CleanUp()
        {
            _resort?.Dispose();
            _resort = null;
        }

        /// <param name="days">Length of the winters; 0 for November 1 to March 31.</param>
        ResortBusiness Start(Func<int, DayWeather> weather, int days = 0)
        {
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter);
            _resort.Guests.GameSeed = 5;
            if (days > 0) _resort.Funds.Settings.Region.Season = SeasonSettings.OfLength(days);
            var business = _resort.NewBusiness(snow: true, preseason: true);
            business.FixedModifiers = new DemandModifiers(0.06, 1.0);
            business.FixedWeather = weather;
            return business;
        }

        static void Lay(ResortBusiness business, double cm)
        {
            foreach (var trail in business.Operations.Snow.Trails)
                for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, new SnowPack { NaturalCm = cm });
            business.Operations.Assess();
        }

        static string[] Missing(ResortBusiness business) => business.OpeningChecks().Where(c => c.Missing != null).Select(c => c.What).ToArray();

        [Test]
        public void AWinter_BeginsClosed_NobodyComes_AndOnlyAShareOfTheFixedCostsIsOwed()
        {
            var business = Start(_ => Mild);
            var funds = _resort.Funds;
            Assert.AreEqual(("Sun, Nov 1", true, 0), (business.Calendar.Describe(1), business.Preparing, business.OpenedOn));
            CollectionAssert.AreEqual(new[] { "A trail from it back to the base" }, Missing(business), "all but the snow is there");
            Assert.IsFalse(business.CanOpenSeason || business.OpenSeason());
            Assert.AreEqual(1, business.Day);

            double fame = business.Reputation.Score, known = business.Awareness.Demand;
            Assert.IsTrue(business.WaitADay());
            Assert.AreEqual((2, 9.0, DayPhase.Planning, false), (business.Day, business.Hour, business.Phase, business.IsNight));
            var day = business.LastDay;
            Assert.AreEqual((DayClosure.Preseason, 0, 0, 0), (day.Closure, day.Visitors.Visitors, day.PassesSold, day.Passholders));
            Assert.AreEqual(Money.Cents(funds.Settings.BeforeOpening(funds.Settings.OverheadDollars)), day.Report.Of(LedgerCategory.Overhead));
            Assert.AreEqual(Money.Cents(business.QuietDayDollars(true)), day.Report.ExpenseCents, "what the player is told a day costs, no more; too mild to make snow");
            Assert.AreEqual(business.QuietDayDollars(false) * funds.Settings.PreseasonCostShare, business.QuietDayDollars(true), 5.0, "buildings, lifts and trails as well as the overhead (D116), each in whole dollars");
            Assert.AreEqual(0, day.Report.RevenueCents);
            Assert.AreEqual(0.0, day.Forecast.ByWeather, "no weather keeps away who was not asked to come");
            Assert.AreEqual((fame, known), (business.Reputation.Score, business.Awareness.Demand));
            Assert.AreEqual((0, 0), (business.Goal.Days, business.Passes.Sold));
            Assert.IsNull(funds.Ledger.Check());
        }

        /// <summary>The owner's rule of 2026-12-29 (D116): a new game comes through November without a guest, with its guns turned on, and has money left.</summary>
        [Test]
        public void AWholeNovemberOfGettingReady_LeavesFourTenthsOfTheStartingCash([Values(3, 11, 19)] int seed)
        {
            using var lab = new EconomyLab(seed, winter: true);
            var business = lab.Business;
            for (int i = 0; i < 30; i++) Assert.IsTrue(business.WaitADay(), "day " + business.Day);
            Assert.AreEqual("Tue, Dec 1", business.Calendar.Describe(business.Day));
            TestContext.WriteLine("seed {0}: {1} left", seed, lab.Funds.Balance);
            Assert.Greater(lab.Funds.Balance, 0.4 * lab.Funds.Settings.StartingCashDollars);
            Assert.AreEqual(0, lab.Funds.Ledger.DebtCents);
            lab.CheckBooks();
        }

        /// <summary>And the snow of late November opens it without a single snow gun (D117).</summary>
        [Test]
        public void TheFirstGreatSnowfall_OpensTheResort_BeforeDecember([Values(3, 4, 5, 13, 17)] int seed)
        {
            using var lab = new EconomyLab(seed, winter: true);
            var business = lab.Business;
            foreach (var trail in business.Operations.Snow.Trails) trail.Care.Target = SnowTarget.Off;
            while (!business.CanOpenSeason && business.Day <= 30) Assert.IsTrue(business.WaitADay(), "day " + business.Day);
            TestContext.WriteLine("seed {0}: can open on {1}", seed, business.Calendar.Describe(business.Day));
            Assert.LessOrEqual(business.Day, 30);
            Assert.IsTrue(business.OpenSeason());
        }

        /// <summary>The owner's rule of 2026-12-30 (D127): the guns taken over with the resort, and those bought later, are off until the player turns them on.</summary>
        [Test]
        public void ANewGame_BeginsWithItsSnowGunsOff_AndTheyRunOnlyWhereThePlayerTurnsThemOn()
        {
            Assert.AreEqual(SnowTarget.Off, new EconomySettings().Snowmaking.AtFirst, "as the game is played");
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter);
            var business = _resort.NewBusiness(snow: true, preseason: true, guns: false);
            business.FixedWeather = _ => Frost;
            var mountain = business.Operations;
            Assert.AreEqual(2, mountain.Snow.Trails.Count(t => t.Care.GunsAreOff), "both trails that have guns");
            for (int i = 0; i < 3; i++) Assert.IsTrue(business.WaitADay());
            Assert.AreEqual((0.0, 0), (mountain.Snowmaking.MadeCubicMeters, _resort.Funds.Ledger.Entries.Count(e => e.Category == LedgerCategory.Snowmaking)), "in three days of frost");

            var plain = mountain.Snow.Trails.Single(t => !t.Care.HasGuns);
            Assert.IsFalse(plain.Care.GunsAreOff, "there are none to turn on");
            Assert.IsTrue(mountain.Snowmaking.Install(plain, new[] { 0, 1 }, 1, _resort.Funds));
            Assert.IsTrue(plain.Care.GunsAreOff, "new ones wait for the player as well");

            var first = mountain.Snow.Trails.First();
            first.Care.Target = SnowTarget.Standard;
            Assert.IsTrue(business.WaitADay());
            CollectionAssert.AreEqual(new[] { first.Trail.Id }, _resort.Funds.Ledger.Entries.Where(e => e.Category == LedgerCategory.Snowmaking).Select(e => e.Source.Id).Distinct(), "only there");
            Assert.Greater(first.ThinnestCm, 0.0);
            Assert.AreEqual(0.0, plain.ThinnestCm);
        }

        [Test]
        public void ThePlayerOpens_OnAMorningOfTheirOwn_AndFromThenOnEverythingIsOwed()
        {
            var business = Start(_ => Frost);
            Lay(business, 60);
            Assert.IsTrue(business.CanOpenSeason);
            for (int i = 0; i < 2; i++) Assert.IsTrue(business.WaitADay(), "nothing opens by itself");
            Assert.AreEqual((3, true), (business.Day, business.Preparing));
            Assert.Greater(business.Forecast().Total, 0.0, "who would come");

            Assert.IsTrue(business.OpenSeason());
            Assert.AreEqual((DayPhase.Open, 3, false), (business.Phase, business.OpenedOn, business.Preparing));
            while (!_resort.Traffic.DayOver) _resort.Traffic.AdvanceTicks(3_000);
            Assert.IsTrue(business.CloseDay());
            var day = business.LastDay;
            Assert.AreEqual((DayClosure.None, 1), (day.Closure, business.Goal.Days));
            Assert.Greater(day.Visitors.Admitted, 0);
            Assert.AreEqual(_resort.Funds.Settings.OverheadDollars * 100, day.Report.Of(LedgerCategory.Overhead));

            foreach (var trail in business.Operations.Snow.Trails) trail.Care.Target = SnowTarget.Off;
            business.SkipToMorning();
            Lay(business, 0);
            Assert.IsFalse(business.OpenSeason(), "it is open for the winter");
            Assert.IsTrue(business.OpenDay());
            Assert.AreEqual(DayClosure.NoTrail, business.LastDay.Closure);
            Assert.AreEqual(_resort.Funds.Settings.OverheadDollars * 100, business.LastDay.Report.Of(LedgerCategory.Overhead), "the staff is there now");
            var winter = business.SummaryOf(1);
            Assert.AreEqual((4, 2, 1, 3), (winter.Days.Count, winter.PreseasonDays, winter.ClosedDays, winter.OpenedOn));
            Assert.AreEqual(winter.Guests / 2.0, winter.GuestsPerDay);
        }

        /// <summary>Opens for the season on the first morning, with snow enough and no gun at work, and brings the day to its end.</summary>
        ResortBusiness Opened(Func<int, DayWeather> weather, int days = 0)
        {
            var business = Start(weather, days);
            Lay(business, 60);
            foreach (var trail in business.Operations.Snow.Trails) trail.Care.Target = SnowTarget.Off;
            Assert.IsTrue(business.OpenSeason());
            Assert.IsFalse(business.WaitADay(), "guests are here");
            while (!_resort.Traffic.DayOver) _resort.Traffic.AdvanceTicks(3_000);
            Assert.IsTrue(business.CloseDay());
            return business;
        }

        /// <summary>D120: cold weeks and then warm ones: the player of an open resort may rather wait.</summary>
        [Test]
        public void AfterTheOpening_ADayCanBeWaitedOutAsWell_AtThePriceOfAClosedOne()
        {
            var business = Opened(_ => Frost);
            var funds = _resort.Funds;
            Assert.IsTrue(business.WaitADay());
            Assert.AreEqual((2, 9.0, false, DayClosure.None), (business.Day, business.Hour, business.IsNight, business.LastDay.Closure), "in the evening only the night goes by");
            Assert.Greater(business.Forecast().Total, 0.0, "guests would come");

            bool told = false;
            business.PhaseChanged += b => told |= b.Waits && b.Phase == DayPhase.Planning;
            int holders = business.Passes.Holders;
            long quiet = business.QuietDayDollars(false);
            Assert.IsTrue(business.WaitADay());
            Assert.AreEqual((3, 9.0, DayPhase.Planning, false), (business.Day, business.Hour, business.Phase, business.IsNight), "the next morning");
            Assert.IsTrue(told && !business.Waits);
            var (day, report) = (business.LastDay, business.LastDay.Report);
            Assert.AreEqual((DayClosure.ByChoice, 0, 0.0), (day.Closure, day.Visitors.Visitors, day.KeptAway));
            Assert.AreEqual(quiet * 100, report.ExpenseCents - report.Of(LedgerCategory.Depreciation) - report.Of(LedgerCategory.Interest) - report.Of(LedgerCategory.Snowmaking) - report.Of(LedgerCategory.Grooming), "what the button said");
            Assert.AreEqual(funds.Settings.OverheadDollars * 100, report.Of(LedgerCategory.Overhead), "the staff is there");
            Assert.AreEqual(report.Of(LedgerCategory.PassRevenue), report.RevenueCents, "nobody bought a ticket or a meal; the passes earn their day");
            Assert.AreEqual(day.PassesSold, business.Passes.Holders - holders);
            StringAssert.Contains("as you decided", string.Join(" ", DayReview.Of(day)));
            Assert.AreEqual(2, business.Goal.Days, "it counts like every day of an open winter");

            Assert.AreEqual(DayClosure.None, business.RunDay().Closure);
            Assert.Greater(business.LastDay.Visitors.Admitted, 0, "and then they come again");
            var winter = business.SummaryOf(1);
            Assert.AreEqual((3, 0, 1, 1), (winter.Days.Count, winter.PreseasonDays, winter.ClosedDays, winter.OpenedOn));
            Assert.IsNull(funds.Ledger.Check());
        }

        [Test]
        public void WaitingOutADayThatIsShutAnyway_GoesToTheNextMorning_AndTheReasonStays()
        {
            var business = Opened(day => day == 2 ? Storm : Frost);
            business.SkipToMorning();
            Assert.IsTrue(business.WaitADay());
            Assert.AreEqual((3, 9.0, DayClosure.Weather), (business.Day, business.Hour, business.LastDay.Closure));
            Lay(business, 0);
            Assert.IsTrue(business.NoTrailOpen);
            Assert.IsTrue(business.WaitADay());
            Assert.AreEqual((4, 9.0, DayClosure.NoTrail), (business.Day, business.Hour, business.LastDay.Closure));
        }

        [Test]
        public void Waiting_EndsWithTheWinter_AndWhenABillIsOverdue()
        {
            var business = Opened(_ => Frost, days: 3);
            for (int i = 0; i < 3; i++) Assert.IsTrue(business.WaitADay()); // a night and two days
            Assert.AreEqual((2, 1), (business.SeasonEnded.ClosedDays, business.SeasonEnded.OpenedOn));
            Assert.IsFalse(business.WaitADay(), "the winter is over");
            CleanUp();

            business = Opened(_ => Frost);
            var funds = _resort.Funds;
            Assert.IsTrue(funds.Charge(LedgerCategory.Construction, funds.Balance - 100, LedgerSource.Resort, "Spent", "spent", 0.0));
            for (int i = 0; i < 20 && business.WaitADay(); i++) { }
            var at = (business.Day, business.Hour);
            Assert.AreEqual(SolvencyState.MustSettle, business.Solvency.State);
            Assert.IsFalse(business.WaitADay() || business.Waits, "first the bills");
            Assert.AreEqual(at, (business.Day, business.Hour));
        }

        [Test]
        public void WhereDaysOpenByThemselves_OnlyTheOneDayIsWaitedOut()
        {
            var business = Opened(_ => Frost);
            business.SkipToMorning();
            business.AutoContinue = true;
            Assert.IsTrue(business.WaitADay());
            Assert.AreEqual((3, DayPhase.Open, DayClosure.ByChoice), (business.Day, business.Phase, business.LastDay.Closure));
        }

        [Test]
        public void WhateverIsMissing_KeepsTheResortClosed()
        {
            var business = Start(day => day == 2 ? Storm : Frost);
            Lay(business, 60);
            var lift = _resort.Lifts.Lifts.Lifts[0];
            lift.Operation.Close();
            CollectionAssert.Contains(Missing(business), "A lift that runs");
            lift.Operation.Open();
            foreach (var kind in new[] { FacilityKind.Lodge, FacilityKind.ParkingLot })
                Assert.IsFalse(_resort.Facilities.SetOpen(_resort.Facilities.Plan.Sites.Single(s => s.Kind == kind), false), "the last place to buy a ticket and to park never close");

            Assert.IsEmpty(Missing(business));
            Assert.IsTrue(business.WaitADay());
            CollectionAssert.AreEqual(new[] { "Weather to open in" }, Missing(business));
            Assert.IsFalse(business.OpenSeason());
            Assert.IsTrue(business.WaitADay());
            Assert.IsTrue(business.OpenSeason());
        }

        [Test]
        public void Watching_GoesOnDayByDay_ButNotOnceTheCashIsGone()
        {
            var business = Start(_ => Mild);
            var funds = _resort.Funds;
            Assert.IsTrue(business.OpenDay());
            business.TimePasses = true;
            business.Watch(24.0);
            Assert.AreEqual((3, true), (business.Day, business.TimePasses), "the next day goes by as well");
            Assert.IsTrue(funds.Charge(LedgerCategory.Construction, funds.Balance - 100, LedgerSource.Resort, "Spent", "spent", 0.0));
            business.Watch(24.0);
            Assert.AreEqual((4, false), (business.Day, business.TimePasses), "short of cash: the player has to see to it");
            Assert.Less(funds.BalanceCents, 0);
            Assert.AreEqual(SolvencyState.Short, business.Solvency.State);
        }

        [Test]
        public void TheSnowAhead_CountsTheDaysBeforeTheOpening_AsDaysWithoutGuests()
        {
            var business = Start(_ => Frost);
            Lay(business, 20);
            var mountain = business.Operations;
            Assert.IsTrue(business.CanOpenSeason, "its trails are open");
            double Told() => mountain.SnowmakingAhead(_ => (Frost.MinC, Frost.MaxC)).CubicMeters;
            double told = Told(), made = mountain.Snowmaking.MadeCubicMeters;
            Assert.IsTrue(business.WaitADay());
            Assert.AreEqual(told, mountain.Snowmaking.MadeCubicMeters - made, 0.02 * told, "the guns worked by day too");

            Assert.IsTrue(business.OpenSeason());
            told = Told();
            made = mountain.Snowmaking.MadeCubicMeters;
            _resort.Traffic.AdvanceTicks(36_000);
            Assert.AreEqual(0.0, mountain.Snowmaking.MadeCubicMeters - made, "guests are here");
        }

        [Test]
        public void ANewWinter_IsClosedAgain_AndOldPassesAreRenewedWhenItOpens()
        {
            var business = Start(_ => Frost, days: 3);
            Lay(business, 60);
            int holders = business.Passes.Holders;
            Assert.IsTrue(business.OpenSeason());
            while (!_resort.Traffic.DayOver) _resort.Traffic.AdvanceTicks(3_000);
            business.CloseDay();
            Assert.That(business.Passes.Holders, Is.GreaterThanOrEqualTo(holders), "those of the first winter need no new pass");
            while (business.SeasonEnded == null) business.RunDay();
            Assert.AreEqual((0, 1), (business.SeasonEnded.PreseasonDays, business.SeasonEnded.OpenedOn));
            Assert.AreEqual(0, _resort.Funds.Ledger.DeferredPassCents);
            Assert.IsFalse(business.Preparing || business.WaitADay());

            holders = business.Passes.Holders;
            Assert.IsTrue(business.ContinueToNextSeason());
            Assert.IsTrue(business.Preparing);
            Assert.AreEqual(0.0, business.Operations.Snow.Trails.Max(t => t.DeepestCm), "the summer took the snow");
            Assert.IsTrue(business.WaitADay());
            int sold = business.Passes.Sold;
            Lay(business, 60);
            Assert.IsTrue(business.OpenSeason());
            Assert.Greater(business.Passes.Sold - sold, 1);
            Assert.AreEqual(business.Passes.Sold - sold, business.Passes.Holders, "only who has bought again");
            Assert.Less(business.Passes.Holders, holders);
        }

        [Test]
        public void AWinterThatNeverOpened_EndsAllTheSame()
        {
            var business = Start(_ => Mild, days: 3);
            for (int i = 0; i < 3; i++) Assert.IsTrue(business.WaitADay());
            Assert.AreEqual((3, 0, 0), (business.SeasonEnded.PreseasonDays, business.SeasonEnded.OpenedOn, business.SeasonEnded.Guests));
            Assert.IsTrue(business.ContinueToNextSeason());
            Assert.IsTrue(business.Preparing);
        }
    }
}
