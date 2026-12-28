using System;
using System.Collections.Generic;
using UnityEngine;
using static ChairliftCo.Runtime.Construction.BuildingKit;
using static ChairliftCo.Runtime.Construction.BuildingProps;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// The parking lot at the foot of the mountain (D75, owner A12: "a very large one"), 80 × 180 m with 400 places. A paved
    /// way for guests runs down its middle to a timber gate, so they walk to the lodge without crossing the lanes where cars
    /// park; two driving lanes on either side of it (sections A to D), an aisle at both ends, coaches at the kerb in front of
    /// the gate, and a booth with barriers at the far end where cars come in.
    /// Model space as in <see cref="FacilityMeshes"/>: +Z out through the gate.
    /// </summary>
    static class ParkingLotMesh
    {
        const float HalfDeep = 90f;
        const float StallWide = 2.7f, StallDeep = 5.0f, LaneWide = 6.4f, WayHalf = 2.4f;
        const int PlacesPerRow = 54;
        const float RowFront = 68.5f, RowBack = RowFront - PlacesPerRow * StallWide; // −77.3 m
        const float BackAisle = -84.7f, FrontAisle = 77.4f, Kerb = 82.0f, FrontEdge = 89.5f, BackEdge = -88.6f, SideEdge = 38.6f;
        const float EntranceHalf = 5.6f, GateZ = 88.1f, SquareHalf = 33f;

        // Middles of the driving lanes, and of the snow strips between the rows of two neighboring lanes.
        static readonly float[] Lanes = { -28.9f, -11.1f, 11.1f, 28.9f };
        static readonly float[] Strips = { -20.0f, 20.0f };

        /// <summary>Places given up for trees, counted from the front: both ends of a row and two in between.</summary>
        static readonly int[] TreePlaces = { 0, 18, 35, PlacesPerRow - 1 };

        static readonly string[] Names = { "A", "B", "C", "D" };
        static readonly Color[] Colors =
        {
            new Color(0.62f, 0.050f, 0.035f, 0.85f), new Color(0.86f, 0.42f, 0.030f, 0.70f), new Color(0.030f, 0.330f, 0.130f, 0.85f), new Color(0.025f, 0.170f, 0.480f, 0.85f),
        };

        static readonly Color Dry = new Color(0.118f, 0.128f, 0.152f), Wet = new Color(0.062f, 0.070f, 0.092f), Slush = new Color(0.40f, 0.45f, 0.54f);
        static readonly Color Line = new Color(0.76f, 0.77f, 0.78f, 0.9f), Slab = new Color(0.300f, 0.290f, 0.285f);
        static readonly Color GateRed = new Color(0.52f, 0.055f, 0.030f, 0.85f);

        static float PlaceZ(int place) => RowFront - (place + 0.5f) * StallWide;

        /// <summary>The marked places, lane by lane: every one a car can stand in.</summary>
        public static List<FacilityMeshes.Stall> Stalls()
        {
            var stalls = new List<FacilityMeshes.Stall>();
            for (int lane = 0; lane < Lanes.Length; lane++)
            foreach (float row in new[] { -1f, 1f })
                for (int i = 0; i < PlacesPerRow; i++)
                {
                    if (Array.IndexOf(TreePlaces, i) >= 0) continue;
                    bool backedIn = Hash(i, lane * 2 + (row > 0f ? 1 : 0), 400) < 0.18f;
                    stalls.Add(new FacilityMeshes.Stall(Lanes[lane] + row * (LaneWide + StallDeep) / 2f, PlaceZ(i), row > 0f ^ backedIn ? 90f : 270f));
                }

            return stalls;
        }

        public static void Draw(PropMeshBuilder m, PropMeshBuilder d)
        {
            Ground(m);
            Paint(m);
            Snowbanks(m, d);
            Islands(m, d);
            Way(m, d);
            Gate(m, d);
            CoachStop(m, d);
            CarEntrance(m, d);
            Front(d);
            In(m, new Vector3(30.6f, 0.09f, -81.4f), 128f, () => PlowTruck(m));
        }

        // ---- Asphalt ----

        /// <summary>How much snow lies at a point: below 0 swept, then slush, from <see cref="Deep"/> snow.</summary>
        static float SnowAt(float x, float z)
        {
            float n = 1.05f * Wave(x * 0.17f, z * 0.24f, 401) + 0.55f * Wave(x * 0.55f, z * 0.70f, 402) + 0.16f * Wave(x * 1.6f, z * 1.6f, 403) - 0.62f;
            float Swept(float distance, float half) => 1.7f * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(half - 0.7f, half + 0.9f, Mathf.Abs(distance)));
            float swept = Mathf.Max(Swept(z - (BackAisle + RowBack) / 2f, 3.5f), Swept(z - (RowFront + FrontAisle) / 2f, 4.3f));
            if (z > RowBack - 1f) foreach (float lane in Lanes) swept = Mathf.Max(swept, Swept(x - lane, 3.0f));
            swept = Mathf.Max(swept, z > FrontAisle - 1f ? Swept(x, SquareHalf - 1f) : Swept(x, z < RowBack ? EntranceHalf : WayHalf));
            float edge = Mathf.Min(SideEdge - Mathf.Abs(x), z < RowBack && Mathf.Abs(x) < EntranceHalf + 0.6f ? 9f : z - BackEdge);
            float strip = Mathf.Min(Mathf.Abs(x - Strips[0]), Mathf.Abs(x - Strips[1]));
            float drift = 1.9f * Mathf.Clamp01(1f - edge / 3.0f) + (z > RowBack && z < RowFront ? 1.1f * Mathf.Clamp01(1f - strip / 2.0f) : 0f);
            return n - swept + (swept > 1.6f ? 0f : drift);
        }

        const float Deep = 0.17f;

        static void Ground(PropMeshBuilder m)
        {
            // In bands, so the wet asphalt of a lane ends in a crisp line where the places begin.
            Band(m, -SideEdge, -EntranceHalf, BackEdge, BackAisle, Dry);
            Band(m, -EntranceHalf, EntranceHalf, -HalfDeep, BackAisle, Wet);
            Band(m, EntranceHalf, SideEdge, BackEdge, BackAisle, Dry);
            Band(m, -SideEdge, SideEdge, BackAisle, RowBack, Wet);
            float x = -SideEdge;
            foreach (float lane in Lanes)
            {
                Band(m, x, lane - LaneWide / 2f, RowBack, RowFront, Dry);
                Band(m, lane - LaneWide / 2f, lane + LaneWide / 2f, RowBack, RowFront, Wet);
                x = lane + LaneWide / 2f;
            }

            Band(m, x, SideEdge, RowBack, RowFront, Dry);
            Band(m, -SideEdge, SideEdge, RowFront, FrontAisle, Wet);
            Band(m, -SideEdge, SideEdge, FrontAisle, Kerb + 0.1f, Dry);
        }

        /// <summary>A stretch of asphalt with snow lying on it in clear-edged patches, each with a rim of slush.</summary>
        static void Band(PropMeshBuilder m, float x0, float x1, float z0, float z1, Color tone)
        {
            const float cell = 1.35f, height = 0.09f;
            int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / cell)), nz = Mathf.Max(1, Mathf.CeilToInt((z1 - z0) / cell));
            var snow = new float[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
            for (int k = 0; k <= nz; k++)
                snow[i, k] = SnowAt(Mathf.Lerp(x0, x1, (float)i / nx), Mathf.Lerp(z0, z1, (float)k / nz));

            var whole = new List<Vector3>();
            var rest = new List<Vector3>();
            var part = new List<Vector3>();
            for (int i = 0; i < nx; i++)
            for (int k = 0; k < nz; k++)
            {
                // Points carry their snow in y until they are drawn.
                Vector3 At(int a, int b) => new Vector3(Mathf.Lerp(x0, x1, (float)a / nx), snow[a, b], Mathf.Lerp(z0, z1, (float)b / nz));
                Vector3 p = At(i, k), q = At(i + 1, k), r = At(i + 1, k + 1), s = At(i, k + 1);
                float low = Mathf.Min(Mathf.Min(p.y, q.y), Mathf.Min(r.y, s.y)), high = Mathf.Max(Mathf.Max(p.y, q.y), Mathf.Max(r.y, s.y));
                if (high < 0f || low >= Deep)
                {
                    Put(m, height, high < 0f ? tone : Shade(Snow, 0.95f), p, q, r, s);
                    continue;
                }

                foreach (var three in new[] { new[] { p, q, r }, new[] { p, r, s } })
                {
                    whole.Clear();
                    whole.AddRange(three);
                    Cut(whole, 0f, part, rest);
                    if (part.Count > 2) Put(m, height, tone, part.ToArray());
                    whole.Clear();
                    whole.AddRange(rest);
                    Cut(whole, Deep, part, rest);
                    if (part.Count > 2) Put(m, height, Slush, part.ToArray());
                    if (rest.Count > 2) Put(m, height, Shade(Snow, 0.95f), rest.ToArray());
                }
            }
        }

        /// <summary>Cuts a polygon where its y passes a level.</summary>
        static void Cut(List<Vector3> polygon, float level, List<Vector3> below, List<Vector3> above)
        {
            below.Clear();
            above.Clear();
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector3 a = polygon[i], b = polygon[(i + 1) % polygon.Count];
                (a.y < level ? below : above).Add(a);
                if (a.y < level == b.y < level) continue;
                var cut = Vector3.Lerp(a, b, (level - a.y) / (b.y - a.y));
                below.Add(cut);
                above.Add(cut);
            }
        }

        static void Put(PropMeshBuilder m, float height, Color color, params Vector3[] points)
        {
            for (int i = 0; i < points.Length; i++) points[i].y = height;
            m.Face(Vector3.up, color, points);
        }

        static void Stripe(PropMeshBuilder m, float x0, float x1, float z0, float z1, float y, Color color) =>
            m.Face(Vector3.up, color, new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1));

        static void Paint(PropMeshBuilder m)
        {
            // Lines between the places, worn short here and there.
            for (int lane = 0; lane < Lanes.Length; lane++)
            foreach (float row in new[] { -1f, 1f })
                for (int i = 0; i <= PlacesPerRow; i++)
                {
                    float z = RowFront - i * StallWide, near = Lanes[lane] + row * (LaneWide / 2f + 0.05f), far = near + row * (StallDeep - 0.2f - 1.0f * Hash(i, lane * 4 + (int)row, 405));
                    Stripe(m, Mathf.Min(near, far), Mathf.Max(near, far), z - 0.075f, z + 0.075f, 0.115f, Line);
                }

            // Slush the tires left standing between their tracks.
            for (int lane = 0; lane < Lanes.Length; lane++)
            foreach (var (off, wide) in new[] { (-2.9f, 0.34f), (-0.95f, 0.20f), (0.95f, 0.20f), (2.9f, 0.34f) })
                for (float z = RowBack; z < RowFront - 1.9f; z += 1.9f)
                {
                    int k = Mathf.RoundToInt(z * 10f), id = 11 * lane + Mathf.RoundToInt(off * 3f);
                    if (Wave(z * 0.13f, 3.1f * id, 404) < 0.05f) continue;
                    float a = wide * (0.5f + 0.9f * Hash(k, id, 407)), b = wide * (0.5f + 0.9f * Hash(k + 19, id, 407)), x = Lanes[lane] + off;
                    m.Face(Vector3.up, Slush, new Vector3(x - a / 2f, 0.105f, z), new Vector3(x + a / 2f, 0.105f, z), new Vector3(x + b / 2f, 0.105f, z + 1.9f), new Vector3(x - b / 2f, 0.105f, z + 1.9f));
                }

            // Arrows, up one side of a lane and down the other; the section's letter where cars turn in.
            for (int lane = 0; lane < Lanes.Length; lane++)
            {
                foreach (float z in new[] { 40f, 0f, -48f })
                foreach (float way in new[] { -1f, 1f })
                    Arrow(m, new Vector3(Lanes[lane] + way * 1.65f, 0.116f, z + way * 4f), way);
                foreach (float z in new[] { RowFront - 5.4f, RowBack + 5.4f })
                {
                    Stripe(m, Lanes[lane] - 2.5f, Lanes[lane] + 2.5f, z - 2.5f, z + 2.5f, 0.117f, Colors[lane]);
                    Flat(m, Names[lane], new Vector3(Lanes[lane] + 1.75f, 0.12f, z), 3.5f, White);
                }
            }

            // Places kept free next to the gate.
            foreach (float side in new[] { -1f, 1f })
                for (int i = 1; i <= 2; i++)
                {
                    float x = side * (Lanes[2] - (LaneWide + StallDeep) / 2f), z = PlaceZ(i);
                    Stripe(m, x - 2.3f, x + 2.3f, z - 1.15f, z + 1.15f, 0.112f, Colors[3]);
                    Flat(m, "P", new Vector3(x + 0.9f, 0.115f, z), 1.8f, White);
                }
        }

        static void Arrow(PropMeshBuilder m, Vector3 at, float way)
        {
            Vector3 P(float x, float z) => at + new Vector3(z, 0f, way * x);
            m.Face(Vector3.up, Line, P(-1.6f, -0.12f), P(0.3f, -0.12f), P(0.3f, 0.12f), P(-1.6f, 0.12f));
            m.Face(Vector3.up, Line, P(0.3f, -0.45f), P(1.5f, 0f), P(0.3f, 0.45f));
        }

        /// <summary>A word painted on the ground, upright for someone with the gate on their right: from the valley, looking up the mountain.</summary>
        static void Flat(PropMeshBuilder m, string text, Vector3 foot, float height, Color color) =>
            In(m, Matrix4x4.TRS(foot, Quaternion.LookRotation(Vector3.up, Vector3.left), new Vector3(1f, 1f, 0.08f)), () => Text(m, text, Vector3.zero, height, color));

        // ---- Snow ----

        static void Snowbanks(PropMeshBuilder m, PropMeshBuilder d)
        {
            const float side = 38.55f;
            foreach (float s in new[] { -1f, 1f })
            {
                int salt = 411 + 5 * (int)s;
                Bank(m, new Vector3(s * side, 0f, -89f), new Vector3(s * side, 0f, 89f), 2.7f, 1.35f, salt, 2.5f, 1.0f);
                Bank(m, new Vector3(s * (EntranceHalf + 0.7f), 0f, -88.4f), new Vector3(s * 39.4f, 0f, -88.4f), 2.9f, 1.55f, salt + 1, 2.2f, 1.0f);
                Bank(m, new Vector3(s * (SquareHalf + 0.6f), 0f, 86.4f), new Vector3(s * 39.6f, 0f, 86.4f), 6.0f, 1.10f, salt + 2, 2.0f, 0.9f);
                // Firs along the banks, in loose groups.
                for (int i = 0; i < 26; i++)
                {
                    float z = Mathf.Lerp(-84f, 80f, (i + 0.8f * Hash(i, salt, 3)) / 26f);
                    if (Hash(i, salt, 4) < 0.30f) continue;
                    Fir(d, new Vector3(s * (side + 0.25f * Wave(z * 0.4f, salt)), 0.95f, z), 2.7f + 2.6f * Hash(i, salt, 5), false, false, salt + 7 * i);
                }
            }

            // What the plow piled up in the corners.
            Heap(m, new Vector3(35.4f, 0f, -85.4f), 4.6f, 3.7f, 421);
            Heap(m, new Vector3(30.2f, 0f, -87.0f), 2.9f, 2.1f, 422);
            Heap(m, new Vector3(-35.2f, 0f, -85.2f), 4.4f, 3.3f, 423);
            Heap(m, new Vector3(-35.8f, 0f, 80.2f), 3.7f, 2.6f, 424);
            Heap(m, new Vector3(35.9f, 0f, 79.9f), 3.6f, 2.4f, 425);
        }

        static void Islands(PropMeshBuilder m, PropMeshBuilder d)
        {
            foreach (float strip in Strips)
                for (int k = 0; k + 1 < TreePlaces.Length; k++)
                    Bank(m, new Vector3(strip, 0f, PlaceZ(TreePlaces[k])), new Vector3(strip, 0f, PlaceZ(TreePlaces[k + 1])), 1.75f, 0.48f, 440 + k + (int)strip, 0.8f, 1.0f);

            foreach (int place in TreePlaces)
            {
                float z = PlaceZ(place);
                bool end = place == 0 || place == PlacesPerRow - 1;
                foreach (float side in new[] { -1f, 1f })
                {
                    int salt = 460 + 3 * place + (int)side;
                    void Island(float from, float to) => Bank(m, new Vector3(side * from, 0f, z), new Vector3(side * to, 0f, z), 2.6f, end ? 0.72f : 0.62f, salt + (int)from, 1.4f, 0.8f);
                    Island(14.6f, 25.4f);
                    Island(3.0f, 7.9f);
                    Island(32.2f, 38.0f);
                    Mast(m, new Vector3(side * 20f, 0.35f, z), 9.5f);
                    Fir(d, new Vector3(side * 16.6f, 0.38f, z), 3.0f + 1.4f * Hash(salt, 1), false, false, salt);
                    Fir(d, new Vector3(side * 23.4f, 0.38f, z), 3.5f + 1.5f * Hash(salt, 2), false, false, salt + 1);
                    Fir(d, new Vector3(side * 5.3f, 0.38f, z), 3.2f + 1.0f * Hash(salt, 3), place == 0, false, salt + 2);
                    Fir(d, new Vector3(side * 34.8f, 0.38f, z), 3.8f + 1.6f * Hash(salt, 4), false, false, salt + 3);
                }

                // The section's board on the island next to each lane.
                for (int lane = 0; lane < Lanes.Length; lane++)
                    Board(m, new Vector3(Lanes[lane] + (Lanes[lane] > 0f ? -1f : 1f) * (LaneWide / 2f + 0.75f), 0.3f, z), lane);
            }
        }

        /// <summary>A post with a section's letter, to be read from both ends of its lane.</summary>
        static void Board(PropMeshBuilder m, Vector3 at, int section) => In(m, at, 0f, () =>
        {
            m.Tube(new Vector3(0f, -0.4f, 0f), new Vector3(0f, 4.2f, 0f), 0.085f, 0.075f, 8, Iron);
            foreach (float yaw in new[] { 0f, 180f })
                In(m, new Vector3(0f, 3.45f, 0f), yaw, () =>
                {
                    m.Box(new Vector3(0f, 0f, 0.05f), new Vector3(1.50f, 1.50f, 0.10f), White, 0.05f);
                    m.Box(new Vector3(0f, 0f, 0.09f), new Vector3(1.32f, 1.32f, 0.08f), Colors[section], 0.04f);
                    Text(m, Names[section], new Vector3(0f, -0.46f, 0.14f), 0.92f, White);
                });
            m.Pillow(new Vector3(0f, 4.19f, 0f), 1.46f, 0.26f, 0.17f, Snow);
        });

        /// <summary>A light mast with four heads and snow on them.</summary>
        static void Mast(PropMeshBuilder m, Vector3 foot, float height)
        {
            m.Turned(foot, new[] { new Vector2(0.46f, -0.5f), new Vector2(0.46f, 0.55f), new Vector2(0.38f, 0.64f), new Vector2(0f, 0.64f) }, 12, Shade(Stone, 1.5f));
            m.Tube(foot + Vector3.up * 0.5f, foot + Vector3.up * height, 0.13f, 0.08f, 8, Iron);
            m.Pillow(foot + new Vector3(0f, height - 0.02f, 0f), 0.42f, 0.42f, 0.14f, Snow);
            for (int i = 0; i < 4; i++)
                In(m, foot + Vector3.up * (height - 0.25f), 45f + 90f * i, () =>
                {
                    Beam(m, Vector3.zero, new Vector3(0f, 0.22f, 1.35f), 0.08f, 0.08f, Iron, 0f);
                    m.Box(new Vector3(0f, 0.20f, 1.75f), new Vector3(0.42f, 0.15f, 0.92f), Iron, 0.04f);
                    m.Box(new Vector3(0f, 0.11f, 1.75f), new Vector3(0.32f, 0.06f, 0.76f), Lamplight);
                    m.Pillow(new Vector3(0f, 0.26f, 1.75f), 0.44f, 0.94f, 0.13f, Snow);
                });
        }

        // ---- The way out on foot ----

        static void Way(PropMeshBuilder m, PropMeshBuilder d)
        {
            // Stone slabs between the lanes and all over the square in front of the gate.
            void Slabs(float x0, float x1, float z0, float z1, float size)
            {
                int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / size)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / size));
                for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                {
                    float a = Mathf.Lerp(x0, x1, (float)i / nx), b = Mathf.Lerp(x0, x1, (i + 1f) / nx), c = Mathf.Lerp(z0, z1, (float)k / nz), e = Mathf.Lerp(z0, z1, (k + 1f) / nz);
                    float tone = 0.86f + 0.34f * Hash(i + (int)(z0 * 7f), k, 511);
                    Stripe(m, a + 0.03f, b - 0.03f, c + 0.03f, e - 0.03f, 0.150f, Color.Lerp(Shade(Slab, tone), Snow, 0.45f * Mathf.Clamp01(Wave(a * 0.5f, c * 0.5f, 512) - 0.15f)));
                }

                m.Box(new Vector3((x0 + x1) / 2f, 0.06f, (z0 + z1) / 2f), new Vector3(x1 - x0 + 0.16f, 0.16f, z1 - z0 + 0.16f), Shade(Slab, 0.62f), 0.03f);
            }

            Slabs(-WayHalf, WayHalf, RowBack, RowFront, 1.25f);
            Slabs(-SquareHalf, SquareHalf, Kerb, FrontEdge, 1.6f);
            for (float z = RowFront + 0.5f; z < Kerb - 0.3f; z += 0.72f) Stripe(m, -WayHalf + 0.1f, WayHalf - 0.1f, z, z + 0.42f, 0.118f, Line);

            // Lanterns down both sides with lights strung from one side to the other.
            const float apart = 12.15f, tall = 3.4f;
            Vector3? last = null;
            for (int i = 0; i < 12; i++)
            {
                float z = RowFront - 5.4f - i * apart, s = i % 2 == 0 ? 1f : -1f;
                foreach (float side in new[] { -1f, 1f }) Lantern(d, new Vector3(side * 2.62f, 0.1f, z), tall);
                var top = new Vector3(s * 2.62f, tall + 0.1f, z);
                if (last.HasValue) Lights(d, last.Value, top, 0.7f);
                last = top;
            }
        }

        static void Gate(PropMeshBuilder m, PropMeshBuilder d)
        {
            const float z = GateZ, half = 6.7f;
            foreach (float x in new[] { -half, half })
            {
                m.Box(new Vector3(x, 0.55f, z), new Vector3(1.15f, 1.5f, 1.15f), Shade(Stone, 1.35f), 0.08f);
                m.Pillow(new Vector3(x, 1.27f, z), 1.17f, 1.17f, 0.15f, Snow);
                foreach (float off in new[] { -0.24f, 0.24f }) m.Box(new Vector3(x, 3.2f, z + off), new Vector3(0.38f, 4.0f, 0.36f), Wood, 0.04f);
                float inward = -Mathf.Sign(x);
                Beam(m, new Vector3(x + inward * 0.1f, 3.5f, z), new Vector3(x + inward * 1.7f, 5.0f, z), 0.24f, 0.26f, Wood);
            }

            foreach (float off in new[] { -0.30f, 0.30f }) Beam(m, new Vector3(-half - 0.9f, 5.15f, z + off), new Vector3(half + 0.9f, 5.15f, z + off), 0.26f, 0.44f, Wood);
            // King posts and struts up to the little roof.
            foreach (float x in new[] { -half, -half / 2f, 0f, half / 2f, half }) m.Box(new Vector3(x, 5.75f, z), new Vector3(0.26f, 1.0f, 0.26f), Wood, 0.03f);
            for (int i = 0; i < 4; i++)
            {
                float a = -half + i * half / 2f, b = a + half / 2f;
                bool up = i % 2 == 0;
                Beam(m, new Vector3(a, up ? 5.4f : 6.15f, z), new Vector3(b, up ? 6.15f : 5.4f, z), 0.16f, 0.18f, WoodDark);
            }

            In(m, new Vector3(0f, 0f, z), 0f, () => In(d, new Vector3(0f, 0f, z), 0f, () => new Roof
            {
                Salt = 521, Length = 2f * half + 2.3f, Front = 1.15f, Back = 1.15f, Ridge = 6.95f, Fall = 0.62f, Cover = Facing.Shingles(WoodDark), FrontBare = 0.25f, BackBare = 0.25f, SnowThick = 0.40f, Thick = 0.14f,
            }.Draw(m, d)));

            foreach (float yaw in new[] { 0f, 180f })
                In(m, new Vector3(0f, 4.78f, z), yaw, () => Sign(m, "PARKING", new Vector3(0f, 0f, 0.52f), 0.98f, GateRed, White));
            foreach (float x in new[] { -half + 0.75f, half - 0.75f })
            foreach (float off in new[] { -0.45f, 0.45f }) Lamp(d, new Vector3(x, 3.9f, z + off), 0.36f);
            foreach (float side in new[] { -1f, 1f })
            {
                Banner(d, new Vector3(side * 9.6f, 0.1f, 88.6f), 6.4f, GateRed, White, 531 + (int)side);
                Banner(d, new Vector3(side * 31.6f, 0.1f, 88.4f), 6.4f, Colors[3], White, 534 + (int)side);
                Fir(d, new Vector3(side * 8.5f, 0.1f, 86.8f), 2.3f, true, true, 541 + (int)side);
            }

            MapBoard(m, new Vector3(-6.6f, 0.12f, 85.6f), 205f);
            PayMachine(m, new Vector3(6.2f, 0.12f, 85.8f), 180f);
            PayMachine(m, new Vector3(7.3f, 0.12f, 85.8f), 180f);
        }

        /// <summary>A map of the mountain under a small roof.</summary>
        static void MapBoard(PropMeshBuilder m, Vector3 at, float yaw) => In(m, at, yaw, () =>
        {
            foreach (float x in new[] { -1.35f, 1.35f }) Beam(m, new Vector3(x, -0.3f, 0f), new Vector3(x, 2.65f, 0f), 0.16f, 0.16f, Wood);
            m.Box(new Vector3(0f, 1.62f, 0f), new Vector3(2.6f, 1.60f, 0.10f), WoodDark, 0.02f);
            m.Box(new Vector3(0f, 1.62f, 0.05f), new Vector3(2.44f, 1.44f, 0.06f), new Color(0.22f, 0.42f, 0.66f), 0.01f);
            void Peak(float x, float high, float half, Color color, float z) =>
                m.Face(Vector3.forward, color, new Vector3(x - half, 0.94f, z), new Vector3(x + half, 0.94f, z), new Vector3(x, 0.94f + high, z));
            Peak(0.62f, 0.92f, 0.56f, Shade(Snow, 0.72f), 0.084f);
            Peak(-0.55f, 0.98f, 0.62f, Shade(Snow, 0.80f), 0.086f);
            Peak(0.05f, 1.26f, 0.80f, Snow, 0.088f);
            foreach (var (x, lean, color) in new[] { (-0.28f, -0.22f, Colors[2]), (0.02f, 0.10f, Colors[3]), (0.30f, 0.16f, Colors[0]) })
                m.Box(new Vector3(x, 1.38f, 0.093f), new Vector3(0.05f, 0.78f, 0.012f), color, 0f, Quaternion.Euler(0f, 0f, 60f * lean));
            m.Box(new Vector3(0f, 2.62f, 0.05f), new Vector3(3.2f, 0.10f, 0.72f), Wood, 0.02f);
            m.Pillow(new Vector3(0f, 2.66f, 0.05f), 3.2f, 0.74f, 0.26f, Snow);
        });

        static void PayMachine(PropMeshBuilder m, Vector3 at, float yaw) => In(m, at, yaw, () =>
        {
            m.Box(new Vector3(0f, 0.80f, 0f), new Vector3(0.62f, 1.70f, 0.46f), Colors[3], 0.06f);
            m.Box(new Vector3(0f, 1.24f, 0.22f), new Vector3(0.42f, 0.30f, 0.06f), new Color(0.75f, 0.86f, 0.92f, 0.3f), 0.02f);
            m.Box(new Vector3(0f, 0.86f, 0.22f), new Vector3(0.42f, 0.24f, 0.05f), Iron, 0.02f);
            m.Pillow(new Vector3(0f, 1.63f, 0f), 0.66f, 0.50f, 0.14f, Snow);
        });

        static void CoachStop(PropMeshBuilder m, PropMeshBuilder d)
        {
            // Bays along the kerb of the square, a coach in three of them; doors open on the kerb side.
            foreach (var (x, paint, stripe) in new[] { (-12.0f, new Color(0.80f, 0.81f, 0.80f), Colors[0]), (-25.4f, Colors[1], White), (12.8f, Colors[3], White) })
                In(m, new Vector3(x, 0.09f, 80.2f), 270f, () => Coach(m, paint, stripe));
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float x in new[] { 5.4f, 18.7f, 32.0f }) Stripe(m, side * x - 0.09f, side * x + 0.09f, FrontAisle + 0.3f, Kerb - 0.3f, 0.115f, Line);
                Shelter(m, new Vector3(side * 18.7f, 0.14f, 86.6f), 180f);
                Lantern(d, new Vector3(side * 13.2f, 0.12f, 82.7f), 3.3f);
                Lantern(d, new Vector3(side * 24.4f, 0.12f, 82.7f), 3.3f);
                SkiRack(d, new Vector3(side * 26.6f, 0.14f, 87.2f), 180f, 3.0f, 0.75f, 551 + (int)side);
            }
        }

        /// <summary>A timber shelter to wait in, open toward +Z.</summary>
        static void Shelter(PropMeshBuilder m, Vector3 at, float yaw) => In(m, at, yaw, () =>
        {
            const float half = 2.6f;
            foreach (float x in new[] { -half, half })
            foreach (float z in new[] { -0.85f, 0.85f })
                Beam(m, new Vector3(x, -0.2f, z), new Vector3(x, 2.5f, z), 0.17f, 0.17f, Wood);
            m.Box(new Vector3(0f, 0.55f, -0.85f), new Vector3(2f * half, 0.95f, 0.10f), WoodPale, 0.015f);
            Pane(m, new Rect(-half + 0.1f, 1.05f, 2f * half - 0.2f, 1.25f), -0.84f, 0.15f);
            m.Box(new Vector3(0f, 0.50f, -0.50f), new Vector3(2f * half - 0.5f, 0.08f, 0.46f), Wood, 0.02f);
            foreach (float x in new[] { -1.8f, 0f, 1.8f }) m.Box(new Vector3(x, 0.24f, -0.50f), new Vector3(0.10f, 0.48f, 0.36f), WoodDark);
            m.Box(new Vector3(0f, 2.58f, 0.05f), new Vector3(2f * half + 0.8f, 0.16f, 2.6f), Wood, 0.03f);
            m.Pillow(new Vector3(0f, 2.65f, 0.05f), 2f * half + 0.8f, 2.6f, 0.42f, Snow);
        });

        // ---- Where cars come in ----

        static void CarEntrance(PropMeshBuilder m, PropMeshBuilder d)
        {
            In(m, new Vector3(0f, 0.09f, -87.2f), 180f, () =>
            {
                // The booth between the way in and the way out.
                m.Box(new Vector3(0f, 0.08f, 0f), new Vector3(2.4f, 0.24f, 4.0f), Shade(Slab, 0.9f), 0.05f);
                m.Box(new Vector3(0f, 0.72f, 0f), new Vector3(1.70f, 1.10f, 2.0f), GateRed, 0.03f);
                m.Box(new Vector3(0f, 1.70f, 0f), new Vector3(1.56f, 0.95f, 1.86f), new Color(1.0f, 0.66f, 0.30f, 0.25f), 0.02f);
                foreach (float x in new[] { -0.80f, 0.80f })
                foreach (float z in new[] { -0.95f, 0.95f }) m.Box(new Vector3(x, 1.70f, z), new Vector3(0.12f, 1.0f, 0.12f), White, 0.02f);
                m.Box(new Vector3(0f, 1.27f, 0f), new Vector3(1.80f, 0.10f, 2.1f), White, 0.02f);
                m.Box(new Vector3(0f, 2.26f, 0f), new Vector3(2.5f, 0.18f, 2.9f), Wood, 0.04f);
                m.Pillow(new Vector3(0f, 2.33f, 0f), 2.5f, 2.9f, 0.46f, Snow);
                Barrier(m, new Vector3(1.55f, 0f, 1.2f), 1f, 4f);
                Barrier(m, new Vector3(-1.55f, 0f, 1.2f), -1f, 62f);
            });

            // A tall P for those who come up the valley.
            In(m, new Vector3(8.8f, 0f, -88.2f), 180f, () =>
            {
                m.Box(new Vector3(0f, 0.55f, 0f), new Vector3(2.0f, 1.6f, 0.9f), Shade(Stone, 1.35f), 0.08f);
                foreach (float x in new[] { -0.75f, 0.75f }) m.Box(new Vector3(x, 3.4f, 0f), new Vector3(0.26f, 4.4f, 0.26f), Wood, 0.03f);
                foreach (float yaw in new[] { 0f, 180f })
                    In(m, new Vector3(0f, 4.4f, 0f), yaw, () =>
                    {
                        m.Box(new Vector3(0f, 0f, 0.10f), new Vector3(2.5f, 2.5f, 0.14f), White, 0.07f);
                        m.Box(new Vector3(0f, 0f, 0.16f), new Vector3(2.26f, 2.26f, 0.10f), Colors[3], 0.05f);
                        Text(m, "P", new Vector3(0f, -0.80f, 0.22f), 1.6f, White);
                    });
                m.Pillow(new Vector3(0f, 5.63f, 0f), 2.6f, 0.55f, 0.30f, Snow);
                m.Pillow(new Vector3(0f, 1.32f, 0f), 2.0f, 0.95f, 0.18f, Snow);
            });
            foreach (var (x, high) in new[] { (-8.6f, 4.2f), (-12.0f, 3.2f), (12.6f, 3.6f), (-22.0f, 4.0f), (22.4f, 4.4f) })
                Fir(d, new Vector3(x, 0.95f, -88.4f), high, false, false, 560 + (int)x);
        }

        /// <summary>A striped arm on its post, reaching <paramref name="side"/>·X, raised by some degrees.</summary>
        static void Barrier(PropMeshBuilder m, Vector3 at, float side, float raised)
        {
            m.Box(at + Vector3.up * 0.55f, new Vector3(0.36f, 1.10f, 0.42f), Colors[1], 0.05f);
            m.Pillow(at + Vector3.up * 1.08f, 0.38f, 0.44f, 0.10f, Snow);
            In(m, Matrix4x4.TRS(at + new Vector3(0f, 0.95f, 0.26f), Quaternion.Euler(0f, 0f, side * raised), Vector3.one), () =>
            {
                const int pieces = 7;
                for (int i = 0; i < pieces; i++) m.Box(new Vector3(side * (0.55f * i + 0.2f), 0f, 0f), new Vector3(0.55f, 0.13f, 0.06f), i % 2 == 0 ? White : Colors[0]);
            });
        }

        // ---- Along the front ----

        /// <summary>A rail fence from the gate to the corners.</summary>
        static void Front(PropMeshBuilder d)
        {
            const int bays = 7;
            foreach (float side in new[] { -1f, 1f })
                for (int i = 0; i <= bays; i++)
                {
                    float x = side * Mathf.Lerp(11.0f, 39.0f, (float)i / bays);
                    d.Box(new Vector3(x, 0.70f, 89.3f), new Vector3(0.17f, 1.5f, 0.17f), Wood, 0.03f);
                    d.Pillow(new Vector3(x, 1.44f, 89.3f), 0.24f, 0.24f, 0.10f, Snow);
                    if (i == bays) continue;
                    float next = side * Mathf.Lerp(11.0f, 39.0f, (i + 1f) / bays);
                    foreach (float y in new[] { 0.68f, 1.17f }) Beam(d, new Vector3(x, y, 89.3f), new Vector3(next, y, 89.3f), 0.07f, 0.12f, WoodPale, 0.015f);
                }
        }
    }
}
