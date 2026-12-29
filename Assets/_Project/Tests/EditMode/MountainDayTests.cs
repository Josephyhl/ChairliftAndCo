using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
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
            var business = Start(_ => Frost);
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
                var business = Start(_ => Frost);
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

        static TrailSnow Named(MountainOperations mountain, string name) => mountain.Snow.Trails.Single(t => t.Trail.Name == name);
    }
}
