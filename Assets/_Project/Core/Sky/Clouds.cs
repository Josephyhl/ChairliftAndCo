using System;
using System.Collections.Generic;
using ChairliftCo.Core.Randomness;

namespace ChairliftCo.Core.Sky
{
    /// <summary>
    /// One cloud shape: flat-shaded triangles in meters, origin at the middle of the flat base, +Y up,
    /// longest along X. Vertex colors are linear: white on top, a light blue-grey underneath.
    /// </summary>
    public sealed class CloudMesh
    {
        internal CloudMesh(int variant, float[] positions, float[] normals, float[] colors, int[] triangles,
            int puffs, double width, double depth, double height)
        {
            Variant = variant;
            Positions = positions;
            Normals = normals;
            Colors = colors;
            Triangles = triangles;
            Puffs = puffs;
            WidthMeters = width;
            DepthMeters = depth;
            HeightMeters = height;
        }

        public int Variant { get; }
        public float[] Positions { get; }
        public float[] Normals { get; }
        public float[] Colors { get; }
        public int[] Triangles { get; }
        public int VertexCount => Positions.Length / 3;
        public int TriangleCount => Triangles.Length / 3;

        /// <summary>Number of rounded lumps the cloud is built from.</summary>
        public int Puffs { get; }

        public double WidthMeters { get; }
        public double DepthMeters { get; }
        public double HeightMeters { get; }
    }

    /// <summary>
    /// Original low-poly fair-weather clouds (art direction D24): a row of faceted, slightly irregular
    /// lumps sharing one flat base, the middle one largest. Cosmetic: built from the
    /// <see cref="RandomStreams.Sky"/> stream and free to use trigonometry.
    /// </summary>
    public static class CloudGenerator
    {
        public const int StandardVariationCount = 8;
        public const int MaxTriangles = 400;

        /// <summary>Radius of the middle lump before an instance's scale.</summary>
        public const double BaseRadiusMeters = 60.0;

        const int Segments = 7;
        const int Stacks = 4;

        public static readonly float[] TopColor = { 0.97f, 0.98f, 1.0f };
        public static readonly float[] UnderColor = { 0.74f, 0.79f, 0.88f };

        public static IReadOnlyList<CloudMesh> StandardVariations()
        {
            var list = new List<CloudMesh>(StandardVariationCount);
            for (int v = 0; v < StandardVariationCount; v++) list.Add(Generate(v));
            return list;
        }

        public static CloudMesh Generate(int variant)
        {
            var random = DeterministicRandom.ForStream(variant, RandomStreams.Sky);
            int puffs = random.Range(3, 7); // 3–6
            double r0 = BaseRadiusMeters;

            // Lumps along X, alternating sides of the middle one, each smaller as it moves out.
            var centers = new List<(double x, double z, double radius)> { (0.0, 0.0, r0) };
            double east = 0.0, west = 0.0, eastRadius = r0, westRadius = r0;
            for (int i = 1; i < puffs; i++)
            {
                bool toEast = i % 2 == 1;
                double radius = (toEast ? eastRadius : westRadius) * random.Range(0.62, 0.85);
                double step = (toEast ? eastRadius : westRadius) * random.Range(0.55, 0.8) + 0.3 * radius;
                double z = r0 * random.Range(-0.3, 0.3);
                if (toEast) { east += step; eastRadius = radius; centers.Add((east, z, radius)); }
                else { west -= step; westRadius = radius; centers.Add((west, z, radius)); }
            }

            var b = new Builder();
            foreach (var (x, z, radius) in centers)
            {
                // Rounder on top, flattened below the base plane (y = 0).
                double rx = radius * random.Range(1.0, 1.25);
                double ry = radius * random.Range(0.85, 1.05);
                double rz = radius * random.Range(0.8, 1.0);
                double cy = ry * random.Range(0.25, 0.45);
                AddPuff(b, random, x, cy, z, rx, ry, rz);
            }

            return b.Build(variant, puffs);
        }

        static void AddPuff(Builder b, DeterministicRandom random, double cx, double cy, double cz, double rx, double ry, double rz)
        {
            // Rings of a low-poly ellipsoid; each ring vertex pushed in or out a little for an irregular look.
            var rings = new double[Stacks - 1][][];
            double twist = random.NextDouble() * Math.PI * 2.0;
            for (int s = 1; s < Stacks; s++)
            {
                double phi = Math.PI * s / Stacks; // 0 at the top
                rings[s - 1] = new double[Segments][];
                for (int k = 0; k < Segments; k++)
                {
                    double theta = twist + 2.0 * Math.PI * (k + 0.5 * (s % 2)) / Segments;
                    double jitter = random.Range(0.88, 1.12);
                    rings[s - 1][k] = Point(cx + rx * jitter * Math.Sin(phi) * Math.Cos(theta),
                        cy + ry * jitter * Math.Cos(phi), cz + rz * jitter * Math.Sin(phi) * Math.Sin(theta));
                }
            }

            var top = Point(cx, cy + ry * random.Range(0.95, 1.1), cz);
            var bottom = Point(cx, cy - ry, cz);
            var center = new[] { cx, cy, cz };

            for (int k = 0; k < Segments; k++)
            {
                int n = (k + 1) % Segments;
                b.Triangle(top, rings[0][k], rings[0][n], center);
                for (int s = 0; s < Stacks - 2; s++)
                {
                    b.Triangle(rings[s][k], rings[s + 1][k], rings[s][n], center);
                    b.Triangle(rings[s][n], rings[s + 1][k], rings[s + 1][n], center);
                }

                b.Triangle(bottom, rings[Stacks - 2][n], rings[Stacks - 2][k], center);
            }
        }

        /// <summary>Points below the shared base are lifted onto it, so every cloud has a flat underside.</summary>
        static double[] Point(double x, double y, double z) => new[] { x, y < 0.0 ? 0.0 : y, z };

        sealed class Builder
        {
            readonly List<float> _positions = new List<float>();
            readonly List<float> _normals = new List<float>();
            readonly List<float> _colors = new List<float>();
            readonly List<int> _triangles = new List<int>();
            double _minX = double.MaxValue, _maxX = double.MinValue, _minZ = double.MaxValue, _maxZ = double.MinValue, _maxY;

            public void Triangle(double[] p0, double[] p1, double[] p2, double[] center)
            {
                double ax = p1[0] - p0[0], ay = p1[1] - p0[1], az = p1[2] - p0[2];
                double bx = p2[0] - p0[0], by = p2[1] - p0[1], bz = p2[2] - p0[2];
                double nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
                double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (length < 1e-6) return; // squashed flat against the base: skip
                nx /= length; ny /= length; nz /= length;

                // Face away from the lump's center; faces lying on the base always face down.
                bool onBase = p0[1] == 0.0 && p1[1] == 0.0 && p2[1] == 0.0;
                double ox = (p0[0] + p1[0] + p2[0]) / 3.0 - center[0];
                double oy = onBase ? -1.0 : (p0[1] + p1[1] + p2[1]) / 3.0 - center[1];
                double oz = (p0[2] + p1[2] + p2[2]) / 3.0 - center[2];
                if (onBase) { ox = 0.0; oz = 0.0; }
                if (nx * ox + ny * oy + nz * oz < 0.0)
                {
                    (p1, p2) = (p2, p1);
                    nx = -nx; ny = -ny; nz = -nz;
                }

                // White where the face looks up, blue-grey where it looks down.
                double under = ny < 0.0 ? -ny : 0.0;
                var color = new float[3];
                for (int c = 0; c < 3; c++) color[c] = (float)(TopColor[c] + (UnderColor[c] - TopColor[c]) * under);

                foreach (var p in new[] { p0, p1, p2 })
                {
                    _triangles.Add(_positions.Count / 3);
                    _positions.Add((float)p[0]);
                    _positions.Add((float)p[1]);
                    _positions.Add((float)p[2]);
                    _normals.Add((float)nx);
                    _normals.Add((float)ny);
                    _normals.Add((float)nz);
                    _colors.AddRange(color);
                    _minX = Math.Min(_minX, p[0]); _maxX = Math.Max(_maxX, p[0]);
                    _minZ = Math.Min(_minZ, p[2]); _maxZ = Math.Max(_maxZ, p[2]);
                    _maxY = Math.Max(_maxY, p[1]);
                }
            }

            public CloudMesh Build(int variant, int puffs) =>
                new CloudMesh(variant, _positions.ToArray(), _normals.ToArray(), _colors.ToArray(), _triangles.ToArray(),
                    puffs, _maxX - _minX, _maxZ - _minZ, _maxY);
        }
    }

    /// <summary>
    /// Where clouds float. Distances from the map center in meters; altitude of the flat base above sea
    /// level. Low enough (750–1,250 m) that some show beside the mountain in the home view; at that height
    /// the view from the fully zoomed-out camera to the base still passes above them.
    /// </summary>
    public sealed class CloudSettings
    {
        public int Count { get; set; } = 16;

        /// <summary>Clouds stay outside this radius, so none drifts over the playable map (half-diagonal 1,414 m plus the widest cloud).</summary>
        public double InnerRadiusMeters { get; set; } = 1800.0;

        public double OuterRadiusMeters { get; set; } = 3200.0;
        public double MinAltitudeMeters { get; set; } = 750.0;
        public double MaxAltitudeMeters { get; set; } = 1250.0;
        public double MinScale { get; set; } = 0.9;
        public double MaxScale { get; set; } = 1.8;

        /// <summary>Drift speed along the ring around the map (cosmetic wind).</summary>
        public double DriftMetersPerSecond { get; set; } = 4.0;

        internal void Validate()
        {
            if (Count < 0 || Count > 200) throw new ArgumentOutOfRangeException(nameof(Count), Count, "Must be 0–200.");
            if (!(InnerRadiusMeters > 0.0 && InnerRadiusMeters < OuterRadiusMeters)) throw new ArgumentOutOfRangeException(nameof(InnerRadiusMeters), InnerRadiusMeters, "Must be positive and below the outer radius.");
            if (!(MinAltitudeMeters <= MaxAltitudeMeters)) throw new ArgumentOutOfRangeException(nameof(MinAltitudeMeters), MinAltitudeMeters, "Must not exceed the maximum altitude.");
            if (!(MinScale > 0.0 && MinScale <= MaxScale)) throw new ArgumentOutOfRangeException(nameof(MinScale), MinScale, "Must be positive and not exceed the maximum scale.");
        }
    }

    /// <summary>One cloud in the sky at time 0.</summary>
    public readonly struct PlacedCloud
    {
        public PlacedCloud(int variant, double angleRadians, double radiusMeters, double altitudeMeters, double yawDegrees, double scale)
        {
            Variant = variant;
            AngleRadians = angleRadians;
            RadiusMeters = radiusMeters;
            AltitudeMeters = altitudeMeters;
            YawDegrees = yawDegrees;
            Scale = scale;
        }

        public int Variant { get; }

        /// <summary>Bearing around the map center, counter-clockwise from east.</summary>
        public double AngleRadians { get; }

        public double RadiusMeters { get; }
        public double AltitudeMeters { get; }
        public double YawDegrees { get; }
        public double Scale { get; }

        /// <summary>Offset from the map center (east, north) after drifting for <paramref name="seconds"/>.</summary>
        public (double east, double north) OffsetAt(double seconds, double driftMetersPerSecond)
        {
            double angle = AngleRadians + driftMetersPerSecond * seconds / RadiusMeters;
            return (RadiusMeters * Math.Cos(angle), RadiusMeters * Math.Sin(angle));
        }
    }

    /// <summary>Spreads clouds evenly round a ring outside the map, so they frame the mountain without hiding it.</summary>
    public static class CloudLayout
    {
        public static IReadOnlyList<PlacedCloud> Generate(int seed, CloudSettings settings = null)
        {
            settings ??= new CloudSettings();
            settings.Validate();
            var random = DeterministicRandom.ForStream(seed, RandomStreams.Sky);
            var clouds = new List<PlacedCloud>(settings.Count);
            for (int i = 0; i < settings.Count; i++)
            {
                double angle = 2.0 * Math.PI * (i + random.Range(-0.35, 0.35)) / settings.Count;
                double radius = random.Range(settings.InnerRadiusMeters, settings.OuterRadiusMeters);
                double altitude = random.Range(settings.MinAltitudeMeters, settings.MaxAltitudeMeters);
                int variant = random.Range(0, CloudGenerator.StandardVariationCount);
                // Long axis roughly along the ring (tangent), give or take 30°.
                double yaw = 90.0 - angle * 180.0 / Math.PI + random.Range(-30.0, 30.0);
                double scale = random.Range(settings.MinScale, settings.MaxScale);
                clouds.Add(new PlacedCloud(variant, angle, radius, altitude, yaw, scale));
            }

            return clouds;
        }
    }
}
