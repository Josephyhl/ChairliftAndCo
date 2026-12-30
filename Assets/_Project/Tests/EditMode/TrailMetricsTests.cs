using System;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.7: distance, descent and sustained pitch — checked on ramps with known answers.</summary>
    public class TrailMetricsTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly double Tan10 = Math.Tan(10 * Math.PI / 180), Tan20 = Math.Tan(20 * Math.PI / 180), Tan30 = Math.Tan(30 * Math.PI / 180);

        /// <summary>Terrain whose height depends only on north: rows of samples at height(north).</summary>
        static TerrainQuery Ramp(Func<double, double> heightAtNorth)
        {
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            {
                float h = (float)heightAtNorth(row * Frame.SampleSpacingMeters);
                for (int column = 0; column < n; column++) field[new GridCoord(column, row)] = h;
            }

            return new TerrainQuery(field);
        }

        static TrailMetrics Measure(TerrainQuery query, params MapPoint[] points)
        {
            var path = new TrailPath();
            path.Rebuild(points, Frame);
            var metrics = new TrailMetrics();
            metrics.Compute(path, query);
            return metrics;
        }

        /// <summary>A plane rising 20° to the north (downhill is south).</summary>
        static readonly Lazy<TerrainQuery> Ramp20 = new Lazy<TerrainQuery>(() => Ramp(north => 500 + north * Tan20));

        [Test]
        public void KnownRamp_FallLine_GivesItsAngleDropAndSurfaceLength()
        {
            var m = Measure(Ramp20.Value, new MapPoint(1000, 1400), new MapPoint(1000, 1000));
            Assert.IsTrue(m.IsValid);
            Assert.AreEqual(400.0, m.HorizontalLengthMeters, 1e-6);
            Assert.AreEqual(400.0 * Tan20, m.VerticalDropMeters, 1e-3);
            Assert.AreEqual(400.0 / Math.Cos(20 * Math.PI / 180), m.SurfaceLengthMeters, 1e-3);
            Assert.AreEqual(m.VerticalDropMeters, m.TotalDescentMeters, 1e-6);
            Assert.AreEqual(0.0, m.TotalClimbMeters, 1e-6);
            Assert.AreEqual(20.0, m.AverageAngleDegrees, 1e-3);
            Assert.AreEqual(20.0, m.SteepestSustainedDegrees, 1e-3);
            Assert.AreEqual(30.0, m.WindowMeters);
            Assert.IsFalse(m.HasSustainedUphill);
            Assert.AreEqual(0.0, m.SteepestClimbDegrees, 1e-6);
        }

        [Test]
        public void KnownRamp_Traverse_IsGentlerThanTheFallLine()
        {
            // 45° across a 20° plane: tan(pitch) = tan 20° · cos 45°.
            var m = Measure(Ramp20.Value, new MapPoint(1000, 1400), new MapPoint(1300, 1100));
            double expected = Math.Atan(Tan20 * Math.Cos(Math.PI / 4)) * 180 / Math.PI;
            Assert.AreEqual(expected, m.AverageAngleDegrees, 1e-3);
            Assert.AreEqual(expected, m.SteepestSustainedDegrees, 1e-3);

            // Straight across: no drop at all.
            var flat = Measure(Ramp20.Value, new MapPoint(800, 1200), new MapPoint(1200, 1200));
            Assert.AreEqual(0.0, flat.VerticalDropMeters, 1e-3);
            Assert.AreEqual(0.0, flat.SteepestSustainedDegrees, 1e-3);
            Assert.AreEqual(flat.HorizontalLengthMeters, flat.SurfaceLengthMeters, 1e-3);
        }

        [Test]
        public void SteepPitch_IsFoundOnlyWhenItLastsAWholeWindow()
        {
            // Down the profile: 100 m at 10°, a steep pitch at 30°, then 10° again. Pitch ends fall on terrain
            // sample rows (4 m), so the terrain is exactly this profile; a pitch shorter than the window is
            // averaged with the gentler slope around it.
            foreach (var (steepMeters, expected) in new[] { (60.0, 30.0), (32.0, 30.0), (16.0, Math.Atan((16 * Tan30 + 14 * Tan10) / 30) * 180 / Math.PI) })
            {
                double top = 1400;
                var q = Ramp(north =>
                {
                    double d = top - north; // distance from the top
                    if (d <= 100) return 1000 - d * Tan10;
                    double h = 1000 - 100 * Tan10;
                    if (d <= 100 + steepMeters) return h - (d - 100) * Tan30;
                    return h - steepMeters * Tan30 - (d - 100 - steepMeters) * Tan10;
                });
                var m = Measure(q, new MapPoint(1000, top), new MapPoint(1000, top - 260));
                Assert.AreEqual(expected, m.SteepestSustainedDegrees, 0.02, $"{steepMeters} m pitch");
                if (steepMeters >= 30) Assert.That(m.SteepestSustainedStartMeters, Is.InRange(100.0 - 0.01, 70.0 + steepMeters + 0.01), "the window lies inside the pitch");
                else Assert.That(m.SteepestSustainedStartMeters, Is.InRange(70.0 + steepMeters - 0.01, 100.0 + 0.01), "the window holds the whole pitch");
                Assert.Less(m.AverageAngleDegrees, m.SteepestSustainedDegrees);
            }
        }

        [Test]
        public void UphillStretches_AreFlagged_AndClimbingIsCounted()
        {
            // 10° down, a 60 m rise at 5°, 10° down again.
            double top = 1400, rise = Math.Tan(5 * Math.PI / 180);
            var q = Ramp(north =>
            {
                double d = top - north;
                double h = 1000 - d * Tan10;
                if (d > 100) h += Math.Min(d - 100, 60) * (Tan10 + rise);
                return h;
            });
            var path = new TrailPath();
            path.Rebuild(new[] { new MapPoint(1000, top), new MapPoint(1000, top - 300) }, Frame);
            var m = new TrailMetrics();
            m.Compute(path, q);
            Assert.IsTrue(m.HasSustainedUphill);
            Assert.AreEqual(1, m.UphillStretchCount);
            Assert.AreEqual(5.0, m.SteepestClimbDegrees, 0.02);
            Assert.AreEqual(60 * rise, m.TotalClimbMeters, 0.05);
            Assert.AreEqual(m.VerticalDropMeters + m.TotalClimbMeters, m.TotalDescentMeters, 1e-6);
            double from = path.Distances[m.UphillStretchStart(0)], to = path.Distances[m.UphillStretchEnd(0)];
            Assert.That(from, Is.InRange(70.0, 101.0), "the stretch begins where windows start climbing");
            Assert.That(to, Is.InRange(159.0, 190.0), "and ends where they stop");

            // A trail drawn uphill climbs everywhere and ends higher.
            var up = Measure(Ramp20.Value, new MapPoint(1000, 1000), new MapPoint(1000, 1100));
            Assert.Less(up.VerticalDropMeters, 0.0);
            Assert.AreEqual(-20.0, up.AverageAngleDegrees, 1e-3);
            Assert.AreEqual(20.0, up.SteepestClimbDegrees, 1e-3);
            Assert.IsTrue(up.HasSustainedUphill);

            // A small dip within the tolerance is not an uphill stretch.
            var gentle = Ramp(north => 1000 - (1400 - north) * Tan10 + ((1400 - north) > 100 && (1400 - north) < 160 ? ((1400 - north) - 100) * (Tan10 + Math.Tan(1 * Math.PI / 180)) : (1400 - north) >= 160 ? 60 * (Tan10 + Math.Tan(1 * Math.PI / 180)) : 0));
            Assert.IsFalse(Measure(gentle, new MapPoint(1000, 1400), new MapPoint(1000, 1100)).HasSustainedUphill);
        }

        [Test]
        public void ShortRuns_AreRatedOverTheirLength()
        {
            var m = Measure(Ramp20.Value, new MapPoint(1000, 1012), new MapPoint(1000, 1000));
            Assert.AreEqual(12.0, m.WindowMeters, 1e-6);
            Assert.AreEqual(20.0, m.SteepestSustainedDegrees, 1e-3);
        }

        [Test]
        public void RealMountain_NumbersAgree_AndBuffersAreReused()
        {
            var query = new TerrainQuery(MountainGenerator.Generate(Frame, new MountainSettings()).Field);
            var path = new TrailPath();
            path.Rebuild(TrailRibbonTests.Zigzag, Frame);
            var m = new TrailMetrics();
            m.Compute(path, query);
            Assert.AreEqual(path.LengthMeters, m.HorizontalLengthMeters, 1e-9);
            Assert.Greater(m.SurfaceLengthMeters, m.HorizontalLengthMeters);
            Assert.AreEqual(query.HeightAt(TrailRibbonTests.Zigzag[0]) - query.HeightAt(TrailRibbonTests.Zigzag[5]), m.VerticalDropMeters, 1e-6);
            Assert.GreaterOrEqual(m.SteepestSustainedDegrees, m.AverageAngleDegrees);
            TestContext.WriteLine($"zigzag: {m.HorizontalLengthMeters:0} m, drop {m.VerticalDropMeters:0} m, average {m.AverageAngleDegrees:0.0}°, steepest {m.SteepestSustainedDegrees:0.0}°, climb {m.TotalClimbMeters:0.0} m");

            var profile = m.ToProfile();
            Assert.AreEqual(m.SteepestSustainedDegrees, profile.SteepestSustainedDegrees);
            Assert.AreEqual(m.VerticalDropMeters, profile.VerticalDropMeters);

            // Piece by piece (D122): one piece between each two samples, together the whole length, none steeper than the steepest window.
            Assert.AreEqual(path.Points.Count - 1, profile.Pitches.Count);
            Assert.AreEqual(m.HorizontalLengthMeters, profile.Pitches.Sum(p => p.LengthMeters), 1e-6);
            Assert.LessOrEqual(profile.Pitches.Max(p => p.Degrees), m.SteepestSustainedDegrees + 0.5);
            Assert.LessOrEqual(m.AverageAngleDegrees, profile.Pitches.Max(p => p.Degrees));

            var single = new TrailPath();
            single.Rebuild(new[] { TrailRibbonTests.Zigzag[0] }, Frame);
            m.Compute(single, query);
            Assert.IsFalse(m.IsValid);
            Assert.AreEqual(0, m.UphillStretchCount);
            Assert.AreEqual(0, m.Pitches.Count);
            Assert.AreEqual(path.Points.Count - 1, profile.Pitches.Count, "a built trail keeps its own");
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrailMetrics(new TrailMetricsSettings { WindowMeters = 1 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrailMetrics(new TrailMetricsSettings { UphillToleranceDegrees = -1 }));
        }
    }
}
