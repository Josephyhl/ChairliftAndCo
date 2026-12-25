using System;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Corridor search used for the M1 gate: summit to base under a slope cap.</summary>
    public class DownhillCorridorTests
    {
        const double TrailWindowMeters = 30.0;

        static readonly MapFrame Frame = MapFrame.Default;

        /// <summary>A plane rising north with the given grade (rise / run).</summary>
        static HeightField NorthRisingPlane(double grade)
        {
            var field = HeightField.Flat(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
            {
                var sample = Frame.FromIndex(i);
                field.SetAtIndex(i, (float)(200.0 + grade * sample.Row * Frame.SampleSpacingMeters));
            }
            return field;
        }

        static SlopeOverlayMap Slopes(HeightField field) => SlopeOverlayMap.Compute(new TerrainQuery(field), TrailWindowMeters);

        static void AssertConnectedAndDownhill(HeightField field, CorridorRoute route, double maxClimbMeters = 0.5)
        {
            for (int i = 1; i < route.Samples.Count; i++)
            {
                var a = route.Samples[i - 1];
                var b = route.Samples[i];
                Assert.That(Math.Max(Math.Abs(a.Column - b.Column), Math.Abs(a.Row - b.Row)), Is.EqualTo(1), $"step {i} is not a neighbor");
                Assert.That(field[b], Is.LessThanOrEqualTo(field[a] + maxClimbMeters + 1e-4), $"step {i} climbs");
            }
        }

        [Test]
        public void Plane_IsFoundAboveItsSlopeAndRejectedBelow()
        {
            const double grade = 0.30; // 16.70°
            var field = NorthRisingPlane(grade);
            var slopes = Slopes(field);
            var start = new GridCoord(250, 400);
            var goal = new GridCoord(250, 100);

            var route = DownhillCorridor.FindShortest(field, slopes, start, goal, 18.0);
            Assert.IsNotNull(route);
            Assert.AreEqual(start, route.Samples.First());
            Assert.AreEqual(goal, route.Samples.Last());
            Assert.AreEqual(300 * Frame.SampleSpacingMeters, route.LengthMeters, 1e-6);
            Assert.AreEqual(grade * 300 * Frame.SampleSpacingMeters, route.DropMeters, 0.01);
            Assert.AreEqual(100.0 * grade, route.AverageGradePercent, 0.01);
            Assert.AreEqual(16.70, route.SteepestDegrees, 0.05);
            Assert.AreEqual(1.0, route.ShareOf(SlopeBand.Moderate), 1e-9);
            AssertConnectedAndDownhill(field, route);

            Assert.IsNull(DownhillCorridor.FindShortest(field, slopes, start, goal, 15.0));
        }

        [Test]
        public void FindGentlest_ConvergesOnThePlaneSlope()
        {
            var field = NorthRisingPlane(0.30);
            var route = DownhillCorridor.FindGentlest(field, Slopes(field), new GridCoord(100, 400), new GridCoord(300, 50));

            Assert.IsNotNull(route);
            Assert.AreEqual(16.70, route.SteepestDegrees, 0.05);
            Assert.That(route.SlopeCapDegrees, Is.GreaterThanOrEqualTo(route.SteepestDegrees));
        }

        [Test]
        public void Route_NeverClimbs()
        {
            var field = NorthRisingPlane(0.30);
            var slopes = Slopes(field);

            Assert.IsNull(DownhillCorridor.FindShortest(field, slopes, new GridCoord(250, 100), new GridCoord(250, 400), 90.0),
                "going uphill must be impossible");
            Assert.IsNull(DownhillCorridor.FindGentlest(field, slopes, new GridCoord(250, 100), new GridCoord(250, 400)));
        }

        [Test]
        public void Route_DetoursAroundSteepGround()
        {
            // Gentle plane with a steep wall band across most of the map; a gap at the east end lets skiers through.
            var field = HeightField.Flat(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int i = 0; i < field.SampleCount; i++)
            {
                var s = Frame.FromIndex(i);
                double north = s.Row * Frame.SampleSpacingMeters;
                double h = 200.0 + 0.10 * north;
                bool wall = s.Column < n - 60;
                if (wall && north > 1000.0) h += Math.Min(north - 1000.0, 40.0) * 1.0; // 45° step, 40 m tall
                else if (north > 1000.0) h += Math.Min(north - 1000.0, 400.0) * 0.1; // ramp 40 m over 400 m
                field.SetAtIndex(i, (float)h);
            }
            var slopes = Slopes(field);
            var start = new GridCoord(100, 450);
            var goal = new GridCoord(100, 100);

            var route = DownhillCorridor.FindShortest(field, slopes, start, goal, 20.0);
            Assert.IsNotNull(route);
            Assert.That(route.SteepestDegrees, Is.LessThanOrEqualTo(20.0));
            Assert.That(route.Samples.Any(s => s.Column >= n - 60), "the route should use the gap");
            Assert.That(route.LengthMeters, Is.GreaterThan(350 * Frame.SampleSpacingMeters));
            AssertConnectedAndDownhill(field, route);

            var direct = DownhillCorridor.FindShortest(field, slopes, start, goal, 90.0);
            Assert.That(direct.LengthMeters, Is.LessThan(route.LengthMeters));
            Assert.That(direct.ShareOf(SlopeBand.Extreme), Is.GreaterThan(0.0));
        }

        [Test]
        public void SteepEndpoints_ReturnNull()
        {
            var field = NorthRisingPlane(0.30);
            Assert.IsNull(DownhillCorridor.FindShortest(field, Slopes(field), new GridCoord(250, 400), new GridCoord(250, 100), 10.0));
        }

        [Test]
        public void InvalidArguments_Throw()
        {
            var field = NorthRisingPlane(0.1);
            var slopes = Slopes(field);
            var ok = new GridCoord(10, 10);
            Assert.Throws<ArgumentNullException>(() => DownhillCorridor.FindShortest(null, slopes, ok, ok, 30));
            Assert.Throws<ArgumentNullException>(() => DownhillCorridor.FindShortest(field, null, ok, ok, 30));
            Assert.Throws<ArgumentOutOfRangeException>(() => DownhillCorridor.FindShortest(field, slopes, new GridCoord(-1, 0), ok, 30));
            Assert.Throws<ArgumentOutOfRangeException>(() => DownhillCorridor.FindShortest(field, slopes, ok, new GridCoord(0, Frame.SamplesPerSide), 30));
        }

        // M1 gate

        static CorridorRoute SummitToBase(int seed, out GeneratedMountain mountain)
        {
            mountain = MountainGenerator.Generate(Frame, new MountainSettings { Seed = seed });
            var slopes = SlopeOverlayMap.Compute(new TerrainQuery(mountain.Field), TrailWindowMeters);
            return DownhillCorridor.FindGentlest(mountain.Field, slopes,
                Frame.NearestSample(mountain.Summit), Frame.NearestSample(mountain.BaseSite.LowerStation.Center));
        }

        [Test]
        public void M1Gate_DefaultSeedHasASummitToBaseCorridorWithoutExtremeGround()
        {
            var route = SummitToBase(MountainSettings.DefaultSeed, out var mountain);

            Assert.IsNotNull(route);
            TestContext.WriteLine($"default seed corridor: steepest {route.SteepestDegrees:0.0}°, length {route.LengthMeters:0} m, " +
                $"drop {route.DropMeters:0} m, average {route.AverageGradePercent:0.0}%");
            Assert.That(route.SteepestDegrees, Is.LessThan(SlopeBands.ExtremeFromDegrees));
            Assert.AreEqual(0.0, route.ShareOf(SlopeBand.Extreme));
            Assert.That(route.DropMeters, Is.GreaterThan(450.0), "the corridor must start high on the mountain");
            Assert.That(route.LengthMeters, Is.GreaterThan(1500.0));
            AssertConnectedAndDownhill(mountain.Field, route);
        }

        [Test]
        public void M1Gate_HoldsAcrossSampleSeeds([Range(1, 10)] int seed)
        {
            var route = SummitToBase(seed, out _);
            Assert.IsNotNull(route);
            Assert.That(route.SteepestDegrees, Is.LessThan(SlopeBands.ExtremeFromDegrees), $"seed {seed}");
        }
    }
}
