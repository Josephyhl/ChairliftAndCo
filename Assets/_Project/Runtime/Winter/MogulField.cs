using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Spatial;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// Real mounds on mogul segments near the camera (M10 art, 10.2). Squares of the map get a fine sheet that lies exactly on the
    /// terrain's triangles, raised by the same mounds the terrain shader shades (MogulHeight in WinterGround.hlsl) and drawn with the
    /// terrain's own material, so there is no seam and nothing pops: far away the shading alone remains. One sheet a frame is built,
    /// kept while in reach and its mounds stay the same, and only for the eye; the terrain, its queries and the guests know nothing of them.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Winter/Mogul Field")]
    public sealed class MogulField : MonoBehaviour
    {
        [SerializeField] SnowCoverView cover;

        [Tooltip("Camera whose neighborhood gets mounds; the main camera if empty.")]
        [SerializeField] Camera viewCamera;

        [Tooltip("Mounds are real within this distance of the camera.")]
        [SerializeField, Range(50f, 600f)] float reachMeters = 300f;

        const float CellAcross = 5.0f, CellAlong = 6.2f;
        const int TileCells = 12, Finer = 5; // terrain cells along a sheet's side, and sheet cells along a terrain cell's

        sealed class Sheet
        {
            public GameObject Object;
            public Mesh Mesh;
            public int Stamp;
        }

        readonly Dictionary<(int, int), Sheet> _sheets = new Dictionary<(int, int), Sheet>();
        readonly Dictionary<(int, int), int> _wanted = new Dictionary<(int, int), int>();
        readonly List<(int, int)> _gone = new List<(int, int)>();
        readonly List<Vector3> _points = new List<Vector3>(), _normals = new List<Vector3>();
        readonly List<int> _triangles = new List<int>();
        MaterialPropertyBlock _block;
        SnowCoverView _watched;

        public SnowCoverView Cover { get => cover; set => cover = value; }
        public Camera ViewCamera { get => viewCamera; set => viewCamera = value; }
        public float ReachMeters { get => reachMeters; set => reachMeters = value; }

        /// <summary>Sheets of mounds now in the scene.</summary>
        public int SheetCount => _sheets.Count;

        void LateUpdate() => Refresh(1);

        void OnDisable()
        {
            if (_watched != null) _watched.Changed -= LookAtMoguls;
            _watched = null;
            _wanted.Clear();
            Sweep(default, 0f);
        }

        /// <summary>Drops sheets out of reach and builds at most <paramref name="most"/> new ones, the nearest first.</summary>
        public void Refresh(int most)
        {
            if (cover == null || cover.Terrain == null || cover.Terrain.Query == null) return;
            if (_watched != cover)
            {
                if (_watched != null) _watched.Changed -= LookAtMoguls;
                _watched = cover;
                _watched.Changed += LookAtMoguls;
                LookAtMoguls();
            }

            if (_wanted.Count == 0 && _sheets.Count == 0) return;
            var camera = viewCamera != null ? viewCamera : Camera.main;
            if (camera == null) return;
            var eye = cover.Terrain.transform.InverseTransformPoint(camera.transform.position);
            Sweep(eye, 1.15f * reachMeters);
            for (int n = 0; n < most; n++)
            {
                float nearest = reachMeters;
                (int, int)? next = null;
                foreach (var pair in _wanted)
                {
                    if (_sheets.TryGetValue(pair.Key, out var sheet) && sheet.Stamp == pair.Value) continue;
                    float away = Distance(eye, pair.Key);
                    if (away >= nearest) continue;
                    nearest = away;
                    next = pair.Key;
                }

                if (next == null) return;
                Build(next.Value, _wanted[next.Value]);
            }
        }

        double TileMeters => TileCells * cover.Terrain.HeightField.Frame.SampleSpacingMeters;

        float Distance(Vector3 eye, (int X, int Y) tile)
        {
            double size = cover.Terrain.HeightField.Frame.SizeMeters;
            var middle = new MapPoint(System.Math.Min(size, (tile.X + 0.5) * TileMeters), System.Math.Min(size, (tile.Y + 0.5) * TileMeters));
            return Vector3.Distance(eye, World(middle, cover.Terrain.Query.HeightAt(middle)));
        }

        Vector3 World(MapPoint at, double height) => cover.Terrain.HeightField.Frame.MapToWorld(at, height).ToVector3();

        // Which squares have mounds, and a number that changes with how high they are.
        void LookAtMoguls()
        {
            _wanted.Clear();
            double tile = TileMeters, size = cover.Terrain.HeightField.Frame.SizeMeters;
            for (int t = 0; t < cover.Trails.Count; t++)
            {
                var line = cover.Trails[t];
                double half = line.WidthMeters / 2.0;
                for (int s = 0; s < line.Segments; s++)
                {
                    int grown = Mathf.RoundToInt(20f * cover.MogulsOf(t, s));
                    if (grown == 0) continue;
                    int stamp = unchecked((grown * 31 + s) * 31 + t);
                    // The uneven front reaches into the neighbors.
                    double from = line.Along(Mathf.Max(0f, s - 0.6f)), to = line.Along(Mathf.Min(line.Segments, s + 1.6f));
                    int steps = Mathf.CeilToInt((float)((to - from) / 8.0));
                    for (int i = 0; i <= steps; i++)
                    {
                        var center = line.At(from + (to - from) * i / steps, out double east, out double north);
                        for (double side = -half; side <= half + 0.1; side += half / 3.0)
                        {
                            double e = center.East + north * side, n = center.North - east * side;
                            if (e < 0.0 || n < 0.0 || e >= size || n >= size) continue;
                            var key = ((int)(e / tile), (int)(n / tile));
                            _wanted.TryGetValue(key, out int had);
                            _wanted[key] = unchecked(had + stamp * (i + 1));
                        }
                    }
                }
            }
        }

        void Build((int X, int Y) tile, int stamp)
        {
            Remove(tile);
            var terrain = cover.Terrain;
            var frame = terrain.HeightField.Frame;
            double spacing = frame.SampleSpacingMeters, step = spacing / Finer;
            int column = tile.X * TileCells, row = tile.Y * TileCells;
            int wide = Finer * Mathf.Min(TileCells, frame.IntervalsPerSide - column), deep = Finer * Mathf.Min(TileCells, frame.IntervalsPerSide - row);
            var foot = World(new MapPoint(column * spacing, row * spacing), 0.0);

            // The height of the mounds at every corner of the sheet; it is only laid where there are some.
            var raised = new float[(wide + 1) * (deep + 1)];
            for (int y = 0, v = 0; y <= deep; y++)
            for (int x = 0; x <= wide; x++, v++) raised[v] = Raised(new MapPoint(column * spacing + x * step, row * spacing + y * step));

            var index = new int[raised.Length];
            _points.Clear();
            _normals.Clear();
            _triangles.Clear();
            int Corner(int x, int y)
            {
                int v = y * (wide + 1) + x;
                if (index[v] > 0) return index[v] - 1;
                var at = new MapPoint(System.Math.Min(frame.SizeMeters, column * spacing + x * step), System.Math.Min(frame.SizeMeters, row * spacing + y * step));
                var point = World(at, terrain.Query.HeightAt(at)) - foot;
                point.y += raised[v];
                _points.Add(point);
                _normals.Add(NormalAt(terrain.HeightField, column + x / Finer, row + y / Finer, x % Finer / (float)Finer, y % Finer / (float)Finer));
                index[v] = _points.Count;
                return _points.Count - 1;
            }

            for (int y = 0; y < deep; y++)
            for (int x = 0; x < wide; x++)
            {
                int v = y * (wide + 1) + x;
                if (raised[v] + raised[v + 1] + raised[v + wide + 1] + raised[v + wide + 2] <= 0f) continue;
                // Cut like the terrain's own cells (ChunkMeshBuilder), so the sheet has the terrain's creases and never dips below it.
                int a = Corner(x, y), b = Corner(x + 1, y), c = Corner(x, y + 1), d = Corner(x + 1, y + 1);
                _triangles.Add(a);
                _triangles.Add(c);
                _triangles.Add(b);
                _triangles.Add(c);
                _triangles.Add(d);
                _triangles.Add(b);
            }

            var sheet = new Sheet { Stamp = stamp };
            _sheets.Add(tile, sheet);
            if (_triangles.Count == 0) return;
            sheet.Mesh = new Mesh { name = "Moguls", hideFlags = HideFlags.DontSave };
            sheet.Mesh.SetVertices(_points);
            sheet.Mesh.SetNormals(_normals);
            sheet.Mesh.SetTriangles(_triangles, 0);
            sheet.Object = new GameObject("Moguls") { hideFlags = HideFlags.DontSave, layer = terrain.gameObject.layer };
            sheet.Object.transform.SetParent(terrain.transform, false);
            sheet.Object.transform.localPosition = foot;
            sheet.Object.AddComponent<MeshFilter>().sharedMesh = sheet.Mesh;
            var renderer = sheet.Object.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = terrain.Material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; // the shading has the mounds' dark sides already
            _block ??= new MaterialPropertyBlock();
            terrain.RefreshSurface(); // on the first frame the ground is not painted yet, and a sheet keeps what it is given here
            terrain.ChunkObjects[0].GetComponent<MeshRenderer>().GetPropertyBlock(_block);
            _block.SetVector("_ChunkGrid", new Vector4(column, row, (float)spacing, frame.IntervalsPerSide));
            renderer.SetPropertyBlock(_block);
        }

        // How far the snow stands above the terrain at a place, as the shader has it there (RunSnowAt).
        float Raised(MapPoint at)
        {
            int slot = cover.TrailAt(at, out float owned);
            if (slot < 0) return 0f;
            var line = cover.Trails[slot];
            double away = line.Nearest(at, out double along, out double across);
            float edge = Mathf.SmoothStep(0f, 1f, ((float)(line.WidthMeters / 2.0 - away) - 0.4f) / 1.8f) * Mathf.SmoothStep(0f, 1f, 2f * owned - 1f) * Step(1f, 9f, (float)System.Math.Min(along, line.LengthMeters - along));
            if (edge <= 0f) return 0f;
            float coordinate = (float)line.Coordinate(along), east = (float)at.East, north = (float)at.North;
            float stray = 0.42f * SnowNoise.Value(east / 21f + 1.7f, north / 21f + 1.7f) + 0.20f * SnowNoise.Value(east / 7f + 6.1f, north / 7f + 6.1f);
            float q = coordinate + stray - 0.5f, whole = Mathf.Floor(q), share = Mathf.SmoothStep(0f, 1f, (q - whole - 0.32f) / 0.36f);
            float grown = edge * Mathf.Lerp(cover.MogulsOf(slot, (int)whole), cover.MogulsOf(slot, (int)whole + 1), share);
            if (grown <= 0f) return 0f;
            float height = grown * HeightOf((float)across, coordinate * (float)line.SegmentMeters, (float)line.WidthMeters / 2f);
            return height + Mathf.Min(0.02f, height); // clear of the ground, and down to it at the foot
        }

        static Vector3 NormalAt(HeightField field, int column, int row, float x, float y)
        {
            int last = field.Frame.IntervalsPerSide;
            Vector3 At(int c, int r) => field.NormalAt(new GridCoord(Mathf.Min(last, column + c), Mathf.Min(last, row + r))).ToVector3();
            return x + y <= 1f
                ? (At(0, 0) * (1f - x - y) + At(1, 0) * x + At(0, 1) * y).normalized
                : (At(1, 1) * (x + y - 1f) + At(1, 0) * (1f - y) + At(0, 1) * (1f - x)).normalized;
        }

        /// <summary>
        /// Height of the mounds, meters, <paramref name="across"/> to the right of the centerline and <paramref name="along"/> it, on a
        /// run <paramref name="half"/> meters wide to each side: MogulHeight of the shader. Most of a run is smooth (0).
        /// </summary>
        public static float HeightOf(float across, float along, float half)
        {
            float px = across / CellAcross, py = along / CellAlong, row = Mathf.Floor(py), total = 0f;
            for (int j = -1; j <= 1; j++)
            {
                float r = row + j, shift = SnowNoise.Frac(0.5f * r) > 0.25f ? 0.5f : 0f, column = Mathf.Floor(px - shift);
                for (int i = -1; i <= 1; i++)
                {
                    int cx = (int)(column + i), cy = (int)r;
                    var stray = SnowNoise.Hash2(cx, cy);
                    float centerX = (column + i + 0.5f + shift + 0.60f * (stray.x - 0.5f)) * CellAcross, centerY = (r + 0.5f + 0.60f * (stray.y - 0.5f)) * CellAlong;
                    float dx = across - centerX, dy = along - centerY;
                    if (dx * dx + dy * dy > 30f) continue;
                    Vector2 size = SnowNoise.Hash2(cx + 57, cy + 131), form = SnowNoise.Hash2(cx + 211, cy + 17);

                    // Turned a little, bent, and steeper on the side down the run.
                    float wide = 0.70f + 0.55f * size.y, co = Mathf.Cos(form.x - 0.5f), si = Mathf.Sin(form.x - 0.5f);
                    float x = dx * co + dy * si, y = dy * co - dx * si - 0.05f * (form.y - 0.15f) / wide * x * x;
                    float qx = x / (3.1f * wide * (1.12f - 0.30f * form.y)), qy = y / (wide * (y > 0f ? 2.7f : 3.6f)), left = 1f - qx * qx - qy * qy;
                    if (left <= 0f) continue;

                    float group = SnowNoise.Value(centerX / 15f + 3.3f, centerY / 27f + 8.1f) + 0.22f + 0.50f * (size.x - 0.5f);
                    float free = Mathf.Abs(centerX - 0.9f * half * SnowNoise.Value(centerY / 31f + 0.4f, 0.5f));
                    total += (0.20f + 0.26f * size.y) * Step(0f, 0.25f, group) * Mathf.Lerp(1f, Step(2.0f, 3.4f, free), Step(8f, 13f, half)) * Step(1.2f, 2.6f, half - Mathf.Abs(centerX)) * left * left;
                }
            }

            return total;
        }

        static float Step(float from, float to, float value) => Mathf.SmoothStep(0f, 1f, (value - from) / (to - from));

        // Sheets too far away, or on squares without mounds.
        void Sweep(Vector3 eye, float reach)
        {
            _gone.Clear();
            foreach (var key in _sheets.Keys)
                if (!_wanted.ContainsKey(key) || Distance(eye, key) > reach) _gone.Add(key);
            foreach (var key in _gone) Remove(key);
        }

        void Remove((int, int) key)
        {
            if (!_sheets.TryGetValue(key, out var sheet)) return;
            SnowCoverView.Discard(sheet.Object);
            SnowCoverView.Discard(sheet.Mesh);
            _sheets.Remove(key);
        }
    }

    /// <summary>The noise of SnowNoise.hlsl, bit for bit, for meshes that must fit what the shaders draw.</summary>
    static class SnowNoise
    {
        public static float Frac(float v) => v - Mathf.Floor(v);

        public static Vector2 Hash2(int x, int y)
        {
            uint h = Hash(x, y);
            return new Vector2((h & 0xFFFFu) / 65536f, (h >> 16) / 65536f);
        }

        /// <summary>The value of Noised, without its derivatives.</summary>
        public static float Value(float x, float y)
        {
            float fx = Mathf.Floor(x), fy = Mathf.Floor(y);
            int cx = (int)fx, cy = (int)fy;
            fx = x - fx;
            fy = y - fy;
            float a = Dot(cx, cy, fx, fy), b = Dot(cx + 1, cy, fx - 1f, fy), c = Dot(cx, cy + 1, fx, fy - 1f), d = Dot(cx + 1, cy + 1, fx - 1f, fy - 1f);
            return Mathf.Lerp(Mathf.Lerp(a, b, Ease(fx)), Mathf.Lerp(c, d, Ease(fx)), Ease(fy));
        }

        static float Ease(float f) => f * f * f * (f * (f * 6f - 15f) + 10f);

        static float Dot(int cx, int cy, float x, float y)
        {
            float angle = (Hash(cx, cy) & 0xFFFFu) * (6.2831853f / 65536f);
            return Mathf.Cos(angle) * x + Mathf.Sin(angle) * y;
        }

        static uint Hash(int x, int y) => unchecked(Hash((uint)x * 1597334677u ^ Hash((uint)y * 3812015801u + 7u)));

        static uint Hash(uint x)
        {
            unchecked
            {
                x = (x ^ (x >> 16)) * 0x7feb352du;
                x = (x ^ (x >> 15)) * 0x846ca68bu;
                return x ^ (x >> 16);
            }
        }
    }
}
