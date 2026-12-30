using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Guests
{
    /// <summary>
    /// Lift-line boards (Step 6.5b, simple placeholder shapes): a dark board on two posts behind each lift's bottom
    /// station, on the side away from the queue, facing guests coming down to it, with the lift's name and the wait
    /// for a guest joining now ("Wait < 1 min", "Wait ~4 min", "Closed"), like the boards at real lift bases.
    /// Both faces carry the board. The lettering is rebuilt only when the text changes.
    /// </summary>
    public sealed class LiftWaitBoards
    {
        public const float PostHeightMeters = 3f;
        public const float PanelHeightMeters = 2.6f;
        public const float PaddingMeters = 0.35f;
        public const float PanelDepthMeters = 0.16f;
        public const float LetterSizeMeters = 0.95f;
        public const float LineGapMeters = 0.35f;

        /// <summary>Clearance between the board and the station footprint's back and side, meters.</summary>
        public const float ClearanceMeters = 3f;

        public static readonly Color PanelColor = new Color(0.10f, 0.13f, 0.20f);
        public static readonly Color NameColor = Color.white;
        public static readonly Color WaitColor = new Color(1.00f, 0.82f, 0.25f);
        static readonly Color PostColor = new Color(0.30f, 0.31f, 0.33f);

        sealed class Board
        {
            public GameObject Root;
            public GameObject Text;
            public Mesh Panel;
            public Mesh Lettering;
            public string Name;
            public string Wait;
            public float Width;
        }

        readonly Transform _parent;
        readonly Material _material;
        readonly Material _textMaterial;
        readonly Dictionary<BuiltLift, Board> _boards = new Dictionary<BuiltLift, Board>();
        Font _font;

        public LiftWaitBoards(Transform parent, Material textMaterial = null)
        {
            _parent = parent;
            var shader = Shader.Find(ConiferMeshFactory.ShaderName);
            if (shader != null) _material = new Material(shader) { name = "Lift wait board (runtime)", hideFlags = HideFlags.DontSave };
            if (textMaterial != null) _textMaterial = new Material(textMaterial) { name = textMaterial.name + " (wait boards)", hideFlags = HideFlags.DontSave };
            else
            {
                var text = Shader.Find(TrailSigns.TextShaderName);
                if (text != null) _textMaterial = new Material(text) { name = "Wait board text (runtime)", hideFlags = HideFlags.DontSave };
            }

            Font.textureRebuilt += OnFontRebuilt;
        }

        /// <summary>Boards standing now.</summary>
        public int Count => _boards.Count;

        /// <summary>The lettering font (created on first use); null if no OS font could be loaded.</summary>
        public Font Font
        {
            get
            {
                if (_font == null)
                {
                    _font = Font.CreateDynamicFontFromOSFont(TrailSigns.FontNames, SignLettering.FontPixels);
                    if (_font != null) _font.hideFlags = HideFlags.DontSave;
                }

                return _font;
            }
        }

        /// <summary>The board of <paramref name="lift"/>, or null.</summary>
        public GameObject BoardOf(BuiltLift lift) => lift != null && _boards.TryGetValue(lift, out var b) ? b.Root : null;

        /// <summary>"Lift 2 · Wait ~4 min" for the board of <paramref name="lift"/>, or null.</summary>
        public string TextOf(BuiltLift lift) => lift != null && _boards.TryGetValue(lift, out var b) ? b.Name + " · " + b.Wait : null;

        /// <summary>The lettering mesh of a lift's board (null without a font or text material).</summary>
        public Mesh LetteringOf(BuiltLift lift) => lift != null && _boards.TryGetValue(lift, out var b) ? b.Lettering : null;

        /// <summary>Panel width of a lift's board, meters (0 without one).</summary>
        public float WidthOf(BuiltLift lift) => lift != null && _boards.TryGetValue(lift, out var b) ? b.Width : 0f;

        /// <summary>"Wait < 1 min", "Wait ~4 min" (whole minutes) for a guest joining the line now, or the state of a lift not boarding ("Closed").</summary>
        public static string WaitText(LiftOperation op)
        {
            if (op == null) return "";
            if (op.State != LiftState.Open) return op.State == LiftState.WindHold ? T("Wind hold") : op.State == LiftState.Stopped ? T("Stopped") : op.State == LiftState.Closing ? T("Closing") : T("Closed");
            double seconds = LiftWaits.Seconds(op.Queue.Count, op.SeatsPerChair, op.IntervalSeconds);
            if (seconds < 60.0) return T("Wait < 1 min");
            if (seconds < 3570.0) return T("Wait ~{0} min", Math.Round(seconds / 60.0));
            return T("Wait {0}", Retell(LiftWaits.Label(seconds)));
        }

        /// <summary>
        /// One board per lift in <paramref name="lifts"/> showing its name and <paramref name="waitText"/>: boards appear
        /// for new lifts, go with removed ones, and are relettered when their text changes.
        /// </summary>
        public void Sync(IEnumerable<BuiltLift> lifts, Func<BuiltLift, string> waitText, TerrainQuery query)
        {
            if (lifts == null || query == null) return;
            var seen = new HashSet<BuiltLift>();
            foreach (var lift in lifts)
            {
                seen.Add(lift);
                if (!_boards.TryGetValue(lift, out var board))
                {
                    if (_material == null || !TryPlacement(lift, query, out var position, out float yaw)) continue;
                    board = Create(lift, position, yaw);
                    _boards[lift] = board;
                }

                string name = Named(lift.Name) ?? "";
                string wait = waitText != null ? waitText(lift) ?? "" : "";
                if (board.Panel == null || board.Name != name || board.Wait != wait) Build(board, name, wait);
            }

            List<BuiltLift> gone = null;
            foreach (var lift in _boards.Keys)
                if (!seen.Contains(lift)) (gone ??= new List<BuiltLift>()).Add(lift);
            if (gone == null) return;
            foreach (var lift in gone)
            {
                Release(_boards[lift]);
                _boards.Remove(lift);
            }
        }

        /// <summary>
        /// Where a lift's board stands: behind its bottom station (downhill of the footprint, away from the cable) and to
        /// the side away from the queue entry, on the ground, its front facing down the lift line toward arriving guests.
        /// </summary>
        public static bool TryPlacement(BuiltLift lift, TerrainQuery query, out Vector3 position, out float yawDegrees)
        {
            position = default;
            yawDegrees = 0f;
            if (lift == null || query == null) return false;
            var foot = lift.Lower;
            double de = foot.DirectionEast, dn = foot.DirectionNorth;
            double len = Math.Sqrt(de * de + dn * dn);
            if (!(len > 0.0)) return false;
            de /= len;
            dn /= len;
            if (de * (lift.Upper.Center.East - foot.Center.East) + dn * (lift.Upper.Center.North - foot.Center.North) < 0.0)
            {
                de = -de;
                dn = -dn;
            }

            // The queue stands on the entry's side of the station; the board goes to the other side.
            double se = dn, sn = -de;
            var entry = lift.Report.LowerStation?.Find(StationAnchorKind.Entry);
            if (entry.HasValue && se * (entry.Value.Point.East - foot.Center.East) + sn * (entry.Value.Point.North - foot.Center.North) > 0.0)
            {
                se = -se;
                sn = -sn;
            }

            double back = foot.LengthMeters / 2.0 + ClearanceMeters, side = foot.WidthMeters / 2.0 + ClearanceMeters;
            var frame = query.Field.Frame;
            var spot = new MapPoint(
                Math.Max(0.0, Math.Min(frame.SizeMeters, foot.Center.East - de * back + se * side)),
                Math.Max(0.0, Math.Min(frame.SizeMeters, foot.Center.North - dn * back + sn * side)));
            var world = frame.MapToWorld(spot, query.HeightAt(spot));
            position = new Vector3((float)world.X, (float)world.Y, (float)world.Z);
            yawDegrees = (float)(Math.Atan2(-de, -dn) * 180.0 / Math.PI);
            return true;
        }

        /// <summary>Removes every board and frees the meshes, the font and the materials.</summary>
        public void Destroy()
        {
            Font.textureRebuilt -= OnFontRebuilt;
            foreach (var board in _boards.Values) Release(board);
            _boards.Clear();
            DestroyOwned(_font);
            _font = null;
            DestroyOwned(_material);
            DestroyOwned(_textMaterial);
        }

        Board Create(BuiltLift lift, Vector3 position, float yaw)
        {
            var root = new GameObject(lift.Name + " wait board") { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(_parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            root.AddComponent<MeshFilter>();
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            var text = new GameObject("Lettering") { hideFlags = HideFlags.DontSave };
            text.transform.SetParent(root.transform, false);
            text.AddComponent<MeshFilter>();
            var textRenderer = text.AddComponent<MeshRenderer>();
            textRenderer.sharedMaterial = _textMaterial;
            textRenderer.shadowCastingMode = ShadowCastingMode.Off;
            textRenderer.receiveShadows = false;
            return new Board { Root = root, Text = text };
        }

        void Build(Board board, string name, string wait)
        {
            board.Name = name;
            board.Wait = wait;
            var font = Font;
            float width = Mathf.Max(SignLettering.Measure(font, name, LetterSizeMeters), SignLettering.Measure(font, wait, LetterSizeMeters)) + 2f * PaddingMeters;
            width = Mathf.Max(width, PanelHeightMeters);
            if (board.Panel == null || !Mathf.Approximately(width, board.Width))
            {
                board.Width = width;
                if (board.Panel == null) board.Panel = new Mesh { name = name + " wait board", hideFlags = HideFlags.DontSave };
                BuildPanel(board.Panel, width);
                board.Root.GetComponent<MeshFilter>().sharedMesh = board.Panel;
            }

            BuildLettering(board);
        }

        static void BuildPanel(Mesh mesh, float width)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            float h = PanelHeightMeters, half = width / 2f;
            const float post = 0.18f;
            foreach (float x in new[] { -(half - 0.4f), half - 0.4f })
                Box(new Vector3(x, (PostHeightMeters + h) / 2f, 0f), new Vector3(post, PostHeightMeters + h, post), PostColor, vertices, normals, colors, triangles);
            var face = new Color(PanelColor.r, PanelColor.g, PanelColor.b, TrailSigns.FaceLighting);
            Box(new Vector3(0f, PostHeightMeters + h / 2f, 0f), new Vector3(width, h, PanelDepthMeters), face, vertices, normals, colors, triangles);
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, calculateBounds: true);
        }

        void BuildLettering(Board board)
        {
            var filter = board.Text.GetComponent<MeshFilter>();
            var font = Font;
            if (_textMaterial == null || font == null)
            {
                filter.sharedMesh = null;
                return;
            }

            font.RequestCharactersInTexture(board.Name + board.Wait + "H", SignLettering.FontPixels, FontStyle.Bold);
            _textMaterial.mainTexture = font.material != null ? font.material.mainTexture : null;
            float cap = SignLettering.CapHeight(font, LetterSizeMeters);
            float top = PostHeightMeters + PanelHeightMeters / 2f + (2f * cap + LineGapMeters) / 2f;
            float u = -board.Width / 2f + PaddingMeters;
            float z = PanelDepthMeters / 2f + 0.015f;
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            SignLettering.Append(font, board.Name, u, top - cap, LetterSizeMeters, z, NameColor, vertices, uvs, colors, triangles);
            SignLettering.Append(font, board.Wait, u, top - 2f * cap - LineGapMeters, LetterSizeMeters, z, WaitColor, vertices, uvs, colors, triangles);
            if (board.Lettering == null) board.Lettering = new Mesh { name = board.Name + " wait lettering", hideFlags = HideFlags.DontSave };
            board.Lettering.Clear();
            board.Lettering.SetVertices(vertices);
            board.Lettering.SetUVs(0, uvs);
            board.Lettering.SetColors(colors);
            board.Lettering.SetTriangles(triangles, 0, calculateBounds: true);
            filter.sharedMesh = board.Lettering;
        }

        void OnFontRebuilt(Font font)
        {
            if (font == null || font != _font) return;
            foreach (var board in _boards.Values)
                if (board.Panel != null) BuildLettering(board);
        }

        static void Release(Board board)
        {
            DestroyOwned(board.Panel);
            DestroyOwned(board.Lettering);
            DestroyOwned(board.Root);
        }

        static void Box(Vector3 center, Vector3 size, Color color, List<Vector3> vertices, List<Vector3> normals, List<Color> colors, List<int> triangles)
        {
            var h = size / 2f;
            Vector3 P(float x, float y, float z) => center + new Vector3(x * h.x, y * h.y, z * h.z);
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) (b, d) = (d, b);
                int i = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                vertices.Add(d);
                for (int k = 0; k < 4; k++)
                {
                    normals.Add(n);
                    colors.Add(color);
                }

                triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), Vector3.forward);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), Vector3.back);
            Quad(P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), Vector3.right);
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), Vector3.left);
            Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), Vector3.up);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), Vector3.down);
        }

        static void DestroyOwned(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
