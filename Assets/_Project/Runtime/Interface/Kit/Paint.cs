using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// Drawing shared by the interface's own shapes: rounded plates, soft shadows, the flat facets of the game's low-poly world and
    /// the snow that lies on edges as it does on the roofs. Everything is drawn from code and stays sharp at any size.
    /// </summary>
    public static class Paint
    {
        static readonly List<Vector2> Outline = new List<Vector2>(), ClipIn = new List<Vector2>(), ClipOut = new List<Vector2>();
        static readonly List<Vertex> Vertices = new List<Vertex>();
        static readonly List<ushort> Indices = new List<ushort>();

        /// <summary>Starts a path around a rounded rectangle; call Fill or Stroke after it.</summary>
        public static void Round(Painter2D p, Rect r, float radius) => Round(p, r, radius, radius, radius, radius);

        public static void Round(Painter2D p, Rect r, float topLeft, float topRight, float bottomRight, float bottomLeft)
        {
            float most = Mathf.Max(0f, Mathf.Min(r.width, r.height) * 0.5f);
            topLeft = Mathf.Min(topLeft, most); topRight = Mathf.Min(topRight, most); bottomRight = Mathf.Min(bottomRight, most); bottomLeft = Mathf.Min(bottomLeft, most);
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin + topLeft, r.yMin));
            p.LineTo(new Vector2(r.xMax - topRight, r.yMin));
            if (topRight > 0f) p.ArcTo(new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMin + topRight), topRight);
            p.LineTo(new Vector2(r.xMax, r.yMax - bottomRight));
            if (bottomRight > 0f) p.ArcTo(new Vector2(r.xMax, r.yMax), new Vector2(r.xMax - bottomRight, r.yMax), bottomRight);
            p.LineTo(new Vector2(r.xMin + bottomLeft, r.yMax));
            if (bottomLeft > 0f) p.ArcTo(new Vector2(r.xMin, r.yMax), new Vector2(r.xMin, r.yMax - bottomLeft), bottomLeft);
            p.LineTo(new Vector2(r.xMin, r.yMin + topLeft));
            if (topLeft > 0f) p.ArcTo(new Vector2(r.xMin, r.yMin), new Vector2(r.xMin + topLeft, r.yMin), topLeft);
            p.ClosePath();
        }

        public static void Fill(Painter2D p, Rect r, float radius, Color color)
        {
            p.fillColor = color;
            Round(p, r, radius);
            p.Fill();
        }

        /// <summary>A rounded rectangle shaded from top to bottom.</summary>
        public static void Fill(Painter2D p, Rect r, float radius, Color top, Color bottom)
        {
            p.fillGradient = FillGradient.MakeLinearGradient(top, bottom, new Vector2(0f, r.yMin), new Vector2(0f, r.yMax));
            Round(p, r, radius);
            p.Fill();
        }

        public static void Ring(Painter2D p, Rect r, float radius, float width, Color color)
        {
            p.strokeColor = color;
            p.lineWidth = width;
            float inset = width * 0.5f;
            Round(p, new Rect(r.x + inset, r.y + inset, r.width - width, r.height - width), Mathf.Max(0f, radius - inset));
            p.Stroke();
        }

        public static void Disc(Painter2D p, Vector2 center, float radius, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.Arc(center, radius, 0f, 360f);
            p.ClosePath();
            p.Fill();
        }

        public static void Line(Painter2D p, Vector2 a, Vector2 b, float width, Color color, LineCap cap = LineCap.Round)
        {
            p.strokeColor = color;
            p.lineWidth = width;
            p.lineCap = cap;
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.Stroke();
        }

        public static void Polygon(Painter2D p, Color color, params Vector2[] points)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
            p.ClosePath();
            p.Fill();
        }

        /// <summary>A soft shadow below a plate: thin layers that grow outward.</summary>
        public static void Shadow(Painter2D p, Rect r, float radius, float size, float drop, float strength)
        {
            int layers = Mathf.Clamp(Mathf.RoundToInt(size / 2.5f), 3, 9);
            var color = new Color(0.03f, 0.08f, 0.18f, strength / layers);
            for (int i = 0; i < layers; i++)
            {
                float grow = size * (1f - (i + 0.5f) / layers);
                var layer = new Rect(r.x - grow, r.y - grow + drop, r.width + 2f * grow, r.height + 2f * grow);
                Fill(p, layer, radius + grow, color);
            }
        }

        /// <summary>
        /// Large flat facets, lit from the upper left like the mountain, laid over a plate inside its rounded corners. The pattern
        /// depends only on the seed, so a plate always looks the same.
        /// </summary>
        public static void Facets(MeshGenerationContext c, Rect r, float radius, float cell, int seed, float strength, bool night = false) =>
            Facets(c, r, radius, radius, cell, seed, strength, night);

        public static void Facets(MeshGenerationContext c, Rect r, float topRadius, float bottomRadius, float cell, int seed, float strength, bool night = false)
        {
            if (r.width < 8f || r.height < 8f || strength <= 0f) return;
            _bright = night ? new Color(0.36f, 0.62f, 1f) : Color.white;
            _dim = night ? new Color(0.02f, 0.06f, 0.16f) : new Color(0.05f, 0.17f, 0.36f);
            OutlineOf(r, topRadius, bottomRadius);
            int columns = Mathf.Clamp(Mathf.CeilToInt(r.width / cell), 1, 40), rows = Mathf.Clamp(Mathf.CeilToInt(r.height / (cell * 0.8f)), 1, 24);
            float dx = r.width / columns, dy = r.height / rows;
            Vector3 Point(int i, int j)
            {
                bool edgeX = i == 0 || i == columns, edgeY = j == 0 || j == rows;
                float x = r.x + i * dx + (edgeX ? 0f : (Noise(seed, i, j, 1) - 0.5f) * dx * 0.72f);
                float y = r.y + j * dy + (edgeY ? 0f : (Noise(seed, i, j, 2) - 0.5f) * dy * 0.72f);
                return new Vector3(x, y, Noise(seed, i, j, 3) * cell * 0.62f);
            }

            Vertices.Clear();
            Indices.Clear();
            for (int j = 0; j < rows; j++)
            for (int i = 0; i < columns; i++)
            {
                Vector3 a = Point(i, j), b = Point(i + 1, j), d = Point(i, j + 1), e = Point(i + 1, j + 1);
                if (((i + j) & 1) == 0)
                {
                    Facet(a, b, e, strength);
                    Facet(a, e, d, strength);
                }
                else
                {
                    Facet(a, b, d, strength);
                    Facet(b, e, d, strength);
                }
            }

            Flush(c);
        }

        static Color _bright, _dim;
        static readonly Vector3 Light = new Vector3(-0.45f, -0.62f, 0.64f).normalized;

        static void Facet(Vector3 a, Vector3 b, Vector3 d, float strength)
        {
            var normal = Vector3.Cross(b - a, d - a).normalized;
            if (normal.z < 0f) normal = -normal;
            float lit = (Vector3.Dot(normal, Light) - 0.6f) * 2.4f * strength;
            var color = lit >= 0f ? _bright.Fade(Mathf.Min(0.5f, lit)) : _dim.Fade(Mathf.Min(0.5f, -lit));
            ClipIn.Clear();
            ClipIn.Add(a);
            ClipIn.Add(b);
            ClipIn.Add(d);
            Clip();
            if (ClipIn.Count < 3) return;
            int first = Vertices.Count;
            foreach (var point in ClipIn) Vertices.Add(new Vertex { position = new Vector3(point.x, point.y, Vertex.nearZ), tint = color });
            for (int k = 1; k + 1 < ClipIn.Count; k++)
            {
                Indices.Add((ushort)first);
                Indices.Add((ushort)(first + k));
                Indices.Add((ushort)(first + k + 1));
            }
        }

        /// <summary>Cuts the polygon in ClipIn to the outline (both clockwise on screen).</summary>
        static void Clip()
        {
            for (int i = 0; i < Outline.Count && ClipIn.Count > 0; i++)
            {
                Vector2 a = Outline[i], b = Outline[(i + 1) % Outline.Count], edge = b - a;
                float Side(Vector2 q) => edge.x * (q.y - a.y) - edge.y * (q.x - a.x);
                ClipOut.Clear();
                for (int k = 0; k < ClipIn.Count; k++)
                {
                    Vector2 from = ClipIn[k], to = ClipIn[(k + 1) % ClipIn.Count];
                    float s0 = Side(from), s1 = Side(to);
                    if (s0 >= 0f) ClipOut.Add(from);
                    if (s0 >= 0f != s1 >= 0f) ClipOut.Add(Vector2.Lerp(from, to, s0 / (s0 - s1)));
                }

                ClipIn.Clear();
                ClipIn.AddRange(ClipOut);
            }
        }

        static void OutlineOf(Rect r, float top, float bottom)
        {
            Outline.Clear();
            void Corner(float cx, float cy, float radius, float from)
            {
                int steps = radius > 0.5f ? 5 : 0;
                for (int i = 0; i <= steps; i++)
                {
                    float angle = (from + (steps == 0 ? 0f : 90f * i / steps)) * Mathf.Deg2Rad;
                    Outline.Add(new Vector2(cx + radius * Mathf.Cos(angle), cy + radius * Mathf.Sin(angle)));
                }
            }

            Corner(r.xMin + top, r.yMin + top, top, 180f);
            Corner(r.xMax - top, r.yMin + top, top, 270f);
            Corner(r.xMax - bottom, r.yMax - bottom, bottom, 0f);
            Corner(r.xMin + bottom, r.yMax - bottom, bottom, 90f);
        }

        static void Flush(MeshGenerationContext c)
        {
            if (Indices.Count == 0 || Vertices.Count > 60000) return;
            var data = c.Allocate(Vertices.Count, Indices.Count);
            foreach (var v in Vertices) data.SetNextVertex(v);
            foreach (ushort i in Indices) data.SetNextIndex(i);
        }

        /// <summary>
        /// Snow lying along the top edge from <paramref name="left"/> to <paramref name="right"/>: lumps above the edge, a few
        /// heavier drips below it, each lump a lit top and a blue-shaded front.
        /// </summary>
        public static void SnowCap(Painter2D p, float left, float right, float edge, int seed, float size = 1f)
        {
            float length = right - left;
            if (length < 30f) return;
            int n = Mathf.Max(3, Mathf.RoundToInt(length / (34f * size)));
            var top = new Vector2[n + 1];
            var fold = new Vector2[n + 1];
            var low = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, ends = Mathf.Clamp01(Mathf.Min(t, 1f - t) * length / (46f * size));
                float x = left + t * length + (i == 0 || i == n ? 0f : (Noise(seed, i, 0, 4) - 0.5f) * 15f * size);
                float up = (5f + 6.5f * Noise(seed, i, 0, 5)) * size * Mathf.Sqrt(ends);
                float down = (i % 2 == 0 ? 3f + 4f * Noise(seed, i, 0, 6) : 7f + 8f * Noise(seed, i, 0, 6)) * size * (0.25f + 0.75f * ends);
                top[i] = new Vector2(x, edge - up);
                fold[i] = new Vector2(x + (Noise(seed, i, 0, 7) - 0.5f) * 8f * size, edge - up * 0.12f + down * 0.22f);
                low[i] = new Vector2(x + (Noise(seed, i, 0, 8) - 0.5f) * 6f * size, edge + down);
            }

            Band(p, low, fold, new Color(0.03f, 0.09f, 0.2f, 0.2f), new Vector2(0f, 3f * size));
            Band(p, top, low, Palette.Hex(0xDCEAF7), Vector2.zero);
            for (int i = 0; i < n; i++)
            {
                float shade = Noise(seed, i, 0, 9);
                Polygon(p, Color.Lerp(Palette.Hex(0xC3D8EE), Palette.Hex(0xE4EFFA), shade), fold[i], fold[i + 1], low[i + 1], low[i]);
                Polygon(p, Color.Lerp(Palette.Hex(0xF1F7FD), Color.white, Noise(seed, i, 0, 10)), top[i], top[i + 1], fold[i + 1], fold[i]);
            }
        }

        static void Band(Painter2D p, Vector2[] upper, Vector2[] lower, Color color, Vector2 offset)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(upper[0] + offset);
            for (int i = 1; i < upper.Length; i++) p.LineTo(upper[i] + offset);
            for (int i = lower.Length - 1; i >= 0; i--) p.LineTo(lower[i] + offset);
            p.ClosePath();
            p.Fill();
        }

        /// <summary>A steady pseudo-random number in 0–1 for looks only; no simulation stream is touched.</summary>
        public static float Noise(int seed, int i, int j, int salt)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u + (uint)i * 668265263u + (uint)j * 2147483647u + (uint)salt * 1274126177u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
