using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;

namespace ChairliftCo.Core.Vegetation
{
    /// <summary>Which part of a conifer a triangle belongs to (also decides its color).</summary>
    public enum ConiferPart
    {
        Trunk = 0,
        Foliage = 1,
        Snow = 2,
        Underside = 3,
    }

    /// <summary>Overall build of a conifer; each variation picks one and randomizes within it.</summary>
    public enum ConiferForm
    {
        /// <summary>Tall and narrow with many short tiers (spruce-like).</summary>
        Slender = 0,

        /// <summary>Wide skirts and fewer, deeper tiers (fir-like).</summary>
        Broad = 1,

        /// <summary>Bare lower trunk and a compact, irregular crown on top (wind-shaped).</summary>
        Windswept = 2,
    }

    /// <summary>Low-poly, flat-shaded conifer mesh in tree space: base of the trunk at the origin, Y up, meters.</summary>
    public sealed class ConiferMesh
    {
        internal ConiferMesh(int variant, ConiferForm form, float[] positions, float[] normals, float[] colors,
            int[] triangles, ConiferPart[] parts, double height, double canopyRadius, int tiers)
        {
            Variant = variant;
            Form = form;
            Positions = positions;
            Normals = normals;
            Colors = colors;
            Triangles = triangles;
            TriangleParts = parts;
            HeightMeters = height;
            CanopyRadiusMeters = canopyRadius;
            Tiers = tiers;
        }

        public int Variant { get; }
        public ConiferForm Form { get; }

        /// <summary>x, y, z per vertex. Every triangle has its own three vertices (flat shading).</summary>
        public float[] Positions { get; }

        /// <summary>Face normal per vertex, the same for the three vertices of a triangle.</summary>
        public float[] Normals { get; }

        /// <summary>Linear r, g, b per vertex.</summary>
        public float[] Colors { get; }

        /// <summary>Vertex indices; (p0, p1, p2) is front-facing toward cross(p1 − p0, p2 − p0), Unity's convention.</summary>
        public int[] Triangles { get; }

        public ConiferPart[] TriangleParts { get; }

        public int VertexCount => Positions.Length / 3;
        public int TriangleCount => Triangles.Length / 3;

        /// <summary>Height of the tip above the trunk base.</summary>
        public double HeightMeters { get; }

        /// <summary>Largest horizontal distance of any vertex from the trunk axis.</summary>
        public double CanopyRadiusMeters { get; }

        public int Tiers { get; }
    }

    /// <summary>
    /// Original procedural conifers: stacked, slightly jittered cones over a short trunk, built from a
    /// variant number so every variation is reproducible. Dark evergreen foliage with snow on the upper
    /// band of each tier (art direction: "dark evergreens"). Cosmetic only — it uses the
    /// <see cref="RandomStreams.Vegetation"/> stream and Math.Sin/Cos, so shapes are reproducible on a
    /// given runtime but are not part of the bit-exact simulation contract.
    /// </summary>
    public static class ConiferGenerator
    {
        /// <summary>Number of variations in the standard library.</summary>
        public const int StandardVariationCount = 6;

        /// <summary>Most triangles any variation may use (keeps a forest cheap to draw).</summary>
        public const int MaxTriangles = 400;

        static readonly float[] TrunkColor = { 0.20f, 0.12f, 0.07f };
        static readonly float[] UndersideColor = { 0.025f, 0.05f, 0.035f };
        static readonly float[] SnowColor = { 0.86f, 0.90f, 0.95f };

        /// <summary>The standard library: variants 0 … <see cref="StandardVariationCount"/> − 1, forms cycling Slender, Broad, Windswept.</summary>
        public static IReadOnlyList<ConiferMesh> StandardVariations()
        {
            var list = new List<ConiferMesh>(StandardVariationCount);
            for (int v = 0; v < StandardVariationCount; v++) list.Add(Generate(v));
            return list;
        }

        public static ConiferForm FormOf(int variant) => (ConiferForm)(((variant % 3) + 3) % 3);

        public static ConiferMesh Generate(int variant)
        {
            var random = DeterministicRandom.ForStream(variant, RandomStreams.Vegetation);
            var form = FormOf(variant);

            double height, radiusFactor, trunkRadius, bareTrunk, snow;
            int tiers, sides;
            switch (form)
            {
                case ConiferForm.Slender:
                    height = random.Range(12.0, 16.0);
                    radiusFactor = random.Range(0.17, 0.21);
                    tiers = random.Range(5, 7);
                    bareTrunk = random.Range(0.06, 0.10);
                    break;
                case ConiferForm.Broad:
                    height = random.Range(9.0, 12.0);
                    radiusFactor = random.Range(0.28, 0.34);
                    tiers = random.Range(3, 5);
                    bareTrunk = random.Range(0.08, 0.12);
                    break;
                default:
                    height = random.Range(10.0, 14.0);
                    radiusFactor = random.Range(0.18, 0.24);
                    tiers = random.Range(3, 5);
                    bareTrunk = random.Range(0.32, 0.42);
                    break;
            }

            sides = random.Range(6, 9);
            trunkRadius = height * random.Range(0.020, 0.026);
            snow = random.Range(0.28, 0.42);
            double leanX = random.Range(-0.03, 0.03), leanZ = random.Range(-0.03, 0.03); // ≤ ~2.4°
            var foliage = new[]
            {
                (float)random.Range(0.045, 0.065), (float)random.Range(0.10, 0.135), (float)random.Range(0.065, 0.09),
            };

            var b = new Builder();
            double canopyBase = height * bareTrunk;
            double baseRadius = height * radiusFactor;

            // Trunk: a prism from the ground into the lowest tier.
            double trunkTop = canopyBase + 0.5 * (height - canopyBase) / tiers;
            AddPrism(b, trunkRadius, 0.0, trunkTop, 6, random.Range(0.0, Math.PI), leanX, leanZ, TrunkColor);

            // Tiers from the bottom up, overlapping; each narrower, with a random twist and jittered ring.
            double span = height - canopyBase;
            for (int t = 0; t < tiers; t++)
            {
                double f0 = (double)t / tiers, f1 = (double)(t + 1) / tiers;
                double bottom = canopyBase + span * f0 * (form == ConiferForm.Windswept ? 0.9 : 1.0);
                double top = t == tiers - 1 ? height : canopyBase + span * (f1 + 0.45 / tiers);
                double taper = 1.0 - 0.78 * f0;
                double radius = baseRadius * taper * random.Range(0.92, 1.08);
                if (form == ConiferForm.Windswept && t == 0) radius *= 1.15;
                double droop = (top - bottom) * random.Range(0.08, 0.16);   // skirt edge hangs below the ring
                double twist = random.Range(0.0, 2.0 * Math.PI);
                var ring = new double[sides * 3];
                for (int i = 0; i < sides; i++)
                {
                    double angle = twist + 2.0 * Math.PI * i / sides;
                    double r = radius * random.Range(0.82, 1.12);
                    double y = bottom - droop * random.Range(0.6, 1.0);
                    ring[3 * i] = r * Math.Cos(angle) + leanX * y;
                    ring[3 * i + 1] = y;
                    ring[3 * i + 2] = r * Math.Sin(angle) + leanZ * y;
                }

                var apex = new[] { leanX * top, top, leanZ * top };
                var center = new[] { leanX * bottom, bottom + 0.15 * (top - bottom), leanZ * bottom }; // underside dips up
                AddTier(b, apex, ring, center, sides, snow, foliage);
            }

            var mesh = b.Build(variant, form, height, tiers);
            if (mesh.TriangleCount > MaxTriangles) throw new InvalidOperationException("Conifer exceeds the triangle budget.");
            return mesh;
        }

        static void AddTier(Builder b, double[] apex, double[] ring, double[] center, int sides, double snow, float[] foliage)
        {
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                var r0 = Point(ring, i);
                var r1 = Point(ring, j);
                var m0 = Lerp(apex, r0, snow);
                var m1 = Lerp(apex, r1, snow);
                var outward = Sub(Mid(r0, r1), new[] { apex[0], r0[1], apex[2] });

                // Snow-covered band near the tier's apex, then green skirt, then the dark underside.
                b.Triangle(apex, m0, m1, Up(outward), SnowColor, ConiferPart.Snow);
                b.Triangle(m0, r0, r1, outward, foliage, ConiferPart.Foliage);
                b.Triangle(m0, r1, m1, outward, foliage, ConiferPart.Foliage);
                b.Triangle(center, r0, r1, new[] { 0.0, -1.0, 0.0 }, UndersideColor, ConiferPart.Underside);
            }
        }

        static void AddPrism(Builder b, double radius, double y0, double y1, int sides, double twist, double leanX, double leanZ, float[] color)
        {
            for (int i = 0; i < sides; i++)
            {
                double a0 = twist + 2.0 * Math.PI * i / sides, a1 = twist + 2.0 * Math.PI * (i + 1) / sides;
                var p00 = new[] { radius * Math.Cos(a0) + leanX * y0, y0, radius * Math.Sin(a0) + leanZ * y0 };
                var p10 = new[] { radius * Math.Cos(a1) + leanX * y0, y0, radius * Math.Sin(a1) + leanZ * y0 };
                var p01 = new[] { radius * Math.Cos(a0) + leanX * y1, y1, radius * Math.Sin(a0) + leanZ * y1 };
                var p11 = new[] { radius * Math.Cos(a1) + leanX * y1, y1, radius * Math.Sin(a1) + leanZ * y1 };
                double am = 0.5 * (a0 + a1);
                var outward = new[] { Math.Cos(am), 0.0, Math.Sin(am) };
                b.Triangle(p00, p01, p10, outward, color, ConiferPart.Trunk);
                b.Triangle(p01, p11, p10, outward, color, ConiferPart.Trunk);
            }
        }

        static double[] Point(double[] ring, int i) => new[] { ring[3 * i], ring[3 * i + 1], ring[3 * i + 2] };
        static double[] Lerp(double[] a, double[] b, double t) => new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t };
        static double[] Mid(double[] a, double[] b) => Lerp(a, b, 0.5);
        static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
        static double[] Up(double[] v) => new[] { v[0], v[1] + 1.0, v[2] };

        sealed class Builder
        {
            readonly List<float> _positions = new List<float>();
            readonly List<float> _normals = new List<float>();
            readonly List<float> _colors = new List<float>();
            readonly List<int> _triangles = new List<int>();
            readonly List<ConiferPart> _parts = new List<ConiferPart>();
            double _maxRadius;

            /// <summary>Adds a flat triangle, flipping its winding if needed so it faces toward <paramref name="outward"/>.</summary>
            public void Triangle(double[] p0, double[] p1, double[] p2, double[] outward, float[] color, ConiferPart part)
            {
                var n = Cross(Sub(p1, p0), Sub(p2, p0));
                if (n[0] * outward[0] + n[1] * outward[1] + n[2] * outward[2] < 0.0)
                {
                    (p1, p2) = (p2, p1);
                    n = new[] { -n[0], -n[1], -n[2] };
                }

                double length = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                if (length < 1e-9) return; // degenerate: skip
                foreach (var p in new[] { p0, p1, p2 })
                {
                    _triangles.Add(_positions.Count / 3);
                    _positions.Add((float)p[0]);
                    _positions.Add((float)p[1]);
                    _positions.Add((float)p[2]);
                    _normals.Add((float)(n[0] / length));
                    _normals.Add((float)(n[1] / length));
                    _normals.Add((float)(n[2] / length));
                    _colors.AddRange(color);
                    _maxRadius = Math.Max(_maxRadius, Math.Sqrt(p[0] * p[0] + p[2] * p[2]));
                }

                _parts.Add(part);
            }

            public ConiferMesh Build(int variant, ConiferForm form, double height, int tiers) =>
                new ConiferMesh(variant, form, _positions.ToArray(), _normals.ToArray(), _colors.ToArray(),
                    _triangles.ToArray(), _parts.ToArray(), height, _maxRadius, tiers);

            static double[] Cross(double[] a, double[] b) =>
                new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }
    }
}
