using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// One figure of the finished days, side by side: columns from a zero line for amounts that go both ways, a line for a level.
    /// The day under the pointer is marked and told about, and a click opens it.
    /// </summary>
    public sealed class DayChart : VisualElement
    {
        /// <summary>The latest days that are shown.</summary>
        public const int MostDays = 30;

        const float Left = 70f, Right = 16f, Top = 30f, Bottom = 30f, WidestColumn = 24f;

        readonly List<(int Day, double Value)> _points = new List<(int, double)>();
        readonly List<Label> _ticks = new List<Label>(), _days = new List<Label>();
        readonly Label _last, _readTitle, _readText;
        readonly Plate _readout;
        readonly Func<int, (string Title, string Text)> _tell;
        readonly Func<int, bool, string> _name;
        bool _columns;
        Func<double, string> _axis = Kit.Number;
        Color _up = Palette.Blue.Dark, _down = Palette.Red.Main;
        double _low, _high = 1.0, _step = 1.0;
        int _over = -1;

        /// <param name="tell">What to say about a day, by its number.</param>
        /// <param name="name">What to write under a day; the flag tells whether there is room for more than a word.</param>
        public DayChart(Func<int, (string Title, string Text)> tell, Func<int, bool, string> name, Action<int> choose)
        {
            _tell = tell;
            _name = name;
            this.Class("daychart");
            pickingMode = PickingMode.Position;
            generateVisualContent += Draw;
            _last = Kit.Text("", "bold daychart__last");
            Add(_last);
            _readTitle = Kit.Text("", "tip__title");
            _readText = Kit.Text("", "tip__text");
            _readout = new Plate(PlateLook.Night, 12f, false, 8).Class("daychart__readout").With(_readTitle, _readText);
            _readout.pickingMode = PickingMode.Ignore;
            Add(_readout);
            _readout.Show(false);
            RegisterCallback<GeometryChangedEvent>(e => Place());
            _readout.RegisterCallback<GeometryChangedEvent>(e => PlaceReadout());
            RegisterCallback<PointerMoveEvent>(e => Over(At(e.localPosition.x)));
            RegisterCallback<PointerLeaveEvent>(e => Over(-1));
            if (choose != null)
                this.OnClick(e =>
                {
                    int at = At(e.localPosition.x);
                    if (at >= 0) choose(_points[at].Day);
                });
        }

        /// <summary>Shows a figure by day, in order; <paramref name="up"/> colors a line or gains, <paramref name="down"/> losses.</summary>
        public void Set(IReadOnlyList<(int Day, double Value)> points, bool columns, Func<double, string> axis, Color up, Color down)
        {
            int from = Math.Max(0, points.Count - MostDays), n = points.Count - from;
            bool same = n == _points.Count && columns == _columns && up == _up;
            for (int i = 0; same && i < n; i++) same = _points[i].Equals(points[from + i]);
            if (same) return;
            _points.Clear();
            for (int i = from; i < points.Count; i++) _points.Add(points[i]);
            _columns = columns;
            _axis = axis;
            _up = up;
            _down = down;
            Range();
            Over(-1);
            Place();
            MarkDirtyRepaint();
        }

        /// <summary>Round steps from the lowest to the highest value; columns always start from zero.</summary>
        void Range()
        {
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            foreach (var point in _points)
            {
                if (double.IsNaN(point.Value)) continue;
                low = Math.Min(low, point.Value);
                high = Math.Max(high, point.Value);
            }

            if (double.IsInfinity(low)) low = high = 0.0;
            low = Math.Min(0.0, low);
            high = Math.Max(0.0, high);
            if (high - low < 1e-9) high = low + 1.0;
            double rough = (high - low) / 4.0, power = Math.Pow(10.0, Math.Floor(Math.Log10(rough))), lead = rough / power;
            _step = (lead <= 1.0 ? 1.0 : lead <= 2.0 ? 2.0 : lead <= 2.5 ? 2.5 : lead <= 5.0 ? 5.0 : 10.0) * power;
            _low = Math.Floor(low / _step + 1e-9) * _step;
            _high = Math.Ceiling(high / _step - 1e-9) * _step;
        }

        float Slot => _points.Count > 0 ? (layout.width - Left - Right) / Mathf.Max(7, _points.Count) : 0f;

        float X(int i) => Left + Slot * (i + 0.5f);

        float Y(double value) => Top + (layout.height - Top - Bottom) * (float)((_high - value) / (_high - _low));

        int At(float x)
        {
            if (_points.Count == 0 || Slot <= 0f || x < Left - 4f) return -1;
            int i = Mathf.FloorToInt((x - Left) / Slot);
            return i >= 0 && i < _points.Count ? i : -1;
        }

        void Over(int index)
        {
            if (index == _over) return;
            _over = index;
            _readout.Show(index >= 0);
            EnableInClassList("daychart--over", index >= 0);
            if (index >= 0)
            {
                var (title, text) = _tell(_points[index].Day);
                _readTitle.text = title;
                _readText.text = text;
                PlaceReadout();
            }

            MarkDirtyRepaint();
        }

        void PlaceReadout()
        {
            if (_over < 0 || _over >= _points.Count || float.IsNaN(_readout.layout.width)) return;
            float w = _readout.layout.width, h = _readout.layout.height, x = X(_over), right = x + 20f;
            _readout.style.left = right + w < layout.width ? right : Mathf.Max(0f, x - 20f - w);
            _readout.style.top = Mathf.Clamp(Y(Math.Max(0.0, _points[_over].Value)) - h * 0.5f, 0f, Mathf.Max(0f, layout.height - h));
        }

        Label Text(List<Label> pool, int i, string classes)
        {
            while (pool.Count <= i)
            {
                var label = Kit.Text("", classes);
                pool.Add(label);
                Insert(0, label);
            }

            pool[i].Show(true);
            return pool[i];
        }

        void Place()
        {
            foreach (var label in _ticks) label.Show(false);
            foreach (var label in _days) label.Show(false);
            _last.Show(false);
            if (float.IsNaN(layout.width) || layout.width < 100f || _points.Count == 0) return;
            int n = 0;
            for (double v = _low; v <= _high + _step * 0.5; v += _step)
            {
                var label = Text(_ticks, n++, "soft daychart__tick");
                label.text = _axis(Math.Abs(v) < _step * 1e-6 ? 0.0 : v);
                label.style.top = Y(v) - 11f;
            }

            int every = Mathf.Max(1, Mathf.CeilToInt(64f / Mathf.Max(1f, Slot)));
            n = 0;
            for (int i = 0; i < _points.Count; i++)
            {
                if ((_points.Count - 1 - i) % every != 0) continue;
                var label = Text(_days, n++, "soft daychart__day");
                label.text = _name(_points[i].Day, every == 1 && Slot > 84f);
                label.style.left = X(i) - 40f;
                label.style.top = layout.height - Bottom + 5f;
            }

            var end = _points[_points.Count - 1];
            if (double.IsNaN(end.Value)) return;
            _last.Show(true);
            _last.text = _axis(end.Value);
            _last.style.left = X(_points.Count - 1) - 60f;
            _last.style.top = end.Value >= 0.0 ? Y(end.Value) - (_columns ? 25f : 34f) : Y(end.Value) + 3f;
        }

        void Draw(MeshGenerationContext c)
        {
            float w = layout.width, h = layout.height;
            if (w < 100f || h < 60f || _points.Count == 0) return;
            var p = c.painter2D;
            for (double v = _low; v <= _high + _step * 0.5; v += _step)
            {
                bool zero = Math.Abs(v) < _step * 1e-6;
                float y = Mathf.Round(Y(v)) + 0.5f;
                Paint.Line(p, new Vector2(Left, y), new Vector2(w - Right, y), zero ? 1.6f : 1f, zero ? Palette.Hex(0x9FB4CC) : Palette.Hex(0xD8E4F0), LineCap.Butt);
            }

            if (_over >= 0) Paint.Fill(p, new Rect(X(_over) - Slot * 0.5f + 1f, Top - 6f, Slot - 2f, h - Top - Bottom + 10f), 8f, new Color(0.18f, 0.5f, 0.9f, 0.1f));
            if (_columns) Columns(p);
            else Level(p);
        }

        void Columns(Painter2D p)
        {
            float width = Mathf.Clamp(Slot - 4f, 3f, WidestColumn), zero = Y(0.0);
            for (int i = 0; i < _points.Count; i++)
            {
                double value = _points[i].Value;
                if (double.IsNaN(value)) continue;
                float y = Y(value), x = X(i) - width * 0.5f;
                var color = value >= 0.0 ? _up : _down;
                p.fillColor = i == _over ? Color.Lerp(color, Color.white, 0.22f) : color;
                if (Mathf.Abs(y - zero) < 1.5f) Paint.Round(p, new Rect(x, zero - 1f, width, 2f), 0f);
                else if (value >= 0.0) Paint.Round(p, new Rect(x, y, width, zero - y), 4f, 4f, 0f, 0f);
                else Paint.Round(p, new Rect(x, zero, width, y - zero), 0f, 0f, 4f, 4f);
                p.Fill();
            }
        }

        void Level(Painter2D p)
        {
            int first = -1, last = -1;
            for (int i = 0; i < _points.Count; i++)
                if (!double.IsNaN(_points[i].Value))
                {
                    if (first < 0) first = i;
                    last = i;
                }

            if (first < 0) return;
            float zero = Y(0.0);
            if (last > first)
            {
                p.fillColor = _up.Fade(0.12f);
                p.BeginPath();
                p.MoveTo(new Vector2(X(first), zero));
                for (int i = first; i <= last; i++) if (!double.IsNaN(_points[i].Value)) p.LineTo(new Vector2(X(i), Y(_points[i].Value)));
                p.LineTo(new Vector2(X(last), zero));
                p.ClosePath();
                p.Fill();
                p.strokeColor = _up;
                p.lineWidth = 2.5f;
                p.lineJoin = LineJoin.Round;
                p.lineCap = LineCap.Round;
                p.BeginPath();
                p.MoveTo(new Vector2(X(first), Y(_points[first].Value)));
                for (int i = first + 1; i <= last; i++) if (!double.IsNaN(_points[i].Value)) p.LineTo(new Vector2(X(i), Y(_points[i].Value)));
                p.Stroke();
            }

            void Dot(int i)
            {
                var at = new Vector2(X(i), Y(_points[i].Value));
                Paint.Disc(p, at, 7.5f, Color.white);
                Paint.Disc(p, at, 5.5f, _up);
            }

            if (_points.Count <= 10) for (int i = first; i <= last; i++) { if (!double.IsNaN(_points[i].Value)) Dot(i); }
            else Dot(last);
            if (_over >= 0 && !double.IsNaN(_points[_over].Value)) Dot(_over);
        }
    }
}
