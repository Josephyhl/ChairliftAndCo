using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Viewing
{
    /// <summary>
    /// Orbit camera pose in world space (X east, Y up, Z north): the camera looks at <see cref="Focus"/>
    /// from <see cref="Distance"/> meters away, turned <see cref="YawDegrees"/> clockwise from north and
    /// tilted <see cref="PitchDegrees"/> below the horizon. Same angles as Unity's
    /// <c>Quaternion.Euler(pitch, yaw, 0)</c>.
    /// </summary>
    public readonly struct CameraPose : IEquatable<CameraPose>
    {
        public CameraPose(Vector3d focus, double yawDegrees, double pitchDegrees, double distance)
        {
            Focus = focus;
            YawDegrees = yawDegrees;
            PitchDegrees = pitchDegrees;
            Distance = distance;
        }

        public Vector3d Focus { get; }
        public double YawDegrees { get; }
        public double PitchDegrees { get; }
        public double Distance { get; }

        /// <summary>Unit view direction.</summary>
        public Vector3d Forward
        {
            get
            {
                double yaw = YawDegrees * (Math.PI / 180.0), pitch = PitchDegrees * (Math.PI / 180.0);
                return new Vector3d(Math.Sin(yaw) * Math.Cos(pitch), -Math.Sin(pitch), Math.Cos(yaw) * Math.Cos(pitch));
            }
        }

        public Vector3d Position => Focus - Forward * Distance;

        public bool Equals(CameraPose other) =>
            Focus.Equals(other.Focus) && YawDegrees.Equals(other.YawDegrees) && PitchDegrees.Equals(other.PitchDegrees) && Distance.Equals(other.Distance);

        public override bool Equals(object obj) => obj is CameraPose other && Equals(other);
        public override int GetHashCode() => (Focus, YawDegrees, PitchDegrees, Distance).GetHashCode();
        public override string ToString() => $"Pose(focus {Focus}, yaw {YawDegrees:0.##}°, pitch {PitchDegrees:0.##}°, distance {Distance:0.##} m)";
    }

    /// <summary>
    /// One frame of camera commands, already converted to meters and degrees. Applied in the order:
    /// reset, rotate, pan, zoom.
    /// </summary>
    public struct CameraInput
    {
        public double PanRightMeters;
        public double PanForwardMeters;
        public double YawDegrees;
        public double PitchDegrees;

        /// <summary>Distance multiplier; 1 (or 0, meaning unset) leaves the distance alone.</summary>
        public double ZoomFactor;

        /// <summary>Ground point to zoom toward, or null to zoom toward the focus.</summary>
        public Vector3d? ZoomTarget;

        public bool Reset;

        public bool IsEmpty =>
            PanRightMeters == 0.0 && PanForwardMeters == 0.0 && YawDegrees == 0.0 && PitchDegrees == 0.0 &&
            (ZoomFactor == 0.0 || ZoomFactor == 1.0) && !Reset;
    }

    /// <summary>Limits of <see cref="OrbitCameraRig"/>. Values are proposed defaults.</summary>
    public sealed class OrbitCameraSettings
    {
        public double MinPitchDegrees { get; set; } = 10.0;
        public double MaxPitchDegrees { get; set; } = 85.0;
        public double MinDistanceMeters { get; set; } = 25.0;
        public double MaxDistanceMeters { get; set; } = 3500.0;

        /// <summary>Lowest height of the camera above the ground beneath it (well above the 0.5 m near plane).</summary>
        public double GroundClearanceMeters { get; set; } = 6.0;

        /// <summary>Radius around the camera searched for the highest ground, so the near plane never cuts a slope.</summary>
        public double ClearanceRadiusMeters { get; set; } = 4.0;

        /// <summary>World X/Z bounds of the focus point (the map, by default ±1,000 m).</summary>
        public double FocusMinX { get; set; } = -1000.0;
        public double FocusMaxX { get; set; } = 1000.0;
        public double FocusMinZ { get; set; } = -1000.0;
        public double FocusMaxZ { get; set; } = 1000.0;

        internal void Validate()
        {
            if (!(MinPitchDegrees > 0.0 && MinPitchDegrees <= MaxPitchDegrees && MaxPitchDegrees < 90.0))
                throw new ArgumentOutOfRangeException(nameof(MaxPitchDegrees), "Pitch limits must satisfy 0 < min ≤ max < 90.");
            if (!(MinDistanceMeters > 0.0 && MinDistanceMeters <= MaxDistanceMeters))
                throw new ArgumentOutOfRangeException(nameof(MaxDistanceMeters), "Distance limits must satisfy 0 < min ≤ max.");
            if (!(GroundClearanceMeters > 0.0) || !(ClearanceRadiusMeters >= 0.0))
                throw new ArgumentOutOfRangeException(nameof(GroundClearanceMeters), "Clearance must be positive and its radius zero or positive.");
            if (!(FocusMinX <= FocusMaxX && FocusMinZ <= FocusMaxZ))
                throw new ArgumentOutOfRangeException(nameof(FocusMaxX), "Focus bounds are inverted.");
        }
    }

    /// <summary>
    /// Engine-free orbit camera: pan, rotate, zoom toward a point and reset, never letting the camera
    /// sink below <see cref="OrbitCameraSettings.GroundClearanceMeters"/> above the terrain.
    /// </summary>
    /// <remarks>
    /// Ground height comes from a delegate (world x, world z) → elevation, so the rig works with any
    /// terrain source; use <see cref="double.NaN"/> for "no ground here" (off the map).
    /// Every operation ends with <see cref="Clamp"/>, so the pose is always valid after a call.
    /// </remarks>
    public sealed class OrbitCameraRig
    {
        readonly Func<double, double, double> _groundHeight;

        public OrbitCameraRig(OrbitCameraSettings settings, Func<double, double, double> groundHeight, CameraPose home)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            Settings.Validate();
            _groundHeight = groundHeight ?? throw new ArgumentNullException(nameof(groundHeight));
            Home = home;
            Pose = home;
            Clamp();
            Home = Pose;
        }

        public OrbitCameraSettings Settings { get; }

        /// <summary>Pose restored by <see cref="Reset"/> (already clamped).</summary>
        public CameraPose Home { get; private set; }

        public CameraPose Pose { get; private set; }

        public Vector3d Position => Pose.Position;

        /// <summary>Horizontal unit vectors of the current view: screen right and screen forward along the ground.</summary>
        public Vector3d GroundRight
        {
            get
            {
                double yaw = Pose.YawDegrees * (Math.PI / 180.0);
                return new Vector3d(Math.Cos(yaw), 0.0, -Math.Sin(yaw));
            }
        }

        public Vector3d GroundForward
        {
            get
            {
                double yaw = Pose.YawDegrees * (Math.PI / 180.0);
                return new Vector3d(Math.Sin(yaw), 0.0, Math.Cos(yaw));
            }
        }

        /// <summary>Moves the focus along the ground, relative to the view, and settles it on the terrain.</summary>
        public void Pan(double rightMeters, double forwardMeters)
        {
            var focus = Pose.Focus + GroundRight * rightMeters + GroundForward * forwardMeters;
            Pose = new CameraPose(new Vector3d(focus.X, HeightAfterPan(focus.X, focus.Z), focus.Z), Pose.YawDegrees, Pose.PitchDegrees, Pose.Distance);
            Clamp();
        }

        /// <summary>
        /// Height of the focus once it is panned to a place: on the ground. A zoom toward the far side of a valley leaves it in the air;
        /// from there it comes down along the way, because a drop at the first step would jerk the whole view.
        /// </summary>
        double HeightAfterPan(double x, double z)
        {
            var f = Pose.Focus;
            double ground = _groundHeight(x, z), here = _groundHeight(f.X, f.Z);
            if (double.IsNaN(ground)) return f.Y;
            double air = double.IsNaN(here) ? 0.0 : Math.Max(0.0, f.Y - here);
            double way = Math.Sqrt((x - f.X) * (x - f.X) + (z - f.Z) * (z - f.Z));
            return ground + air * Math.Exp(-way / (SettleShare * Pose.Distance));
        }

        /// <summary>Share of the camera's distance over which a focus in the air comes down to about a third of its height.</summary>
        const double SettleShare = 0.25;

        /// <summary>
        /// How far to <see cref="Pan"/> so that the ground held in one line of sight comes to lie in another: a drag that keeps the
        /// same piece of the mountain under the pointer (D110).
        /// </summary>
        /// <remarks>
        /// The camera keeps its height over the ground at the focus, so while it pans it climbs and sinks with the slope there. Seen from
        /// the camera, what is held then slides along a plane tilted like that slope; where the new line of sight meets this plane says how
        /// far to go. Without the tilt the mountain would run ahead of the hand uphill and lag behind it downhill.
        /// </remarks>
        /// <param name="from">Unit vector from the camera through the pointer before.</param>
        /// <param name="to">The same for the pointer now.</param>
        /// <param name="reachMeters">
        /// Distance from the camera to what is held; on return, what it will be after the pan, or NaN where the map ends and the ground
        /// slips from the hand.
        /// </param>
        public (double RightMeters, double ForwardMeters) PanToHold(Vector3d from, Vector3d to, ref double reachMeters)
        {
            var f = Pose.Focus;
            double step = Math.Max(4.0, Pose.Distance * 0.02);
            var normal = new Vector3d(-Rise(f.X - step, f.Z, f.X + step, f.Z), 1.0, -Rise(f.X, f.Z - step, f.X, f.Z + step)).Normalized();

            // Near the horizon a hair's breadth on the screen is a mile on the ground: there the drag goes no faster than the longest pull.
            double reach = Math.Min(reachMeters, Pose.Distance * MaxHoldReach), least = reach / (Pose.Distance * MaxPull);
            double before = Vector3d.Dot(normal, from), now = Vector3d.Dot(normal, to);
            double next = Math.Max(reach * (1.0 + (before - now) / Math.Min(now, -least)), reach * 0.05);

            // The ground is no plane: the camera will stand as high as the ground is where the focus really comes to lie.
            if (before <= -least && now <= -least && reachMeters <= reach)
            {
                double trial = next, closest = double.MaxValue;
                for (int i = 0; i < 6; i++)
                {
                    var place = f + from * reach - to * trial;
                    double over = place.Y - HeightAfterPan(place.X, place.Z);
                    if (!(Math.Abs(over) < closest)) break;
                    closest = Math.Abs(over);
                    next = trial;
                    trial += over * normal.Y / now;
                }
            }

            var way = from * reach - to * next;
            double x = f.X + way.X, z = f.Z + way.Z;
            bool slips = x < Settings.FocusMinX || x > Settings.FocusMaxX || z < Settings.FocusMinZ || z > Settings.FocusMaxZ;
            reachMeters = slips ? double.NaN : next;
            return (Vector3d.Dot(way, GroundRight), Vector3d.Dot(way, GroundForward));
        }

        /// <summary>What lies farther away than this many times the focus pulls no harder than what is as far away as this.</summary>
        const double MaxHoldReach = 4.0;

        /// <summary>The most a drag up or down the screen moves the map: this many times the camera's distance for a radian of the view.</summary>
        const double MaxPull = 15.0;

        double Rise(double x0, double z0, double x1, double z1)
        {
            double a = _groundHeight(x0, z0), b = _groundHeight(x1, z1);
            return double.IsNaN(a) || double.IsNaN(b) ? 0.0 : (b - a) / Math.Max(1e-9, Math.Abs(x1 - x0) + Math.Abs(z1 - z0));
        }

        /// <summary>Turns around the focus: yaw clockwise seen from above, pitch downward.</summary>
        public void Rotate(double yawDegrees, double pitchDegrees)
        {
            double yaw = (Pose.YawDegrees + yawDegrees) % 360.0;
            if (yaw < 0.0) yaw += 360.0;
            Pose = new CameraPose(Pose.Focus, yaw, Pose.PitchDegrees + pitchDegrees, Pose.Distance);
            Clamp();
        }

        /// <summary>
        /// Scales the camera distance by <paramref name="factor"/> (below 1 zooms in). With a
        /// <paramref name="target"/>, camera and focus scale about that point, so it stays under the
        /// pointer (its direction from the camera is unchanged).
        /// </summary>
        public void Zoom(double factor, Vector3d? target = null)
        {
            if (!(factor > 0.0) || double.IsInfinity(factor))
                throw new ArgumentOutOfRangeException(nameof(factor), factor, "Zoom factor must be positive and finite.");

            double distance = Math.Max(Settings.MinDistanceMeters, Math.Min(Settings.MaxDistanceMeters, Pose.Distance * factor));
            double k = distance / Pose.Distance;
            var focus = target.HasValue ? target.Value + (Pose.Focus - target.Value) * k : Pose.Focus;
            Pose = new CameraPose(focus, Pose.YawDegrees, Pose.PitchDegrees, distance);
            Clamp();
        }

        /// <summary>Looks from there at once, as far as the ground and the map's edge allow (a loaded game).</summary>
        public void Look(CameraPose pose)
        {
            Pose = pose;
            Clamp();
        }

        public void Reset()
        {
            Pose = Home;
            Clamp();
        }

        /// <summary>Replaces the home pose (clamped) without moving the camera.</summary>
        public void SetHome(CameraPose home)
        {
            var current = Pose;
            Pose = home;
            Clamp();
            Home = Pose;
            Pose = current;
        }

        /// <summary>Applies one frame of input (see <see cref="CameraInput"/> for the order).</summary>
        public void Apply(in CameraInput input)
        {
            if (input.Reset) Reset();
            if (input.YawDegrees != 0.0 || input.PitchDegrees != 0.0) Rotate(input.YawDegrees, input.PitchDegrees);
            if (input.PanRightMeters != 0.0 || input.PanForwardMeters != 0.0) Pan(input.PanRightMeters, input.PanForwardMeters);
            if (input.ZoomFactor != 0.0 && input.ZoomFactor != 1.0) Zoom(input.ZoomFactor, input.ZoomTarget);
        }

        /// <summary>Highest ground within the clearance radius of a horizontal position (NaN if none).</summary>
        public double GroundUnder(double x, double z)
        {
            double r = Settings.ClearanceRadiusMeters;
            double highest = double.NaN;
            Consider(ref highest, x, z);
            if (r > 0.0)
            {
                const double diagonal = 0.70710678118654757;
                Consider(ref highest, x + r, z);
                Consider(ref highest, x - r, z);
                Consider(ref highest, x, z + r);
                Consider(ref highest, x, z - r);
                Consider(ref highest, x + r * diagonal, z + r * diagonal);
                Consider(ref highest, x - r * diagonal, z + r * diagonal);
                Consider(ref highest, x + r * diagonal, z - r * diagonal);
                Consider(ref highest, x - r * diagonal, z - r * diagonal);
            }

            return highest;
        }

        void Consider(ref double highest, double x, double z)
        {
            double h = _groundHeight(x, z);
            if (!double.IsNaN(h) && (double.IsNaN(highest) || h > highest)) highest = h;
        }

        /// <summary>
        /// Applies all limits: focus inside its bounds, pitch and distance in range, and the camera at
        /// least the clearance above the ground under it. When the camera would be too low it is raised
        /// straight up (keeping its horizontal position and the focus), which steepens the pitch; if that
        /// passes the pitch limit, the camera moves in toward the focus at maximum pitch.
        /// </summary>
        public void Clamp()
        {
            var s = Settings;
            var f = Pose.Focus;
            f = new Vector3d(Math.Max(s.FocusMinX, Math.Min(s.FocusMaxX, f.X)), f.Y, Math.Max(s.FocusMinZ, Math.Min(s.FocusMaxZ, f.Z)));
            double focusGround = _groundHeight(f.X, f.Z);
            if (!double.IsNaN(focusGround) && f.Y < focusGround) f = new Vector3d(f.X, focusGround, f.Z);

            double pitch = Math.Max(s.MinPitchDegrees, Math.Min(s.MaxPitchDegrees, Pose.PitchDegrees));
            double distance = Math.Max(s.MinDistanceMeters, Math.Min(s.MaxDistanceMeters, Pose.Distance));
            var pose = new CameraPose(f, Pose.YawDegrees, pitch, distance);

            for (int iteration = 0; iteration < 8; iteration++)
            {
                var camera = pose.Position;
                double ground = GroundUnder(camera.X, camera.Z);
                if (double.IsNaN(ground)) break;
                double lowest = ground + s.GroundClearanceMeters;
                if (camera.Y >= lowest) break;

                double horizontal = pose.Distance * Math.Cos(pose.PitchDegrees * (Math.PI / 180.0));
                double vertical = lowest - f.Y;
                double newPitch = Math.Atan2(vertical, horizontal) * (180.0 / Math.PI);
                double newDistance = Math.Sqrt(horizontal * horizontal + vertical * vertical);
                if (newPitch > s.MaxPitchDegrees)
                {
                    newPitch = s.MaxPitchDegrees;
                    newDistance = vertical / Math.Sin(newPitch * (Math.PI / 180.0));
                }

                // Raising may exceed the distance limit only near steep terrain; keep the clearance first.
                pose = new CameraPose(f, pose.YawDegrees, newPitch, Math.Max(newDistance, s.MinDistanceMeters));
            }

            Pose = pose;
        }
    }
}
