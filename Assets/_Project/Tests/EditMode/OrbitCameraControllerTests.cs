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
