using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>A rounded bar filled to a share of 0–1, with an optional mark at a goal.</summary>
    public sealed class Meter : VisualElement
    {
        readonly bool _night;
        float _share = -1f, _goal = -1f;
        Color _color;

        public Meter(float height = 12f, bool night = false)
        {
            _night = night;
            pickingMode = PickingMode.Ignore;
            style.height = height;
            style.flexShrink = 0f;
            generateVisualContent += Draw;
        }

        public Meter Set(double share, Color color, double goal = -1.0)
        {
            float s = double.IsNaN(share) ? 0f : Mathf.Clamp01((float)share), g = (float)goal;
            if (Mathf.Abs(s - _share) < 0.002f && color == _color && Mathf.Abs(g - _goal) < 0.002f) return this;
            _share = s;
            _color = color;
            _goal = g;
            MarkDirtyRepaint();
            return this;
        }

        void Draw(MeshGenerationContext c)
        {
            var r = new Rect(0f, 0f, layout.width, layout.height);
            if (r.width < 4f || r.height < 2f) return;
            var p = c.painter2D;
            float radius = r.height * 0.5f;
            Paint.Fill(p, r, radius, _night ? Palette.NightWell : Palette.Hex(0xCBDBEB));
            if (_share > 0.004f)
            {
                var fill = new Rect(r.x, r.y, Mathf.Max(r.height, r.width * _share), r.height);
                Paint.Fill(p, fill, radius, Color.Lerp(_color, Color.white, 0.28f), _color);
                if (r.height >= 9f) Paint.Fill(p, new Rect(fill.x + radius * 0.7f, fill.y + r.height * 0.16f, Mathf.Max(0.1f, fill.width - radius * 1.4f), r.height * 0.2f), r.height * 0.1f, new Color(1f, 1f, 1f, 0.42f));
            }

            if (_goal > 0f && _goal < 1f)
            {
                float x = r.x + r.width * _goal;
                Paint.Line(p, new Vector2(x, r.yMin - 2.5f), new Vector2(x, r.yMax + 2.5f), 3f, _night ? Color.white : Palette.Ink);
            }
        }
    }

    /// <summary>A share drawn as a ring around whatever is inside it.</summary>
    public sealed class Dial : VisualElement
    {
        readonly float _width;
        readonly Color _track;
        float _share = -1f;
        Color _color;

        public Dial(float size, float width, Color track)
        {
            _width = width;
            _track = track;
            pickingMode = PickingMode.Ignore;
            this.Size(size, size).Class("center");
            generateVisualContent += Draw;
        }

        public Dial Set(double share, Color color)
        {
            float s = double.IsNaN(share) ? 0f : Mathf.Clamp01((float)share);
            if (Mathf.Abs(s - _share) < 0.002f && color == _color) return this;
            _share = s;
            _color = color;
            MarkDirtyRepaint();
            return this;
        }

        void Draw(MeshGenerationContext c)
        {
            var p = c.painter2D;
            var center = new Vector2(layout.width * 0.5f, layout.height * 0.5f);
            float radius = Mathf.Min(center.x, center.y) - _width * 0.5f;
            if (radius < 2f) return;
            p.lineWidth = _width;
            p.lineCap = LineCap.Round;
            p.strokeColor = _track;
            p.BeginPath();
            p.Arc(center, radius, 0f, 360f);
            p.ClosePath();
            p.Stroke();
            if (_share < 0.005f) return;
            p.strokeColor = _color;
            p.BeginPath();
            p.Arc(center, radius, -90f, -90f + Math.Min(359.9f, 360f * _share));
            p.Stroke();
        }
    }

    /// <summary>A guest's face in ski goggles, from miserable to delighted.</summary>
    public sealed class MoodFace : VisualElement
    {
        float _mood = -1f;

        public MoodFace(float size)
        {
            pickingMode = PickingMode.Ignore;
            this.Size(size, size);
            generateVisualContent += Draw;
        }

        /// <summary>0 miserable to 1 delighted; NaN when nobody can say.</summary>
        public MoodFace Set(double mood)
        {
            float m = double.IsNaN(mood) ? float.NaN : Mathf.Clamp01((float)mood);
            if (float.IsNaN(m) ? float.IsNaN(_mood) : Mathf.Abs(m - _mood) < 0.01f) return this;
            _mood = m;
            MarkDirtyRepaint();
            return this;
        }

        public static Color ColorOf(float mood) => float.IsNaN(mood) ? Palette.Hex(0x9DB2CB)
            : mood < 0.5f ? Color.Lerp(Palette.Hex(0xEF5A54), Palette.Hex(0xFFC23C), Mathf.InverseLerp(0.2f, 0.5f, mood))
            : Color.Lerp(Palette.Hex(0xFFC23C), Palette.Hex(0x4CCB86), Mathf.InverseLerp(0.5f, 0.78f, mood));

        void Draw(MeshGenerationContext c)
        {
            float s = Mathf.Min(layout.width, layout.height) / 48f;
            if (s <= 0f) return;
            var p = c.painter2D;
            var color = ColorOf(_mood);
            Vector2 At(float x, float y) => new Vector2(x, y) * s;
            Paint.Disc(p, At(24f, 25.2f), 21.5f * s, Color.Lerp(color, Palette.Ink, 0.38f));
            Paint.Disc(p, At(24f, 23.6f), 21.5f * s, color);
            p.fillColor = new Color(1f, 1f, 1f, 0.28f);
            p.BeginPath();
            p.Arc(At(24f, 23.6f), 21.5f * s, 180f, 360f);
            p.ClosePath();
            p.Fill();
            Paint.Fill(p, new Rect(1.6f * s, 14.6f * s, 44.8f * s, 6f * s), 1.5f * s, Palette.Ink);
            Paint.Fill(p, new Rect(6.4f * s, 9.6f * s, 35.2f * s, 15.6f * s), 7f * s, Color.white);
            p.fillGradient = FillGradient.MakeLinearGradient(Palette.Hex(0x3E8FE0), Palette.Hex(0x16305A), At(10f, 11f), At(36f, 25f));
            Paint.Round(p, new Rect(8.8f * s, 12f * s, 30.4f * s, 10.8f * s), 5f * s);
            p.Fill();
            Paint.Polygon(p, new Color(1f, 1f, 1f, 0.5f), At(14f, 12f), At(20f, 12f), At(15.4f, 22.8f), At(10.6f, 22.8f));
            float smile = float.IsNaN(_mood) ? 0f : Mathf.Clamp((_mood - 0.5f) * 2.6f, -1f, 1f);
            p.strokeColor = Palette.Ink;
            p.lineWidth = 3.1f * s;
            p.lineCap = LineCap.Round;
            p.BeginPath();
            float y = 34.2f - 1.4f * smile, bend = 6.4f * smile;
            p.MoveTo(At(16f, y));
            p.BezierCurveTo(At(19.6f, y + bend), At(28.4f, y + bend), At(32f, y));
            p.Stroke();
        }
    }
}
