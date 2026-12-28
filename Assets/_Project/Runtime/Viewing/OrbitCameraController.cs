using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChairliftCo.Runtime.Viewing
{
    /// <summary>
    /// Mountain camera: reads mouse and keyboard, drives an <see cref="OrbitCameraRig"/> over the
    /// terrain shown by <see cref="terrain"/> and places this camera at the rig's pose.
    /// </summary>
    /// <remarks>
    /// Controls (all have a keyboard or trackpad alternative):
    /// pan — WASD / arrow keys, left-drag or middle-drag (Shift = faster keys);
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
        [SerializeField] float dragTurnDegreesPerPixel = 0.25f;
        [SerializeField] float dragTiltDegreesPerPixel = 0.2f;
        [Tooltip("Scroll zoom: distance changes by e^(−sensitivity·scroll).")]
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

        /// <summary>Whether the player moved the camera in the last frame; glides and following end then (D96).</summary>
        public bool Steered { get; private set; }

        bool _dragOnUi;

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
                double step = keyPanSpeed * distance * dt * fast;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.PanRightMeters += step;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.PanRightMeters -= step;
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.PanForwardMeters += step;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.PanForwardMeters -= step;
                if (keyboard.eKey.isPressed) input.YawDegrees += keyTurnDegreesPerSecond * dt; // turn right
                if (keyboard.qKey.isPressed) input.YawDegrees -= keyTurnDegreesPerSecond * dt; // turn left
                if (keyboard.rKey.isPressed) input.PitchDegrees += keyTiltDegreesPerSecond * dt;
                if (keyboard.fKey.isPressed) input.PitchDegrees -= keyTiltDegreesPerSecond * dt;

                double zoom = 0.0;
                if (keyboard.zKey.isPressed || keyboard.equalsKey.isPressed || keyboard.numpadPlusKey.isPressed) zoom -= keyZoomRate * dt;
                if (keyboard.xKey.isPressed || keyboard.minusKey.isPressed || keyboard.numpadMinusKey.isPressed) zoom += keyZoomRate * dt;
                if (zoom != 0.0) input.ZoomFactor = System.Math.Exp(zoom);

                if (keyboard.homeKey.wasPressedThisFrame || keyboard.hKey.wasPressedThisFrame) input.Reset = true;
            }

            if (mouse != null && Application.isFocused)
            {
                Vector2 delta = mouse.delta.ReadValue(), at = mouse.position.ReadValue();
                bool pressed = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.middleButton.wasPressedThisFrame;
                if (pressed) _dragOnUi = ChairliftCo.Runtime.Inspection.UiFocus.IsOver(at); // a drag belongs to where it began
                if (_dragOnUi) delta = Vector2.zero;
                bool alt = keyboard != null && keyboard.altKey.isPressed;
                bool rotating = mouse.rightButton.isPressed || (alt && mouse.leftButton.isPressed);
                bool panning = !rotating && ((mouse.leftButton.isPressed && !PrimaryDragCaptured) || mouse.middleButton.isPressed);

                if (rotating)
                {
                    input.YawDegrees += delta.x * dragTurnDegreesPerPixel;
                    input.PitchDegrees += delta.y * dragTiltDegreesPerPixel;
                }
                else if (panning)
                {
                    // Grab the ground: one pixel moves about one pixel's worth of ground at the focus.
                    double metersPerPixel = 2.0 * distance * System.Math.Tan(_camera.fieldOfView * 0.5 * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
                    input.PanRightMeters -= delta.x * metersPerPixel;
                    input.PanForwardMeters -= delta.y * metersPerPixel;
                }

                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f && !ChairliftCo.Runtime.Inspection.UiFocus.IsOver(at)) // over a list it scrolls the list
                {
                    double factor = System.Math.Exp(-scrollZoomSensitivity * scroll);
                    input.ZoomFactor = input.ZoomFactor == 0.0 ? factor : input.ZoomFactor * factor;
                    var ray = _camera.ScreenPointToRay(at);
                    var picker = terrain.Picker;
                    if (picker != null && picker.TryRaycast(ray.origin.ToVector3d(), ray.direction.ToVector3d(), _camera.farClipPlane, out var hit))
                        input.ZoomTarget = hit;
                }
            }

            return input;
        }
    }
}
