using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Trails
{
    /// <summary>Adjustable inputs of <see cref="TrailRibbon"/>. Values are proposed defaults.</summary>
    public sealed class TrailRibbonSettings
    {
        /// <summary>Largest spacing of vertices across the trail, meters (half a terrain sample).</summary>
        public double CrossSpacingMeters { get; set; } = 2.0;

        /// <summary>Height of every vertex above the terrain, meters; the shader's depth bias does the rest.</summary>
        public double BaseLiftMeters { get; set; } = 0.08;

        /// <summary>
        /// Terrain samples per triangle side when checking that no terrain pokes through. 1 = edge midpoints:
        /// with 2 m triangles on 4 m terrain this catches the creases about as well as denser sampling.
        /// </summary>
        public int DrapeSamplesPerSide { get; set; } = 1;

        public void Validate()
        {
            if (!(CrossSpacingMeters > 0.0 && CrossSpacingMeters <= 10.0))
                throw new ArgumentOutOfRangeException(nameof(CrossSpacingMeters), CrossSpacingMeters, "Cross spacing must be in (0, 10] m.");
            if (!(BaseLiftMeters >= 0.0 && BaseLiftMeters <= 2.0))
                throw new ArgumentOutOfRangeException(nameof(BaseLiftMeters), BaseLiftMeters, "Lift must be in [0, 2] m.");
            if (DrapeSamplesPerSide < 1 || DrapeSamplesPerSide > 16)
                throw new ArgumentOutOfRangeException(nameof(DrapeSamplesPerSide), DrapeSamplesPerSide, "Samples must be in [1, 16].");
        }
    }

    /// <summary>
    /// The trail surface draped on the terrain (Step 3.5): a strip mesh between the corridor's edges with
    /// one cross-section per centerline sample (≤ 2 m along) and vertices every ≤ 2 m across, so it follows
    /// the 4 m terrain closely. Neighbouring cross-sections share vertices, so the strip has no gaps.
    /// </summary>
    /// <remarks>
    /// Vertices sit <see cref="TrailRibbonSettings.BaseLiftMeters"/> above the terrain. Where the terrain
    /// bulges above a ribbon triangle between its corners (a crease crossing it), the triangle's corners are
    /// raised by the bulge, found by sampling each triangle, so the terrain never shows through. World
    /// coordinates (X east, Y up, Z north); U runs 0 → 1 from the left edge to the right edge, V is the
    /// distance along the centerline in meters. Buffers are reused between rebuilds.
    /// </remarks>
    public sealed class TrailRibbon
    {
        readonly List<Vector3d> _positions = new List<Vector3d>();
        readonly List<Vector3d> _normals = new List<Vector3d>();
        readonly List<double> _u = new List<double>();
        readonly List<double> _v = new List<double>();
        readonly List<int> _triangles = new List<int>();
        readonly List<double> _raise = new List<double>();
        readonly List<double> _ground = new List<double>();
        readonly List<MapPoint> _map = new List<MapPoint>();

        public TrailRibbon(TrailRibbonSettings settings = null)
        {
            Settings = settings ?? new TrailRibbonSettings();
            Settings.Validate();
        }

        public TrailRibbonSettings Settings { get; }

        public IReadOnlyList<Vector3d> Positions => _positions;
        public IReadOnlyList<Vector3d> Normals => _normals;
        public IReadOnlyList<double> U => _u;
        public IReadOnlyList<double> V => _v;

        /// <summary>Triangle vertex indices, three per triangle, clockwise seen from above (Unity front faces, as in ChunkMeshBuilder).</summary>
        public IReadOnlyList<int> Triangles => _triangles;

        /// <summary>Vertices per cross-section.</summary>
        public int CrossCount { get; private set; }

        public int SectionCount { get; private set; }

        /// <summary>Largest extra lift added to keep a terrain bulge under the ribbon, meters.</summary>
        public double MaxDrapeRaiseMeters { get; private set; }

        public void Rebuild(TrailPath path, TrailCorridor corridor, TerrainQuery query)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (corridor == null) throw new ArgumentNullException(nameof(corridor));
            if (query == null) throw new ArgumentNullException(nameof(query));
            Settings.Validate();
            _positions.Clear();
            _normals.Clear();
            _u.Clear();
            _v.Clear();
            _triangles.Clear();
            _raise.Clear();
            _ground.Clear();
            _map.Clear();
            MaxDrapeRaiseMeters = 0.0;
            CrossCount = 0;
            SectionCount = 0;

            int sections = corridor.Left.Count;
            if (sections < 2) return;
            var frame = query.Field.Frame;
            int across = Math.Max(1, (int)Math.Ceiling(corridor.WidthMeters / Settings.CrossSpacingMeters - 1e-9));
            int cross = across + 1;
            CrossCount = cross;
            SectionCount = sections;

            for (int s = 0; s < sections; s++)
            {
                var left = corridor.Left[s];
                var right = corridor.Right[s];
                for (int c = 0; c < cross; c++)
                {
                    double f = (double)c / across;
                    var p = new MapPoint(left.East + (right.East - left.East) * f, left.North + (right.North - left.North) * f);
                    _map.Add(p);
                    _raise.Add(0.0);
                    _ground.Add(query.HeightAt(p));
                    _u.Add(f);
                    _v.Add(path.Distances[s]);
                    _normals.Add(query.SurfaceNormalAt(p));
                }
            }

            for (int s = 0; s < sections - 1; s++)
            for (int c = 0; c < across; c++)
            {
                int a = s * cross + c;          // left-back
                int b = a + 1;                  // right-back
                int d = a + cross;              // left-forward
                int e = d + 1;                  // right-forward
                // Folded corners (a too-tight bend) can flip a quad, so wind each triangle by its actual
                // orientation to keep it facing up.
                AddTriangle(a, d, b);
                AddTriangle(b, d, e);
            }

            // Raise triangle corners over terrain bulges. Each triangle's bulge is measured against the
            // unraised corners and every corner keeps the largest bulge of its triangles, so each triangle
            // ends up at least its own bulge higher everywhere: one pass suffices.
            for (int t = 0; t < _triangles.Count; t += 3) RaiseOverBulge(_triangles[t], _triangles[t + 1], _triangles[t + 2], query);

            for (int i = 0; i < _map.Count; i++)
            {
                double h = _ground[i] + Settings.BaseLiftMeters + _raise[i];
                var w = frame.MapToWorld(_map[i], h);
                _positions.Add(new Vector3d(w.X, w.Y, w.Z));
                MaxDrapeRaiseMeters = Math.Max(MaxDrapeRaiseMeters, _raise[i]);
            }
        }

        void AddTriangle(int i, int j, int k)
        {
            var a = _map[i];
            var b = _map[j];
            var c = _map[k];
            // Positive cross (east, north) = counter-clockwise seen from above; emit clockwise.
            double cross = (b.East - a.East) * (c.North - a.North) - (b.North - a.North) * (c.East - a.East);
            _triangles.Add(i);
            if (cross <= 0.0)
            {
                _triangles.Add(j);
                _triangles.Add(k);
            }
            else
            {
                _triangles.Add(k);
                _triangles.Add(j);
            }
        }

        void RaiseOverBulge(int i, int j, int k, TerrainQuery query)
        {
            double hi = _ground[i], hj = _ground[j], hk = _ground[k];
            int n = Settings.DrapeSamplesPerSide + 1;
            double deficit = 0.0;
            for (int x = 0; x <= n; x++)
            for (int y = 0; y <= n - x; y++)
            {
                if ((x == 0 && y == 0) || x == n || y == n) continue; // corners lie on the terrain already
                double wj = (double)x / n, wk = (double)y / n, wi = 1.0 - wj - wk;
                var p = new MapPoint(_map[i].East * wi + _map[j].East * wj + _map[k].East * wk,
                                     _map[i].North * wi + _map[j].North * wj + _map[k].North * wk);
                if (!query.TryGetHeight(p, out double terrain)) continue;
                double ribbon = hi * wi + hj * wj + hk * wk;
                deficit = Math.Max(deficit, terrain - ribbon);
            }

            if (deficit <= 0.0) return;
            _raise[i] = Math.Max(_raise[i], deficit);
            _raise[j] = Math.Max(_raise[j], deficit);
            _raise[k] = Math.Max(_raise[k], deficit);
        }
    }
}
