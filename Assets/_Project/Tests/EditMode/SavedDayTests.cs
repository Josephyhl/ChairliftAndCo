using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The acceptance comparison of M12: a resort that is saved at some moment, written, read and put back into an empty scene goes on exactly as the one
    /// that was never left. Both run on to the same ticks and are compared in every field a save keeps, to the last bit: money, guests, lines,
    /// chairs, weather, snow, and with them all that chance will still bring.
    /// </summary>
    public sealed class SavedDayTests
    {
        const int Seed = 7;

        /// <summary>The resort on a morning it can open, saved: every case begins with one of them.</summary>
        static (LedgerState Ledger, ResortState Resort) s_snowy, s_bare;

        readonly List<EconomyLab> _labs = new List<EconomyLab>();
        Func<EconomySettings> _economy;
        Func<int, DayWeather> _weather;

        [SetUp]
        public void SetUp()
        {
            _economy = null;
            _weather = null;
            UnityEngine.Debug.Log("SCENARIO " + TestContext.CurrentContext.Test.Name);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var lab in _labs) lab.Dispose();
            _labs.Clear();
        }

        // ---- The games ----

        /// <summary>All there is to know of a game at one tick.</summary>
        static (LedgerState Ledger, ResortState Resort) Now(EconomyLab lab)
        {
            var resort = lab.Business.Capture(); // first, as the game does it
            return (lab.Funds.Ledger.Capture().ToState(), resort);
        }

        /// <summary>Through the bytes of a whole company and the check that every loaded or imported file has to pass.</summary>
        static (LedgerState Ledger, ResortState Resort) Written((LedgerState Ledger, ResortState Resort) state)
        {
            var company = CompanyState.Begin(new NewCompany { ResortName = "Test" }, Seed);
            company.Finance = new CompanyState.FinanceState { Ledger = state.Ledger };
            company.Clock.Speed = 1.0;
            (state.Resort.Name, state.Resort.RegionId) = (company.Resorts[0].Name, company.Resorts[0].RegionId);
            company.Resorts[0] = state.Resort;
            byte[] game = CompanyFile.Write(company);
            state.Resort.Name = state.Resort.RegionId = null; // the names are the company's, not the scene's
            string keep = Environment.GetEnvironmentVariable("CHAIRLIFT_KEEP_STATES"); // for looking at them outside Unity
            if (!string.IsNullOrEmpty(keep)) System.IO.File.WriteAllBytes(System.IO.Path.Combine(keep, TestContext.CurrentContext.Test.MethodName + "-" + CompanyFile.Print(game).Substring(0, 6).Replace('/', '_') + ".state"), game);
            var read = CompanyFile.Read(game, SaveSchema.Current);
            Assert.AreEqual(CompanyFile.Print(game), CompanyFile.Print(CompanyFile.Write(read)), "the same bytes again");
            return (read.Finance.Ledger, read.Resorts[0]);
        }

        EconomyLab Game((LedgerState Ledger, ResortState Resort) saved)
        {
            var (ledger, resort) = Written(saved);
            var lab = new EconomyLab(Seed, ledger, resort, _economy?.Invoke(), _weather);
            _labs.Add(lab);
            return lab;
        }

        /// <summary>A winter of its own up to a day on which it can open: after a week of snow, or in dry frost on the first day the guns have made just enough.</summary>
        EconomyLab Ready(bool bare = false)
        {
            ref var ready = ref bare ? ref s_bare : ref s_snowy;
            if (ready.Resort == null)
            {
                using var lab = new EconomyLab(Seed, winter: true);
                lab.Business.FixedWeather = _ => new DayWeather(-9, -4, snowCm: bare ? 0 : 14);
                for (int day = 0; day < 80 && (!lab.Business.CanOpenSeason || !bare && day < 7); day++) Assert.IsTrue(lab.Business.WaitADay());
                Assert.IsTrue(lab.Business.CanOpenSeason);
                ready = Now(lab);
            }

            return Game(ready);
        }

        /// <summary>Saves, writes, reads and loads.</summary>
        EconomyLab Loaded(EconomyLab from)
        {
            var to = Game(Now(from));
            Same(from, to, "right after loading");
            return to;
        }

        static void Same((LedgerState Ledger, ResortState Resort) one, EconomyLab two, string when)
        {
            var now = Now(two);
            Assert.IsNull(StateDiff.First(one.Ledger, now.Ledger, "Ledger"), when);
            Assert.IsNull(StateDiff.First(one.Resort, now.Resort, "Resort"), when);
            Assert.AreEqual(0, two.Funds.Ledger.DuplicatesRefused, when);
            Assert.IsNull(two.Funds.Ledger.Check(), when);
        }

        static void Same(EconomyLab one, EconomyLab two, string when)
        {
            Same(Now(one), two, when);
            Assert.AreEqual(one.Funds.BalanceCents, two.Funds.BalanceCents, when);
            for (int ahead = 0; ahead <= 7; ahead++) Assert.AreEqual(one.Business.WeatherOn(one.Business.Day + ahead), two.Business.WeatherOn(two.Business.Day + ahead), when);
            for (int ahead = 1; ahead <= 6; ahead++)
                Assert.AreEqual(one.Business.ExpectedOn(one.Business.Day + ahead)?.Likely, two.Business.ExpectedOn(two.Business.Day + ahead)?.Likely, when + ": the forecast");
        }

        static void Run(EconomyLab lab, double toHours)
        {
            var traffic = lab.Business.Traffic;
            Assert.AreEqual(DayPhase.Open, lab.Business.Phase, lab.Business.LastDay?.Closure + ", " + lab.Business.Solvency.State + ", " + lab.Business.WeatherOn(lab.Business.Day - 1));
            while (!traffic.DayOver && traffic.LiftSeconds < toHours * 3600 - 0.05) traffic.AdvanceTicks(Math.Clamp((long)Math.Round((toHours * 3600 - traffic.LiftSeconds) * 10), 1, 600));
        }

        static void Finish(EconomyLab lab)
        {
            Run(lab, 24);
            Assert.IsTrue(lab.Business.CloseDay());
        }

        /// <summary>Both go on: through the day hour by hour, the night, and another day.</summary>
        static void GoOnAlike(EconomyLab one, EconomyLab two, bool anotherDay = true)
        {
            if (one.Business.Phase == DayPhase.Open)
            {
                for (double hour = Math.Ceiling(one.Business.Traffic.LiftSeconds / 3600.0 + 1e-6); hour < 8; hour++)
                {
                    Run(one, hour);
                    Run(two, hour);
                    Same(one, two, "at " + hour + " h");
                }

                Finish(one);
                Finish(two);
                Same(one, two, "in the evening");
            }

            if (!anotherDay) return;
            Assert.AreEqual(one.Business.SkipToMorning(), two.Business.SkipToMorning());
            Same(one, two, "the next morning");
            one.Business.RunDay();
            two.Business.RunDay();
            Same(one, two, "the next evening");
        }

        static List<(int, double)> Line(BuiltLift lift) => Enumerable.Range(0, lift.Operation.Queue.Count).Select(i => (lift.Operation.Queue[i].GuestId, lift.Operation.Queue[i].JoinedSeconds)).ToList();

        static int Waiting(EconomyLab lab) => lab.Resort.Guests.Roster.Guests.Count(g => g.State == GuestState.Queueing);

        // ---- The day ----

        [TestCase(0.0, TestName = "At opening")]
        [TestCase(0.05, TestName = "When the first cars come")]
        [TestCase(1.0, TestName = "In the morning")]
        [TestCase(3.4, TestName = "At noon")]
        [TestCase(5.5, TestName = "In the afternoon")]
        [TestCase(7.05, TestName = "After closing, with the last ones going home")]
        public void ADayWithGuests_GoesOn(double hours)
        {
            if (s_day == null) PlayTheDay();
            var loaded = Game(s_day[hours]);
            foreach (double hour in s_day.Keys.Where(h => h >= hours && h < Evening))
            {
                Run(loaded, hour);
                Same(s_day[hour], loaded, "at " + hour + " h");
            }

            Finish(loaded);
            Same(s_day[Evening], loaded, "in the evening");
            if (hours != 0.0 && hours != 3.4) return;
            Assert.IsTrue(loaded.Business.SkipToMorning());
            loaded.Business.RunDay();
            Same(s_day[NextEvening], loaded, "the next evening");
        }

        const double Evening = 100.0, NextEvening = 101.0;

        /// <summary>One day without a save, and the evening after the next, looked at again and again: what every saved one has to be like.</summary>
        static SortedDictionary<double, (LedgerState Ledger, ResortState Resort)> s_day;

        void PlayTheDay()
        {
            var lab = Ready();
            Assert.IsTrue(lab.Business.OpenSeason());
            var day = new SortedDictionary<double, (LedgerState Ledger, ResortState Resort)>();
            foreach (double hour in new[] { 0.0, 0.05, 1.0, 2.0, 3.0, 3.4, 4.0, 5.0, 5.5, 6.0, 7.0, 7.05 })
            {
                Run(lab, hour);
                day[hour] = Now(lab);
            }

            Finish(lab);
            day[Evening] = Now(lab);
            Assert.Greater(lab.Business.LastDay.Visitors.Admitted, 20, "it is a real day");
            Assert.IsTrue(lab.Business.SkipToMorning());
            lab.Business.RunDay();
            day[NextEvening] = Now(lab);
            Assert.Greater(lab.Business.LastDay.Visitors.Admitted, 20, "and another one");
            s_day = day;
        }

        [Test]
        public void TrailsWornBareByNoon_AreClosedInBoth()
        {
            _weather = _ => new DayWeather(4, 14); // a warm day on snow that is only just enough
            var lab = Ready(bare: true);
            Assert.IsTrue(lab.Business.OpenSeason());
            Run(lab, 1.0);
            Assert.IsTrue(lab.Business.Operations.Snow.Trails.Any(t => t.IsOpen), "saved while there is still something to ski");
            GoOnAlike(lab, Loaded(lab), anotherDay: false);
            Assert.IsTrue(lab.Business.Operations.Snow.Trails.All(t => !t.IsOpen), "the cover did not last");
        }

        [Test]
        public void LongLines_KeepTheirOrder()
        {
            _weather = _ => new DayWeather(-8, -2);
            _economy = () =>
            {
                var economy = new EconomySettings();
                economy.Facilities[(int)FacilityKind.ParkingLot].Levels[1].Adds = new FacilityCapacity(parkingSpaces: 1_000);
                economy.Facilities[(int)FacilityKind.Lodge].Levels[1].Adds = new FacilityCapacity(ticketServers: 30, rentalCounters: 30, rentalSets: 1_000);
                return economy;
            };
            var lab = Ready();
            lab.Funds.Receive(LedgerCategory.LoanDrawn, 50_000, LedgerSource.Bank, "to build", "test:money");
            lab.Enlarge(lab.Site(FacilityKind.ParkingLot));
            lab.Enlarge(lab.Site(FacilityKind.Lodge));
            lab.Business.Awareness.Restore(2_500.0, 0.0);
            Assert.IsTrue(lab.Business.OpenSeason());
            Run(lab, 1.5);
            Assert.Greater(Waiting(lab), 100, "people wait for the lift: " + string.Join(", ", lab.Resort.Guests.Roster.Guests.GroupBy(g => g.State).Select(g => g.Key + " " + g.Count())));
            var loaded = Loaded(lab);
            foreach (var (a, b) in lab.Resort.Lifts.Lifts.Lifts.Zip(loaded.Resort.Lifts.Lifts.Lifts, (a, b) => (a, b)))
                Assert.AreEqual(Line(a), Line(b));
            GoOnAlike(lab, loaded, anotherDay: false);
        }

        [Test]
        public void LiftsHeldByTheWind_StartAgainAtTheSameTick()
        {
            _weather = _ => new DayWeather(-6, 1, windKmh: 40, gustKmh: 78, gustHour: 10.5, gustHours: 2.0);
            var lab = Ready();
            Assert.IsTrue(lab.Business.OpenSeason());
            for (double hour = 0.5; hour < 4 && lab.Resort.Lifts.Lifts.Lifts[0].Operation.Wind != LiftWindState.Hold; hour += 0.1) Run(lab, hour);
            Assert.AreEqual(LiftWindState.Hold, lab.Resort.Lifts.Lifts.Lifts[0].Operation.Wind);
            GoOnAlike(lab, Loaded(lab));
        }

        [Test]
        public void ASnowstorm_ClosesTheResort_AndTheNextDayOpens()
        {
            int storm = 0;
            _weather = day => day == storm ? new DayWeather(-9, -4, 70, windKmh: 35, gustKmh: 55) : new DayWeather(-8, -2);
            var lab = Ready();
            storm = lab.Business.Day + 1;
            Assert.IsTrue(lab.Business.OpenSeason());
            Finish(lab);
            lab.Business.PassNight(5.0);
            var before = Loaded(lab);
            GoOnAlike(lab, before);
            Assert.AreEqual(DayClosure.Weather, lab.Business.LastDay.Closure);
            GoOnAlike(lab, Loaded(lab));
            Assert.AreEqual(DayClosure.None, lab.Business.LastDay.Closure);
        }

        [Test]
        public void ADayThePlayerWaitedOut_IsRemembered_AndTheNextOneOpens()
        {
            var lab = Ready();
            Assert.IsTrue(lab.Business.OpenSeason());
            Finish(lab);
            for (int i = 0; i < 2; i++) Assert.IsTrue(lab.Business.WaitADay()); // the night, and then a day
            var loaded = Loaded(lab);
            Assert.AreEqual((DayClosure.ByChoice, 0), (loaded.Business.LastDay.Closure, loaded.Business.LastDay.Visitors.Admitted));
            GoOnAlike(lab, loaded);
            Assert.AreEqual(DayClosure.None, loaded.Business.LastDay.Closure);
        }

        [Test]
        public void ANightOfSnowmakingAndGrooming_GoesOnAtAnyHour()
        {
            _weather = _ => new DayWeather(-12, -6);
            _economy = () => new EconomySettings { StartingCashDollars = 200_000 };
            var lab = Ready();
            lab.Funds.Receive(LedgerCategory.LoanDrawn, 90_000, LedgerSource.Bank, "for guns", "test:money");
            var mountain = lab.Business.Operations;
            Assert.IsTrue(mountain.Grooming.Buy(GroomerKind.Standard, lab.Funds));
            foreach (var trail in mountain.Snow.Trails) (trail.Care.Target, trail.Care.Grooming) = (SnowTarget.Maximum, GroomingPolicy.Daily);
            Assert.IsTrue(lab.Business.OpenSeason());
            Finish(lab);
            bool cats = false, guns = false;
            while (lab.Business.IsNight)
            {
                cats |= mountain.Groomers.Any(c => c.Activity != GroomerActivity.Parked);
                guns |= mountain.Snowmakers.Any();
                var loaded = Loaded(lab);
                Assert.AreEqual(mountain.Groomers, loaded.Business.Operations.Groomers, "the snowcats are where they were");
                double until = mountain.Hours + 2.4;
                Assert.AreEqual(lab.Business.PassNight(until), loaded.Business.PassNight(until));
                Same(lab, loaded, "at night");
                if (_labs.Count == 4) GoOnAlike(Loaded(lab), loaded);
            }

            Assert.IsTrue(cats && guns, "there was work to do at night");
            GoOnAlike(lab, Loaded(lab), anotherDay: false);
        }

        // ---- The winter ----

        [Test]
        public void GettingReady_GoesOn_AndOpensOnTheSameDay()
        {
            var lab = new EconomyLab(Seed, winter: true);
            _labs.Add(lab);
            for (int day = 0; day < 5; day++) lab.Business.WaitADay();
            lab.Business.OpenDay(); // evening
            var evening = Loaded(lab);
            for (int day = 0; day < 6; day++)
            {
                lab.Business.WaitADay();
                evening.Business.WaitADay();
                Same(lab, evening, "after " + day + " more days of getting ready");
            }

            var morning = Loaded(lab);
            for (int day = 0; day < 70 && !lab.Business.CanOpenSeason; day++)
            {
                lab.Business.WaitADay();
                morning.Business.WaitADay();
                Assert.AreEqual(lab.Business.CanOpenSeason, morning.Business.CanOpenSeason);
            }

            Same(lab, morning, "on the opening day");
            Assert.IsTrue(lab.Business.OpenSeason() && morning.Business.OpenSeason());
            GoOnAlike(lab, morning, anotherDay: false);
        }

        [Test]
        public void TheEndOfAWinter_AndTheNextOne()
        {
            _weather = _ => new DayWeather(-8, -2);
            Ready();
            var last = new SeasonCalendar().DateOf(s_snowy.Ledger.Day + 1);
            _economy = () =>
            {
                var economy = new EconomySettings();
                economy.Region.Season.Closes = DateRule.On(last.Month, last.Day);
                return economy;
            };
            var lab = Game(s_snowy);
            Assert.IsTrue(lab.Business.OpenSeason());
            Finish(lab);
            lab.Business.SkipToMorning();
            Assert.IsTrue(lab.Business.OpenDay());
            Run(lab, 4);
            var lastDay = Loaded(lab);
            Finish(lab);
            Finish(lastDay);
            Same(lab, lastDay, "when the winter is over");
            Assert.IsNotNull(lastDay.Business.SeasonEnded);
            Assert.AreEqual(lab.Business.SeasonEnded.Report.NetResultCents, lastDay.Business.SeasonEnded.Report.NetResultCents);

            var over = Loaded(lab);
            Assert.IsNotNull(over.Business.SeasonEnded);
            Assert.IsTrue(lab.Business.ContinueToNextSeason() && over.Business.ContinueToNextSeason());
            for (int day = 0; day < 4; day++)
            {
                lab.Business.WaitADay();
                over.Business.WaitADay();
                Same(lab, over, "day " + day + " of the second winter");
            }
        }

        [Test]
        public void Bankruptcy_IsFinal_AlsoAfterLoading()
        {
            var lab = Ready();
            Assert.IsTrue(lab.Business.OpenSeason());
            lab.Funds.Charge(LedgerCategory.Overhead, lab.Funds.Balance + lab.Business.WithinReach + 60_000, LedgerSource.Resort, "more than can ever be had", "test:gone");
            var broke = Loaded(lab);
            for (int day = 0; day < 4 && !lab.Business.Bankrupt; day++)
            {
                if (lab.Business.Phase == DayPhase.Open) Finish(lab);
                if (broke.Business.Phase == DayPhase.Open) Finish(broke);
                Same(lab, broke, "going down");
                foreach (var each in new[] { lab, broke })
                {
                    each.Business.SetTicketPrice(0);
                    each.Business.SkipToMorning();
                    each.Business.OpenDay();
                }
            }

            Assert.IsTrue(lab.Business.Bankrupt && broke.Business.Bankrupt);
            var after = Loaded(lab);
            Assert.IsTrue(after.Business.Bankrupt);
            Assert.IsFalse(after.Business.OpenDay(), "it stays closed");
            after.Business.EnterSandbox();
            Assert.IsTrue(after.Business.SkipToMorning() | after.Business.OpenDay(), "but can go on in the sandbox as before");
        }

        // ---- What the player does ----

        /// <summary>More of everything, bought in one evening.</summary>
        EconomyLab Grown()
        {
            _weather = _ => new DayWeather(-8, -2);
            var lab = Ready();
            lab.Funds.Receive(LedgerCategory.LoanDrawn, 900_000, LedgerSource.Bank, "to build", "test:money");
            lab.Build(EconomyLab.SecondChair);
            lab.Build(EconomyLab.WestRidge);
            lab.Build(FacilityKind.Restaurant);
            return lab;
        }

        [Test]
        public void EverythingThePlayerCanDo_ComesBack()
        {
            var lab = Grown();
            lab.Build(FacilityKind.TicketOffice);
            var sold = lab.Build(FacilityKind.RentalShop);
            lab.Build(FacilityKind.ParkingLot);
            lab.Enlarge(lab.Site(FacilityKind.Restaurant));
            Assert.IsTrue(lab.Resort.Facilities.Sell(sold));
            foreach (var trail in lab.Business.Operations.Snow.Trails) lab.Business.Operations.Snowmaking.Put(trail, trail.Segments.Select(s => s.Index).Take(3), 1);
            lab.Business.Operations.Snowmaking.DailyLimitDollars = 700;
            Assert.IsTrue(lab.Business.Operations.Snowmaking.Enlarge(lab.Funds));
            lab.Business.SetTicketPrice(61);
            lab.Business.SetMealPrice(17);
            lab.Resort.Facilities.AdjustMeals(lab.Resort.Facilities.Restaurants.All[0], 30);
            Assert.IsNull(lab.Resort.Trails.RenameTrail(lab.Resort.Trails.BuiltTrails[0].Id, "Grandfather's Run"));
            var loaded = Loaded(lab);
            Assert.IsTrue(lab.Business.OpenSeason() && loaded.Business.OpenSeason());
            GoOnAlike(lab, loaded, anotherDay: false);
            Assert.Greater(loaded.Business.LastDay.Visitors.Admitted, 20, "it is a real day");
        }

        [Test]
        public void ClosedAndTakenDownInTheMiddleOfADay_ComesBack()
        {
            var lab = Grown();
            Assert.IsTrue(lab.Business.OpenSeason());
            Run(lab, 2.0);
            var lifts = lab.Resort.Lifts;
            int second = lifts.Lifts.Lifts[1].Id, west = lifts.Lifts.Lifts[2].Id;
            lifts.CloseLift(second);
            lab.Business.Operations.Snow.Trails.Last().Care.Closed = true;
            Run(lab, 2.1);
            Loaded(lab);
            Run(lab, 3.0);
            StringAssert.Contains("removed", lifts.RemoveLift(second)); // with people on their way to it
            var after = Loaded(lab);
            Assert.IsNull(after.Resort.Lifts.Lifts.Find(second));
            Assert.IsNotNull(after.Resort.Lifts.Lifts.Find(west));
            Assert.AreEqual(lab.Resort.View.GetComponent<Runtime.Vegetation.ForestView>().Checksum, after.Resort.View.GetComponent<Runtime.Vegetation.ForestView>().Checksum, "no tree more, no tree less");
            GoOnAlike(lab, after, anotherDay: false);
        }

        /// <summary>Sold and saved in the same moment, before its guests have heard of it.</summary>
        [Test]
        public void ARestaurantSoldWithPeopleAtItsTables_ComesBack()
        {
            var lab = Grown();
            Assert.IsTrue(lab.Business.OpenSeason());
            var site = lab.Site(FacilityKind.Restaurant);
            int Eating() => lab.Resort.Guests.Roster.Guests.Count(g => lab.Business.Traffic.EatingAt(g.Id)?.Site == site);
            for (double hour = 2.5; hour < 6 && Eating() < 3; hour += 0.05) Run(lab, hour);
            Assert.GreaterOrEqual(Eating(), 3, "people eat there");
            Assert.IsTrue(lab.Resort.Facilities.Sell(site));
            GoOnAlike(lab, Loaded(lab), anotherDay: false);
        }

        /// <summary>The first thing done in a game that was just loaded, with time still standing, does what it would have done in the old one.</summary>
        [Test]
        public void ATrailTakenDownRightAfterLoading_IsMissedByWhoeverSkisIt()
        {
            var lab = Grown();
            Assert.IsTrue(lab.Business.OpenSeason());
            Run(lab, 2.5);
            var loaded = Loaded(lab);
            int before = lab.Business.Traffic.Recoveries;
            foreach (var game in new[] { lab, loaded })
                foreach (int id in game.Resort.Trails.BuiltTrails.Skip(1).Select(t => t.Id).Reverse().ToArray()) Assert.IsNull(game.Resort.Trails.RemoveTrail(id));
            Run(lab, 2.6);
            Run(loaded, 2.6);
            Assert.Greater(lab.Business.Traffic.Recoveries, before, "somebody was on one of them");
            Same(lab, loaded, "after the next ticks");
            GoOnAlike(lab, loaded, anotherDay: false);
        }

        /// <summary>The ways of the snowcats follow what is there, in both games alike.</summary>
        [Test]
        public void WhatIsBuiltAndTakenDownAtNight_LeadsTheSnowcatsTheSameWay()
        {
            var lab = Grown();
            foreach (var trail in lab.Business.Operations.Snow.Trails) trail.Care.Grooming = GroomingPolicy.Daily;
            Assert.IsTrue(lab.Business.OpenSeason());
            Finish(lab);
            var mountain = lab.Business.Operations;
            for (double hour = Math.Ceiling(mountain.Hours); lab.Business.IsNight && mountain.Groomers.All(c => c.Activity == GroomerActivity.Parked); hour++) lab.Business.PassNight(hour);
            Assert.IsTrue(mountain.Groomers.Any(c => c.Activity != GroomerActivity.Parked), "the snowcats are out");
            Assert.IsNull(lab.Resort.Trails.RemoveTrail(lab.Resort.Trails.BuiltTrails.Last().Id));
            var loaded = Loaded(lab);
            Assert.AreEqual(mountain.Groomers, loaded.Business.Operations.Groomers, "the snowcats are where they were");
            while (lab.Business.IsNight)
            {
                double until = mountain.Hours + 1.0;
                Assert.AreEqual(lab.Business.PassNight(until), loaded.Business.PassNight(until));
                Same(lab, loaded, "at night");
            }
        }

        [Test]
        public void LoadingAgainAndAgain_ChangesNothing()
        {
            var lab = Ready();
            Assert.IsTrue(lab.Business.OpenSeason());
            var copy = Loaded(lab);
            for (int i = 1; i <= 12; i++)
            {
                double hour = 0.55 * i;
                Run(lab, hour);
                Run(copy, hour);
                var next = Loaded(copy);
                copy.Dispose();
                _labs.Remove(copy);
                copy = next;
            }

            Same(lab, copy, "after being loaded twelve times");
            GoOnAlike(lab, copy);
        }
    }
}
