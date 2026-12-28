using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Tells a click from a camera drag: a press and release that moved no more than the slop, with no
    /// camera modifier and neither end over UI.
    /// </summary>
    public struct ClickTracker
    {
        bool _active;
        Vector2 _start;
        float _travel;

        /// <summary>A press that may still become a click is in progress.</summary>
        public bool Active => _active;

        public void Press(in PointerFrame frame)
        {
            _active = frame.HasPointer && !frame.OverUi && !frame.CameraModifier;
            _start = frame.Position;
            _travel = 0f;
        }

        public void Track(in PointerFrame frame)
        {
            if (_active && frame.HasPointer) _travel = Mathf.Max(_travel, Vector2.Distance(frame.Position, _start));
        }

        /// <summary>Ends the press; true if it was a click.</summary>
        public bool Release(in PointerFrame frame, float slopPixels)
        {
            Track(frame);
            bool click = _active && frame.HasPointer && !frame.OverUi && !frame.CameraModifier && _travel <= slopPixels;
            _active = false;
            return click;
        }

        public void Cancel() => _active = false;
    }

    /// <summary>
    /// The terrain under the pointer, picked again only when the pointer, camera or terrain changes. A miss,
    /// no pointer or UI under the pointer always gives an invalid pick, never a stale one.
    /// </summary>
    public sealed class HoverTracker
    {
        bool _dirty = true;
        Vector2 _lastPosition;
        bool _lastHadPointer;
        bool _lastOverUi;
        Vector3 _lastCameraPosition;
        Quaternion _lastCameraRotation;
        float _lastFieldOfView;
        Rect _lastPixelRect;

        public TerrainPick Pick { get; private set; } = TerrainPick.Invalid(PickFailure.NoTerrain);

        /// <summary>How many times the terrain was actually picked.</summary>
        public int PickCount { get; private set; }

        /// <summary>Forces a new pick on the next update (terrain or exclusions changed).</summary>
        public void Invalidate() => _dirty = true;

        public void Reset(PickFailure reason = PickFailure.NoTerrain)
        {
            Pick = TerrainPick.Invalid(reason);
            _dirty = true;
        }

        public void Update(in PointerFrame frame, TerrainView terrain, Camera camera, ExclusionMask exclusions)
        {
            if (camera == null || terrain == null || terrain.Picker == null)
            {
                Reset();
                return;
            }

            if (!frame.HasPointer)
            {
                Pick = TerrainPick.Invalid(PickFailure.Miss);
                _lastHadPointer = false;
                return;
            }

            if (frame.OverUi)
            {
                Pick = TerrainPick.Invalid(PickFailure.BlockedByUi);
                _lastOverUi = true;
                return;
            }

            var t = camera.transform;
            bool changed = _dirty || !_lastHadPointer || _lastOverUi || frame.Position != _lastPosition ||
                           t.position != _lastCameraPosition || t.rotation != _lastCameraRotation ||
                           camera.fieldOfView != _lastFieldOfView || camera.pixelRect != _lastPixelRect;
            if (!changed) return;

            Pick = TerrainPointer.Pick(terrain, camera, frame.Position, exclusions);
            PickCount++;
            _dirty = false;
            _lastHadPointer = true;
            _lastOverUi = false;
            _lastPosition = frame.Position;
            _lastCameraPosition = t.position;
            _lastCameraRotation = t.rotation;
            _lastFieldOfView = camera.fieldOfView;
            _lastPixelRect = camera.pixelRect;
        }
    }

    /// <summary>Reads one <see cref="PointerFrame"/> from the mouse and keyboard.</summary>
    public static class PointerInput
    {
        public static PointerFrame Read(Camera camera, TerrainInspectionPanel panel)
        {
            var mouse = Mouse.current;
            if (mouse == null || camera == null || !Application.isFocused) return default;

            var position = mouse.position.ReadValue();
            var keyboard = UiFocus.IsTyping ? null : Keyboard.current; // typed letters belong to the text field
            return new PointerFrame
            {
                Position = position,
                HasPointer = camera.pixelRect.Contains(position),
                PrimaryPressed = mouse.leftButton.wasPressedThisFrame,
                PrimaryReleased = mouse.leftButton.wasReleasedThisFrame,
                CameraModifier = keyboard != null && keyboard.altKey.isPressed,
                Cancel = keyboard != null && keyboard.escapeKey.wasPressedThisFrame,
                Undo = keyboard != null && (keyboard.backspaceKey.wasPressedThisFrame || keyboard.deleteKey.wasPressedThisFrame),
                Confirm = keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame),
                WidthStep = keyboard == null ? 0 : (keyboard.rightBracketKey.wasPressedThisFrame ? 1 : 0) - (keyboard.leftBracketKey.wasPressedThisFrame ? 1 : 0),
                OverUi = IsOverUi(position, panel),
            };
        }

        /// <summary>Whether a screen position is over the game's interface, the inspection panel or a uGUI element.</summary>
        public static bool IsOverUi(Vector2 screenPosition, TerrainInspectionPanel panel)
        {
            if (UiFocus.IsOver(screenPosition)) return true;
            if (panel != null && panel.BlocksPointer(screenPosition, Screen.height)) return true;
            var events = EventSystem.current;
            return events != null && events.IsPointerOverGameObject();
        }
    }
}
