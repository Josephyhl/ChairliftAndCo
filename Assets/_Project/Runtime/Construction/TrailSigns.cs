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
    /// Difficulty signs at the top of trails (Step 3.8, placeholder art): a post with a white plate showing
    /// the level's symbol in its color on both sides — green circle, blue square, black diamond, double
    /// black diamond — so the rating never relies on color alone. Oversized (4 m plate on a 6 m post) so it
    /// reads at mountain scale. Flat-shaded vertex colors (the tree shader); one mesh per level, shared.
    /// </summary>
    public sealed class TrailSigns
    {
        public const float PostHeightMeters = 6f;
        public const float PlateSizeMeters = 4f;

        /// <summary>Distance of the sign beyond the trail's left edge at its start, meters.</summary>
        public const float EdgeOffsetMeters = 3f;

        public static readonly Color GreenColor = new Color(0.10f, 0.55f, 0.18f);
        public static readonly Color BlueColor = new Color(0.08f, 0.30f, 0.85f);
        public static readonly Color BlackColor = new Color(0.04f, 0.04f, 0.05f);
        static readonly Color PlateColor = new Color(0.92f, 0.93f, 0.95f);
        static readonly Color PostColor = new Color(0.28f, 0.22f, 0.17f);

        readonly Mesh[] _meshes = new Mesh[4];
        readonly Material _material;
        readonly bool _ownsMaterial;

        public TrailSigns(Material material = null)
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
        }

        public Material Material => _material;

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
            return go;
        }

        /// <summary>Shows the level's sign at a world position, its plate facing <paramref name="yawDegrees"/>.</summary>
        public void Place(GameObject sign, DifficultyLevel level, Vector3 position, float yawDegrees)
        {
            sign.GetComponent<MeshFilter>().sharedMesh = MeshFor(level);
            sign.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
        }

        /// <summary>
        /// Where a trail's sign stands: <see cref="EdgeOffsetMeters"/> beyond the left edge at the start, on
        /// the ground, facing back up the trail (toward skiers arriving at the top). False for a trail
        /// shorter than two samples.
        /// </summary>
        public static bool TryPlacement(TrailPath path, TrailCorridor corridor, TerrainQuery query, out Vector3 position, out float yawDegrees)
        {
            position = default;
            yawDegrees = 0f;
            if (path == null || corridor == null || query == null || path.Points.Count < 2 || corridor.Left.Count < 2) return false;
            var left = corridor.Left[0];
            var right = corridor.Right[0];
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
            var a = path.Points[0];
            var b = path.Points[1];
            yawDegrees = Mathf.Atan2((float)(a.East - b.East), (float)(a.North - b.North)) * Mathf.Rad2Deg;
            return true;
        }

        public Mesh MeshFor(DifficultyLevel level)
        {
            int i = (int)level;
            if (_meshes[i] == null) _meshes[i] = BuildMesh(level);
            return _meshes[i];
        }

        public void Destroy()
        {
            for (int i = 0; i < _meshes.Length; i++)
            {
                DestroyOwned(_meshes[i]);
                _meshes[i] = null;
            }

            if (_ownsMaterial) DestroyOwned(_material);
        }

        static void DestroyOwned(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        // Geometry: local +Y up, plate in the XY plane, faces ±Z.

        static Mesh BuildMesh(DifficultyLevel level)
        {
            var b = new Builder();
            const float post = 0.3f, plateDepth = 0.2f;
            float half = PlateSizeMeters / 2f;
            float plateCenterY = PostHeightMeters - half;
            b.Box(new Vector3(0f, (PostHeightMeters - PlateSizeMeters) / 2f, 0f), new Vector3(post, PostHeightMeters - PlateSizeMeters, post), PostColor);
            b.Box(new Vector3(0f, plateCenterY, 0f), new Vector3(PlateSizeMeters, PlateSizeMeters, plateDepth), PlateColor);

            var color = ColorOf(level);
            foreach (float side in new[] { 1f, -1f })
            {
                float z = side * (plateDepth / 2f + 0.02f);
                var normal = new Vector3(0f, 0f, side);
                var center = new Vector3(0f, plateCenterY, z);
                switch (level)
                {
                    case DifficultyLevel.Green:
                        b.Polygon(center, 1.4f, 24, 0f, normal, color);
                        break;
                    case DifficultyLevel.Blue:
                        b.Polygon(center, 1.3f * Mathf.Sqrt(2f), 4, 45f, normal, color);
                        break;
                    case DifficultyLevel.Black:
                        b.Polygon(center, 1.6f, 4, 0f, normal, color);
                        break;
                    default:
                        b.Polygon(center + new Vector3(-0.95f, 0f, 0f), 0.9f, 4, 0f, normal, color);
                        b.Polygon(center + new Vector3(0.95f, 0f, 0f), 0.9f, 4, 0f, normal, color);
                        break;
                }
            }

            var mesh = new Mesh { name = $"Trail sign ({TrailDifficulty.ShortName(level)})", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(b.Vertices);
            mesh.SetNormals(b.Normals);
            mesh.SetColors(b.Colors);
            mesh.SetTriangles(b.Triangles, 0, calculateBounds: true);
            return mesh;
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

            /// <summary>A regular polygon in the plate's plane (corners at radius, first corner at <paramref name="startDegrees"/> from up).</summary>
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
