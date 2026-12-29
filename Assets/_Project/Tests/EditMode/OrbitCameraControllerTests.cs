using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Viewing;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 1.7: the controller drives the camera transform from the rig.</summary>
    public class OrbitCameraControllerTests
    {
        GameObject _terrainObject;
        GameObject _cameraObject;
        TerrainView _view;
        OrbitCameraController _controller;

        [SetUp]
        public void SetUp()
        {
            _terrainObject = new GameObject("Terrain (camera test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _cameraObject = new GameObject("Camera (camera test)");
            _cameraObject.AddComponent<Camera>();
            _controller = _cameraObject.AddComponent<OrbitCameraController>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
            if (_screen != null) Object.DestroyImmediate(_screen);
        }

        [Test]
        public void WithoutTerrain_TheRigWaits()
        {
            Assert.IsFalse(_controller.EnsureRig());
            _controller.Terrain = _view; // not built yet
            Assert.IsFalse(_controller.EnsureRig());
            Assert.IsNull(_controller.Rig);
            Assert.IsNaN(_controller.GroundHeight(0, 0));
        }

        [Test]
        public void HomeView_LooksDownAtTheMountainFromTheSouth()
        {
            _view.Generate();
            _controller.Terrain = _view;
            Assert.IsTrue(_controller.EnsureRig());

            var pose = _controller.Rig.Pose;
            var expectedFocus = MapFrame.Default.MapToWorld(new MapPoint(1000, 900), _view.Query.HeightAt(new MapPoint(1000, 900)));
            Assert.AreEqual(expectedFocus.Y, pose.Focus.Y, 1e-6);
            Assert.AreEqual(0.0, pose.YawDegrees);
            Assert.AreEqual(40.0, pose.PitchDegrees);
            Assert.AreEqual(2000.0, pose.Distance);
            AssertTransformMatches(pose);
            Assert.Less(_cameraObject.transform.position.z, 0f, "camera south of the map center");
            Assert.Greater(_cameraObject.transform.position.y, 1100f, "camera above the summit");
        }

        [Test]
        public void Apply_MovesTheCamera_AndResetReturnsHome()
        {
            _view.Build(HeightField.Flat(MapFrame.Default, 400f));
            _controller.Terrain = _view;
            _controller.EnsureRig();
            var home = _controller.Rig.Pose;

            _controller.Apply(new CameraInput { PanRightMeters = 100, YawDegrees = 45, PitchDegrees = 10, ZoomFactor = 0.5 });
            Assert.AreNotEqual(home, _controller.Rig.Pose);
            AssertTransformMatches(_controller.Rig.Pose);

            _controller.Apply(new CameraInput { Reset = true });
            Assert.AreEqual(home, _controller.Rig.Pose);
            AssertTransformMatches(home);
        }

        [Test]
        public void GroundHeight_ComesFromTheDisplayedTerrain()
        {
            _view.Build(HeightField.Flat(MapFrame.Default, 432f));
            _controller.Terrain = _view;
            Assert.AreEqual(432.0, _controller.GroundHeight(-1000, 1000));
            Assert.IsNaN(_controller.GroundHeight(1000.5, 0), "off the map");
        }

        // Pointer (D110). The camera draws into a texture, so the screen has a known size.

        RenderTexture _screen;

        OrbitCameraController OnScreen(int width, int height)
        {
            var camera = _cameraObject.GetComponent<Camera>();
            camera.targetTexture = null;
            if (_screen != null) Object.DestroyImmediate(_screen);
            _screen = new RenderTexture(width, height, 0);
            camera.targetTexture = _screen;
            camera.farClipPlane = 8000f;
            _controller.Terrain = _view;
            Assert.IsTrue(_controller.EnsureRig());
            return _controller;
        }

        /// <summary>One frame with the pointer at a place; both buttons up leaves it hovering.</summary>
        void Frame(Vector2 at, bool pressed = false, bool drags = false, bool turns = false, CameraInput input = default)
        {
            _controller.Steer(new CameraPointer { Position = at, Pressed = pressed, Drags = drags, Turns = turns }, ref input);
            _controller.Apply(input);
        }

        void Drag(Vector2 from, Vector2 to, int frames, bool turns = false)
        {
            Frame(from, true, !turns, turns);
            for (int i = 1; i <= frames; i++) Frame(Vector2.Lerp(from, to, i / (float)frames), false, !turns, turns);
        }

        Vector3 GroundAt(Vector2 pixel)
        {
            var ray = _cameraObject.GetComponent<Camera>().ScreenPointToRay(pixel);
            Assert.IsTrue(_view.Picker.TryRaycast(new Vector3d(ray.origin.x, ray.origin.y, ray.origin.z), new Vector3d(ray.direction.x, ray.direction.y, ray.direction.z), 9000, out var hit));
            return new Vector3((float)hit.X, (float)hit.Y, (float)hit.Z);
        }

        [Test]
        public void Drag_KeepsTheSameSnowUnderThePointer_OnAnyScreen()
        {
            _view.Generate();
            foreach (var (width, height) in new[] { (1920, 1080), (3024, 1898) }) // the second is the owner's Mac
            {
                OnScreen(width, height);
                foreach (var (from, to) in new[] { (new Vector2(0.4f, 0.3f), new Vector2(0.65f, 0.3f)), (new Vector2(0.5f, 0.55f), new Vector2(0.45f, 0.25f)), (new Vector2(0.6f, 0.2f), new Vector2(0.4f, 0.4f)) })
                {
                    _controller.Apply(new CameraInput { Reset = true });
                    Vector2 a = Vector2.Scale(from, new Vector2(width, height)), b = Vector2.Scale(to, new Vector2(width, height));
                    var held = GroundAt(a);
                    var focus = _controller.Rig.Pose.Focus;
                    Drag(a, b, 25);
                    Vector2 now = _cameraObject.GetComponent<Camera>().WorldToScreenPoint(held);
                    Assert.Less(Vector2.Distance(b, now), 0.004f * height, $"{width}x{height}: held at {a}, pointer now at {b}, the snow at {now}");
                    Assert.Greater((_controller.Rig.Pose.Focus - focus).Length, 200, "the map really moved");
                }
            }
        }

        [Test]
        public void Turning_GoesByTheShareOfTheScreen_AndAcrossAllOfItIsAboutHalfRound()
        {
            _view.Build(HeightField.Flat(MapFrame.Default, 400f));
            foreach (var (width, height) in new[] { (1280, 720), (1920, 1080), (3840, 2160) })
            {
                OnScreen(width, height);
                _controller.Apply(new CameraInput { Reset = true });
                Drag(new Vector2(0, height / 2f), new Vector2(width, height / 2f), 30, turns: true);
                Assert.That(_controller.Rig.Pose.YawDegrees, Is.InRange(170.0, 210.0));
                Assert.AreEqual(40.0, _controller.Rig.Pose.PitchDegrees, 1e-6);

                double pitch = _controller.Rig.Pose.PitchDegrees;
                Drag(new Vector2(width / 2f, height * 0.4f), new Vector2(width / 2f, height * 0.6f), 10, turns: true);
                Assert.AreEqual(pitch + 18.0, _controller.Rig.Pose.PitchDegrees, 0.1);
            }
        }

        [Test]
        public void APress_LooksLikeADragOnlyOnceThePointerHasMoved_AndEndsWithTheButton()
        {
            _view.Build(HeightField.Flat(MapFrame.Default, 400f));
            OnScreen(1920, 1080);
            var at = new Vector2(900, 500);
            Frame(at, true, drags: true);
            Assert.IsFalse(_controller.Dragging, "a press may still be a click");
            Frame(at + new Vector2(2, 0), drags: true);
            Assert.IsFalse(_controller.Dragging);
            Frame(at + new Vector2(9, 0), drags: true);
            Assert.IsTrue(_controller.Dragging);
            Frame(at, drags: true);
            Assert.IsTrue(_controller.Dragging, "also back where it began");
            Frame(at);
            Assert.IsFalse(_controller.Dragging, "the button is up");

            Frame(at, true, turns: true);
            Frame(at + new Vector2(0, 30), turns: true);
            Assert.IsTrue(_controller.Turning && !_controller.Dragging);
        }

        [Test]
        public void ALostPointer_HoldsNothing_UntilAButtonGoesDownAgain()
        {
            _view.Build(HeightField.Flat(MapFrame.Default, 400f));
            OnScreen(1920, 1080);
            Drag(new Vector2(900, 500), new Vector2(1000, 500), 5);
            var pose = _controller.Rig.Pose;
            _controller.LetGo(); // another window came to the front
            Frame(new Vector2(200, 900), drags: true);
            Assert.AreEqual(pose, _controller.Rig.Pose, "coming back with the button down does not fling the map");
            Assert.IsFalse(_controller.Dragging);
            Drag(new Vector2(900, 500), new Vector2(1000, 500), 5);
            Assert.AreNotEqual(pose, _controller.Rig.Pose);
        }

        [Test]
        public void Drag_BegunOnTheInterface_LeavesTheMapAlone()
        {
            _view.Build(HeightField.Flat(MapFrame.Default, 400f));
            OnScreen(1920, 1080);
            var former = ChairliftCo.Runtime.Inspection.UiFocus.Covers;
            try
            {
                ChairliftCo.Runtime.Inspection.UiFocus.Covers = at => at.x < 400;
                var pose = _controller.Rig.Pose;
                Drag(new Vector2(300, 500), new Vector2(1000, 600), 5);
                Assert.AreEqual(pose, _controller.Rig.Pose);
                Drag(new Vector2(1000, 600), new Vector2(300, 500), 5);
                Assert.AreNotEqual(pose, _controller.Rig.Pose, "begun on the map, it goes on over the interface");
            }
            finally
            {
                ChairliftCo.Runtime.Inspection.UiFocus.Covers = former;
            }
        }

        [Test]
        public void TurningWithKeysWhileDragging_TakesHoldAnew()
        {
            _view.Build(HeightField.Flat(MapFrame.Default, 400f));
            OnScreen(1920, 1080);
            Drag(new Vector2(700, 500), new Vector2(900, 500), 5);
            Frame(new Vector2(900, 500), drags: true, input: new CameraInput { YawDegrees = 40, ZoomFactor = 0.5 });
            var held = GroundAt(new Vector2(900, 500));
            for (int i = 1; i <= 10; i++) Frame(new Vector2(900 + 30 * i, 500 - 10 * i), drags: true);
            Vector2 now = _cameraObject.GetComponent<Camera>().WorldToScreenPoint(held);
            Assert.Less(Vector2.Distance(new Vector2(1200, 400), now), 2f);
        }

        [Test]
        public void ANotchOfTheWheel_OnWindows_CountsForAShortSwipe()
        {
            Assert.AreEqual(120f, OrbitCameraController.Swipe(1f, RuntimePlatform.WindowsPlayer));
            Assert.AreEqual(-7.5f, OrbitCameraController.Swipe(-7.5f, RuntimePlatform.OSXPlayer), "pixels of a swipe on a Mac");
        }

        void AssertTransformMatches(CameraPose pose)
        {
            var t = _cameraObject.transform;
            var p = pose.Position;
            Assert.AreEqual((float)p.X, t.position.x, 1e-2f);
            Assert.AreEqual((float)p.Y, t.position.y, 1e-2f);
            Assert.AreEqual((float)p.Z, t.position.z, 1e-2f);

            var f = pose.Forward;
            Assert.AreEqual((float)f.X, t.forward.x, 1e-4f);
            Assert.AreEqual((float)f.Y, t.forward.y, 1e-4f);
            Assert.AreEqual((float)f.Z, t.forward.z, 1e-4f);
        }
    }
}
