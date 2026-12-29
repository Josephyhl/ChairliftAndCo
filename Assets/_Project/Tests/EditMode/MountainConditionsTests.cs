using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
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
