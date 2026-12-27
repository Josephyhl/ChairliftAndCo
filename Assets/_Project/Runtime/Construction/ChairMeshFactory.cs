using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Builds a chair mesh from a <see cref="ChairLayout"/>: benches of warm orange slats where the layout puts the seats
    /// and backs (owner A8), on a frame of bent steel tube with arm rests, a foot rest and a hanger that swings out to the right of the rope so it
    /// clears the sheave trains (art pass 2; the riders' right is the lift's outer side on both strands). Vertex colors
    /// for the faceted vertex-color shader. Chair space: origin at the cable grip, +Y up, +Z the riders' facing, +X their right.
    /// </summary>
    public static class ChairMeshFactory
    {
        public static readonly Color SeatColor = new Color(0.78f, 0.19f, 0.030f, 1f);
        public static readonly Color MetalColor = new Color(0.12f, 0.14f, 0.175f, 1f);
        static readonly Color GripColor = new Color(0.30f, 0.33f, 0.38f, 1f);

        /// <summary>How far the hanger swings out past the rope, meters.</summary>
        public const float HangerReachMeters = 0.42f;

        /// <summary>Shader used for chairs (the same flat vertex-color shader as conifers).</summary>
        public const string ShaderName = ConiferMeshFactory.ShaderName;

        public static Mesh Create(ChairLayout layout)
        {
            var m = new PropMeshBuilder();
            float seatY = -(float)ChairLayout.HangerMeters;
            float half = (float)layout.WidthMeters / 2f + 0.07f;
            foreach (var part in layout.Parts)
            {
                var center = new Vector3((float)part.CenterX, (float)part.CenterY, (float)part.CenterZ);
                var size = new Vector3((float)part.SizeX, (float)part.SizeY, (float)part.SizeZ);
                // Slats side by side with a narrow gap: across the seat from front to back, up the back rest.
                int slats = part.Kind == ChairPartKind.Seat ? 4 : part.Kind == ChairPartKind.Back ? 4 : 0;
                bool seat = part.Kind == ChairPartKind.Seat;
                float across = seat ? size.z : size.y, slat = across / Mathf.Max(slats, 1);
                for (int k = 0; k < slats; k++)
                {
                    float at = (k + 0.5f) * slat - across / 2f;
                    m.Box(center + (seat ? Vector3.forward : Vector3.up) * at,
                        seat ? new Vector3(size.x, size.y * 0.8f, slat - 0.022f) : new Vector3(size.x, slat - 0.022f, size.z * 0.8f),
                        SeatColor * (k % 2 == 0 ? 1f : 0.9f), 0.014f);
                }
            }

            // Grip on the rope and the hanger: out, down past the sheaves, back over the middle of the chair.
            m.Box(new Vector3(0f, -0.02f, 0f), new Vector3(0.13f, 0.17f, 0.34f), GripColor, 0.03f);
            float beam = seatY + 0.98f;
            m.MinPixels = 0.8f;
            m.Pipe(PropMeshBuilder.Curve(5,
                new Vector3(0f, -0.04f, 0f),
                new Vector3(HangerReachMeters * 0.78f, -0.12f, 0f),
                new Vector3(HangerReachMeters, -0.55f, -0.03f),
                new Vector3(HangerReachMeters * 0.80f, -1.05f, -0.12f),
                new Vector3(0.05f, beam + 0.12f, -0.28f),
                new Vector3(0f, beam - 0.02f, -0.30f)), 0.042f, 7, MetalColor);
            m.MinPixels = 0f;

            // The bail: one tube over the backs, down both sides and forward under the seats.
            var bail = new List<Vector3>();
            foreach (float side in new[] { -1f, 1f })
            {
                var leg = PropMeshBuilder.Curve(3,
                    new Vector3(side * half, seatY - 0.03f, 0.30f),
                    new Vector3(side * half, seatY - 0.05f, -0.14f),
                    new Vector3(side * half, seatY + 0.16f, -0.32f),
                    new Vector3(side * half, beam - 0.20f, -0.33f),
                    new Vector3(side * (half - 0.20f), beam, -0.32f));
                if (side > 0f) leg.Reverse();
                bail.AddRange(leg);
            }

            m.Pipe(bail, 0.03f, 6, MetalColor);
            m.Tube(new Vector3(-half, seatY - 0.05f, 0.20f), new Vector3(half, seatY - 0.05f, 0.20f), 0.026f, 0.026f, 6, MetalColor);
            m.Tube(new Vector3(-half, seatY - 0.05f, -0.16f), new Vector3(half, seatY - 0.05f, -0.16f), 0.026f, 0.026f, 6, MetalColor);

            // Arm rests, and the foot rest hanging in front.
            foreach (float side in new[] { -1f, 1f })
            {
                m.Pipe(PropMeshBuilder.Curve(3,
                    new Vector3(side * half, seatY + 0.36f, -0.33f),
                    new Vector3(side * half, seatY + 0.33f, 0.14f),
                    new Vector3(side * half, seatY + 0.12f, 0.30f),
                    new Vector3(side * half, seatY - 0.03f, 0.27f)), 0.024f, 6, MetalColor);
                float foot = side * Mathf.Min(half - 0.1f, 0.75f);
                m.Pipe(PropMeshBuilder.Curve(2,
                    new Vector3(foot, seatY - 0.05f, 0.18f),
                    new Vector3(foot, seatY - 0.25f, 0.40f),
                    new Vector3(foot, seatY - 0.45f, 0.42f)), 0.02f, 5, MetalColor);
            }

            m.Tube(new Vector3(-half + 0.05f, seatY - 0.45f, 0.42f), new Vector3(half - 0.05f, seatY - 0.45f, 0.42f), 0.028f, 0.028f, 6, MetalColor);
            return m.ToMesh($"Chair ({layout.Seats} seats)");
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
