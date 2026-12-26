using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.3: smooth and resample the centerline; no loops on tight turns.</summary>
    public class TrailPathTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        static readonly MapPoint[] Zigzag =
        {
            new MapPoint(965, 1745), new MapPoint(995, 1650), new MapPoint(955, 1555),
            new MapPoint(1010, 1465), new MapPoint(985, 1370), new MapPoint(1030, 1280),
        };

        static TrailPath Build(IReadOnlyList<MapPoint> points, TrailPathSettings settings = null)
        {
            var path = new TrailPath(settings);
            path.Rebuild(points, Frame);
            return path;
        }

        static int Crossings(IReadOnlyList<MapPoint> p)
        {
            int count = 0;
            for (int i = 0; i + 1 < p.Count; i++)
                for (int j = i + 2; j + 1 < p.Count; j++)
                    if (TrailPath.Crosses(p[i], p[i + 1], p[j], p[j + 1])) count++;
            return count;
        }

        /// <summary>Largest change of direction between consecutive resampled segments, degrees.</summary>
        static double MaxTurnDegrees(IReadOnlyList<MapPoint> p)
        {
            double max = 0.0;
            for (int i = 1; i + 1 < p.Count; i++)
            {
                double a1 = Math.Atan2(p[i].North - p[i - 1].North, p[i].East - p[i - 1].East);
                double a2 = Math.Atan2(p[i + 1].North - p[i].North, p[i + 1].East - p[i].East);
                max = Math.Max(max, Math.Abs(Math.IEEERemainder(a2 - a1, 2.0 * Math.PI)) * 180.0 / Math.PI);
            }

            return max;
        }

        static double Distance(MapPoint a, MapPoint b) => Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));

        [Test]
        public void PassesThroughEveryControlPointExactly()
        {
            var path = Build(Zigzag);
            Assert.AreEqual(Zigzag.Length, path.ControlPointIndices.Count);
            Assert.AreEqual(0, path.ControlPointIndices[0]);
            Assert.AreEqual(path.Points.Count - 1, path.ControlPointIndices[Zigzag.Length - 1]);
            for (int i = 0; i < Zigzag.Length; i++) Assert.AreEqual(Zigzag[i], path.Points[path.ControlPointIndices[i]], $"control point {i}");
        }

        [Test]
        public void ResamplesEvenlyAlongArcLength()
        {
            var path = Build(Zigzag);
            double spacing = path.Settings.SpacingMeters;
            double sum = 0.0;
            for (int i = 1; i < path.Points.Count; i++)
            {
                double gap = Distance(path.Points[i - 1], path.Points[i]);
                sum += gap;
                Assert.LessOrEqual(gap, spacing + 1e-9, $"gap {i}");
                Assert.GreaterOrEqual(gap, 0.95 * spacing, $"gap {i}");
                Assert.AreEqual(sum, path.Distances[i], 1e-9);
            }

            Assert.AreEqual(sum, path.LengthMeters, 1e-9);
            Assert.Greater(path.LengthMeters, new TrailDraftLength(Zigzag).Straight, "the curve is a little longer than the straight legs");
            Assert.Less(path.LengthMeters, new TrailDraftLength(Zigzag).Straight * 1.05);

            var fine = Build(Zigzag, new TrailPathSettings { SpacingMeters = 0.5, EvaluationStepMeters = 0.25 });
            Assert.AreEqual(path.LengthMeters, fine.LengthMeters, 0.5, "length does not depend on spacing");
        }

        [Test]
        public void IsSmoothOnOrdinaryTurns()
        {
            var path = Build(Zigzag);
            Assert.AreEqual(0, path.StraightenedSpans);
            Assert.IsFalse(path.CrossesItself);
            Assert.Less(MaxTurnDegrees(path.Points), 6.0, "≤ 6° change of direction per 2 m");
        }

        [Test]
        public void CollinearPointsGiveAStraightLine()
        {
            var points = new[] { new MapPoint(100, 100), new MapPoint(160, 180), new MapPoint(190, 220), new MapPoint(400, 500) };
            var path = Build(points);
            Assert.AreEqual(Distance(points[0], points[3]), path.LengthMeters, 1e-6);
            foreach (var p in path.Points)
            {
                double cross = (points[3].East - points[0].East) * (p.North - points[0].North) - (points[3].North - points[0].North) * (p.East - points[0].East);
                Assert.AreEqual(0.0, cross / Distance(points[0], points[3]), 1e-6, $"{p} off the line");
            }
        }

        [Test]
        public void ShortDrafts()
        {
            var empty = Build(new MapPoint[0]);
            Assert.AreEqual(0, empty.Points.Count);
            Assert.AreEqual(0.0, empty.LengthMeters);

            var single = Build(new[] { new MapPoint(500, 500) });
            Assert.AreEqual(1, single.Points.Count);
            Assert.AreEqual(new MapPoint(500, 500), single.Points[0]);

            var two = Build(new[] { new MapPoint(500, 500), new MapPoint(500, 530) });
            Assert.AreEqual(30.0, two.LengthMeters, 1e-9);
            Assert.AreEqual(16, two.Points.Count, "15 pieces of 2 m");
        }

        [Test]
        public void HairpinWithShortHook_HasNoCusp()
        {
            // Long leg down, a 6 m hook, long leg back up: uniform knots cusp here.
            var hook = new[] { new MapPoint(1000, 1200), new MapPoint(1000, 1000), new MapPoint(1006, 1000), new MapPoint(1006, 1200) };
            var centripetal = Build(hook);
            var uniform = Build(hook, new TrailPathSettings { Parameterization = CurveParameterization.Uniform, RemoveCrossings = false });

            Assert.Greater(MaxTurnDegrees(uniform.Points), 90.0, "uniform knots reverse direction (cusp)");
            Assert.Less(MaxTurnDegrees(centripetal.Points), 45.0, "centripetal turns smoothly");
            Assert.AreEqual(0, Crossings(centripetal.Points));
            Assert.IsFalse(centripetal.CrossesItself);
        }

        [Test]
        public void TightTurns_NeverLoop_WhenTheControlPointsDoNot()
        {
            // Seeded hairpins: 3–6 points, 108–180° turns, legs of 3–13 m or 40–190 m.
            var random = new DeterministicRandom(33);
            int simple = 0, eased = 0, uniformLoops = 0, rawCentripetalLoops = 0;
            for (int trial = 0; trial < 600; trial++)
            {
                int n = 3 + (int)random.Range(0.0, 4.0);
                var points = new List<MapPoint> { new MapPoint(1000, 1000) };
                double heading = random.Range(0.0, 2.0 * Math.PI);
                for (int i = 1; i < n; i++)
                {
                    heading += (random.Range(0.0, 1.0) < 0.5 ? 1 : -1) * Math.PI * (0.6 + 0.4 * random.Range(0.0, 1.0));
                    double length = random.Range(0.0, 1.0) < 0.5 ? 3.0 + random.Range(0.0, 10.0) : 40.0 + random.Range(0.0, 150.0);
                    var last = points[points.Count - 1];
                    points.Add(new MapPoint(last.East + Math.Cos(heading) * length, last.North + Math.Sin(heading) * length));
                }

                if (Crossings(points) > 0) continue; // a loop drawn on purpose is the player's
                simple++;

                var path = Build(points);
                Assert.IsFalse(path.CrossesItself, $"trial {trial}");
                Assert.AreEqual(0, Crossings(path.Points), $"trial {trial}");
                for (int i = 0; i < points.Count; i++) Assert.AreEqual(points[i], path.Points[path.ControlPointIndices[i]]);
                if (path.StraightenedSpans > 0) eased++;

                if (Build(points, new TrailPathSettings { Parameterization = CurveParameterization.Uniform, RemoveCrossings = false }).CrossesItself) uniformLoops++;
                if (Build(points, new TrailPathSettings { RemoveCrossings = false }).CrossesItself) rawCentripetalLoops++;
            }

            UnityEngine.Debug.Log($"[3.3] {simple} simple hairpin drafts: uniform loops {uniformLoops}, centripetal before easing {rawCentripetalLoops}, eased {eased}, after easing 0");
            Assert.Greater(simple, 300);
            Assert.Greater(uniformLoops, 0, "the test cases are tight enough to loop a naive curve");
            Assert.Greater(eased, 0, "easing was exercised");
            Assert.AreEqual(rawCentripetalLoops, eased);
        }

        [Test]
        public void ADrawnLoop_IsReported()
        {
            var loop = new[] { new MapPoint(1000, 1200), new MapPoint(1000, 1000), new MapPoint(1100, 1100), new MapPoint(900, 1100) };
            var path = Build(loop);
            Assert.IsTrue(path.CrossesItself);
            for (int i = 0; i < loop.Length; i++) Assert.AreEqual(loop[i], path.Points[path.ControlPointIndices[i]]);
        }

        [Test]
        public void StaysOnTheMap()
        {
            // Along the west edge, then a sharp turn east: the curve would swing past the edge.
            var points = new[] { new MapPoint(0, 100), new MapPoint(0, 200), new MapPoint(60, 240), new MapPoint(2000, 1990), new MapPoint(1950, 2000) };
            var path = Build(points);
            foreach (var p in path.Points) Assert.IsTrue(Frame.Contains(p), $"{p}");
        }

        [Test]
        public void RebuildIsRepeatableAndReusesItsBuffers()
        {
            var path = Build(Zigzag);
            var first = new List<MapPoint>(path.Points);
            path.Rebuild(Zigzag, Frame);
            CollectionAssert.AreEqual(first, path.Points);

            path.Rebuild(new[] { Zigzag[0], Zigzag[1] }, Frame);
            Assert.AreEqual(2, path.ControlPointIndices.Count);
            Assert.AreEqual(Zigzag[1], path.Points[path.Points.Count - 1]);

            Assert.Throws<ArgumentOutOfRangeException>(() => new TrailPath(new TrailPathSettings { SpacingMeters = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrailPath(new TrailPathSettings { SpacingMeters = 2, EvaluationStepMeters = 3 }));
            Assert.Throws<ArgumentNullException>(() => path.Rebuild(null, Frame));
        }

        /// <summary>Straight leg length of a control polygon (as <see cref="TrailDraft.StraightLengthMeters"/>).</summary>
        readonly struct TrailDraftLength
        {
            public readonly double Straight;

            public TrailDraftLength(IReadOnlyList<MapPoint> points)
            {
                var draft = new TrailDraft(Frame);
                foreach (var p in points) draft.Add(p);
                Straight = draft.StraightLengthMeters;
            }
        }
    }
}
