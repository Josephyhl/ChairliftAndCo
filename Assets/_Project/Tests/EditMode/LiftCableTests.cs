using System;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.4 acceptance: generate cable loops — verify continuity at both turnarounds.</summary>
    public class LiftCableTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly double Tan20 = Math.Tan(20 * Math.PI / 180);
        static GeneratedMountain _mountain;
        static StarterSites _starter;
        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static StarterSites Starter => _starter ??= StarterSites.Plan(Mountain);

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static TerrainQuery Ramp()
        {
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * Frame.SampleSpacingMeters * Tan20);
            return new TerrainQuery(field);
        }

        static LiftCableLoop Loop(MapPoint lower, MapPoint upper, TerrainQuery q, LiftCableSettings settings = null)
        {
            var plan = LiftTowerPlan.Place(LiftProfile.Sample(lower, upper, q), q);
            Assert.IsTrue(plan.IsComplete, plan.FailureReason);
            return LiftCableLoop.Build(plan, settings);
        }

        static double Heading(CablePoint a, CablePoint b) => Math.Atan2(b.Point.East - a.Point.East, b.Point.North - a.Point.North);

        static double Turn(double from, double to)
        {
            double d = to - from;
            while (d > Math.PI) d -= 2 * Math.PI;
            while (d < -Math.PI) d += 2 * Math.PI;
            return d;
        }

        /// <summary>Continuity and shape rules every loop must keep, checked from its points alone.</summary>
        static void AssertContinuous(LiftCableLoop loop, string label)
        {
            var pts = loop.Points;
            var settings = new LiftCableSettings();
            double r = loop.BullwheelRadiusMeters;

            // Closed: the last point is the first.
            Assert.AreEqual(pts[0].Point.East, pts[pts.Count - 1].Point.East, 1e-9, label + ": closed (east)");
            Assert.AreEqual(pts[0].Point.North, pts[pts.Count - 1].Point.North, 1e-9, label + ": closed (north)");
            Assert.AreEqual(pts[0].ElevationMeters, pts[pts.Count - 1].ElevationMeters, 1e-9, label + ": closed (height)");

            // No gaps: strand steps at most the step (plus the rise), turn steps one chord of the bullwheel.
            double chord = 2 * r * Math.Sin(Math.PI / settings.TurnSegments / 2);
            for (int i = 1; i < pts.Count; i++)
            {
                double gap = LiftCableLoop.Gap(pts[i - 1], pts[i]);
                Assert.Greater(gap, 1e-6, $"{label}: duplicate point at {i}");
                bool turn = pts[i].Part == CablePart.UpperTurn || pts[i].Part == CablePart.LowerTurn;
                Assert.LessOrEqual(gap, turn ? chord + 1e-6 : settings.StepMeters * 1.5, $"{label}: gap at {i} ({pts[i].Part})");
            }

            // Parts in order, each once.
            var order = new[] { CablePart.UpStrand, CablePart.UpperTurn, CablePart.DownStrand, CablePart.LowerTurn };
            int part = 0;
            for (int i = 1; i < pts.Count; i++)
                if (pts[i].Part != order[part])
                {
                    part++;
                    Assert.Less(part, 4, label + ": parts out of order");
                    Assert.AreEqual(order[part], pts[i].Part, label + ": parts out of order");
                }

            Assert.AreEqual(3, part, label + ": all four parts");

            // At each of the four joins the heading changes by no more than one turn step (no kink), and each turn sweeps 180°.
            double step = Math.PI / settings.TurnSegments;
            foreach (var p in order)
            {
                int start = loop.StartOf(p);
                if (start < 2) continue;
                double turnHere = Turn(Heading(pts[start - 2], pts[start - 1]), Heading(pts[start - 1], pts[start]));
                Assert.LessOrEqual(Math.Abs(turnHere), step / 2 + 1e-6, $"{label}: heading change entering {p}");
            }

            foreach (var p in new[] { CablePart.UpperTurn, CablePart.LowerTurn })
            {
                int start = loop.StartOf(p);
                int end = start;
                while (end + 1 < pts.Count && pts[end + 1].Part == p) end++;
                var before = pts[start - 1];
                double sweep = 0;
                double h = Heading(pts[start - 2], before);
                var prev = before;
                for (int i = start; i <= end; i++)
                {
                    double next = Heading(prev, pts[i]);
                    sweep += Turn(h, next);
                    h = next;
                    prev = pts[i];
                }

                // The strand after the turn continues the sweep's last chord by half a step, completing 180°.
                double after = Heading(pts[end], pts[Math.Min(end + 1, pts.Count - 1)]);
                if (end + 1 < pts.Count) sweep += Turn(h, after);
                else sweep += Turn(h, Heading(pts[0], pts[1]));
                Assert.AreEqual(Math.PI, Math.Abs(sweep), 1e-6, $"{label}: {p} turns 180°");

                // Every turn point is on the bullwheel circle at the terminal line height.
                var samples = loop.Towers.Profile.Samples;
                var center = p == CablePart.UpperTurn ? samples[samples.Count - 1] : samples[0];
                for (int i = start; i <= end; i++)
                {
                    double de = pts[i].Point.East - center.Point.East, dn = pts[i].Point.North - center.Point.North;
                    Assert.AreEqual(r, Math.Sqrt(de * de + dn * dn), 1e-6, $"{label}: {p} point {i} on the bullwheel");
                    Assert.AreEqual(center.LineMeters, pts[i].ElevationMeters, 1e-9);
                }
            }

            // Lengths add up.
            Assert.AreEqual(pts[pts.Count - 1].DistanceMeters, loop.LengthMeters, 1e-6, label + ": length");
            Assert.AreEqual(Math.PI * r, loop.UpperTurnMeters, Math.PI * r * 0.01, label + ": upper turn ≈ half a circle");
            Assert.AreEqual(Math.PI * r, loop.LowerTurnMeters, Math.PI * r * 0.01, label + ": lower turn ≈ half a circle");
            Assert.AreEqual(loop.UpStrandMeters, loop.DownStrandMeters, loop.UpStrandMeters * 0.02, label + ": strands about equal");
        }

        [Test]
        public void RampLoop_IsClosedAndContinuous_AtBothTurnarounds()
        {
            var q = Ramp();
            var loop = Loop(P(1000, 500), P(1000, 1100), q);
            AssertContinuous(loop, "ramp");
        }

        [Test]
        public void StrandsPassThroughTheCrossArmEnds_UpOnTheRight()
        {
            var q = Ramp();
            var loop = Loop(P(1000, 500), P(1000, 1100), q);
            double r = loop.BullwheelRadiusMeters;
            Assert.AreEqual(2.5, r, 1e-9, "half the 5 m gauge");
            foreach (var tower in loop.Towers.Towers)
            {
                bool up = false, down = false;
                foreach (var p in loop.Points)
                {
                    if (Math.Abs(p.ElevationMeters - tower.TopMeters) > 1e-9) continue;
                    // The line runs north: right = east.
                    if (p.Part == CablePart.UpStrand && Math.Abs(p.Point.East - (tower.Point.East + r)) < 1e-6 && Math.Abs(p.Point.North - tower.Point.North) < 1e-6) up = true;
                    if (p.Part == CablePart.DownStrand && Math.Abs(p.Point.East - (tower.Point.East - r)) < 1e-6 && Math.Abs(p.Point.North - tower.Point.North) < 1e-6) down = true;
                }

                Assert.IsTrue(up, $"tower {tower.Number}: up strand on the right arm");
                Assert.IsTrue(down, $"tower {tower.Number}: down strand on the left arm");
            }

            // Up strand climbs, down strand descends (apart from sag dips, overall).
            int upStart = loop.StartOf(CablePart.UpStrand), turn = loop.StartOf(CablePart.UpperTurn);
            Assert.Greater(loop.Points[turn - 1].ElevationMeters, loop.Points[upStart].ElevationMeters + 200);
        }

        [Test]
        public void Sag_HangsBetweenSupports_AndKeepsClearance()
        {
            var q = Ramp();
            var loop = Loop(P(1000, 500), P(1000, 1100), q);
            var plan = loop.Towers;
            foreach (var span in plan.Spans)
            {
                double mid = (span.FromMeters + span.ToMeters) / 2;
                double chord = (span.FromTopMeters + span.ToTopMeters) / 2;
                Assert.AreEqual(chord - 0.02 * span.HorizontalMeters, span.CableAt(mid), 1e-9, "2 % sag at mid-span");
                Assert.Greater(span.SagMeters, 0);
            }

            Assert.AreEqual(0.02 * plan.Spans[0].HorizontalMeters, plan.Spans[0].SagMeters, 1e-9);
            Assert.Greater(loop.MaxSagMeters, 1.5);

            // Every strand point keeps the required clearance over the ground right below it.
            var settings = plan.Profile.Settings;
            double length = plan.Profile.LengthMeters;
            foreach (var p in loop.Points)
            {
                if (p.Part != CablePart.UpStrand && p.Part != CablePart.DownStrand) continue;
                double d = p.Point.North - 500;
                Assert.GreaterOrEqual(p.ElevationMeters - q.HeightAt(p.Point), settings.RequiredAt(d, length) - 0.02, $"strand clearance at {d:0} m");
            }
        }

        [Test]
        public void FinerTurns_StayContinuous()
        {
            var q = Ramp();
            var loop = Loop(P(1000, 500), P(1000, 800), q, new LiftCableSettings { TurnSegments = 64, StepMeters = 0.5 });
            Assert.AreEqual(64, CountPart(loop, CablePart.UpperTurn));
            Assert.LessOrEqual(loop.MaxGapMeters, 0.6);
            var coarse = Loop(P(1000, 500), P(1000, 800), q);
            Assert.AreEqual(Math.PI * 2.5, loop.UpperTurnMeters, 0.01, "finer turns approach the true half circle");
            Assert.AreEqual(coarse.UpStrandMeters, loop.UpStrandMeters, 0.05, "the strand length does not depend on sampling");
        }

        [Test]
        public void NoLoop_WithoutACompleteTowerPlan()
        {
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * 4 * Tan20 + 100 / (1 + Math.Exp(-(row * 4 - 800) / 1.0)));
            var q = new TerrainQuery(field);
            var plan = LiftTowerPlan.Place(LiftProfile.Sample(P(1000, 600), P(1000, 1000), q), q);
            Assert.IsFalse(plan.IsComplete);
            Assert.IsNull(LiftCableLoop.Build(plan));
            var report = LiftPlacementCheck.Check(P(1000, 600), P(1000, 1000), q);
            Assert.IsNull(report.Cable);
            Assert.IsFalse(report.Has("cable"));
        }

        [Test]
        public void DefaultSeed_StarterAndSpurLoops_AreContinuous()
        {
            var q = new TerrainQuery(Mountain.Field);
            var report = LiftPlacementCheck.Check(Starter.LiftBottom, Starter.LiftTop, q, Starter.ToMask(), Starter);
            Assert.IsNotNull(report.Cable);
            AssertContinuous(report.Cable, "starter");
            Assert.IsTrue(report.Has("cable"));
            Assert.AreEqual(2 * 640 + 2 * Math.PI * 2.5, report.Cable.LengthMeters, 15, "about twice the 640 m line plus two half turns");

            var spur = LiftPlacementCheck.Check(LiftProfileTests.RidgeLower, LiftProfileTests.RidgeUpper, q, Starter.ToMask(), Starter);
            Assert.IsNotNull(spur.Cable);
            AssertContinuous(spur.Cable, "spur");
        }

        [Test]
        public void RandomLines_OnTheDefaultSeed_GiveContinuousLoops()
        {
            var q = new TerrainQuery(Mountain.Field);
            var rnd = new Random(44);
            int built = 0;
            for (int i = 0; i < 30; i++)
            {
                var a = P(300 + rnd.NextDouble() * 1400, 300 + rnd.NextDouble() * 1400);
                double angle = rnd.NextDouble() * Math.PI * 2, length = 150 + rnd.NextDouble() * 900;
                var b = P(a.East + Math.Cos(angle) * length, a.North + Math.Sin(angle) * length);
                if (!Frame.Contains(b)) continue;
                var plan = LiftTowerPlan.Place(LiftProfile.Sample(a, b, q), q);
                var loop = LiftCableLoop.Build(plan);
                if (!plan.IsComplete)
                {
                    Assert.IsNull(loop);
                    continue;
                }

                AssertContinuous(loop, $"line {i}");
                built++;
            }

            Assert.Greater(built, 15);
        }

        static int CountPart(LiftCableLoop loop, CablePart part)
        {
            int n = 0;
            foreach (var p in loop.Points) if (p.Part == part) n++;
            return n;
        }
    }
}
