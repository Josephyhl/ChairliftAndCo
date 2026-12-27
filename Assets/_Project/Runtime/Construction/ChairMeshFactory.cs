using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Builds a placeholder chair mesh from a <see cref="ChairLayout"/> (Step 4.6): one box per part, flat
    /// normals, vertex colors for the faceted vertex-color shader (seats and backs red, metal grey). Chair
    /// space: origin at the cable grip, +Y up, +Z the riders' facing, +X their right.
    /// </summary>
    public static class ChairMeshFactory
    {
        public static readonly Color SeatColor = new Color(0.80f, 0.16f, 0.14f, 0.6f);
        public static readonly Color MetalColor = new Color(0.32f, 0.34f, 0.38f, 1f);

        /// <summary>Shader used for chairs (the same flat vertex-color shader as conifers).</summary>
        public const string ShaderName = ConiferMeshFactory.ShaderName;

        public static Mesh Create(ChairLayout layout)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            foreach (var part in layout.Parts)
            {
                var color = part.Kind == ChairPartKind.Seat || part.Kind == ChairPartKind.Back ? SeatColor : MetalColor;
                AddBox(vertices, normals, colors, triangles,
                    new Vector3((float)part.CenterX, (float)part.CenterY, (float)part.CenterZ),
                    new Vector3((float)part.SizeX, (float)part.SizeY, (float)part.SizeZ) * 0.5f, color);
            }

            var mesh = new Mesh { name = $"Chair ({layout.Seats} seats)", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, calculateBounds: true);
            return mesh;
        }

        public static readonly Color JacketColor = new Color(0.16f, 0.36f, 0.78f, 1f);
        public static readonly Color PantsColor = new Color(0.14f, 0.15f, 0.20f, 1f);
        public static readonly Color FaceColor = new Color(0.92f, 0.76f, 0.62f, 1f);

        /// <summary>
        /// Placeholder riders on the first <paramref name="riders"/> seats of a chair (Step 4.10): a seated
        /// torso, head and thighs per rider, in chair space. Null for no riders.
        /// </summary>
        public static Mesh CreateRiders(ChairLayout layout, int riders)
        {
            if (riders <= 0) return null;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            foreach (var part in layout.Parts)
            {
                if (part.Kind != ChairPartKind.Seat || part.Seat >= riders) continue;
                float x = (float)part.CenterX;
                float top = (float)(part.CenterY + part.SizeY / 2);
                AddBox(vertices, normals, colors, triangles, new Vector3(x, top + 0.07f, 0.12f), new Vector3(0.34f, 0.14f, 0.42f) * 0.5f, PantsColor);
                AddBox(vertices, normals, colors, triangles, new Vector3(x, top + 0.33f, -0.12f), new Vector3(0.38f, 0.52f, 0.26f) * 0.5f, JacketColor);
                AddBox(vertices, normals, colors, triangles, new Vector3(x, top + 0.72f, -0.10f), new Vector3(0.22f, 0.24f, 0.22f) * 0.5f, FaceColor);
            }

            var mesh = new Mesh { name = $"Riders ({riders} of {layout.Seats})", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, calculateBounds: true);
            return mesh;
        }

        static void AddBox(List<Vector3> v, List<Vector3> n, List<Color> c, List<int> t, Vector3 center, Vector3 half, Color color)
        {
            var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
            for (int a = 0; a < 3; a++)
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var normal = axes[a] * sign;
                var u = axes[(a + 1) % 3];
                var w = axes[(a + 2) % 3];
                var faceCenter = center + Vector3.Scale(normal, half);
                var du = Vector3.Scale(u, half);
                var dw = Vector3.Scale(w, half);
                var p0 = faceCenter - du - dw;
                var p1 = faceCenter + du - dw;
                var p2 = faceCenter + du + dw;
                var p3 = faceCenter - du + dw;
                int i = v.Count;
                v.Add(p0);
                v.Add(p1);
                v.Add(p2);
                v.Add(p3);
                for (int k = 0; k < 4; k++)
                {
                    n.Add(normal);
                    c.Add(color);
                }

                // Unity's front face: Cross(b - a, c - a) points out of the face.
                if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), normal) > 0f)
                {
                    t.Add(i); t.Add(i + 1); t.Add(i + 2);
                    t.Add(i); t.Add(i + 2); t.Add(i + 3);
                }
                else
                {
                    t.Add(i); t.Add(i + 2); t.Add(i + 1);
                    t.Add(i); t.Add(i + 3); t.Add(i + 2);
                }
            }
        }
    }
}
