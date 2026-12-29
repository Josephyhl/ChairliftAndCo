using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChairliftCo.Runtime.Viewing
{
    /// <summary>One frame of the pointer as the camera needs it; apart from the mouse, so that tests can play it.</summary>
    public struct CameraPointer
    {
        /// <summary>Pixels, origin bottom left.</summary>
        public Vector2 Position;

        /// <summary>A button went down in this frame: what follows is a new drag.</summary>
        public bool Pressed;

        /// <summary>The buttons held are those that drag the map, or those that turn the view.</summary>
        public bool Drags, Turns;
    }

    /// <summary>
    /// Mountain camera: reads mouse and keyboard, drives an <see cref="OrbitCameraRig"/> over the
    /// terrain shown by <see cref="terrain"/> and places this camera at the rig's pose.
    /// </summary>
    /// <remarks>
    /// Controls (all have a keyboard or trackpad alternative):
    /// pan — WASD / arrow keys (Shift = faster), left-drag or middle-drag: the ground that is held stays under the pointer;
    /// rotate — right-drag, Option/Alt + left-drag, Q/E (turn) and R/F (tilt);
    /// zoom — scroll / two-finger swipe toward the pointer, or Z/X and +/− toward the screen center;
    /// reset — Home or H.
    /// </remarks>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(100)] // after TerrainView builds the terrain on Start
    public sealed class OrbitCameraController : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;

        [Header("Home view")]
        [Tooltip("Map point (meters east, north of the south-west corner) the home view looks at.")]
        [SerializeField] Vector2 homeFocusMap = new Vector2(1000f, 900f);
        [SerializeField] float homeYaw = 0f;
        [SerializeField, Range(10f, 85f)] float homePitch = 40f;
        [SerializeField] float homeDistance = 2000f;

        [Header("Speeds")]
        [Tooltip("Keyboard pan speed as a fraction of the camera distance per second.")]
        [SerializeField] float keyPanSpeed = 0.8f;
        [SerializeField] float keyTurnDegreesPerSecond = 90f;
        [SerializeField] float keyTiltDegreesPerSecond = 45f;
        [Tooltip("Keyboard zoom: distance changes by e^(rate·seconds).")]
        [SerializeField] float keyZoomRate = 1.2f;
        [Tooltip("Turn for a drag as long as the screen is high: across a wide screen, half round.")]
        [SerializeField] float dragTurnDegreesPerScreen = 110f;
        [Tooltip("Tilt for a drag as long as the screen is high: from the lowest to the steepest and a little more.")]
        [SerializeField] float dragTiltDegreesPerScreen = 90f;
        [Tooltip("Scroll zoom: distance changes by e^(−sensitivity·pixels swiped); a notch of the wheel on Windows counts for 120.")]
        [SerializeField] float scrollZoomSensitivity = 0.0015f;

        Camera _camera;
        OrbitCameraRig _rig;

        public TerrainView Terrain
        {
            get => terrain;
            set
            {
                terrain = value;
                _rig = null;
            }
        }

        /// <summary>The rig once the terrain exists; null before that.</summary>
        public OrbitCameraRig Rig => _rig;

        /// <summary>
        /// Set by a construction tool while it drags something with the primary button, so a left-drag
        /// moves that object instead of panning. Middle-drag, keys and rotation keep working.
        /// </summary>
        public bool PrimaryDragCaptured { get; set; }

        /// <summary>The player's own pace for moving, turning and tilting, and for the wheel and the zoom keys; 1 is the usual one.</summary>
        public float Speed { get; set; } = 1f;

        public float ZoomSpeed { get; set; } = 1f;

        /// <summary>The wheel zooms the other way.</summary>
        public bool ZoomTurned { get; set; }

        /// <summary>Dragging up looks up instead of down.</summary>
        public bool TiltTurned { get; set; }

        /// <summary>Whether the player moved the camera in the last frame; glides and following end then (D96).</summary>
        public bool Steered { get; private set; }

        /// <summary>The pointer is dragging the map along; not yet while a press may still be a click.</summary>
        public bool Dragging { get; private set; }

        /// <summary>The pointer is turning and tilting the view.</summary>
        public bool Turning { get; private set; }

        bool _held, _moved; // the buttons went down over the map; and the pointer has moved since
        Vector2 _pointer, _pressedAt;
        double _reach = double.NaN; // from the camera to the ground that is held; NaN: take hold anew
        (double Yaw, double Pitch, double Distance) _view;

        void Awake() => _camera = GetComponent<Camera>();

        void LateUpdate()
        {
            if (!EnsureRig()) return;
            var input = ReadInput(Time.unscaledDeltaTime);
            Steered = !input.IsEmpty;
            _rig.Apply(input);
            ApplyPose();
        }

        /// <summary>Creates the rig when the terrain is available. Returns false while it is not.</summary>
        public bool EnsureRig()
        {
            if (_rig != null) return true;
            if (terrain == null || terrain.Query == null) return false;
            if (_camera == null) _camera = GetComponent<Camera>();

            var frame = terrain.HeightField.Frame;
            var settings = new OrbitCameraSettings
            {
                FocusMinX = -frame.HalfSizeMeters, FocusMaxX = frame.HalfSizeMeters,
                FocusMinZ = -frame.HalfSizeMeters, FocusMaxZ = frame.HalfSizeMeters,
            };
            _rig = new OrbitCameraRig(settings, GroundHeight, HomePose(frame));
            ApplyPose();
            return true;
        }

        /// <summary>Applies one frame of commands (used by input handling and tests) and moves the camera.</summary>
        public void Apply(in CameraInput input)
        {
            if (!EnsureRig()) return;
            _rig.Apply(input);
            ApplyPose();
        }

        /// <summary>Looks from there at once (a loaded game).</summary>
        public void Look(CameraPose pose)
        {
            if (!EnsureRig()) return;
            _rig.Look(pose);
            ApplyPose();
        }

        /// <summary>Terrain height at world (x, z), or NaN off the map.</summary>
        public double GroundHeight(double x, double z)
        {
            var query = terrain != null ? terrain.Query : null;
            if (query == null) return double.NaN;
            var map = query.Field.Frame.WorldToMap(new WorldPosition(x, 0.0, z));
            return query.TryGetHeight(map, out double h) ? h : double.NaN;
        }

        CameraPose HomePose(MapFrame frame)
        {
            var map = new MapPoint(Mathf.Clamp(homeFocusMap.x, 0f, (float)frame.SizeMeters), Mathf.Clamp(homeFocusMap.y, 0f, (float)frame.SizeMeters));
            double ground = terrain.Query.HeightAt(map);
            var world = frame.MapToWorld(map, ground);
            return new CameraPose(new Vector3d(world.X, world.Y, world.Z), homeYaw, homePitch, homeDistance);
        }

        void ApplyPose()
        {
            var pose = _rig.Pose;
            transform.SetPositionAndRotation(pose.Position.ToVector3(), Quaternion.Euler((float)pose.PitchDegrees, (float)pose.YawDegrees, 0f));
        }

        CameraInput ReadInput(float dt)
        {
            var input = new CameraInput();
            var keyboard = ChairliftCo.Runtime.Inspection.UiFocus.IsTyping ? null : Keyboard.current; // typing a name, not steering
            var mouse = Mouse.current;
            double distance = _rig.Pose.Distance;

            if (keyboard != null)
            {
                float fast = keyboard.shiftKey.isPressed ? 2.5f : 1f;
                double step = keyPanSpeed * Speed * distance * dt * fast;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.PanRightMeters += step;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.PanRightMeters -= step;
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.PanForwardMeters += step;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.PanForwardMeters -= step;
                if (keyboard.eKey.isPressed) input.YawDegrees += keyTurnDegreesPerSecond * Speed * dt; // turn right
                if (keyboard.qKey.isPressed) input.YawDegrees -= keyTurnDegreesPerSecond * Speed * dt; // turn left
                if (keyboard.rKey.isPressed) input.PitchDegrees += keyTiltDegreesPerSecond * Speed * dt;
                if (keyboard.fKey.isPressed) input.PitchDegrees -= keyTiltDegreesPerSecond * Speed * dt;

                double zoom = 0.0;
                if (keyboard.zKey.isPressed || keyboard.equalsKey.isPressed || keyboard.numpadPlusKey.isPressed) zoom -= keyZoomRate * ZoomSpeed * dt;
                if (keyboard.xKey.isPressed || keyboard.minusKey.isPressed || keyboard.numpadMinusKey.isPressed) zoom += keyZoomRate * ZoomSpeed * dt;
                if (zoom != 0.0) input.ZoomFactor = System.Math.Exp(zoom);

                if (keyboard.homeKey.wasPressedThisFrame || keyboard.hKey.wasPressedThisFrame) input.Reset = true;
            }

            if (mouse == null || !Application.isFocused)
            {
                LetGo();
                return input;
            }

            // Where the pointer is, and never mouse.delta: on a Mac that is a quarter of the pointer's way in points, which is an eighth of it
            // in the pixels of a Retina screen (Unity's UUM-148888, "as designed"), and the map hardly moved (D110).
            Vector2 at = mouse.position.ReadValue();
            bool turns = mouse.rightButton.isPressed || (mouse.leftButton.isPressed && keyboard != null && keyboard.altKey.isPressed);
            Steer(new CameraPointer
            {
                Position = at,
                Pressed = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame,
                Turns = turns,
                Drags = !turns && ((mouse.leftButton.isPressed && !PrimaryDragCaptured) || mouse.middleButton.isPressed),
            }, ref input);

            float scroll = Swipe(mouse.scroll.ReadValue().y, Application.platform);
            if (scroll == 0f || ChairliftCo.Runtime.Inspection.UiFocus.IsOver(at)) return input; // over a list it scrolls the list
            double factor = System.Math.Exp((ZoomTurned ? 1f : -1f) * scrollZoomSensitivity * ZoomSpeed * scroll);
            input.ZoomFactor = input.ZoomFactor == 0.0 ? factor : input.ZoomFactor * factor;
            if (terrain.Picker != null && terrain.Picker.TryRaycast(_rig.Position, Sight(at), _camera.farClipPlane, out var hit)) input.ZoomTarget = hit;
            return input;
        }

        /// <summary>
        /// The wheel's way in pixels of a swipe, as a trackpad tells it on a Mac. Windows tells notches of the wheel, and the input system turns
        /// the system's 120 for each into a 1 (<see cref="InputSettings.ScrollDeltaBehavior"/>), with which a notch would zoom by a seven hundredth.
        /// </summary>
        public static float Swipe(float scroll, RuntimePlatform platform)
        {
            bool windows = platform == RuntimePlatform.WindowsPlayer || platform == RuntimePlatform.WindowsEditor;
            return windows && InputSystem.settings.scrollDeltaBehavior == InputSettings.ScrollDeltaBehavior.UniformAcrossAllPlatforms ? scroll * 120f : scroll;
        }

        /// <summary>
        /// Adds what the pointer does to a frame's commands. A drag takes hold of the ground under the pointer and moves the camera so
        /// that it stays there; the turning buttons turn and tilt by the way across the screen.
        /// </summary>
        public void Steer(in CameraPointer pointer, ref CameraInput input)
        {
            if (!EnsureRig()) return;
            if (pointer.Pressed)
            {
                _held = !ChairliftCo.Runtime.Inspection.UiFocus.IsOver(pointer.Position); // a drag belongs to where it began
                _moved = false;
                _pressedAt = _pointer = pointer.Position;
                _reach = double.NaN;
            }

            var pose = _rig.Pose;
            var view = (pose.YawDegrees, pose.PitchDegrees, pose.Distance);
            if (!input.IsEmpty || view != _view) _reach = double.NaN; // something else moves the camera too
            _view = view;

            Vector2 before = _pointer, way = pointer.Position - before;
            _pointer = pointer.Position;
            bool drags = _held && pointer.Drags, turns = _held && pointer.Turns;
            float screen = Mathf.Max(1, _camera.pixelHeight);
            _moved = (drags || turns) && (_moved || Vector2.Distance(_pressedAt, pointer.Position) > ClickShare * screen);
            Dragging = drags && _moved;
            Turning = turns && _moved;
            if (way == Vector2.zero) return;
            if (turns)
            {
                input.YawDegrees += way.x / screen * dragTurnDegreesPerScreen * Speed;
                input.PitchDegrees += way.y / screen * dragTiltDegreesPerScreen * Speed * (TiltTurned ? -1f : 1f);
            }
            else if (drags)
            {
                if (double.IsNaN(_reach)) _reach = ReachAt(before);
                var pan = _rig.PanToHold(Sight(before), Sight(pointer.Position), ref _reach);
                input.PanRightMeters += pan.RightMeters;
                input.PanForwardMeters += pan.ForwardMeters;
            }
        }

        /// <summary>The pointer is lost to another window: nothing is held until a button goes down again.</summary>
        public void LetGo() => _held = _moved = Dragging = Turning = false;

        /// <summary>A press that has moved less than this share of the screen's height still looks like a click.</summary>
        const float ClickShare = 0.003f;

        Vector3d Sight(Vector2 pixel) => _camera.ScreenPointToRay(pixel).direction.ToVector3d().Normalized();

        /// <summary>How far away the ground at a place on the screen is; beside the mountain, as far as what the camera looks at.</summary>
        double ReachAt(Vector2 pixel) =>
            terrain.Picker != null && terrain.Picker.TryRaycast(_rig.Position, Sight(pixel), _camera.farClipPlane, out var hit) ? (hit - _rig.Position).Length : _rig.Pose.Distance;
    }
}
