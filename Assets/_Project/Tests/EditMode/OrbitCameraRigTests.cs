using System;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 1.7: pan, rotate, zoom and reset without clipping (engine-free rig).</summary>
    public class OrbitCameraRigTests
    {
        const double Eps = 1e-6;
        static readonly Func<double, double, double> Flat400 = (x, z) => 400.0;

        static OrbitCameraRig FlatRig(CameraPose? home = null) =>
            new OrbitCameraRig(new OrbitCameraSettings(), Flat400, home ?? new CameraPose(new Vector3d(0, 400, 0), 0, 40, 500));

        static void AssertClose(Vector3d expected, Vector3d actual, double tolerance, string message = null)
        {
            Assert.AreEqual(expected.X, actual.X, tolerance, message);
            Assert.AreEqual(expected.Y, actual.Y, tolerance, message);
            Assert.AreEqual(expected.Z, actual.Z, tolerance, message);
        }

        static Vector3d Direction(Vector3d from, Vector3d to) => (to - from).Normalized();

        // Pose geometry

        [Test]
        public void Pose_MatchesUnityEulerConvention()
        {
            // Unity: Quaternion.Euler(pitch, yaw, 0) * forward = (sin yaw cos pitch, −sin pitch, cos yaw cos pitch).
            var north = new CameraPose(Vector3d.Zero, 0, 30, 100);
            AssertClose(new Vector3d(0, -0.5, Math.Sqrt(3) / 2), north.Forward, Eps);
            AssertClose(new Vector3d(0, 50, -100 * Math.Sqrt(3) / 2), north.Position, Eps, "camera behind (south of) and above the focus");

            var east = new CameraPose(Vector3d.Zero, 90, 30, 100);
            AssertClose(new Vector3d(Math.Sqrt(3) / 2, -0.5, 0), east.Forward, Eps);
        }

        // Pan

        [Test]
        public void Pan_MovesFocusRelativeToTheView_AndSettlesOnTheGround()
        {
            var rig = new OrbitCameraRig(new OrbitCameraSettings(), (x, z) => 400 + 0.1 * z, new CameraPose(new Vector3d(0, 400, 0), 90, 40, 500));

            rig.Pan(0, 100); // facing east: forward = +X
            AssertClose(new Vector3d(100, 400, 0), rig.Pose.Focus, Eps);

            rig.Pan(50, 0); // right of east-facing = south (−Z); ground there is 400 − 5
            AssertClose(new Vector3d(100, 395, -50), rig.Pose.Focus, Eps);
            Assert.AreEqual(90, rig.Pose.YawDegrees);
            Assert.AreEqual(500, rig.Pose.Distance);
        }

        [Test]
        public void Pan_KeepsTheFocusOnTheMap()
        {
            var rig = FlatRig();
            rig.Pan(5000, -5000);
            AssertClose(new Vector3d(1000, 400, -1000), rig.Pose.Focus, Eps);
        }

        [Test]
        public void Pan_FromAFocusInTheAir_ComesDownAlongTheWay_WithoutAJerk()
        {
            // Zooming toward the far side of a valley leaves the focus above its floor.
            Func<double, double, double> valley = (x, z) => 400 + Math.Abs(z) * 0.5;
            var rig = new OrbitCameraRig(new OrbitCameraSettings(), valley, new CameraPose(new Vector3d(0, 500, -200), 0, 40, 1000));
            rig.Zoom(0.5, new Vector3d(0, 500, 200));
            double air = rig.Pose.Focus.Y - valley(0, rig.Pose.Focus.Z);
            Assert.AreEqual(100, air, 1e-6, "the focus hangs over the floor of the valley");

            double before = rig.Position.Y;
            rig.Pan(1, 0);
            Assert.AreEqual(before, rig.Position.Y, 1.0, "a first small step drops the camera by little");
            for (int i = 0; i < 500; i++) rig.Pan(1, 0);
            Assert.AreEqual(400, rig.Pose.Focus.Y, 2.0, "after a way as long as the view the focus lies on the ground");
        }

        // Drag (D110)

        /// <summary>A line of sight right of and above the middle of the view, in shares of its depth.</summary>
        static Vector3d Sight(OrbitCameraRig rig, double right, double up)
        {
            Vector3d forward = rig.Pose.Forward, side = rig.GroundRight, top = Vector3d.Cross(forward, side);
            return (forward + side * right + top * up).Normalized();
        }

        static double DegreesBetween(Vector3d a, Vector3d b) => Math.Acos(Math.Max(-1.0, Math.Min(1.0, Vector3d.Dot(a, b)))) * (180.0 / Math.PI);

        /// <summary>Drags from one place of the view to another in steps; how far off the pointer what was held then is, in degrees.</summary>
        static double DragMiss(OrbitCameraRig rig, Func<double, double, double> ground, (double X, double Y) a, (double X, double Y) b, int steps)
        {
            Assert.IsTrue(TerrainRaycast.TryCast(rig.Position, Sight(rig, a.X, a.Y), ground, 9000, out var held));
            double reach = (held - rig.Position).Length;
            var from = Sight(rig, a.X, a.Y);
            for (int i = 1; i <= steps; i++)
            {
                double t = i / (double)steps;
                var to = Sight(rig, a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
                var pan = rig.PanToHold(from, to, ref reach);
                rig.Pan(pan.RightMeters, pan.ForwardMeters);
                from = to;
            }

            return DegreesBetween(Direction(rig.Position, held), from);
        }

        [Test]
        public void Drag_KeepsTheHeldGroundUnderThePointer_OnFlatGroundAndOnEverySlope()
        {
            foreach (var (east, north) in new[] { (0.0, 0.0), (0.4, 0.0), (-0.4, 0.0), (0.0, 0.5), (0.0, -0.3), (0.3, 0.3), (-0.25, 0.35) })
            foreach (double yaw in new[] { 0.0, 65.0, 180.0, 290.0 })
            foreach (double pitch in new[] { 35.0, 55.0, 80.0 })
            foreach (double distance in new[] { 60.0, 500.0 })
            {
                Func<double, double, double> ground = (x, z) => 700 + east * x + north * z;
                var rig = new OrbitCameraRig(new OrbitCameraSettings(), ground, new CameraPose(new Vector3d(0, 700, 0), yaw, pitch, distance));
                if (Math.Abs(rig.Pose.PitchDegrees - pitch) > 1e-9) continue; // the slope behind lifts the camera
                if (Vector3d.Dot(new Vector3d(-east, 1, -north).Normalized(), Sight(rig, 0, 0.1)) > -0.25) continue; // seen at too flat an angle
                foreach (var (a, b) in new[] { ((0.0, 0.0), (0.3, 0.0)), ((0.1, -0.2), (-0.3, 0.1)), ((-0.2, 0.1), (0.2, -0.2)) })
                {
                    double miss = DragMiss(rig, ground, a, b, 1);
                    Assert.Less(miss, 0.001, $"slope {east}/{north}, yaw {yaw}, pitch {pitch}, distance {distance}, {a} to {b}");
                    rig.Reset();
                }
            }
        }

        [Test]
        public void Drag_KeepsTheHeldGroundUnderThePointer_OnTheGeneratedMountain()
        {
            var query = new TerrainQuery(MountainGenerator.Generate(MapFrame.Default, new MountainSettings()).Field);
            Func<double, double, double> ground = (x, z) =>
                query.TryGetHeight(MapFrame.Default.WorldToMap(new WorldPosition(x, 0, z)), out double h) ? h : double.NaN;
            var random = new DeterministicRandom(109);
            var misses = new System.Collections.Generic.List<double>();
            for (int i = 0; i < 600; i++)
            {
                double x = random.Range(-500.0, 500.0), z = random.Range(-500.0, 500.0), distance = 80 * Math.Pow(15, random.Range(0.0, 1.0));
                var rig = new OrbitCameraRig(new OrbitCameraSettings(), ground,
                    new CameraPose(new Vector3d(x, ground(x, z), z), random.Range(0.0, 360.0), random.Range(35.0, 80.0), distance));
                double pitch = rig.Pose.PitchDegrees, far = rig.Pose.Distance;
                (double, double) a = (random.Range(-0.35, 0.35), random.Range(-0.3, 0.1)), b = (random.Range(-0.35, 0.35), random.Range(-0.3, 0.1));
                double miss = DragMiss(rig, ground, a, b, 20);
                var f = rig.Pose.Focus;
                if (Math.Abs(f.X) > 999 || Math.Abs(f.Z) > 999 || rig.Pose.PitchDegrees != pitch || rig.Pose.Distance != far) continue; // edge of the map, or lifted over a ridge
                misses.Add(miss);
            }

            misses.Sort();
            double Share(double share) => misses[(int)(share * (misses.Count - 1))];
            TestContext.WriteLine($"{misses.Count} drags; degrees off: half within {Share(0.5):0.00000}, 90 of 100 within {Share(0.9):0.0000}, 95 within {Share(0.95):0.000}, worst {Share(1):0.00}");
            Assert.Greater(misses.Count, 350);
            Assert.Less(Share(0.5), 0.001);
            Assert.Less(Share(0.9), 0.05, "nine of ten drags hold the snow to a pixel or two; the rest look along the slope");
        }

        [Test]
        public void Drag_NearTheHorizon_GoesOnSmoothly_AndNeverForMiles()
        {
            var rig = FlatRig(new CameraPose(new Vector3d(0, 400, 0), 0, 12, 500));
            double last = 0;
            for (double up = -0.4; up < 0.5; up += 0.01) // from well below the horizon to the sky
            {
                double reach = 500 / Math.Max(0.1, Math.Sin(12 * Math.PI / 180) - up);
                var pan = rig.PanToHold(Sight(rig, 0, up), Sight(rig, 0, up - 0.01), ref reach);
                Assert.Greater(pan.ForwardMeters, 0, $"pulled down the screen, the ground comes nearer ({up:0.00})");
                Assert.Less(pan.ForwardMeters, 500 * 15.0 * 0.01 * 1.2, $"and not for miles ({up:0.00})");
                Assert.That(double.IsNaN(reach) || reach > 0);
                last = pan.ForwardMeters;
            }

            Assert.Greater(last, 0);
        }

        [Test]
        public void Drag_AtTheEdgeOfTheMap_LetsTheGroundSlip()
        {
            var rig = FlatRig(new CameraPose(new Vector3d(990, 400, 0), 0, 40, 500));
            double reach = 500;
            var pan = rig.PanToHold(Sight(rig, 0.2, 0), Sight(rig, 0, 0), ref reach);
            Assert.Greater(pan.RightMeters, 10);
            Assert.IsNaN(reach, "the map ends: the pointer takes hold anew");
            rig.Pan(pan.RightMeters, pan.ForwardMeters);
            Assert.AreEqual(1000, rig.Pose.Focus.X, Eps);
        }

        // Rotate

        [Test]
        public void Rotate_WrapsYaw_ClampsPitch_AndOrbitsAroundTheFocus()
        {
            var rig = FlatRig();
            var focus = rig.Pose.Focus;

            rig.Rotate(-30, 0);
            Assert.AreEqual(330, rig.Pose.YawDegrees, Eps);
            rig.Rotate(400, 0);
            Assert.AreEqual(10, rig.Pose.YawDegrees, Eps);

            rig.Rotate(0, 100);
            Assert.AreEqual(85, rig.Pose.PitchDegrees, "pitch limited to 85°");
            rig.Rotate(0, -200);
            Assert.AreEqual(10, rig.Pose.PitchDegrees, "pitch limited to 10°");

            AssertClose(focus, rig.Pose.Focus, Eps, "rotation never moves the focus");
            Assert.AreEqual(500, (rig.Position - rig.Pose.Focus).Length, 1e-6, "camera stays at the orbit distance");
        }

        // Zoom

        [Test]
        public void Zoom_TowardATarget_KeepsItUnderThePointer()
        {
            var rig = FlatRig(new CameraPose(new Vector3d(0, 400, 0), 20, 45, 800));
            var target = new Vector3d(120, 400, 260);
            var before = Direction(rig.Position, target);

            rig.Zoom(0.5, target);

            Assert.AreEqual(400, rig.Pose.Distance, Eps);
            AssertClose(before, Direction(rig.Position, target), 1e-9, "target keeps its direction from the camera, so its screen position");
            Assert.AreEqual(20, rig.Pose.YawDegrees);
            Assert.AreEqual(45, rig.Pose.PitchDegrees);
        }

        [Test]
        public void Zoom_WithoutTarget_ChangesOnlyTheDistance_WithinLimits()
        {
            var rig = FlatRig();
            var focus = rig.Pose.Focus;

            rig.Zoom(2.0);
            Assert.AreEqual(1000, rig.Pose.Distance, Eps);
            rig.Zoom(1000.0);
            Assert.AreEqual(3500, rig.Pose.Distance, "max distance");
            rig.Zoom(1e-6);
            Assert.AreEqual(25, rig.Pose.Distance, "min distance");
            AssertClose(focus, rig.Pose.Focus, Eps);

            Assert.Throws<ArgumentOutOfRangeException>(() => rig.Zoom(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => rig.Zoom(double.NaN));
        }

        // Reset

        [Test]
        public void Reset_RestoresHomeAfterAnyMovement()
        {
            var home = new CameraPose(new Vector3d(10, 400, 20), 0, 40, 600);
            var rig = FlatRig(home);

            rig.Apply(new CameraInput { PanRightMeters = 300, PanForwardMeters = -80, YawDegrees = 123, PitchDegrees = 30, ZoomFactor = 0.2 });
            Assert.AreNotEqual(home, rig.Pose);

            rig.Apply(new CameraInput { Reset = true });
            Assert.AreEqual(home, rig.Pose);
        }

        [Test]
        public void Apply_RunsResetThenRotateThenPanThenZoom()
        {
            var rig = FlatRig(new CameraPose(new Vector3d(0, 400, 0), 0, 40, 500));
            rig.Apply(new CameraInput { Reset = true, YawDegrees = 90, PanForwardMeters = 100, ZoomFactor = 2 });

            AssertClose(new Vector3d(100, 400, 0), rig.Pose.Focus, Eps, "pan used the rotated (east-facing) view");
            Assert.AreEqual(1000, rig.Pose.Distance, Eps);
            Assert.IsTrue(new CameraInput().IsEmpty);
            Assert.IsTrue(new CameraInput { ZoomFactor = 1 }.IsEmpty);
        }

        // Clipping

        [Test]
        public void Camera_IsRaisedAboveAWallBehindIt()
        {
            // Flat ground with a 300 m plateau south of z = −100: a low camera south of the focus would be inside it.
            Func<double, double, double> ground = (x, z) => z < -100 ? 700.0 : 400.0;
            var rig = new OrbitCameraRig(new OrbitCameraSettings(), ground, new CameraPose(new Vector3d(0, 400, 0), 0, 15, 600));

            var camera = rig.Position;
            Assert.GreaterOrEqual(camera.Y, 700 + 6 - 1e-9, "camera clears the plateau by the ground clearance");
            AssertClose(new Vector3d(0, 400, 0), rig.Pose.Focus, Eps, "still looking at the same focus");
            Assert.Greater(rig.Pose.PitchDegrees, 15, "raising the camera steepens the view");
        }

        [Test]
        public void Camera_NeverClipsTheGeneratedMountain()
        {
            var field = MountainGenerator.Generate(MapFrame.Default, new MountainSettings()).Field;
            var query = new TerrainQuery(field);
            Func<double, double, double> ground = (x, z) =>
                query.TryGetHeight(MapFrame.Default.WorldToMap(new WorldPosition(x, 0, z)), out double h) ? h : double.NaN;

            var settings = new OrbitCameraSettings();
            var rig = new OrbitCameraRig(settings, ground, new CameraPose(new Vector3d(0, ground(0, -100), -100), 0, 40, 2000));
            var random = new DeterministicRandom(17);

            for (int i = 0; i < 3000; i++)
            {
                switch (random.Range(0, 5))
                {
                    case 0: rig.Pan(random.Range(-400.0, 400.0), random.Range(-400.0, 400.0)); break;
                    case 1: rig.Rotate(random.Range(-180.0, 180.0), random.Range(-90.0, 90.0)); break;
                    case 2:
                        var target = new Vector3d(random.Range(-1000.0, 1000.0), 0, random.Range(-1000.0, 1000.0));
                        rig.Zoom(random.Range(0.05, 3.0), new Vector3d(target.X, ground(target.X, target.Z), target.Z));
                        break;
                    case 3: rig.Zoom(random.Range(0.05, 3.0)); break;
                    default: if (random.Range(0, 10) == 0) rig.Reset(); break;
                }

                var p = rig.Position;
                double under = rig.GroundUnder(p.X, p.Z);
                if (!double.IsNaN(under))
                    Assert.GreaterOrEqual(p.Y, under + settings.GroundClearanceMeters - 1e-6, $"step {i}: camera clips the terrain at {rig.Pose}");

                var f = rig.Pose.Focus;
                Assert.That(f.X, Is.InRange(-1000.0, 1000.0));
                Assert.That(f.Z, Is.InRange(-1000.0, 1000.0));
                Assert.GreaterOrEqual(f.Y, ground(f.X, f.Z) - 1e-6, $"step {i}: focus below ground");
                Assert.That(rig.Pose.PitchDegrees, Is.InRange(settings.MinPitchDegrees, settings.MaxPitchDegrees));
            }
        }

        [Test]
        public void InvalidSettings_AreRejected()
        {
            var home = new CameraPose(Vector3d.Zero, 0, 40, 100);
            Assert.Throws<ArgumentNullException>(() => new OrbitCameraRig(null, Flat400, home));
            Assert.Throws<ArgumentNullException>(() => new OrbitCameraRig(new OrbitCameraSettings(), null, home));
            Assert.Throws<ArgumentOutOfRangeException>(() => new OrbitCameraRig(new OrbitCameraSettings { MaxPitchDegrees = 90 }, Flat400, home));
            Assert.Throws<ArgumentOutOfRangeException>(() => new OrbitCameraRig(new OrbitCameraSettings { MinDistanceMeters = 0 }, Flat400, home));
            Assert.Throws<ArgumentOutOfRangeException>(() => new OrbitCameraRig(new OrbitCameraSettings { GroundClearanceMeters = 0 }, Flat400, home));
        }

        // Raycast

        [Test]
        public void Raycast_HitsFlatGroundAndSlopes()
        {
            Assert.IsTrue(TerrainRaycast.TryCast(new Vector3d(0, 500, 0), new Vector3d(0, -1, 1), Flat400, 1000, out var hit));
            AssertClose(new Vector3d(0, 400, 100), hit, 2e-3);

            Func<double, double, double> slope = (x, z) => 400 + 0.5 * z;
            Assert.IsTrue(TerrainRaycast.TryCast(new Vector3d(0, 600, 0), new Vector3d(0, 0, 1), slope, 1000, out hit));
            AssertClose(new Vector3d(0, 600, 400), hit, 2e-3);
        }

        [Test]
        public void Raycast_MissesSkyOffMapAndUnderground()
        {
            Func<double, double, double> island = (x, z) => Math.Abs(x) <= 100 && Math.Abs(z) <= 100 ? 400 : double.NaN;
            Assert.IsFalse(TerrainRaycast.TryCast(new Vector3d(0, 500, 0), new Vector3d(0, 1, 1), island, 1000, out _), "pointing at the sky");
            Assert.IsFalse(TerrainRaycast.TryCast(new Vector3d(0, 500, 0), new Vector3d(1, -0.1, 0), island, 1000, out _), "passes over the edge of the map");
            Assert.IsFalse(TerrainRaycast.TryCast(new Vector3d(0, 300, 0), new Vector3d(0, -1, 0), island, 1000, out _), "starting underground");
            Assert.IsFalse(TerrainRaycast.TryCast(new Vector3d(0, 500, 0), new Vector3d(0, -1, 0), island, 50, out _), "beyond max distance");
        }
    }
}
