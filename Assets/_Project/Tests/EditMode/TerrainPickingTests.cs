using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Viewing;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.1: the shared terrain picker (Core).</summary>
    public class TerrainPickerTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static readonly GeneratedMountain Mountain = MountainGenerator.Generate(Frame, new MountainSettings());
        static readonly TerrainQuery MountainQuery = new TerrainQuery(Mountain.Field);

        static HeightField Plane(double gradientEast, double gradientNorth, double baseHeight = 600.0)
        {
            var field = new HeightField(Frame, 0f);
            for (int i = 0; i < field.SampleCount; i++)
            {
                var p = Frame.SampleToMap(Frame.FromIndex(i));
                field.SetAtIndex(i, (float)(baseHeight + gradientEast * p.East + gradientNorth * p.North));
            }

            return field;
        }

        static TerrainPick PickDown(TerrainPicker picker, MapPoint point, ExclusionMask mask = null)
        {
            var world = Frame.MapToWorld(point, 3000.0);
            return picker.Pick(new Vector3d(world.X, world.Y, world.Z), new Vector3d(0, -1, 0), 5000.0, mask);
        }

        [Test]
        public void Plane_PickGivesPointElevationNormalAndSlope()
        {
            var query = new TerrainQuery(Plane(0.25, -0.1));
            var picker = new TerrainPicker(query, 8.0);
            var point = new MapPoint(731.3, 1250.7);

            var pick = PickDown(picker, point);

            Assert.IsTrue(pick.IsValid);
            Assert.AreEqual(PickFailure.None, pick.Failure);
            Assert.AreEqual(point.East, pick.Point.East, 1e-9);
            Assert.AreEqual(point.North, pick.Point.North, 1e-9);
            Assert.AreEqual(query.HeightAt(point), pick.Elevation, 1e-9);
            Assert.AreEqual(pick.Elevation, pick.World.Y, 1e-9);
            Assert.AreEqual(point.East - Frame.HalfSizeMeters, pick.World.X, 1e-9);
            Assert.AreEqual(point.North - Frame.HalfSizeMeters, pick.World.Z, 1e-9);

            var expectedNormal = new Vector3d(-0.25, 1, 0.1).Normalized();
            Assert.AreEqual(expectedNormal.X, pick.Normal.X, 1e-5);
            Assert.AreEqual(expectedNormal.Y, pick.Normal.Y, 1e-5);
            Assert.AreEqual(expectedNormal.Z, pick.Normal.Z, 1e-5);

            double expectedSlope = Math.Atan(Math.Sqrt(0.25 * 0.25 + 0.1 * 0.1)) * 180.0 / Math.PI;
            Assert.AreEqual(expectedSlope, pick.SlopeDegrees, 0.01);
            Assert.AreEqual(expectedSlope, pick.SurfaceSlopeDegrees, 0.01);
            Assert.AreEqual(LandUse.Open, pick.Land);
            Assert.IsNull(pick.ZoneName);
        }

        [Test]
        public void Mountain_ObliqueRaysLandOnTheRenderedSurface()
        {
            var picker = new TerrainPicker(MountainQuery, 8.0);
            var random = new Core.Randomness.DeterministicRandom(31);
            int hits = 0;
            for (int i = 0; i < 200; i++)
            {
                // Camera-like rays from a ring around and above the mountain toward random map points.
                double yaw = random.Range(0.0, 2.0 * Math.PI);
                var origin = new Vector3d(Math.Sin(yaw) * 1800.0, random.Range(1300.0, 2200.0), -Math.Cos(yaw) * 1800.0);
                var target = Frame.MapToWorld(new MapPoint(random.Range(100.0, 1900.0), random.Range(100.0, 1900.0)), 500.0);
                var pick = picker.Pick(origin, new Vector3d(target.X, target.Y, target.Z) - origin, 8000.0);
                if (!pick.IsValid) continue;
                hits++;
                Assert.AreEqual(MountainQuery.HeightAt(pick.Point), pick.World.Y, 0.01, "hit lies on the surface");
                Assert.AreEqual(pick.Elevation, pick.World.Y, 0.01);
                Assert.AreEqual(1.0, pick.Normal.Length, 1e-9);
                Assert.Greater(pick.Normal.Y, 0.0);
            }

            Assert.Greater(hits, 150);
        }

        [Test]
        public void Mountain_SummitRidgeAndValley_PickTheExactHeight()
        {
            var picker = new TerrainPicker(MountainQuery, 8.0);
            var points = new[]
            {
                Mountain.Summit,
                Mountain.RidgeEnds[0],
                Mountain.BaseSite.Pad.Center,
                new MapPoint(1500.0, 300.0),
            };
            foreach (var point in points)
            {
                var pick = PickDown(picker, point);
                Assert.IsTrue(pick.IsValid, $"{point}");
                Assert.AreEqual(MountainQuery.HeightAt(point), pick.Elevation, 1e-6, $"{point}");
                Assert.AreEqual(point.East, pick.Point.East, 1e-6);
                Assert.AreEqual(point.North, pick.Point.North, 1e-6);
                var inspection = TerrainInspector.Inspect(MountainQuery, point, 8.0);
                Assert.AreEqual(inspection.Sample, pick.Inspection.Sample);
                Assert.AreEqual(inspection.Slope.InclinationDegrees, pick.SlopeDegrees);
            }
        }

        [Test]
        public void Normal_MatchesTheTriangleUnderThePoint()
        {
            // Finite differences inside each triangle of a few cells on the real mountain.
            var random = new Core.Randomness.DeterministicRandom(7);
            for (int n = 0; n < 100; n++)
            {
                int i = (int)random.Range(1.0, 498.0), j = (int)random.Range(1.0, 498.0);
                foreach (var (fx, fy) in new[] { (0.2, 0.3), (0.7, 0.6) })
                {
                    var p = new MapPoint((i + fx) * 4.0, (j + fy) * 4.0);
                    const double d = 0.05;
                    double h = MountainQuery.HeightAt(p);
                    double ge = (MountainQuery.HeightAt(new MapPoint(p.East + d, p.North)) - h) / d;
                    double gn = (MountainQuery.HeightAt(new MapPoint(p.East, p.North + d)) - h) / d;
                    var expected = new Vector3d(-ge, 1, -gn).Normalized();
                    var normal = MountainQuery.SurfaceNormalAt(p);
                    Assert.AreEqual(expected.X, normal.X, 1e-6, $"{p}");
                    Assert.AreEqual(expected.Y, normal.Y, 1e-6, $"{p}");
                    Assert.AreEqual(expected.Z, normal.Z, 1e-6, $"{p}");
                }
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => MountainQuery.SurfaceNormalAt(new MapPoint(-1, 5)));
        }

        [Test]
        public void ChunkBorder_IsContinuous()
        {
            // Chunks are 200 m (50 intervals); picking works on the height field, so a border is not special.
            var picker = new TerrainPicker(MountainQuery, 8.0);
            foreach (double east in new[] { 200.0, 600.0, 1000.0 })
            {
                var left = PickDown(picker, new MapPoint(east - 0.001, 777.0));
                var on = PickDown(picker, new MapPoint(east, 777.0));
                var right = PickDown(picker, new MapPoint(east + 0.001, 777.0));
                Assert.IsTrue(left.IsValid && on.IsValid && right.IsValid);
                Assert.AreEqual(on.Elevation, left.Elevation, 0.01);
                Assert.AreEqual(on.Elevation, right.Elevation, 0.01);
            }
        }

        [Test]
        public void MapBorder_SkyAndBeyondFarDistance_AreExplicitMisses()
        {
            var picker = new TerrainPicker(MountainQuery, 8.0);
            Assert.IsTrue(PickDown(picker, new MapPoint(1999.9, 500)).IsValid, "just inside the east edge");
            Assert.IsTrue(PickDown(picker, new MapPoint(0.0, 0.0)).IsValid, "on the south-west corner");

            var outside = PickDown(picker, new MapPoint(2001.0, 500));
            Assert.IsFalse(outside.IsValid);
            Assert.AreEqual(PickFailure.Miss, outside.Failure);
            Assert.IsNaN(outside.Elevation);

            var sky = picker.Pick(new Vector3d(0, 1500, -1500), new Vector3d(0, 0.3, 1), 8000.0);
            Assert.AreEqual(PickFailure.Miss, sky.Failure);

            var outward = picker.Pick(new Vector3d(1100, 1500, 0), new Vector3d(1, -0.2, 0), 8000.0);
            Assert.AreEqual(PickFailure.Miss, outward.Failure, "past the east edge, away from the map");

            var tooShort = picker.Pick(new Vector3d(0, 3000, 0), new Vector3d(0, -1, 0), 100.0);
            Assert.AreEqual(PickFailure.Miss, tooShort.Failure);

            Assert.Throws<ArgumentOutOfRangeException>(() => TerrainPick.Invalid(PickFailure.None));
        }

        [Test]
        public void ProtectedLand_IsStillAValidPick()
        {
            var picker = new TerrainPicker(MountainQuery, 8.0);
            var sites = StarterSites.Plan(Mountain);
            var mask = sites.ToMask();
            mask.Add(ExclusionZone.Rect("Test clearing", ExclusionKind.Clearing, MapRect.FromCenter(new MapPoint(300, 1500), 40, 40), 5));

            var pad = PickDown(picker, Mountain.BaseSite.Pad.Center, mask);
            Assert.IsTrue(pad.IsValid);
            Assert.AreEqual(LandUse.Protected, pad.Land);
            Assert.AreEqual(StarterSites.BasePadZone, pad.ZoneName);
            Assert.IsTrue(pad.IsOnProtectedLand);

            var cleared = PickDown(picker, new MapPoint(300, 1500), mask);
            Assert.AreEqual(LandUse.Cleared, cleared.Land);
            Assert.IsFalse(cleared.IsOnProtectedLand);

            var open = PickDown(picker, new MapPoint(1700, 1700), mask);
            Assert.AreEqual(LandUse.Open, open.Land);
            Assert.IsFalse(TerrainPick.Invalid(PickFailure.Miss).IsOnProtectedLand);
        }
    }

    /// <summary>Step 3.1: construction input test mode, driven frame by frame through <see cref="TerrainPickingMode.Step"/>.</summary>
    public class TerrainPickingModeTests
    {
        const int Width = 640, Height = 480;
        static readonly Vector2 Center = new Vector2(Width / 2f, Height / 2f);

        GameObject _terrainObject;
        GameObject _cameraObject;
        TerrainView _view;
        Camera _camera;
        RenderTexture _target;
        OrbitCameraController _controller;
        TerrainPickingMode _mode;

        [SetUp]
        public void SetUp()
        {
            _terrainObject = new GameObject("Terrain (picking test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _view.Generate();
            _cameraObject = new GameObject("Camera (picking test)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;
            _controller = _cameraObject.AddComponent<OrbitCameraController>();
            _controller.Terrain = _view;
            _controller.EnsureRig();
            _mode = _terrainObject.AddComponent<TerrainPickingMode>();
            _mode.Terrain = _view;
            _mode.ViewCamera = _camera;
        }

        [TearDown]
        public void TearDown()
        {
            _mode.DestroyMarkers();
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
        }

        static PointerFrame Press(Vector2 p) { var f = PointerFrame.At(p); f.PrimaryPressed = true; return f; }
        static PointerFrame Release(Vector2 p) { var f = PointerFrame.At(p); f.PrimaryReleased = true; return f; }

        void Click(Vector2 p)
        {
            _mode.Step(Press(p));
            _mode.Step(Release(p));
        }

        static readonly Vector2 Sky = new Vector2(Width / 2f, Height - 2f);

        /// <summary>Tilts to the lowest pitch so the top of the view shows sky (the center still looks at the focus).</summary>
        void LookTowardTheHorizon() => _controller.Apply(new CameraInput { PitchDegrees = -90 });

        [Test]
        public void Hover_FollowsThePointer_AndClickSelects()
        {
            _mode.Step(PointerFrame.At(Center));
            Assert.IsTrue(_mode.Hover.IsValid);
            Assert.IsFalse(_mode.HasSelection, "hover alone selects nothing");

            Click(Center);
            Assert.IsTrue(_mode.HasSelection);
            var selected = _mode.Selection.Point;
            Assert.AreEqual(_mode.Hover.Point, selected);

            // Hover and selection are separate: moving the pointer changes only hover.
            _mode.Step(PointerFrame.At(Center + new Vector2(80, -60)));
            Assert.AreNotEqual(selected, _mode.Hover.Point);
            Assert.AreEqual(selected, _mode.Selection.Point);
        }

        [Test]
        public void HoverMiss_IsInvalid_NeverStale()
        {
            LookTowardTheHorizon();
            _mode.Step(PointerFrame.At(Center));
            Assert.IsTrue(_mode.Hover.IsValid);

            _mode.Step(PointerFrame.At(Sky));
            Assert.IsFalse(_mode.Hover.IsValid);
            Assert.AreEqual(PickFailure.Miss, _mode.Hover.Failure);

            _mode.Step(default); // pointer left the view
            Assert.AreEqual(PickFailure.Miss, _mode.Hover.Failure);
        }

        [Test]
        public void InvalidClick_CreatesNoSelection_AndKeepsAnExistingOne()
        {
            LookTowardTheHorizon();
            Click(Sky);
            Assert.IsFalse(_mode.HasSelection);

            Click(Center);
            var selected = _mode.Selection.Point;
            Click(Sky);
            Assert.IsTrue(_mode.HasSelection);
            Assert.AreEqual(selected, _mode.Selection.Point);
        }

        [Test]
        public void Drag_DoesNotSelect_ButASmallWobbleDoes()
        {
            _mode.Step(Press(Center));
            _mode.Step(PointerFrame.At(Center + new Vector2(40, 0)));
            _mode.Step(Release(Center)); // dragged away and back: still a drag
            Assert.IsFalse(_mode.HasSelection);

            _mode.Step(Press(Center));
            _mode.Step(Release(Center + new Vector2(3, 2)));
            Assert.IsTrue(_mode.HasSelection);
        }

        [Test]
        public void AltClick_OrbitsAndDoesNotSelect()
        {
            var press = Press(Center);
            press.CameraModifier = true;
            _mode.Step(press);
            _mode.Step(Release(Center));
            Assert.IsFalse(_mode.HasSelection);
        }

        [Test]
        public void Ui_BlocksHoverAndSelection()
        {
            var press = Press(Center);
            press.OverUi = true;
            _mode.Step(press);
            Assert.AreEqual(PickFailure.BlockedByUi, _mode.Hover.Failure);
            _mode.Step(Release(Center));
            Assert.IsFalse(_mode.HasSelection, "a press that began over UI is not a terrain click");

            _mode.Step(Press(Center));
            var release = Release(Center);
            release.OverUi = true;
            _mode.Step(release);
            Assert.IsFalse(_mode.HasSelection, "a release over UI is not a terrain click");
        }

        [Test]
        public void InspectionPanel_BlocksPointerOnlyWhereItIsShown()
        {
            var panel = _terrainObject.AddComponent<TerrainInspectionPanel>();
            _mode.Panel = panel;
            var area = TerrainInspectionPanel.PanelArea;
            var inside = new Vector2(area.x + 20f, Height - (area.y + 20f)); // screen origin is bottom-left
            Assert.IsTrue(panel.BlocksPointer(inside, Height));
            Assert.IsFalse(panel.BlocksPointer(new Vector2(Width - 10f, 10f), Height));
            panel.ShowPanel = false;
            Assert.IsFalse(panel.BlocksPointer(inside, Height));
        }

        [Test]
        public void Escape_ClearsTheSelection()
        {
            int changes = 0;
            _mode.SelectionChanged += _ => changes++;
            Click(Center);
            Assert.IsTrue(_mode.HasSelection);

            _mode.Step(new PointerFrame { Position = Center, HasPointer = true, Cancel = true });
            Assert.IsFalse(_mode.HasSelection);
            Assert.IsTrue(_mode.Hover.IsValid, "Escape leaves hover alone");
            Assert.AreEqual(2, changes);
        }

        [Test]
        public void TerrainRebuild_ClearsTheSelection()
        {
            Click(Center);
            Assert.IsTrue(_mode.HasSelection);
            _view.Build(HeightField.Flat(MapFrame.Default, 400f));
            _mode.Step(PointerFrame.At(Center));
            Assert.IsFalse(_mode.HasSelection);
        }

        [Test]
        public void Hover_IsPickedAgainOnlyWhenSomethingChanges()
        {
            _mode.Step(PointerFrame.At(Center));
            int count = _mode.HoverPickCount;
            _mode.Step(PointerFrame.At(Center));
            _mode.Step(PointerFrame.At(Center));
            Assert.AreEqual(count, _mode.HoverPickCount, "nothing moved");

            _controller.Apply(new CameraInput { YawDegrees = 15 });
            _mode.Step(PointerFrame.At(Center));
            Assert.AreEqual(count + 1, _mode.HoverPickCount, "the camera moved");
        }

        [Test]
        public void RotationAndZoom_HitProjectsBackUnderThePointer()
        {
            var pointers = new[] { Center, new Vector2(100, 120), new Vector2(560, 90), new Vector2(320, 300) };
            int valid = 0;
            foreach (double yaw in new[] { 0.0, 90.0, 200.0 })
            foreach (double zoom in new[] { 0.15, 1.0, 1.8 })
            {
                _controller.Apply(new CameraInput { Reset = true });
                _controller.Apply(new CameraInput { YawDegrees = yaw, ZoomFactor = zoom });
                foreach (var pointer in pointers)
                {
                    _mode.Step(PointerFrame.At(pointer));
                    var hover = _mode.Hover;
                    if (!hover.IsValid) continue;
                    valid++;
                    var screen = _camera.WorldToScreenPoint(hover.World.ToVector3());
                    Assert.AreEqual(pointer.x, screen.x, 0.5, $"yaw {yaw} zoom {zoom} pointer {pointer}");
                    Assert.AreEqual(pointer.y, screen.y, 0.5, $"yaw {yaw} zoom {zoom} pointer {pointer}");
                    Assert.AreEqual(_view.Query.HeightAt(hover.Point), hover.World.Y, 0.01);
                }

                // The view center always looks at the rig's focus, which sits on the ground.
                _mode.Step(PointerFrame.At(Center));
                var focus = _controller.Rig.Pose.Focus;
                if (_mode.Hover.IsValid && (_mode.Hover.World - focus).Length < 5.0) valid++;
            }

            Assert.Greater(valid, 30);
        }

        [Test]
        public void Markers_FollowThePicks_AndCannotInterceptThem()
        {
            LookTowardTheHorizon();
            _mode.Step(PointerFrame.At(Center));
            _mode.UpdateMarkers();
            var markers = _mode.Markers;
            Assert.IsNotNull(markers);
            Assert.IsNotNull(markers.Material, "marker shader found");
            Assert.IsTrue(markers.Hover.activeSelf);
            Assert.IsFalse(markers.Selected.activeSelf);
            Assert.IsEmpty(markers.Root.GetComponentsInChildren<Collider>(true), "markers have no colliders");
            Assert.AreEqual(_mode.Hover.World.ToVector3().x, markers.Hover.transform.position.x, 2f);

            var before = _mode.Hover.Point;
            Click(Center);
            _mode.UpdateMarkers();
            Assert.IsTrue(markers.Selected.activeSelf);
            _mode.Invalidate();
            _mode.Step(PointerFrame.At(Center));
            Assert.AreEqual(before, _mode.Hover.Point, "a marker at the pointer does not change the pick");

            // Size follows camera distance so the marker reads at every zoom.
            float near, far;
            _controller.Apply(new CameraInput { ZoomFactor = 0.1 });
            _mode.Step(PointerFrame.At(Center)); _mode.UpdateMarkers();
            near = markers.Hover.transform.localScale.x;
            _controller.Apply(new CameraInput { ZoomFactor = 20 });
            _mode.Step(PointerFrame.At(Center)); _mode.UpdateMarkers();
            far = markers.Hover.transform.localScale.x;
            Assert.Greater(far, near * 3f);

            _mode.Step(PointerFrame.At(Sky)); _mode.UpdateMarkers();
            Assert.IsFalse(markers.Hover.activeSelf, "no hover marker on a miss");

            _mode.ShowMarkers = false;
            _mode.Step(PointerFrame.At(Center)); _mode.UpdateMarkers();
            Assert.IsFalse(markers.Hover.activeSelf);
            Assert.IsFalse(markers.Selected.activeSelf);
        }

        [Test]
        public void InspectionPanel_ShowsTheSamePointAsTheMode()
        {
            var panel = _terrainObject.AddComponent<TerrainInspectionPanel>();
            panel.Terrain = _view;
            panel.ViewCamera = _camera;
            _mode.Step(PointerFrame.At(Center));

            var inspected = panel.Pick(Center);
            Assert.IsTrue(inspected.HasValue);
            Assert.AreEqual(_mode.Hover.Inspection.Sample, inspected.Value.Sample);
            Assert.AreEqual(_mode.Hover.Inspection.SampleElevation, inspected.Value.SampleElevation);

            StringAssert.StartsWith("Selected  none", TerrainInspectionPanel.DescribePick("Selected ", _mode.Selection));
            Click(Center);
            var line = TerrainInspectionPanel.DescribePick("Selected ", _mode.Selection);
            StringAssert.Contains(" m ", line);
            StringAssert.EndsWith("open", line);
            Assert.AreEqual("Hover     over UI", TerrainInspectionPanel.DescribePick("Hover    ", TerrainPick.Invalid(PickFailure.BlockedByUi)));
        }
    }
}
