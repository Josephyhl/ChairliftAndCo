using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Trail signs (Step 3.9, simple placeholder shapes): a horizontal panel on two posts at the top of each
    /// trail, like real resort trail signs — the panel in the difficulty color (black for black and double
    /// black), a white rounded square holding the difficulty symbol on the left, and the trail's name in
    /// white bold letters. Both faces carry the sign, each reading left to right. The symbol keeps the rating
    /// readable without color. The panel is sized to the name. Oversized (2.4 m tall, 4 m off the ground)
    /// so it reads at mountain scale.
    /// </summary>
    /// <remarks>
    /// Panels use the flat vertex-colored prop shader. Letters are glyph quads from a dynamic OS font
    /// (so names in any script the OS can draw, Chinese included, work) drawn with ChairliftCo/Sign Text.
    /// Each sign owns its two meshes; <see cref="Release"/> frees them.
    /// </remarks>
    public sealed class TrailSigns
    {
        /// <summary>Height of the panel's bottom edge above the ground, meters.</summary>
        public const float PostHeightMeters = 4f;
        public const float PanelHeightMeters = 2.4f;
        public const float PaddingMeters = 0.3f;
        public const float PanelDepthMeters = 0.16f;

        /// <summary>Font size of the name (the em height), meters; capitals are about 0.72 of it.</summary>
        public const float LetterSizeMeters = 1.45f;

        /// <summary>Distance of the sign beyond the trail's left edge at its start, meters.</summary>
        public const float EdgeOffsetMeters = 3f;

        public const string TextShaderName = "ChairliftCo/Sign Text";
        public const int FontPixels = 64;

        /// <summary>OS fonts tried in order (Latin first, then fonts with CJK glyphs).</summary>
        public static readonly string[] FontNames =
        {
            "Helvetica Neue", "Arial", "Helvetica", "PingFang SC", "Hiragino Sans GB", "Microsoft YaHei",
            "Noto Sans CJK SC", "Liberation Sans", "DejaVu Sans",
        };

        public static readonly Color GreenColor = new Color(0.10f, 0.55f, 0.18f);
        public static readonly Color BlueColor = new Color(0.08f, 0.30f, 0.85f);
        public static readonly Color BlackColor = new Color(0.04f, 0.04f, 0.05f);
        public static readonly Color LetterColor = Color.white;
        static readonly Color BadgeColor = new Color(0.95f, 0.96f, 0.97f);

        /// <summary>Share of scene lighting on sign faces (vertex alpha): mostly self-lit, like reflective signs.</summary>
        public const float FaceLighting = 0.3f;
        static readonly Color PostColor = new Color(0.30f, 0.31f, 0.33f);

        sealed class SignState
        {
            public Mesh Panel;
            public Mesh Text;
            public DifficultyLevel Level;
            public string Label;
            public float Width;
            public GameObject TextObject;
        }

        readonly Material _material;
        readonly bool _ownsMaterial;
        readonly Material _textMaterial;
        readonly bool _ownsTextMaterial;
        Font _font;
        readonly Dictionary<GameObject, SignState> _signs = new Dictionary<GameObject, SignState>();

        public TrailSigns(Material material = null, Material textMaterial = null)
        {
            _material = material;
            if (_material == null)
            {
                var shader = Shader.Find(ConiferMeshFactory.ShaderName);
                if (shader != null)
                {
                    _material = new Material(shader) { name = "Trail sign (runtime)", hideFlags = HideFlags.DontSave };
                    _ownsMaterial = true;
                }
            }

            if (textMaterial == null)
            {
                var shader = Shader.Find(TextShaderName);
                if (shader != null)
                {
                    _textMaterial = new Material(shader) { name = "Sign text (runtime)", hideFlags = HideFlags.DontSave };
                    _ownsTextMaterial = true;
                }
            }
            else
            {
                // The atlas belongs to this instance's font: draw from a private copy so the shared asset stays untouched.
                _textMaterial = new Material(textMaterial) { name = textMaterial.name + " (signs)", hideFlags = HideFlags.DontSave };
                _ownsTextMaterial = true;
            }

            Font.textureRebuilt += OnFontRebuilt;
        }

        /// <summary>Panel material (flat vertex colors); null when the shader is missing.</summary>
        public Material Material => _material;

        /// <summary>Lettering material; null when the shader is missing (signs then show no name).</summary>
        public Material TextMaterial => _textMaterial;

        /// <summary>The lettering font (created on first use); null if no OS font could be loaded.</summary>
        public Font Font
        {
            get
            {
                if (_font == null)
                {
                    _font = Font.CreateDynamicFontFromOSFont(FontNames, FontPixels);
                    if (_font != null) _font.hideFlags = HideFlags.DontSave;
                }

                return _font;
            }
        }

        public static Color ColorOf(DifficultyLevel level) => level switch
        {
            DifficultyLevel.Green => GreenColor,
            DifficultyLevel.Blue => BlueColor,
            _ => BlackColor,
        };

        /// <summary>A new sign object (no collider), shown once <see cref="Place"/> is called.</summary>
        public GameObject Create(Transform parent, string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            var text = new GameObject("Name") { hideFlags = HideFlags.DontSave };
            text.transform.SetParent(go.transform, false);
            text.AddComponent<MeshFilter>();
            var textRenderer = text.AddComponent<MeshRenderer>();
            textRenderer.sharedMaterial = _textMaterial;
            textRenderer.shadowCastingMode = ShadowCastingMode.Off;
            textRenderer.receiveShadows = false;
            _signs[go] = new SignState { TextObject = text };
            return go;
        }

        /// <summary>
        /// Shows the sign for a trail of <paramref name="level"/> named <paramref name="label"/> at a world
        /// position, its front facing <paramref name="yawDegrees"/>. Rebuilds the meshes only if the level or
        /// name changed.
        /// </summary>
        public void Place(GameObject sign, DifficultyLevel level, string label, Vector3 position, float yawDegrees)
        {
            if (!_signs.TryGetValue(sign, out var state))
            {
                state = new SignState { TextObject = sign.transform.childCount > 0 ? sign.transform.GetChild(0).gameObject : null };
                _signs[sign] = state;
            }

            label ??= "";
            if (state.Panel == null || state.Level != level || state.Label != label) Build(sign, state, level, label);
            sign.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
        }

        /// <summary>The name a sign shows (null for an unknown sign).</summary>
        public string LabelOf(GameObject sign) => sign != null && _signs.TryGetValue(sign, out var s) ? s.Label : null;

        /// <summary>The level a sign shows (null for an unknown or unplaced sign).</summary>
        public DifficultyLevel? LevelOf(GameObject sign) => sign != null && _signs.TryGetValue(sign, out var s) && s.Panel != null ? s.Level : (DifficultyLevel?)null;

        /// <summary>Panel width of a placed sign, meters (0 for an unknown sign).</summary>
        public float WidthOf(GameObject sign) => sign != null && _signs.TryGetValue(sign, out var s) ? s.Width : 0f;

        /// <summary>The lettering mesh of a placed sign (null without a font or text material).</summary>
        public Mesh TextMeshOf(GameObject sign) => sign != null && _signs.TryGetValue(sign, out var s) ? s.Text : null;

        /// <summary>Destroys a sign and its meshes.</summary>
        public void Release(GameObject sign)
        {
            if (sign == null) return;
            if (_signs.TryGetValue(sign, out var state))
            {
                DestroyOwned(state.Panel);
                DestroyOwned(state.Text);
                _signs.Remove(sign);
            }

            DestroyOwned(sign);
        }

        /// <summary>Frees every sign's meshes, the font and owned materials (sign objects are left to their parents).</summary>
        public void Destroy()
        {
            Font.textureRebuilt -= OnFontRebuilt;
            foreach (var state in _signs.Values)
            {
                DestroyOwned(state.Panel);
                DestroyOwned(state.Text);
            }

            _signs.Clear();
            DestroyOwned(_font);
            _font = null;
            if (_ownsMaterial) DestroyOwned(_material);
            if (_ownsTextMaterial) DestroyOwned(_textMaterial);
        }

        /// <summary>
        /// Where a trail's sign stands: <see cref="EdgeOffsetMeters"/> beyond the left edge at the start, on
        /// the ground, its front facing back up the trail (toward skiers arriving at the top). False for a
        /// trail shorter than two samples.
        /// </summary>
        public static bool TryPlacement(TrailPath path, TrailCorridor corridor, TerrainQuery query, out Vector3 position, out float yawDegrees) =>
            TryPlacement(path != null ? path.Points : null, corridor != null ? corridor.Left : null, corridor != null ? corridor.Right : null, query, out position, out yawDegrees);

        /// <summary>As above, from a centerline and its corridor edges.</summary>
        public static bool TryPlacement(IReadOnlyList<MapPoint> centerline, IReadOnlyList<MapPoint> leftEdge, IReadOnlyList<MapPoint> rightEdge, TerrainQuery query, out Vector3 position, out float yawDegrees)
        {
            position = default;
            yawDegrees = 0f;
            if (centerline == null || leftEdge == null || rightEdge == null || query == null || centerline.Count < 2 || leftEdge.Count < 1 || rightEdge.Count < 1) return false;
            var left = leftEdge[0];
            var right = rightEdge[0];
            double ox = left.East - right.East, oy = left.North - right.North;
            double length = System.Math.Sqrt(ox * ox + oy * oy);
            if (length > 0.0)
            {
                ox /= length;
                oy /= length;
            }

            var frame = query.Field.Frame;
            var spot = new MapPoint(
                System.Math.Max(0.0, System.Math.Min(frame.SizeMeters, left.East + ox * EdgeOffsetMeters)),
                System.Math.Max(0.0, System.Math.Min(frame.SizeMeters, left.North + oy * EdgeOffsetMeters)));
            var world = frame.MapToWorld(spot, query.HeightAt(spot));
            position = new Vector3((float)world.X, (float)world.Y, (float)world.Z);
            var a = centerline[0];
            var b = centerline[1];
            yawDegrees = Mathf.Atan2((float)(a.East - b.East), (float)(a.North - b.North)) * Mathf.Rad2Deg;
            return true;
        }

        void OnFontRebuilt(Font font)
        {
            if (font == null || font != _font) return;
            // Glyph UVs moved: rebuild every sign's lettering.
            foreach (var pair in _signs)
                if (pair.Key != null && pair.Value.Panel != null) BuildText(pair.Value);
        }

        // Geometry: local +Y up, panel in the XY plane; the front faces +Z. On each face "u" runs to the
        // viewer's right: x = −side·u, so both faces read left to right.

        void Build(GameObject sign, SignState state, DifficultyLevel level, string label)
        {
            state.Level = level;
            state.Label = label;
            float textWidth = MeasureText(label);
            float badge = PanelHeightMeters - 2f * PaddingMeters;
            float width = PaddingMeters + badge + (label.Length > 0 ? PaddingMeters + textWidth : 0f) + PaddingMeters;
            width = Mathf.Max(width, PanelHeightMeters);
            state.Width = width;

            if (state.Panel == null) state.Panel = new Mesh { name = sign.name + " panel", hideFlags = HideFlags.DontSave };
            BuildPanel(state.Panel, level, width);
            sign.GetComponent<MeshFilter>().sharedMesh = state.Panel;
            BuildText(state);
        }

        static void BuildPanel(Mesh mesh, DifficultyLevel level, float width)
        {
            var b = new Builder();
            float h = PanelHeightMeters, d = PanelDepthMeters, half = width / 2f;
            float centerY = PostHeightMeters + h / 2f;
            const float post = 0.18f;
            foreach (float x in new[] { -(half - 0.5f), half - 0.5f })
                b.Box(new Vector3(x, (PostHeightMeters + h) / 2f, 0f), new Vector3(post, PostHeightMeters + h, post), PostColor);
            b.Box(new Vector3(0f, centerY, 0f), new Vector3(width, h, d), Face(ColorOf(level)));

            float badge = h - 2f * PaddingMeters;
            float badgeU = -half + PaddingMeters + badge / 2f;
            var symbolColor = Face(ColorOf(level));
            foreach (float side in new[] { 1f, -1f })
            {
                var normal = new Vector3(0f, 0f, side);
                var badgeCenter = new Vector3(-side * badgeU, centerY, side * (d / 2f + 0.01f));
                b.RoundedSquare(badgeCenter, badge, badge * 0.16f, normal, Face(BadgeColor));
                var center = badgeCenter + new Vector3(0f, 0f, side * 0.01f);
                switch (level)
                {
                    case DifficultyLevel.Green:
                        b.Polygon(center, badge * 0.36f, 24, 0f, normal, symbolColor);
                        break;
                    case DifficultyLevel.Blue:
                        b.Polygon(center, badge * 0.33f * Mathf.Sqrt(2f), 4, 45f, normal, symbolColor);
                        break;
                    case DifficultyLevel.Black:
                        b.Polygon(center, badge * 0.42f, 4, 0f, normal, symbolColor);
                        break;
                    default:
                        b.Polygon(center + new Vector3(-badge * 0.23f, 0f, 0f), badge * 0.24f, 4, 0f, normal, symbolColor);
                        b.Polygon(center + new Vector3(badge * 0.23f, 0f, 0f), badge * 0.24f, 4, 0f, normal, symbolColor);
                        break;
                }
            }

            mesh.Clear();
            mesh.SetVertices(b.Vertices);
            mesh.SetNormals(b.Normals);
            mesh.SetColors(b.Colors);
            mesh.SetTriangles(b.Triangles, 0, calculateBounds: true);
        }

        static Color Face(Color c) => new Color(c.r, c.g, c.b, FaceLighting);

        /// <summary>Width of a name in meters at <see cref="LetterSizeMeters"/>.</summary>
        public float MeasureText(string label)
        {
            if (string.IsNullOrEmpty(label)) return 0f;
            var font = Font;
            float scale = LetterSizeMeters / FontPixels;
            if (font == null) return label.Length * 0.6f * LetterSizeMeters;
            font.RequestCharactersInTexture(label, FontPixels, FontStyle.Bold);
            float pen = 0f;
            foreach (char c in label)
                pen += font.GetCharacterInfo(c, out var info, FontPixels, FontStyle.Bold) ? info.advance : 0.5f * FontPixels;
            return pen * scale;
        }

        void BuildText(SignState state)
        {
            var filter = state.TextObject != null ? state.TextObject.GetComponent<MeshFilter>() : null;
            var font = Font;
            if (filter == null || _textMaterial == null || font == null || string.IsNullOrEmpty(state.Label))
            {
                if (filter != null) filter.sharedMesh = null;
                return;
            }

            font.RequestCharactersInTexture(state.Label + "H", FontPixels, FontStyle.Bold);
            _textMaterial.mainTexture = font.material != null ? font.material.mainTexture : null;
            float scale = LetterSizeMeters / FontPixels;
            float cap = font.GetCharacterInfo('H', out var h, FontPixels, FontStyle.Bold) ? h.maxY : 0.72f * FontPixels;
            float half = state.Width / 2f;
            float badge = PanelHeightMeters - 2f * PaddingMeters;
            float startU = -half + PaddingMeters + badge + PaddingMeters;
            float baseline = PostHeightMeters + PanelHeightMeters / 2f - cap * scale / 2f;
            float z = PanelDepthMeters / 2f + 0.015f;

            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            foreach (float side in new[] { 1f, -1f })
            {
                var normal = new Vector3(0f, 0f, side);
                float pen = 0f;
                foreach (char c in state.Label)
                {
                    if (!font.GetCharacterInfo(c, out var g, FontPixels, FontStyle.Bold))
                    {
                        pen += 0.5f * FontPixels;
                        continue;
                    }

                    if (g.maxX > g.minX && g.maxY > g.minY)
                    {
                        float u0 = startU + (pen + g.minX) * scale, u1 = startU + (pen + g.maxX) * scale;
                        float y0 = baseline + g.minY * scale, y1 = baseline + g.maxY * scale;
                        int i = vertices.Count;
                        vertices.Add(new Vector3(-side * u0, y0, side * z));
                        vertices.Add(new Vector3(-side * u1, y0, side * z));
                        vertices.Add(new Vector3(-side * u1, y1, side * z));
                        vertices.Add(new Vector3(-side * u0, y1, side * z));
                        uvs.Add(g.uvBottomLeft);
                        uvs.Add(g.uvBottomRight);
                        uvs.Add(g.uvTopRight);
                        uvs.Add(g.uvTopLeft);
                        for (int k = 0; k < 4; k++) colors.Add(LetterColor);
                        // Wind each quad to face +side·Z (Unity front faces: cross(b−a, c−a) toward the viewer).
                        bool asIs = Vector3.Dot(Vector3.Cross(vertices[i + 1] - vertices[i], vertices[i + 2] - vertices[i]), normal) > 0f;
                        if (asIs) triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                        else triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                    }

                    pen += g.advance;
                }
            }

            if (state.Text == null) state.Text = new Mesh { name = state.Label + " lettering", hideFlags = HideFlags.DontSave };
            state.Text.Clear();
            state.Text.SetVertices(vertices);
            state.Text.SetUVs(0, uvs);
            state.Text.SetColors(colors);
            state.Text.SetTriangles(triangles, 0, calculateBounds: true);
            filter.sharedMesh = state.Text;
        }

        static void DestroyOwned(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        sealed class Builder
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Triangles = new List<int>();

            /// <summary>A flat triangle wound so it faces along <paramref name="normal"/> (Unity: clockwise as seen).</summary>
            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color color)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) (b, c) = (c, b);
                int i = Vertices.Count;
                Vertices.Add(a);
                Vertices.Add(b);
                Vertices.Add(c);
                for (int k = 0; k < 3; k++)
                {
                    Normals.Add(normal);
                    Colors.Add(color);
                }

                Triangles.Add(i);
                Triangles.Add(i + 1);
                Triangles.Add(i + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color color)
            {
                Triangle(a, b, c, normal, color);
                Triangle(a, c, d, normal, color);
            }

            public void Box(Vector3 center, Vector3 size, Color color)
            {
                var h = size / 2f;
                Vector3 P(float x, float y, float z) => center + new Vector3(x * h.x, y * h.y, z * h.z);
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), Vector3.forward, color);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), Vector3.back, color);
                Quad(P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), Vector3.right, color);
                Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), Vector3.left, color);
                Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), Vector3.up, color);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), Vector3.down, color);
            }

            /// <summary>A square with rounded corners in the panel's plane, as a fan from its center.</summary>
            public void RoundedSquare(Vector3 center, float size, float radius, Vector3 normal, Color color)
            {
                var outline = new List<Vector3>();
                float inner = size / 2f - radius;
                const int steps = 4;
                for (int corner = 0; corner < 4; corner++)
                {
                    float cx = corner == 0 || corner == 3 ? inner : -inner;
                    float cy = corner < 2 ? inner : -inner;
                    float start = corner * 90f;
                    for (int k = 0; k <= steps; k++)
                    {
                        float a = (start + 90f * k / steps) * Mathf.Deg2Rad;
                        outline.Add(center + new Vector3(cx + Mathf.Cos(a) * radius, cy + Mathf.Sin(a) * radius, 0f));
                    }
                }

                for (int k = 0; k < outline.Count; k++) Triangle(center, outline[k], outline[(k + 1) % outline.Count], normal, color);
            }

            /// <summary>A regular polygon in the panel's plane (corners at radius, first corner at <paramref name="startDegrees"/> from up).</summary>
            public void Polygon(Vector3 center, float radius, int corners, float startDegrees, Vector3 normal, Color color)
            {
                for (int k = 0; k < corners; k++)
                {
                    float a0 = (startDegrees + 360f * k / corners) * Mathf.Deg2Rad;
                    float a1 = (startDegrees + 360f * (k + 1) / corners) * Mathf.Deg2Rad;
                    var p0 = center + new Vector3(Mathf.Sin(a0) * radius, Mathf.Cos(a0) * radius, 0f);
                    var p1 = center + new Vector3(Mathf.Sin(a1) * radius, Mathf.Cos(a1) * radius, 0f);
                    Triangle(center, p0, p1, normal, color);
                }
            }
        }
    }
}
