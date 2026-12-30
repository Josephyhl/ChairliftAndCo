using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The keyboard in menus (12B.10): arrows and Tab walk from one button to the next, Enter presses the one with the ring. Only what is on
    /// top can be walked; without a menu on the screen the keys belong to the camera and this does nothing.
    /// </summary>
    public sealed class KeyWalk
    {
        const string RingClass = "ui--keys";

        readonly VisualElement _root;
        readonly Func<VisualElement> _scope;
        readonly List<VisualElement> _places = new List<VisualElement>();

        /// <param name="scope">What can be walked now: the question, window or menu on top; null for nothing.</param>
        public KeyWalk(VisualElement root, Func<VisualElement> scope)
        {
            _root = root;
            _scope = scope;
            var all = root.panel.visualTree;
            all.RegisterCallback<NavigationMoveEvent>(Move, TrickleDown.TrickleDown);
            all.RegisterCallback<PointerDownEvent>(e => Forget(), TrickleDown.TrickleDown);
            all.RegisterCallback<FocusOutEvent>(e =>
            {
                if (e.target is Button left) left.focusable = false; // a click must not leave a button behind that Space or Enter would press again
            });
        }

        /// <summary>What the ring is on, or null.</summary>
        public VisualElement Current => _root.focusController?.focusedElement as VisualElement;

        /// <summary>Whether a button has the ring: Enter is its own then.</summary>
        public bool OnButton => Current is Button;

        /// <summary>The player walks with the keys now; a click ends it.</summary>
        public bool Walking => _root.ClassListContains(RingClass);

        void Move(NavigationMoveEvent e)
        {
            _root.focusController?.IgnoreEvent(e);
            var scope = _scope();
            if (scope == null || Typing.Composes)
            {
                e.StopPropagation();
                return;
            }

            bool writing = Current is TextField || Current?.GetFirstAncestorOfType<TextField>() != null;
            if (writing && (e.direction == NavigationMoveEvent.Direction.Left || e.direction == NavigationMoveEvent.Direction.Right)) return; // through the letters
            e.StopPropagation();
            if (!FromArrows(e.direction)) return;
            Go(scope, e.direction);
        }

        /// <summary>W A S D move too, as far as Unity is concerned; here they are letters.</summary>
        static bool FromArrows(NavigationMoveEvent.Direction direction)
        {
            var keys = Keyboard.current;
            return keys == null || direction == NavigationMoveEvent.Direction.Next || direction == NavigationMoveEvent.Direction.Previous
                   || !(keys.wKey.isPressed || keys.aKey.isPressed || keys.sKey.isPressed || keys.dKey.isPressed);
        }

        /// <summary>One step from where the ring is; without a ring to the first place.</summary>
        public void Go(VisualElement scope, NavigationMoveEvent.Direction direction)
        {
            _places.Clear();
            Collect(scope);
            if (_places.Count == 0) return;
            var from = Current is VisualElement at && scope.Contains(at) ? Place(at) : null;
            int index = from != null ? _places.IndexOf(from) : -1;
            VisualElement to;
            if (index < 0) to = _places[direction == NavigationMoveEvent.Direction.Previous ? _places.Count - 1 : 0];
            else if (direction == NavigationMoveEvent.Direction.Next) to = _places[(index + 1) % _places.Count];
            else if (direction == NavigationMoveEvent.Direction.Previous) to = _places[(index + _places.Count - 1) % _places.Count];
            else to = Nearest(from, direction);
            if (to != null) Put(to);
        }

        /// <summary>Puts the ring on something.</summary>
        public void Put(VisualElement place)
        {
            _root.AddToClassList(RingClass);
            place.focusable = true;
            place.Focus();
            place.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(place);
        }

        /// <summary>Takes the ring away: the mouse is used, or a menu closed.</summary>
        public void Forget()
        {
            _root.RemoveFromClassList(RingClass);
            if (Current is Button button) button.Blur();
        }

        /// <summary>A text field has its focus on a part inside it.</summary>
        VisualElement Place(VisualElement at)
        {
            for (var e = at; e != null; e = e.hierarchy.parent)
                if (_places.Contains(e))
                    return e;
            return null;
        }

        void Collect(VisualElement e)
        {
            if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden || !e.enabledInHierarchy) return;
            if (e is Button || e is TextField)
            {
                if (!(e is IIdleButton { Idle: true } && e is ListRow)) _places.Add(e);
                return;
            }

            for (int i = 0; i < e.hierarchy.childCount; i++) Collect(e.hierarchy[i]);
        }

        VisualElement Nearest(VisualElement from, NavigationMoveEvent.Direction direction)
        {
            Rect a = from.worldBound;
            VisualElement best = null;
            float least = float.PositiveInfinity;
            foreach (var place in _places)
            {
                if (place == from) continue;
                Rect b = place.worldBound;
                // How far on it lies, and how far beside the way: what is straight ahead comes first.
                (float on, float beside) = direction switch
                {
                    NavigationMoveEvent.Direction.Up => (a.yMin - b.yMax, Gap(a.xMin, a.xMax, b.xMin, b.xMax)),
                    NavigationMoveEvent.Direction.Down => (b.yMin - a.yMax, Gap(a.xMin, a.xMax, b.xMin, b.xMax)),
                    NavigationMoveEvent.Direction.Left => (a.xMin - b.xMax, Gap(a.yMin, a.yMax, b.yMin, b.yMax)),
                    _ => (b.xMin - a.xMax, Gap(a.yMin, a.yMax, b.yMin, b.yMax)),
                };
                if (on < -4f) continue;
                float far = Mathf.Max(0f, on) + 3f * beside + 0.05f * Vector2.Distance(a.center, b.center);
                if (far >= least) continue;
                least = far;
                best = place;
            }

            return best;
        }

        static float Gap(float a0, float a1, float b0, float b1) => Mathf.Max(0f, Mathf.Max(b0 - a1, a0 - b1));
    }
}
