using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// What the interface draws over the mountain, below its panels: outlines of what is pointed at and picked, and the colors and
    /// signs of the map views. Drawn anew every frame from the camera's view, so it stays sharp and on its place.
    /// </summary>
    public sealed class WorldMarks : VisualElement
    {
        readonly UiContext _ui;
        readonly MapViews _views;
        readonly VisualElement _signs;
        readonly List<MapSign> _pool = new List<MapSign>();
        readonly List<Rect> _taken = new List<Rect>();
        readonly List<Vector2> _left = new List<Vector2>(), _right = new List<Vector2>(), _hull = new List<Vector2>(), _corners = new List<Vector2>();
        Matrix4x4 _toClip;
        float _width, _height;
        bool _drawn;

        public WorldMarks(UiContext ui, MapViews views)
        {
            _ui = ui;
            _views = views;
            this.Class("layer");
            pickingMode = PickingMode.Ignore;
            _signs = Kit.Box("layer");
            Add(_signs);
            generateVisualContent += Draw;
        }

        /// <summary>What the pointer is on.</summary>
        public object Hovered { get; set; }

        /// <summary>Every frame, after the camera.</summary>
        public void Step()
        {
            bool any = Hovered != null || !_ui.Selection.IsEmpty || _views.Draws;
            if (!any && !_drawn) return;
            _drawn = any;
            _width = layout.width;
            _height = layout.height;
            if (!(_width > 0f)) return;
            _toClip = _ui.View.projectionMatrix * _ui.View.worldToCameraMatrix;
            PlaceSigns();
            MarkDirtyRepaint();
        }

        bool Project(Vector3 world, out Vector2 at)
        {
            var clip = _toClip * new Vector4(world.x, world.y, world.z, 1f);
            if (clip.w < 0.4f)
            {
                at = default;
                return false;
            }

            at = new Vector2((clip.x / clip.w * 0.5f + 0.5f) * _width, (0.5f - clip.y / clip.w * 0.5f) * _height);
            return true;
        }

        void PlaceSigns()
        {
            int used = 0;
            _taken.Clear();
            foreach (var sign in _views.Signs)
            {
                if (!Project(sign.At, out var at) || at.x < 60f || at.x > _width - 60f || at.y < 40f || at.y > _height - 20f) continue;
                if (used == _pool.Count)
                {
                    var made = new MapSign();
                    _pool.Add(made);
                    _signs.Add(made);
                }

                var element = _pool[used];
                element.Set(sign);
                float w = element.layout.width, h = element.layout.height;
                if (!(w > 0f)) w = 120f;
                if (!(h > 0f)) h = 40f;
                var place = new Rect(at.x - w * 0.5f, at.y - h - 10f, w, h);
                // Where another one hangs already it goes above that; with no room there only one that has to be seen is shown.
                bool clear = false;
                for (int tries = 0; !clear && tries < (sign.Always ? 5 : 2); tries++)
                {
                    int hit = _taken.FindIndex(other => other.Overlaps(place));
                    clear = hit < 0;
                    if (!clear) place.y = _taken[hit].yMin - h - 1f;
                }

                clear = clear || !_taken.Exists(other => other.Overlaps(place));

                if (!clear && !sign.Always) continue;
                _taken.Add(new Rect(place.x - 4f, place.y - 3f, place.width + 8f, place.height + 6f));
                element.style.translate = new Translate(place.x, place.y);
                element.Show(true);
                used++;
            }

            for (int i = used; i < _pool.Count; i++) _pool[i].Show(false);
        }

        void Draw(MeshGenerationContext c)
        {
            if (!_drawn || !(_width > 0f)) return;
            foreach (var (shape, color, line) in _views.Colored)
                if (line) Rope(c, shape, 3.2f, color, color.Fade(0f), 0f);
                else Ribbon(c, shape, color, Color.Lerp(color, Color.white, 0.45f).Fade(0.95f), 1.6f);
            float beat = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f);
            var s = _ui.Selection;
            object picked = (object)s.Guest ?? (object)s.Lift ?? (object)s.Trail ?? s.Building;
            if (Hovered != null && !ReferenceEquals(Hovered, picked)) Outline(c, Hovered, 0.62f, 0f);
            if (picked != null) Outline(c, picked, 1f, beat);
        }

        void Outline(MeshGenerationContext c, object what, float strength, float beat)
        {
            switch (what)
            {
                case BuiltTrail trail:
                {
                    var color = trail.Difficulty.Level == DifficultyLevel.Green ? Palette.Green.Main : trail.Difficulty.Level == DifficultyLevel.Blue ? Palette.Blue.Main : Palette.Hex(0x3A4A63);
                    Ribbon(c, _ui.Places.Of(trail), color.Fade((0.5f + 0.16f * beat) * strength), Color.white.Fade(0.95f * strength), 3f);
                    break;
                }
                case BuiltLift lift:
                    Rope(c, _ui.Places.Of(lift), 5.5f + 1.5f * beat, Palette.Amber.Main.Fade(0.95f * strength), Color.white.Fade(0.9f * strength), 2f);
                    foreach (bool upper in new[] { false, true })
                        if (Project(_ui.Places.StationOf(lift, upper).center, out var at)) Halo(c.painter2D, at, 13f + 2f * beat, Palette.Amber.Main, strength);
                    break;
                case FacilitySite site:
                    Box(c, site, strength, beat);
                    break;
                case Guest guest:
                    if (_ui.Places.Of(guest) is Vector3 feet) Person(c.painter2D, feet, strength, beat);
                    break;
            }
        }

        static void Halo(Painter2D p, Vector2 at, float radius, Color color, float strength)
        {
            Paint.Disc(p, at, radius + 3f, Color.white.Fade(0.9f * strength));
            Paint.Disc(p, at, radius, color.Fade(strength));
            Paint.Disc(p, at, radius * 0.42f, Color.white.Fade(strength));
        }

        void Person(Painter2D p, Vector3 feet, float strength, float beat)
        {
            if (!Project(feet, out var low) || !Project(feet + Vector3.up * 2.1f, out var high)) return;
            float body = Mathf.Max(4f, low.y - high.y), ring = Mathf.Clamp(body * 0.42f, 7f, 60f);
            p.strokeColor = Color.white.Fade(0.95f * strength);
            p.lineWidth = 3f;
            p.BeginPath();
            for (int i = 0; i <= 28; i++)
            {
                float a = i / 28f * Mathf.PI * 2f;
                var at = low + new Vector2(Mathf.Cos(a) * ring, Mathf.Sin(a) * ring * 0.42f);
                if (i == 0) p.MoveTo(at); else p.LineTo(at);
            }

            p.ClosePath();
            p.Stroke();
            float y = high.y - 8f - 7f * beat;
            Vector2 A(float x, float up) => new Vector2(low.x + x, y - up);
            Paint.Polygon(p, Palette.Ink.Fade(0.35f * strength), A(-15f, 18f), A(15f, 18f), A(0f, -4f));
            Paint.Polygon(p, Color.white.Fade(strength), A(-14f, 20f), A(14f, 20f), A(0f, 0f));
            Paint.Polygon(p, Palette.Green.Main.Fade(strength), A(-9f, 17f), A(9f, 17f), A(0f, 4.4f));
        }

        void Box(MeshGenerationContext c, FacilitySite site, float strength, float beat)
        {
            var (center, turn, size) = _ui.Places.BoxOf(site);
            var half = size * 0.5f + new Vector3(0.6f, 0.2f, 0.6f);
            _corners.Clear();
            for (int i = 0; i < 8; i++)
            {
                var corner = center + turn * new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z);
                if (!Project(corner, out var at)) return;
                _corners.Add(at);
            }

            Hull(_corners, _hull);
            if (_hull.Count < 3) return;
            var p = c.painter2D;
            p.lineJoin = LineJoin.Round;
            void Around()
            {
                p.BeginPath();
                p.MoveTo(_hull[0]);
                for (int i = 1; i < _hull.Count; i++) p.LineTo(_hull[i]);
                p.ClosePath();
            }

            p.fillColor = Palette.Coral.Main.Fade((0.10f + 0.06f * beat) * strength);
            Around();
            p.Fill();
            p.strokeColor = Palette.Coral.Dark.Fade(0.55f * strength);
            p.lineWidth = 6f;
            Around();
            p.Stroke();
            p.strokeColor = Color.white.Fade(strength);
            p.lineWidth = 3f;
            Around();
            p.Stroke();
        }

        /// <summary>The outline of points as a rubber band would lie around them.</summary>
        static void Hull(List<Vector2> points, List<Vector2> hull)
        {
            points.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            hull.Clear();
            float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            foreach (var at in points)
            {
                while (hull.Count >= 2 && Turn(hull[hull.Count - 2], hull[hull.Count - 1], at) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(at);
            }

            int lower = hull.Count + 1;
            for (int i = points.Count - 2; i >= 0; i--)
            {
                while (hull.Count >= lower && Turn(hull[hull.Count - 2], hull[hull.Count - 1], points[i]) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(points[i]);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        void Ribbon(MeshGenerationContext c, Places.Shape shape, Color fill, Color edge, float edgeWidth)
        {
            _left.Clear();
            _right.Clear();
            for (int i = 0; i < shape.Left.Length; i++)
            {
                if (!Project(shape.Left[i], out var a) || !Project(shape.Right[i], out var b))
                {
                    Strip(c, fill, edge, edgeWidth);
                    continue;
                }

                var across = b - a;
                float width = across.magnitude;
                if (width < 5f)
                {
                    // Seen from far away or along its own surface it still has to be a line.
                    var along = Along(shape, i);
                    var side = new Vector2(-along.y, along.x);
                    if (Vector2.Dot(side, across) < 0f) side = -side;
                    var middle = (a + b) * 0.5f;
                    a = middle - side * 2.5f;
                    b = middle + side * 2.5f;
                }

                _left.Add(a);
                _right.Add(b);
            }

            Strip(c, fill, edge, edgeWidth);
        }

        Vector2 Along(Places.Shape shape, int i)
        {
            Project((shape.Left[Mathf.Max(0, i - 1)] + shape.Right[Mathf.Max(0, i - 1)]) * 0.5f, out var a);
            int next = Mathf.Min(shape.Left.Length - 1, i + 1);
            Project((shape.Left[next] + shape.Right[next]) * 0.5f, out var b);
            var along = b - a;
            return along.sqrMagnitude > 1e-4f ? along.normalized : Vector2.right;
        }

        void Rope(MeshGenerationContext c, Places.Shape shape, float width, Color color, Color edge, float edgeWidth)
        {
            _left.Clear();
            _right.Clear();
            for (int i = 0; i < shape.Left.Length; i++)
            {
                if (!Project(shape.Left[i], out var at))
                {
                    Strip(c, color, edgeWidth > 0f ? edge : color, edgeWidth);
                    continue;
                }

                var along = Along(shape, i);
                var side = new Vector2(-along.y, along.x) * (width * 0.5f + edgeWidth);
                _left.Add(at - side);
                _right.Add(at + side);
            }

            Strip(c, color, edgeWidth > 0f ? edge : color, edgeWidth);
        }

        /// <summary>Draws the collected strip: a fill with an edge on both sides that fades out over a pixel and a half, then starts anew.</summary>
        void Strip(MeshGenerationContext c, Color fill, Color edge, float edgeWidth)
        {
            int n = _left.Count;
            if (n >= 2)
            {
                const int rows = 8;
                var mesh = c.Allocate(n * rows, (n - 1) * (rows - 1) * 6);
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = _left[i], b = _right[i], across = b - a;
                    float width = across.magnitude;
                    var side = width > 1e-3f ? across / width : Vector2.right;
                    float e = Mathf.Min(edgeWidth, width * 0.3f);
                    void Put(Vector2 at, Color color) => mesh.SetNextVertex(new Vertex { position = new Vector3(at.x, at.y, Vertex.nearZ), tint = color });
                    Put(a - side * 1.5f, edge.Fade(0f));
                    Put(a, edge);
                    Put(a + side * e, edge);
                    Put(a + side * e, fill);
                    Put(b - side * e, fill);
                    Put(b - side * e, edge);
                    Put(b, edge);
                    Put(b + side * 1.5f, edge.Fade(0f));
                }

                for (int i = 0; i + 1 < n; i++)
                for (int k = 0; k + 1 < rows; k++)
                {
                    // Clockwise on the screen, or the panel leaves them out: a strip runs away from its left edge.
                    ushort at = (ushort)(i * rows + k), next = (ushort)(at + rows);
                    mesh.SetNextIndex(at);
                    mesh.SetNextIndex(next);
                    mesh.SetNextIndex((ushort)(at + 1));
                    mesh.SetNextIndex(next);
                    mesh.SetNextIndex((ushort)(next + 1));
                    mesh.SetNextIndex((ushort)(at + 1));
                }
            }

            _left.Clear();
            _right.Clear();
        }
    }

    /// <summary>A small sign of a map view, hung over its place.</summary>
    public sealed class MapSign : VisualElement
    {
        readonly Icon _icon;
        readonly DifficultyMark _mark;
        readonly Label _text, _small;

        public MapSign()
        {
            pickingMode = PickingMode.Ignore;
            usageHints = UsageHints.DynamicTransform;
            this.Class("mapsign");
            var plate = new Plate(PlateLook.Night, 11f, false, 4).Class("mapsign__plate");
            plate.pickingMode = PickingMode.Ignore;
            _icon = new Icon("info", 20f);
            _mark = new DifficultyMark(20f);
            _text = Kit.Text("", "night mapsign__text");
            _small = Kit.Text("", "night-soft mapsign__small");
            Add(plate.With(_icon, _mark, Kit.Column(_text, _small).Margin(left: 7f)));
        }

        public void Set(MapViews.Sign sign)
        {
            _icon.Show(sign.Level == null);
            _mark.Show(sign.Level != null);
            if (sign.Level != null) _mark.Set(sign.Level);
            else _icon.Show(sign.Icon).Tint(sign.Color);
            _text.text = sign.Text;
            _small.Show(sign.Small != null);
            _small.text = sign.Small ?? "";
        }
    }
}
