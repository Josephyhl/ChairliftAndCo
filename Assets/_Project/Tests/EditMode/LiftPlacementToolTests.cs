using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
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
    /// Step 4.1 acceptance: select terminals — reject reversed or overlapping placements. Drives the lift
    /// placement mode with pointer frames on the default seed, as a player would.
    /// </summary>
    public class LiftPlacementToolTests
    {
        const int Width = 1600, Height = 900;
        static readonly Vector2 Corner = new Vector2(20, 20);

        /// <summary>A free proposal on the default seed (open slope east of the base): only an uneven-ground warning.</summary>
        static readonly MapPoint FreeLower = new MapPoint(1270, 460), FreeUpper = new MapPoint(1300, 700);

        GameObject _terrainObject, _cameraObject;
        TerrainView _view;
        ForestView _forest;
        Camera _camera;
        RenderTexture _target;
        Material _treeMaterial;
        TrailDrawingTool _trails;
        TerrainPickingMode _picking;
        TerrainInspectionPanel _panel;
        LiftPlacementTool _tool;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            _terrainObject = new GameObject("Terrain (lift placement test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _treeMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            _forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _treeMaterial;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _view;
            _view.Generate();

            _cameraObject = new GameObject("Camera (lift placement test)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;

            _picking = _terrainObject.AddComponent<TerrainPickingMode>();
            _picking.Terrain = _view;
            _picking.ViewCamera = _camera;
            _picking.ShowMarkers = false;
            _trails = _terrainObject.AddComponent<TrailDrawingTool>();
            _trails.Terrain = _view;
            _trails.ViewCamera = _camera;
            _trails.Picking = _picking;
            _trails.Funds = new Funds();
            _tool = _terrainObject.AddComponent<LiftPlacementTool>();
            _tool.Terrain = _view;
            _tool.ViewCamera = _camera;
            _tool.Picking = _picking;
            _tool.TrailTool = _trails;
            _panel = _terrainObject.AddComponent<TerrainInspectionPanel>();
            _panel.Terrain = _view;
            _panel.Picking = _picking;
            _panel.TrailTool = _trails;
            _panel.LiftTool = _tool;
            Pose(Mid(FreeLower, FreeUpper), 0f, 80f, 700f);
        }

        [TearDown]
        public void TearDown()
        {
            _tool.DestroyVisuals();
            _trails.DestroyVisuals();
            Object.DestroyImmediate(_tool);
            Object.DestroyImmediate(_trails);
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
            Object.DestroyImmediate(_treeMaterial);
            ShaderUtil.allowAsyncCompilation = _async;
        }

        static MapPoint Mid(MapPoint a, MapPoint b) => new MapPoint((a.East + b.East) / 2, (a.North + b.North) / 2);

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
        }

        void Hover(MapPoint p)
        {
            _tool.Step(PointerFrame.At(Screen(p)));
            _tool.UpdateVisuals();
        }

        void Click(MapPoint p, bool overUi = false)
        {
            var at = Screen(p);
            var hover = PointerFrame.At(at);
            hover.OverUi = overUi;
            _tool.Step(hover);
            var press = hover;
            press.PrimaryPressed = true;
            _tool.Step(press);
            var release = hover;
            release.PrimaryReleased = true;
            _tool.Step(release);
            _tool.UpdateVisuals();
        }

        void Key(bool cancel = false, bool undo = false, bool confirm = false)
        {
            _tool.Step(new PointerFrame { Position = Corner, HasPointer = true, Cancel = cancel, Undo = undo, Confirm = confirm });
            _tool.UpdateVisuals();
        }

        void Start()
        {
            _tool.Activate();
            _tool.Step(default);
        }

        static int CountUnder(Transform t) => t.GetComponentsInChildren<Transform>(true).Length;

        static double Distance(MapPoint a, MapPoint b) => System.Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        [Test]
        public void Hover_PreviewsTheLowerTerminal_ClickPlacesIt()
        {
            Start();
            Hover(FreeLower);
            Assert.IsFalse(_tool.Proposal.HasLower, "hovering places nothing");
            var report = _tool.Report;
            Assert.IsTrue(report.Lower.HasValue);
            Assert.Less(Distance(report.Lower.Value.Center, FreeLower), 0.5);
            Assert.IsTrue(_tool.View.LowerShown);
            Assert.IsFalse(_tool.View.LineShown);
            Assert.AreEqual(LiftProposalView.PreviewAlpha, _tool.View.LowerOutline.GetPropertyBlockColor(), 1e-4f, "a following terminal is faint");

            Click(FreeLower);
            Assert.IsTrue(_tool.Proposal.HasLower);
            Assert.Less(Distance(_tool.Proposal.Lower, FreeLower), 0.5);
            StringAssert.Contains("click to place the upper terminal", _tool.StatusLine());
        }

        [Test]
        public void SecondClick_LocksAValidUpperTerminal_WithLineAndMetrics()
        {
            Start();
            Click(FreeLower);
            Hover(FreeUpper);
            Assert.IsFalse(_tool.Proposal.HasUpper);
            Assert.IsTrue(_tool.View.LineShown, "the line follows the pointer");
            Click(FreeUpper);
            Assert.IsTrue(_tool.Proposal.IsComplete);
            Assert.Less(Distance(_tool.Proposal.Upper, FreeUpper), 0.5);
            var report = _tool.Report;
            Assert.IsFalse(report.HasErrors, string.Join("; ", report.Issues));
            var a = report.Alignment.Value;
            Assert.AreEqual(Distance(_tool.Proposal.Lower, _tool.Proposal.Upper), a.HorizontalMeters, 1e-9);
            Assert.AreEqual(_view.Query.HeightAt(_tool.Proposal.Upper) - _view.Query.HeightAt(_tool.Proposal.Lower), a.RiseMeters, 1e-9);
            StringAssert.Contains("ready — Enter builds it for $", _tool.StatusLine());
            StringAssert.Contains("(preliminary, not cable)", _tool.MetricsLine());
            var expectedLine = report.HasWarnings ? LiftProposalView.WarningColor : LiftProposalView.ValidColor;
            Assert.AreEqual(expectedLine, _tool.View.LineColor);
            Assert.AreEqual(LiftProposalView.LowerColor, _tool.View.LowerOutlineColor);
            Assert.AreEqual(LiftProposalView.UpperColor, _tool.View.UpperOutlineColor);

            // A third click changes nothing; the proposal is revised by dragging instead.
            int v = _tool.Proposal.Version;
            Click(new MapPoint(1350, 650));
            Assert.AreEqual(v, _tool.Proposal.Version);
        }

        [Test]
        public void Reversed_AndOverlapping_AreRejected_WithReasonsAndRed()
        {
            Start();
            Click(FreeUpper); // the higher point first: a reversed lift
            Click(FreeLower);
            Assert.IsTrue(_tool.Report.Has("reversed"));
            StringAssert.Contains("not valid: ", _tool.StatusLine());
            Assert.AreEqual(LiftProposalView.ErrorColor, _tool.View.LineColor);
            Assert.IsTrue(_tool.IssueLines()[0].StartsWith("  ✖ "), "errors are listed first");

            Key(cancel: true);
            Pose(FreeLower, 0f, 70f, 80f); // close in: a click near a placed terminal would otherwise grab it
            Click(FreeLower);
            Click(new MapPoint(FreeLower.East + 5, FreeLower.North + 8));
            Assert.IsTrue(_tool.Proposal.IsComplete);
            Assert.IsTrue(_tool.Report.Has("overlap"));
            Assert.AreEqual(LiftProposalView.ErrorColor, _tool.View.LineColor);
        }

        [Test]
        public void Undo_RemovesTheLastTerminal_EscapeCancels_ThenLeaves()
        {
            Start();
            Click(FreeLower);
            Click(FreeUpper);
            Key(undo: true);
            Assert.IsTrue(_tool.Proposal.HasLower);
            Assert.IsFalse(_tool.Proposal.HasUpper);
            Key(undo: true);
            Assert.IsTrue(_tool.Proposal.IsEmpty);
            Key(undo: true);
            Assert.IsTrue(_tool.Proposal.IsEmpty, "undo on empty is harmless");

            Click(FreeLower);
            Click(FreeUpper);
            Key(cancel: true);
            Assert.IsTrue(_tool.IsActive);
            Assert.IsTrue(_tool.Proposal.IsEmpty);
            Key(cancel: true);
            Assert.IsFalse(_tool.IsActive);
            Assert.IsNull(_tool.Proposal);
            Assert.IsTrue(_picking.enabled, "picking comes back");
        }

        [Test]
        public void DraggingATerminal_RevisesIt_EscapeRestores()
        {
            Start();
            Click(FreeLower);
            Click(FreeUpper);
            var original = _tool.Proposal.Upper;
            var target = new MapPoint(FreeUpper.East + 60, FreeUpper.North + 20);
            var press = PointerFrame.At(Screen(original));
            _tool.Step(press);
            press.PrimaryPressed = true;
            _tool.Step(press);
            Assert.IsTrue(_tool.IsDragging);
            _tool.Step(PointerFrame.At(Screen(target)));
            Assert.Less(Distance(_tool.Proposal.Upper, target), 0.5);
            Key(cancel: true);
            Assert.AreEqual(original, _tool.Proposal.Upper, "escape puts the terminal back");
            Assert.IsTrue(_tool.Proposal.IsComplete);

            _tool.Step(press);
            _tool.Step(PointerFrame.At(Screen(target)));
            var release = PointerFrame.At(Screen(target));
            release.PrimaryReleased = true;
            _tool.Step(release);
            Assert.IsFalse(_tool.IsDragging);
            Assert.Less(Distance(_tool.Proposal.Upper, target), 0.5, "release keeps the new place");
        }

        [Test]
        public void ClicksOverUi_AndCameraDrags_PlaceNothing()
        {
            Start();
            Click(FreeLower, overUi: true);
            Assert.IsTrue(_tool.Proposal.IsEmpty, "UI click");
            Assert.IsNull(_tool.Report, "no terrain under UI, nothing to preview");

            var start = Screen(FreeLower);
            var press = PointerFrame.At(start);
            _tool.Step(press);
            press.PrimaryPressed = true;
            _tool.Step(press);
            _tool.Step(PointerFrame.At(start + new Vector2(30, 0)));
            var release = PointerFrame.At(start + new Vector2(40, 10));
            release.PrimaryReleased = true;
            _tool.Step(release);
            Assert.IsTrue(_tool.Proposal.IsEmpty, "a drag pans the camera, it does not place");

            var alt = PointerFrame.At(start);
            alt.CameraModifier = true;
            alt.PrimaryPressed = true;
            _tool.Step(alt);
            alt.PrimaryPressed = false;
            alt.PrimaryReleased = true;
            _tool.Step(alt);
            Assert.IsTrue(_tool.Proposal.IsEmpty, "Alt+click is a camera gesture");
            Assert.IsTrue(_panel.BlocksPointer(new Vector2(100, UnityEngine.Screen.height - 100), UnityEngine.Screen.height), "the panel area counts as UI");
        }

        [Test]
        public void SwitchingTools_CleansUpPreviewsAndState()
        {
            Start();
            Click(FreeLower);
            Hover(FreeUpper);
            Assert.IsNotNull(_tool.View);
            Assert.IsFalse(_picking.enabled);
            StringAssert.Contains("[LIFT]", _panel.ModeLine());

            _trails.Activate(); // T
            Assert.IsFalse(_tool.IsActive);
            Assert.IsNull(_tool.Proposal);
            Assert.IsNull(_tool.View, "the lift preview is destroyed");
            Assert.IsFalse(_tool.transform.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Lift proposal preview"));
            Assert.IsFalse(_picking.enabled, "the trail tool now holds the pointer");
            StringAssert.Contains("[TRAIL]", _panel.ModeLine());

            _tool.Activate(); // L
            Assert.IsFalse(_trails.IsActive, "one construction mode at a time");
            Assert.IsNull(_trails.Draft);
            _tool.Step(default);
            Assert.IsTrue(_tool.Proposal.IsEmpty, "a fresh proposal");
            _tool.Deactivate();
            Assert.IsTrue(_picking.enabled, "inspection is back after both");
            StringAssert.Contains("[INSPECT]", _panel.ModeLine());
        }

        [Test]
        public void RepeatedPlacement_LeaksNoPreviewObjects()
        {
            Start();
            Click(FreeLower);
            Click(FreeUpper);
            int objects = CountUnder(_tool.transform);
            for (int i = 0; i < 20; i++)
            {
                Key(cancel: true);
                Click(new MapPoint(FreeLower.East + i, FreeLower.North));
                Click(new MapPoint(FreeUpper.East - i, FreeUpper.North));
            }

            Assert.AreEqual(objects, CountUnder(_tool.transform));
            for (int i = 0; i < 5; i++)
            {
                _tool.Deactivate();
                Start();
                Click(FreeLower);
                Click(FreeUpper);
            }

            Assert.AreEqual(objects, CountUnder(_tool.transform));
            _tool.Deactivate();
            Assert.IsFalse(_tool.transform.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Lift") || t.name == "Pick markers"), "nothing of the mode remains");
        }

        [Test]
        public void PlacementIsTheSame_FromDifferentCameraAngles()
        {
            Start();
            Click(FreeLower);
            Click(FreeUpper);
            var first = _tool.Report.Alignment.Value;
            Key(cancel: true);
            Pose(Mid(FreeLower, FreeUpper), 135f, 40f, 900f);
            Click(FreeLower);
            Pose(Mid(FreeLower, FreeUpper), 250f, 60f, 500f);
            Click(FreeUpper);
            var second = _tool.Report.Alignment.Value;
            Assert.Less(Distance(first.Lower, second.Lower), 0.5);
            Assert.Less(Distance(first.Upper, second.Upper), 0.5);
            Assert.AreEqual(first.RiseMeters, second.RiseMeters, 0.3);
            Assert.AreEqual(first.HorizontalMeters, second.HorizontalMeters, 0.5);
            Assert.AreEqual(first.InclinationDegrees, second.InclinationDegrees, 0.1);
        }

        [Test]
        public void Preview_ChangesNothingInTheWorld()
        {
            ulong trees = _forest.Checksum;
            int clearings = _forest.Clearings.Count;
            long cash = _trails.Funds.Balance;
            int entries = _trails.Funds.Entries.Count;
            var query = _view.Query;
            int roots = _terrainObject.scene.rootCount;

            Start();
            Click(FreeLower);
            Click(FreeUpper);
            Key(undo: true);
            Click(FreeUpper);
            _tool.Deactivate();

            Assert.AreEqual(trees, _forest.Checksum);
            Assert.AreEqual(clearings, _forest.Clearings.Count);
            Assert.AreEqual(0, _trails.BuiltTrails.Count);
            Assert.AreEqual(cash, _trails.Funds.Balance);
            Assert.AreEqual(entries, _trails.Funds.Entries.Count);
            Assert.AreSame(query, _view.Query, "terrain untouched");
            Assert.AreEqual(roots, _terrainObject.scene.rootCount, "no new scene objects");
        }

        [Test]
        public void StarterLift_ProposedOnItsReservations_IsOk()
        {
            var starter = _forest.StarterSites;
            Pose(Mid(starter.LiftBottom, starter.LiftTop), 0f, 80f, 1100f);
            Start();
            Click(starter.LiftBottom);
            Click(starter.LiftTop);
            var r = _tool.Report;
            Assert.IsFalse(r.HasErrors, string.Join("; ", r.Issues));
            Assert.IsTrue(r.UsesStarterLowerSite && r.UsesStarterUpperSite);
            Assert.AreEqual(600, r.Alignment.Value.HorizontalMeters, 1.0);
            Assert.IsTrue(_tool.IssueLines().Any(l => l.Contains("base pad")));
        }

        [Test]
        public void Ridge_IsCarriedByTowers_OrDrawnRedWhenTheyCannot()
        {
            // Step 4.2 acceptance in the tool: a spur between two valid terminals on the default seed.
            var lower = LiftProfileTests.RidgeLower;
            var upper = LiftProfileTests.RidgeUpper;
            Pose(Mid(lower, upper), 0f, 80f, 900f);
            Start();
            Click(lower);
            Click(upper);
            Assert.IsTrue(_tool.Proposal.IsComplete);
            var report = _tool.Report;
            Assert.IsFalse(report.HasErrors);
            Assert.IsTrue(report.Has("ridge"));
            StringAssert.DoesNotContain("not valid", _tool.StatusLine(), "warnings only: still buildable");
            Assert.AreEqual(LiftProposalView.WarningColor, _tool.View.LineColor, "uneven-ground warnings only: amber line");

            // Towers carry the line over the spur, so no red stretches remain; the line runs over the tower tops.
            var plan = report.Towers;
            Assert.IsTrue(plan.IsComplete);
            Assert.AreEqual(0, _tool.View.ProblemsShown);
            Assert.IsFalse(_tool.View.UnsupportedShown);
            Assert.AreEqual(plan.Towers.Count, _tool.View.TowersShown);
            var cable = report.Cable;
            Assert.IsNotNull(cable, "towers carry the line, so the cable loop is built");
            Assert.IsTrue(_tool.View.Line.loop, "the line is the closed cable loop");
            Assert.AreEqual(cable.Points.Count - 1, _tool.View.Line.positionCount, "every loop point once (closed by the renderer)");
            StringAssert.Contains("closed", _tool.CableLine());
            var ridge = report.Profile.Problems[0];
            StringAssert.Contains("1 stretch short", _tool.ProfileLine());
            StringAssert.Contains("above the line", _tool.ProfileLine());
            StringAssert.Contains("Towers    " + plan.Towers.Count, _tool.TowersLine());
            StringAssert.Contains("the towers carry the line over it", string.Join("\n", _tool.IssueLines()));

            // Terrain contact in the view: each pole runs from the lowest footing corner to the tower top, the footing lies on the ground.
            for (int i = 0; i < plan.Towers.Count; i++)
            {
                var t = plan.Towers[i];
                var pole = _tool.View.TowerPole(i);
                Assert.IsTrue(pole.gameObject.activeInHierarchy);
                Assert.AreEqual(t.FootingLowMeters, pole.GetPosition(0).y, 0.01, $"tower {t.Number} pole foot");
                Assert.AreEqual(t.TopMeters, pole.GetPosition(1).y, 0.01, $"tower {t.Number} pole top");
                int onArms = 0;
                for (int k = 0; k < _tool.View.Line.positionCount; k++)
                {
                    var q = _tool.View.Line.GetPosition(k);
                    var arm = _tool.View.TowerPole(i).GetPosition(1);
                    if (Mathf.Abs(q.y - (float)t.TopMeters) < 0.01f && Mathf.Abs(Vector2.Distance(new Vector2(q.x, q.z), new Vector2(arm.x, arm.z)) - 2.5f) < 0.01f) onArms++;
                }

                Assert.AreEqual(2, onArms, $"tower {t.Number}: both strands pass the cross-arm ends");
                var footing = _tool.View.TowerFooting(i);
                var corners = plan.FootingCorners(t);
                for (int k = 0; k < 4; k++)
                    Assert.AreEqual(_view.Query.HeightAt(corners[k]) + 0.3, footing.GetPosition(k).y, 0.01, "footing draped on the ground");
            }

            var chart = _tool.ProfileChart;
            Assert.IsNotNull(chart);
            Assert.AreEqual(LiftPlacementTool.ChartWidth, chart.width);
            int x = (int)(ridge.CrestMeters / report.Profile.LengthMeters * (chart.width - 1));
            var top = chart.GetPixel(x, chart.height - 1);
            Assert.Less(top.r, 0.4f, "carried by towers: no red column over the crest");

            // With towers at most 9 m tall and at least 90 m apart the spur cannot be carried: an error, red stretches and a red unsupported part.
            _tool.Settings.Towers.MaxTowerHeightMeters = 9;
            _tool.Settings.Towers.MinSpanMeters = 90;
            Key(undo: true);
            Click(upper);
            report = _tool.Report;
            Assert.IsTrue(report.Has("towers-fail"));
            Assert.IsTrue(report.HasErrors);
            StringAssert.Contains("not valid: towers cannot carry the line", _tool.StatusLine());
            Assert.IsTrue(_tool.View.UnsupportedShown);
            Assert.AreEqual(LiftProposalView.ErrorColor, _tool.View.LineColor);
            Assert.AreEqual(1, _tool.View.ProblemsShown, "the straight-line ridge is shown again");
            var stretch = _tool.View.ProblemLines[0];
            var block = new MaterialPropertyBlock();
            stretch.GetPropertyBlock(block);
            var red = block.GetColor("_Color");
            Assert.AreEqual(LiftProposalView.ErrorColor.r, red.r, 1e-3f, "the stretch is red");
            Assert.AreEqual(LiftProposalView.ErrorColor.g, red.g, 1e-3f);
            var post = _tool.View.CrestPosts[0];
            Assert.IsTrue(post.gameObject.activeInHierarchy);
            Assert.AreEqual(-ridge.LowestClearanceMeters, post.GetPosition(0).y - post.GetPosition(1).y, 0.05, "the post spans the crest down to the line");
            StringAssert.Contains("cannot carry the line", _tool.TowersLine());
            Assert.IsNull(report.Cable, "no cable loop without towers for the whole line");
            Assert.AreEqual("", _tool.CableLine());
            Assert.IsFalse(_tool.View.Line.loop);
            chart = _tool.ProfileChart;
            top = chart.GetPixel(x, chart.height - 1);
            Assert.Greater(top.r, 0.4f, "a red column over the crest");
            Assert.Less(top.g, 0.3f);
            _tool.Settings.Towers.MaxTowerHeightMeters = 20;
            _tool.Settings.Towers.MinSpanMeters = 20;

            // Moving the upper terminal onto a clear line removes the red parts; leaving the mode removes everything.
            Key(undo: true);
            Pose(Mid(FreeLower, FreeUpper), 0f, 80f, 700f);
            Key(cancel: true);
            Click(FreeLower);
            Click(FreeUpper);
            Assert.IsTrue(_tool.Report.Profile.IsClear);
            Assert.AreEqual(0, _tool.View.ProblemsShown);
            Assert.IsFalse(_tool.View.ProblemLines[0].gameObject.activeSelf);
            StringAssert.Contains("Clearance clear", _tool.ProfileLine());
            _tool.Deactivate();
            Assert.IsNull(_tool.View);
            Assert.AreEqual("", _tool.ProfileLine());
        }

        [Test]
        public void Stations_ShowEntryAndExitAnchors_TurnedToTheLine()
        {
            // Step 4.5 acceptance in the tool: the free proposal shows both stations with their anchors.
            Start();
            Hover(FreeLower);
            var preview = _tool.Report.LowerStation;
            Assert.IsTrue(preview.HasValue, "a following lower terminal already shows its station");
            Assert.IsNotNull(_tool.View.AnchorPost(TerminalEnd.Lower, StationAnchorKind.Entry));
            Click(FreeLower);
            Click(FreeUpper);
            var report = _tool.Report;
            var lower = report.LowerStation.Value;
            var upper = report.UpperStation.Value;

            foreach (var (end, kind, station) in new[] { (TerminalEnd.Lower, StationAnchorKind.Entry, lower), (TerminalEnd.Lower, StationAnchorKind.Load, lower), (TerminalEnd.Upper, StationAnchorKind.Unload, upper), (TerminalEnd.Upper, StationAnchorKind.Exit, upper) })
            {
                var anchor = station.Find(kind).Value;
                var post = _tool.View.AnchorPost(end, kind);
                Assert.IsNotNull(post, kind + " shown");
                var w = MapFrame.Default.MapToWorld(anchor.Point, anchor.GroundMeters);
                var foot = post.GetPosition(0);
                Assert.AreEqual((float)w.X, foot.x, 0.01f, kind + " post at the anchor");
                Assert.AreEqual((float)w.Z, foot.z, 0.01f);
                Assert.AreEqual((float)w.Y + LiftProposalView.OutlineLiftMeters, foot.y, 0.01f, kind + " post stands on the ground");
                Assert.AreEqual(LiftProposalView.AnchorPostMeters, post.GetPosition(1).y - foot.y, 0.01f);
                var block = new MaterialPropertyBlock();
                post.GetPropertyBlock(block);
                var color = block.GetColor("_Color");
                var expected = LiftProposalView.AnchorColor(kind);
                Assert.AreEqual(expected.r, color.r, 1e-3f, kind + " color");
                Assert.AreEqual(expected.g, color.g, 1e-3f);
                Assert.AreEqual(expected.b, color.b, 1e-3f);
            }

            Assert.IsNull(_tool.View.AnchorPost(TerminalEnd.Lower, StationAnchorKind.Exit), "the lower station has no exit");
            Assert.IsNull(_tool.View.AnchorPost(TerminalEnd.Upper, StationAnchorKind.Entry), "the upper station has no entry");
            Assert.IsTrue(_tool.View.StationRoof(TerminalEnd.Lower).gameObject.activeInHierarchy);
            Assert.IsTrue(_tool.View.Bullwheel(TerminalEnd.Upper).gameObject.activeInHierarchy);
            var wheel = _tool.View.Bullwheel(TerminalEnd.Upper);
            var center = MapFrame.Default.MapToWorld(upper.Center, upper.BullwheelElevationMeters);
            for (int k = 0; k < wheel.positionCount; k++)
            {
                var p = wheel.GetPosition(k);
                Assert.AreEqual(2.5f, Vector2.Distance(new Vector2(p.x, p.z), new Vector2((float)center.X, (float)center.Z)), 0.01f, "bullwheel radius");
                Assert.AreEqual((float)center.Y, p.y, 0.01f, "bullwheel at the cable height");
            }

            StringAssert.Contains("Stations  lower faces 7°", _tool.StationsLine());
            StringAssert.Contains("upper faces 187°", _tool.StationsLine());
            StringAssert.Contains("exit toward 97°", _tool.StationsLine());

            // Moving the upper terminal turns both stations with the line.
            Pose(Mid(FreeLower, FreeUpper), 0f, 80f, 700f);
            var moved = new MapPoint(1400, 680);
            Key(undo: true);
            Click(moved);
            var turned = _tool.Report;
            Assert.AreEqual(turned.Alignment.Value.BearingDegrees, turned.LowerStation.Value.FacingDegrees, 1e-6);
            Assert.AreNotEqual(System.Math.Round(lower.FacingDegrees), System.Math.Round(turned.LowerStation.Value.FacingDegrees));

            _tool.Deactivate();
            Assert.AreEqual("", _tool.StationsLine());
        }

        [Test]
        public void Chairs_ShowThePresetsSeats_AndCycleWithC()
        {
            // Step 4.6 in the tool: chairs of the chosen preset hang on the loop; C changes the model.
            Start();
            Assert.AreSame(LiftPreset.FixedQuad, _tool.Preset, "fixed quad by default");
            StringAssert.Contains("Chairs    Fixed quad · 4 seats · 2.5 m/s · one every 6 s · 15.0 m apart  [C]", _tool.ChairsLine());
            Click(FreeLower);
            Assert.AreEqual(0, _tool.View.ChairsShown, "no chairs before there is a loop");
            Click(FreeUpper);
            var set = _tool.Chairs;
            Assert.IsNotNull(set);
            Assert.AreEqual(set.Chairs.Count, _tool.View.ChairsShown);
            StringAssert.Contains($"{set.Chairs.Count} chairs ({set.SeatCount} seats)", _tool.ChairsLine());

            foreach (var preset in new[] { LiftPreset.ExpressQuad, LiftPreset.ExpressSix, LiftPreset.Gondola, LiftPreset.Double, LiftPreset.FixedQuad })
            {
                _tool.CyclePreset();
                _tool.UpdateVisuals();
                Assert.AreSame(preset, _tool.Preset);
                set = _tool.Chairs;
                Assert.AreSame(preset, set.Preset);
                Assert.AreEqual(set.Chairs.Count, _tool.View.ChairsShown, preset.Name);
                for (int i = 0; i < set.Chairs.Count; i++)
                {
                    var chair = _tool.View.Chair(i);
                    var mesh = chair.GetComponent<MeshFilter>().sharedMesh;
                    Assert.AreSame(_tool.View.CarrierMesh(preset), mesh, $"{preset.Name} chair {i}: the {preset.Seats}-seat mesh");
                    var pose = set.Chairs[i];
                    var w = MapFrame.Default.MapToWorld(pose.Point, pose.GripElevationMeters);
                    Assert.AreEqual((float)w.X, chair.transform.position.x, 0.01f);
                    Assert.AreEqual((float)w.Y, chair.transform.position.y, 0.01f, "the grip is on the cable");
                    Assert.AreEqual((float)w.Z, chair.transform.position.z, 0.01f);
                    Assert.AreEqual((float)pose.HeadingEast, chair.transform.forward.x, 1e-3f, "riders face the way of travel");
                    Assert.AreEqual((float)pose.HeadingNorth, chair.transform.forward.z, 1e-3f);
                }

                for (int i = set.Chairs.Count; i < set.Chairs.Count + 5 && i < 400; i++)
                    if (i < _tool.View.ChairsShown) Assert.Fail("extra chairs shown");
            }

            Assert.AreEqual(LiftPreset.FixedQuad, _tool.Preset);
            _tool.Deactivate();
            Assert.AreEqual("", _tool.ChairsLine());
        }

        [Test]
        public void Chairs_CirculateWithTheSimulationClock_BetweenTicksToo()
        {
            // Step 4.7 in the tool: chairs are drawn where the simulation clock says they are.
            var clockObject = new GameObject("Test clock");
            try
            {
                var clock = clockObject.AddComponent<ChairliftCo.Runtime.Simulation.SimulationClockDriver>();
                Start();
                Click(FreeLower);
                Click(FreeUpper);
                Assert.AreEqual(0.0, _tool.CirculationSeconds, "no clock: chairs stand still");
                _tool.Clock = clock;
                var set = _tool.Chairs;
                StringAssert.Contains($" · lap {(int)System.Math.Round(set.LapSeconds) / 60}:", _tool.ChairsLine());

                void Expect(double seconds, string why)
                {
                    _tool.UpdateVisuals();
                    Assert.AreEqual(seconds, _tool.View.ChairSeconds, 1e-9, why);
                    for (int i = 0; i < set.Count; i++)
                    {
                        var pose = set.PoseAt(i, seconds);
                        var w = MapFrame.Default.MapToWorld(pose.Point, pose.GripElevationMeters);
                        var at = _tool.View.Chair(i).transform;
                        Assert.AreEqual((float)w.X, at.position.x, 0.01f, $"{why}: chair {i}");
                        Assert.AreEqual((float)w.Y, at.position.y, 0.01f, $"{why}: chair {i}");
                        Assert.AreEqual((float)w.Z, at.position.z, 0.01f, $"{why}: chair {i}");
                        Assert.AreEqual((float)pose.HeadingEast, at.forward.x, 1e-3f);
                        Assert.AreEqual((float)pose.HeadingNorth, at.forward.z, 1e-3f);
                    }
                }

                Expect(0.0, "at the start");
                var first = _tool.View.Chair(0).transform.position;
                clock.Step(1.0);
                Expect(1.0, "after ten ticks");
                Assert.AreEqual(set.LineSpeedMetersPerSecond, Vector3.Distance(first, _tool.View.Chair(0).transform.position), 0.05, "one second at line speed");
                clock.Step(0.05);
                Assert.AreEqual(10, clock.TickCount, "half a tick is banked, not run");
                Expect(1.05, "half a tick later, drawn in between");
                clock.Pause();
                clock.Step(2.0);
                Expect(1.05, "paused: chairs hold still");
                clock.Resume();
                clock.SetSpeed(10);
                clock.Step(0.95);
                Expect(10.55, "at 10× speed");
            }
            finally
            {
                _tool.Clock = null;
                Object.DestroyImmediate(clockObject);
            }
        }

        [Test]
        public void CapacityLine_ShowsTheIdealThroughput_AndTheRide()
        {
            // Step 4.8 in the tool: the ideal capacity follows the preset; the ride follows the line.
            Start();
            Assert.AreEqual("Capacity  2,400 riders/h ideal (4 seats × 3,600 / 6 s)", _tool.CapacityLine(), "fixed quad, before there is a line");
            Assert.IsNull(_tool.Capacity);
            Click(FreeLower);
            Click(FreeUpper);
            var cap = _tool.Capacity;
            Assert.IsNotNull(cap);
            Assert.AreSame(_tool.Chairs, cap.Chairs);
            Assert.AreEqual(2400.0, cap.IdealRidersPerHour, 1e-9);
            int ride = (int)System.Math.Round(cap.RideSeconds);
            StringAssert.StartsWith("Capacity  2,400 riders/h ideal (4 seats × 3,600 / 6 s) · ride ", _tool.CapacityLine());
            StringAssert.Contains($"ride {ride / 60}:{ride % 60:00} at {cap.Chairs.LineSpeedMetersPerSecond.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} m/s", _tool.CapacityLine());

            _tool.CyclePreset();
            var express = _tool.Capacity;
            Assert.AreEqual(2400.0, express.IdealRidersPerHour, 1e-9, "express: the same capacity");
            Assert.Less(express.RideSeconds, cap.RideSeconds * 0.55, "and about half the ride");
            _tool.CyclePreset();
            StringAssert.StartsWith("Capacity  3,600 riders/h ideal (6 seats × 3,600 / 6 s)", _tool.CapacityLine());
            _tool.CyclePreset();
            StringAssert.StartsWith("Capacity  2,880 riders/h ideal (8 seats × 3,600 / 10 s)", _tool.CapacityLine());
            StringAssert.StartsWith("Cabins    Gondola · 8 seats · 6.0 m/s · one every 10 s · 60.0 m apart · ", _tool.ChairsLine());
            StringAssert.Contains(" cabins $", _tool.QuoteLine());
            _tool.CyclePreset();
            StringAssert.StartsWith("Capacity  1,200 riders/h ideal (2 seats × 3,600 / 6 s)", _tool.CapacityLine());

            _tool.Deactivate();
            Assert.AreEqual("", _tool.CapacityLine());
        }

        [Test]
        public void Build_SpendsTheQuote_ClearsTheLine_AndKeepsTheLiftRunning()
        {
            // Step 4.9: Enter builds a valid, affordable proposal; the lift stays and its chairs keep running.
            var clockObject = new GameObject("Test clock");
            try
            {
                var clock = clockObject.AddComponent<ChairliftCo.Runtime.Simulation.SimulationClockDriver>();
                _tool.Clock = clock;
                Start();
                Click(FreeLower);
                Click(FreeUpper);
                var quote = _tool.Quote;
                Assert.IsTrue(quote.HasValue);
                var preview = _tool.ClearingPreview.Count;
                Assert.AreEqual(preview, quote.Value.Trees);
                Assert.AreEqual(Funds.DefaultStartingCash, _tool.Funds.Balance);
                Assert.IsNull(_tool.Blocker, "valid and affordable");
                Assert.AreEqual("Build     ready — Enter builds Lift 1", _tool.BuildLine());
                StringAssert.StartsWith("Cost      " + Funds.Format(quote.Value.Total) + " (terminals $13,000 · ", _tool.QuoteLine());
                StringAssert.Contains("ready — Enter builds it for " + Funds.Format(quote.Value.Total), _tool.StatusLine());
                var report = _tool.Report;
                var chairs = _tool.Chairs;
                int treesBefore = _forest.Trees.Count;

                Key(confirm: true);
                Assert.AreEqual(1, _tool.Lifts.Count);
                var lift = _tool.Lifts.Lifts[0];
                Assert.AreEqual("Lift 1", lift.Name);
                Assert.AreSame(report, lift.Report, "built on the line that was checked");
                Assert.AreSame(chairs, lift.Chairs);
                Assert.AreEqual(quote.Value.Total, lift.Quote.Total);
                Assert.AreEqual(Funds.DefaultStartingCash - quote.Value.Total, _tool.Funds.Balance, "the quote is what is spent");
                Assert.AreEqual("Lift: Lift 1 (Fixed quad)", _tool.Funds.Entries[_tool.Funds.Entries.Count - 1].Description);
                Assert.AreEqual(preview, lift.TreesCleared, "the preview is what is cleared");
                Assert.AreEqual(treesBefore - preview, _forest.Trees.Count);
                Assert.IsTrue(_forest.Clearings.Any(z => z.Name == BuiltLift.ClearingName(1)), "the lift line stays clear on rebuilds");
                Assert.IsTrue(_tool.Proposal.IsEmpty, "a fresh proposal");
                StringAssert.Contains("Lift 1 built for " + Funds.Format(quote.Value.Total) + ": Fixed quad · " + chairs.Count + " chairs · 2,400 riders/h", _tool.StatusLine());

                // The built lift is drawn with its chairs, also after leaving the tool, and they run with the clock.
                var built = _tool.BuiltView(0);
                Assert.IsNotNull(built);
                Assert.AreEqual(chairs.Count, built.ChairsShown);
                _tool.Deactivate();
                clock.Step(2.0);
                _tool.UpdateBuiltVisuals();
                Assert.AreSame(built, _tool.BuiltView(0), "built lifts outlive the tool's preview");
                Assert.IsTrue(built.Root.activeSelf);
                var pose = chairs.PoseAt(0, 2.0);
                var w = MapFrame.Default.MapToWorld(pose.Point, pose.GripElevationMeters);
                Assert.AreEqual((float)w.Z, built.Chair(0).transform.position.z, 0.01f, "chairs keep circulating");

                // The same spot is taken now: the first blocking reason says so.
                Start();
                Click(FreeLower);
                Click(FreeUpper);
                Assert.IsTrue(_tool.Report.Has("lift"));
                Assert.AreEqual("Build     not yet: the lower terminal overlaps Lift 1's lower terminal", _tool.BuildLine());
                Key(confirm: true);
                Assert.AreEqual(1, _tool.Lifts.Count, "refused");
            }
            finally
            {
                _tool.Clock = null;
                Object.DestroyImmediate(clockObject);
            }
        }

        [Test]
        public void Build_IsRefused_WithTheFirstBlockingReason_AndChangesNothing()
        {
            _tool.Funds = new Funds(1_000);
            Start();
            Assert.AreEqual("Build     not yet: place the lower terminal", _tool.BuildLine());
            Click(FreeLower);
            Assert.AreEqual("Build     not yet: place the upper terminal", _tool.BuildLine());
            Click(FreeUpper);
            var quote = _tool.Quote.Value;
            string needs = "needs " + Funds.Format(quote.Total) + ", have $1,000";
            Assert.AreEqual("Build     not yet: " + needs, _tool.BuildLine());
            StringAssert.Contains("can't afford it: " + needs, _tool.StatusLine());
            StringAssert.EndsWith("cash $1,000  · not enough cash", _tool.QuoteLine());
            ulong trees = _forest.Checksum;
            Key(confirm: true);
            Assert.AreEqual(0, _tool.Lifts.Count);
            Assert.AreEqual(1_000, _tool.Funds.Balance);
            Assert.AreEqual(0, _tool.Funds.Entries.Count);
            Assert.AreEqual(trees, _forest.Checksum, "no tree was cut");
            Assert.AreEqual("can't build: " + needs, _tool.LastBuildMessage);
            Assert.IsTrue(_tool.Proposal.IsComplete, "the proposal stays for revising");

            // An invalid line: the placement error comes before the price.
            Key(cancel: true);
            Pose(FreeLower, 0f, 70f, 80f);
            Start();
            Click(FreeUpper);
            Click(FreeLower);
            Assert.IsTrue(_tool.Report.Has("reversed"));
            StringAssert.StartsWith("Build     not yet: the upper terminal is ", _tool.BuildLine());
            _tool.Deactivate();
            Assert.AreEqual("", _tool.BuildLine());
            Assert.AreEqual("", _tool.QuoteLine());
        }

        [Test]
        public void LiftControls_StopResumeCloseAndRemove_WithSimulatedRiders()
        {
            // Step 4.10 in the tool: a built lift carries simulated riders; stop, resume, close and remove act on it.
            var clockObject = new GameObject("Test clock");
            try
            {
                var clock = clockObject.AddComponent<ChairliftCo.Runtime.Simulation.SimulationClockDriver>();
                _tool.Clock = clock;
                Start();
                Click(FreeLower);
                Click(FreeUpper);
                Assert.IsNotNull(_tool.TryBuild());
                _tool.UpdateVisuals(); // built lifts get their view on the next frame
                var lift = _tool.Lifts.Lifts[0];
                var op = lift.Operation;
                var view = _tool.BuiltView(0);
                _tool.Deactivate();

                clock.Step(240.0);
                _tool.UpdateBuiltVisuals();
                Assert.AreEqual(240.0, op.Seconds, 1e-9, "built lifts run with the clock while the tool is off");
                Assert.Greater(op.RidersAboard, 0);
                for (int i = 0; i < lift.Chairs.Count; i++) Assert.AreEqual(op.RidersOnChair[i], view.RidersShown(i), $"chair {i}: riders drawn as aboard");
                StringAssert.StartsWith("Lift 1    Fixed quad · open · " + op.RidersAboard + " aboard · ", _tool.LiftStatusLine(lift));
                StringAssert.Contains("riders/h measured (2,400 ideal) · simulated riders 75%", _tool.LiftStatusLine(lift));

                // Removal is refused while anyone is aboard.
                int aboard = op.RidersAboard;
                Assert.AreEqual("can't remove Lift 1: " + aboard + " riders aboard — close it and let it drain", _tool.RemoveLift(lift.Id));
                Assert.AreEqual(1, _tool.Lifts.Count);

                // Stop holds the chairs and riders; resume carries on.
                StringAssert.StartsWith("Lift 1 stopped (rope held, ", _tool.StopLift(lift.Id));
                var held = view.Chair(0).transform.position;
                clock.Step(30.0);
                _tool.UpdateBuiltVisuals();
                Assert.AreEqual(held, view.Chair(0).transform.position, "chairs hold still");
                Assert.AreEqual(aboard, op.RidersAboard);
                Assert.AreEqual("Lift 1 open", _tool.ResumeLift(lift.Id));
                clock.Step(5.0);
                _tool.UpdateBuiltVisuals();
                Assert.AreNotEqual(held, view.Chair(0).transform.position, "and move again");

                // Close drains it; then it can be removed.
                StringAssert.StartsWith("Lift 1 closing — draining ", _tool.CloseLift(lift.Id));
                clock.Step(op.Capacity.RideSeconds + 10);
                _tool.UpdateBuiltVisuals();
                Assert.AreEqual(LiftState.Closed, op.State);
                Assert.AreEqual(0, op.RidersAboard);
                for (int i = 0; i < lift.Chairs.Count; i++) Assert.AreEqual(0, view.RidersShown(i));
                StringAssert.Contains("Fixed quad · closed · 0 aboard", _tool.LiftStatusLine(lift));
                Assert.AreEqual("Lift 1 removed (its line stays cleared)", _tool.RemoveLift(lift.Id));
                Assert.AreEqual(0, _tool.Lifts.Count);
                Assert.IsNull(_tool.BuiltView(0));
                Assert.IsTrue(view.Root == null, "its stations, towers, cable and chairs are gone");
                Assert.IsTrue(_forest.Clearings.Any(z => z.Name == BuiltLift.ClearingName(1)), "the line stays cleared");

                // The ground is free again, and the next lift gets a new id.
                Start();
                Click(FreeLower);
                Click(FreeUpper);
                Assert.IsFalse(_tool.Report.Has("lift"));
                StringAssert.StartsWith("Build     not yet: needs ", _tool.BuildLine(), "nothing was refunded");
                _tool.Funds.Unlimited = true;
                Assert.AreEqual("Build     ready — Enter builds Lift 2", _tool.BuildLine());
            }
            finally
            {
                _tool.Clock = null;
                Object.DestroyImmediate(clockObject);
            }
        }

        [Test]
        public void BuiltTrailEnds_AreCompatible_ButATrailsMiddleIsNot()
        {
            // Build a trail that ends exactly where the lower terminal will go.
            var top = new MapPoint(FreeLower.East + 60, FreeLower.North + 150);
            var end = FreeLower;
            _trails.Activate();
            _trails.Step(default);
            foreach (var p in new[] { top, new MapPoint(FreeLower.East + 40, FreeLower.North + 70), end })
            {
                var at = Screen(p);
                _trails.Step(PointerFrame.At(at));
                var pr = PointerFrame.At(at); pr.PrimaryPressed = true; _trails.Step(pr);
                var rl = PointerFrame.At(at); rl.PrimaryReleased = true; _trails.Step(rl);
            }

            _trails.DraftName = "Home Run";
            var trail = _trails.TryConfirm();
            Assert.IsNotNull(trail, _trails.LastConfirmMessage);
            int built = _trails.BuiltTrails.Count;

            Start();
            Click(end);
            Click(FreeUpper);
            var r = _tool.Report;
            Assert.IsFalse(r.Has("trail"), string.Join("; ", r.Issues));
            Assert.IsTrue(r.TrailLinks.Any(l => l.TrailId == trail.Id && !l.TrailStart && l.Terminal == TerminalEnd.Lower));
            Assert.IsTrue(_tool.IssueLines().Any(l => l.Contains("Home Run ends at the lower terminal")));

            // Move the lower terminal onto the trail's middle: refused, terminal shown red.
            var middle = trail.Centerline[trail.Centerline.Count / 2];
            var press = PointerFrame.At(Screen(_tool.Proposal.Lower));
            _tool.Step(press);
            press.PrimaryPressed = true;
            _tool.Step(press);
            _tool.Step(PointerFrame.At(Screen(middle)));
            var release = PointerFrame.At(Screen(middle));
            release.PrimaryReleased = true;
            _tool.Step(release);
            _tool.UpdateVisuals();
            Assert.IsTrue(_tool.Report.Has("trail"));
            Assert.AreEqual(LiftProposalView.ErrorColor, _tool.View.LowerOutlineColor);
            Assert.AreEqual(built, _trails.BuiltTrails.Count, "the trail is untouched");
        }

        // ---- D121: stations and trail ends are magnets ----

        static double Away(MapPoint a, MapPoint b) => System.Math.Sqrt((a.East - b.East) * (a.East - b.East) + (a.North - b.North) * (a.North - b.North));

        static MapPoint Off(MapPoint p, double east, double north) => new MapPoint(p.East + east, p.North + north);

        void DrawTo(MapPoint p)
        {
            var frame = PointerFrame.At(Screen(p));
            _trails.Step(frame);
            var press = frame; press.PrimaryPressed = true; _trails.Step(press);
            var release = frame; release.PrimaryReleased = true; _trails.Step(release);
        }

        ChairliftCo.Core.Trails.BuiltTrail DrawTrail(params MapPoint[] points)
        {
            _trails.Activate();
            _trails.Step(default);
            foreach (var p in points) DrawTo(p);
            var trail = _trails.TryConfirm();
            Assert.IsNotNull(trail, _trails.LastConfirmMessage);
            return trail;
        }

        BuiltLift BuildLift(MapPoint lower, MapPoint upper)
        {
            Start();
            Click(lower);
            Click(upper);
            var lift = _tool.TryBuild();
            Assert.IsNotNull(lift, _tool.LastBuildMessage);
            return lift;
        }

        void AssertJoined(ChairliftCo.Core.Trails.BuiltTrail trail, BuiltLift lift)
        {
            Assert.AreEqual((lift.Id, true), (trail.Start.LiftId, trail.Start.IsUpperStation), trail.Name + "'s top: " + trail.Start.Kind);
            Assert.AreEqual((lift.Id, false), (trail.End.LiftId, trail.End.IsUpperStation), trail.Name + "'s bottom: " + trail.End.Kind);
            StringAssert.DoesNotContain("none yet", ChairliftCo.Core.Trails.LiftLoops.Describe(lift, _trails.Network));
        }

        [Test]
        public void ATrailBuiltFirst_IsJoined_WhenALiftComesToStandNearItsEnds()
        {
            _trails.Funds = _tool.Funds = new Funds(0, unlimited: true);
            var trail = DrawTrail(Off(FreeUpper, 32, -4), Off(FreeLower, 90, 110), Off(FreeLower, 32, 4));
            var lift = BuildLift(FreeLower, FreeUpper);
            Assert.Less(Away(lift.Lower.Center, FreeLower), 1.0, "it stands where it was put");
            AssertJoined(trail, lift);

            // The snow is packed and no tree is left between the two.
            _tool.UpdateBuiltVisuals();
            CollectionAssert.IsSubsetOf(new[] { BuiltLift.ClearingName(1) + " upper to Trail 1", BuiltLift.ClearingName(1) + " lower to Trail 1" }, _view.Groomed.Names);
            var between = Mid(trail.End.Point, lift.Lower.Nearest(trail.End.Point));
            Assert.IsFalse(_forest.Trees.Any(t => Away(new MapPoint(t.Position.East, t.Position.North), between) < 8.0));

            // Without the lift the ends are free, and the next one there takes them.
            Assert.IsNull(lift.Operation.RemoveBlocker);
            _tool.RemoveLift(lift.Id);
            Assert.IsTrue(trail.Start.IsFree && trail.End.IsFree);
            _tool.UpdateBuiltVisuals();
            Assert.IsFalse(_view.Groomed.Names.Any(n => n.Contains(" to ")));
            AssertJoined(trail, BuildLift(FreeLower, FreeUpper));
        }

        [Test]
        public void ATerminal_IsDrawnOntoTheEndOfATrail_AlsoFromTheTrailItself()
        {
            _trails.Funds = _tool.Funds = new Funds(0, unlimited: true);
            var trail = DrawTrail(FreeUpper, Off(FreeLower, 90, 110), FreeLower);
            Start();
            Hover(Off(FreeLower, -10, -5));
            Assert.AreEqual(trail.End.Point, _tool.Candidate.Value, "a few steps from the trail's bottom");
            CollectionAssert.AreEqual(new[] { trail }, _tool.TrailsAt(TerminalEnd.Lower));
            Hover(Off(FreeLower, -40, -30));
            Assert.Greater(Away(trail.End.Point, _tool.Candidate.Value), 45.0, "too far off to be drawn in");

            // On the trail, where no terminal can stand, it goes to the bottom as well.
            var on = trail.Centerline.Last(p => Away(p, trail.End.Point) > 28.0);
            Click(on);
            Assert.AreEqual(trail.End.Point, _tool.Proposal.Lower);
            Click(Off(FreeUpper, 6, 9));
            Assert.AreEqual(trail.Start.Point, _tool.Proposal.Upper);
            var lift = _tool.TryBuild();
            Assert.IsNotNull(lift, _tool.LastBuildMessage);
            AssertJoined(trail, lift);
        }

        [Test]
        public void ATrail_IsDrawnToTheStationsNearItsEnds_ButNotInItsMiddle()
        {
            _trails.Funds = _tool.Funds = new Funds(0, unlimited: true);
            var lift = BuildLift(FreeLower, FreeUpper);
            _trails.Activate();
            _trails.Step(default);
            DrawTo(Off(FreeUpper, 42, 2)); // 34 m from the station
            Assert.AreEqual(LiftStationReach.ApronMeters, lift.Upper.DistanceTo(_trails.Draft.Points[0]), 0.01, "at the snow around the top station");

            // A point near the bottom station is an end only until the next one.
            var beside = Off(FreeLower, 36, 60);
            DrawTo(Off(FreeLower, 90, 130));
            DrawTo(beside);
            Assert.AreEqual(3, _trails.Draft.Count);
            var near = Off(FreeLower, 38, 14);
            DrawTo(near);
            Assert.AreEqual(LiftStationReach.ApronMeters, lift.Lower.DistanceTo(_trails.Draft.Points[3]), 0.01);
            Assert.AreEqual((lift.Id, false), (_trails.DraftFinish.Value.LiftId, _trails.DraftFinish.Value.IsUpperStation));
            Assert.AreEqual("Lift 1 bottom station", _trails.JoinsAt(near, start: false));
            DrawTo(Off(FreeLower, 60, -60));
            Assert.Less(Away(near, _trails.Draft.Points[3]), 1.0, "back where it was put");
            Assert.AreEqual(ChairliftCo.Core.Trails.TrailEndKind.Open, _trails.DraftFinish.Value.Kind);
            _trails.Undo();
            Assert.AreEqual(4, _trails.Draft.Count);
            Assert.AreEqual(LiftStationReach.ApronMeters, lift.Lower.DistanceTo(_trails.Draft.Points[3]), 0.01, "the end again");

            var trail = _trails.TryConfirm();
            Assert.IsNotNull(trail, _trails.LastConfirmMessage);
            AssertJoined(trail, lift);
        }

        [Test]
        public void AGameSavedBeforeTheEndsWereJoined_HasThemJoinedWhenItIsLoaded()
        {
            _trails.Funds = _tool.Funds = new Funds(0, unlimited: true);
            var lift = BuildLift(FreeLower, FreeUpper);
            DrawTrail(Off(FreeUpper, 14, -2), Off(FreeLower, 90, 110), Off(FreeLower, 14, 2));
            var state = _trails.Network.Capture();
            for (int i = 0; i < 2; i++)
            {
                ref var end = ref (i == 0 ? ref state.Trails[0].Start : ref state.Trails[0].End);
                (end.Kind, end.LiftId, end.UpperStation, end.Station) = (ChairliftCo.Core.Trails.TrailEndKind.Open, 0, false, null);
            }

            _trails.Restore(state);
            AssertJoined(_trails.BuiltTrails.Single(), lift);
        }
    }

    static class RendererTestExtensions
    {
        /// <summary>Alpha of the _Color in a renderer's property block.</summary>
        public static float GetPropertyBlockColor(this Renderer renderer)
        {
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            return block.GetColor("_Color").a;
        }
    }
}
