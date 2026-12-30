using System;
using System.Collections.Generic;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>A row of rounded choices of which one is on.</summary>
    public sealed class Pills : VisualElement
    {
        readonly List<Button> _items = new List<Button>();
        readonly Action<int> _choose;

        public Pills(Action<int> choose, params string[] names)
        {
            _choose = choose;
            pickingMode = PickingMode.Ignore;
            this.Class("pills");
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var item = new Button(() => Choose(index)) { text = names[i], focusable = false };
                item.ClearClassList();
                item.Class("pill");
                _items.Add(item);
                Add(item);
            }
        }

        public int Current { get; private set; } = -1;

        public Button Pill(int index) => _items[index];

        /// <summary>Marks a choice without acting on it.</summary>
        public Pills Set(int index)
        {
            if (Current == index) return this;
            Current = index;
            for (int i = 0; i < _items.Count; i++) _items[i].EnableInClassList("pill--on", i == index);
            return this;
        }

        void Choose(int index)
        {
            this.Sound(Cue.Choose);
            if (index == Current) return;
            Set(index);
            _choose(index);
        }
    }

    /// <summary>One headline figure on a white card.</summary>
    public sealed class Tile : Plate
    {
        readonly Badge _badge;
        readonly Label _name, _value, _small;

        public Tile(string icon, Tone tone, string name) : base(PlateLook.Card, 15f)
        {
            pickingMode = PickingMode.Ignore;
            this.Class("tile");
            _badge = new Badge(icon, tone, 46f, 14f);
            _name = Kit.Text(name, "tile__label");
            _value = Kit.Text("—", "tile__value");
            _small = Kit.Text("", "tile__small");
            this.With(_badge, Kit.Column(_name, _value, _small).Grow().Margin(left: 13f));
            _small.Show(false);
        }

        public Tile Set(string value, string small = null, Color? color = null)
        {
            _value.text = value;
            _value.style.color = color ?? Palette.Ink;
            _small.text = small ?? "";
            _small.Show(!string.IsNullOrEmpty(small));
            return this;
        }

        public Tile Named(string name)
        {
            _name.text = name;
            return this;
        }

        public Tile Badged(string icon, Tone tone)
        {
            _badge.Show(icon, tone);
            return this;
        }
    }

    /// <summary>A line of a list that opens what it is about, or with nothing to open only says it.</summary>
    public sealed class ListRow : Button, IIdleButton
    {
        readonly bool _idle;

        public ListRow(Action click, params VisualElement[] cells)
        {
            focusable = false;
            ClearClassList();
            this.Class("listrow");
            foreach (var cell in cells) if (cell != null) hierarchy.Add(cell);
            _idle = click == null;
            if (click == null) return;
            clicked += () =>
            {
                this.Sound(Cue.Click);
                click();
            };
        }

        bool IIdleButton.Idle => _idle;
    }

    /// <summary>One whole split into parts: a thin bar beside the figures that name them.</summary>
    public sealed class SplitBar : VisualElement
    {
        double[] _parts = Array.Empty<double>();
        readonly Color[] _colors;

        public SplitBar(float height, params Color[] colors)
        {
            _colors = colors;
            pickingMode = PickingMode.Ignore;
            style.height = height;
            style.flexShrink = 0f;
            generateVisualContent += Draw;
        }

        public SplitBar Set(params double[] parts)
        {
            bool same = parts.Length == _parts.Length;
            for (int i = 0; same && i < parts.Length; i++) same = Math.Abs(parts[i] - _parts[i]) < 1e-9;
            if (same) return this;
            _parts = parts;
            MarkDirtyRepaint();
            return this;
        }

        void Draw(MeshGenerationContext c)
        {
            const float gap = 2f;
            float w = layout.width, h = layout.height;
            if (w < 8f) return;
            double sum = 0.0;
            int shown = 0, last = -1;
            for (int i = 0; i < _parts.Length; i++)
                if (_parts[i] > 0.0)
                {
                    sum += _parts[i];
                    shown++;
                    last = i;
                }

            var p = c.painter2D;
            if (shown == 0)
            {
                Paint.Fill(p, new Rect(0f, 0f, w, h), h * 0.5f, Palette.Hex(0xCBDBEB));
                return;
            }

            // Every part that is there can be seen, however small it is.
            const float least = 5f;
            float room = w - gap * (shown - 1) - least * shown, x = 0f, r = h * 0.5f;
            bool first = true;
            for (int i = 0; i < _parts.Length; i++)
            {
                if (_parts[i] <= 0.0) continue;
                float width = least + Mathf.Max(0f, room) * (float)(_parts[i] / sum);
                var color = _colors[i % _colors.Length];
                p.fillGradient = FillGradient.MakeLinearGradient(Color.Lerp(color, Color.white, 0.2f), color, new Vector2(0f, 0f), new Vector2(0f, h));
                Paint.Round(p, new Rect(x, 0f, width, h), first ? r : 2f, i == last ? r : 2f, i == last ? r : 2f, first ? r : 2f);
                p.Fill();
                x += width + gap;
                first = false;
            }
        }
    }

    /// <summary>A bar to the right of a middle line for what adds, to the left for what takes away.</summary>
    public sealed class SwayBar : VisualElement
    {
        double _share;

        public SwayBar(float height = 16f)
        {
            pickingMode = PickingMode.Ignore;
            style.height = height;
            style.flexShrink = 0f;
            generateVisualContent += Draw;
        }

        /// <summary>−1 all the way to the left, 1 all the way to the right.</summary>
        public SwayBar Set(double share)
        {
            share = double.IsNaN(share) ? 0.0 : Math.Clamp(share, -1.0, 1.0);
            if (Math.Abs(share - _share) < 0.002) return this;
            _share = share;
            MarkDirtyRepaint();
            return this;
        }

        void Draw(MeshGenerationContext c)
        {
            float w = layout.width, h = layout.height;
            if (w < 20f) return;
            var p = c.painter2D;
            float middle = w * 0.5f, length = Mathf.Max(Math.Abs(_share) > 1e-6 ? 3f : 0f, (float)Math.Abs(_share) * (middle - 1f));
            Paint.Fill(p, new Rect(0f, h * 0.5f - 1f, w, 2f), 1f, Palette.Hex(0xD9E5F1));
            var tone = _share >= 0.0 ? Palette.Green : Palette.Red;
            if (length > 0f)
            {
                p.fillGradient = FillGradient.MakeLinearGradient(tone.Main, tone.Dark, new Vector2(0f, 1f), new Vector2(0f, h - 1f));
                if (_share >= 0.0) Paint.Round(p, new Rect(middle + 1f, 1f, length, h - 2f), 0f, 5f, 5f, 0f);
                else Paint.Round(p, new Rect(middle - 1f - length, 1f, length, h - 2f), 5f, 0f, 0f, 5f);
                p.Fill();
            }

            Paint.Line(p, new Vector2(middle, 0f), new Vector2(middle, h), 2f, Palette.Hex(0x8CA2BD), LineCap.Butt);
        }
    }

    /// <summary>What a list or page says while it has nothing to show.</summary>
    public sealed class EmptyNote : VisualElement
    {
        readonly Label _title, _text;

        public EmptyNote(string icon, Tone tone, string title, string text = null)
        {
            pickingMode = PickingMode.Ignore;
            this.Class("empty center");
            _title = Kit.Text(title, "wrap middle empty__title");
            _text = Kit.Text(text ?? "", "wrap middle soft empty__text");
            this.With(new Badge(icon, tone, 84f, 42f), _title, _text);
        }

        public EmptyNote Say(string title, string text)
        {
            _title.text = title;
            _text.text = text;
            return this;
        }
    }
}
