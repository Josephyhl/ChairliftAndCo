using System;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 1.6: query height, slope and aspect — check flat and known inclined planes.</summary>
    public class TerrainQueryTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        const double Tolerance = 1e-4;

        /// <summary>Planar field h = baseHeight + gradientEast·east + gradientNorth·north (map meters).</summary>
        static HeightField Plane(double gradientEast, double gradientNorth, double baseHeight = 600.0)
        {
            var field = new HeightField(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
            {
                var p = Frame.SampleToMap(Frame.FromIndex(i));
                field.SetAtIndex(i, (float)(baseHeight + gradientEast * p.East + gradientNorth * p.North));
            }

            return field;
        }

        static MapPoint[] TestPoints()
        {
            var random = new DeterministicRandom(16);
            var points = new MapPoint[60];
            for (int i = 0; i < 50; i++) points[i] = new MapPoint(random.Range(0.0, 2000.0), random.Range(0.0, 2000.0));
            points[50] = new MapPoint(0, 0);
            points[51] = new MapPoint(2000, 2000);
            points[52] = new MapPoint(0, 2000);
            points[53] = new MapPoint(2000, 0);
            points[54] = new MapPoint(1000, 1000);       // a sample
            points[55] = new MapPoint(1002, 1002);       // on a cell diagonal
            points[56] = new MapPoint(1001, 1000);       // on a cell edge
            points[57] = new MapPoint(3, 1999.5);        // near the north-west corner
            points[58] = new MapPoint(1999.9, 777.7);    // near the east edge
            points[59] = new MapPoint(123.456, 0);       // on the south edge
            return points;
        }

        // Flat ground

        [Test]
        public void Flat_HasConstantHeightZeroSlopeAndNoAspect()
        {
            var query = new TerrainQuery(HeightField.Flat(Frame, 400f));
            foreach (var p in TestPoints())
            {
                Assert.AreEqual(400.0, query.HeightAt(p), $"{p}");
                foreach (double window in new[] { 1.0, 8.0, 30.0, 400.0 })
                {
                    var slope = query.SlopeAt(p, window);
                    Assert.AreEqual(0.0, slope.Grade, $"{p} window {window}");
                    Assert.AreEqual(0.0, slope.InclinationDegrees);
                    Assert.IsFalse(slope.HasAspect, "flat ground has no aspect");
                    Assert.IsNaN(slope.AspectDegrees);
                }
            }

            Assert.AreEqual(0.0, query.GradePercent(new MapPoint(10, 10), new MapPoint(1500, 900)));
        }

        // Inclined planes

        // gradientEast, gradientNorth, expected aspect (direction the slope faces = downhill)
        [TestCase(0.0, 0.1, 180.0, TestName = "Plane rising north faces south")]
        [TestCase(0.0, -0.1, 0.0, TestName = "Plane rising south faces north")]
        [TestCase(0.1, 0.0, 270.0, TestName = "Plane rising east faces west")]
        [TestCase(-0.1, 0.0, 90.0, TestName = "Plane rising west faces east")]
        [TestCase(0.1, 0.1, 225.0, TestName = "Plane rising north-east faces south-west")]
        [TestCase(-0.12, 0.05, 112.61986494804043, TestName = "Plane rising north-west faces east-south-east")]
        public void InclinedPlane_HeightSlopeAndAspectAreExact(double gradientEast, double gradientNorth, double expectedAspect)
        {
            var query = new TerrainQuery(Plane(gradientEast, gradientNorth));
            double grade = Math.Sqrt(gradientEast * gradientEast + gradientNorth * gradientNorth);
            double inclination = Math.Atan(grade) * 180.0 / Math.PI;

            foreach (var p in TestPoints())
            {
                Assert.AreEqual(600.0 + gradientEast * p.East + gradientNorth * p.North, query.HeightAt(p), 1e-3, $"height at {p}");

                foreach (double window in new[] { 1.0, 8.0, 30.0, 400.0 })
                {
                    var slope = query.SlopeAt(p, window);
                    string where = $"{p} window {window}";
                    Assert.AreEqual(gradientEast, slope.GradientEast, Tolerance, where);
                    Assert.AreEqual(gradientNorth, slope.GradientNorth, Tolerance, where);
                    Assert.AreEqual(grade, slope.Grade, Tolerance, where);
                    Assert.AreEqual(100.0 * grade, slope.GradePercent, 100 * Tolerance, where);
                    Assert.AreEqual(inclination, slope.InclinationDegrees, 1e-2, where);
                    Assert.IsTrue(slope.HasAspect, where);
                    Assert.AreEqual(expectedAspect, slope.AspectDegrees, 1e-2, where);
                }
            }
        }

        [TestCase(1.0, 45.0)]
        [TestCase(0.17632698070846498, 10.0)]
        [TestCase(0.57735026918962573, 30.0)]
        public void InclinedPlane_KnownInclinations(double grade, double degrees)
        {
            var query = new TerrainQuery(Plane(0.0, grade, 400.0));
            var slope = query.SlopeAt(new MapPoint(500, 500));
            Assert.AreEqual(degrees, slope.InclinationDegrees, 1e-3);
            Assert.AreEqual(180.0, slope.AspectDegrees, 1e-6);
        }

        [Test]
        public void SignedGrade_IsPositiveUphillAndNegativeDownhill()
        {
            var query = new TerrainQuery(Plane(0.0, 0.1));
            var low = new MapPoint(800, 200);
            var high = new MapPoint(800, 600);

            Assert.AreEqual(10.0, query.GradePercent(low, high), 1e-3, "climbing north");
            Assert.AreEqual(-10.0, query.GradePercent(high, low), 1e-3, "descending south");
            Assert.AreEqual(0.0, query.GradePercent(new MapPoint(100, 500), new MapPoint(1900, 500)), 1e-3, "across the fall line");

            // Diagonal: rise 0.1 per meter north, 400 m north over a 500 m span → 8 %.
            Assert.AreEqual(8.0, query.GradePercent(new MapPoint(500, 500), new MapPoint(800, 900)), 1e-3);
        }

        [Test]
        public void SignedGrade_RejectsZeroHorizontalSpan()
        {
            var query = new TerrainQuery(Plane(0.0, 0.1));
            Assert.Throws<ArgumentException>(() => query.GradePercent(new MapPoint(500, 500), new MapPoint(500, 500)));
        }

        // Windows

        [Test]
        public void SlopeWindow_KeepsASingleNoisySampleFromDecidingTheSlope()
        {
            var field = Plane(0.0, 0.2);
            var spike = new GridCoord(250, 250);
            field[spike] += 10f;
            var query = new TerrainQuery(field);
            var at = Frame.SampleToMap(spike);

            var narrow = query.SlopeAt(new MapPoint(at.East, at.North - 4), 8.0); // its north end lands on the spike
            var wide = query.SlopeAt(new MapPoint(at.East + 2, at.North + 2), 30.0);

            Assert.Greater(Math.Abs(narrow.Grade - 0.2), 0.5, "an 8 m window ending on the spike is dominated by it");
            Assert.AreEqual(0.2, wide.Grade, Tolerance, "a 30 m window is not decided by one sample");
            Assert.AreEqual(30.0, wide.WindowMeters);
        }

        [Test]
        public void DefaultWindow_IsConfigurable()
        {
            var field = Plane(0.0, 0.2);
            field[new GridCoord(250, 250)] += 10f;
            var at = Frame.SampleToMap(new GridCoord(250, 250));

            Assert.AreEqual(8.0, new TerrainQuery(field).SlopeAt(at).WindowMeters);
            var wide = new TerrainQuery(field, new TerrainQuerySettings { DefaultWindowMeters = 30.0 }).SlopeAt(at);
            Assert.AreEqual(30.0, wide.WindowMeters);
            Assert.AreEqual(0.2, wide.Grade, Tolerance);
        }

        [Test]
        public void FlatThreshold_DecidesWhenAspectIsDefined()
        {
            var gentle = Plane(0.0, 0.004); // 0.4 %
            Assert.IsFalse(new TerrainQuery(gentle).SlopeAt(new MapPoint(500, 500)).HasAspect);
            var strict = new TerrainQuery(gentle, new TerrainQuerySettings { FlatGradeThreshold = 0.001 }).SlopeAt(new MapPoint(500, 500));
            Assert.IsTrue(strict.HasAspect);
            Assert.AreEqual(180.0, strict.AspectDegrees, 1e-6);
        }

        // Consistency with the display mesh

        [Test]
        public void HeightAt_LiesOnTheRenderedTriangles()
        {
            var field = MountainGenerator.Generate(Frame, new MountainSettings()).Field;
            var query = new TerrainQuery(field);
            var layout = new TerrainChunkLayout(Frame);
            var random = new DeterministicRandom(61);

            for (int n = 0; n < 40; n++)
            {
                var p = new MapPoint(random.Range(0.0, 2000.0), random.Range(0.0, 2000.0));
                int cx = Math.Min((int)(p.East / 200.0), 9), cz = Math.Min((int)(p.North / 200.0), 9);
                var data = ChunkMeshBuilder.Build(field, layout.GetChunk(cx, cz));
                var world = Frame.MapToWorld(p, 0);
                double x = world.X - data.Origin.X, z = world.Z - data.Origin.Z;

                double? meshHeight = null;
                for (int t = 0; t < data.Triangles.Length && meshHeight == null; t += 3)
                {
                    var a = data.LocalPosition(data.Triangles[t]);
                    var b = data.LocalPosition(data.Triangles[t + 1]);
                    var c = data.LocalPosition(data.Triangles[t + 2]);
                    meshHeight = HeightInTriangle(a, b, c, x, z);
                }

                Assert.IsTrue(meshHeight.HasValue, $"{p} not covered by chunk {cx},{cz}");
                Assert.AreEqual(meshHeight.Value + data.Origin.Y, query.HeightAt(p), 1e-3, $"{p}");
            }

            for (int i = 0; i < field.SampleCount; i += 997)
                Assert.AreEqual(field.GetAtIndex(i), query.HeightAt(Frame.SampleToMap(Frame.FromIndex(i))), 1e-9, "at samples the query returns the sample");
        }

        static double? HeightInTriangle(Vector3d a, Vector3d b, Vector3d c, double x, double z)
        {
            double det = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            double wa = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / det;
            double wb = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / det;
            double wc = 1.0 - wa - wb;
            const double e = -1e-9;
            if (wa < e || wb < e || wc < e) return null;
            return wa * a.Y + wb * b.Y + wc * c.Y;
        }

        // Edges and validation

        [Test]
        public void OutsideTheMap_IsRejected()
        {
            var query = new TerrainQuery(HeightField.Flat(Frame, 400f));
            Assert.Throws<ArgumentOutOfRangeException>(() => query.HeightAt(new MapPoint(-0.01, 5)));
            Assert.Throws<ArgumentOutOfRangeException>(() => query.HeightAt(new MapPoint(5, 2000.01)));
            Assert.Throws<ArgumentOutOfRangeException>(() => query.SlopeAt(new MapPoint(double.NaN, 5)));
            Assert.Throws<ArgumentOutOfRangeException>(() => query.GradePercent(new MapPoint(5, 5), new MapPoint(2001, 5)));
            Assert.IsFalse(query.TryGetHeight(new MapPoint(-1, -1), out double h));
            Assert.IsNaN(h);
            Assert.IsTrue(query.TryGetHeight(new MapPoint(2000, 2000), out h));
            Assert.AreEqual(400.0, h);
        }

        [Test]
        public void InvalidWindowsAndSettings_AreRejected()
        {
            var field = HeightField.Flat(Frame, 400f);
            var query = new TerrainQuery(field);
            Assert.Throws<ArgumentOutOfRangeException>(() => query.SlopeAt(new MapPoint(5, 5), 0.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => query.SlopeAt(new MapPoint(5, 5), -8.0));
            Assert.Throws<ArgumentOutOfRangeException>(() => query.SlopeAt(new MapPoint(5, 5), 2001.0));
            Assert.Throws<ArgumentNullException>(() => new TerrainQuery(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainQuery(field, new TerrainQuerySettings { DefaultWindowMeters = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainQuery(field, new TerrainQuerySettings { FlatGradeThreshold = -1 }));
        }

        [Test]
        public void TerrainView_ExposesAQueryOnTheDisplayedField()
        {
            var go = new GameObject("Terrain (query test)");
            try
            {
                var view = go.AddComponent<TerrainView>();
                Assert.IsNull(view.Query);

                var field = Plane(0.0, 0.1);
                view.Build(field);
                Assert.AreSame(field, view.Query.Field);
                Assert.AreEqual(180.0, view.Query.SlopeAt(new MapPoint(1000, 1000)).AspectDegrees, 1e-6);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
