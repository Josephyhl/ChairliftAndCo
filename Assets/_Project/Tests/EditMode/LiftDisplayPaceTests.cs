using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>D73: chairs of detachable lifts are drawn creeping through their stations; the simulation keeps its even spacing.</summary>
    public class LiftDisplayPaceTests
    {
        static LiftPlacementReport Line()
        {
            var frame = MapFrame.Default;
            var field = new HeightField(frame, 0f);
            int n = frame.SamplesPerSide;
            for (int row = 0; row < n; row++)
            for (int col = 0; col < n; col++)
                field[new GridCoord(col, row)] = (float)(row * frame.SampleSpacingMeters * 0.3);
            return LiftPlacementCheck.Check(new MapPoint(1000, 500), new MapPoint(1000, 1100), new TerrainQuery(field));
        }

        static IEnumerable<LiftPreset> Detachables() => new[] { LiftPreset.ExpressQuad, LiftPreset.ExpressSix, LiftPreset.Gondola };

        [Test]
        public void FixedGripChairs_AreDrawnWhereTheyAre()
        {
            var report = Line();
            foreach (var preset in new[] { LiftPreset.Double, LiftPreset.FixedQuad })
                Assert.IsNull(LiftDisplayPace.For(LiftCapacity.For(LiftChairSet.Place(report.Cable, preset), report.LowerStation, report.UpperStation), 5.0), preset.Name);
        }

        [Test]
        public void DetachedChairs_CreepPastThePlatforms_AndMeetTheSimulationAtLoadAndUnload()
        {
            var report = Line();
            foreach (var preset in Detachables())
            {
                var capacity = LiftCapacity.For(LiftChairSet.Place(report.Cable, preset), report.LowerStation, report.UpperStation);
                double lap = report.Cable.LengthMeters, speed = capacity.Chairs.LineSpeedMetersPerSecond;
                foreach (double level in new[] { 7.4, 10.0 })
                {
                    var pace = LiftDisplayPace.For(capacity, level);
                    Assert.AreEqual(capacity.LoadDistanceMeters, pace.Drawn(capacity.LoadDistanceMeters), 1e-6, preset.Name + ": boarded where the simulation boards");
                    Assert.AreEqual(capacity.UnloadDistanceMeters, pace.Drawn(capacity.UnloadDistanceMeters), 1e-3, preset.Name + ": left where the simulation unloads");

                    // One lap in small steps: always forward, never far from the simulated place, a lap ends where it began.
                    const double step = 0.25;
                    double total = 0.0, slowest = double.MaxValue, fastest = 0.0, farthest = 0.0;
                    int n = (int)Math.Round(lap / step);
                    double h = lap / n;
                    double previous = pace.Drawn(0.0);
                    for (int i = 1; i <= n; i++)
                    {
                        double at = pace.Drawn(i * h), moved = at - previous;
                        if (moved < 0.0) moved += lap;
                        if (moved <= 0.0 || moved > 1.3 * h) Assert.Fail($"{preset.Name} at {i * h:0.0} m: moved {moved} m while the rope ran {h} m");
                        double away = Math.Abs(at - i * h);
                        farthest = Math.Max(farthest, Math.Min(away, lap - away));
                        total += moved;
                        slowest = Math.Min(slowest, moved / h * speed);
                        fastest = Math.Max(fastest, moved / h * speed);
                        previous = at;
                    }

                    Assert.AreEqual(lap, total, 1e-6, "a lap is a lap");
                    TestContext.WriteLine($"{preset.Name}, {level} m: {slowest:0.00} m/s at the platforms, {fastest:0.00} m/s on the line ({speed:0.00} simulated), at most {farthest:0.0} m apart");
                    Assert.That(slowest, Is.InRange(1.2, 1.7), preset.Name + ": walking pace at the platforms");
                    Assert.Less(fastest, speed * 1.2, preset.Name + ": a little faster on this short line (600 m)");
                    Assert.AreEqual(1.0, pace.SlowAt(capacity.LoadDistanceMeters), 0.05, "slow at the load point");
                    Assert.AreEqual(1.0, pace.SlowAt(capacity.UnloadDistanceMeters), 0.05, "slow at the unload point");
                    Assert.AreEqual(0.0, pace.SlowAt(report.Cable.UpStrandMeters / 2.0), 0.0, "line speed between");
                }
            }
        }
    }
}
