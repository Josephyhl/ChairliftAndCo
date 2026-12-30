using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// M3 gate: "Draw three distinct runs and inspect their metrics after changing camera angle." Draws a
    /// green, a blue and a black run on the default seed by clicking the screen through the trail tool,
    /// builds them, then for nine camera poses (three headings × three pitches and distances) selects each
    /// run by clicking it with the picking mode and checks that the panel shows that run with exactly the
    /// same metrics, which also match the run recomputed from its centerline. Finally the same runs are drawn
    /// again from a different camera angle and give the same metrics.
    /// </summary>
    public class M3GateTests
    {
        const int Width = 1600, Height = 900;

        /// <summary>Three runs found on the default seed: green, blue, black by the largest share of their length (D122; 5°, 14° and 22° on average).</summary>
        static readonly MapPoint[][] Runs =
        {
            new[] { new MapPoint(1270, 560), new MapPoint(1396, 461) },
            new[] { new MapPoint(1261, 659), new MapPoint(1364, 536) },
            new[] { new MapPoint(887, 868), new MapPoint(887, 708) },
        };

        static readonly DifficultyLevel[] Levels = { DifficultyLevel.Green, DifficultyLevel.Blue, DifficultyLevel.Black };
        static readonly string[] Names = { "Meadow", "Fox Run", "Black Bear" };

        /// <summary>Inspection poses: (yaw, pitch, distance).</summary>
        static readonly (float yaw, float pitch, float distance)[] Poses =
        {
            (0f, 80f, 450f), (0f, 55f, 900f), (0f, 35f, 1600f),
            (120f, 80f, 450f), (120f, 55f, 900f), (120f, 35f, 1600f),
            (240f, 80f, 450f), (240f, 55f, 900f), (240f, 35f, 1600f),
        };

        GameObject _terrainObject, _cameraObject;
        TerrainView _view;
        ForestView _forest;
        Camera _camera;
        RenderTexture _target;
        Material _treeMaterial;
        TrailDrawingTool _tool;
        TerrainPickingMode _picking;
        TerrainInspectionPanel _panel;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            _terrainObject = new GameObject("Terrain (M3 gate)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _treeMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            _forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _treeMaterial;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _view;
            _view.Generate();

            _cameraObject = new GameObject("Camera (M3 gate)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;

            _tool = _terrainObject.AddComponent<TrailDrawingTool>();
            _tool.Terrain = _view;
            _tool.ViewCamera = _camera;
            _tool.Funds = new Funds();
            _picking = _terrainObject.AddComponent<TerrainPickingMode>();
            _picking.Terrain = _view;
            _picking.ViewCamera = _camera;
            _picking.ShowMarkers = false;
            _panel = _terrainObject.AddComponent<TerrainInspectionPanel>();
            _panel.Terrain = _view;
            _panel.ViewCamera = _camera;
            _panel.Picking = _picking;
            _panel.TrailTool = _tool;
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

        void Pose(MapPoint focus, float yaw, float pitch, float distance)
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            _camera.transform.SetPositionAndRotation(World(focus) - rotation * Vector3.forward * distance, rotation);
            _picking.Invalidate();
        }

        static PointerFrame[] ClickFrames(Vector2 at)
        {
            var press = PointerFrame.At(at);
            press.PrimaryPressed = true;
            var release = PointerFrame.At(at);
            release.PrimaryReleased = true;
            return new[] { PointerFrame.At(at), press, release };
        }

        static MapPoint Mid(MapPoint[] run) => new MapPoint((run[0].East + run[1].East) / 2, (run[0].North + run[1].North) / 2);

        /// <summary>Draws a run by clicking its points from a camera pose and builds it.</summary>
        BuiltTrail DrawAndBuild(MapPoint[] run, string name, float yaw, float pitch, float distance)
        {
            Pose(Mid(run), yaw, pitch, distance);
            _tool.Activate();
            _tool.Step(default);
            foreach (var p in run)
                foreach (var f in ClickFrames(Screen(p))) _tool.Step(f);
            _tool.Step(PointerFrame.At(new Vector2(20, 20)));
            _tool.DraftName = name;
            var trail = _tool.TryConfirm();
            Assert.IsNotNull(trail, name + ": " + _tool.LastConfirmMessage);
            _tool.Deactivate();
            return trail;
        }

        [Test]
        public void ThreeRuns_KeepTheirMetrics_WhenInspectedFromAnyCameraAngle()
        {
            var built = new List<BuiltTrail>();
            var reference = new List<List<string>>();
            for (int r = 0; r < Runs.Length; r++)
            {
                var trail = DrawAndBuild(Runs[r], Names[r], 0f, 80f, 450f);
                Assert.AreEqual(Levels[r], trail.Difficulty.Level, Names[r]);
                built.Add(trail);
                reference.Add(TerrainInspectionPanel.DescribeTrail(trail, _tool.Network));
                TestContext.WriteLine(string.Join("\n", reference[r]));

                // The stored metrics are the run's own: recomputing from its centerline gives the same numbers.
                var path = new TrailPath();
                path.Rebuild(trail.ControlPoints, MapFrame.Default);
                CollectionAssert.AreEqual(trail.Centerline, path.Points, "centerline is the smoothed control points");
                var metrics = new TrailMetrics();
                metrics.Compute(path, _view.Query);
                Assert.AreEqual(TrailDrawingTool.DescribeProfile(metrics.ToProfile()), reference[r][1]);
            }

            Assert.AreEqual(3, built.Select(t => t.Difficulty.Level).Distinct().Count(), "three distinct runs");
            Assert.AreEqual(3, built.Select(t => t.Name).Distinct().Count());

            int inspected = 0;
            foreach (var (yaw, pitch, distance) in Poses)
            {
                for (int r = 0; r < built.Count; r++)
                {
                    var target = built[r].Centerline[built[r].Centerline.Count / 2];
                    Pose(target, yaw, pitch, distance);
                    var at = Screen(target);
                    Assert.IsTrue(_camera.pixelRect.Contains(at), $"{Names[r]} on screen at {yaw}°/{pitch}°");
                    foreach (var f in ClickFrames(at)) _picking.Step(f);
                    Assert.IsTrue(_picking.HasSelection, $"{Names[r]} selected at {yaw}°/{pitch}°/{distance} m");
                    var picked = _picking.Selection.Point;
                    double off = System.Math.Sqrt((picked.East - target.East) * (picked.East - target.East) + (picked.North - target.North) * (picked.North - target.North));
                    Assert.Less(off, 2.0, $"the click lands on the run at {yaw}°/{pitch}°/{distance} m");
                    var selected = _panel.SelectedTrail;
                    Assert.AreSame(built[r], selected, $"{Names[r]} is the selected trail at {yaw}°/{pitch}°/{distance} m");
                    CollectionAssert.AreEqual(reference[r], TerrainInspectionPanel.DescribeTrail(selected, _tool.Network),
                        $"{Names[r]} shows the same metrics at {yaw}°/{pitch}°/{distance} m");
                    inspected++;
                }
            }

            Assert.AreEqual(Poses.Length * Runs.Length, inspected);
            TestContext.WriteLine($"inspected {inspected} times from {Poses.Length} camera poses");
        }

        [Test]
        public void SameRuns_DrawnFromAnotherCameraAngle_GiveTheSameMetrics()
        {
            var first = new List<BuiltTrail>();
            for (int r = 0; r < Runs.Length; r++) first.Add(DrawAndBuild(Runs[r], Names[r], 0f, 80f, 450f));
            foreach (var t in first.AsEnumerable().Reverse()) Assert.IsNull(_tool.RemoveTrail(t.Id));

            for (int r = 0; r < Runs.Length; r++)
            {
                var again = DrawAndBuild(Runs[r], Names[r] + " II", 135f, 40f, 700f);
                var a = first[r].Profile;
                var b = again.Profile;
                for (int k = 0; k < 2; k++)
                {
                    var pa = first[r].ControlPoints[k];
                    var pb = again.ControlPoints[k];
                    Assert.Less(System.Math.Abs(pa.East - pb.East) + System.Math.Abs(pa.North - pb.North), 0.5, "the same map point under the pointer from either angle");
                }

                TestContext.WriteLine($"{Names[r]}: drop {a.VerticalDropMeters:0.00}/{b.VerticalDropMeters:0.00} m, average {a.AverageAngleDegrees:0.00}/{b.AverageAngleDegrees:0.00}°, steepest {a.SteepestSustainedDegrees:0.00}/{b.SteepestSustainedDegrees:0.00}°, surface {a.SurfaceLengthMeters:0.00}/{b.SurfaceLengthMeters:0.00} m");
                Assert.AreEqual(a.VerticalDropMeters, b.VerticalDropMeters, 0.5);
                Assert.AreEqual(a.SurfaceLengthMeters, b.SurfaceLengthMeters, 0.5);
                Assert.AreEqual(a.AverageAngleDegrees, b.AverageAngleDegrees, 0.3);
                Assert.AreEqual(a.SteepestSustainedDegrees, b.SteepestSustainedDegrees, 0.3);
                Assert.AreEqual(first[r].Difficulty.Level, again.Difficulty.Level);
            }
        }
    }
}
