using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The bubble that explains what the pointer rests on, and why a pale button cannot be used.</summary>
    public sealed class Tips
    {
        const long DelayMilliseconds = 260;

        readonly VisualElement _layer;
        readonly Plate _bubble;
        readonly Label _title, _text, _key;
        readonly VisualElement _keyBox;
        VisualElement _over;
        Func<(string Title, string Text)> _content;
        IVisualElementScheduledItem _wait;
        Vector2 _pressedAt = new Vector2(float.NaN, 0f);

        public Tips(VisualElement layer)
        {
            _layer = layer;
            _title = Kit.Text("", "tip__title");
            _text = Kit.Text("", "tip__text");
            _key = Kit.Text("", "tip__key");
            _keyBox = Kit.Box("tip__keybox", _key);
            _bubble = new Plate(PlateLook.Night, 12f, false, 5).Class("tip pop");
            _bubble.pickingMode = PickingMode.Ignore;
            _bubble.With(Kit.Row(_title, _keyBox), _text);
            layer.Add(_bubble);
            _bubble.Show(false);
            _bubble.RegisterCallback<GeometryChangedEvent>(e => Place());
            layer.RegisterCallback<AttachToPanelEvent>(e => e.destinationPanel.visualTree.RegisterCallback<PointerDownEvent>(p => _pressedAt = p.position, TrickleDown.TrickleDown));
        }

        /// <summary>Explains an element while the pointer rests on it; the words are asked for when shown, so they can be current.</summary>
        public T On<T>(T element, Func<(string Title, string Text)> content, string key = null) where T : VisualElement
        {
            if (element.pickingMode == PickingMode.Ignore) element.pickingMode = PickingMode.Position;
            // What a click puts under a resting pointer keeps quiet until the pointer moves.
            bool held = false;
            element.RegisterCallback<PointerEnterEvent>(e =>
            {
                held = Resting(e.position);
                if (!held) Wait(element, content, key);
            });
            element.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!held || Resting(e.position)) return;
                held = false;
                Wait(element, content, key);
            });
            element.RegisterCallback<PointerLeaveEvent>(e => Leave(element));
            element.RegisterCallback<PointerDownEvent>(e => Leave(element), TrickleDown.TrickleDown);
            element.RegisterCallback<DetachFromPanelEvent>(e => Leave(element));
            if (element is PuffButton button) button.Refused += b => Open(b, content, key);
            return element;
        }

        public T On<T>(T element, string title, string text = null, string key = null) where T : VisualElement => On(element, () => (title, text), key);

        bool Resting(Vector2 at) => Vector2.Distance(at, _pressedAt) < 6f;

        void Wait(VisualElement element, Func<(string, string)> content, string key)
        {
            _wait?.Pause();
            _wait = _layer.schedule.Execute(() => Open(element, content, key)).StartingIn(DelayMilliseconds);
        }

        void Leave(VisualElement element)
        {
            _wait?.Pause();
            if (_over != element) return;
            _over = null;
            _content = null;
            _bubble.RemoveFromClassList("pop--in");
            _bubble.Show(false);
        }

        void Open(VisualElement element, Func<(string Title, string Text)> content, string key)
        {
            if (element.panel == null) return;
            _wait?.Pause();
            _over = element;
            _content = content;
            _key.text = key ?? "";
            _keyBox.Show(key != null);
            if (!Write())
            {
                Leave(element);
                return;
            }

            _bubble.Show(true);
            _bubble.AddToClassList("pop--in");
            _bubble.BringToFront();
            Place();
        }

        bool Write()
        {
            var (title, text) = _content();
            if (_over is PuffButton { Blocked: { } reason }) text = string.IsNullOrEmpty(text) ? reason : text + "\n" + reason;
            _title.text = title ?? "";
            _text.text = text ?? "";
            _title.Show(!string.IsNullOrEmpty(title));
            _text.Show(!string.IsNullOrEmpty(text));
            return !string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(text);
        }

        /// <summary>Keeps the open bubble's words current.</summary>
        public void Refresh()
        {
            if (_over == null) return;
            if (_over.panel == null || !_over.visible) Leave(_over);
            else if (!Write()) Leave(_over);
        }

        /// <summary>How far below its element a bubble clears the hand of the pointer that rests there (A14).</summary>
        const float PastTheHand = 30f;

        /// <summary>Above the element if there is room, else below it, and always inside the screen.</summary>
        void Place()
        {
            if (_over == null || _over.panel == null) return;
            Rect at = _layer.WorldToLocal(_over.worldBound), all = _layer.contentRect;
            float w = _bubble.layout.width, h = _bubble.layout.height;
            if (float.IsNaN(w) || w <= 0f) return;
            float x = Mathf.Clamp(at.center.x - w * 0.5f, 12f, Mathf.Max(12f, all.width - w - 12f));
            float y = at.yMin - h - 14f;
            if (y < 12f) y = Mathf.Min(at.yMax + PastTheHand, all.height - h - 12f);
            _bubble.style.left = x;
            _bubble.style.top = y;
        }
    }
}
