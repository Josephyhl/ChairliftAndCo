using System;
using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Construction;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Art pass 2 (owner A8): built lifts stand as models, with the rope drawn down to boarding height at the stations.</summary>
    public class LiftModelTests
    {
        static DemoResortFixture _demo;

        [OneTimeSetUp]
        public void BuildDemo() => _demo = new DemoResortFixture();

        [OneTimeTearDown]
        public void Dispose()
        {
            _demo?.Dispose();
            _demo = null;
        }

        [Test]
        public void DrawnRope_ComesDownToBoardingHeight_ClearsTheGround_AndIsTheCheckedLineBetweenTowers()
        {
            var query = _demo.View.Query;
            foreach (var lift in _demo.Lifts.Lifts.Lifts)
            {
                var report = lift.Report;
                var plan = report.Towers;
                var line = LiftDisplayLine.For(report, query, 5.0);
                double length = plan.Profile.LengthMeters;
                double lowerGround = query.HeightAt(report.Lower.Value.Center), upperGround = query.HeightAt(report.Upper.Value.Center);
                TestContext.WriteLine($"{lift.Name}: rope {line.LowerMeters - lowerGround:0.0} m over the lower and {line.UpperMeters - upperGround:0.0} m over the upper terminal");
                Assert.That(line.LowerMeters - lowerGround, Is.InRange(LiftDisplayLine.BoardingRopeMeters - 1e-6, 6.0), lift.Name + ": boarding height");
                Assert.That(line.UpperMeters - upperGround, Is.InRange(LiftDisplayLine.BoardingRopeMeters - 1e-6, 6.0), lift.Name + ": unloading height");
                Assert.AreEqual(line.LowerMeters, line.ElevationAt(4.9), 1e-9, lift.Name + ": level through the station");

                double first = plan.Towers[0].DistanceMeters, last = plan.Towers[plan.Towers.Count - 1].DistanceMeters;
                foreach (var s in plan.Profile.Samples)
                {
                    double drawn = line.ElevationAt(s.DistanceMeters);
                    Assert.LessOrEqual(drawn, plan.LineAt(s.DistanceMeters) + 1.5, $"{lift.Name} at {s.DistanceMeters:0} m: not above the checked line");
                    if (s.DistanceMeters < first * 0.9 || s.DistanceMeters > last + (length - last) * 0.1)
                        Assert.GreaterOrEqual(drawn - s.GroundMeters, LiftDisplayLine.LowestRopeMeters - 0.05, $"{lift.Name} at {s.DistanceMeters:0} m: seats clear the snow");
                    if (s.DistanceMeters >= first && s.DistanceMeters <= last)
                        Assert.AreEqual(plan.LineAt(s.DistanceMeters), drawn, 1e-9, lift.Name + ": the checked line between towers");
                }

                for (double d = 0.5; d < length; d += 0.5)
                    Assert.Less(Math.Abs(line.ElevationAt(d) - line.ElevationAt(d - 0.5)), 0.6, $"{lift.Name} at {d:0.0} m: no jump");
            }
        }

        [Test]
        public void BuiltLifts_StandAsModels_WithoutPreviewLines()
        {
            _demo.Lifts.UpdateBuiltVisuals();
            for (int i = 0; i < _demo.Lifts.Lifts.Count; i++)
            {
                var lift = _demo.Lifts.Lifts.Lifts[i];
                var view = _demo.Lifts.BuiltView(i);
                Assert.IsNotNull(view.Model, lift.Name);
                Assert.IsEmpty(view.Root.GetComponentsInChildren<LineRenderer>(true), lift.Name + ": no preview lines");
                Assert.IsEmpty(view.Root.GetComponentsInChildren<Collider>(true), lift.Name + ": nothing to hit");
                Assert.AreEqual(lift.Report.Towers.Towers.Count, view.Model.TowerCount, lift.Name + ": every tower stands");
                Assert.AreEqual(lift.Preset.Detachable ? 0 : 2, view.Model.WheelCount, lift.Name + ": open stations show their bullwheels");
                foreach (var filter in view.Root.GetComponentsInChildren<MeshFilter>())
                    Assert.Greater(filter.sharedMesh.vertexCount, 0, lift.Name + ": " + filter.name);
            }
        }

        [Test]
        public void Chairs_HangFromTheDrawnRope()
        {
            _demo.Lifts.UpdateBuiltVisuals();
            var frame = _demo.View.HeightField.Frame;
            var lift = _demo.Lifts.Lifts.Lifts[0];
            var view = _demo.Lifts.BuiltView(0);
            double most = 0.0;
            for (int i = 0; i < lift.Chairs.Count; i++)
            {
                var pose = lift.Chairs.PoseAtTravel(i, lift.Operation.TravelMeters);
                double drop = view.Model.Line.DropAt(pose.Point);
                most = Math.Max(most, drop);
                var at = frame.MapToWorld(pose.Point, pose.GripElevationMeters - drop);
                Assert.AreEqual((float)at.Y, view.Chair(i).transform.position.y, 0.01f, "chair " + i);
            }

            Assert.Greater(most, 3.0, "the rope comes down at the stations");
        }

        [Test]
        public void Stations_StandOnPackedSnow_AndRunsAreThePaintedSnowItself()
        {
            _demo.Lifts.UpdateBuiltVisuals();
            var view = _demo.View;
            foreach (var lift in _demo.Lifts.Lifts.Lifts)
            {
                CollectionAssert.Contains(view.Groomed.Names, BuiltLift.ClearingName(lift.Id) + " lower station");
                CollectionAssert.Contains(view.Groomed.Names, BuiltLift.ClearingName(lift.Id) + " upper station");
            }

            view.Groomed.Refresh();
            foreach (var trail in _demo.Trails.Network.Trails)
            {
                var middle = trail.Centerline[trail.Centerline.Count / 2];
                Assert.Greater(view.Groomed.Map.InsideAt(middle), trail.WidthMeters / 2 - 1.5, trail.Name + ": groomed to its width");
            }
        }

        [Test]
        public void Rocks_KeepOffRunsLiftsAndTrees_AndAreReproducible()
        {
            var forest = _demo.View.GetComponent<ChairliftCo.Runtime.Vegetation.ForestView>();
            var rocks = forest.Rocks.Rocks;
            TestContext.WriteLine(rocks.Count + " rocks");
            Assert.Greater(rocks.Count, 20);
            foreach (var rock in rocks)
                foreach (var zone in forest.Exclusions.Zones)
                    Assert.Greater(zone.DistanceTo(rock.Position), rock.RadiusMeters, $"rock at {rock.Position} in {zone.Name}");

            var again = RockOutcrops.Generate(_demo.View.Query, _demo.View.Seed, forest.Exclusions, forest.Trees);
            CollectionAssert.AreEqual(again.Select(r => r.Position).ToArray(), rocks.Select(r => r.Position).ToArray(), "same places from the same seed");
        }
    }
}
