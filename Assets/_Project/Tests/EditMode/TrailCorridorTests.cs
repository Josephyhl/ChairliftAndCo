using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.4: width — both edges, and self-intersection of the corridor.</summary>
    public class TrailCorridorTests
    {
        static readonly MapFrame Frame = MapFrame.Default;

        static readonly MapPoint[] Zigzag =
        {
            new MapPoint(965, 1745), new MapPoint(995, 1650), new MapPoint(955, 1555),
            new MapPoint(1010, 1465), new MapPoint(985, 1370), new MapPoint(1030, 1280),
        };

        /// <summary>Down, a U-turn between legs 30 m apart (turn radius ≈ 13 m), and back up.</summary>
        static readonly MapPoint[] Hook30 =
        {
            new MapPoint(1000, 1200), new MapPoint(1000, 1000), new MapPoint(1030, 1000), new MapPoint(1030, 1200),
        };

        /// <summary>Down, round a bend, and back up alongside the first leg about 18 m away.</summary>
        static readonly MapPoint[] NearPass =
        {
            new MapPoint(500, 1500), new MapPoint(500, 1200), new MapPoint(560, 1150), new MapPoint(620, 1200), new MapPoint(518, 1450),
        };

        static (TrailPath path, TrailCorridor corridor) Build(IReadOnlyList<MapPoint> points, double width)
        {
            var path = new TrailPath();
            path.Rebuild(points, Frame);
            var corridor = new TrailCorridor();
            corridor.Rebuild(path, width, Frame);
            return (path, corridor);
        }

        static double Distance(MapPoint a, MapPoint b) => Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));

        [Test]
        public void Edges_AreHalfTheWidthEachSide()
        {
            var (path, corridor) = Build(Zigzag, 24.0);
            Assert.AreEqual(path.Points.Count, corridor.Left.Count);
            Assert.AreEqual(path.Points.Count, corridor.Right.Count);
            for (int i = 0; i < path.Points.Count; i++)
            {
                Assert.AreEqual(24.0, Distance(corridor.Left[i], corridor.Right[i]), 1e-9, $"sample {i}");
                Assert.AreEqual(path.Points[i].East, 0.5 * (corridor.Left[i].East + corridor.Right[i].East), 1e-9);
                Assert.AreEqual(path.Points[i].North, 0.5 * (corridor.Left[i].North + corridor.Right[i].North), 1e-9);
            }

            Assert.IsFalse(corridor.SelfIntersects);
            Assert.AreEqual(0, corridor.ProblemRangeCount);
            Assert.AreEqual(24.0, corridor.WidthMeters);
        }

        [Test]
        public void LeftIsLeftOfTheDirectionOfTravel()
        {
            // Heading south (downhill on this map): left is east.
            var (_, corridor) = Build(new[] { new MapPoint(500, 900), new MapPoint(500, 600) }, 20.0);
            foreach (var p in corridor.Left) Assert.AreEqual(510.0, p.East, 1e-9);
            foreach (var p in corridor.Right) Assert.AreEqual(490.0, p.East, 1e-9);
        }

        [Test]
        public void OrdinaryRun_HasNoProblemsAtAnyAllowedWidth()
        {
            foreach (double width in new[] { TrailDraft.MinWidthMeters, 24.0, 40.0, TrailDraft.MaxWidthMeters })
            {
                var (_, corridor) = Build(Zigzag, width);
                Assert.IsFalse(corridor.SelfIntersects, $"width {width}");
                Assert.Greater(corridor.MinTurnRadiusMeters, width / 2.0);
            }
        }

        [Test]
        public void TurnTighterThanHalfTheWidth_IsDetectedAtTheTurn()
        {
            var (path, narrow) = Build(Hook30, 24.0);
            Assert.Greater(narrow.MinTurnRadiusMeters, 12.0, "radius ≈ 13 m");
            Assert.IsFalse(narrow.SelfIntersects, "24 m fits a 13 m turn");

            var (_, wide) = Build(Hook30, 30.0);
            Assert.IsTrue(wide.TooTight);
            Assert.IsTrue(wide.EdgesCross, "the inner edge folds over");
            Assert.IsFalse(wide.Overlaps, "legs 30 m apart only touch at 30 m");
            Assert.Greater(wide.ProblemRangeCount, 0);
            for (int r = 0; r < wide.ProblemRangeCount; r++)
            {
                var p = path.Points[wide.ProblemRangeStart(r)];
                Assert.Less(p.North, 1020.0, $"range {r} at {p} is at the U-turn");
            }
        }

        [Test]
        public void ComingBackNearItself_IsAnOverlap()
        {
            var (_, narrow) = Build(NearPass, 16.0);
            Assert.IsFalse(narrow.SelfIntersects, "16 m clears an 18 m gap");

            var (path, wide) = Build(NearPass, 24.0);
            Assert.IsTrue(wide.Overlaps);
            Assert.IsFalse(wide.TooTight, "every turn is gentle");
            // Both the first leg and the returning leg are marked.
            bool first = false, back = false;
            for (int i = 0; i < path.Points.Count; i++)
            {
                if (!wide.ProblemSamples[i]) continue;
                if (path.Distances[i] < 100.0) first = true;
                if (path.Distances[i] > path.LengthMeters - 100.0) back = true;
            }

            Assert.IsTrue(first && back);
        }

        [Test]
        public void CrossingCenterlines_AreAnOverlap()
        {
            var loop = new[] { new MapPoint(1000, 1200), new MapPoint(1000, 1000), new MapPoint(1100, 1100), new MapPoint(900, 1100) };
            var (_, corridor) = Build(loop, TrailDraft.MinWidthMeters);
            Assert.IsTrue(corridor.Overlaps);
            Assert.IsTrue(corridor.SelfIntersects);
        }

        [Test]
        public void EdgeBeyondTheMap_IsClampedAndReported()
        {
            var (_, corridor) = Build(new[] { new MapPoint(5, 100), new MapPoint(5, 400) }, 24.0);
            Assert.IsTrue(corridor.EdgeLeavesMap);
            foreach (var p in corridor.Left) Assert.IsTrue(Frame.Contains(p));
            foreach (var p in corridor.Right) Assert.IsTrue(Frame.Contains(p));
            Assert.IsFalse(corridor.SelfIntersects, "leaving the map is not a self-intersection");
        }

        [Test]
        public void RandomDownhillRuns_RaiseNoFalseAlarms()
        {
            var random = new DeterministicRandom(34);
            for (int trial = 0; trial < 200; trial++)
            {
                var points = new List<MapPoint> { new MapPoint(1000, 1800) };
                for (int i = 0; i < 8; i++)
                {
                    var last = points[points.Count - 1];
                    points.Add(new MapPoint(last.East + random.Range(-60.0, 60.0), last.North - random.Range(80.0, 140.0)));
                }

                var (_, corridor) = Build(points, 24.0);
                if (corridor.MinTurnRadiusMeters > 12.0) Assert.IsFalse(corridor.SelfIntersects, $"trial {trial}");
            }
        }

        [Test]
        public void ShortPathsAndArguments()
        {
            var (_, single) = Build(new[] { new MapPoint(500, 500) }, 24.0);
            Assert.AreEqual(0, single.Left.Count);
            Assert.IsFalse(single.SelfIntersects);
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrailCorridor().Rebuild(new TrailPath(), 0.0, Frame));
            Assert.Throws<ArgumentNullException>(() => new TrailCorridor().Rebuild(null, 10.0, Frame));
        }

        [Test]
        public void DraftWidth_IsClampedAndVersioned()
        {
            var draft = new TrailDraft(Frame);
            Assert.AreEqual(TrailDraft.DefaultWidthMeters, draft.WidthMeters);
            int version = draft.Version;
            Assert.AreEqual(30.0, draft.SetWidth(30.0));
            Assert.Greater(draft.Version, version);
            Assert.AreEqual(TrailDraft.MaxWidthMeters, draft.SetWidth(500.0));
            Assert.AreEqual(TrailDraft.MinWidthMeters, draft.SetWidth(1.0));
            version = draft.Version;
            draft.SetWidth(TrailDraft.MinWidthMeters);
            Assert.AreEqual(version, draft.Version, "same width, no change");
            Assert.Throws<ArgumentOutOfRangeException>(() => draft.SetWidth(double.NaN));
        }
    }
}
