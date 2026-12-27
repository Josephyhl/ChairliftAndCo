using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// M4 gate: "Construct a working loop from base to summit and back via a marked run." On the default seed,
    /// as a player would with pointer frames: build the starter double on its reservations with the lift
    /// tool, draw and build a run from its top station back down to its bottom station with the trail tool,
    /// and check that the two make a loop whose lift is running and carrying riders to the top.
    /// </summary>
    public class M4GateTests
    {
        const int Width = 1600, Height = 900;
        static readonly Vector2 Corner = new Vector2(20, 20);

        GameObject _terrainObject, _cameraObject, _clockObject;
        TerrainView _view;
        ForestView _forest;
        Camera _camera;
        RenderTexture _target;
        Material _treeMaterial;
        TrailDrawingTool _trails;
        LiftPlacementTool _lifts;
        TerrainPickingMode _picking;
        TerrainInspectionPanel _panel;
        SimulationClockDriver _clock;
        Funds _funds;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            _terrainObject = new GameObject("Terrain (M4 gate)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _treeMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            _forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _treeMaterial;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _view;
            _view.Generate();

            _cameraObject = new GameObject("Camera (M4 gate)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;
            _clockObject = new GameObject("Clock (M4 gate)");
            _clock = _clockObject.AddComponent<SimulationClockDriver>();

            // Sandbox cash: the starter double alone costs about the whole $50,000 start (its quote is logged).
            _funds = new Funds(Funds.DefaultStartingCash, unlimited: true);
            _picking = _terrainObject.AddComponent<TerrainPickingMode>();
            _picking.Terrain = _view;
            _picking.ViewCamera = _camera;
            _picking.ShowMarkers = false;
            _trails = _terrainObject.AddComponent<TrailDrawingTool>();
            _trails.Terrain = _view;
            _trails.ViewCamera = _camera;
            _trails.Picking = _picking;
            _trails.Funds = _funds;
            _lifts = _terrainObject.AddComponent<LiftPlacementTool>();
            _lifts.Terrain = _view;
            _lifts.ViewCamera = _camera;
            _lifts.Picking = _picking;
            _lifts.TrailTool = _trails;
            _lifts.Funds = _funds;
            _lifts.Clock = _clock;
            _panel = _terrainObject.AddComponent<TerrainInspectionPanel>();
            _panel.Terrain = _view;
            _panel.Picking = _picking;
            _panel.TrailTool = _trails;
            _panel.LiftTool = _lifts;
        }

        [TearDown]
        public void TearDown()
        {
            _lifts.Clock = null;
            _lifts.DestroyVisuals();
            _trails.DestroyVisuals();
            Object.DestroyImmediate(_lifts);
            Object.DestroyImmediate(_trails);
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_clockObject);
            Object.DestroyImmediate(_terrainObject);
            Object.DestroyImmediate(_treeMaterial);
            ShaderUtil.allowAsyncCompilation = _async;
        }

        static MapPoint Mid(MapPoint a, MapPoint b) => new MapPoint((a.East + b.East) / 2, (a.North + b.North) / 2);

        static MapPoint Offset(MapPoint p, double alongE, double alongN, double along, double across) =>
            // Right of the lift direction (e, n) is (n, −e).
            new MapPoint(p.East + alongE * along + alongN * across, p.North + alongN * along - alongE * across);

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

        BuiltLift BuildStarterDouble()
        {
            var starter = _forest.StarterSites;
            Pose(Mid(starter.LiftBottom, starter.LiftTop), 0f, 80f, 1100f);
            _lifts.Activate();
            _lifts.Step(default);
            _lifts.Preset = LiftPreset.Double;
            foreach (var f in ClickFrames(Screen(starter.LiftBottom))) _lifts.Step(f);
            foreach (var f in ClickFrames(Screen(starter.LiftTop))) _lifts.Step(f);
            _lifts.UpdateVisuals();
            var report = _lifts.Report;
            Assert.IsFalse(report.HasErrors, string.Join("; ", report.Issues));
            Assert.IsTrue(report.UsesStarterLowerSite && report.UsesStarterUpperSite, "on the starter reservations");
            var quote = _lifts.Quote.Value;
            TestContext.WriteLine(_lifts.QuoteLine());
            _lifts.Step(new PointerFrame { Position = Corner, HasPointer = true, Confirm = true });
            _lifts.UpdateVisuals();
            Assert.AreEqual(1, _lifts.Lifts.Count, _lifts.StatusLine());
            _lifts.Deactivate();
            return _lifts.Lifts.Lifts[0];
        }

        /// <summary>The run back down: from beside the top terminal, east of the lift line, to beside the bottom terminal.</summary>
        MapPoint[] RunBack(BuiltLift lift)
        {
            var top = lift.Upper.Center;
            var bottom = lift.Lower.Center;
            double de = top.East - bottom.East, dn = top.North - bottom.North, len = System.Math.Sqrt(de * de + dn * dn);
            de /= len;
            dn /= len;
            double side = lift.Upper.WidthMeters / 2 + 6;
            return new[]
            {
                Offset(top, de, dn, -lift.Upper.LengthMeters / 2, side),
                Offset(top, de, dn, -0.20 * len, 70),
                Offset(top, de, dn, -0.50 * len, 90),
                Offset(top, de, dn, -0.80 * len, 70),
                Offset(bottom, de, dn, lift.Lower.LengthMeters / 2, lift.Lower.WidthMeters / 2 + 6),
            };
        }

        BuiltTrail DrawAndBuild(MapPoint[] run, string name)
        {
            Pose(Mid(run[0], run[run.Length - 1]), 0f, 80f, 1100f);
            _trails.Activate();
            _trails.Step(default);
            foreach (var p in run)
                foreach (var f in ClickFrames(Screen(p))) _trails.Step(f);
            _trails.Step(PointerFrame.At(Corner));
            _trails.DraftName = name;
            TestContext.WriteLine(_trails.EndsLine());
            var start = _trails.DraftStart.Value;
            var finish = _trails.DraftFinish.Value;
            Assert.AreEqual(TrailEndKind.Lift, start.Kind, "starts at the lift: " + _trails.EndsLine());
            Assert.AreEqual(TrailEndKind.Lift, finish.Kind, "ends at the lift: " + _trails.EndsLine());
            var trail = _trails.TryConfirm();
            Assert.IsNotNull(trail, name + ": " + _trails.LastConfirmMessage);
            _trails.Deactivate();
            return trail;
        }

        [Test]
        public void StarterDouble_AndAMarkedRunBack_MakeAWorkingLoop()
        {
            var lift = BuildStarterDouble();
            Assert.AreEqual("Lift 1", lift.Name);
            Assert.AreEqual(LiftPreset.Double, lift.Preset);
            StringAssert.StartsWith("Loop      none yet: draw a run from the Lift 1 top station", LiftLoops.Describe(lift, _trails.Network));
            Assert.IsNull(LiftLoops.Find(lift, _trails.Network));

            var run = DrawAndBuild(RunBack(lift), "Homeward");
            var panelLines = TerrainInspectionPanel.DescribeTrail(run, _trails.Network, _lifts.Lifts);
            TestContext.WriteLine(string.Join("\n", panelLines));
            StringAssert.Contains("closed until skiers arrive · on Lift 1's loop", panelLines[0]);
            Assert.AreEqual("Ends      starts at the Lift 1 top station · ends at the Lift 1 bottom station", panelLines[3]);
            Assert.AreEqual(TrailEndKind.Lift, run.Start.Kind);
            Assert.AreEqual(lift.Id, run.Start.LiftId);
            Assert.IsTrue(run.Start.IsUpperStation, "starts where riders unload");
            Assert.AreEqual("Lift 1 top station", run.Start.StationName);
            Assert.AreEqual(TrailEndKind.Lift, run.End.Kind);
            Assert.AreEqual(lift.Id, run.End.LiftId);
            Assert.IsFalse(run.End.IsUpperStation, "ends where riders board");
            Assert.AreEqual("Lift 1 bottom station", run.End.StationName);
            Assert.Greater(run.Profile.VerticalDropMeters, 0.9 * (lift.Report.Alignment.Value.RiseMeters - 20), "skis down about what the lift climbs");

            // It is a marked run: named, rated and signed.
            Assert.AreEqual("Homeward", run.Name);
            Assert.IsNotNull(_trails.Network.FindByName("Homeward"));
            TestContext.WriteLine("Difficulty " + run.Difficulty.Level);

            // The loop: up the lift, down the run, back to the same lift.
            var loop = LiftLoops.Find(lift, _trails.Network);
            Assert.IsNotNull(loop, "a loop");
            Assert.AreSame(lift, loop.Lift);
            CollectionAssert.AreEqual(new[] { run }, loop.Runs.ToArray());
            Assert.IsTrue(loop.Working);
            string line = LiftLoops.Describe(lift, _trails.Network);
            TestContext.WriteLine(line);
            StringAssert.StartsWith("Loop      Lift 1 up, ski Homeward back down (", line);
            StringAssert.EndsWith(" · working", line);

            // Working: the rope runs with the clock and riders board at the bottom and unload at the top.
            _clock.Step(lift.Capacity.RideSeconds + 120);
            _lifts.UpdateBuiltVisuals();
            var op = lift.Operation;
            TestContext.WriteLine(_lifts.LiftStatusLine(lift));
            Assert.AreEqual(LiftState.Open, op.State);
            Assert.Greater(op.TotalBoarded, 0, "riders board at the base");
            Assert.Greater(op.TotalUnloaded, 0, "riders reach the summit");

            // Closed, the loop is still built but not working.
            _lifts.CloseLift(lift.Id);
            Assert.AreEqual(LiftState.Closing, op.State, _lifts.LastControlMessage);
            Assert.IsFalse(loop.Working);
            StringAssert.EndsWith(" · lift closing", LiftLoops.Describe(lift, _trails.Network));
            _lifts.OpenLift(lift.Id);
            Assert.AreEqual(LiftState.Open, op.State, _lifts.LastControlMessage);
            Assert.IsTrue(LiftLoops.Find(lift, _trails.Network).Working);
        }

        [Test]
        public void RunThatStopsShort_OrStartsAway_FromTheLift_MakesNoLoop()
        {
            var lift = BuildStarterDouble();
            var full = RunBack(lift);

            // From the top station down to open snow half way: a run from the top, but nothing back.
            var shortRun = new[] { full[0], full[1], full[2] };
            Pose(Mid(shortRun[0], shortRun[2]), 0f, 80f, 1100f);
            _trails.Activate();
            _trails.Step(default);
            foreach (var p in shortRun)
                foreach (var f in ClickFrames(Screen(p))) _trails.Step(f);
            _trails.Step(PointerFrame.At(Corner));
            Assert.AreEqual(TrailEndKind.Lift, _trails.DraftStart.Value.Kind);
            Assert.AreEqual(TrailEndKind.Open, _trails.DraftFinish.Value.Kind, _trails.EndsLine());
            StringAssert.Contains("starts at the Lift 1 top station · bottom on open snow", _trails.EndsLine());
            Assert.IsNotNull(_trails.TryConfirm(), _trails.LastConfirmMessage);
            _trails.Deactivate();
            Assert.IsNull(LiftLoops.Find(lift, _trails.Network));
            StringAssert.StartsWith("Loop      none yet: no run leads back to the Lift 1 bottom station", LiftLoops.Describe(lift, _trails.Network));
            StringAssert.Contains("served by Lift 1 (no way back to a lift yet)", TerrainInspectionPanel.DescribeTrail(_trails.Network.Trails[0], _trails.Network, _lifts.Lifts)[0]);
        }
    }
}
