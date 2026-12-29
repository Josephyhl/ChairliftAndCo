using System;
using System.Collections.Generic;
using ChairliftCo.Runtime.Construction;
using UnityEngine;

namespace ChairliftCo.Runtime.Winter
{
    public enum ReservoirSize
    {
        Small,
        Medium,
        Large,
    }

    /// <summary>
    /// Water stores for snowmaking (M10 art, 10.5): a basin behind an earth bank that follows the ground it stands on, the water, and a
    /// pump house on the bank. The mountain is not dug into: the floor lies just above the highest ground under it and the bank runs
    /// out to the ground on every side, so a slope makes it a dam. +Z is the pump house side, y = 0 the ground at the middle.
    /// </summary>
    public static class ReservoirMeshes
    {
        /// <summary>What a size needs and holds.</summary>
        public readonly struct Shape
        {
            public Shape(float floor, float crest, float depth, float berm)
            {
                FloorRadius = floor;
                CrestRadius = crest;
                Depth = depth;
                Berm = berm;
            }

            public float FloorRadius { get; }

            /// <summary>The bank's inner edge: the water at its fullest.</summary>
            public float CrestRadius { get; }

            public float Depth { get; }

            /// <summary>Width of the path on the bank.</summary>
            public float Berm { get; }

            /// <summary>Radius of a level site with nothing else on it: bank and pump house included, on slopes up to <see cref="SteepestGrade"/>.</summary>
            public float SiteRadius => 1.1f * (CrestRadius + Berm) + (Depth + 0.3f + 1.1f * SteepestGrade * (FloorRadius + CrestRadius + Berm)) / (GentlestBank - SteepestGrade) + 2f;
        }

        /// <summary>Steeper ground than this (rise over run) makes the lower bank a wall; Gameplay should refuse it.</summary>
        public const float SteepestGrade = 0.12f;

        const float Bank = 0.58f, Uneven = 0.04f, GentlestBank = Bank - Uneven; // rise over run of the bank

        static readonly Shape[] Shapes = { new Shape(8.0f, 11.5f, 2.2f, 2.4f), new Shape(14.0f, 18.5f, 2.8f, 3.0f), new Shape(23.0f, 29.0f, 3.6f, 3.8f) };

        public static Shape Of(ReservoirSize size) => Shapes[(int)size];

        /// <summary>A reservoir's meshes and where its water stands, empty and full.</summary>
        public sealed class Built
        {
            public Mesh Ground, Water;
            public float FloorY, FullY;

            /// <summary>Lamp over the pump house door.</summary>
            public Vector3 Lamp;

            /// <summary>Size of the water's surface against its fullest, at a level of 0–1.</summary>
            public float Spread;

            public float WaterY(float level) => Mathf.Lerp(FloorY + 0.25f, FullY, Mathf.Clamp01(level));
            public float WaterScale(float level) => Mathf.Lerp(Spread, 1f, Mathf.Clamp01(level));
        }

        static readonly Color Clay = new Color(0.185f, 0.150f, 0.120f), Gravel = new Color(0.225f, 0.205f, 0.190f), Boulder = new Color(0.245f, 0.225f, 0.215f),
            Boards = new Color(0.300f, 0.140f, 0.060f), Steel = new Color(0.30f, 0.33f, 0.38f), Pipe = new Color(0.045f, 0.26f, 0.36f), Iron = new Color(0.040f, 0.046f, 0.058f);

        /// <param name="ground">Height of the ground at a place of the reservoir's own space (+Z = pump house), against its middle.</param>
        public static Built Build(ReservoirSize size, Func<float, float, float> ground, int salt = 0)
        {
            var shape = Of(size);
            int sides = size == ReservoirSize.Small ? 32 : size == ReservoirSize.Medium ? 44 : 60;
            var outline = new float[sides + 1];
            float highest = float.NegativeInfinity;
            for (int i = 0; i <= sides; i++)
            {
                // An uneven shore, the same all the way in and out.
                float a = 2f * Mathf.PI * (i % sides) / sides;
                outline[i] = 1f + 0.10f * BuildingKit.Wave(3f + 1.1f * Mathf.Cos(a), 3f + 1.1f * Mathf.Sin(a), salt + 11) + 0.04f * BuildingKit.Wave(9f + 2.4f * Mathf.Cos(a), 9f + 2.4f * Mathf.Sin(a), salt + 12);
                foreach (float share in new[] { 0f, 0.5f, 1f })
                    highest = Mathf.Max(highest, ground(Mathf.Sin(a) * outline[i] * share * shape.FloorRadius, Mathf.Cos(a) * outline[i] * share * shape.FloorRadius));
            }

            float floor = highest + 0.12f, crest = floor + shape.Depth;
            var built = new Built { FloorY = floor, FullY = crest - 0.55f, Spread = (shape.FloorRadius + 0.5f) / shape.CrestRadius };
            Vector3 At(int i, float radius, float y)
            {
                float a = 2f * Mathf.PI * (i % sides) / sides;
                return new Vector3(Mathf.Sin(a) * outline[i] * radius, y, Mathf.Cos(a) * outline[i] * radius);
            }

            float HouseBerm(int i) => 4.6f * Mathf.SmoothStep(0f, 1f, 1.9f - Mathf.Abs(Mathf.DeltaAngle(360f * (i % sides) / sides, 0f)) * Mathf.Deg2Rad * shape.CrestRadius / 4.2f);
            var m = new PropMeshBuilder();

            // The basin: floor, lining with the marks of old water levels, and the path around it.
            const int steps = 6;
            var basin = new Vector3[steps + 2, sides + 1];
            for (int i = 0; i <= sides; i++)
            {
                basin[0, i] = new Vector3(0f, floor, 0f);
                for (int r = 0; r <= steps; r++)
                {
                    float t = r / (float)steps;
                    basin[r + 1, i] = At(i, Mathf.Lerp(shape.FloorRadius, shape.CrestRadius, t), floor + shape.Depth * t + (r == steps ? 0.06f : 0f));
                }
            }

            m.Sheet(basin, (r, i) => BuildingKit.Shade(Color.Lerp(Clay, Gravel, r / (steps + 1f)), (r % 2 == 0 ? 0.90f : 1.06f) * (0.92f + 0.16f * BuildingKit.Hash(i % sides, r, salt))), Vector3.up);

            // The bank: over the path and down to the ground, with snow on it (the shader thaws it to grass).
            const int down = 5;
            var bank = new Vector3[down + 3, sides + 1];
            var feet = new float[sides];
            float Outer(int i) => shape.CrestRadius + shape.Berm + HouseBerm(i);
            float Slope(int i) => Bank + Uneven * BuildingKit.Wave(i % sides * 0.7f, salt + 5);
            for (int i = 0; i < sides; i++)
            {
                float outer = Outer(i), slope = Slope(i), foot = outer;
                for (int k = 0; k < 200; k++)
                {
                    var p = At(i, foot, 0f);
                    if (crest - (foot - outer) * outline[i] * slope <= ground(p.x, p.z)) break;
                    foot += 0.35f;
                }

                feet[i] = foot;
            }

            // The foot runs round evenly, never short of the ground.
            for (int pass = 0; pass < 6; pass++)
            {
                var before = (float[])feet.Clone();
                for (int i = 0; i < sides; i++) feet[i] = Mathf.Max(before[i], 0.5f * (before[(i + 1) % sides] + before[(i + sides - 1) % sides]));
            }

            for (int i = 0; i <= sides; i++)
            {
                float outer = Outer(i), slope = Slope(i), foot = feet[i % sides];
                bank[0, i] = At(i, shape.CrestRadius - 0.02f, crest + 0.02f);
                bank[1, i] = At(i, outer - 0.35f, crest + 0.16f);
                for (int k = 0; k <= down; k++)
                {
                    float t = k / (float)down, radius = Mathf.Lerp(outer, foot, t);
                    var p = At(i, radius, 0f);
                    float y = Mathf.Max(crest - (radius - outer) * outline[i] * slope, ground(p.x, p.z) + (k == down ? -0.4f : 0.08f));
                    p.y = y + (k == 0 || k == down ? 0f : 0.16f * BuildingKit.Wave(i % sides * 0.8f, k * 1.3f, salt + 6));
                    if (k == down) p += new Vector3(p.x, 0f, p.z).normalized * 0.6f;
                    bank[k + 2, i] = p;
                }
            }

            m.SnowMark = PropMeshBuilder.SnowOnGround;
            m.Sheet(bank, (r, i) => BuildingKit.Snow, Vector3.up);
            m.SnowMark = PropMeshBuilder.SnowOnRoofs;

            // Boulders along the shore.
            int stones = Mathf.RoundToInt(shape.CrestRadius * 1.1f);
            for (int s = 0; s < stones; s++)
            {
                int i = Mathf.Min(sides - 1, (int)(sides * (s + 0.8f * BuildingKit.Hash(s, 3, salt)) / stones));
                if (Mathf.Abs(Mathf.DeltaAngle(360f * i / sides, 0f)) < 18f) continue;
                float big = 0.45f + 0.75f * BuildingKit.Hash(s, 4, salt), up = BuildingKit.Hash(s, 5, salt);
                m.Box(At(i, Mathf.Lerp(shape.CrestRadius - 1.6f, shape.CrestRadius + 0.3f, up), Mathf.Lerp(crest - 0.75f, crest + 0.1f, up)), new Vector3(1.5f, 0.85f, 1.1f) * big,
                    BuildingKit.Shade(Boulder, 0.85f + 0.35f * BuildingKit.Hash(s, 6, salt)), 0.24f * big, Quaternion.Euler(12f * up, 360f * BuildingKit.Hash(s, 7, salt), 14f * BuildingKit.Hash(s, 8, salt)));
            }

            PumpHouse(m, size, shape, outline[0], crest + 0.10f, floor, built);
            built.Ground = m.ToMesh("Reservoir " + size);
            built.Water = Water(shape, outline, sides);
            return built;
        }

        static void PumpHouse(PropMeshBuilder m, ReservoirSize size, Shape shape, float outline, float y, float floor, Built built)
        {
            int units = 1 + (int)size;
            float z = outline * (shape.CrestRadius + 0.5f * shape.Berm) + 2.6f, wide = 2.6f + 1.5f * units, deep = 3.0f, high = 2.4f;
            var at = new Vector3(0f, y, z);
            m.Box(at + new Vector3(0f, 0.05f, 0f), new Vector3(wide + 0.8f, 0.34f, deep + 0.8f), Boulder, 0.05f);
            m.Box(at + new Vector3(0f, 0.2f + high / 2f, 0f), new Vector3(wide, high, deep), Boards, 0.05f);
            for (int i = 0; i <= Mathf.RoundToInt(wide / 0.9f); i++)
                foreach (float side in new[] { -1f, 1f })
                    m.Box(at + new Vector3(-wide / 2f + i * wide / Mathf.RoundToInt(wide / 0.9f), 0.2f + high / 2f, side * (deep / 2f + 0.02f)), new Vector3(0.09f, high, 0.07f), BuildingKit.Shade(Boards, 0.62f));
            // Gables, roof and the snow on it.
            float ridge = y + 0.2f + high + 1.15f, eave = y + 0.2f + high, half = deep / 2f;
            foreach (float side in new[] { -1f, 1f })
            {
                m.Face(new Vector3(side, 0f, 0f), BuildingKit.Shade(Boards, 0.9f), new Vector3(side * wide / 2f, eave, z - half), new Vector3(side * wide / 2f, eave, z + half), new Vector3(side * wide / 2f, ridge, z));
                float tilt = Mathf.Atan2(ridge - eave, half) * Mathf.Rad2Deg;
                var middle = new Vector3(0f, (ridge + eave) / 2f - 0.02f, z + side * half / 2f);
                var turn = Quaternion.Euler(side * tilt, 0f, 0f);
                float run = Mathf.Sqrt(half * half + (ridge - eave) * (ridge - eave)) + 0.5f;
                m.Box(middle + turn * new Vector3(0f, 0.06f, side * 0.18f), new Vector3(wide + 0.7f, 0.12f, run), Iron, 0.02f, turn);
                m.Box(middle + turn * new Vector3(0f, 0.22f, side * 0.14f), new Vector3(wide + 0.6f, 0.22f, run - 0.10f), BuildingKit.Snow, 0.09f, turn);
            }

            // The door looks away from the water, with a lamp above it; a window beside it is lit at night.
            m.Box(at + new Vector3(-0.28f * wide, 1.18f, half + 0.05f), new Vector3(0.95f, 1.95f, 0.08f), Pipe, 0.02f);
            m.Box(at + new Vector3(0.20f * wide, 1.60f, half + 0.05f), new Vector3(0.95f, 0.75f, 0.06f), BuildingKit.WoodDark);
            m.Box(at + new Vector3(0.20f * wide, 1.60f, half + 0.075f), new Vector3(0.80f, 0.60f, 0.05f), new Color(0.050f, 0.085f, 0.130f, 0.80f));
            built.Lamp = at + new Vector3(-0.28f * wide, 2.42f, half + 0.30f);
            m.Box(built.Lamp, new Vector3(0.20f, 0.24f, 0.22f), BuildingKit.Lamplight, 0.03f);

            // One pump set for each size of plant: motor, casing and a pipe into the water.
            float shore = outline * shape.CrestRadius;
            for (int u = 0; u < units; u++)
            {
                float x = (u - (units - 1) / 2f) * 1.7f;
                var foot = new Vector3(x, y + 0.12f, z - half - 0.75f);
                m.Box(foot + new Vector3(0f, 0.10f, 0f), new Vector3(0.95f, 0.20f, 0.95f), Boulder, 0.03f);
                m.Tube(foot + new Vector3(0f, 0.20f, 0f), foot + new Vector3(0f, 0.95f, 0f), 0.30f, 0.27f, 10, Pipe);
                m.Tube(foot + new Vector3(0f, 0.95f, 0f), foot + new Vector3(0f, 1.12f, 0f), 0.20f, 0.16f, 8, Steel);
                m.Pipe(new[] { foot + new Vector3(0f, 0.45f, -0.2f), new Vector3(x, y + 0.55f, shore + 0.3f), new Vector3(x, y - 0.35f, shore - 1.0f), new Vector3(x, floor + 0.2f, outline * (shape.FloorRadius + 0.4f)) }, 0.15f, 8, Pipe);
            }

            if (size == ReservoirSize.Small) return;
            // A landing over the water with a gauge board, for the bigger ones.
            float reach = size == ReservoirSize.Large ? 6.5f : 4.2f, side_ = 0.5f * wide + 1.6f, inner = shore - reach;
            m.Box(new Vector3(side_, y + 0.10f, (shore + 0.8f + inner) / 2f), new Vector3(1.5f, 0.12f, reach + 1.2f), BuildingKit.WoodPale, 0.02f);
            for (int k = 0; k < 3; k++)
                foreach (float s in new[] { -0.7f, 0.7f })
                {
                    float at_ = Mathf.Lerp(inner + 0.2f, shore + 0.4f, k / 2f);
                    m.Tube(new Vector3(side_ + s, floor, at_), new Vector3(side_ + s, y + 1.05f, at_), 0.07f, 0.06f, 6, BuildingKit.WoodDark);
                }

            foreach (float s in new[] { -0.7f, 0.7f }) m.Tube(new Vector3(side_ + s, y + 0.98f, inner + 0.2f), new Vector3(side_ + s, y + 0.98f, shore + 0.4f), 0.045f, 0.045f, 5, BuildingKit.WoodPale);
            m.Box(new Vector3(side_, 0.5f * (floor + y) + 0.4f, inner - 0.1f), new Vector3(0.30f, y - floor + 0.9f, 0.06f), BuildingKit.White);
            for (float mark = floor + 0.4f; mark < y + 0.6f; mark += 0.5f) m.Box(new Vector3(side_, mark, inner - 0.14f), new Vector3(0.30f, 0.10f, 0.03f), Iron);
        }

        /// <summary>The water at its fullest around the middle; its first UV set runs from 0 in the middle to 1 at the shore.</summary>
        static Mesh Water(Shape shape, float[] outline, int sides)
        {
            const int rings = 5;
            var points = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            for (int r = 0; r <= rings; r++)
            for (int i = 0; i <= sides; i++)
            {
                float a = 2f * Mathf.PI * (i % sides) / sides, t = r / (float)rings, radius = t * outline[i] * (shape.CrestRadius - 0.35f);
                points.Add(new Vector3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius));
                uv.Add(new Vector2(t, shape.CrestRadius));
                if (r == rings || i == sides) continue;
                int v = points.Count - 1, w = v + sides + 1;
                triangles.AddRange(new[] { v, w, w + 1, v, w + 1, v + 1 });
            }

            var mesh = new Mesh { name = "Reservoir Water", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0, true);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
