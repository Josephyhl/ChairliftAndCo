using System;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 4.3 acceptance: place towers — verify span limits and terrain contact.</summary>
    public class LiftTowerTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly double Tan20 = Math.Tan(20 * Math.PI / 180);
        static GeneratedMountain _mountain;
        static StarterSites _starter;
        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static StarterSites Starter => _starter ??= StarterSites.Plan(Mountain);
        static TerrainQuery Real => new TerrainQuery(Mountain.Field);

        static MapPoint P(double e, double n) => new MapPoint(e, n);

        static TerrainQuery Terrain(Func<double, double, double> height)
        {
            var field = new HeightField(Frame, 0f);
            int n = Frame.SamplesPerSide;
            double s = Frame.SampleSpacingMeters;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)height(col * s, row * s);
            return new TerrainQuery(field);
        }

        static TerrainQuery Ramp => Terrain((e, n) => n * Tan20);

        static Func<double, double, double> RampWithBump(double e0, double n0, double h, double sigma) =>
            (e, n) => n * Tan20 + h * Math.Exp(-((e - e0) * (e - e0) + (n - n0) * (n - n0)) / (2 * sigma * sigma));

        static LiftTowerPlan Plan(MapPoint lower, MapPoint upper, TerrainQuery q, LiftTowerSettings s = null) =>
            LiftTowerPlan.Place(LiftProfile.Sample(lower, upper, q), q, s);

        /// <summary>Every rule a finished plan must keep, checked independently of how it was built.</summary>
        static void AssertSound(LiftTowerPlan plan, TerrainQuery q, string label)
        {
            var t = plan.Settings;
            Assert.IsTrue(plan.IsComplete, label + ": " + plan.FailureReason);
            Assert.AreEqual(plan.Towers.Count + 1, plan.Spans.Count, label + ": spans = towers + 1");

            // Span limits: every span within the maximum, supports at least the minimum apart, spans joined end to end.
            double previous = 0;
            foreach (var span in plan.Spans)
            {
                Assert.LessOrEqual(span.LengthMeters, t.MaxSpanMeters + 1e-9, label + ": span length");
                Assert.GreaterOrEqual(span.HorizontalMeters, t.MinSpanMeters - 1e-9, label + ": supports too close");
                Assert.AreEqual(previous, span.FromMeters, 1e-9, label + ": spans join");
                previous = span.ToMeters;
            }

            Assert.AreEqual(plan.Profile.LengthMeters, previous, 1e-9, label + ": reaches the upper terminal");
            foreach (var span in plan.Spans)
            {
                Assert.AreEqual(t.SagRatio * span.HorizontalMeters, span.SagMeters, 1e-9, label + ": sag");
                Assert.AreEqual(span.FromTopMeters, span.CableAt(span.FromMeters), 1e-9, label + ": no sag at a support");
                Assert.AreEqual(span.ToTopMeters, span.CableAt(span.ToMeters), 1e-9);
            }

            // Terrain contact: each tower stands on the ground at its center, the foundation reaches the lowest footing corner, heights in range.
            double half = t.FootingMeters / 2;
            for (int i = 0; i < plan.Towers.Count; i++)
            {
                var tower = plan.Towers[i];
                Assert.AreEqual(i + 1, tower.Number);
                Assert.AreEqual(q.HeightAt(tower.Point), tower.BaseMeters, 1e-9, label + ": tower base on the ground");
                Assert.LessOrEqual(tower.FootingLowMeters, tower.BaseMeters);
                var corners = plan.FootingCorners(tower);
                double lowest = tower.BaseMeters;
                foreach (var corner in corners)
                {
                    Assert.AreEqual(half * Math.Sqrt(2), Math.Sqrt((corner.East - tower.Point.East) * (corner.East - tower.Point.East) + (corner.North - tower.Point.North) * (corner.North - tower.Point.North)), 1e-9);
                    lowest = Math.Min(lowest, q.HeightAt(corner));
                }

                Assert.AreEqual(lowest, tower.FootingLowMeters, 1e-9, label + ": the foundation reaches exactly the lowest footing corner, so no corner floats");
                Assert.GreaterOrEqual(tower.HeightMeters, t.MinTowerHeightMeters - 0.011, label + ": tower too short");
                Assert.LessOrEqual(tower.HeightMeters, t.MaxTowerHeightMeters + 1e-9, label + ": tower too tall");
                Assert.Greater(tower.DistanceMeters, 0);
                Assert.Less(tower.DistanceMeters, plan.Profile.LengthMeters);
            }

            // Clearance over the supported line at a finer step than the profile.
            double length = plan.Profile.LengthMeters;
            var first = plan.Profile.Samples[0].Point;
            var last = plan.Profile.Samples[plan.Profile.Samples.Count - 1].Point;
            for (double d = 0; d <= length; d += 0.5)
            {
                var p = P(first.East + (last.East - first.East) * d / length, first.North + (last.North - first.North) * d / length);
                double need = plan.Profile.Settings.RequiredAt(d, length);
                Assert.GreaterOrEqual(plan.LineAt(d) - q.HeightAt(p), need - 0.25, $"{label}: clearance at {d:0.0} m");
            }
        }

        [Test]
        public void EvenRamp_TowersAtTheStandardHeight_EverySpanWithinTheLimit()
        {
            var q = Ramp;
            var plan = Plan(P(1000, 500), P(1000, 1500), q);
            AssertSound(plan, q, "ramp");
            double inclined = 1000 / Math.Cos(20 * Math.PI / 180);
            Assert.GreaterOrEqual(plan.Spans.Count, (int)Math.Ceiling(inclined / 100), "at least enough spans for 1,064 m at 100 m each");
            Assert.LessOrEqual(plan.TallestTowerMeters, 12.5, "an even slope needs no tall towers");
            for (int i = 1; i < plan.Towers.Count - 1; i++)
                Assert.AreEqual(10.0, plan.Towers[i].HeightMeters, 0.5, $"tower {i + 1}: even slope, standard height (no short/tall alternation)");
            Assert.Greater(plan.LongestSpanMeters, 90, "spans are used nearly to the limit");
        }

        [Test]
        public void ShorterSpanLimit_AddsTowers()
        {
            var q = Ramp;
            var normal = Plan(P(1000, 500), P(1000, 1500), q);
            var tight = Plan(P(1000, 500), P(1000, 1500), q, new LiftTowerSettings { MaxSpanMeters = 50 });
            AssertSound(tight, q, "50 m spans");
            Assert.Greater(tight.Towers.Count, normal.Towers.Count);
            Assert.LessOrEqual(tight.LongestSpanMeters, 50 + 1e-9);
        }

        [Test]
        public void ShortLine_WithinOneSpan_NeedsNoTowers_UnlessItSags()
        {
            var q = Ramp;
            var sagging = Plan(P(1000, 600), P(1000, 690), q);
            AssertSound(sagging, q, "short, sagging");
            Assert.AreEqual(1, sagging.Towers.Count, "1.8 m of sag mid-span needs one tower");
            var plan = Plan(P(1000, 600), P(1000, 690), q, new LiftTowerSettings { SagRatio = 0 });
            AssertSound(plan, q, "short");
            Assert.AreEqual(0, plan.Towers.Count);
            Assert.AreEqual(1, plan.Spans.Count);
        }

        [Test]
        public void Ridge_IsCarried_ByATallerTowerNearTheCrest()
        {
            var q = Terrain(RampWithBump(1000, 800, 40, 30));
            var plan = Plan(P(1000, 600), P(1000, 1000), q);
            AssertSound(plan, q, "ridge");
            Assert.Greater(plan.TallestTowerMeters, 12, "the crest needs more than a minimum tower");
            bool nearCrest = false;
            foreach (var t in plan.Towers) nearCrest |= Math.Abs(t.DistanceMeters - 200) < 60;
            Assert.IsTrue(nearCrest, "a tower stands on the ridge");

            var report = LiftPlacementCheck.Check(P(1000, 600), P(1000, 1000), q);
            Assert.IsFalse(report.HasErrors);
            Assert.IsTrue(report.Has("towers"));
            Assert.IsTrue(report.Has("ridge"), "the straight-line ridge is still listed");
            foreach (var i in report.Issues)
                if (i.Code == "ridge") Assert.AreEqual(LiftIssueSeverity.Info, i.Severity, "carried by towers: context only");
        }

        [Test]
        public void SteepWall_CannotBeCarried_AndIsAnError()
        {
            // A 100 m step in 8 m: no 8–20 m tower within 100 m spans clears it.
            var q = Terrain((e, n) => n * Tan20 + 100 / (1 + Math.Exp(-(n - 800) / 1.0)));
            var plan = Plan(P(1000, 600), P(1000, 1000), q);
            Assert.IsFalse(plan.IsComplete);
            Assert.IsNotNull(plan.FailureMeters);
            Assert.Less(plan.FailureMeters.Value, 200, "stuck before the wall");
            StringAssert.Contains("keeps 8 m clearance", plan.FailureReason);
            foreach (var span in plan.Spans) Assert.LessOrEqual(span.LengthMeters, 100 + 1e-9, "spans placed so far are still within the limit");

            var report = LiftPlacementCheck.Check(P(1000, 600), P(1000, 1000), q);
            Assert.IsTrue(report.HasErrors);
            Assert.IsTrue(report.Has("towers-fail"));
            foreach (var i in report.Issues)
                if (i.Code == "ridge") Assert.AreEqual(LiftIssueSeverity.Warning, i.Severity, "not carried: still a warning beside the error");
        }

        [Test]
        public void Valley_IsCrossed_WithMinimumTowers()
        {
            var q = Terrain(RampWithBump(1000, 800, -40, 50));
            var plan = Plan(P(1000, 600), P(1000, 1000), q);
            AssertSound(plan, q, "valley");
        }

        [Test]
        public void Placement_IsDeterministic()
        {
            var q = Real;
            var a = Plan(LiftProfileTests.RidgeLower, LiftProfileTests.RidgeUpper, q);
            var b = Plan(LiftProfileTests.RidgeLower, LiftProfileTests.RidgeUpper, q);
            Assert.AreEqual(a.Towers.Count, b.Towers.Count);
            for (int i = 0; i < a.Towers.Count; i++)
            {
                Assert.AreEqual(a.Towers[i].DistanceMeters, b.Towers[i].DistanceMeters);
                Assert.AreEqual(a.Towers[i].HeightMeters, b.Towers[i].HeightMeters);
            }
        }

        [Test]
        public void DefaultSeed_StarterAndSpurLines_AreSound()
        {
            var q = Real;
            var starter = Plan(Starter.LiftBottom, Starter.LiftTop, q);
            AssertSound(starter, q, "starter");
            Assert.LessOrEqual(starter.TallestTowerMeters, 20);

            var spur = Plan(LiftProfileTests.RidgeLower, LiftProfileTests.RidgeUpper, q);
            AssertSound(spur, q, "spur");
            Assert.Greater(spur.TallestTowerMeters, 14, "the spur needs tall towers");

            var report = LiftPlacementCheck.Check(Starter.LiftBottom, Starter.LiftTop, q, Starter.ToMask(), Starter);
            Assert.IsFalse(report.HasErrors);
            Assert.IsTrue(report.Has("towers"));
        }

        [Test]
        public void RandomLines_OnTheDefaultSeed_AreSoundOrFailWithAReason()
        {
            var q = Real;
            var rnd = new Random(41);
            int complete = 0;
            for (int i = 0; i < 40; i++)
            {
                var a = P(300 + rnd.NextDouble() * 1400, 300 + rnd.NextDouble() * 1400);
                double angle = rnd.NextDouble() * Math.PI * 2, length = 150 + rnd.NextDouble() * 900;
                var b = P(a.East + Math.Cos(angle) * length, a.North + Math.Sin(angle) * length);
                if (!Frame.Contains(b)) continue;
                var plan = Plan(a, b, q);
                if (plan.IsComplete)
                {
                    AssertSound(plan, q, $"line {i}");
                    complete++;
                }
                else
                {
                    Assert.IsFalse(string.IsNullOrEmpty(plan.FailureReason));
                }
            }

            Assert.Greater(complete, 20, "most lines on the mountain can be carried");
        }
    }
}
