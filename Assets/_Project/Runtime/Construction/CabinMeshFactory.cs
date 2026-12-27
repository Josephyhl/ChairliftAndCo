using System.Collections.Generic;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Builds the closed cabin of a gondola (D73, owner A11): a rounded body in the lift's color with a white line, glass
    /// all round, a snow-dusted roof and an arm that swings out past the sheave trains like the chairs' hanger. The doors
    /// are on the outer side (the riders' right), where the platforms are. Original shape, vertex colors for the faceted
    /// vertex-color shader. Cabin space: origin at the cable grip, +Y up, +Z the way of travel, +X the door side.
    /// </summary>
    public static class CabinMeshFactory
    {
        /// <summary>From the grip down to the underside of the cabin, meters.</summary>
        public const float DepthMeters = 3.36f;

        /// <summary>From the grip down to the floor guests step onto, meters.</summary>
        public const float FloorMeters = 3.24f;

        /// <summary>Half the width across the line and half the length along it, meters.</summary>
        public const float HalfWidth = 1.0f;
        public const float HalfLength = 1.15f;

        /// <summary>How much higher than for chairs the rope runs in the stations, so the floor clears the snow by a step.</summary>
        public const double RopeRaiseMeters = 0.3;

        const float Corner = 0.32f;
        const float DoorHalf = 0.5f;

        static readonly Color MetalColor = ChairMeshFactory.MetalColor;
        static readonly Color GripColor = new Color(0.30f, 0.33f, 0.38f, 1f);
        static readonly Color White = new Color(0.80f, 0.84f, 0.90f, 1f);
        static readonly Color Snow = new Color(0.86f, 0.90f, 0.97f, 1f);
        static readonly Color Dark = new Color(0.020f, 0.026f, 0.036f, 1f);

        // Glass in three steps from the dark of the cabin below to the sky mirrored above.
        static readonly Color GlassLow = new Color(0.020f, 0.045f, 0.075f, 1f);
        static readonly Color GlassMiddle = new Color(0.035f, 0.085f, 0.135f, 1f);
        static readonly Color GlassHigh = new Color(0.10f, 0.20f, 0.29f, 1f);

        // The inside seen through open doors, lit by a lamp: alpha below 1 keeps it glowing in the shade.
        static readonly Color Inside = new Color(0.090f, 0.060f, 0.045f, 0.45f);
        static readonly Color Bench = new Color(0.52f, 0.15f, 0.030f, 0.55f);
        static readonly Color Lamp = new Color(1.0f, 0.78f, 0.42f, 0.05f);

        /// <summary>Rings of the body from the underside up: height, half width, half length, corner radius.</summary>
        static readonly Vector4[] Body =
        {
            new Vector4(-DepthMeters, 0.80f, 0.95f, 0.22f),
            new Vector4(-3.22f, 0.97f, 1.12f, 0.30f),
            new Vector4(-2.74f, HalfWidth, HalfLength, Corner),
            new Vector4(-2.66f, HalfWidth, HalfLength, Corner),
            new Vector4(-2.30f, 0.985f, 1.135f, Corner),
            new Vector4(-1.94f, 0.960f, 1.110f, Corner),
            new Vector4(-1.62f, 0.935f, 1.085f, Corner),
            new Vector4(-1.50f, 0.920f, 1.070f, Corner),
            new Vector4(-1.38f, 0.800f, 0.950f, 0.30f),
            new Vector4(-1.31f, 0.500f, 0.650f, 0.24f),
        };

        public static Mesh Create(Color accent, bool doorsOpen)
        {
            var m = new PropMeshBuilder();
            var rings = new List<Vector3[]>();
            foreach (var r in Body) rings.Add(PropMeshBuilder.RoundedRectangle(new Vector3(0f, r.x, 0f), 2f * r.y, 2f * r.z, r.w));
            m.Loft(rings, (ring, point) =>
            {
                if (ring == 0) return Dark;
                if (ring == 2) return White;
                bool pane = point % 4 == 3;
                if (pane && ring == 3) return GlassLow;
                if (pane && ring == 4) return GlassMiddle;
                if (pane && ring == 5) return GlassHigh;
                return ring >= 7 ? White : accent;
            }, Dark);
            m.Pillow(new Vector3(0f, -1.36f, 0f), 1.45f, 1.75f, 0.13f, Snow);

            // Bumpers low on the front and back, a skid underneath.
            foreach (float z in new[] { -1f, 1f }) m.Box(new Vector3(0f, -3.0f, z * (HalfLength - 0.005f)), new Vector3(1.15f, 0.10f, 0.05f), Dark, 0.02f);
            m.Box(new Vector3(0f, -DepthMeters - 0.02f, 0f), new Vector3(0.9f, 0.07f, 1.5f), Dark, 0.02f);

            Doors(m, accent, doorsOpen);
            Arm(m);
            return m.ToMesh("Gondola cabin" + (doorsOpen ? " (doors open)" : ""));
        }

        static void Doors(PropMeshBuilder m, Color accent, bool open)
        {
            const float bottom = -3.20f, top = -1.58f, middle = (bottom + top) / 2f, height = top - bottom;
            if (!open)
            {
                // Seams around and between the two leaves.
                var lean = Quaternion.Euler(0f, 0f, 1.6f);
                foreach (float z in new[] { -DoorHalf, 0f, DoorHalf })
                    m.Box(new Vector3(HalfWidth - 0.022f, middle, z), new Vector3(0.05f, height, z == 0f ? 0.05f : 0.035f), Dark, 0f, lean);
                m.Box(new Vector3(0.93f, top, 0f), new Vector3(0.05f, 0.035f, 2f * DoorHalf), Dark);
                return;
            }

            m.Box(new Vector3(HalfWidth - 0.03f, middle, 0f), new Vector3(0.10f, height, 2f * DoorHalf), Inside);
            m.Box(new Vector3(HalfWidth - 0.025f, top - 0.09f, 0f), new Vector3(0.10f, 0.07f, 1.3f * DoorHalf), Lamp);
            foreach (float side in new[] { -1f, 1f })
            {
                // The ends of the two benches facing each other.
                m.Box(new Vector3(HalfWidth - 0.022f, -2.80f, side * 0.33f), new Vector3(0.10f, 0.11f, 0.34f), Bench);
                m.Box(new Vector3(HalfWidth - 0.022f, -2.47f, side * 0.455f), new Vector3(0.10f, 0.60f, 0.09f), Bench);
            }

            m.Box(new Vector3(HalfWidth + 0.02f, bottom, 0f), new Vector3(0.12f, 0.06f, 2f * DoorHalf), White, 0.01f);
            foreach (float side in new[] { -1f, 1f })
            {
                float z = side * (DoorHalf + 0.24f);
                m.Box(new Vector3(HalfWidth + 0.07f, middle, z), new Vector3(0.05f, height, 0.48f), accent, 0.02f);
                m.Box(new Vector3(HalfWidth + 0.085f, (-2.62f + -1.68f) / 2f, z), new Vector3(0.05f, 0.92f, 0.36f), GlassMiddle);
            }
        }

        static void Arm(PropMeshBuilder m)
        {
            m.Box(new Vector3(0f, -0.02f, 0f), new Vector3(0.16f, 0.20f, 0.52f), GripColor, 0.03f);
            m.MinPixels = 0.9f;
            float reach = ChairMeshFactory.HangerReachMeters;
            m.Pipe(PropMeshBuilder.Curve(5,
                new Vector3(0f, -0.04f, 0f),
                new Vector3(reach * 0.78f, -0.12f, 0f),
                new Vector3(reach, -0.48f, 0f),
                new Vector3(reach * 0.86f, -0.84f, 0f),
                new Vector3(0.10f, -1.06f, 0f),
                new Vector3(0f, -1.30f, 0f)), 0.062f, 8, MetalColor);
            m.MinPixels = 0f;
            m.Box(new Vector3(0f, -1.20f, 0f), new Vector3(0.14f, 0.10f, 1.20f), MetalColor, 0.02f);
            foreach (float z in new[] { -0.55f, 0.55f }) m.Tube(new Vector3(0f, -1.20f, z), new Vector3(0f, -1.36f, z), 0.05f, 0.07f, 8, GripColor);
        }

        /// <summary>
        /// The first <paramref name="riders"/> of <paramref name="seats"/> riders behind the glass: two benches face each
        /// other, so each shows head and shoulders in the front or back pane, and those at the ends in the side panes too.
        /// The panes are solid; the figures lie on them, tinted as if seen through. Null for no riders.
        /// </summary>
        public static Mesh CreateRiders(int seats, int riders)
        {
            if (riders <= 0) return null;
            var m = new PropMeshBuilder();
            int columns = Mathf.Max(1, (seats + 1) / 2);
            float pitch = 1.40f / columns;
            for (int i = 0; i < Mathf.Min(riders, seats); i++)
            {
                // Windows seats fill first: outermost columns, both benches, then inward.
                int pair = i / 2, from = pair / 2;
                bool right = pair % 2 == 0;
                int column = right ? columns - 1 - from : from;
                float bench = i % 2 == 0 ? 1f : -1f;
                float x = (column - (columns - 1) / 2f) * pitch;
                var jacket = GuestFigureFactory.Jackets[(i * 3 + 1) % GuestFigureFactory.Jackets.Length];
                Behind(m, new Vector3(x, 0f, bench), Vector3.forward * bench, jacket, Mathf.Min(0.36f, pitch * 0.94f));
                if (from == 0) Behind(m, new Vector3(right ? 1f : -1f, 0f, bench * 0.68f), Vector3.right * (right ? 1f : -1f), jacket, 0.29f);
            }

            return m.ToMesh($"Cabin riders ({riders} of {seats})");
        }

        /// <summary>Head and shoulders on the pane facing <paramref name="normal"/>, <paramref name="at"/> giving the place along it.</summary>
        static void Behind(PropMeshBuilder m, Vector3 at, Vector3 normal, Color jacket, float width)
        {
            bool front = Mathf.Abs(normal.z) > 0.5f;
            Vector3 Point(float across, float y)
            {
                // The panes lean in toward the roof.
                float t = Mathf.InverseLerp(-2.66f, -1.62f, y);
                float outward = (front ? Mathf.Lerp(HalfLength, 1.085f, t) : Mathf.Lerp(HalfWidth, 0.935f, t)) + 0.012f;
                return front ? new Vector3(at.x + across, y, normal.z * outward) : new Vector3(normal.x * outward, y, at.z + across);
            }

            var glass = GlassMiddle;
            var body = Color.Lerp(jacket, glass, 0.35f);
            var skin = Color.Lerp(ChairMeshFactory.FaceColor, glass, 0.55f);
            float w = width / 2f;
            m.Face(normal, body, Point(-w, -2.63f), Point(w, -2.63f), Point(w, -2.33f), Point(w * 0.62f, -2.21f), Point(-w * 0.62f, -2.21f), Point(-w, -2.33f));
            var head = new Vector3[8];
            for (int k = 0; k < head.Length; k++)
            {
                float angle = (k + 0.5f) * Mathf.PI / 4f;
                head[k] = Point(0.105f * Mathf.Cos(angle), -2.05f + 0.135f * Mathf.Sin(angle));
            }

            m.Face(normal, skin, head);
            // A helmet over the upper half of the head.
            var helmet = new[] { Point(0.115f, -2.03f), Point(0.115f, -1.96f), Point(0.055f, -1.895f), Point(-0.055f, -1.895f), Point(-0.115f, -1.96f), Point(-0.115f, -2.03f) };
            for (int k = 0; k < helmet.Length; k++) helmet[k] += normal * 0.006f;
            m.Face(normal, Color.Lerp(jacket * 0.5f, glass, 0.3f), helmet);
        }
    }
}
