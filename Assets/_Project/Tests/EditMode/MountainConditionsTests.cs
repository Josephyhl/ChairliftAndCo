using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The contract between the simulation and the art (M10, D109): the sun, and the sample that stands in for the simulation.</summary>
    public sealed class MountainConditionsTests
    {
        static SampleMountainConditions Sample(out BuiltTrail trail)
        {
            var trails = new TrailNetwork();
            var line = Enumerable.Range(0, 301).Select(i => new MapPoint(500, 1200 - 2 * i)).ToList();
            trail = new BuiltTrail(trails.NextId, line, line, 24, default, 0);
            trails.Add(trail);
            return new SampleMountainConditions(trails, p => 300.0 + 0.3 * p.North);
        }

        [Test]
        public void TheSample_ShowsEveryCondition_InStretchesThatFollowEachOther()
        {
            var sample = Sample(out var trail);
            var segments = sample.SegmentsOf(trail.Id);
            Assert.AreEqual(12, segments.Count, "600 m");
            Assert.AreEqual(7, segments.Select(s => s.Condition).Distinct().Count());
            Assert.AreEqual((0.0, 600.0), (segments[0].FromMeters, segments[11].ToMeters));
            for (int i = 1; i < segments.Count; i++) Assert.AreEqual((i, segments[i - 1].ToMeters), (segments[i].Index, segments[i].FromMeters));
            Assert.IsEmpty(sample.SegmentsOf(99));
            sample.Everywhere = SnowCondition.Icy;
            Assert.IsTrue(sample.SegmentsOf(trail.Id).All(s => s.Condition == SnowCondition.Icy));
        }

        [Test]
        public void TheSamplesEquipment_WorksAtNight_BesideAndOnTheTrail()
        {
            var sample = Sample(out var trail);
            sample.HourOfDay = 12.0;
            Assert.IsFalse(sample.Snowmakers.Any(g => g.IsRunning));
            Assert.AreEqual(GroomerActivity.Parked, sample.Groomers.Single().Activity);
            double before = -1.0;
            foreach (double hour in new[] { 18.5, 21.0, 23.9, 0.5, 1.9 })
            {
                sample.HourOfDay = hour;
                var cat = sample.Groomers.Single();
                Assert.AreEqual((GroomerActivity.Grooming, trail.Id), (cat.Activity, cat.TrailId));
                Assert.Greater(cat.Progress, before);
                Assert.AreEqual(180.0, cat.HeadingDegrees, 0.1, "it drives down the trail, to the south");
                before = cat.Progress;
                Assert.IsTrue(sample.Snowmakers.Any(g => g.IsRunning));
            }

            foreach (var gun in sample.Snowmakers) Assert.AreEqual((12.0, 90.0), (Math.Round(Math.Abs(gun.Position.East - 500.0), 6), gun.DirectionDegrees), "it stands at the edge and throws across");
        }

        static double Away(MapPoint a, MapPoint b) => Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        /// <summary>Step 10.10: the reservoir lies on the ground as it is, out of the way of everything the demo resort builds, and nobody builds there.</summary>
        [Test]
        public void TheReservoir_HasGentleGroundOfItsOwn_NearTheBase()
        {
            var mountain = DemoMountain.Generate();
            var query = new TerrainQuery(mountain.Field);
            var sites = StarterSites.Plan(mountain);
            var at = sites.ReservoirAt.Value;
            double radius = StarterSites.ReservoirRadiusMeters;
            Assert.Less(Away(at, sites.LiftBottom), 250.0);
            Assert.Greater(sites.Base.DistanceTo(at), radius);
            for (double away = 0.0; away <= radius; away += 13.0)
                for (int turn = 0; turn < 360; turn += 30)
                    Assert.Less(query.SlopeAt(new MapPoint(at.East + away * Math.Sin(turn * Math.PI / 180.0), at.North + away * Math.Cos(turn * Math.PI / 180.0))).Grade, 0.12);

            var mask = sites.ToMask();
            foreach (var trail in DemoResortPlan.Trails.Concat(StarterResortPlan.Plan.Trails))
                Assert.IsNull(TrailSiteCheck.Check(trail.Points, mask).Blocker, trail.Name);
            foreach (var lift in DemoResortPlan.Lifts)
                for (double t = 0.0; t <= 1.0; t += 0.01)
                    Assert.Greater(Away(at, new MapPoint(lift.Lower.East + t * (lift.Upper.East - lift.Lower.East), lift.Lower.North + t * (lift.Upper.North - lift.Lower.North))), radius, lift.Name);

            Assert.AreEqual("runs into the reservoir", TrailSiteCheck.Check(new[] { new MapPoint(at.East, at.North + 200.0), at }, mask).Blocker, "a trail may not end in it either");
            var house = FacilityPlacementCheck.Check(new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Restaurant), at, 0.0), query, sites.Base.Pad.Center, null, null, null, mask, sites);
            CollectionAssert.Contains(house.Issues.Select(i => i.Message).ToList(), "it would block the reservoir");
            Assert.IsNull(MountainGenerator.Generate(new MapFrame(), new MountainSettings()).ReservoirAt, "a seeded mountain keeps no place for one");
        }

        [Test]
        public void TheReservoir_IsSeenAsLargeAndAsFull_AsItIs()
        {
            var lab = new SnowLab();
            var seen = lab.Mountain.Reservoirs.Single();
            Assert.AreEqual((1, 1, 1.0, 0.0), (seen.Id, seen.Size, seen.Level, seen.FacingDegrees), "uphill is north");
            var trail = lab.Trail();
            Assert.IsTrue(lab.Mountain.Snowmaking.Install(lab.Snow.Of(trail.Id), Enumerable.Range(0, 12).ToList(), 3, lab.Funds));
            lab.Snow.Of(trail.Id).Care.Target = SnowTarget.Standard;
            lab.Days(2);
            Assert.AreEqual(lab.Mountain.Snowmaking.WaterCubicMeters / lab.Mountain.Snowmaking.Size.CubicMeters, lab.Mountain.Reservoirs.Single().Level, 1e-9);
            Assert.Less(lab.Mountain.Reservoirs.Single().Level, 1.0);
            Assert.IsTrue(lab.Mountain.Snowmaking.Enlarge(lab.Funds));
            Assert.AreEqual((1, 2, seen.Position), (lab.Mountain.Reservoirs.Single().Id, lab.Mountain.Reservoirs.Single().Size, lab.Mountain.Reservoirs.Single().Position));
        }

        // Sunrise and sunset in northern Vermont, standard time.
        [TestCase("2026-11-01", 6.4, 16.7)]
        [TestCase("2026-12-21", 7.4, 16.2)]
        [TestCase("2027-03-31", 5.5, 18.2)]
        public void TheSun_RisesAndSets_AsInNewEngland(string date, double rises, double sets)
        {
            var day = Daylight.On(DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(rises, day.SunriseHour, 0.25);
            Assert.AreEqual(sets, day.SunsetHour, 0.25);
            Assert.AreEqual(0.0, day.SunElevationDegrees(day.SunriseHour), 1.0);
            Assert.AreEqual((0.0, 1.0), (day.LightAt(1.0), day.LightAt(day.NoonHour)));
            Assert.That(day.LightAt(day.SunsetHour), Is.InRange(0.3, 0.6), "dusk");
            Assert.AreEqual(180.0, day.SunAzimuthDegrees(day.NoonHour), 0.1, "noon: in the south");
            Assert.Less(day.SunAzimuthDegrees(9.0), 180.0);
            Assert.Greater(day.SunAzimuthDegrees(15.0), 180.0);
        }
    }
}
