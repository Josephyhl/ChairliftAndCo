using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// A trail from its top (left) to its bottom, a field for each stretch: its color, how full it is and a dot where something stands. With a
    /// <c>choose</c> it can be clicked and dragged over to pick stretches.
    /// </summary>
    public sealed class StretchStrip : VisualElement
    {
        /// <summary>One field: filled up to <see cref="Share"/> with a color; <see cref="Dots"/> say what stands there, rings on top of them what is <see cref="Planned"/>.</summary>
        public struct Field
        {
            public Color Color;
            public float Share;
            public int Dots, Planned;

            public bool Same(in Field other) => Color == other.Color && Mathf.Abs(Share - other.Share) < 0.01f && Dots == other.Dots && Planned == other.Planned;
        }

        readonly List<Field> _fields = new List<Field>();
        readonly Action<int, int> _choose;
        int _from = -1, _to = -1, _start = -1;

        public StretchStrip(float height, Action<int, int> choose = null)
        {
            _choose = choose;
            pickingMode = choose != null ? PickingMode.Position : PickingMode.Ignore;
            style.height = height;
            style.flexShrink = 0f;
            generateVisualContent += Draw;
            if (choose == null) return;
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || _fields.Count == 0) return;
                _start = At(e.localPosition.x);
                this.CapturePointer(e.pointerId);
                Choose(_start);
                e.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_start >= 0) Choose(At(e.localPosition.x));
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                _start = -1;
                this.ReleasePointer(e.pointerId);
            });
            RegisterCallback<PointerCaptureOutEvent>(e => _start = -1);
        }

        int At(float x) => Mathf.Clamp((int)(x / Mathf.Max(1f, layout.width) * _fields.Count), 0, _fields.Count - 1);

        void Choose(int at)
        {
            int from = Math.Min(_start, at), to = Math.Max(_start, at);
            if (from == _from && to == _to) return;
            Mark(from, to);
            _choose(from, to);
        }

        /// <summary>Frames the stretches from one to another; −1 for none.</summary>
        public void Mark(int from, int to)
        {
            if (from == _from && to == _to) return;
            _from = from;
            _to = to;
            MarkDirtyRepaint();
        }

        public void Set(int count, Func<int, Field> fieldOf)
        {
            bool same = count == _fields.Count;
            for (int i = 0; i < count; i++)
            {
                var field = fieldOf(i);
                if (i < _fields.Count)
                {
                    same &= field.Same(_fields[i]);
                    _fields[i] = field;
                }
                else _fields.Add(field);
            }

            if (_fields.Count > count) _fields.RemoveRange(count, _fields.Count - count);
            if (!same) MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext c)
        {
            int n = _fields.Count;
            float w = layout.width, h = layout.height, step = n > 0 ? w / n : 0f, gap = step > 7f ? 1.5f : 0.6f;
            if (n == 0 || w < 8f) return;
            var p = c.painter2D;
            for (int i = 0; i < n; i++)
            {
                var r = new Rect(i * step + gap * 0.5f, 0f, step - gap, h);
                Paint.Fill(p, r, 2.5f, Palette.Hex(0xDCE7F2));
                float full = Mathf.Clamp01(_fields[i].Share) * h;
                if (full > 0.5f) Paint.Fill(p, new Rect(r.x, h - full, r.width, full), 2.5f, _fields[i].Color);
                float dot = Mathf.Min(2.4f, r.width * 0.22f);
                for (int d = 0; d < _fields[i].Dots + _fields[i].Planned; d++)
                {
                    var at = new Vector2(r.center.x, h - 4.5f - d * (dot * 2f + 1.6f));
                    Paint.Disc(p, at, dot, d < _fields[i].Dots ? Palette.Ink : Palette.Blue.Dark);
                    if (d >= _fields[i].Dots) Paint.Disc(p, at, dot * 0.55f, Color.white);
                }
            }

            if (_from >= 0) Paint.Ring(p, new Rect(_from * step, 0.5f, (_to - _from + 1) * step, h - 1f), 4f, 2.5f, Palette.Blue.Dark);
        }
    }
}
