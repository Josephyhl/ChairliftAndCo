using System.Collections.Generic;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Spatial;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Terrain
{
    /// <summary>
    /// Draws a mountain's rock outcrops (<see cref="RockOutcrops"/>): a few original crag shapes, chiselled by random
    /// planes, snow on every face flat enough to hold it, instanced like the trees. No objects and no colliders.
    /// </summary>
    public sealed class RockScatter
    {
        static readonly Color Snow = new Color(0.84f, 0.885f, 0.96f);
        static readonly Color Stone = new Color(0.185f, 0.140f, 0.122f);

        readonly List<Mesh> _meshes = new List<Mesh>();
        readonly List<(Mesh Mesh, Matrix4x4[] Matrices, Bounds Bounds)> _draws = new List<(Mesh, Matrix4x4[], Bounds)>();
        List<PlacedRock> _rocks = new List<PlacedRock>();
        MapFrame _frame;
        Matrix4x4 _toWorld;

        public IReadOnlyList<PlacedRock> Rocks => _rocks;

        public void Build(TerrainQuery query, int seed, ExclusionMask exclusions, IReadOnlyList<PlacedTree> trees, Matrix4x4 toWorld)
        {
            Clear();
            _frame = query.Field.Frame;
            _toWorld = toWorld;
            _rocks = RockOutcrops.Generate(query, seed, exclusions, trees);
            for (int v = 0; v < RockOutcrops.VariantCount; v++) _meshes.Add(CreateMesh(v));
            Batch();
        }

        /// <summary>Takes away the rocks in a new clearing.</summary>
        public void Remove(ExclusionZone zone)
        {
            if (RockOutcrops.Clear(_rocks, zone) > 0) Batch();
        }

        void Batch()
        {
            _draws.Clear();
            var groups = new Dictionary<(int, int, int), List<Matrix4x4>>();
            foreach (var rock in _rocks)
            {
                // Half turned with the slope and sunk into it, so its foot never shows.
                var up = Vector3.Slerp(Vector3.up, new Vector3(-(float)rock.SlopeEast, 1f, -(float)rock.SlopeNorth).normalized, 0.55f);
                float radius = (float)rock.RadiusMeters;
                var place = _frame.MapToWorld(rock.Position, rock.ElevationMeters - 0.22 * radius).ToVector3();
                var matrix = _toWorld * Matrix4x4.TRS(place, Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, (float)rock.YawDegrees, 0f), Vector3.one * radius);
                var key = (rock.Variant, (int)(rock.Position.East / 500.0), (int)(rock.Position.North / 500.0));
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<Matrix4x4>();
                list.Add(matrix);
            }

            foreach (var group in groups)
            {
                var mesh = _meshes[group.Key.Item1];
                for (int from = 0; from < group.Value.Count; from += ForestBatching.MaxInstancesPerDraw)
                {
                    var matrices = group.Value.GetRange(from, Mathf.Min(ForestBatching.MaxInstancesPerDraw, group.Value.Count - from)).ToArray();
                    var bounds = new Bounds(matrices[0].GetColumn(3), Vector3.zero);
                    foreach (var m in matrices) bounds.Encapsulate(new Bounds(m.GetColumn(3), Vector3.one * (3f * m.lossyScale.x)));
                    _draws.Add((mesh, matrices, bounds));
                }
            }
        }

        /// <summary>Submits the rocks to one camera.</summary>
        public void Draw(Camera camera, Material material, int layer)
        {
            foreach (var draw in _draws)
            {
                var parameters = new RenderParams(material)
                {
                    camera = camera, layer = layer, worldBounds = draw.Bounds,
                    shadowCastingMode = ShadowCastingMode.On, receiveShadows = true,
                };
                Graphics.RenderMeshInstanced(parameters, draw.Mesh, 0, draw.Matrices);
            }
        }

        public void Clear()
        {
            _draws.Clear();
            _rocks = new List<PlacedRock>();
            foreach (var mesh in _meshes)
            {
                if (Application.isPlaying) Object.Destroy(mesh);
                else Object.DestroyImmediate(mesh);
            }

            _meshes.Clear();
        }

        /// <summary>
        /// A crag about one unit in radius: a sphere cut back to a handful of planes — a few steep walls, a tilted top,
        /// some chamfers — so it has flat faces with sharp edges between them.
        /// </summary>
        public static Mesh CreateMesh(int variant)
        {
            var random = DeterministicRandom.ForItem(variant, RandomStreams.Rocks, 1);
            float R(double a, double b) => (float)random.Range(a, b);
            var planes = new List<(Vector3 Normal, float Distance)>();
            int walls = random.Range(5, 8);
            float turn = R(0, 360);
            for (int k = 0; k < walls; k++)
            {
                var n = Quaternion.Euler(0f, turn + 360f * (k + R(-0.28, 0.28)) / walls, 0f) * Quaternion.Euler(-R(4, 34), 0f, 0f) * Vector3.forward;
                planes.Add((n, R(0.62, 0.98)));
            }

            planes.Add((Quaternion.Euler(R(-24, 24), 0f, R(-24, 24)) * Vector3.up, R(0.62, 0.95)));
            for (int k = 0; k < 5; k++)
                planes.Add((Quaternion.Euler(0f, R(0, 360), 0f) * Quaternion.Euler(-R(35, 66), 0f, 0f) * Vector3.forward, R(0.74, 1.0)));

            var (directions, faces) = Sphere(3);
            var points = new Vector3[directions.Count];
            for (int i = 0; i < points.Length; i++)
            {
                float reach = 1.15f;
                foreach (var plane in planes)
                {
                    float facing = Vector3.Dot(plane.Normal, directions[i]);
                    if (facing > 0.05f) reach = Mathf.Min(reach, plane.Distance / facing);
                }

                points[i] = Vector3.Scale(directions[i] * reach, new Vector3(1f, 0.92f, 0.82f));
            }

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            for (int f = 0; f < faces.Count; f += 3)
            {
                var a = points[faces[f]];
                var b = points[faces[f + 1]];
                var c = points[faces[f + 2]];
                if (Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < -0.35f) continue; // underground
                var n = Vector3.Cross(b - a, c - a).normalized;
                if (Vector3.Dot(n, a + b + c) < 0f)
                {
                    (b, c) = (c, b);
                    n = -n;
                }

                float height = (a.y + b.y + c.y) / 3f;
                float band = Mathf.Sin(height * 11f + variant * 2.1f + 1.4f * (a.x + b.z));
                var stone = Stone * (1f + 0.22f * band + 0.18f * n.x);
                stone.a = 1f;
                var color = n.y > 0.56f ? Snow : stone;
                foreach (var p in new[] { a, b, c })
                {
                    triangles.Add(vertices.Count);
                    vertices.Add(p);
                    normals.Add(n);
                    colors.Add(color);
                }
            }

            var mesh = new Mesh { name = "Rock " + variant, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(1, colors.ConvertAll(c => c == Snow ? new Vector2(0f, PropMeshBuilder.SnowOnRocks) : Vector2.zero));
            mesh.SetTriangles(triangles, 0, calculateBounds: true);
            return mesh;
        }

        /// <summary>Unit directions of an octahedron subdivided evenly, and its triangles.</summary>
        static (List<Vector3>, List<int>) Sphere(int subdivisions)
        {
            var points = new List<Vector3> { Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            var faces = new List<int> { 0, 4, 2, 0, 2, 5, 0, 5, 3, 0, 3, 4, 1, 2, 4, 1, 5, 2, 1, 3, 5, 1, 4, 3 };
            for (int s = 0; s < subdivisions; s++)
            {
                var middle = new Dictionary<(int, int), int>();
                int Mid(int a, int b)
                {
                    var key = a < b ? (a, b) : (b, a);
                    if (middle.TryGetValue(key, out int m)) return m;
                    points.Add((points[a] + points[b]).normalized);
                    return middle[key] = points.Count - 1;
                }

                var next = new List<int>(faces.Count * 4);
                for (int f = 0; f < faces.Count; f += 3)
                {
                    int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }

                faces = next;
            }

            return (points, faces);
        }
    }
}
