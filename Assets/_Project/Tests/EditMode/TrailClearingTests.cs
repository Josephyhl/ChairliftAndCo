using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using ChairliftCo.Runtime.Viewing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.6, Core: path clearings and exactly which trees they remove.</summary>
    public class ForestClearingTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static GeneratedMountain _mountain;
        static TerrainQuery _query;
        static IReadOnlyList<PlacedTree> _forest;

        static GeneratedMountain Mountain => _mountain ??= MountainGenerator.Generate(Frame, new MountainSettings());
        static TerrainQuery Query => _query ??= new TerrainQuery(Mountain.Field);

        /// <summary>The default forest with the starter sites kept free, as ForestView places it.</summary>
        static IReadOnlyList<PlacedTree> Forest => _forest ??= ForestLayout.Generate(Query, Mountain.Seed, null, StarterSites.Plan(Mountain).ToMask());

        /// <summary>A run down the forested west slope.</summary>
        internal static readonly MapPoint[] ForestRun =
        {
            new MapPoint(600, 1000), new MapPoint(640, 880), new MapPoint(600, 760), new MapPoint(650, 640),
        };

        static TrailPath PathOf(MapPoint[] points)
        {
            var path = new TrailPath();
            path.Rebuild(points, Frame);
            return path;
        }

        [Test]
        public void PathZone_DistanceIsTheNearestSegmentMinusHalfWidth()
        {
            var points = new[] { new MapPoint(100, 100), new MapPoint(200, 100), new MapPoint(200, 300) };
            var zone = ExclusionZone.Path("t", ExclusionKind.Clearing, points, 20, 0);
            Assert.IsTrue(zone.IsPath);
            Assert.AreEqual(new MapRect(90, 90, 210, 310), zone.Bounds);
            Assert.AreEqual(0.0, zone.DistanceTo(new MapPoint(150, 105)));
            Assert.AreEqual(5.0, zone.DistanceTo(new MapPoint(150, 115)), 1e-12);
            Assert.AreEqual(40.0, zone.DistanceTo(new MapPoint(250, 200)), 1e-12, "nearest is the second leg");
            Assert.AreEqual(Math.Sqrt(50 * 50 + 50 * 50) - 10, zone.DistanceTo(new MapPoint(50, 50)), 1e-12, "round end");
            Assert.AreEqual(0.0, zone.DistanceTo(new MapPoint(205, 95)), "inside the joint");

            // With a limit: exact below it, at least the limit beyond it.
            var rnd = new System.Random(7);
            for (int i = 0; i < 2000; i++)
            {
                var p = new MapPoint(rnd.NextDouble() * 400, rnd.NextDouble() * 400);
                double exact = zone.DistanceTo(p);
                double limited = zone.DistanceTo(p, 12.0);
                if (exact <= 12.0) Assert.AreEqual(exact, limited, 1e-12);
                else Assert.Greater(limited, 12.0);
            }

            Assert.Throws<ArgumentException>(() => ExclusionZone.Path("t", ExclusionKind.Clearing, new MapPoint[0], 20, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExclusionZone.Path("t", ExclusionKind.Clearing, points, 0, 0));
        }

        [Test]
        public void FindCleared_IsExactlyWhatPlacingTheForestAgainWouldRemove()
        {
            var routes = new[]
            {
                ForestRun,
                new[] { new MapPoint(1400, 1000), new MapPoint(1440, 880), new MapPoint(1400, 760), new MapPoint(1450, 640) },
                new[] { new MapPoint(800, 900), new MapPoint(840, 780), new MapPoint(800, 660), new MapPoint(850, 540) },
            };
            double clearance = new ForestSettings().ExclusionClearanceMeters;
            var cleared = new List<int>();
            var preview = new List<int>();
            foreach (var route in routes)
            foreach (double width in new[] { 8.0, 24.0, 60.0 })
            {
                var path = PathOf(route);
                var zone = ExclusionZone.Path("Trail", ExclusionKind.Clearing, path.Points, width, 0);
                ForestClearing.FindCleared(Forest, zone, clearance, cleared);
                ForestClearing.FindCleared(Forest, path.Points, width, clearance, preview);
                CollectionAssert.AreEqual(cleared, preview, "the preview finds the same trees as the zone");
                Assert.Greater(cleared.Count, 0, "the route runs through forest");

                var mask = StarterSites.Plan(Mountain).ToMask();
                mask.Add(zone);
                var replanted = ForestLayout.Generate(Query, Mountain.Seed, null, mask);
                var kept = Forest.Where((_, i) => !cleared.Contains(i)).ToList();
                Assert.AreEqual(ForestLayout.ComputeChecksum(replanted), ForestLayout.ComputeChecksum(kept),
                    $"width {width}: removing the found trees = placing the forest with the clearing");
            }
        }

        [Test]
        public void FindCleared_TakesTreesWithinTheClearance_AndNoOthers()
        {
            var path = PathOf(ForestRun);
            const double width = 24, clearance = 4;
            var cleared = new List<int>();
            ForestClearing.FindCleared(Forest, path.Points, width, clearance, cleared);
            var set = new HashSet<int>(cleared);
            var zone = ExclusionZone.Path("Trail", ExclusionKind.Clearing, path.Points, width, 0);
            for (int i = 0; i < Forest.Count; i++)
            {
                double d = zone.DistanceTo(Forest[i].Position);
                if (d <= clearance) Assert.IsTrue(set.Contains(i), $"tree {i} {d:0.00} m from the edge stays");
                else Assert.IsFalse(set.Contains(i), $"tree {i} {d:0.00} m from the edge is cut");
            }

            Assert.Throws<ArgumentException>(() => ForestClearing.FindCleared(Forest, ExclusionZone.Path("f", ExclusionKind.Clearing, path.Points, width, 10), clearance, cleared));
        }

        [Test]
        public void ExistingZones_KeepTheGoldenForest()
        {
            // The straight-corridor distance was refactored; the M2 forest must not move.
            var a = ForestLayout.Generate(Query, Mountain.Seed, null, StarterSites.Plan(Mountain).ToMask());
            Assert.AreEqual(ForestLayout.ComputeChecksum(Forest), ForestLayout.ComputeChecksum(a));
            var trail = new BuiltTrail(3, ForestRun, PathOf(ForestRun).Points, 24, ExclusionZone.Path(BuiltTrail.ClearingName(3), ExclusionKind.Clearing, ForestRun, 24, 0), 12);
            Assert.AreEqual("Trail 3", trail.Name);
            Assert.AreEqual(ForestRun.Length, trail.ControlPoints.Count);
        }
    }

    /// <summary>
    /// Step 3.6 acceptance: building a trail clears the trees its corridor covers (highlighted beforehand);
    /// cancelling or leaving the tool leaves every tree intact.
    /// </summary>
    public class TrailClearingTests
    {
        const int Width = 640, Height = 480;
        static readonly Vector2 Corner = new Vector2(20, 20);

        GameObject _terrainObject;
        GameObject _cameraObject;
        TerrainView _view;
        ForestView _forest;
        Camera _camera;
        RenderTexture _target;
        Material _treeMaterial;
        TrailDrawingTool _tool;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            _terrainObject = new GameObject("Terrain (trail clearing test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _treeMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            _forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _treeMaterial;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _view;
            _view.Generate();

            _cameraObject = new GameObject("Camera (trail clearing test)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;
            var focus = World(new MapPoint(625, 820));
            var rotation = Quaternion.Euler(80f, 0f, 0f);
            _camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * 700f, rotation);

            _tool = _terrainObject.AddComponent<TrailDrawingTool>();
            _tool.Terrain = _view;
            _tool.ViewCamera = _camera;
            _tool.Activate();
            _tool.Step(default);
        }

        [TearDown]
        public void TearDown()
        {
            _tool.DestroyVisuals();
            Object.DestroyImmediate(_tool);
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
            Object.DestroyImmediate(_treeMaterial);
            ShaderUtil.allowAsyncCompilation = _async;
        }

        Vector3 World(MapPoint p)
        {
            var w = MapFrame.Default.MapToWorld(p, _view.Query.HeightAt(p));
            return new Vector3((float)w.X, (float)w.Y, (float)w.Z);
        }

        Vector2 Screen(MapPoint p)
        {
            var s = _camera.WorldToScreenPoint(World(p));
            return new Vector2(s.x, s.y);
        }

        void Click(Vector2 p)
        {
            _tool.Step(PointerFrame.At(p));
            var press = PointerFrame.At(p);
            press.PrimaryPressed = true;
            _tool.Step(press);
            var release = PointerFrame.At(p);
            release.PrimaryReleased = true;
            _tool.Step(release);
        }

        void DrawForestRun()
        {
            foreach (var p in ForestClearingTests.ForestRun) Click(Screen(p));
            _tool.Step(PointerFrame.At(Corner));
            _tool.UpdateVisuals();
        }

        static PointerFrame Key(bool confirm = false, bool cancel = false) => new PointerFrame { Position = Corner, HasPointer = true, Confirm = confirm, Cancel = cancel };

        List<Matrix4x4[]> SnapshotDraws() => _forest.InstancedDraws.Select(d => (Matrix4x4[])d.Matrices.Clone()).ToList();

        void AssertDrawsEqual(List<Matrix4x4[]> before, string message)
        {
            Assert.AreEqual(before.Count, _forest.InstancedDraws.Count, message);
            for (int d = 0; d < before.Count; d++) CollectionAssert.AreEqual(before[d], _forest.InstancedDraws[d].Matrices, message);
        }

        [Test]
        public void Preview_HighlightsTheTreesToClear()
        {
            Assume.That(_forest.ActiveRenderMode == ForestRenderMode.Instanced, "needs GPU instancing");
            DrawForestRun();
            var preview = _tool.ClearingPreview.ToList();
            Assert.Greater(preview.Count, 50, "the run goes through forest");
            CollectionAssert.AreEqual(preview, _forest.HighlightedTrees);
            int hidden = _forest.InstancedDraws.Sum(d => d.Matrices.Count(m => m == Matrix4x4.zero));
            Assert.AreEqual(preview.Count, hidden, "highlighted trees are drawn by the highlight draws instead");
            StringAssert.Contains($"clears {preview.Count} trees", _tool.StatusLine());

            // Narrower trail, fewer trees; the highlight follows.
            for (int i = 0; i < 8; i++) _tool.Step(new PointerFrame { Position = Corner, HasPointer = true, WidthStep = -1 });
            _tool.UpdateVisuals();
            Assert.Less(_tool.ClearingPreview.Count, preview.Count);
            Assert.Greater(_tool.ClearingPreview.Count, 0);
            CollectionAssert.AreEqual(_tool.ClearingPreview, _forest.HighlightedTrees);
        }

        [Test]
        public void Cancel_AndLeaving_LeaveEveryTreeIntact()
        {
            int count = _forest.Trees.Count;
            ulong checksum = _forest.Checksum;
            var draws = SnapshotDraws();

            DrawForestRun();
            Assert.Greater(_forest.HighlightedTrees.Count, 0);
            _tool.Step(Key(cancel: true)); // discard the draft
            _tool.UpdateVisuals();
            Assert.AreEqual(count, _forest.Trees.Count);
            Assert.AreEqual(checksum, _forest.Checksum);
            Assert.AreEqual(0, _forest.HighlightedTrees.Count);
            Assert.AreEqual(0, _forest.Clearings.Count);
            AssertDrawsEqual(draws, "cancel restores every tree's drawing");

            DrawForestRun();
            _tool.Deactivate();
            Assert.AreEqual(checksum, _forest.Checksum);
            Assert.AreEqual(0, _forest.HighlightedTrees.Count);
            AssertDrawsEqual(draws, "leaving restores every tree's drawing");
            Assert.AreEqual(0, _tool.BuiltTrails.Count);
        }

        [Test]
        public void Confirm_ClearsExactlyThePreviewedTrees_AndKeepsTheTrail()
        {
            DrawForestRun();
            var preview = _tool.ClearingPreview.ToList();
            var before = _forest.Trees.ToList();
            var path = _tool.Path.Points.ToList();
            double width = _tool.Draft.WidthMeters;

            _tool.Step(Key(confirm: true));
            _tool.UpdateVisuals();

            Assert.AreEqual(1, _tool.BuiltTrails.Count);
            var trail = _tool.BuiltTrails[0];
            Assert.AreEqual(TrailNames.Suggestions[0], trail.Name, "built with the suggested name");
            Assert.AreEqual("Trail 1", trail.Clearing.Name);
            Assert.AreEqual(preview.Count, trail.TreesCleared);
            CollectionAssert.AreEqual(path, trail.Centerline);
            Assert.AreEqual(width, trail.WidthMeters);
            var expected = before.Where((_, i) => !preview.Contains(i)).ToList();
            Assert.AreEqual(ForestLayout.ComputeChecksum(expected), _forest.Checksum, "exactly the previewed trees are gone");
            Assert.AreEqual(_forest.Trees.Count, _forest.InstancedDraws.Sum(d => d.Matrices.Length));
            Assert.AreEqual(0, _forest.HighlightedTrees.Count);

            // Same forest as placing it again with the trail's clearing.
            ulong incremental = _forest.Checksum;
            _forest.Rebuild();
            Assert.AreEqual(incremental, _forest.Checksum, "a full rebuild agrees");

            // The surface stays (untinted) and the land reads as cleared; a fresh draft of the same width starts.
            Assert.AreEqual(1, _tool.BuiltTrailMeshes.Count);
            Assert.Greater(_tool.BuiltTrailMeshes[0].Mesh.vertexCount, 0);
            Assert.IsTrue(_tool.Draft.IsEmpty);
            Assert.AreEqual(width, _tool.Draft.WidthMeters);
            StringAssert.Contains(TrailNames.Suggestions[0] + " built", _tool.StatusLine());
            var pick = _view.Picker.PickAt(path[path.Count / 2], _forest.Exclusions);
            Assert.AreEqual(LandUse.Cleared, pick.Land);
            Assert.AreEqual("Trail 1", pick.ZoneName);
        }

        [Test]
        public void Confirm_IsRefused_ForTooFewPointsOrABadShape_ChangingNothing()
        {
            ulong checksum = _forest.Checksum;
            Click(Screen(ForestClearingTests.ForestRun[0]));
            _tool.Step(Key(confirm: true));
            Assert.AreEqual(0, _tool.BuiltTrails.Count);
            StringAssert.Contains("add at least two points", _tool.StatusLine());

            // A U-turn far too tight for a 60 m trail.
            _tool.Step(Key(cancel: true));
            for (int i = 0; i < 30; i++) _tool.Step(new PointerFrame { Position = Corner, HasPointer = true, WidthStep = 1 });
            foreach (var p in new[] { new MapPoint(600, 1000), new MapPoint(600, 800), new MapPoint(630, 800), new MapPoint(630, 1000) }) Click(Screen(p));
            _tool.Step(PointerFrame.At(Corner));
            Assert.IsTrue(_tool.Corridor.SelfIntersects);
            _tool.Step(Key(confirm: true));
            Assert.AreEqual(0, _tool.BuiltTrails.Count);
            Assert.AreEqual(4, _tool.Draft.Count, "the draft is kept to fix");
            StringAssert.Contains("can't build: fix the shape first", _tool.StatusLine());
            Assert.AreEqual(checksum, _forest.Checksum);
        }

        [Test]
        public void Profile_IsShownWhileDrawing_AndFrozenOnTheBuiltTrail()
        {
            DrawForestRun();
            var metrics = _tool.Metrics;
            Assert.IsTrue(metrics.IsValid);
            Assert.AreEqual(_tool.Path.LengthMeters, metrics.HorizontalLengthMeters, 1e-9);
            Assert.Greater(metrics.VerticalDropMeters, 50.0, "the run goes downhill");
            string line = _tool.MetricsLine();
            StringAssert.StartsWith("Profile   drop ", line);
            StringAssert.Contains("steepest", line);
            double steepest = metrics.SteepestSustainedDegrees, drop = metrics.VerticalDropMeters;

            _tool.Step(Key(confirm: true));
            var profile = _tool.BuiltTrails[0].Profile;
            Assert.AreEqual(steepest, profile.SteepestSustainedDegrees);
            Assert.AreEqual(drop, profile.VerticalDropMeters);
            StringAssert.Contains("drop", _tool.StatusLine());
            Assert.AreEqual("", _tool.MetricsLine(), "no profile for the fresh, empty draft");
        }

        [Test]
        public void DrawnUphill_IsMarkedAmber_AndSaysSo()
        {
            for (int i = ForestClearingTests.ForestRun.Length - 1; i >= 0; i--) Click(Screen(ForestClearingTests.ForestRun[i]));
            _tool.Step(PointerFrame.At(Corner));
            _tool.UpdateVisuals();
            Assert.IsTrue(_tool.Metrics.HasSustainedUphill);
            StringAssert.Contains("ends higher than it starts", _tool.MetricsLine());
            Assert.Greater(_tool.View.ActiveUphillLines, 0);
            Assert.IsTrue(_tool.View.UphillLine(0).gameObject.activeSelf);
            Assert.Greater(_tool.View.UphillLine(0).positionCount, 1);

            _tool.Step(Key(cancel: true));
            DrawForestRun();
            Assert.AreEqual(_tool.Metrics.UphillStretchCount, _tool.View.ActiveUphillLines, "amber only where it climbs");
        }

        [Test]
        public void Difficulty_IsShownBySignAndColor_AndKeptOnTheBuiltTrail()
        {
            DrawForestRun();
            var rating = _tool.Rating.Value;
            var meters = _tool.Metrics.Pitches.GroupBy(p => TrailDifficulty.LevelForPitch(p.Degrees, _tool.DifficultySettings)).ToDictionary(g => g.Key, g => g.Sum(p => p.LengthMeters));
            Assert.AreEqual(meters.OrderByDescending(m => m.Value).First().Key, rating.Level, "the largest share decides (D122)");
            Assert.AreEqual(meters[rating.Level] / _tool.Metrics.HorizontalLengthMeters, rating.Share, 1e-6);
            Assert.AreEqual(DifficultyFactor.Pitch, rating.Factor);
            string line = _tool.DifficultyLine();
            StringAssert.StartsWith("Difficulty " + rating.Symbol + " " + rating.Name + " — ", line);
            StringAssert.Contains("% of it " + TrailDifficulty.ShortName(rating.Level) + " (", line);
            Assert.IsNotNull(_tool.View.Sign);
            Assert.IsTrue(_tool.View.Sign.activeSelf);
            Assert.AreEqual(rating.Level, _tool.View.ShownLevel);
            Assert.IsEmpty(_tool.View.Sign.GetComponentsInChildren<Collider>(true));
            // The sign stands beside the top of the trail, on the ground.
            var top = World(ForestClearingTests.ForestRun[0]);
            var sign = _tool.View.Sign.transform.position;
            float beside = Vector2.Distance(new Vector2(sign.x, sign.z), new Vector2(top.x, top.z));
            Assert.That(beside, Is.InRange((float)_tool.Draft.WidthMeters / 2f, (float)_tool.Draft.WidthMeters / 2f + TrailSigns.EdgeOffsetMeters + 1f));
            var signMap = MapFrame.Default.WorldToMap(new WorldPosition(sign.x, 0, sign.z));
            Assert.AreEqual(_view.Query.HeightAt(signMap), sign.y, 0.01);

            _tool.Step(Key(confirm: true));
            var trail = _tool.BuiltTrails[0];
            Assert.AreEqual(rating.Level, trail.Difficulty.Level);
            Assert.AreEqual(1, _tool.BuiltTrailSigns.Count);
            Assert.IsNotNull(_tool.BuiltTrailSigns[0].GetComponent<MeshFilter>().sharedMesh);
            StringAssert.Contains(rating.Symbol + " " + rating.Name, _tool.StatusLine());
        }

        [Test]
        public void Difficulty_NarrowingCanDecideIt()
        {
            DrawForestRun(); // black by its largest share
            Assert.AreEqual(DifficultyLevel.Black, _tool.Rating.Value.Level);
            for (int i = 0; i < 10; i++) _tool.Step(new PointerFrame { Position = Corner, HasPointer = true, WidthStep = -1 });
            _tool.UpdateVisuals();
            var rating = _tool.Rating.Value;
            Assert.AreEqual(TrailDraft.MinWidthMeters, _tool.Draft.WidthMeters);
            Assert.AreEqual(DifficultyLevel.DoubleBlack, rating.Level);
            Assert.AreEqual(DifficultyFactor.NarrowCorridor, rating.Factor);
            StringAssert.Contains("% of it black (20–30°), raised to double black: only 8 m wide (under 12 m)", _tool.DifficultyLine());
            Assert.AreEqual(DifficultyLevel.DoubleBlack, _tool.View.ShownLevel);
        }

        [Test]
        public void TerrainRebuild_DiscardsBuiltTrailsAndTheirClearings()
        {
            DrawForestRun();
            _tool.Step(Key(confirm: true));
            Assert.AreEqual(1, _forest.Clearings.Count);

            _view.Generate();
            _tool.Step(PointerFrame.At(Corner));
            Assert.AreEqual(0, _tool.BuiltTrails.Count);
            Assert.AreEqual(0, _tool.BuiltTrailMeshes.Count);
            Assert.AreEqual(0, _forest.Clearings.Count, "the forest grows back with the old terrain's trails gone");
            Assert.IsNull(_terrainObject.transform.Find("Built trails"));
        }
    }
}
