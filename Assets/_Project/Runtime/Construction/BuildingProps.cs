using ChairliftCo.Core.Vegetation;
using UnityEngine;
using static ChairliftCo.Runtime.Construction.BuildingKit;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// What stands around the buildings (D75): tables and parasols on the terraces, ski racks, lanterns, small firs with
    /// lights, firewood, flags and parked cars. Like the buildings, all of it is drawn into a <see cref="PropMeshBuilder"/>.
    /// </summary>
    static class BuildingProps
    {
        /// <summary>Colors of skis, boards and cars: bright, but fewer and deeper than the guests' jackets.</summary>
        static readonly Color[] Gear =
        {
            new Color(0.62f, 0.045f, 0.035f), new Color(0.025f, 0.19f, 0.50f), new Color(0.86f, 0.41f, 0.025f), new Color(0.010f, 0.300f, 0.330f),
            new Color(0.80f, 0.80f, 0.78f), new Color(0.205f, 0.050f, 0.350f), new Color(0.05f, 0.30f, 0.09f), new Color(0.75f, 0.10f, 0.25f),
        };

        static readonly Color[] Paint =
        {
            new Color(0.50f, 0.035f, 0.030f), new Color(0.70f, 0.72f, 0.74f), new Color(0.030f, 0.13f, 0.34f), new Color(0.045f, 0.050f, 0.060f),
            new Color(0.62f, 0.33f, 0.045f), new Color(0.035f, 0.17f, 0.12f), new Color(0.33f, 0.36f, 0.40f), new Color(0.55f, 0.50f, 0.40f),
        };

        /// <summary>A picnic table with two benches, a little snow left on it.</summary>
        public static void PicnicTable(PropMeshBuilder m, Vector3 at, float yaw, Color wood, int salt) => In(m, at, yaw, () =>
        {
            for (int i = -1; i <= 1; i++) m.Box(new Vector3(0f, 0.76f, i * 0.25f), new Vector3(1.9f, 0.06f, 0.235f), Shade(wood, 1f + 0.08f * i), 0.012f);
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float z in new[] { 0.66f, 0.88f }) m.Box(new Vector3(0f, 0.46f, side * z), new Vector3(1.9f, 0.055f, 0.20f), Shade(wood, z > 0.7f ? 0.94f : 1.04f), 0.012f);
                foreach (float x in new[] { -0.68f, 0.68f })
                {
                    Beam(m, new Vector3(x, 0f, side * 0.80f), new Vector3(x, 0.74f, side * 0.26f), 0.07f, 0.10f, WoodDark, 0f);
                    if (side > 0f) Beam(m, new Vector3(x + 0.05f, 0.41f, -0.92f), new Vector3(x + 0.05f, 0.41f, 0.92f), 0.06f, 0.09f, WoodDark, 0f);
                }
            }

            if (Hash(salt, 1) < 0.65f) m.Pillow(new Vector3(-0.35f + 0.6f * Hash(salt, 2), 0.785f, 0.08f), 0.9f, 0.46f, 0.08f, Snow);
            if (Hash(salt, 3) < 0.8f) m.Pillow(new Vector3(0.2f, 0.485f, Hash(salt, 4) < 0.5f ? 0.77f : -0.77f), 1.3f, 0.34f, 0.08f, Snow);
        });

        /// <summary>A round table with four stools.</summary>
        public static void RoundTable(PropMeshBuilder m, Vector3 at, float yaw, Color top, Color seat) => In(m, at, yaw, () =>
        {
            m.Turned(Vector3.zero, new[] { new Vector2(0.58f, 0.70f), new Vector2(0.62f, 0.72f), new Vector2(0.62f, 0.76f), new Vector2(0.58f, 0.78f), new Vector2(0f, 0.78f) }, 16, top);
            m.Turned(Vector3.zero, new[] { new Vector2(0.30f, 0f), new Vector2(0.28f, 0.04f), new Vector2(0.05f, 0.07f), new Vector2(0.05f, 0.72f) }, 10, Iron);
            for (int i = 0; i < 4; i++)
                In(m, Vector3.zero, 45f + 90f * i, () =>
                {
                    m.Box(new Vector3(0f, 0.45f, 0.98f), new Vector3(0.44f, 0.06f, 0.42f), seat, 0.02f);
                    m.Box(new Vector3(0f, 0.74f, 1.20f), new Vector3(0.44f, 0.34f, 0.05f), seat, 0.02f, Quaternion.Euler(10f, 0f, 0f));
                    foreach (float x in new[] { -0.17f, 0.17f })
                    foreach (float z in new[] { 0.82f, 1.15f })
                        m.Tube(new Vector3(x, 0f, z), new Vector3(x, 0.44f, z), 0.022f, 0.022f, 5, Iron, caps: false);
                });
        });

        /// <summary>An open parasol in two colors with snow on its top.</summary>
        public static void Parasol(PropMeshBuilder m, Vector3 at, float radius, Color color, Color other, int salt)
        {
            const int panels = 8;
            const float eave = 2.15f, peak = 2.85f;
            m.Tube(at, at + Vector3.up * (peak + 0.12f), 0.035f, 0.030f, 7, WoodPale);
            m.Turned(at, new[] { new Vector2(0.34f, 0f), new Vector2(0.32f, 0.10f), new Vector2(0.06f, 0.14f) }, 10, Iron);
            float turn = 360f * Hash(salt, 9);
            for (int i = 0; i < panels; i++)
            {
                Vector3 Rim(float k, float y) => at + Quaternion.Euler(0f, turn + 360f * k / panels, 0f) * new Vector3(0f, y, radius);
                var c = i % 2 == 0 ? color : other;
                Vector3 a = Rim(i, eave), b = Rim(i + 1, eave), top = at + Vector3.up * peak, out_ = Rim(i + 0.5f, 0f) - at;
                var n = Vector3.Cross(b - a, top - a).normalized;
                m.Face(n.y < 0f ? -n : n, c, a, b, top);
                m.Face(n.y < 0f ? n : -n, Shade(c, 0.6f), a, b, top);
                m.Face(out_, Shade(c, 0.92f), a, b, b + Vector3.down * 0.20f, a + Vector3.down * 0.20f);
                m.Face(-out_, Shade(c, 0.55f), a, b, b + Vector3.down * 0.20f, a + Vector3.down * 0.20f);
            }

            float cap = radius * (0.52f + 0.2f * Hash(salt, 10)), fall = (peak - eave) / radius;
            m.Turned(at + Vector3.up * peak, new[] { new Vector2(cap, -cap * fall + 0.0f), new Vector2(cap * 0.93f, -cap * 0.93f * fall + 0.09f), new Vector2(cap * 0.7f, -cap * 0.7f * fall + 0.14f), new Vector2(cap * 0.3f, -cap * 0.3f * fall + 0.13f), new Vector2(0f, 0.08f) }, 14, Snow);
        }

        /// <summary>A ski standing in a rack: foot at the origin, base toward −Z, leaning back by the given angle.</summary>
        static void Ski(PropMeshBuilder m, Vector3 foot, float lean, float length, Color color) => In(m, Matrix4x4.TRS(foot, Quaternion.Euler(-lean, 0f, 0f), Vector3.one), () =>
        {
            m.Box(new Vector3(0f, length * 0.46f, 0f), new Vector3(0.095f, length * 0.92f, 0.03f), color, 0.008f);
            m.Box(new Vector3(0f, length * 0.955f, 0.035f), new Vector3(0.088f, length * 0.12f, 0.024f), color, 0.008f, Quaternion.Euler(28f, 0f, 0f));
            m.Box(new Vector3(0f, length * 0.42f, 0.045f), new Vector3(0.08f, 0.26f, 0.06f), Iron, 0.01f);
            m.Box(new Vector3(0f, length * 0.62f, 0.017f), new Vector3(0.097f, 0.16f, 0.012f), White);
        });

        /// <summary>A snowboard standing in a rack.</summary>
        static void Board(PropMeshBuilder m, Vector3 foot, float lean, Color color, Color mark) => In(m, Matrix4x4.TRS(foot, Quaternion.Euler(-lean, 0f, 0f), Vector3.one), () =>
        {
            const float high = 1.52f;
            In(m, Matrix4x4.TRS(new Vector3(0f, high / 2f, 0f), Quaternion.Euler(90f, 0f, 0f), Vector3.one), () =>
                m.Loft(new[] { PropMeshBuilder.RoundedRectangle(new Vector3(0f, -0.015f, 0f), 0.28f, high, 0.138f), PropMeshBuilder.RoundedRectangle(new Vector3(0f, 0.015f, 0f), 0.28f, high, 0.138f) }, (_, __) => color, color));
            m.Box(new Vector3(0f, high * 0.5f, 0.02f), new Vector3(0.20f, 0.42f, 0.012f), mark);
            foreach (float y in new[] { 0.34f, 0.66f }) m.Box(new Vector3(0f, high * y, 0.05f), new Vector3(0.26f, 0.11f, 0.08f), Iron, 0.02f);
        });

        /// <summary>A timber rack along X with skis and boards leaning in it; <paramref name="filled"/> of its places are taken.</summary>
        public static void SkiRack(PropMeshBuilder m, Vector3 at, float yaw, float length, float filled, int salt) => In(m, at, yaw, () =>
        {
            foreach (float x in new[] { -length / 2f, length / 2f })
            {
                Beam(m, new Vector3(x, -0.3f, 0.24f), new Vector3(x, 1.16f, -0.05f), 0.09f, 0.09f, WoodDark, 0f);
                Beam(m, new Vector3(x, -0.3f, -0.36f), new Vector3(x, 1.16f, -0.05f), 0.09f, 0.09f, WoodDark, 0f);
            }

            Beam(m, new Vector3(-length / 2f - 0.15f, 1.12f, -0.05f), new Vector3(length / 2f + 0.15f, 1.12f, -0.05f), 0.09f, 0.11f, Wood, 0.015f);
            Beam(m, new Vector3(-length / 2f, 0.30f, 0.14f), new Vector3(length / 2f, 0.30f, 0.14f), 0.07f, 0.09f, Wood, 0.01f);
            m.Pillow(new Vector3(0f, 1.17f, -0.05f), length + 0.24f, 0.12f, 0.07f, Snow);
            for (float x = -length / 2f + 0.24f; x < length / 2f - 0.2f; x += 0.33f)
            {
                int k = Mathf.RoundToInt(x * 100f) + 1000;
                if (Hash(k, salt) > filled) continue;
                var color = Gear[(int)(Hash(k, salt, 1) * Gear.Length)];
                float lean = 14f + 4f * Hash(k, salt, 2);
                if (Hash(k, salt, 3) < 0.26f) Board(m, new Vector3(x, 0f, 0.36f), lean, color, Gear[(int)(Hash(k, salt, 4) * Gear.Length)]);
                else
                {
                    float tall = 1.62f + 0.22f * Hash(k, salt, 5);
                    Ski(m, new Vector3(x - 0.055f, 0f, 0.36f), lean, tall, color);
                    Ski(m, new Vector3(x + 0.055f, 0f, 0.36f), lean, tall, color);
                }
            }
        });

        /// <summary>Skis or a board upright in a shop window, facing out.</summary>
        public static void Shown(PropMeshBuilder m, Vector3 foot, int pick)
        {
            var color = Gear[(pick * 3 + 1) % Gear.Length];
            if (pick % 3 == 2)
            {
                Board(m, foot, 3f, color, Gear[(pick + 4) % Gear.Length]);
                return;
            }

            Ski(m, foot + Vector3.right * 0.065f, 3f, 1.62f, color);
            Ski(m, foot + Vector3.left * 0.065f, 3f, 1.62f, color);
        }

        /// <summary>Two crossed skis on a round board: the sign of a rental shop.</summary>
        public static void CrossedSkis(PropMeshBuilder m, Vector3 at, float radius, Color board, Color rim, Color ski)
        {
            Disc(m, at, radius, board, rim);
            foreach (float side in new[] { -1f, 1f })
                In(m, Matrix4x4.TRS(at + new Vector3(0f, -0.04f * radius, 0.09f + 0.02f * side), Quaternion.Euler(0f, 0f, side * 35f), Vector3.one * radius), () =>
                {
                    m.Box(new Vector3(0f, -0.06f, 0f), new Vector3(0.23f, 1.36f, 0.05f), ski, 0.012f);
                    m.Box(new Vector3(0f, 0.70f, 0.03f), new Vector3(0.23f, 0.22f, 0.05f), ski, 0.012f, Quaternion.Euler(24f, 0f, 0f));
                    m.Face(Vector3.forward, ski, new Vector3(-0.115f, 0.79f, 0.09f), new Vector3(0.115f, 0.79f, 0.09f), new Vector3(0f, 0.93f, 0.13f));
                    m.Box(new Vector3(0f, -0.12f, 0.04f), new Vector3(0.17f, 0.30f, 0.06f), Iron, 0.01f);
                });
        }

        /// <summary>A round sign board facing +Z.</summary>
        public static void Disc(PropMeshBuilder m, Vector3 at, float radius, Color board, Color rim) =>
            In(m, Matrix4x4.TRS(at, Quaternion.Euler(90f, 0f, 0f), Vector3.one), () =>
            {
                m.Turned(Vector3.zero, new[] { new Vector2(radius, -0.06f), new Vector2(radius, 0.07f), new Vector2(radius - 0.05f, 0.09f), new Vector2(radius * 0.88f, 0.09f), new Vector2(radius * 0.86f, 0.05f) }, 28, rim);
                m.Turned(Vector3.zero, new[] { new Vector2(radius * 0.87f, 0.05f), new Vector2(0f, 0.05f) }, 28, board);
            });

        /// <summary>A lantern on an iron post.</summary>
        public static void Lantern(PropMeshBuilder m, Vector3 foot, float height)
        {
            m.Tube(foot + Vector3.down * 0.5f, foot + Vector3.up * height, 0.055f, 0.045f, 8, Iron);
            m.Turned(foot, new[] { new Vector2(0.13f, -0.3f), new Vector2(0.13f, 0.18f), new Vector2(0.06f, 0.26f) }, 10, Iron);
            Lamp(m, foot + Vector3.up * height, 0.30f);
        }

        /// <summary>The lamp itself: warm glass in an iron frame under a small snowed-in roof.</summary>
        public static void Lamp(PropMeshBuilder m, Vector3 at, float size)
        {
            m.Box(at + Vector3.up * (0.60f * size), new Vector3(0.66f * size, 0.98f * size, 0.66f * size), Lamplight, 0.02f);
            foreach (float x in new[] { -1f, 1f })
            foreach (float z in new[] { -1f, 1f })
                m.Box(at + new Vector3(x * 0.34f * size, 0.60f * size, z * 0.34f * size), new Vector3(0.09f * size, 1.05f * size, 0.09f * size), Iron);
            m.Box(at + Vector3.up * 0.07f * size, new Vector3(0.84f * size, 0.10f * size, 0.84f * size), Iron);
            In(m, at + Vector3.up * 1.12f * size, 45f, () => m.Turned(Vector3.zero, new[] { new Vector2(0.72f * size, 0f), new Vector2(0.18f * size, 0.38f * size) }, 4, Iron));
            m.Turned(at + Vector3.up * 1.16f * size, new[] { new Vector2(0.52f * size, 0.02f), new Vector2(0.40f * size, 0.24f * size), new Vector2(0.18f * size, 0.44f * size), new Vector2(0f, 0.48f * size) }, 9, Snow);
        }

        /// <summary>A small fir like those of the forest, with lights in it if asked for; in a wooden tub or straight in the snow.</summary>
        public static void Fir(PropMeshBuilder m, Vector3 at, float height, bool lights, bool tub, int salt)
        {
            if (tub)
            {
                m.Turned(at, new[] { new Vector2(0.34f, -0.1f), new Vector2(0.42f, 0.48f), new Vector2(0.36f, 0.50f), new Vector2(0f, 0.44f) }, 9, Wood);
                m.Turned(at, new[] { new Vector2(0.375f, 0.10f), new Vector2(0.39f, 0.16f) }, 9, Iron);
                at += Vector3.up * 0.30f;
            }

            var tree = ConiferGenerator.Generate(1 + 3 * (salt % 2)); // the broad ones
            float scale = height / (float)tree.HeightMeters;
            In(m, Matrix4x4.TRS(at, Quaternion.Euler(0f, 360f * Hash(salt, 6), 0f), Vector3.one * scale), () =>
            {
                m.Shape(tree.Positions, tree.Normals, tree.Colors, tree.Triangles);
                if (!lights) return;
                // A light on some of the tips: the points of the needles farthest out.
                var taken = new System.Collections.Generic.List<Vector3>();
                for (int t = 0; t < tree.TriangleCount; t++)
                {
                    if (tree.TriangleParts[t] != ConiferPart.Foliage) continue;
                    var tip = Vector3.zero;
                    for (int c = 0; c < 3; c++)
                    {
                        int k = 3 * tree.Triangles[3 * t + c];
                        var p = new Vector3(tree.Positions[k], tree.Positions[k + 1], tree.Positions[k + 2]);
                        if (p.x * p.x + p.z * p.z > tip.x * tip.x + tip.z * tip.z) tip = p;
                    }

                    bool near = false;
                    foreach (var other in taken) near |= (other - tip).sqrMagnitude * scale * scale < 0.055f;
                    if (near) continue;
                    taken.Add(tip);
                    m.Box(tip, Vector3.one * (0.085f / scale), Lamplight, 0.02f / scale);
                }
            });
        }

        /// <summary>Split logs piled between two posts, their ends facing +Z.</summary>
        public static void Firewood(PropMeshBuilder m, Vector3 at, float yaw, float length, float height, int salt) => In(m, at, yaw, () =>
        {
            const float r = 0.105f;
            for (int row = 0; row * 2f * r * 0.88f < height; row++)
            for (float x = -length / 2f + r + (row % 2) * r; x < length / 2f - r * 0.5f; x += 2f * r)
            {
                int k = Mathf.RoundToInt(x * 100f) + 1000 * row;
                float radius = r * (0.82f + 0.2f * Hash(k, salt)), y = r + row * 2f * r * 0.88f, out_ = 0.24f + 0.05f * Hash(k, salt, 1);
                m.Tube(new Vector3(x, y, -0.22f), new Vector3(x, y, out_ - 0.01f), radius, radius, 6, WoodDark, caps: false);
                m.Tube(new Vector3(x, y, out_ - 0.02f), new Vector3(x, y, out_), radius, radius * 0.96f, 6, Shade(WoodPale, 0.85f + 0.35f * Hash(k, salt, 2)));
            }

            foreach (float side in new[] { -1f, 1f }) m.Box(new Vector3(side * (length / 2f + 0.05f), height / 2f, 0f), new Vector3(0.09f, height + 0.25f, 0.42f), WoodDark, 0.01f);
            m.Box(new Vector3(0f, height + 0.18f, 0.02f), new Vector3(length + 0.45f, 0.06f, 0.75f), Wood, 0.01f, Quaternion.Euler(8f, 0f, 0f));
            m.Pillow(new Vector3(0f, height + 0.20f, 0.02f), length + 0.40f, 0.68f, 0.20f, Snow);
        });

        /// <summary>A flag pole with a long banner in two colors.</summary>
        public static void Banner(PropMeshBuilder m, Vector3 foot, float height, Color color, Color other, int salt)
        {
            m.Tube(foot + Vector3.down * 0.5f, foot + Vector3.up * height, 0.055f, 0.035f, 8, Steel);
            m.Turned(foot + Vector3.up * height, new[] { new Vector2(0f, -0.04f), new Vector2(0.08f, 0.02f), new Vector2(0.06f, 0.10f), new Vector2(0f, 0.13f) }, 8, new Color(0.60f, 0.42f, 0.12f));
            m.Tube(foot + Vector3.up * (height - 0.18f), foot + new Vector3(0.86f, height - 0.18f, 0f), 0.02f, 0.02f, 5, Steel);
            const int columns = 4;
            foreach (float face in new[] { 1f, -1f })
            foreach (var (from, to, tone) in new[] { (0f, 0.62f, color), (0.62f, 0.80f, other), (0.80f, 1f, color) })
            {
                const int rows = 4;
                var grid = new Vector3[rows + 1, columns + 1];
                for (int r = 0; r <= rows; r++)
                for (int c = 0; c <= columns; c++)
                {
                    float share = Mathf.Lerp(from, to, (float)r / rows), down = 2.6f * share, along = 0.06f + 0.78f * c / columns;
                    float notch = share > 0.99f ? 0.22f * Mathf.Abs(2f * c / columns - 1f) : 0f;
                    grid[r, c] = foot + new Vector3(along, height - 0.20f - down - notch, 0.09f * Mathf.Sin(down * 2.1f + along * 3f + salt) * (0.2f + share) + 0.006f * face);
                }

                m.Sheet(grid, (_, __) => tone, new Vector3(0f, 0.15f, face));
            }
        }

        /// <summary>A string of small warm lights hanging from a to b.</summary>
        public static void Lights(PropMeshBuilder m, Vector3 a, Vector3 b, float sag)
        {
            int n = Mathf.Max(4, Mathf.RoundToInt(Vector3.Distance(a, b) / 0.55f));
            var path = new Vector3[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n;
                path[i] = Vector3.Lerp(a, b, t) + Vector3.down * (sag * 4f * t * (1f - t));
            }

            m.Pipe(path, 0.012f, 4, Iron);
            for (int i = 1; i < n; i++) m.Turned(path[i], new[] { new Vector2(0f, -0.17f), new Vector2(0.062f, -0.11f), new Vector2(0.045f, -0.04f), new Vector2(0f, -0.02f) }, 6, Lamplight);
        }

        /// <summary>A small board on legs with today's menu or prices.</summary>
        public static void ChalkBoard(PropMeshBuilder m, Vector3 at, float yaw, Color frame) => In(m, Matrix4x4.TRS(at, Quaternion.Euler(-9f, yaw, 0f), Vector3.one), () =>
        {
            m.Box(new Vector3(0f, 0.66f, 0f), new Vector3(0.80f, 1.12f, 0.06f), frame, 0.02f);
            m.Box(new Vector3(0f, 0.70f, 0.03f), new Vector3(0.66f, 0.92f, 0.03f), Iron);
            for (int i = 0; i < 5; i++) m.Box(new Vector3(0.05f * (i % 2), 1.02f - 0.16f * i, 0.05f), new Vector3(0.48f - 0.10f * (i % 3), 0.035f, 0.01f), White);
            m.Pillow(new Vector3(0f, 1.22f, 0f), 0.80f, 0.11f, 0.07f, Snow);
        });

        // ---- Cars ----

        public const int CarKinds = 10;

        /// <summary>
        /// A parked car on the ground at the origin, its front toward +Z: hatchbacks, wagons with skis on the roof, off-roaders,
        /// a van and a pickup, all with some snow on them. <paramref name="kind"/> 0–9 picks the shape and the paint.
        /// </summary>
        public static void Car(PropMeshBuilder m, int kind)
        {
            int shape = new[] { 0, 1, 2, 0, 3, 1, 2, 4, 1, 0 }[kind % CarKinds];
            var paint = Paint[(kind * 5 + 1) % Paint.Length];
            float length = new[] { 3.9f, 4.6f, 4.5f, 5.1f, 5.2f }[shape], width = shape == 3 ? 2.0f : 1.84f;
            float clear = shape == 2 || shape == 4 ? 0.36f : 0.26f, belt = shape == 3 ? 1.12f : clear + 0.68f;
            float roof = new[] { 1.52f, 1.50f, 1.80f, 2.25f, 1.80f }[shape];
            float z0 = new[] { -1.72f, -2.08f, -2.02f, -2.42f, -0.55f }[shape], z1 = new[] { 0.72f, 0.80f, 0.86f, 1.80f, 1.15f }[shape]; // cabin at the belt line
            float back = shape == 0 ? 0.34f : shape == 1 ? 0.42f : 0.16f, front = shape == 3 ? 0.55f : 0.62f; // how far the glass leans in

            var body = new[]
            {
                PropMeshBuilder.RoundedRectangle(new Vector3(0f, clear, 0f), width - 0.14f, length - 0.20f, 0.30f),
                PropMeshBuilder.RoundedRectangle(new Vector3(0f, clear + 0.10f, 0f), width, length, 0.36f),
                PropMeshBuilder.RoundedRectangle(new Vector3(0f, belt - 0.24f, 0f), width, length, 0.36f),
                PropMeshBuilder.RoundedRectangle(new Vector3(0f, belt - 0.06f, 0f), width - 0.05f, length - 0.10f, 0.36f),
                PropMeshBuilder.RoundedRectangle(new Vector3(0f, belt, 0f), width - 0.18f, length - 0.28f, 0.34f),
            };
            m.Loft(body, (r, _) => r == 0 ? Iron : paint, paint);

            // Glass house leaning in to the roof, pillars in the car's color at its corners.
            float middle = (z0 + z1) / 2f, deep = z1 - z0;
            Vector3[] Ring(float y, float share, float narrow) => PropMeshBuilder.RoundedRectangle(
                new Vector3(0f, y, middle + share * (back - front) / 2f), width - 0.20f - narrow, deep - share * (back + front), 0.16f);
            var glass = new Color(0.030f, 0.055f, 0.085f, 0.85f);
            m.Loft(new[] { Ring(belt - 0.02f, 0f, 0f), Ring(belt + 0.05f, 0.08f, 0.03f), Ring(roof - 0.09f, 0.92f, 0.26f), Ring(roof - 0.02f, 1f, 0.30f), Ring(roof, 1.06f, 0.44f) },
                (r, i) => r == 1 && i % 4 == 3 ? glass : paint, paint);
            if (shape != 0 && shape != 4)
                foreach (float side in new[] { -1f, 1f })
                    Beam(m, new Vector3(side * (width / 2f - 0.095f), belt + 0.02f, middle), new Vector3(side * (width / 2f - 0.225f), roof - 0.06f, middle), 0.05f, 0.09f, paint, 0f);

            if (shape == 4)
            {
                m.Box(new Vector3(0f, belt - 0.06f, -1.55f), new Vector3(width - 0.34f, 0.16f, 1.75f), Iron);
                m.Pillow(new Vector3(0f, belt - 0.02f, -1.55f), width - 0.36f, 1.70f, 0.22f, Snow);
            }

            // Wheels, lights, bumpers.
            float wheel = shape == 2 || shape == 4 ? 0.39f : 0.33f, axle = length * 0.31f;
            foreach (float x in new[] { -1f, 1f })
            foreach (float z in new[] { -axle, axle })
            {
                m.Tube(new Vector3(x * (width / 2f - 0.20f), wheel, z), new Vector3(x * (width / 2f + 0.015f), wheel, z), wheel, wheel, 14, Iron);
                m.Tube(new Vector3(x * (width / 2f), wheel, z), new Vector3(x * (width / 2f + 0.03f), wheel, z), wheel * 0.58f, wheel * 0.50f, 10, Steel);
            }

            foreach (float x in new[] { -1f, 1f })
            {
                m.Box(new Vector3(x * (width / 2f - 0.36f), belt - 0.22f, length / 2f - 0.02f), new Vector3(0.40f, 0.16f, 0.08f), new Color(0.85f, 0.88f, 0.86f, 0.7f), 0.02f);
                m.Box(new Vector3(x * (width / 2f - 0.30f), belt - 0.20f, -length / 2f + 0.02f), new Vector3(0.30f, 0.18f, 0.08f), new Color(0.55f, 0.02f, 0.02f, 0.7f), 0.02f);
                m.Box(new Vector3(x * (width / 2f + 0.05f), belt + 0.10f, z1 - 0.42f), new Vector3(0.18f, 0.13f, 0.09f), paint, 0.02f);
            }

            m.Box(new Vector3(0f, belt - 0.26f, length / 2f), new Vector3(0.72f, 0.20f, 0.05f), Iron, 0.01f);
            foreach (float z in new[] { -1f, 1f }) m.Box(new Vector3(0f, clear + 0.14f, z * (length / 2f - 0.01f)), new Vector3(width - 0.42f, 0.16f, 0.10f), Iron, 0.03f);

            // Snow it came with, and skis on the roofs of the wagons.
            float roofLong = deep - back - front, roofAt = middle + (back - front) / 2f;
            if (shape == 1)
            {
                foreach (float z in new[] { -0.45f, 0.45f }) Beam(m, new Vector3(-width / 2f + 0.28f, roof + 0.05f, roofAt + z), new Vector3(width / 2f - 0.28f, roof + 0.05f, roofAt + z), 0.05f, 0.05f, Iron, 0f);
                if (kind % 2 == 1) m.Box(new Vector3(0.22f, roof + 0.22f, roofAt), new Vector3(0.62f, 0.28f, 1.95f), Iron, 0.10f);
                for (int i = 0; i < 3; i++) m.Box(new Vector3(-0.18f - 0.14f * i, roof + 0.10f, roofAt + 0.05f * i), new Vector3(0.09f, 0.03f, 1.75f), Gear[(kind + 3 * i) % Gear.Length], 0.008f);
            }
            else m.Pillow(new Vector3(0f, roof - 0.02f, roofAt), width - 0.56f, roofLong - 0.02f, 0.17f + 0.10f * Hash(kind, 3), Snow);
            if (kind % 3 != 1 && shape != 3) m.Pillow(new Vector3(0f, belt - 0.02f, (z1 + length / 2f) / 2f + 0.02f), width - 0.42f, Mathf.Max(0.4f, length / 2f - z1 - 0.30f), 0.10f, Snow);
        }

        /// <summary>A coach, 11.6 m, its front toward +Z and its doors on the +X side.</summary>
        public static void Coach(PropMeshBuilder m, Color paint, Color stripe)
        {
            const float length = 11.6f, width = 2.5f;
            var glass = new Color(0.030f, 0.055f, 0.085f, 0.85f);
            Vector3[] Ring(float y, float inset) => PropMeshBuilder.RoundedRectangle(new Vector3(0f, y, 0f), width - 2f * inset, length - 2f * inset, 0.42f);
            m.Loft(new[] { Ring(0.34f, 0.10f), Ring(0.46f, 0f), Ring(1.44f, 0f), Ring(1.50f, 0.04f), Ring(2.54f, 0.09f), Ring(2.60f, 0.05f), Ring(2.92f, 0.09f), Ring(3.06f, 0.34f) },
                (r, _) => r == 0 ? Iron : r == 3 ? glass : paint, paint);
            foreach (float x in new[] { -1f, 1f })
            {
                // Posts between the windows, a stripe below them, wheels.
                for (int i = 0; i < 7; i++) m.Box(new Vector3(x * (width / 2f - 0.055f), 2.02f, -4.6f + 1.5f * i), new Vector3(0.05f, 1.06f, 0.12f), paint, 0f, Quaternion.Euler(0f, 0f, x * 2.7f));
                m.Box(new Vector3(x * (width / 2f + 0.005f), 1.12f, 0f), new Vector3(0.03f, 0.26f, length - 1.0f), stripe);
                m.Box(new Vector3(x * (width / 2f + 0.005f), 0.86f, -1.2f), new Vector3(0.03f, 0.10f, length - 3.4f), stripe);
                foreach (float z in new[] { -4.0f, -2.75f, 3.7f })
                {
                    m.Tube(new Vector3(x * (width / 2f - 0.30f), 0.48f, z), new Vector3(x * (width / 2f + 0.02f), 0.48f, z), 0.48f, 0.48f, 14, Iron);
                    m.Tube(new Vector3(x * (width / 2f), 0.48f, z), new Vector3(x * (width / 2f + 0.035f), 0.48f, z), 0.27f, 0.23f, 10, Steel);
                }

                Beam(m, new Vector3(x * (width / 2f - 0.1f), 2.55f, length / 2f - 0.12f), new Vector3(x * (width / 2f + 0.28f), 2.42f, length / 2f + 0.22f), 0.05f, 0.05f, Iron, 0f);
                m.Box(new Vector3(x * (width / 2f + 0.28f), 2.18f, length / 2f + 0.22f), new Vector3(0.10f, 0.46f, 0.24f), Iron, 0.03f);
                m.Box(new Vector3(x * 0.86f, 0.80f, length / 2f - 0.01f), new Vector3(0.46f, 0.20f, 0.08f), new Color(0.85f, 0.88f, 0.86f, 0.7f), 0.03f);
                m.Box(new Vector3(x * 0.98f, 0.95f, -length / 2f + 0.01f), new Vector3(0.22f, 0.42f, 0.08f), new Color(0.55f, 0.02f, 0.02f, 0.7f), 0.03f);
            }

            foreach (float z in new[] { 4.75f, 0.1f })
            {
                m.Box(new Vector3(width / 2f - 0.01f, 1.42f, z), new Vector3(0.05f, 2.05f, 0.98f), Iron);
                foreach (float off in new[] { -0.24f, 0.24f }) m.Box(new Vector3(width / 2f + 0.015f, 1.46f, z + off), new Vector3(0.04f, 1.78f, 0.40f), new Color(0.10f, 0.17f, 0.24f, 0.8f), 0.01f);
            }

            m.Box(new Vector3(0f, 2.70f, length / 2f - 0.04f), new Vector3(1.55f, 0.24f, 0.08f), Lamplight, 0.02f);
            m.Box(new Vector3(0f, 0.55f, length / 2f), new Vector3(width - 0.5f, 0.20f, 0.10f), Iron, 0.03f);
            m.Pillow(new Vector3(0f, 3.02f, -0.3f), width - 0.55f, length - 1.5f, 0.24f, Snow);
        }

        /// <summary>The orange plow truck, its blade toward +Z.</summary>
        public static void PlowTruck(PropMeshBuilder m)
        {
            Color orange = new Color(0.86f, 0.24f, 0.020f, 0.8f), glass = new Color(0.030f, 0.055f, 0.085f, 0.85f);
            m.Box(new Vector3(0f, 0.72f, -0.3f), new Vector3(1.5f, 0.36f, 6.2f), Iron, 0.05f);
            Vector3[] Ring(float y, float z, float w, float l) => PropMeshBuilder.RoundedRectangle(new Vector3(0f, y, z), w, l, 0.22f);
            m.Loft(new[] { Ring(0.80f, 1.7f, 2.3f, 2.2f), Ring(1.70f, 1.7f, 2.3f, 2.2f), Ring(1.76f, 1.68f, 2.2f, 2.1f), Ring(2.58f, 1.55f, 2.06f, 1.76f), Ring(2.72f, 1.52f, 1.96f, 1.62f) },
                (r, _) => r == 2 ? glass : orange, orange);
            foreach (float x in new[] { -0.98f, 0.98f })
            foreach (float z in new[] { 0.78f, 2.52f }) Beam(m, new Vector3(x * 1.06f, 1.74f, z), new Vector3(x, 2.62f, z > 1.6f ? 2.34f : 0.78f), 0.12f, 0.12f, orange, 0f);
            // The body with grit in it.
            foreach (float x in new[] { -1f, 1f }) m.Box(new Vector3(x * 1.08f, 1.58f, -1.6f), new Vector3(0.10f, 1.30f, 3.6f), orange, 0.02f);
            foreach (float z in new[] { 0.16f, -3.38f }) m.Box(new Vector3(0f, 1.58f, z), new Vector3(2.2f, 1.30f, 0.10f), orange, 0.02f);
            m.Box(new Vector3(0f, 0.98f, -1.6f), new Vector3(2.1f, 0.10f, 3.5f), Iron);
            m.Pillow(new Vector3(0f, 1.85f, -1.6f), 2.05f, 3.4f, 0.55f, Snow);
            foreach (float x in new[] { -1f, 1f })
            foreach (float z in new[] { 1.75f, -1.15f, -2.45f })
            {
                m.Tube(new Vector3(x * 0.72f, 0.50f, z), new Vector3(x * 1.14f, 0.50f, z), 0.50f, 0.50f, 14, Iron);
                m.Tube(new Vector3(x * 1.13f, 0.50f, z), new Vector3(x * 1.17f, 0.50f, z), 0.26f, 0.22f, 10, orange);
            }

            foreach (float x in new[] { -0.7f, 0.7f })
            {
                m.Box(new Vector3(x, 1.18f, 2.80f), new Vector3(0.34f, 0.24f, 0.08f), new Color(0.95f, 0.90f, 0.70f, 0.4f), 0.03f);
                Beam(m, new Vector3(x, 0.66f, 2.7f), new Vector3(x, 0.52f, 3.6f), 0.12f, 0.14f, Iron, 0f);
            }

            m.Turned(new Vector3(0f, 2.72f, 1.5f), new[] { new Vector2(0.17f, 0f), new Vector2(0.17f, 0.20f), new Vector2(0.09f, 0.28f), new Vector2(0f, 0.28f) }, 10, new Color(1f, 0.45f, 0.05f, 0.15f));

            // A curved blade, turned a little to one side.
            In(m, new Vector3(0f, 0f, 3.75f), 14f, () =>
            {
                const int up = 5;
                foreach (float face in new[] { 1f, -1f })
                {
                    var grid = new Vector3[up + 1, 2];
                    for (int i = 0; i <= up; i++)
                    for (int k = 0; k < 2; k++)
                    {
                        float t = (float)i / up;
                        grid[i, k] = new Vector3((k == 0 ? -1.75f : 1.75f) * (1f + 0.06f * t), 0.06f + 1.10f * t, 0.42f * (2f * t - 1f) * (2f * t - 1f) - 0.10f + 0.03f * face);
                    }

                    m.Sheet(grid, (i, _) => i == 0 ? Iron : orange, new Vector3(0f, 0f, face));
                }

                Beam(m, new Vector3(-1.85f, 1.17f, 0.32f), new Vector3(1.85f, 1.17f, 0.32f), 0.08f, 0.08f, Iron, 0f);
            });
        }
    }
}
