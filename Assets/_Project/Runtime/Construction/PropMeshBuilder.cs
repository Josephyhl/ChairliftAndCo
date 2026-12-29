using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Builds vertex-colored prop meshes (lift towers, stations, chairs) out of simple shapes: beveled boxes, tapered
    /// tubes, bent pipes, turned and lofted forms. Shapes are placed through <see cref="Transform"/>, so a part can be
    /// described in its own space. Every triangle is wound to face the way its normals point.
    /// </summary>
    public sealed class PropMeshBuilder
    {
        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<Vector2> _thin = new List<Vector2>();
        readonly List<int> _triangles = new List<int>();
        readonly List<Vector2> _feet = new List<Vector2>();

        /// <summary>Applied to everything added from now on (rotation, position and uniform scale).</summary>
        public Matrix4x4 Transform { get; set; } = Matrix4x4.identity;

        /// <summary>
        /// Tubes and pipes added from now on are drawn at least this many pixels wide however far away (ropes and poles
        /// would break up into dots otherwise); 0 keeps their true width. The faceted vertex-color shader does it.
        /// </summary>
        public float MinPixels { get; set; }

        /// <summary>Marks for snow in the second UV set (its y): the winter thaws it to what lies under it (Winter.hlsl).</summary>
        public const float SnowOnTrees = -1f, SnowOnRocks = -2f, SnowOnRoofs = -3f, SnowOnGround = -4f;

        /// <summary>The mark snow-colored vertices added from now on get.</summary>
        public float SnowMark { get; set; } = SnowOnRoofs;

        public int TriangleCount => _triangles.Count / 3;

        /// <summary>
        /// Where the thing being added touches the ground (X, Z), so it can be moved up or down as one piece; null for
        /// snow and the like, whose every point follows the ground under it. See <see cref="Feet"/>.
        /// </summary>
        public Vector2? Foot { get; set; }

        /// <summary>For every vertex, the place on the ground that carries it.</summary>
        public Vector2[] Feet() => _feet.ToArray();

        int Vertex(Vector3 p, Vector3 n, Color c, float radius = 0f)
        {
            var at = Transform.MultiplyPoint3x4(p);
            _vertices.Add(at);
            _feet.Add(Foot ?? new Vector2(at.x, at.z));
            _normals.Add(Transform.MultiplyVector(n).normalized);
            _colors.Add(c);
            _thin.Add(radius > 0f && MinPixels > 0f ? new Vector2(radius * Transform.lossyScale.x, MinPixels) : IsSnow(c) ? new Vector2(0f, SnowMark) : Vector2.zero);
            return _vertices.Count - 1;
        }

        // The kit's snow in any brightness.
        static bool IsSnow(Color c) => c.r > 0.5f && Mathf.Abs(c.g / c.r - 0.90f / 0.86f) < 0.004f && Mathf.Abs(c.b / c.r - 0.97f / 0.86f) < 0.006f;

        void Triangle(int a, int b, int c)
        {
            var face = Vector3.Cross(_vertices[b] - _vertices[a], _vertices[c] - _vertices[a]);
            if (face.sqrMagnitude < 1e-14f) return;
            bool outward = Vector3.Dot(face, _normals[a] + _normals[b] + _normals[c]) > 0f;
            _triangles.Add(a);
            _triangles.Add(outward ? b : c);
            _triangles.Add(outward ? c : b);
        }

        /// <summary>A triangle in the order given, whatever its normals say.</summary>
        void Fixed(int a, int b, int c)
        {
            if (Vector3.Cross(_vertices[b] - _vertices[a], _vertices[c] - _vertices[a]).sqrMagnitude < 1e-14f) return;
            _triangles.Add(a);
            _triangles.Add(b);
            _triangles.Add(c);
        }

        /// <summary>A flat polygon (convex, in order) facing <paramref name="normal"/>.</summary>
        public void Face(Vector3 normal, Color color, params Vector3[] points)
        {
            int first = _vertices.Count;
            foreach (var p in points) Vertex(p, normal, color);
            for (int i = 2; i < points.Length; i++) Triangle(first, first + i - 1, first + i);
        }

        /// <summary>A flat polygon (convex, in order) with a color at each corner, blending across it.</summary>
        public void Face(Vector3 normal, Color[] colors, params Vector3[] points)
        {
            int first = _vertices.Count;
            for (int i = 0; i < points.Length; i++) Vertex(points[i], normal, colors[i]);
            for (int i = 2; i < points.Length; i++) Triangle(first, first + i - 1, first + i);
        }

        /// <summary>A shape made elsewhere: three numbers per vertex for place, normal and color.</summary>
        public void Shape(float[] positions, float[] normals, float[] colors, int[] triangles)
        {
            int first = _vertices.Count;
            for (int k = 0; k + 2 < positions.Length; k += 3)
                Vertex(new Vector3(positions[k], positions[k + 1], positions[k + 2]), new Vector3(normals[k], normals[k + 1], normals[k + 2]), new Color(colors[k], colors[k + 1], colors[k + 2]));
            for (int t = 0; t + 2 < triangles.Length; t += 3) Triangle(first + triangles[t], first + triangles[t + 1], first + triangles[t + 2]);
        }

        /// <summary>A smooth skin over a grid of points, seen from the side <paramref name="up"/> points to, with a color at each point.</summary>
        public void Sheet(Vector3[,] points, System.Func<int, int, Color> color, Vector3 up)
        {
            // The whole skin faces one way: steep or folded parts would otherwise turn over one by one and leave holes.
            int rows = points.GetLength(0), columns = points.GetLength(1), first = _vertices.Count;
            float facing = 0f;
            for (int r = 0; r + 1 < rows; r++)
            for (int c = 0; c + 1 < columns; c++)
                facing += Vector3.Dot(Vector3.Cross(points[r + 1, c + 1] - points[r, c], points[r, c + 1] - points[r + 1, c]), up);
            float side = facing < 0f ? -1f : 1f;

            for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                var along = points[Mathf.Min(r + 1, rows - 1), c] - points[Mathf.Max(r - 1, 0), c];
                var across = points[r, Mathf.Min(c + 1, columns - 1)] - points[r, Mathf.Max(c - 1, 0)];
                var normal = side * Vector3.Cross(along, across);
                Vertex(points[r, c], normal.sqrMagnitude > 1e-12f ? normal.normalized : up, color(r, c));
            }

            for (int r = 0; r + 1 < rows; r++)
            for (int c = 0; c + 1 < columns; c++)
            {
                int v = first + r * columns + c, x = v + columns, y = v + 1, z = v + columns + 1;
                Fixed(v, side > 0f ? x : y, side > 0f ? y : x);
                Fixed(y, side > 0f ? x : z, side > 0f ? z : x);
            }
        }

        /// <summary>A box; with <paramref name="bevel"/> its edges and corners are cut so they catch the light.</summary>
        public void Box(Vector3 center, Vector3 size, Color color, float bevel = 0f, Quaternion? rotation = null)
        {
            var q = rotation ?? Quaternion.identity;
            var h = size * 0.5f;
            bevel = Mathf.Min(bevel, 0.98f * Mathf.Min(h.x, Mathf.Min(h.y, h.z)));
            var inner = h - Vector3.one * bevel;
            Vector3 At(Vector3 local) => center + q * local;
            for (int a = 0; a < 3; a++)
            for (int s = -1; s <= 1; s += 2)
            {
                int u = (a + 1) % 3, w = (a + 2) % 3;
                var points = new Vector3[4];
                for (int k = 0; k < 4; k++)
                {
                    var p = Vector3.zero;
                    p[a] = s * h[a];
                    p[u] = (k == 0 || k == 3 ? -1 : 1) * inner[u];
                    p[w] = (k < 2 ? -1 : 1) * inner[w];
                    points[k] = At(p);
                }

                var normal = Vector3.zero;
                normal[a] = s;
                Face(q * normal, color, points);
                if (bevel <= 0f) continue;

                // Edge strip between this face and the next axis's faces.
                for (int t = -1; t <= 1; t += 2)
                {
                    var strip = new Vector3[4];
                    for (int k = 0; k < 4; k++)
                    {
                        var p = Vector3.zero;
                        bool onFirst = k == 0 || k == 3;
                        p[a] = s * (onFirst ? h[a] : inner[a]);
                        p[u] = t * (onFirst ? inner[u] : h[u]);
                        p[w] = (k < 2 ? -1 : 1) * inner[w];
                        strip[k] = At(p);
                    }

                    var n = Vector3.zero;
                    n[a] = s;
                    n[u] = t;
                    Face(q * n.normalized, color, strip);
                }
            }

            if (bevel <= 0f) return;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Face(q * new Vector3(x, y, z).normalized, color,
                    At(new Vector3(x * h.x, y * inner.y, z * inner.z)),
                    At(new Vector3(x * inner.x, y * h.y, z * inner.z)),
                    At(new Vector3(x * inner.x, y * inner.y, z * h.z)));
            }
        }

        /// <summary>A round bar from <paramref name="a"/> to <paramref name="b"/>, tapering between two radii.</summary>
        public void Tube(Vector3 a, Vector3 b, float radiusA, float radiusB, int sides, Color color, bool caps = true)
        {
            var axis = b - a;
            if (axis.sqrMagnitude < 1e-10f) return;
            axis.Normalize();
            Basis(axis, out var u, out var w);
            int first = _vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = 2f * Mathf.PI * i / sides;
                var n = u * Mathf.Cos(angle) + w * Mathf.Sin(angle);
                Vertex(a + n * radiusA, n, color, radiusA);
                Vertex(b + n * radiusB, n, color, radiusB);
            }

            for (int i = 0; i < sides; i++)
            {
                int k = first + 2 * i;
                Triangle(k, k + 1, k + 2);
                Triangle(k + 2, k + 1, k + 3);
            }

            if (!caps) return;
            Cap(a, -axis, u, w, radiusA, sides, color);
            Cap(b, axis, u, w, radiusB, sides, color);
        }

        void Cap(Vector3 center, Vector3 normal, Vector3 u, Vector3 w, float radius, int sides, Color color)
        {
            if (radius <= 0f) return;
            int middle = Vertex(center, normal, color);
            int first = _vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = 2f * Mathf.PI * i / sides;
                Vertex(center + (u * Mathf.Cos(angle) + w * Mathf.Sin(angle)) * radius, normal, color);
            }

            for (int i = 0; i < sides; i++) Triangle(middle, first + i, first + i + 1);
        }

        /// <summary>A pipe bent along a path, joints mitred, ends capped.</summary>
        public void Pipe(IReadOnlyList<Vector3> path, float radius, int sides, Color color)
        {
            int n = path.Count;
            if (n < 2) return;
            var tangent = (path[1] - path[0]).normalized;
            Basis(tangent, out var u, out _);
            int previous = -1;
            for (int k = 0; k < n; k++)
            {
                var ahead = k < n - 1 ? (path[k + 1] - path[k]).normalized : tangent;
                var behind = k > 0 ? (path[k] - path[k - 1]).normalized : ahead;
                tangent = (ahead + behind).normalized;
                u = (u - Vector3.Dot(u, tangent) * tangent).normalized;
                var w = Vector3.Cross(tangent, u);
                if (k == 0) Cap(path[0], -tangent, u, w, radius, sides, color);
                int first = _vertices.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float angle = 2f * Mathf.PI * i / sides;
                    var normal = u * Mathf.Cos(angle) + w * Mathf.Sin(angle);
                    Vertex(path[k] + normal * radius, normal, color, radius);
                }

                if (previous >= 0)
                {
                    for (int i = 0; i < sides; i++)
                    {
                        Triangle(previous + i, first + i, previous + i + 1);
                        Triangle(previous + i + 1, first + i, first + i + 1);
                    }
                }

                if (k == n - 1) Cap(path[k], tangent, u, w, radius, sides, color);
                previous = first;
            }
        }

        /// <summary>
        /// A form turned around the vertical axis through <paramref name="center"/>: each profile point is (radius,
        /// height); every band between two points is shaded round but keeps its own edge.
        /// </summary>
        public void Turned(Vector3 center, IReadOnlyList<Vector2> profile, int sides, Color color)
        {
            for (int k = 0; k + 1 < profile.Count; k++)
            {
                var a = profile[k];
                var b = profile[k + 1];
                var slope = new Vector2(b.y - a.y, a.x - b.x).normalized; // outward for a profile running upward
                int first = _vertices.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float angle = 2f * Mathf.PI * i / sides;
                    var out_ = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    var n = out_ * slope.x + Vector3.up * slope.y;
                    Vertex(center + out_ * a.x + Vector3.up * a.y, n, color);
                    Vertex(center + out_ * b.x + Vector3.up * b.y, n, color);
                }

                for (int i = 0; i < sides; i++)
                {
                    int v = first + 2 * i;
                    Triangle(v, v + 1, v + 2);
                    Triangle(v + 2, v + 1, v + 3);
                }
            }
        }

        /// <summary>
        /// A smooth skin over closed rings of equal size (each ring in the same order), closed at both ends.
        /// <paramref name="color"/> gives the color of a strip: the ring it starts at and the point it starts at.
        /// </summary>
        public void Loft(IReadOnlyList<Vector3[]> rings, System.Func<int, int, Color> color, Color ends)
        {
            int m = rings.Count, n = rings[0].Length;
            var normals = new Vector3[m, n];
            var centers = new Vector3[m];
            for (int r = 0; r < m; r++)
            {
                foreach (var p in rings[r]) centers[r] += p / n;
            }

            for (int r = 0; r < m; r++)
            for (int i = 0; i < n; i++)
            {
                var along = rings[Mathf.Min(r + 1, m - 1)][i] - rings[Mathf.Max(r - 1, 0)][i];
                var round = rings[r][(i + 1) % n] - rings[r][(i + n - 1) % n];
                var normal = Vector3.Cross(along, round).normalized;
                normals[r, i] = Vector3.Dot(normal, rings[r][i] - centers[r]) < 0f ? -normal : normal;
            }

            for (int r = 0; r + 1 < m; r++)
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var c = color(r, i);
                int v = Vertex(rings[r][i], normals[r, i], c);
                Vertex(rings[r + 1][i], normals[r + 1, i], c);
                Vertex(rings[r][j], normals[r, j], c);
                Vertex(rings[r + 1][j], normals[r + 1, j], c);
                Triangle(v, v + 1, v + 2);
                Triangle(v + 2, v + 1, v + 3);
            }

            Face((centers[0] - centers[1]).normalized, ends, rings[0]);
            Face((centers[m - 1] - centers[m - 2]).normalized, ends, rings[m - 1]);
        }

        /// <summary>
        /// A flat disc from <paramref name="inner"/> to <paramref name="outer"/> radius, <paramref name="half"/> thick each
        /// way, with <paramref name="holes"/> round openings of radius <paramref name="hole"/> centered <paramref name="at"/> from the axis.
        /// </summary>
        public void Perforated(float inner, float outer, float half, int holes, float at, float hole, Color color)
        {
            const int steps = 24;
            float wedge = Mathf.PI / holes;
            for (int k = 0; k < holes; k++)
            {
                float middle = 2f * wedge * k;
                var center = new Vector2(at, 0f);
                var ring = new Vector3[steps + 1];
                var border = new Vector3[steps + 1];
                var rays = new Vector3[steps + 1];
                var turn = Quaternion.Euler(0f, -middle * Mathf.Rad2Deg, 0f);
                for (int i = 0; i <= steps; i++)
                {
                    float angle = 2f * Mathf.PI * i / steps;
                    var ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    // Walk from the opening's edge to where this wedge of the disc ends.
                    float near = hole, far = outer * 2f;
                    for (int b = 0; b < 22; b++)
                    {
                        float t = (near + far) / 2f;
                        var p = center + ray * t;
                        float r = p.magnitude;
                        bool inside = r > inner && r < outer && p.x > 0f && Mathf.Abs(Mathf.Atan2(p.y, p.x)) < wedge;
                        if (inside) near = t;
                        else far = t;
                    }

                    ring[i] = turn * new Vector3(center.x + ray.x * hole, 0f, ray.y * hole);
                    border[i] = turn * new Vector3(center.x + ray.x * near, 0f, center.y + ray.y * near);
                    rays[i] = turn * new Vector3(ray.x, 0f, ray.y);
                }

                var up = Vector3.up * half;
                for (int i = 0; i < steps; i++)
                {
                    Face(Vector3.up, color, ring[i] + up, border[i] + up, border[i + 1] + up, ring[i + 1] + up);
                    Face(Vector3.down, color, ring[i] - up, border[i] - up, border[i + 1] - up, ring[i + 1] - up);
                    Face(-(rays[i] + rays[i + 1]).normalized, color, ring[i] + up, ring[i + 1] + up, ring[i + 1] - up, ring[i] - up);
                }
            }
        }

        /// <summary>A rounded pillow of snow lying on a flat <paramref name="width"/> × <paramref name="depth"/> top centered at <paramref name="center"/>.</summary>
        public void Pillow(Vector3 center, float width, float depth, float height, Color color)
        {
            float r = Mathf.Min(width, depth) * 0.5f;
            var rings = new List<Vector3[]>();
            foreach (var (up, inset) in new[] { (-0.15f, 0.02f), (0.25f, -0.03f), (0.62f, 0.05f), (0.88f, 0.22f), (1f, 0.5f) })
            {
                float cut = inset * Mathf.Min(height * 1.4f, r);
                rings.Add(RoundedRectangle(center + Vector3.up * (up * height), width - 2f * cut, depth - 2f * cut, Mathf.Max(0.05f, Mathf.Min(r * 0.98f, height * 0.9f) - cut)));
            }

            Loft(rings, (_, __) => color, color);
        }

        /// <summary>
        /// A ring for <see cref="Loft"/>: a level rectangle with round corners, 16 points from +X over +Z. The strips that
        /// start at points 3, 7, 11 and 15 are its flat +Z, −X, −Z and +X sides, the others its corners.
        /// </summary>
        public static Vector3[] RoundedRectangle(Vector3 center, float width, float depth, float corner)
        {
            corner = Mathf.Min(corner, 0.49f * Mathf.Min(width, depth));
            const int perCorner = 4;
            var points = new Vector3[4 * perCorner];
            for (int q = 0; q < 4; q++)
            {
                float sx = q == 0 || q == 3 ? 1f : -1f, sz = q < 2 ? 1f : -1f;
                for (int k = 0; k < perCorner; k++)
                {
                    float angle = (q + (float)k / (perCorner - 1)) * Mathf.PI / 2f;
                    points[q * perCorner + k] = center + new Vector3(
                        sx * (width / 2f - corner) + corner * Mathf.Cos(angle), 0f,
                        sz * (depth / 2f - corner) + corner * Mathf.Sin(angle));
                }
            }

            return points;
        }

        /// <summary>A smooth curve through control points (Catmull-Rom), <paramref name="steps"/> pieces per span.</summary>
        public static List<Vector3> Curve(int steps, params Vector3[] points)
        {
            var path = new List<Vector3>();
            for (int k = 0; k + 1 < points.Length; k++)
            {
                var p0 = points[Mathf.Max(k - 1, 0)];
                var p1 = points[k];
                var p2 = points[k + 1];
                var p3 = points[Mathf.Min(k + 2, points.Length - 1)];
                for (int s = 0; s < steps; s++)
                {
                    float t = (float)s / steps, t2 = t * t, t3 = t2 * t;
                    path.Add(0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3));
                }
            }

            path.Add(points[points.Length - 1]);
            return path;
        }

        static void Basis(Vector3 axis, out Vector3 u, out Vector3 w)
        {
            var helper = Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right;
            u = Vector3.Cross(helper, axis).normalized;
            w = Vector3.Cross(axis, u);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (_vertices.Count > ushort.MaxValue) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetColors(_colors);
            mesh.SetUVs(1, _thin);
            mesh.SetTriangles(_triangles, 0, calculateBounds: true);
            return mesh;
        }
    }
}
