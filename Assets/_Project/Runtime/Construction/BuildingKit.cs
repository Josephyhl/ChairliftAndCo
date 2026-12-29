using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Parts of buildings in the look of the lifts (D75, owner A12): walls of field stone, logs and boards with real
    /// openings, windows with a warm glow, roofs with shingles, rafters and a quilt of snow, chimneys, railings and carved
    /// letters. Everything is drawn into a <see cref="PropMeshBuilder"/> with vertex colors; nothing is loaded. Small
    /// irregularities come from a fixed hash of a part's place, so a building always looks the same.
    /// Walls are described in their own space: X along the wall, Y up, +Z out of it. Seen from outside, +X is to the left.
    /// </summary>
    static class BuildingKit
    {
        // Vertex colors, linear. Alpha is the share of scene lighting (below 1: partly lit by itself).
        public static readonly Color Snow = new Color(0.86f, 0.90f, 0.97f);
        public static readonly Color Stone = new Color(0.245f, 0.225f, 0.215f);
        public static readonly Color Mortar = new Color(0.115f, 0.110f, 0.115f);
        public static readonly Color Wood = new Color(0.300f, 0.140f, 0.060f);
        public static readonly Color WoodPale = new Color(0.460f, 0.265f, 0.125f);
        public static readonly Color WoodDark = new Color(0.120f, 0.056f, 0.028f);
        public static readonly Color Cream = new Color(0.74f, 0.66f, 0.53f);
        public static readonly Color White = new Color(0.80f, 0.80f, 0.78f);
        public static readonly Color Iron = new Color(0.040f, 0.046f, 0.058f);
        public static readonly Color Steel = new Color(0.30f, 0.33f, 0.38f);
        public static readonly Color Slate = new Color(0.085f, 0.090f, 0.110f);
        public static readonly Color Needles = new Color(0.022f, 0.090f, 0.050f);
        public static readonly Color Ice = new Color(0.56f, 0.74f, 0.92f, 0.75f);
        public static readonly Color Lamplight = new Color(1.00f, 0.62f, 0.22f, 0.05f);

        static readonly Color GlassLow = new Color(0.050f, 0.085f, 0.130f, 0.80f);
        static readonly Color GlassHigh = new Color(0.120f, 0.200f, 0.300f, 0.80f);
        static readonly Color GlowLow = new Color(0.98f, 0.50f, 0.150f, 0.35f);
        static readonly Color GlowHigh = new Color(0.46f, 0.180f, 0.060f, 0.45f);

        // ---- Small irregularities ----

        /// <summary>A number in [0, 1) fixed by three whole numbers.</summary>
        public static float Hash(int a, int b, int c = 0)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263 + c * 1274126177) ^ 0x9E3779B9u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h = (h ^ (h >> 15)) * 2246822519u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        /// <summary>Smooth noise in [−1, 1] along a line, one swing per unit.</summary>
        public static float Wave(float x, int salt)
        {
            int i = Mathf.FloorToInt(x);
            float t = x - i;
            return 2f * Mathf.Lerp(Hash(i, salt), Hash(i + 1, salt), t * t * (3f - 2f * t)) - 1f;
        }

        /// <summary>Smooth noise in [−1, 1] over a plane, one swing per unit.</summary>
        public static float Wave(float x, float y, int salt)
        {
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y);
            float t = x - i, u = y - j;
            t = t * t * (3f - 2f * t);
            u = u * u * (3f - 2f * u);
            return 2f * Mathf.Lerp(Mathf.Lerp(Hash(i, j, salt), Hash(i + 1, j, salt), t), Mathf.Lerp(Hash(i, j + 1, salt), Hash(i + 1, j + 1, salt), t), u) - 1f;
        }

        /// <summary>The color brighter or darker by a factor; its share of scene lighting stays.</summary>
        public static Color Shade(Color c, float factor) => new Color(c.r * factor, c.g * factor, c.b * factor, c.a);

        /// <summary>One board's or stone's own tone.</summary>
        static Color Vary(Color c, float amount, int a, int b, int salt)
        {
            float light = 1f + amount * (2f * Hash(a, b, salt) - 1f), warm = 1f + 0.35f * amount * (2f * Hash(b, a, salt + 7) - 1f);
            return new Color(c.r * light * warm, c.g * light, c.b * light / warm, c.a);
        }

        // ---- Placing ----

        /// <summary>Draws in a space moved to <paramref name="at"/> and turned: +Z looks along <paramref name="yaw"/> (0° +Z, 90° +X).</summary>
        public static void In(PropMeshBuilder m, Vector3 at, float yaw, Action draw) => In(m, Matrix4x4.TRS(at, Quaternion.Euler(0f, yaw, 0f), Vector3.one), draw);

        public static void In(PropMeshBuilder m, Matrix4x4 place, Action draw)
        {
            var before = m.Transform;
            m.Transform = before * place;
            draw();
            m.Transform = before;
        }

        // ---- Walls ----

        /// <summary>What a wall is faced with.</summary>
        public sealed class Facing
        {
            public Color Color;
            public float Row = 0.28f, RowJitter;
            public float Length = 3.0f, LengthJitter = 0.5f;
            public float Gap = 0.008f, Out = 0.05f, Cut = 0.022f, Tone = 0.12f;

            /// <summary>Extra thickness at the lower edge (shingles lie on the row below).</summary>
            public float Lap;

            public static Facing FieldStone(Color color) => new Facing { Color = color, Row = 0.36f, RowJitter = 0.30f, Length = 0.66f, LengthJitter = 0.45f, Gap = 0.016f, Out = 0.085f, Cut = 0.05f, Tone = 0.26f };
            public static Facing Logs(Color color) => new Facing { Color = color, Row = 0.34f, Length = 5.0f, Gap = 0.004f, Out = 0.13f, Cut = 0.095f, Tone = 0.11f };
            public static Facing Siding(Color color) => new Facing { Color = color, Row = 0.27f, Length = 3.4f, Gap = 0.004f, Out = 0.055f, Cut = 0.02f, Tone = 0.09f, Lap = 0.03f };
            public static Facing Shingles(Color color) => new Facing { Color = color, Row = 0.40f, Length = 0.56f, LengthJitter = 0.25f, Gap = 0.010f, Out = 0.03f, Cut = 0.018f, Tone = 0.24f, Lap = 0.055f };
            public static Facing Blocks(Color color) => new Facing { Color = color, Row = 0.62f, RowJitter = 0.12f, Length = 1.25f, LengthJitter = 0.35f, Gap = 0.012f, Out = 0.05f, Cut = 0.035f, Tone = 0.17f };
            public static Facing Seams(Color color) => new Facing { Color = color, Row = 20f, Length = 0.50f, LengthJitter = 0f, Gap = 0.002f, Out = 0.055f, Cut = 0.040f, Tone = 0.06f };
        }

        /// <summary>
        /// A flat wall from <c>bottom</c> up to a line given left to right (level, or a gable), with openings that its
        /// facing leaves free. Windows and doors cut their own opening, so add them before the facing.
        /// </summary>
        public sealed class Wall
        {
            readonly PropMeshBuilder _m;
            readonly float _bottom;
            readonly Vector2[] _top;
            readonly int _salt;
            readonly List<Rect> _open = new List<Rect>();

            public Wall(PropMeshBuilder m, int salt, float bottom, params Vector2[] top)
            {
                _m = m;
                _salt = salt;
                _bottom = bottom;
                _top = top;
                foreach (var p in top) Highest = Mathf.Max(Highest, p.y);
            }

            public static Wall Level(PropMeshBuilder m, int salt, float half, float bottom, float top) =>
                new Wall(m, salt, bottom, new Vector2(-half, top), new Vector2(half, top));

            public static Wall Gable(PropMeshBuilder m, int salt, float half, float bottom, float eave, float peak) =>
                new Wall(m, salt, bottom, new Vector2(-half, eave), new Vector2(0f, peak), new Vector2(half, eave));

            public float Highest { get; } = float.MinValue;

            /// <summary>Leaves a rectangle free: <paramref name="x"/> is its middle, <paramref name="y"/> its lower edge.</summary>
            public Rect Open(float x, float y, float width, float height)
            {
                var r = new Rect(x - width / 2f, y, width, height);
                _open.Add(r);
                return r;
            }

            float TopAt(float x)
            {
                for (int i = 0; i + 1 < _top.Length; i++)
                    if (x <= _top[i + 1].x || i + 2 == _top.Length)
                        return Mathf.Lerp(_top[i].y, _top[i + 1].y, Mathf.InverseLerp(_top[i].x, _top[i + 1].x, x));
                return _top[0].y;
            }

            /// <summary>Where the wall begins and ends at a height (the outline bulges upward only).</summary>
            Vector2 Span(float y)
            {
                float left = float.MaxValue, right = float.MinValue;
                for (int i = 0; i < _top.Length; i++)
                {
                    if (_top[i].y >= y - 1e-4f)
                    {
                        left = Mathf.Min(left, _top[i].x);
                        right = Mathf.Max(right, _top[i].x);
                    }

                    if (i + 1 == _top.Length || (_top[i].y - y) * (_top[i + 1].y - y) >= 0f) continue;
                    float x = Mathf.Lerp(_top[i].x, _top[i + 1].x, (y - _top[i].y) / (_top[i + 1].y - _top[i].y));
                    left = Mathf.Min(left, x);
                    right = Mathf.Max(right, x);
                }

                return left > right ? Vector2.zero : new Vector2(left, right);
            }

            /// <summary>Calls <paramref name="piece"/> for the free stretches of a band: lower edge, upper edge, from, to.</summary>
            void Free(float low, float high, Action<float, float, float, float> piece)
            {
                var cuts = new List<float> { low, high };
                foreach (var o in _open)
                {
                    if (o.yMin > low + 0.01f && o.yMin < high - 0.01f) cuts.Add(o.yMin);
                    if (o.yMax > low + 0.01f && o.yMax < high - 0.01f) cuts.Add(o.yMax);
                }

                cuts.Sort();
                for (int k = 0; k + 1 < cuts.Count; k++)
                {
                    float a = cuts[k], b = cuts[k + 1], middle = (a + b) / 2f;
                    if (b - a < 0.005f) continue;
                    var span = Span(a);
                    var holes = new List<Rect>();
                    foreach (var o in _open)
                        if (o.yMin < middle && o.yMax > middle)
                            holes.Add(o);
                    holes.Sort((p, q) => p.xMin.CompareTo(q.xMin));
                    float x = span.x;
                    foreach (var h in holes)
                    {
                        if (h.xMin > x) piece(a, b, x, Mathf.Min(h.xMin, span.y));
                        x = Mathf.Max(x, h.xMax);
                    }

                    if (x < span.y) piece(a, b, x, span.y);
                }
            }

            /// <summary>The plain wall behind the facing.</summary>
            public Wall Back(Color color)
            {
                var levels = new List<float> { _bottom };
                foreach (var p in _top)
                    if (p.y > _bottom && !levels.Contains(p.y))
                        levels.Add(p.y);
                levels.Sort();
                for (int k = 0; k + 1 < levels.Count; k++)
                    Free(levels[k], levels[k + 1], (a, b, x0, x1) =>
                    {
                        var upper = Span(b);
                        _m.Face(Vector3.forward, color, new Vector3(x0, a, 0f), new Vector3(x1, a, 0f),
                            new Vector3(Mathf.Clamp(x1, upper.x, upper.y), b, 0f), new Vector3(Mathf.Clamp(x0, upper.x, upper.y), b, 0f));
                    });
                return this;
            }

            /// <summary>Rows of stones, logs or boards between two heights; a little darker under the eaves and at the foot.</summary>
            public Wall Rows(Facing f, float from, float to, float eaveShade = 0.30f)
            {
                int row = 0;
                to = Mathf.Min(to, Highest);
                for (float y = from; y < to - 0.03f; row++)
                {
                    float next = y + f.Row * (1f + f.RowJitter * (2f * Hash(row, _salt, 3) - 1f));
                    if (next > to - 0.4f * f.Row) next = to;
                    int r = row, part = 0;
                    Free(y, next, (a, b, x0, x1) =>
                    {
                        var upper = Span(b);
                        part++;
                        int piece = 0;
                        float x = x0;
                        // Joints of neighbouring rows do not line up.
                        float end = x0 + f.Length * (0.35f + 0.65f * Hash(r, part, _salt));
                        while (x < x1 - 0.01f)
                        {
                            if (end > x1 - 0.35f * f.Length) end = x1;
                            float middle = (x + end) / 2f, below = TopAt(middle) - (a + b) / 2f;
                            float light = 1f - eaveShade * Mathf.Clamp01(1f - below / 1.1f);
                            float g = f.Gap;
                            Tile(_m, new Vector2(x + g, a + g), new Vector2(end - g, a + g), new Vector2(Mathf.Clamp(end - g, upper.x, upper.y), b - g), new Vector2(Mathf.Clamp(x + g, upper.x, upper.y), b - g),
                                f.Out + f.Lap, f.Out, f.Cut, Shade(Vary(f.Color, f.Tone, r * 31 + part, piece, _salt), light));
                            piece++;
                            x = end;
                            end += f.Length * (1f + f.LengthJitter * (2f * Hash(r * 7 + part, piece, _salt + 1) - 1f));
                        }
                    });
                    y = next;
                }

                return this;
            }

            /// <summary>Upright boards with a batten over every joint.</summary>
            public Wall Uprights(Color color, float from, float board = 0.34f, float tone = 0.08f, float eaveShade = 0.30f)
            {
                float left = _top[0].x, right = _top[_top.Length - 1].x;
                int count = Mathf.Max(1, Mathf.RoundToInt((right - left) / board));
                float width = (right - left) / count;
                for (int i = 0; i < count; i++)
                {
                    float x0 = left + i * width, x1 = x0 + width;
                    var cuts = new List<float> { x0, x1 };
                    foreach (var o in _open)
                    {
                        if (o.xMin > x0 + 0.01f && o.xMin < x1 - 0.01f) cuts.Add(o.xMin);
                        if (o.xMax > x0 + 0.01f && o.xMax < x1 - 0.01f) cuts.Add(o.xMax);
                    }

                    cuts.Sort();
                    var c = Vary(color, tone, i, 5, _salt);
                    for (int k = 0; k + 1 < cuts.Count; k++) Upright(cuts[k], cuts[k + 1], from, 0.045f, 0.006f, c, eaveShade);
                    if (i > 0) Upright(x0 - 0.035f, x0 + 0.035f, from, 0.085f, 0.018f, Shade(c, 1.06f), eaveShade);
                }

                return this;
            }

            void Upright(float x0, float x1, float from, float out_, float cut, Color color, float eaveShade)
            {
                float middle = (x0 + x1) / 2f;
                var holes = new List<Rect>();
                foreach (var o in _open)
                    if (o.xMin < middle && o.xMax > middle && o.yMax > from)
                        holes.Add(o);
                holes.Sort((p, q) => p.yMin.CompareTo(q.yMin));
                float y = from;
                void Piece(float a, float topLeft, float topRight, bool last)
                {
                    if (Mathf.Max(topLeft, topRight) < a + 0.02f) return;
                    var dark = Shade(color, 1f - eaveShade);
                    if (!last || topLeft - a < 1.3f)
                    {
                        Tile(_m, new Vector2(x0, a), new Vector2(x1, a), new Vector2(x1, topRight), new Vector2(x0, topLeft), out_, out_, cut, last ? Color.Lerp(dark, color, (topLeft - a) / 1.3f) : color, last ? dark : color);
                        return;
                    }

                    // The last stretch below the eaves fades into their shade.
                    float knee = Mathf.Min(topLeft, topRight) - 1.1f;
                    Tile(_m, new Vector2(x0, a), new Vector2(x1, a), new Vector2(x1, knee), new Vector2(x0, knee), out_, out_, cut, color, openEnd: true);
                    Tile(_m, new Vector2(x0, knee), new Vector2(x1, knee), new Vector2(x1, topRight), new Vector2(x0, topLeft), out_, out_, cut, color, dark, openStart: true);
                }

                foreach (var h in holes)
                {
                    if (h.yMin > y) Piece(y, h.yMin, h.yMin, false);
                    y = Mathf.Max(y, h.yMax);
                }

                Piece(y, TopAt(x0), TopAt(x1), true);
            }

            // ---- Openings ----

            /// <summary>A window with panes, frame, sill with snow and, with a color for them, shutters.</summary>
            public Wall Window(float x, float y, float width, float height, int columns, int rows, Color trim, Color? shutters = null, float glow = 0.8f, bool sill = true)
            {
                var r = Open(x, y, width, height);
                int salt = _salt * 13 + _open.Count;
                Glazing(_m, r, columns, rows, trim, Mathf.Clamp01(glow * (0.55f + 0.6f * Hash(salt, 11))), 0.06f);
                Trim(r, trim, 0.13f);
                if (sill)
                {
                    _m.Box(new Vector3(x, y - 0.07f, 0.13f), new Vector3(width + 0.42f, 0.10f, 0.26f), trim, 0.02f);
                    _m.Pillow(new Vector3(x, y - 0.02f, 0.14f), width + 0.30f, 0.20f, 0.10f, Snow);
                }

                if (shutters.HasValue)
                    foreach (float side in new[] { -1f, 1f })
                        Shutter(x + side * (width / 2f + 0.17f + width * 0.21f), y - 0.02f, width * 0.42f, height + 0.04f, shutters.Value);
                return this;
            }

            void Trim(Rect r, Color trim, float wide)
            {
                foreach (float side in new[] { -1f, 1f })
                    _m.Box(new Vector3(r.center.x + side * (r.width / 2f + wide / 2f - 0.02f), r.center.y, 0.06f), new Vector3(wide, r.height + 0.04f, 0.14f), trim, 0.02f);
                _m.Box(new Vector3(r.center.x, r.yMax + wide / 2f - 0.02f, 0.075f), new Vector3(r.width + 2f * wide + 0.10f, wide + 0.03f, 0.18f), trim, 0.02f);
            }

            void Shutter(float x, float y, float width, float height, Color color)
            {
                _m.Box(new Vector3(x, y + height / 2f, 0.085f), new Vector3(width, height, 0.06f), color, 0.015f);
                foreach (float at in new[] { 0.14f, 0.5f, 0.86f })
                    _m.Box(new Vector3(x, y + at * height, 0.125f), new Vector3(width - 0.04f, 0.09f, 0.04f), Shade(color, 1.18f), 0.01f);
            }

            /// <summary>A door of one or two leaves with glass in the upper part, and a frame around it.</summary>
            public Wall Door(float x, float y, float width, float height, int leaves, Color color, Color trim, bool glass = true)
            {
                var r = Open(x, y, width, height);
                float leaf = width / leaves;
                Reveal(_m, r, 0.12f, Shade(trim, 0.5f));
                for (int i = 0; i < leaves; i++)
                {
                    float cx = r.xMin + (i + 0.5f) * leaf, w = leaf - 0.05f;
                    _m.Box(new Vector3(cx, y + height / 2f, -0.09f), new Vector3(w, height - 0.03f, 0.08f), Shade(color, 0.8f), 0.01f);
                    foreach (float side in new[] { -1f, 1f }) _m.Box(new Vector3(cx + side * (w / 2f - 0.08f), y + height / 2f, -0.04f), new Vector3(0.15f, height - 0.04f, 0.06f), color, 0.012f);
                    foreach (float h in new[] { 0.10f, 0.40f * height, height - 0.11f }) _m.Box(new Vector3(cx, y + h, -0.045f), new Vector3(w - 0.1f, 0.17f, 0.05f), color, 0.012f);
                    if (glass) Pane(_m, new Rect(cx - w / 2f + 0.15f, y + 0.40f * height + 0.08f, w - 0.30f, 0.60f * height - 0.28f), -0.045f, 0.95f);
                    float handle = leaves == 1 ? 0.36f * w : (i % 2 == 0 ? 0.40f : -0.40f) * w;
                    _m.Tube(new Vector3(cx + handle, y + 0.42f * height - 0.16f, 0.03f), new Vector3(cx + handle, y + 0.42f * height + 0.26f, 0.03f), 0.022f, 0.022f, 6, Steel);
                }

                Trim(r, trim, 0.17f);
                return this;
            }
        }

        /// <summary>A raised piece on a wall: four corners counted from the lower left, its edges cut to catch the light.</summary>
        static void Tile(PropMeshBuilder m, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float outLow, float outHigh, float cut, Color color, Color? upper = null, bool openStart = false, bool openEnd = false)
        {
            var high_ = upper ?? color;
            float wide = Mathf.Max(b.x - a.x, c.x - d.x), high = Mathf.Max(c.y - b.y, d.y - a.y);
            if (wide < 0.01f || high < 0.01f) return;
            cut = Mathf.Min(cut, 0.4f * Mathf.Min(wide, high));
            float top = Mathf.Min(cut, Mathf.Max(0f, 0.4f * (c.x - d.x)));
            float start = openStart ? 0f : cut, end = openEnd ? 0f : cut; // pieces that go on have no edge there
            Vector3 A = new Vector3(a.x + cut, a.y + start, outLow), B = new Vector3(b.x - cut, b.y + start, outLow);
            Vector3 C = new Vector3(c.x - top, c.y - end, outHigh), D = new Vector3(d.x + top, d.y - end, outHigh);
            m.Face(new Vector3(0f, outLow - outHigh, high).normalized, new[] { color, color, high_, high_ }, A, B, C, D);
            Vector3 a0 = a, b0 = b, c0 = c, d0 = d;
            float turn = Mathf.Max(0.3f, cut / Mathf.Max(0.01f, outLow));
            if (!openStart) m.Face(new Vector3(0f, -1f, turn).normalized, color, a0, b0, B, A);
            if (!openEnd) m.Face(new Vector3(0f, 1f, turn).normalized, high_, d0, c0, C, D);
            m.Face(new Vector3(-1f, 0f, turn).normalized, new[] { color, high_, high_, color }, a0, d0, D, A);
            m.Face(new Vector3(1f, 0f, turn).normalized, new[] { color, high_, high_, color }, b0, c0, C, B);
        }

        /// <summary>The sides of an opening, <paramref name="deep"/> into the wall.</summary>
        static void Reveal(PropMeshBuilder m, Rect r, float deep, Color color)
        {
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            const float near = 0.05f;
            m.Face(Vector3.right, color, P(r.xMin, r.yMin, near), P(r.xMin, r.yMax, near), P(r.xMin, r.yMax, -deep), P(r.xMin, r.yMin, -deep));
            m.Face(Vector3.left, color, P(r.xMax, r.yMin, near), P(r.xMax, r.yMax, near), P(r.xMax, r.yMax, -deep), P(r.xMax, r.yMin, -deep));
            m.Face(Vector3.up, color, P(r.xMin, r.yMin, near), P(r.xMax, r.yMin, near), P(r.xMax, r.yMin, -deep), P(r.xMin, r.yMin, -deep));
            m.Face(Vector3.down, Shade(color, 0.7f), P(r.xMin, r.yMax, near), P(r.xMax, r.yMax, near), P(r.xMax, r.yMax, -deep), P(r.xMin, r.yMax, -deep));
        }

        /// <summary>
        /// Glass from outside: lamplight low in the room fading upward to the sky's reflection, and a slanted gleam across it.
        /// <paramref name="glow"/> 0 is a dark room, 1 a bright one.
        /// </summary>
        public static void Pane(PropMeshBuilder m, Rect r, float z, float glow)
        {
            var low = Color.Lerp(GlassLow, GlowLow, glow);
            var high = Color.Lerp(GlassHigh, GlowHigh, glow * 0.85f);
            Vector3 P(float x, float y, float out_) => new Vector3(x, y, z + out_);
            m.Face(Vector3.forward, new[] { low, low, high, high }, P(r.xMin, r.yMin, 0f), P(r.xMax, r.yMin, 0f), P(r.xMax, r.yMax, 0f), P(r.xMin, r.yMax, 0f));
            if (r.width < 0.35f) return;
            var gleam = Color.Lerp(high, new Color(0.62f, 0.72f, 0.84f, 0.7f), 0.38f);
            float w = r.width, lean = Mathf.Min(0.4f * w, 0.35f * r.height), x0 = r.xMin + 0.52f * w, wide = 0.16f * w;
            var faint = Color.Lerp(low, gleam, 0.55f);
            m.Face(Vector3.forward, new[] { faint, faint, gleam, gleam },
                P(x0 - lean, r.yMin + 0.02f, 0.006f), P(x0 - lean + wide, r.yMin + 0.02f, 0.006f), P(x0 + wide, r.yMax - 0.02f, 0.006f), P(x0, r.yMax - 0.02f, 0.006f));
        }

        /// <summary>Panes with bars between them, set back into an opening.</summary>
        public static void Glazing(PropMeshBuilder m, Rect r, int columns, int rows, Color frame, float glow, float bar = 0.06f)
        {
            Reveal(m, r, 0.12f, Shade(frame, 0.55f));
            Pane(m, r, -0.10f, glow);
            foreach (float side in new[] { -1f, 1f })
            {
                m.Box(new Vector3(r.center.x + side * (r.width - bar) / 2f, r.center.y, -0.07f), new Vector3(bar, r.height, 0.06f), frame);
                m.Box(new Vector3(r.center.x, r.center.y + side * (r.height - bar) / 2f, -0.07f), new Vector3(r.width, bar, 0.06f), frame);
            }

            for (int i = 1; i < columns; i++) m.Box(new Vector3(r.xMin + r.width * i / columns, r.center.y, -0.072f), new Vector3(bar, r.height, 0.05f), frame);
            for (int i = 1; i < rows; i++) m.Box(new Vector3(r.center.x, r.yMin + r.height * i / rows, -0.072f), new Vector3(r.width, bar * 0.8f, 0.05f), frame);
        }

        // ---- Roofs ----

        /// <summary>A gabled roof with its ridge along X above z = 0; a run of 0 leaves that side away (a lean-to).</summary>
        public sealed class Roof
        {
            public int Salt;
            public float Length;

            /// <summary>From the ridge out to the eaves, level, on the +Z and −Z side.</summary>
            public float Front, Back;

            /// <summary>Height of the ridge, and how far the roof falls per meter.</summary>
            public float Ridge, Fall;

            public Facing Cover;
            public Color Edge = WoodDark, Beam = Wood;
            public float Thick = 0.20f, SnowThick = 0.46f;

            /// <summary>How far up from the eaves the snow has slid off, along the slope.</summary>
            public float FrontBare = 1.0f, BackBare = 0.7f;

            public bool Rafters = true;
            public float Icicles = 0.45f;

            public float HeightAt(float z) => Ridge - Fall * Mathf.Abs(z);

            public void Draw(PropMeshBuilder solid, PropMeshBuilder detail)
            {
                float slope = Mathf.Sqrt(1f + Fall * Fall);
                Leaf(solid, detail, 1f, Front, Front * slope, FrontBare);
                Leaf(solid, detail, -1f, Back, Back * slope, BackBare);
                SnowQuilt(solid, slope);
            }

            void Leaf(PropMeshBuilder solid, PropMeshBuilder detail, float side, float run, float length, float bare)
            {
                if (run < 0.05f) return;
                // Leaf space: Y up the slope from the eaves, Z away from the roof.
                var normal = new Vector3(0f, 1f, side * Fall).normalized;
                var up = new Vector3(0f, Fall, -side).normalized;
                var place = Matrix4x4.TRS(new Vector3(0f, Ridge - Fall * run, side * run), Quaternion.LookRotation(normal, up), Vector3.one);
                In(solid, place, () =>
                {
                    solid.Box(new Vector3(0f, length / 2f, -Thick / 2f), new Vector3(Length, length, Thick), Edge, 0.02f);
                    solid.Box(new Vector3(0f, -0.01f, -Thick / 2f), new Vector3(Length + 0.10f, 0.12f, Thick + 0.10f), Beam, 0.025f);
                    foreach (float end in new[] { -1f, 1f })
                        solid.Box(new Vector3(end * (Length / 2f + 0.02f), length / 2f - 0.05f, -0.09f), new Vector3(0.13f, length + 0.10f, 0.40f), Beam, 0.03f);
                    Wall.Level(solid, Salt + (side > 0f ? 1 : 2), Length / 2f - 0.05f, 0f, length).Rows(Cover, 0.06f, Mathf.Min(length, bare + 1.1f), 0f);
                });
                if (Rafters)
                    In(detail, place, () =>
                    {
                        int n = Mathf.Max(2, Mathf.RoundToInt((Length - 0.6f) / 1.05f));
                        for (int i = 0; i <= n; i++)
                            detail.Box(new Vector3(Mathf.Lerp(-Length / 2f + 0.3f, Length / 2f - 0.3f, (float)i / n), 0.62f, -Thick - 0.07f), new Vector3(0.13f, 1.25f, 0.17f), Beam, 0.015f);
                    });

                // Icicles where the sun has worked on the snow above.
                float eaveY = Ridge - Fall * run - Thick * 0.8f, eaveZ = side * (run + 0.05f);
                for (float x = -Length / 2f + 0.15f; x < Length / 2f - 0.1f; x += 0.17f)
                {
                    int k = Mathf.RoundToInt(x * 100f);
                    if (Hash(k, Salt, side > 0f ? 21 : 22) > Icicles * (0.55f + 0.45f * Wave(x * 0.45f, Salt + 5))) continue;
                    float drop = 0.12f + 0.55f * Hash(k, Salt, 23) * Hash(k, Salt, 24);
                    detail.Tube(new Vector3(x, eaveY + 0.04f, eaveZ), new Vector3(x, eaveY - drop, eaveZ), 0.035f + 0.02f * drop, 0.004f, 4, Ice, caps: false);
                }
            }

            /// <summary>One quilt over both sides: round at its edges, soft over the ridge, ending in a wavy line where snow slid off.</summary>
            void SnowQuilt(PropMeshBuilder m, float slope)
            {
                float t = SnowThick, half = Length / 2f + 0.10f, sin = Fall / slope, cos = 1f / slope;
                var xs = Edged(-half, half, t, 0.48f);
                float frontFull = Front * slope, backFull = Back * slope;
                float Reach(float full, float bare, float x, int salt)
                {
                    if (full < 0.05f) return 0.06f;
                    float slid = bare * (1f + 0.50f * Wave(x * 0.27f, salt) + 0.13f * Wave(x * 0.8f, salt + 1));
                    return full + 0.10f - Mathf.Max(0f, slid);
                }

                const int inner = 14;
                var across = new List<float>(); // shares of the way from the back edge to the front edge, dense at both ends
                foreach (float e in new[] { 0f, 0.05f, 0.18f, 0.42f, 0.8f, 1.25f }) across.Add(e);
                int edge = across.Count, count = 2 * edge + inner;
                var grid = new Vector3[xs.Count, count];
                for (int i = 0; i < xs.Count; i++)
                {
                    float x = xs[i], back = Reach(backFull, BackBare, x, Salt + 31), front = Reach(frontFull, FrontBare, x, Salt + 37);
                    float whole = back + front, room = Mathf.Min(1f, 0.38f * whole / (1.25f * t));
                    for (int j = 0; j < count; j++)
                    {
                        float from = j < edge ? across[j] * t * room
                            : j >= count - edge ? whole - across[count - 1 - j] * t * room
                            : Mathf.Lerp(1.25f * t * room, whole - 1.25f * t * room, (j - edge + 1f) / (inner + 1f));
                        float s = from - back; // along the roof from the ridge, + to the front
                        float round = Mathf.Sqrt(s * s + 0.16f) - 0.4f * Mathf.Exp(-Mathf.Abs(s) * 2f);
                        float tilt = Mathf.Clamp(s / 0.7f, -1f, 1f);
                        var normal = new Vector3(0f, 1f, tilt * Fall).normalized;
                        float margin = Mathf.Min(from, whole - from), end = Mathf.Min(x + half, half - x);
                        float thick = t * Bulge(margin / t) * Bulge(end / t) * (1f + 0.16f * Wave(x * 0.42f, s * 0.42f, Salt + 41) + 0.05f * Wave(x * 1.5f, s * 1.5f, Salt + 43));
                        // It lies on the shingles, not between them: a short steep lip, then the round edge.
                        float lip = Mathf.Lerp(-0.04f, 0.10f, Mathf.Clamp01(Mathf.Min(margin, end) / 0.02f));
                        grid[i, j] = new Vector3(x, Ridge - Mathf.Max(0f, round) * sin, s * cos) + normal * (thick + lip);
                    }
                }

                m.Sheet(grid, (_, __) => Snow, Vector3.up);
            }
        }

        /// <summary>A quarter round: 0 at an edge, 1 from one thickness inward.</summary>
        static float Bulge(float distance)
        {
            float d = 1f - Mathf.Clamp01(distance);
            return Mathf.Sqrt(Mathf.Max(0f, 1f - d * d));
        }

        /// <summary>Points from one end to the other, close together where the snow rounds off.</summary>
        static List<float> Edged(float from, float to, float round, float step)
        {
            var points = new List<float>();
            float length = to - from, r = Mathf.Min(round, 0.3f * length);
            foreach (float e in new[] { 0f, 0.05f, 0.18f, 0.42f, 0.8f, 1.2f }) points.Add(from + e * r);
            int n = Mathf.Max(1, Mathf.RoundToInt((length - 2.4f * r) / step));
            for (int i = 1; i < n; i++) points.Add(Mathf.Lerp(from + 1.2f * r, to - 1.2f * r, (float)i / n));
            foreach (float e in new[] { 1.2f, 0.8f, 0.42f, 0.18f, 0.05f, 0f }) points.Add(to - e * r);
            return points;
        }

        // ---- Snow on the ground ----

        /// <summary>A bank of snow from a to b: round across, uneven along, running out at both ends.</summary>
        public static void Bank(PropMeshBuilder m, Vector3 a, Vector3 b, float width, float height, int salt, float ends = 1.2f, float step = 0.55f)
        {
            float length = Vector3.Distance(a, b);
            var along = (b - a) / length;
            var side = Vector3.Cross(Vector3.up, along).normalized;
            int n = Mathf.Max(6, Mathf.RoundToInt(length / step));
            const int across = 10;
            var grid = new Vector3[n + 1, across + 1];
            for (int i = 0; i <= n; i++)
            {
                float d = length * i / n, taper = Mathf.Sqrt(Mathf.Clamp01(Mathf.Min(d, length - d) / Mathf.Max(0.01f, ends)));
                float w = width * (0.35f + 0.65f * taper) * (1f + 0.16f * Wave(d * 0.45f, salt)), h = height * taper * (1f + 0.28f * Wave(d * 0.6f, salt + 1));
                float shift = 0.10f * width * Wave(d * 0.35f, salt + 2);
                for (int j = 0; j <= across; j++)
                {
                    float u = 2f * j / across - 1f, bell = Mathf.Cos(u * Mathf.PI / 2f);
                    float y = j == 0 || j == across ? -0.45f : h * Mathf.Pow(bell, 0.8f) * (1f + 0.14f * Wave(d * 1.1f, u * 2.2f, salt + 3)) - 0.03f;
                    grid[i, j] = a + along * d + side * (u * w / 2f + shift) + Vector3.up * y;
                }
            }

            m.SnowMark = PropMeshBuilder.SnowOnGround;
            m.Sheet(grid, (_, __) => Snow, Vector3.up);
            m.SnowMark = PropMeshBuilder.SnowOnRoofs;
        }

        /// <summary>A heap of shoveled snow.</summary>
        public static void Heap(PropMeshBuilder m, Vector3 at, float radius, float height, int salt)
        {
            const int rings = 7, sides = 22;
            var grid = new Vector3[rings + 1, sides + 1];
            for (int r = 0; r <= rings; r++)
            for (int s = 0; s <= sides; s++)
            {
                float angle = 2f * Mathf.PI * (s % sides) / sides, share = (float)r / rings;
                float lump = 1f + 0.22f * Wave(2f + 1.6f * share * Mathf.Cos(angle), 2f + 1.6f * share * Mathf.Sin(angle), salt) + 0.10f * Wave(9f + 3f * share * Mathf.Cos(angle), 9f + 3f * share * Mathf.Sin(angle), salt + 1);
                float y = r == rings ? -0.4f : height * Mathf.Pow(Mathf.Cos(share * Mathf.PI / 2f), 1.15f) * lump;
                grid[r, s] = at + new Vector3(Mathf.Cos(angle) * share * radius * lump, y, Mathf.Sin(angle) * share * radius * lump);
            }

            m.SnowMark = PropMeshBuilder.SnowOnGround;
            m.Sheet(grid, (_, __) => Snow, Vector3.up);
            m.SnowMark = PropMeshBuilder.SnowOnRoofs;
        }

        // ---- Chimneys, posts, railings ----

        /// <summary>A field stone chimney standing on <paramref name="foot"/> with a cap, pots and snow on top. Returns where its smoke comes out.</summary>
        public static Vector3 Chimney(PropMeshBuilder m, Vector3 foot, float width, float depth, float height, int salt)
        {
            var stone = Facing.FieldStone(Stone);
            foreach (var (yaw, wide, deep) in new[] { (0f, width, depth), (90f, depth, width), (180f, width, depth), (270f, depth, width) })
                In(m, foot, yaw, () => In(m, new Vector3(0f, 0f, deep / 2f), 0f, () => Wall.Level(m, salt + (int)yaw, wide / 2f, 0f, height).Back(Mortar).Rows(stone, 0f, height, 0f)));
            m.Box(foot + new Vector3(0f, height + 0.10f, 0f), new Vector3(width + 0.42f, 0.22f, depth + 0.42f), Shade(Stone, 1.25f), 0.05f);
            m.Pillow(foot + new Vector3(0f, height + 0.20f, 0f), width + 0.30f, depth + 0.30f, 0.26f, Snow);
            int pots = width > 1.6f ? 2 : 1;
            for (int i = 0; i < pots; i++)
            {
                var at = foot + new Vector3(pots == 1 ? 0f : (i - 0.5f) * width * 0.48f, height + 0.2f, 0f);
                m.Turned(at, new[] { new Vector2(0.24f, 0f), new Vector2(0.19f, 0.62f), new Vector2(0.24f, 0.66f), new Vector2(0.24f, 0.76f), new Vector2(0.15f, 0.76f), new Vector2(0.14f, 0.40f), new Vector2(0f, 0.40f) }, 12, new Color(0.28f, 0.11f, 0.06f));
            }

            return foot + new Vector3(pots == 1 ? 0f : -0.24f * width, height + 0.95f, 0f);
        }

        /// <summary>A square timber post, on a stone foot if asked for.</summary>
        public static void Post(PropMeshBuilder m, Vector3 foot, float height, float thick, Color color, bool stoneFoot = false)
        {
            if (stoneFoot)
            {
                m.Box(foot + new Vector3(0f, 0.10f, 0f), new Vector3(thick * 2.3f, 1.3f, thick * 2.3f), Stone, 0.06f);
                m.Box(foot + new Vector3(0f, 0.78f, 0f), new Vector3(thick * 2.55f, 0.12f, thick * 2.55f), Shade(Stone, 1.3f), 0.03f);
            }

            m.Box(foot + new Vector3(0f, height / 2f, 0f), new Vector3(thick, height, thick), color, 0.03f);
        }

        /// <summary>A beam from a to b.</summary>
        public static void Beam(PropMeshBuilder m, Vector3 a, Vector3 b, float wide, float high, Color color, float bevel = 0.025f)
        {
            var along = b - a;
            var up = Mathf.Abs(along.normalized.y) > 0.98f ? Vector3.forward : Vector3.up;
            m.Box((a + b) / 2f, new Vector3(wide, high, along.magnitude), color, bevel, Quaternion.LookRotation(along, up));
        }

        /// <summary>A railing from a to b (feet of its end posts), posts every meter and a half, crossed bars, snow on the rail.</summary>
        public static void Railing(PropMeshBuilder m, Vector3 a, Vector3 b, float height, Color post, Color bar, bool crossed = true)
        {
            float length = Vector3.Distance(a, b);
            int n = Mathf.Max(1, Mathf.RoundToInt(length / 1.7f));
            var up = Vector3.up;
            for (int i = 0; i <= n; i++)
            {
                var foot = Vector3.Lerp(a, b, (float)i / n);
                m.Box(foot + up * (height / 2f), new Vector3(0.13f, height + 0.08f, 0.13f), post, 0.02f);
                m.Pillow(foot + up * (height + 0.03f), 0.19f, 0.19f, 0.10f, Snow);
                if (i == n) break;
                var next = Vector3.Lerp(a, b, (i + 1f) / n);
                Beam(m, foot + up * (height - 0.06f), next + up * (height - 0.06f), 0.11f, 0.08f, bar, 0.015f);
                Beam(m, foot + up * 0.16f, next + up * 0.16f, 0.07f, 0.07f, bar, 0.01f);
                if (crossed)
                {
                    Beam(m, foot + up * 0.18f, next + up * (height - 0.12f), 0.05f, 0.06f, bar, 0f);
                    Beam(m, foot + up * (height - 0.12f), next + up * 0.18f, 0.045f, 0.06f, bar, 0f);
                }
                else
                {
                    int slats = Mathf.Max(3, Mathf.RoundToInt(length / n / 0.24f));
                    for (int k = 1; k < slats; k++)
                    {
                        var at = Vector3.Lerp(foot, next, (float)k / slats);
                        Beam(m, at + up * 0.18f, at + up * (height - 0.10f), 0.11f, 0.035f, bar, 0f);
                    }
                }

                In(m, Matrix4x4.TRS(Vector3.Lerp(foot, next, 0.5f) + up * (height - 0.03f), Quaternion.LookRotation(next - foot), Vector3.one),
                    () => m.Pillow(Vector3.zero, 0.15f, (next - foot).magnitude - 0.12f, 0.085f, Snow));
            }
        }

        /// <summary>A floor of boards running along X, from <paramref name="z0"/> to <paramref name="z1"/>, with a skirt in front.</summary>
        public static void Deck(PropMeshBuilder m, float x0, float x1, float z0, float z1, float y, Color color, int salt)
        {
            // Lying wall space: X along the boards, Y toward −Z, Z up.
            var place = Matrix4x4.TRS(new Vector3((x0 + x1) / 2f, y, z1), Quaternion.LookRotation(Vector3.up, Vector3.back), Vector3.one);
            In(m, place, () => Wall.Level(m, salt, (x1 - x0) / 2f, 0f, z1 - z0).Rows(new Facing { Color = color, Row = 0.30f, Length = 3.2f, Gap = 0.012f, Out = 0.0f, Cut = 0.012f, Tone = 0.14f }, 0f, z1 - z0, 0f));
            m.Box(new Vector3((x0 + x1) / 2f, y - 2.22f, (z0 + z1) / 2f), new Vector3(x1 - x0 - 0.04f, 4.4f, z1 - z0 - 0.04f), Shade(color, 0.40f), 0.02f);
            // Upright boards down into the snow, so the deck still looks built where the ground falls away.
            foreach (var (at, yaw, wide) in new[] { (new Vector3((x0 + x1) / 2f, y, z1), 0f, x1 - x0), (new Vector3(x1, y, (z0 + z1) / 2f), 90f, z1 - z0), (new Vector3(x0, y, (z0 + z1) / 2f), 270f, z1 - z0) })
                In(m, at, yaw, () =>
                {
                    Wall.Level(m, salt + 7 + (int)yaw, wide / 2f - 0.02f, -4.4f, -0.10f).Uprights(Shade(color, 0.62f), -4.4f, 0.40f, 0.14f, 0.35f);
                    m.Box(new Vector3(0f, -0.10f, 0.03f), new Vector3(wide, 0.17f, 0.13f), Shade(color, 0.80f), 0.02f);
                });
        }

        /// <summary>
        /// Steps down from a floor at <paramref name="y"/> along +Z, starting at <paramref name="z"/>. They go on below the snow,
        /// so the way in still reaches the ground where it falls away in front.
        /// </summary>
        public static void Steps(PropMeshBuilder m, float x, float width, float z, float y, Color color, int count = 9, float tread = 0.34f, float rise = 0.15f)
        {
            for (int i = 0; i < count; i++)
                m.Box(new Vector3(x, y - (i + 1) * rise - 0.55f + rise / 2f, z + (i + 0.5f) * tread), new Vector3(width, 1.1f + rise, tread + 0.03f), Shade(color, i % 2 == 0 ? 1f : 0.93f), 0.02f);
        }

        // ---- Letters ----

        // Strokes of each letter in a box one unit high: x to the reader's right.
        static readonly Dictionary<char, (float width, float[][] strokes)> Letters = new Dictionary<char, (float, float[][])>
        {
            ['A'] = (0.72f, new[] { new[] { 0f, 0f, 0.36f, 1f, 0.72f, 0f }, new[] { 0.14f, 0.34f, 0.58f, 0.34f } }),
            ['B'] = (0.60f, new[] { new[] { 0f, 0f, 0f, 1f, 0.38f, 1f, 0.56f, 0.86f, 0.56f, 0.66f, 0.38f, 0.53f, 0f, 0.53f }, new[] { 0.38f, 0.53f, 0.60f, 0.38f, 0.60f, 0.15f, 0.42f, 0f, 0f, 0f } }),
            ['C'] = (0.62f, new[] { new[] { 0.62f, 0.82f, 0.44f, 1f, 0.18f, 1f, 0f, 0.80f, 0f, 0.20f, 0.18f, 0f, 0.44f, 0f, 0.62f, 0.18f } }),
            ['D'] = (0.62f, new[] { new[] { 0f, 0f, 0f, 1f, 0.38f, 1f, 0.62f, 0.76f, 0.62f, 0.24f, 0.38f, 0f, 0f, 0f } }),
            ['E'] = (0.52f, new[] { new[] { 0.52f, 1f, 0f, 1f, 0f, 0f, 0.52f, 0f }, new[] { 0f, 0.52f, 0.42f, 0.52f } }),
            ['G'] = (0.66f, new[] { new[] { 0.64f, 0.82f, 0.46f, 1f, 0.18f, 1f, 0f, 0.80f, 0f, 0.20f, 0.18f, 0f, 0.48f, 0f, 0.66f, 0.18f, 0.66f, 0.46f, 0.38f, 0.46f } }),
            ['I'] = (0.02f, new[] { new[] { 0.01f, 0f, 0.01f, 1f } }),
            ['K'] = (0.60f, new[] { new[] { 0f, 0f, 0f, 1f }, new[] { 0.58f, 1f, 0.02f, 0.44f }, new[] { 0.20f, 0.62f, 0.60f, 0f } }),
            ['L'] = (0.50f, new[] { new[] { 0f, 1f, 0f, 0f, 0.50f, 0f } }),
            ['N'] = (0.62f, new[] { new[] { 0f, 0f, 0f, 1f, 0.62f, 0f, 0.62f, 1f } }),
            ['O'] = (0.68f, new[] { new[] { 0.20f, 0f, 0.48f, 0f, 0.68f, 0.22f, 0.68f, 0.78f, 0.48f, 1f, 0.20f, 1f, 0f, 0.78f, 0f, 0.22f, 0.20f, 0f } }),
            ['P'] = (0.58f, new[] { new[] { 0f, 0f, 0f, 1f, 0.40f, 1f, 0.58f, 0.84f, 0.58f, 0.60f, 0.40f, 0.44f, 0f, 0.44f } }),
            ['R'] = (0.60f, new[] { new[] { 0f, 0f, 0f, 1f, 0.40f, 1f, 0.58f, 0.84f, 0.58f, 0.62f, 0.40f, 0.46f, 0f, 0.46f }, new[] { 0.32f, 0.46f, 0.60f, 0f } }),
            ['S'] = (0.60f, new[] { new[] { 0.60f, 0.84f, 0.44f, 1f, 0.16f, 1f, 0f, 0.86f, 0f, 0.66f, 0.14f, 0.54f, 0.46f, 0.46f, 0.60f, 0.34f, 0.60f, 0.14f, 0.44f, 0f, 0.16f, 0f, 0f, 0.16f } }),
            ['T'] = (0.62f, new[] { new[] { 0f, 1f, 0.62f, 1f }, new[] { 0.31f, 1f, 0.31f, 0f } }),
            ['U'] = (0.62f, new[] { new[] { 0f, 1f, 0f, 0.20f, 0.18f, 0f, 0.44f, 0f, 0.62f, 0.20f, 0.62f, 1f } }),
        };

        /// <summary>How wide <see cref="Text"/> draws a word.</summary>
        public static float TextWidth(string text, float height)
        {
            float width = 0f;
            foreach (char c in text) width += (c == ' ' ? 0.35f : Letters[c].width) + 0.30f;
            return (width - 0.30f) * height;
        }

        /// <summary>Carved letters standing out of a board: centered at <paramref name="at"/> (their foot), readable from +Z.</summary>
        public static void Text(PropMeshBuilder m, string text, Vector3 at, float height, Color color)
        {
            float x = -TextWidth(text, height) / 2f, thick = 0.17f * height;
            foreach (char c in text)
            {
                if (c == ' ')
                {
                    x += 0.65f * height;
                    continue;
                }

                var (width, strokes) = Letters[c];
                foreach (var stroke in strokes)
                    for (int i = 0; i + 3 < stroke.Length; i += 2)
                    {
                        var a = new Vector2(x + stroke[i] * height, stroke[i + 1] * (height - thick) + thick / 2f);
                        var b = new Vector2(x + stroke[i + 2] * height, stroke[i + 3] * (height - thick) + thick / 2f);
                        // The reader's right is −X.
                        Vector3 p = at + new Vector3(-a.x, a.y, 0f), q = at + new Vector3(-b.x, b.y, 0f), along = (q - p).normalized;
                        m.Box((p + q) / 2f, new Vector3(thick, (q - p).magnitude + 0.72f * thick, 0.06f + 0.05f * height), color, 0f, Quaternion.LookRotation(Vector3.forward, along));
                    }

                x += (width + 0.30f) * height;
            }
        }

        /// <summary>A name board with carved letters, its middle at <paramref name="at"/>.</summary>
        public static void Sign(PropMeshBuilder m, string text, Vector3 at, float letter, Color board, Color letters)
        {
            float width = TextWidth(text, letter) + 1.1f * letter, height = 1.75f * letter;
            m.Box(at, new Vector3(width, height, 0.10f), board, 0.03f);
            foreach (float side in new[] { -1f, 1f }) m.Box(at + new Vector3(0f, side * (height / 2f - 0.03f), 0.03f), new Vector3(width + 0.06f, 0.08f, 0.12f), Shade(board, 1.5f), 0.02f);
            Text(m, text, at + new Vector3(0f, -letter / 2f, 0.07f), letter, letters);
            m.Pillow(at + new Vector3(0f, height / 2f, 0.01f), width + 0.02f, 0.16f, 0.12f, Snow);
        }
    }
}
