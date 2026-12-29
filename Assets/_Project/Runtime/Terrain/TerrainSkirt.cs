using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Spatial;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Terrain
{
    /// <summary>
    /// The cut edge of the map (art pass 2, owner A7 "a stronger diorama edge"): the mountain stands like a model on a
    /// table, its sides showing a lip of snow over layers of broken rock down to a level base. Drawn, not placed: no
    /// object, no collider, and picking and queries end at the map edge as before.
    /// </summary>
    public sealed class TerrainSkirt
    {
        static readonly Color Snow = new Color(0.80f, 0.86f, 0.95f);

        /// <summary>Rock layers from the top down: how deep each reaches below the surface, and its color (linear).</summary>
        static readonly (float Depth, Color Color)[] Layers =
        {
            (6f, new Color(0.110f, 0.082f, 0.066f)),
            (20f, new Color(0.250f, 0.205f, 0.178f)),
            (27f, new Color(0.135f, 0.118f, 0.118f)),
            (48f, new Color(0.205f, 0.185f, 0.182f)),
            (56f, new Color(0.315f, 0.280f, 0.255f)),
            (84f, new Color(0.150f, 0.145f, 0.160f)),
            (150f, new Color(0.095f, 0.098f, 0.118f)),
        };

        const float SnowMeters = 2.6f;
        const float ColumnMeters = 16f;
        const float BaseBelowLowestMeters = 90f;

        Mesh _mesh;
        Bounds _bounds;

        public Mesh Mesh => _mesh;

        public void Build(HeightField field, TerrainQuery query)
        {
            Clear();
            var frame = field.Frame;
            float size = (float)frame.SizeMeters;
            double lowest = double.MaxValue;
            for (int i = 0; i < field.SampleCount; i++) lowest = System.Math.Min(lowest, field.GetAtIndex(i));
            float floor = (float)lowest - BaseBelowLowestMeters;
            int columns = Mathf.Max(1, Mathf.RoundToInt(size / ColumnMeters));
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color color)
            {
                // Split along the shorter diagonal, each half its own flat face.
                foreach (var (p, q, r) in (a - c).sqrMagnitude < (b - d).sqrMagnitude ? new[] { (a, b, c), (a, c, d) } : new[] { (a, b, d), (b, c, d) })
                {
                    var n = Vector3.Cross(q - p, r - p);
                    if (n.sqrMagnitude < 1e-6f) continue;
                    bool flip = Vector3.Dot(n, outward) < 0f;
                    n = (flip ? -n : n).normalized;
                    foreach (var v in flip ? new[] { p, r, q } : new[] { p, q, r })
                    {
                        triangles.Add(vertices.Count);
                        vertices.Add(v);
                        normals.Add(n);
                        colors.Add(color);
                    }
                }
            }

            int rows = Layers.Length + 3; // surface, snow lip, snow foot, one per layer
            for (int side = 0; side < 4; side++)
            {
                var outward = side == 0 ? Vector3.back : side == 1 ? Vector3.right : side == 2 ? Vector3.forward : Vector3.left;
                var grid = new Vector3[columns + 1, rows];
                for (int c = 0; c <= columns; c++)
                {
                    double t = size * c / columns;
                    var p = side == 0 ? new MapPoint(t, 0) : side == 1 ? new MapPoint(size, t) : side == 2 ? new MapPoint(size - t, size) : new MapPoint(0, size - t);
                    double surface = query.HeightAt(p);
                    var random = DeterministicRandom.ForItem(side, RandomStreams.Rocks, (ulong)(1000 + c));
                    bool corner = c == 0 || c == columns;
                    float lip = corner ? 0f : (float)random.Range(0.3, 1.2);
                    float snow = SnowMeters * (corner ? 1f : (float)random.Range(0.7, 1.5));
                    grid[c, 0] = At(p, surface);
                    grid[c, 1] = At(p, surface - 0.35 * snow) + outward * lip;
                    grid[c, 2] = At(p, surface - snow) + outward * (lip * 0.5f);

                    // The layers dip along the edge and lie flatter the deeper they are.
                    float dip = 7f * Mathf.Sin(0.0045f * (float)t + side * 1.7f) + 3f * Mathf.Sin(0.017f * (float)t + side);
                    for (int k = 0; k < Layers.Length; k++)
                    {
                        bool bottom = k == Layers.Length - 1;
                        float depth = Layers[k].Depth + (corner ? 0f : (float)random.Range(-1.6, 1.6)) + dip * (k + 1) / Layers.Length;
                        double y = bottom ? floor : System.Math.Max(floor + 4.0 * (Layers.Length - k), surface - Mathf.Max(depth, snow + 1f));
                        // Hard layers stand out as ledges, soft ones are worn back.
                        float push = corner || bottom ? 0f : (k % 2 == 0 ? -1.6f : 1.4f) + (float)random.Range(-1.3, 1.3);
                        grid[c, 3 + k] = At(p, y) + outward * push;
                    }
                }

                for (int c = 0; c < columns; c++)
                for (int r = 0; r + 1 < rows; r++)
                {
                    var color = r < 2 ? Snow : Layers[r - 2].Color;
                    if (r >= 2) color *= 1f + 0.06f * Mathf.Sin(c * 2.4f + r * 1.3f);
                    color.a = 1f;
                    Quad(grid[c, r], grid[c + 1, r], grid[c + 1, r + 1], grid[c, r + 1], outward, color);
                }
            }

            Vector3 At(MapPoint p, double elevation) => frame.MapToWorld(p, elevation).ToVector3();

            _mesh = new Mesh { name = "Terrain skirt", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            _mesh.SetVertices(vertices);
            _mesh.SetNormals(normals);
            _mesh.SetColors(colors);
            _mesh.SetUVs(1, colors.ConvertAll(c => c == Snow ? new Vector2(0f, PropMeshBuilder.SnowOnGround) : Vector2.zero));
            _mesh.SetTriangles(triangles, 0, calculateBounds: true);
            _bounds = _mesh.bounds;
        }

        /// <summary>Submits the edge to one camera.</summary>
        public void Draw(Camera camera, Material material, int layer, Matrix4x4 toWorld)
        {
            if (_mesh == null || material == null) return;
            var center = toWorld.MultiplyPoint3x4(_bounds.center);
            var parameters = new RenderParams(material)
            {
                camera = camera, layer = layer, worldBounds = new Bounds(center, _bounds.size * 1.1f),
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
            };
            Graphics.RenderMesh(parameters, _mesh, 0, toWorld);
        }

        public void Clear()
        {
            if (_mesh == null) return;
            if (Application.isPlaying) Object.Destroy(_mesh);
            else Object.DestroyImmediate(_mesh);
            _mesh = null;
        }
    }
}
