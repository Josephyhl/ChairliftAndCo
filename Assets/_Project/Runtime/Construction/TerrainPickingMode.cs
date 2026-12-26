using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;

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

        /// <summary>Escape: cancel the current action or selection.</summary>
        public bool Cancel;

        /// <summary>Backspace or Delete: undo the last step of a draft.</summary>
        public bool Undo;

        /// <summary>Enter: confirm (build) what is being drawn.</summary>
        public bool Confirm;

        /// <summary>] widens (+1), [ narrows (−1) the trail being drawn.</summary>
        public int WidthStep;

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

        readonly HoverTracker _hover = new HoverTracker();
        ClickTracker _click;
        TerrainPick _selection = TerrainPick.Invalid(PickFailure.NoTerrain);
        TerrainQuery _query;
        ForestView _forest;
        PickMarkers _markers;

        public TerrainView Terrain
        {
            get => terrain;
            set { terrain = value; _hover.Invalidate(); }
        }

        public Camera ViewCamera
        {
            get => viewCamera;
            set { viewCamera = value; _hover.Invalidate(); }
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
        public TerrainPick Hover => _hover.Pick;

        /// <summary>The selected terrain point; invalid when nothing is selected.</summary>
        public TerrainPick Selection => _selection;

        public bool HasSelection => _selection.IsValid;

        /// <summary>How many times hover was actually picked (it is skipped while nothing changes).</summary>
        public int HoverPickCount => _hover.PickCount;

        /// <summary>The markers, created on the first marker update; null before it and while disabled.</summary>
        public PickMarkers Markers => _markers;

        /// <summary>Raised when the selection is set or cleared.</summary>
        public event Action<TerrainPickingMode> SelectionChanged;

        Camera ActiveCamera => viewCamera != null ? viewCamera : Camera.main;

        void OnEnable() => _hover.Invalidate();

        void OnDestroy() => DestroyMarkers();

        void OnDisable()
        {
            DestroyMarkers();
            _click.Cancel();
            _hover.Reset();
        }

        void LateUpdate()
        {
            Step(PointerInput.Read(ActiveCamera, panel));
            UpdateMarkers();
        }

        /// <summary>Places the markers for the current hover and selection.</summary>
        public void UpdateMarkers()
        {
            if (!enabled || !gameObject.activeInHierarchy) return;
            if (_markers == null) _markers = new PickMarkers(transform, markerMaterial);
            _markers.Update(ActiveCamera, _hover.Pick, _selection, showMarkers);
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
                _hover.Invalidate();
                _click.Cancel();
                ClearSelection();
            }

            if (frame.Cancel) ClearSelection();

            _hover.Update(frame, terrain, camera, Exclusions);

            if (frame.PrimaryPressed) _click.Press(frame);
            else _click.Track(frame);

            if (frame.PrimaryReleased && _click.Release(frame, clickSlopPixels) && _hover.Pick.IsValid)
            {
                _selection = _hover.Pick;
                SelectionChanged?.Invoke(this);
            }
        }

        ExclusionMask Exclusions => _forest != null ? _forest.Exclusions : null;

        /// <summary>Marks hover for re-picking next step (e.g. after exclusion zones change).</summary>
        public void Invalidate() => _hover.Invalidate();

        /// <summary>Whether a screen position is over the inspection panel or a uGUI element.</summary>
        public bool IsOverUi(Vector2 screenPosition) => PointerInput.IsOverUi(screenPosition, panel);
    }
}
