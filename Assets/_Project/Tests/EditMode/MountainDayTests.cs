using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The snow under a running resort: its days, nights, guests and weather (M10).</summary>
    public sealed class MountainDayTests
    {
        DemoResortFixture _resort;

        [TearDown]
        public void CleanUp()
        {
            _resort?.Dispose();
            _resort = null;
        }

        ResortBusiness Start(Func<int, DayWeather> weather, int seed = 5)
        {
            _resort?.Dispose();
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter);
            _resort.Guests.GameSeed = seed;
            var business = _resort.NewBusiness(snow: true);
            business.FixedModifiers = Quiet;
            business.FixedWeather = weather;
            return business;
        }

        /// <summary>Three weeks of snow before the season, then <paramref name="then"/>.</summary>
        static Func<int, DayWeather> Snowy(DayWeather then) => day => day < 1 ? new DayWeather(-8, -3, snowCm: 12) : then;

        /// <summary>Just enough to open, and frost from then on: the guns have work every night.</summary>
        static DayWeather Thin(int day) => day < 1 ? new DayWeather(-8, -3, snowCm: 4) : Frost;

        /// <summary>A handful of guests: what is looked at here is the mountain.</summary>
        static readonly DemandModifiers Quiet = new DemandModifiers(0.06, 1.0);

        static readonly DayWeather Frost = new DayWeather(-9, -4), Thaw = new DayWeather(2, 11);

        static List<SnowPack> PacksOf(ResortBusiness business) => business.Operations.Snow.Trails.SelectMany(t => t.Segments.Select(s => t[s.Index])).ToList();

        // 10.4 Wear

        [Test]
        public void Runs_WearTheSnow_AndGuestsSayWhatTheyThinkOfIt()
        {
            var business = Start(Snowy(Frost));
            var snow = business.Operations.Snow;
            foreach (var trail in snow.Trails)
                for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, new SnowPack { NaturalCm = 60, Ice = 1 });
            Assert.AreEqual(0.0, snow.WornCubicMeters);
            business.RunDay();
            Assert.Greater(snow.WornCubicMeters, 0.0);
            var skied = _resort.Guests.Roster.Guests.Where(g => g.Satisfaction.Count(SatisfactionDriver.Runs) > 0).ToList();
            Assert.Greater(skied.Count, 5);
            foreach (var guest in skied)
            {
                Assert.Less(guest.Satisfaction.Total(SatisfactionDriver.Snow), 0.0);
                Assert.AreEqual(guest.Satisfaction.Count(SatisfactionDriver.Runs), guest.Satisfaction.Count(SatisfactionDriver.Snow), "once a run");
            }

            StringAssert.StartsWith("ice on ", skied[0].Satisfaction.Events.First(e => e.Driver == SatisfactionDriver.Snow).Reason);
        }

        // 10.2 Weather

        [Test]
        public void ADayAndItsNight_PassForTheSnow_AtAnySpeed()
        {
            var results = new List<(double, List<SnowPack>)>();
            foreach (long step in new long[] { 7, 6000 })
            {
                var business = Start(Snowy(Thaw));
                double before = business.Operations.Snow.Trails.Sum(t => t.AverageCm);
                Assert.AreEqual(9.0, business.Operations.Hours, 1e-9, "the morning of the first day");
                business.RunDay(step);
                Assert.That(business.Operations.Hours, Is.InRange(16.0, 20.0), "the evening");
                business.RunDay(step);
                Assert.That(business.Operations.Hours, Is.InRange(40.0, 44.0), "the night has passed, and another day");
                Assert.Less(business.Operations.Snow.Trails.Sum(t => t.AverageCm), before);
                results.Add((business.Operations.Hours, PacksOf(business)));
            }

            Assert.AreEqual(results[0].Item1, results[1].Item1);
            CollectionAssert.AreEqual(results[0].Item2, results[1].Item2);
        }

        [Test]
        public void ADayTheResortStaysShut_PassesForTheSnowAsWell()
        {
            var storm = new DayWeather(-9, -4, snowCm: 80);
            var business = Start(day => day == 1 ? storm : Snowy(Frost)(day));
            business.Operations.Snow.Trails.First().Care.Grooming = GroomingPolicy.Never; // a snowcat would pack it
            double before = business.Operations.Snow.Trails.First().AverageCm;
            Assert.IsTrue(business.RunDay().Impact.Closed);
            business.OpenDay();
            Assert.AreEqual(33.0, business.Operations.Hours, 1e-9);
            Assert.Greater(business.Operations.Snow.Trails.First().AverageCm, before + 8.0, "it snowed all of that day");
        }

        [Test]
        public void ANewTrail_TakesOverTheSnowOnItsGround_AndCanBeBuiltWithoutAny()
        {
            foreach (bool snow in new[] { true, false })
            {
                var business = Start(snow ? Snowy(Frost) : _ => Thaw);
                var before = business.Operations.Snow.Trails.Select(t => t.Trail.Id).ToList();
                _resort.Funds.Unlimited = true;
                Assert.IsTrue(_resort.View.GetComponent<DemoResortBuilder>().Build(EconomyLab.Meadow, _resort.Funds).Complete);
                var added = business.Operations.Snow.Trails.Single(t => !before.Contains(t.Trail.Id));
                for (int i = 0; i < added.Segments.Count; i++)
                {
                    var ground = business.Operations.Snow.Ground(added.Segments[i].ElevationMeters, added.Segments[i].Exposure);
                    Assert.AreEqual(ground.NaturalCm, added[i].NaturalCm, 1e-9);
                    Assert.AreEqual(0.0, added[i].MadeCm, "nobody makes snow for it unasked");
                }

                Assert.AreEqual(snow, added.AverageCm > 10.0);
            }
        }

        [Test]
        public void TheArtSeesTheRunningMountain_AndWithoutSnowAGroomedOne()
        {
            var business = Start(Snowy(Frost));
            var trail = _resort.Trails.Network.Trails[0];
            Assert.AreSame(business.Operations, business.Mountain);
            Assert.AreEqual(9.0, business.Mountain.HourOfDay, 1e-9);
            Assert.AreEqual(business.Calendar.DateOf(1), business.Mountain.Date);
            Assert.That(business.Mountain.SegmentsOf(trail.Id).Average(s => s.DepthCm), Is.GreaterThan(20.0));
            int version = business.Mountain.SnowVersion;
            business.RunDay();
            Assert.Greater(business.Mountain.SnowVersion, version);

            _resort.Dispose();
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter);
            var always = _resort.NewBusiness();
            Assert.IsNull(always.Operations);
            Assert.IsTrue(always.Mountain.SegmentsOf(trail.Id).All(s => s.Condition == SnowCondition.Groomed));
        }

        [Test]
        public void SummerTakesTheSnow_AndWhatIsBuiltStays()
        {
            _resort?.Dispose();
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true, layout: ResortLayout.Starter);
            _resort.Funds.Settings.Region.Season = Core.Seasons.SeasonSettings.OfLength(2);
            var business = _resort.NewBusiness(snow: true);
            business.FixedModifiers = Quiet;
            business.FixedWeather = day => day < 3 ? new DayWeather(-9, -4, snowCm: 20) : Thaw;
            for (int i = 0; i < 2; i++) business.RunDay();
            Assert.Greater(business.Operations.Snow.Trails.Min(t => t.ThinnestCm), 40.0);
            int trails = business.Operations.Snow.Trails.Count;
            Assert.IsNotNull(business.SeasonEnded);
            business.FixedWeather = _ => Thaw;
            Assert.IsTrue(business.ContinueToNextSeason());
            Assert.AreEqual(0.0, business.Operations.Snow.Trails.Max(t => t.DeepestCm), "a warm autumn: nothing lies there");
            Assert.AreEqual(trails, business.Operations.Snow.Trails.Count);
            Assert.AreEqual(business.Operations.OpeningOf(3), business.Operations.Hours, 1e-9);
        }

        // 10.5 Snowmaking

        [Test]
        public void TheNightsSnow_IsPaidInTheMorning_TheDaysAtClosing_AndNewGunsWearOut()
        {
            var business = Start(Thin);
            var (mountain, funds) = (business.Operations, _resort.Funds);
            var (green, blue, plain) = (Named(mountain, "First Tracks"), Named(mountain, "Birch Run"), Named(mountain, "Pine Hollow"));
            Assert.IsTrue(green.Care.Guns.Concat(blue.Care.Guns).All(level => level == 1), "what the resort was taken over with");
            Assert.IsFalse(plain.Care.HasGuns);
            Assert.AreEqual(0, funds.Entries.Count(e => e.Category == LedgerCategory.Construction));
            long price = mountain.Snowmaking.Quote(plain, new[] { 0, 1 }, 1);
            Assert.IsTrue(mountain.Snowmaking.Install(plain, new[] { 0, 1 }, 1, funds));
            green.Care.Closed = true;
            business.RunDay();
            Assert.AreEqual(new[] { green.Trail.Id }, SnowBills(1).Select(e => e.Source.Id), "only on the closed trail by day");
            Assert.AreEqual(0.0, blue[0].MadeCm);
            Assert.AreEqual(price * 100 / 900, funds.Entries.Single(e => e.Category == LedgerCategory.Depreciation).Cents, 1.0);

            business.OpenDay();
            Assert.AreEqual(3, SnowBills(2).Count, "everywhere by night");
            Assert.IsTrue(SnowBills(2).All(e => e.Seconds == 0.0));
            Assert.AreEqual(mountain.Snowmaking.MadeCubicMeters * 0.7, SnowBills(1).Concat(SnowBills(2)).Sum(e => e.Cents) / 100.0, 3.0);
            Assert.LessOrEqual(SnowBills(2).Sum(e => e.Cents), mountain.Snowmaking.DailyLimitDollars * 100);
            Assert.IsNull(funds.Ledger.Check());

            List<LedgerEntry> SnowBills(int day) => funds.Entries.Where(e => e.Day == day && e.Category == LedgerCategory.Snowmaking).ToList();
        }

        // 10.8 Day and night

        [Test]
        public void ANight_ComesToTheSame_WatchedSkippedOrSleptThrough()
        {
            var results = new List<(List<SnowPack> Snow, double Water, string Ledger)>();
            for (int way = 0; way < 3; way++)
            {
                var business = Start(Thin);
                var mountain = business.Operations;
                Assert.IsFalse(business.IsNight, "the first morning");
                Assert.IsFalse(business.SkipToMorning());
                int mornings = 0;
                business.MorningCame += b => mornings++;
                for (int day = 1; day <= 2; day++)
                {
                    business.RunDay();
                    Assert.IsTrue(business.IsNight);
                    Assert.That(business.Hour, Is.InRange(16.0, 20.0));
                    Assert.AreEqual(day, mountain.Day, "the evening is still that of the day that has ended");
                    if (way == 1)
                        while (!business.PassNight(mountain.Hours + 0.37)) Assert.AreEqual(day, business.LastDay.Day);
                    if (way == 2) Assert.IsTrue(business.SkipToMorning());
                    if (way > 0)
                    {
                        Assert.IsFalse(business.IsNight);
                        Assert.AreEqual(9.0, business.Hour, 1e-9);
                        Assert.AreEqual(DayPhase.Planning, business.Phase, "nobody has opened yet");
                        Assert.Greater(mountain.Night.CubicMeters, 0.0);
                    }
                }

                Assert.AreEqual(way == 2 ? 2 : 0, mornings);
                business.OpenDay();
                results.Add((PacksOf(business), mountain.Snowmaking.UsedWaterCubicMeters, string.Join("\n", _resort.Funds.Entries.Select(e => e.Day + " " + e.Seconds + " " + e.Category + " " + e.Source.Id + " " + e.Cents))));
            }

            foreach (var other in results.Skip(1))
            {
                CollectionAssert.AreEqual(results[0].Snow, other.Snow);
                Assert.AreEqual(results[0].Water, other.Water);
                Assert.AreEqual(results[0].Ledger, other.Ledger);
            }
        }

        [Test]
        public void NoNightPasses_WhileBillsAreOverdue_AndItsOwnBillKeepsNobodyFromOpening()
        {
            foreach (bool skipped in new[] { false, true })
            {
                var business = Start(Snowy(Frost));
                var funds = _resort.Funds;
                funds.Charge(LedgerCategory.Overhead, funds.Balance + 1_000, LedgerSource.Resort, "Everything lost");
                for (int day = 0; day < 6 && business.Solvency.State != SolvencyState.MustSettle; day++) business.RunDay();
                Assert.AreEqual(SolvencyState.MustSettle, business.Solvency.State);
                double evening = business.Operations.Hours;
                Assert.IsFalse(business.OpenDay() || business.SkipToMorning());
                Assert.AreEqual(evening, business.Operations.Hours);

                funds.Receive(LedgerCategory.LoanDrawn, 50 - funds.Balance, LedgerSource.Resort, "Just enough");
                Assert.AreEqual(skipped, skipped && business.SkipToMorning());
                Assert.IsTrue(business.OpenDay());
                Assert.Less(funds.BalanceCents, 0, "the snowcat was out");
            }
        }

        // 10.7 Grooming

        [Test]
        public void TheInheritedSnowcat_GroomsByNight_ForItsNightlyPriceAlone()
        {
            var business = Start(Snowy(Frost));
            var (mountain, funds) = (business.Operations, _resort.Funds);
            foreach (var trail in mountain.Snow.Trails)
            {
                trail.Care.Target = SnowTarget.Off;
                for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, new SnowPack { NaturalCm = 60, Bumps = 1 });
            }

            Assert.AreEqual(300, mountain.GroomingAhead().Dollars);
            Assert.IsEmpty(mountain.GroomingAhead().LeftOver, "one night does for the three trails");
            business.RunDay();
            Assert.AreEqual(0, funds.Entries.Count(e => e.Category == LedgerCategory.Grooming), "nobody has groomed yet, and nothing goes by the area any more");
            business.OpenDay();
            Assert.AreEqual(300_00, funds.Entries.Single(e => e.Category == LedgerCategory.Grooming).Cents);
            Assert.AreEqual(2, funds.Entries.Single(e => e.Category == LedgerCategory.Grooming).Day);
            foreach (var trail in mountain.Snow.Trails) Assert.AreEqual(SnowCondition.Groomed, trail.MainCondition(mountain.Snow.Settings));
            Assert.AreEqual(3, mountain.Night.Groomed.Count);
        }

        // 10.12 Economy and guests

        [Test]
        public void EverythingForTheSnow_IsInTheBooksOnce_UnderItsOwnNames()
        {
            var business = Start(Thin);
            var (mountain, funds) = (business.Operations, _resort.Funds);
            var (guns, cats) = (mountain.Snowmaking, mountain.Grooming);
            var plain = Named(mountain, "Pine Hollow");
            funds.Receive(LedgerCategory.LoanDrawn, 500_000, LedgerSource.Resort, "For the trial");
            long start = funds.BalanceCents;
            long pipes = guns.Quote(plain, new[] { 0, 1, 2 }, 2), water = guns.NextSize.UpgradeDollars, cat = cats.Settings.Of(GroomerKind.Standard).Dollars;
            Assert.IsTrue(guns.Install(plain, new[] { 0, 1, 2 }, 2, funds) && guns.Enlarge(funds) && cats.Buy(GroomerKind.Standard, funds));
            Assert.AreEqual((pipes + water + cat) * 100, start - funds.BalanceCents);
            CollectionAssert.AreEquivalent(new[] { pipes * 100, water * 100, cat * 100 }, funds.Entries.Where(e => LedgerCategories.Section(e.Category) == LedgerSection.Capital).Select(e => e.Cents));

            business.RunDay();
            long crew = mountain.GroomingAhead().Dollars * 100;
            Assert.IsTrue(business.SkipToMorning());
            var night = mountain.Night;
            Assert.AreEqual(night.Cents(guns.Settings), Spent(2, LedgerCategory.Snowmaking), 300.0, "what the night log says is booked, but for the odd cents of each trail");
            Assert.AreEqual((crew, crew), ((long)night.GroomingCents, Spent(2, LedgerCategory.Grooming)), "the crew that was announced, not the area");
            business.RunDay();
            Assert.AreEqual(crew, Spent(2, LedgerCategory.Grooming), "the day adds nothing");
            Assert.AreEqual(1, funds.Entries.Count(e => e.Day == 2 && e.Category == LedgerCategory.Overhead), "the crews' pay is in those prices");
            var report = business.LastDay.Report;
            Assert.AreEqual((Spent(2, LedgerCategory.Snowmaking), Spent(2, LedgerCategory.Grooming)), (report.Of(LedgerCategory.Snowmaking), report.Of(LedgerCategory.Grooming)));
            Assert.Greater(report.Of(LedgerCategory.Snowmaking), 0);
            Assert.IsNull(funds.Ledger.Check());

            long Spent(int day, LedgerCategory category) => funds.Entries.Where(e => e.Day == day && e.Category == category).Sum(e => e.Cents);
        }

        /// <summary>The same three days with every trail in this state each morning; the weather and the calendar are the same.</summary>
        (double Snow, double Reputation, double Next) ThreeDaysOn(SnowPack pack)
        {
            var business = Start(Snowy(Frost));
            business.FixedModifiers = new DemandModifiers(0.5, 1.0);
            var mountain = business.Operations;
            foreach (var trail in mountain.Snow.Trails) (trail.Care.Target, trail.Care.Grooming) = (SnowTarget.Off, GroomingPolicy.Never);
            for (int day = 0; day < 3; day++)
            {
                business.SkipToMorning();
                foreach (var trail in mountain.Snow.Trails)
                    for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, pack);
                mountain.Assess();
                if (day == 0) Assert.AreEqual(1.0, business.OpenShare, 1e-9);
                business.RunDay();
            }

            var skied = _resort.Guests.Roster.Guests.Where(g => g.Satisfaction.Count(SatisfactionDriver.Snow) > 0).ToList();
            foreach (var trail in mountain.Snow.Trails)
                for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, pack);
            mountain.Assess();
            return (skied.Average(g => g.Satisfaction.Total(SatisfactionDriver.Snow)), business.Reputation.Score, business.Forecast().Total);
        }

        [Test]
        public void GoodSnow_MakesTheResortsName_AndIceSpoilsIt()
        {
            var good = ThreeDaysOn(new SnowPack { NaturalCm = 70, Corduroy = 1 });
            var ice = ThreeDaysOn(new SnowPack { NaturalCm = 70, Ice = 1 });
            Assert.Greater(good.Snow, ice.Snow + 3.0, "points a guest");
            Assert.Greater(good.Reputation, ice.Reputation + 0.5);
            Assert.Greater(good.Next, ice.Next, "guests come by the name; nothing else tells them of the snow");
        }

        [Test]
        public void ClosedTrails_CostGuestsAtOnce_AndTheSnowBringsThemBack()
        {
            var business = Start(Snowy(Frost));
            var mountain = business.Operations;
            Lay(mountain, 60);
            double all = business.Forecast().Total;
            Lay(mountain, 5, "Birch Run", "Pine Hollow");
            double one = business.Forecast().Total;
            Assert.That(one, Is.InRange(all * 0.2, all * 0.95));
            Lay(mountain, 60);
            Assert.AreEqual(all, business.Forecast().Total, 1e-6);
        }

        // 10.9 Opening and closing

        static void Lay(MountainOperations mountain, double cm, params string[] trails)
        {
            foreach (var trail in mountain.Snow.Trails)
                if (trails.Length == 0 || trails.Contains(trail.Trail.Name))
                    for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, new SnowPack { NaturalCm = cm });
            mountain.Assess();
        }

        /// <summary>Runs the day until an hour of it.</summary>
        void Until(double hour) => _resort.Traffic.AdvanceTicks((long)Math.Round(((hour - 9.0) * 3_600.0 - _resort.Traffic.LiftSeconds) * 10.0));

        HashSet<string> SkiedSince(double hour) => new HashSet<string>(_resort.Guests.Roster.Guests.SelectMany(g => g.Satisfaction.Events)
            .Where(e => e.Driver == SatisfactionDriver.Snow && e.Seconds > (hour - 9.0) * 3600.0).Select(e => e.Reason.Substring(e.Reason.IndexOf(" on ", StringComparison.Ordinal) + 4)));

        [Test]
        public void ATrailClosedAtNoon_IsSkiedToItsEnd_AndByNobodyAfterwards()
        {
            var business = Start(Snowy(Frost));
            business.FixedModifiers = new DemandModifiers(0.5, 1.0);
            var mountain = business.Operations;
            Named(mountain, "Birch Run").Care.Target = SnowTarget.Maximum;
            Lay(mountain, 60);
            Assert.IsTrue(business.OpenDay());
            Until(12.0);
            var before = SkiedSince(9.0);
            CollectionAssert.IsSupersetOf(before, new[] { "First Tracks", "Birch Run" });
            double share = business.OpenShare, appeal = business.Appeal.Target;
            Named(mountain, "Birch Run").Care.Closed = true;
            Assert.IsFalse(_resort.Traffic.OpenTrails().Contains(Named(mountain, "Birch Run").Trail.Id), "at once");
            Assert.Less(business.OpenShare, share, "less to come for");
            Assert.AreEqual(appeal, business.Appeal.Target, "it is still what the resort has");
            int recovered = _resort.Traffic.Recoveries;
            Until(12.5);
            Until(15.9);
            CollectionAssert.DoesNotContain(SkiedSince(12.5), "Birch Run");
            CollectionAssert.Contains(SkiedSince(12.5), "First Tracks");
            Assert.AreEqual(recovered, _resort.Traffic.Recoveries, "nobody is left on the mountain");
            Assert.Greater(Named(mountain, "Birch Run").Segments.Sum(s => Named(mountain, "Birch Run")[s.Index].MadeCm), 0.0, "its guns work by day now");
        }

        [Test]
        public void WhenTheLastTrailCloses_NobodyBoards_EverybodyGetsHome_AndSnowOpensItAgain()
        {
            var business = Start(Snowy(Frost));
            business.FixedModifiers = new DemandModifiers(0.5, 1.0);
            var (mountain, traffic) = (business.Operations, _resort.Traffic);
            foreach (var trail in mountain.Snow.Trails) trail.Care.Target = SnowTarget.Off;
            Lay(mountain, 60);
            Assert.IsTrue(business.OpenDay());
            Until(10.2);
            var lift = _resort.Lifts.Lifts.Lifts[0];
            Assert.Greater(lift.Operation.RidersAboard, 0);
            Assert.IsTrue(traffic.TakesGuests(lift));
            Lay(mountain, 5);
            int boarded = lift.Operation.Queue.TotalBoarded;
            Until(10.21);
            Assert.AreEqual((LiftState.Open, false), (lift.Operation.State, traffic.TakesGuests(lift)));
            Assert.IsTrue(traffic.AdmissionsSuspended && traffic.SuspendedForSnow);
            Assert.AreEqual(0, lift.Operation.Queue.Count);
            Until(11.3);
            Assert.AreEqual(boarded, lift.Operation.Queue.TotalBoarded);
            Assert.AreEqual(0, _resort.Guests.Roster.Present, "whoever was up there has skied down and gone home");
            Assert.AreEqual(0, traffic.Recoveries);
            Assert.Greater(traffic.Visitors().Lost.Where(l => l.Key == "every trail was closed").Sum(l => l.Value), 0);

            Lay(mountain, 60);
            Until(11.31);
            Assert.IsFalse(traffic.AdmissionsSuspended);
            Until(12.5);
            Assert.Greater(lift.Operation.Queue.TotalBoarded, boarded, "it goes on by itself");
        }

        [Test]
        public void WithoutAnOpenTrail_TheResortStaysClosed_AndSnowIsMadeAllDay()
        {
            var business = Start(_ => Frost);
            var (mountain, funds) = (business.Operations, _resort.Funds);
            Assert.IsTrue(business.NoTrailOpen);
            Assert.IsFalse(_resort.Traffic.Offer().Skiable);
            Assert.AreEqual(0.0, business.Forecast().Total);
            var day = business.RunDay();
            Assert.AreEqual((DayClosure.NoTrail, 0), (day.Closure, day.Visitors.Admitted));
            Assert.Greater(day.Report.Of(LedgerCategory.Overhead), 0);
            Assert.AreEqual(0, day.Report.RevenueCents);
            Assert.AreEqual(9.0, business.Hour, "the whole day lies ahead");
            business.PassNight(mountain.Hours + 6.0);
            Assert.Greater(mountain.Snowmaking.MadeCubicMeters, 0.0, "by day");

            // Night after night until one of them has enough.
            for (int i = 0; i < 20 && business.NoTrailOpen; i++)
            {
                if (business.SkipToMorning() && !business.NoTrailOpen) break;
                Assert.AreEqual(DayClosure.NoTrail, business.RunDay().Closure);
            }

            Assert.IsFalse(business.NoTrailOpen);
            Assert.IsNotEmpty(mountain.Night.Gained);
            Assert.AreEqual(DayClosure.None, business.RunDay().Closure);
            Assert.Greater(business.LastDay.Visitors.Admitted, 0);
            Assert.IsNull(funds.Ledger.Check());
        }

        [Test]
        public void DaysThatOpenByThemselves_WaitForThePlayer_WhenNoTrailIsOpen()
        {
            var business = Start(_ => Frost);
            business.AutoContinue = true;
            Assert.IsTrue(business.NoTrailOpen && !business.OpensByItself);
            Assert.IsTrue(business.OpenDay());
            Assert.AreEqual((2, DayClosure.NoTrail), (business.Day, business.LastDay.Closure), "one day, not the whole winter");
        }

        [Test]
        public void WhereNothingLeadsBackFrom_ThoseUpThereStillFindAWayDown_WithEveryTrailOpen()
        {
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true);
            var business = _resort.NewBusiness(snow: true);
            business.FixedWeather = Snowy(Frost);
            Lay(business.Operations, 80);
            var traffic = _resort.Traffic;
            var ridge = _resort.Lifts.Lifts.Find(3);
            int across = Named(business.Operations, "Upper Traverse").Trail.Id;
            var around = traffic.AllOptionsFromTop(ridge.Id).First(o => o.Destination.LiftId == ridge.Id && !o.TrailIds.Contains(across)).TrailIds.ToList();
            var others = _resort.Trails.Network.Trails.Select(t => t.Id).Except(around).ToList();
            while (others.RemoveAll(id => _resort.Trails.RemoveTrail(id) == null) > 0) { } // those that others join go last
            Assert.IsNull(_resort.Trails.Network.Find(across));
            Assert.AreSame(traffic.Graph, traffic.OpenGraph, "every trail is open");
            Assert.IsFalse(traffic.TakesGuests(ridge), "its other trails only lead back to itself");
            Assert.IsEmpty(traffic.OptionsFromTop(ridge.Id));
            Assert.IsNotEmpty(traffic.AllOptionsFromTop(ridge.Id), "for whoever was in the air");
        }

        [Test]
        public void ALift_WithoutAnOpenWayBackToTheBase_TakesNobody_AndNobodySkisToIt()
        {
            _resort = new DemoResortFixture(guests: 0, timed: true, restaurants: true);
            var business = _resort.NewBusiness(snow: true);
            business.FixedModifiers = Quiet;
            business.FixedWeather = Snowy(Frost);
            var (mountain, traffic) = (business.Operations, _resort.Traffic);
            Lay(mountain, 80);
            BuiltLift summit = _resort.Lifts.Lifts.Find(2), ridge = _resort.Lifts.Lifts.Find(3);
            bool Westward(int lift) => traffic.OptionsFromTop(lift).Any(o => o.Destination.LiftId == ridge.Id);
            Assert.IsTrue(traffic.TakesGuests(summit) && traffic.TakesGuests(ridge) && Westward(summit.Id));

            Named(mountain, "Upper Traverse").Care.Closed = true;
            Assert.IsFalse(traffic.TakesGuests(ridge), "its other trails only lead back to itself");
            Assert.IsEmpty(traffic.OptionsFromTop(ridge.Id));
            Assert.IsFalse(Westward(summit.Id), "nor does anyone ski down to it");
            Assert.IsTrue(traffic.TakesGuests(summit));
            CollectionAssert.DoesNotContain(traffic.LiftsInUse(), ridge);
            CollectionAssert.Contains(traffic.LiftsInUse(ifAllRan: true), ridge);
            Assert.IsTrue(business.OpenDay());
            Until(12.0);
            Assert.AreEqual(0, ridge.Operation.Queue.TotalBoarded);
            Assert.Greater(summit.Operation.Queue.TotalBoarded, 0);
            Assert.AreEqual(0, traffic.Recoveries);
        }

        static TrailSnow Named(MountainOperations mountain, string name) => mountain.Snow.Trails.Single(t => t.Trail.Name == name);
    }
}
