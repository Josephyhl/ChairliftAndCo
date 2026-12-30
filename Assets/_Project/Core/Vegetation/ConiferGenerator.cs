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
            int[] triangles, ConiferPart[] parts, double height, double canopyRadius, int tiers, bool[] snowy)
        {
            Variant = variant;
            Form = form;
            Positions = positions;
            Normals = normals;
            Colors = colors;
            Triangles = triangles;
            TriangleParts = parts;
            Snowy = snowy;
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

        /// <summary>Per vertex, whether it carries snow: what thaws, and what sinks into the dark of a far forest.</summary>
        public bool[] Snowy { get; }

        public int VertexCount => Positions.Length / 3;
        public int TriangleCount => Triangles.Length / 3;

        /// <summary>Height of the tip above the trunk base.</summary>
        public double HeightMeters { get; }

        /// <summary>Largest horizontal distance of any vertex from the trunk axis.</summary>
        public double CanopyRadiusMeters { get; }

        public int Tiers { get; }
    }

    /// <summary>
    /// Original procedural conifers: stacked tiers of drooping boughs over a short trunk, built from a
    /// variant number so every variation is reproducible. Dark evergreen foliage with a load of snow on each
    /// bough (art direction: "dark evergreens"; snow-laden since art pass 2). Cosmetic only — it uses the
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

        public static ConiferMesh Generate(int variant) => Grow(variant, null);

        /// <summary>Tiers and sides of a tree seen from afar.</summary>
        const int DistantTiers = 4, DistantSides = 6;

        /// <summary>
        /// The same tree for where it is a few pixels high (Step 13.4): plain cones in place of the boughs, as tall and as wide, a tenth of the
        /// triangles. Snow and needles take turns around a cone, in the proportion the boughs show from the usual height of the view, so that a
        /// wood keeps its brightness and its speckle where the two meet.
        /// </summary>
        public static ConiferMesh GenerateDistant(int variant)
        {
            var tiers = new List<Tier>();
            var full = Grow(variant, tiers);
            double snow = SnowInView(full);
            double white = Math.Min(1.0, 2.0 * snow), dark = 2.0 * snow - white; // every other side
            var b = new Builder { Snowy = true };
            int shown = Math.Min(DistantTiers, tiers.Count);
            for (int i = 0; i < shown; i++)
            {
                Tier low = tiers[i * tiers.Count / shown], high = tiers[(i + 1) * tiers.Count / shown - 1];
                var apex = new[] { high.LeanX * high.Top, high.Top, high.LeanZ * high.Top };
                float[] snowy = Snowed(low.Needles, white), green = Snowed(low.Needles, dark);
                for (int k = 0; k < DistantSides; k++)
                {
                    var p = low.OnRim(low.Twist + 2.0 * Math.PI * k / DistantSides);
                    var q = low.OnRim(low.Twist + 2.0 * Math.PI * (k + 1) / DistantSides);
                    var middle = Mid(p, q);
                    b.Triangle(apex, p, q, Sub(middle, new[] { apex[0], middle[1], apex[2] }), k % 2 == 0 ? snowy : green, ConiferPart.Foliage);
                }
            }

            b.Snowy = false;
            if (full.Form == ConiferForm.Windswept) // the only trunk that shows
                AddPrism(b, tiers[0].TrunkRadius, 0.0, tiers[0].Rim, 3, 0.4, tiers[0].LeanX, tiers[0].LeanZ, TrunkColor);
            return b.Build(variant, full.Form, full.HeightMeters, shown);
        }

        static float[] Snowed(float[] needles, double share)
        {
            var color = new float[3];
            for (int c = 0; c < 3; c++) color[c] = needles[c] + (float)share * (SnowColor[c] - needles[c]);
            return color;
        }

        /// <summary>How much of what one sees of a tree is snow, looking down at it from about 35 degrees, from all around.</summary>
        static double SnowInView(ConiferMesh m)
        {
            double snow = 0.0, all = 0.0;
            for (int t = 0; t < m.TriangleCount; t++)
            {
                int a = 3 * m.Triangles[3 * t], b = 3 * m.Triangles[3 * t + 1], c = 3 * m.Triangles[3 * t + 2];
                var p = m.Positions;
                double ux = p[b] - p[a], uy = p[b + 1] - p[a + 1], uz = p[b + 2] - p[a + 2], vx = p[c] - p[a], vy = p[c + 1] - p[a + 1], vz = p[c + 2] - p[a + 2];
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                double seen = 0.0;
                for (int k = 0; k < 8; k++) seen += Math.Max(0.0, 0.82 * (nx * Math.Cos(k * Math.PI / 4) + nz * Math.Sin(k * Math.PI / 4)) + 0.57 * ny);
                all += seen;
                if (m.TriangleParts[t] == ConiferPart.Snow) snow += seen;
            }

            return all > 0.0 ? snow / all : 0.0;
        }

        /// <summary>The outline of one tier: from its rim, as wide as its boughs reach on average, to its top.</summary>
        sealed class Tier
        {
            public double Rim, Top, Radius, Twist, LeanX, LeanZ, TrunkRadius;
            public float[] Needles;

            public double[] OnRim(double angle) => new[] { Radius * Math.Cos(angle) + LeanX * Rim, Rim, Radius * Math.Sin(angle) + LeanZ * Rim };
        }

        static ConiferMesh Grow(int variant, List<Tier> shapes)
        {
            var random = DeterministicRandom.ForStream(variant, RandomStreams.Vegetation);
            var form = FormOf(variant);

            double height, radiusFactor, trunkRadius, bareTrunk;
            int tiers, boughs;
            switch (form)
            {
                case ConiferForm.Slender:
                    height = random.Range(12.0, 16.0);
                    radiusFactor = random.Range(0.17, 0.21);
                    tiers = random.Range(6, 8);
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

            boughs = form == ConiferForm.Slender ? random.Range(5, 7) : random.Range(6, 8);
            trunkRadius = height * random.Range(0.020, 0.026);
            double leanX = random.Range(-0.03, 0.03), leanZ = random.Range(-0.03, 0.03); // ≤ ~2.4°
            var foliage = new[]
            {
                (float)random.Range(0.045, 0.065), (float)random.Range(0.115, 0.150), (float)random.Range(0.065, 0.085),
            };

            var b = new Builder();
            double canopyBase = height * bareTrunk;
            double baseRadius = height * radiusFactor;

            // Trunk: a prism from the ground into the lowest tier.
            double trunkTop = canopyBase + 0.5 * (height - canopyBase) / tiers;
            AddPrism(b, trunkRadius, 0.0, trunkTop, 6, random.Range(0.0, Math.PI), leanX, leanZ, TrunkColor);

            // Tiers from the bottom up, overlapping; each narrower, with a random twist. A tier is a skirt of boughs:
            // every bough is a ridge from the trunk to a drooping tip, with a notch between neighbors.
            double span = height - canopyBase;
            for (int t = 0; t < tiers; t++)
            {
                double f0 = (double)t / tiers, f1 = (double)(t + 1) / tiers;
                bool last = t == tiers - 1;
                double bottom = canopyBase + span * f0 * (form == ConiferForm.Windswept ? 0.9 : 1.0);
                double top = last ? height : canopyBase + span * (f1 + 0.45 / tiers);
                double taper = 1.0 - 0.78 * f0;
                double radius = baseRadius * taper * random.Range(0.92, 1.08);
                if (form == ConiferForm.Windswept && t == 0) radius *= 1.15;
                double droop = (top - bottom) * random.Range(0.12, 0.22);   // tips hang below the notches
                double twist = random.Range(0.0, 2.0 * Math.PI);
                int count = last ? Math.Max(4, boughs - 1) : boughs;
                var ring = new double[count * 6]; // tip 0, notch 0, tip 1, notch 1, …
                for (int i = 0; i < 2 * count; i++)
                {
                    bool tip = i % 2 == 0;
                    double angle = twist + Math.PI * (i + (tip ? random.Range(-0.18, 0.18) : 0.0)) / count;
                    double r = radius * (tip ? random.Range(0.90, 1.12) : random.Range(0.66, 0.78));
                    double y = bottom - droop * (tip ? random.Range(0.7, 1.0) : random.Range(-0.35, 0.0));
                    ring[3 * i] = r * Math.Cos(angle) + leanX * y;
                    ring[3 * i + 1] = y;
                    ring[3 * i + 2] = r * Math.Sin(angle) + leanZ * y;
                }

                var apex = new[] { leanX * top, top, leanZ * top };
                var center = new[] { leanX * bottom, bottom + 0.25 * (top - bottom), leanZ * bottom }; // underside dips up
                float shade = (float)(0.86 + 0.24 * f0); // the crown gets more light than the skirts
                var needles = new[] { foliage[0] * shade, foliage[1] * shade, foliage[2] * shade };
                AddTier(b, random, apex, ring, center, count, needles, last);
                if (shapes == null) continue;
                double reach = 0.0, height0 = 0.0;
                for (int i = 0; i < 2 * count; i++)
                {
                    double x = ring[3 * i] - leanX * ring[3 * i + 1], z = ring[3 * i + 2] - leanZ * ring[3 * i + 1];
                    reach += Math.Sqrt(x * x + z * z) / (2 * count);
                    height0 += ring[3 * i + 1] / (2 * count);
                }

                shapes.Add(new Tier { Rim = height0, Top = top, Radius = reach, Twist = twist, LeanX = leanX, LeanZ = leanZ, TrunkRadius = trunkRadius, Needles = needles });
            }

            var mesh = b.Build(variant, form, height, tiers);
            if (mesh.TriangleCount > MaxTriangles) throw new InvalidOperationException("Conifer exceeds the triangle budget.");
            return mesh;
        }

        static void AddTier(Builder b, DeterministicRandom random, double[] apex, double[] ring, double[] center, int boughs, float[] foliage, bool crown)
        {
            int n = 2 * boughs;
            double thickness = 0.035 * (apex[1] - center[1]) + 0.05;
            for (int k = 0; k < boughs; k++)
            {
                var tip = Point(ring, 2 * k);
                var right = Point(ring, 2 * k + 1);
                var left = Point(ring, (2 * k + n - 1) % n);
                foreach (var notch in new[] { left, right })
                {
                    var outward = Sub(Mid(tip, notch), new[] { apex[0], Mid(tip, notch)[1], apex[2] });
                    b.Triangle(apex, tip, notch, outward, foliage, ConiferPart.Foliage);
                    b.Triangle(center, tip, notch, new[] { 0.0, -1.0, 0.0 }, UndersideColor, ConiferPart.Underside);
                }

                // Snow lies along the bough's ridge, thickest over its outer half, and leaves the tip and the notches green.
                double load = random.Range(0.72, 0.94), spread = random.Range(0.50, 0.80);
                double from = crown ? 0.0 : random.Range(0.18, 0.34);
                var inner = Lift(Lerp(apex, tip, from), crown ? 0.0 : thickness);
                var outer = Lift(Lerp(apex, tip, load), thickness);
                foreach (var notch in new[] { left, right })
                {
                    var side = Lift(Lerp(apex, Lerp(tip, notch, spread), load * 0.84), thickness * 0.6);
                    b.Triangle(inner, outer, side, Up(Sub(outer, apex)), SnowColor, ConiferPart.Snow);
                }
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
        static double[] Up(double[] v) => new[] { 0.2 * v[0], 1.0, 0.2 * v[2] };
        static double[] Lift(double[] v, double up) => new[] { v[0], v[1] + up, v[2] };

        sealed class Builder
        {
            readonly List<float> _positions = new List<float>();
            readonly List<float> _normals = new List<float>();
            readonly List<float> _colors = new List<float>();
            readonly List<int> _triangles = new List<int>();
            readonly List<ConiferPart> _parts = new List<ConiferPart>();
            readonly List<bool> _snowy = new List<bool>();

            /// <summary>All that is added while this is set carries snow, whatever part it is.</summary>
            public bool Snowy;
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
                    _snowy.Add(Snowy || part == ConiferPart.Snow);
                    _maxRadius = Math.Max(_maxRadius, Math.Sqrt(p[0] * p[0] + p[2] * p[2]));
                }

                _parts.Add(part);
            }

            public ConiferMesh Build(int variant, ConiferForm form, double height, int tiers) =>
                new ConiferMesh(variant, form, _positions.ToArray(), _normals.ToArray(), _colors.ToArray(),
                    _triangles.ToArray(), _parts.ToArray(), height, _maxRadius, tiers, _snowy.ToArray());

            static double[] Cross(double[] a, double[] b) =>
                new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }
    }
}
