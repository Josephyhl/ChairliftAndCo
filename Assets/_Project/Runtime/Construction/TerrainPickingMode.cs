using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>One frame of pointer input for <see cref="TerrainPickingMode.Step"/> (read from devices or built by tests).</summary>
    public struct PointerFrame
    {
        /// <summary>Pointer position in screen pixels, origin bottom-left.</summary>
        public Vector2 Position;

        /// <summary>False when there is no pointer or it is outside the view.</summary>
        public bool HasPointer;

        public bool PrimaryPressed;
        public bool PrimaryReleased;

        /// <summary>A modifier that turns the primary button into a camera gesture (Alt: orbit).</summary>
        public bool CameraModifier;

        /// <summary>Escape: clear the selection.</summary>
        public bool Cancel;

        /// <summary>The pointer is over user interface.</summary>
        public bool OverUi;

        public static PointerFrame At(Vector2 position) => new PointerFrame { Position = position, HasPointer = true };
    }

    /// <summary>
    /// Construction input test mode (Step 3.1): hovers the terrain under the pointer, selects it with a
    /// left click and clears with Escape. A click is a press and release that moved no more than
    /// <see cref="ClickSlopPixels"/>; anything longer is a camera drag and selects nothing. Pointer input
    /// over UI (the inspection panel or any uGUI element) never reaches the terrain.
    /// </summary>
    /// <remarks>
    /// Hover is picked again only when the pointer, the camera or the terrain changes; a miss always
    /// replaces it with an invalid pick, so it is never stale. Selection is separate from hover and is
    /// cleared when the terrain is rebuilt. Runs after the camera controller (execution order) so the
    /// pick matches the frame's final camera pose.
    /// </remarks>
    [DefaultExecutionOrder(200)]
    [AddComponentMenu("Chairlift & Co./Terrain Picking Mode")]
    public sealed class TerrainPickingMode : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;
        [Tooltip("Camera used for picking; the main camera when empty.")]
        [SerializeField] Camera viewCamera;
        [Tooltip("Inspection panel: blocks picking under it and shows the hover and selection (optional).")]
        [SerializeField] TerrainInspectionPanel panel;
        [Tooltip("Marker material (ChairliftCo/Pick Marker). Created at runtime from the shader when empty.")]
        [SerializeField] Material markerMaterial;
        [SerializeField] bool showMarkers = true;
        [Tooltip("Largest pointer travel (pixels) between press and release that still counts as a click.")]
        [SerializeField, Min(0f)] float clickSlopPixels = 6f;

        TerrainPick _hover = TerrainPick.Invalid(PickFailure.NoTerrain);
        TerrainPick _selection = TerrainPick.Invalid(PickFailure.NoTerrain);
        TerrainQuery _query;
        ForestView _forest;
        PickMarkers _markers;

        bool _hoverDirty = true;
        Vector2 _lastPosition;
        bool _lastHadPointer;
        bool _lastOverUi;
        Vector3 _lastCameraPosition;
        Quaternion _lastCameraRotation;
        float _lastFieldOfView;
        Rect _lastPixelRect;

        bool _pressActive;
        Vector2 _pressPosition;
        float _pressTravel;

        public TerrainView Terrain
        {
            get => terrain;
            set { terrain = value; _hoverDirty = true; }
        }

        public Camera ViewCamera
        {
            get => viewCamera;
            set { viewCamera = value; _hoverDirty = true; }
        }

        public TerrainInspectionPanel Panel
        {
            get => panel;
            set => panel = value;
        }

        public Material MarkerMaterial
        {
            get => markerMaterial;
            set => markerMaterial = value;
        }

        public bool ShowMarkers
        {
            get => showMarkers;
            set => showMarkers = value;
        }

        public float ClickSlopPixels
        {
            get => clickSlopPixels;
            set => clickSlopPixels = Mathf.Max(0f, value);
        }

        /// <summary>The terrain under the pointer; invalid (with a reason) when there is none.</summary>
        public TerrainPick Hover => _hover;

        /// <summary>The selected terrain point; invalid when nothing is selected.</summary>
        public TerrainPick Selection => _selection;

        public bool HasSelection => _selection.IsValid;

        /// <summary>How many times hover was actually picked (it is skipped while nothing changes).</summary>
        public int HoverPickCount { get; private set; }

        /// <summary>The markers, created on the first marker update; null before it and while disabled.</summary>
        public PickMarkers Markers => _markers;

        /// <summary>Raised when the selection is set or cleared.</summary>
        public event Action<TerrainPickingMode> SelectionChanged;

        Camera ActiveCamera => viewCamera != null ? viewCamera : Camera.main;

        void OnEnable() => _hoverDirty = true;

        void OnDestroy() => DestroyMarkers();

        void OnDisable()
        {
            DestroyMarkers();
            _pressActive = false;
            _hover = TerrainPick.Invalid(PickFailure.NoTerrain);
        }

        void LateUpdate()
        {
            Step(ReadPointer());
            UpdateMarkers();
        }

        /// <summary>Places the markers for the current hover and selection.</summary>
        public void UpdateMarkers()
        {
            if (!enabled || !gameObject.activeInHierarchy) return;
            if (_markers == null) _markers = new PickMarkers(transform, markerMaterial);
            _markers.Update(ActiveCamera, _hover, _selection, showMarkers);
        }

        /// <summary>Removes the marker objects and meshes (they are recreated on the next update).</summary>
        public void DestroyMarkers()
        {
            _markers?.Destroy();
            _markers = null;
        }

        /// <summary>Clears the selection (as Escape does).</summary>
        public void ClearSelection()
        {
            if (!_selection.IsValid) return;
            _selection = TerrainPick.Invalid(PickFailure.NoTerrain);
            SelectionChanged?.Invoke(this);
        }

        /// <summary>Applies one frame of pointer input: updates hover, then handles click, drag and Escape.</summary>
        public void Step(in PointerFrame frame)
        {
            var camera = ActiveCamera;
            var query = terrain != null ? terrain.Query : null;
            if (!ReferenceEquals(query, _query))
            {
                // New or rebuilt terrain: picks made on the old one no longer describe anything.
                _query = query;
                _forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
                _hoverDirty = true;
                _pressActive = false;
                ClearSelection();
            }

            if (frame.Cancel) ClearSelection();

            UpdateHover(frame, camera);

            if (frame.PrimaryPressed)
            {
                _pressActive = frame.HasPointer && !frame.OverUi && !frame.CameraModifier;
                _pressPosition = frame.Position;
                _pressTravel = 0f;
            }
            else if (_pressActive && frame.HasPointer)
            {
                _pressTravel = Mathf.Max(_pressTravel, Vector2.Distance(frame.Position, _pressPosition));
            }

            if (frame.PrimaryReleased)
            {
                if (frame.HasPointer) _pressTravel = Mathf.Max(_pressTravel, Vector2.Distance(frame.Position, _pressPosition));
                bool click = _pressActive && frame.HasPointer && !frame.OverUi && !frame.CameraModifier && _pressTravel <= clickSlopPixels;
                _pressActive = false;
                if (click && _hover.IsValid)
                {
                    _selection = _hover;
                    SelectionChanged?.Invoke(this);
                }
            }
        }

        void UpdateHover(in PointerFrame frame, Camera camera)
        {
            if (camera == null || _query == null)
            {
                _hover = TerrainPick.Invalid(PickFailure.NoTerrain);
                _hoverDirty = true;
                return;
            }

            if (!frame.HasPointer)
            {
                _hover = TerrainPick.Invalid(PickFailure.Miss);
                _lastHadPointer = false;
                return;
            }

            if (frame.OverUi)
            {
                _hover = TerrainPick.Invalid(PickFailure.BlockedByUi);
                _lastOverUi = true;
                return;
            }

            var t = camera.transform;
            bool changed = _hoverDirty || !_lastHadPointer || _lastOverUi || frame.Position != _lastPosition ||
                           t.position != _lastCameraPosition || t.rotation != _lastCameraRotation ||
                           camera.fieldOfView != _lastFieldOfView || camera.pixelRect != _lastPixelRect;
            if (!changed) return;

            _hover = TerrainPointer.Pick(terrain, camera, frame.Position, Exclusions);
            HoverPickCount++;
            _hoverDirty = false;
            _lastHadPointer = true;
            _lastOverUi = false;
            _lastPosition = frame.Position;
            _lastCameraPosition = t.position;
            _lastCameraRotation = t.rotation;
            _lastFieldOfView = camera.fieldOfView;
            _lastPixelRect = camera.pixelRect;
        }

        ExclusionMask Exclusions => _forest != null ? _forest.Exclusions : null;

        /// <summary>Marks hover for re-picking next step (e.g. after exclusion zones change).</summary>
        public void Invalidate() => _hoverDirty = true;

        PointerFrame ReadPointer()
        {
            var mouse = Mouse.current;
            var camera = ActiveCamera;
            if (mouse == null || camera == null || !Application.isFocused) return default;

            var position = mouse.position.ReadValue();
            var keyboard = Keyboard.current;
            return new PointerFrame
            {
                Position = position,
                HasPointer = camera.pixelRect.Contains(position),
                PrimaryPressed = mouse.leftButton.wasPressedThisFrame,
                PrimaryReleased = mouse.leftButton.wasReleasedThisFrame,
                CameraModifier = keyboard != null && keyboard.altKey.isPressed,
                Cancel = keyboard != null && keyboard.escapeKey.wasPressedThisFrame,
                OverUi = IsOverUi(position),
            };
        }

        /// <summary>Whether a screen position is over the inspection panel or a uGUI element.</summary>
        public bool IsOverUi(Vector2 screenPosition)
        {
            if (panel != null && panel.BlocksPointer(screenPosition, Screen.height)) return true;
            var events = EventSystem.current;
            return events != null && events.IsPointerOverGameObject();
        }
    }
}
