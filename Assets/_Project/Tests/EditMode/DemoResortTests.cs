using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The demo map and resort: the hand-modeled mountain matches its reference numbers, and the planned lifts and
    /// trails all build with the real tools, rate as planned and join up into one network.
    /// </summary>
    public class DemoResortTests
    {
        GameObject _terrainObject, _cameraObject;
        TerrainView _view;
        ForestView _forest;
        Material _treeMaterial;
        TrailDrawingTool _trails;
        LiftPlacementTool _lifts;
        DemoResortBuilder _builder;
        Funds _funds;

        [Test]
        public void DemoMountain_HasTheReferenceElevations_AndIsReproducible()
        {
            var a = DemoMountain.Generate();
            var b = DemoMountain.Generate();
            Assert.IsTrue(a.IsDemo);
            Assert.AreEqual(DemoMountain.Version, a.GeneratorVersion);
            Assert.AreEqual(DemoMountain.Seed, a.Seed);
            Assert.AreEqual(2000.0, a.Field.Frame.SizeMeters);
            Assert.AreEqual(4.0, a.Field.Frame.SampleSpacingMeters);

            // Summit 2,066 ft and base 1,050 ft: about 1,000 ft of vertical.
            Assert.AreEqual(DemoMountain.SummitElevationMeters, a.PeakElevationMeters, 0.01);
            Assert.AreEqual(DemoMountain.BaseElevationMeters, a.BaseSite.PadElevationMeters, 0.01);
            Assert.AreEqual(309.7, a.PeakElevationMeters - a.BaseSite.PadElevationMeters, 0.05);

            // The summit stands up the mountain west of the base, the starter station east of the lodge.
            Assert.Less(a.Summit.East, a.BaseSite.Lodge.MinEast);
            Assert.Greater(a.Summit.North, 1500.0);
            Assert.AreEqual(DemoMountain.StarterStationEastMeters, a.BaseSite.LowerStation.Center.East, 1e-9);
            Assert.Greater(a.BaseSite.LowerStation.MinEast, a.BaseSite.Lodge.MaxEast);

            for (int i = 0; i < a.Field.SampleCount; i++)
                if (a.Field.GetAtIndex(i) != b.Field.GetAtIndex(i)) Assert.Fail("sample " + i + " differs between two generations");

            // An intermediate hill: mostly blue ground above the base, a black headwall, almost nothing double black.
            var slopes = SlopeOverlayMap.Compute(new TerrainQuery(a.Field), 8.0);
            int above = 0, gentle = 0, moderate = 0, steep = 0, extreme = 0;
            int n = a.Field.Frame.SamplesPerSide;
            for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                if (r * a.Field.Frame.SampleSpacingMeters <= DemoMountain.BaseNorthMeters) continue;
                above++;
                switch (slopes.BandAt(new GridCoord(c, r)))
                {
                    case SlopeBand.Gentle: gentle++; break;
                    case SlopeBand.Moderate: moderate++; break;
                    case SlopeBand.Steep: steep++; break;
                    default: extreme++; break;
                }
            }

            Debug.Log($"[Demo mountain] above the base: gentle {100.0 * gentle / above:0}% · moderate {100.0 * moderate / above:0}% · steep {100.0 * steep / above:0}% · extreme {100.0 * extreme / above:0.0}%");
            Assert.Greater(moderate, gentle);
            Assert.Greater(steep, above / 20);
            Assert.Less(extreme, above / 100);
        }

        [Test]
        public void DefaultView_StillShowsTheSeededMountain()
        {
            var go = new GameObject("Terrain (default)");
            try
            {
                var view = go.AddComponent<TerrainView>();
                Assert.AreEqual(TerrainPreset.Seeded, view.Preset);
                var mountain = view.Generate();
                Assert.IsFalse(mountain.IsDemo);
                Assert.AreEqual(MountainGenerator.Version, mountain.GeneratorVersion);
                Assert.AreEqual(MountainSettings.DefaultSeed, view.Seed);
                Assert.AreSame(MapFrame.Default, mountain.Field.Frame);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        void SetUpScene()
        {
            _terrainObject = new GameObject("Terrain (demo resort)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _view.Preset = TerrainPreset.DemoResort;
            _treeMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            _forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _treeMaterial;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _view;
            _view.Generate();

            _cameraObject = new GameObject("Camera (demo resort)");
            var camera = _cameraObject.AddComponent<Camera>();
            _funds = new Funds();
            _trails = _terrainObject.AddComponent<TrailDrawingTool>();
            _trails.Terrain = _view;
            _trails.ViewCamera = camera;
            _trails.Funds = _funds;
            _lifts = _terrainObject.AddComponent<LiftPlacementTool>();
            _lifts.Terrain = _view;
            _lifts.ViewCamera = camera;
            _lifts.TrailTool = _trails;
            _lifts.Funds = _funds;
            _builder = _terrainObject.AddComponent<DemoResortBuilder>();
            _builder.Terrain = _view;
            _builder.LiftTool = _lifts;
            _builder.TrailTool = _trails;
            _builder.BuildOnStart = false;
        }

        [TearDown]
        public void TearDown()
        {
            if (_terrainObject == null) return;
            _lifts.DestroyVisuals();
            _trails.DestroyVisuals();
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
            Object.DestroyImmediate(_treeMaterial);
            _terrainObject = null;
        }

        [Test]
        public void DemoResort_BuildsEveryLiftAndTrail_AsPlanned_AndJoinsUp()
        {
            SetUpScene();
            var report = _builder.Build();
            Debug.Log("[Demo resort]\n" + report);
            Assert.IsTrue(report.Complete, string.Join("\n", report.Failures));
            Assert.AreEqual(Funds.DefaultStartingCash, _funds.Balance, "sandbox money: the player's balance is untouched");
            Assert.AreEqual(0, _funds.Spent);

            // The starter double stands on its reservations.
            var starter = report.Lifts["Starter Double"];
            Assert.IsTrue(starter.Report.UsesStarterLowerSite && starter.Report.UsesStarterUpperSite);
            Assert.AreEqual(5, _lifts.Lifts.Count);
            Assert.AreEqual(1, _lifts.Lifts.Lifts.Count(l => l.Preset == LiftPreset.Gondola), "base to summit by gondola (D73)");

            // Ratings and ends as planned.
            var byId = report.Lifts.ToDictionary(p => p.Value.Id, p => p.Key);
            var trailNames = report.Trails.ToDictionary(p => p.Value.Id, p => p.Key);
            foreach (var plan in DemoResortPlan.Trails)
            {
                var trail = report.Trails[plan.Name];
                Assert.AreEqual(plan.Level, trail.Difficulty.Level, plan.Name + " rating: " + trail.Difficulty);
                AssertEnd(plan.Name + " start", plan.Start, trail.Start, byId, trailNames, start: true);
                AssertEnd(plan.Name + " end", plan.End, trail.End, byId, trailNames, start: false);
                Assert.AreEqual(plan.IsConnector, trail.IsConnector, plan.Name + " is a connector");
            }

            // A small New England area: green and blue the most common runs, blacks few and short (by the largest share of their length, D122); the connectors are green.
            Assert.AreEqual(3, DemoResortPlan.Trails.Count(t => t.IsConnector));
            Assert.IsTrue(DemoResortPlan.Trails.Where(t => t.IsConnector).All(t => t.Level == DifficultyLevel.Green), "connectors are easy");
            var levels = DemoResortPlan.Trails.Where(t => !t.IsConnector).GroupBy(t => t.Level).ToDictionary(g => g.Key, g => g.Count());
            Assert.Greater(levels[DifficultyLevel.Green], levels[DifficultyLevel.Blue]);
            Assert.GreaterOrEqual(levels[DifficultyLevel.Blue], levels[DifficultyLevel.Black]);
            Assert.IsFalse(levels.ContainsKey(DifficultyLevel.DoubleBlack));
            double total = report.Trails.Values.Sum(t => t.Profile.HorizontalLengthMeters);
            double black = report.Trails.Values.Where(t => t.Difficulty.Level == DifficultyLevel.Black).Sum(t => t.Profile.HorizontalLengthMeters);
            Assert.Less(black / total, 0.25, "blacks are short shortcuts");
            Debug.Log($"[Demo resort] {total:0} m of trails, {100 * black / total:0}% of it black");

            // One network: from every lift top a guest can ski to a lift bottom, and every trail can be reached
            // from a lift top and leads to a lift bottom.
            var all = _trails.Network.Trails;
            foreach (var trail in all)
            {
                Assert.IsTrue(LeadsToLift(trail, all, new HashSet<int>()), trailNames[trail.Id] + " never reaches a lift bottom");
                Assert.IsTrue(ReachedFromLift(trail, all, new HashSet<int>()), trailNames[trail.Id] + " cannot be reached from a lift top");
            }

            foreach (var lift in _lifts.Lifts.Lifts)
                Assert.IsTrue(all.Any(t => t.Start.Kind == TrailEndKind.Lift && t.Start.IsUpperStation && t.Start.LiftId == lift.Id), byId[lift.Id] + " has a run from its top");
        }

        static void AssertEnd(string what, DemoEnd planned, TrailEnd built, Dictionary<int, string> lifts, Dictionary<int, string> trails, bool start)
        {
            if (planned.IsTrail)
            {
                Assert.AreEqual(TrailEndKind.Trail, built.Kind, what + " joins a trail");
                Assert.AreEqual(planned.Name, trails[built.TrailId], what);
            }
            else
            {
                Assert.AreEqual(TrailEndKind.Lift, built.Kind, what + " is at a lift");
                Assert.AreEqual(planned.Name, lifts[built.LiftId], what);
                Assert.AreEqual(start && !planned.AtBottom, built.IsUpperStation, what + (start && !planned.AtBottom ? " is at the top station" : " is at the bottom station"));
            }
        }

        static bool LeadsToLift(BuiltTrail trail, IReadOnlyList<BuiltTrail> all, HashSet<int> seen)
        {
            if (!seen.Add(trail.Id)) return false;
            if (trail.End.Kind == TrailEndKind.Lift) return true;
            if (trail.End.Kind == TrailEndKind.Trail)
            {
                var next = all.First(t => t.Id == trail.End.TrailId);
                return LeadsToLift(next, all, seen);
            }

            return false;
        }

        static bool ReachedFromLift(BuiltTrail trail, IReadOnlyList<BuiltTrail> all, HashSet<int> seen)
        {
            if (!seen.Add(trail.Id)) return false;
            if (trail.Start.Kind == TrailEndKind.Lift) return true;
            // Reached by a trail it forks from, or by any trail that merges into it upstream.
            if (trail.Start.Kind == TrailEndKind.Trail && ReachedFromLift(all.First(t => t.Id == trail.Start.TrailId), all, seen)) return true;
            return all.Where(t => t.End.Kind == TrailEndKind.Trail && t.End.TrailId == trail.Id).Any(t => ReachedFromLift(t, all, seen));
        }
    }
}
