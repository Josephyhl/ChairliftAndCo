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
    }
}
