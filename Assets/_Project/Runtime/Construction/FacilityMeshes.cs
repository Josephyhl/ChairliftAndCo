using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using UnityEngine;
using static ChairliftCo.Runtime.Construction.BuildingKit;
using static ChairliftCo.Runtime.Construction.BuildingProps;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// The five facilities of Step 7.1 as buildings (D75, owner A12), each with a shape and color of its own so it is known
    /// at a glance: the lodge, a timber hall with a glazed gable between two wings; the ticket office, a yellow kiosk under a
    /// steep roof; the rental shop, a violet barn with skis in its windows; the restaurant, a chalet with a balcony; and the
    /// plowed parking lot. A building keeps inside its footprint and has its way in where the footprint has its entrance.
    /// Model space: the middle of the footprint on the ground, +Z out through the entrance, +X to the right of someone coming out.
    /// </summary>
    public static class FacilityMeshes
    {
        // Each facility's own color, linear.
        static readonly Color LodgeRed = new Color(0.52f, 0.075f, 0.030f, 0.85f);
        static readonly Color TicketYellow = new Color(0.86f, 0.44f, 0.045f, 0.68f);
        static readonly Color RentalViolet = new Color(0.150f, 0.095f, 0.330f, 0.85f);
        static readonly Color RestaurantRose = new Color(0.52f, 0.035f, 0.090f, 0.85f);

        /// <summary>
        /// A building in parts: what shows from afar, small things that are left out there, and what stands on the snow
        /// around it (snowbanks, ski racks, flags, trees in tubs), which follows the ground.
        /// </summary>
        public readonly struct Parts
        {
            public Parts(Mesh solid, Mesh detail, Mesh yard, Vector2[] yardFeet, Vector3? smoke)
            {
                Solid = solid;
                Detail = detail;
                Yard = yard;
                YardFeet = yardFeet;
                Smoke = smoke;
            }

            public Mesh Solid { get; }
            public Mesh Detail { get; }

            /// <summary>What stands around the building; null for the parking lot, which lies on the ground as a whole.</summary>
            public Mesh Yard { get; }

            /// <summary>For every point of <see cref="Yard"/>, the place on the ground (X, Z) that carries it.</summary>
            public Vector2[] YardFeet { get; }

            /// <summary>Where smoke rises from a chimney; null for buildings without a fire.</summary>
            public Vector3? Smoke { get; }
        }

        /// <summary>Builds a facility's meshes. The caller owns them.</summary>
        public static Parts Create(FacilityKind kind)
        {
            PropMeshBuilder solid = new PropMeshBuilder(), detail = new PropMeshBuilder(), yard = new PropMeshBuilder();
            Vector3? smoke = null;
            switch (kind)
            {
                case FacilityKind.Lodge: smoke = Lodge(solid, detail, yard); break;
                case FacilityKind.TicketOffice: TicketOffice(solid, detail, yard); break;
                case FacilityKind.RentalShop: RentalShop(solid, detail, yard); break;
                case FacilityKind.Restaurant: smoke = Restaurant(solid, detail, yard); break;
                default: ParkingLotMesh.Draw(solid, detail); break;
            }

            string name = FacilityCatalog.Get(kind).Name;
            bool stands = yard.TriangleCount > 0;
            return new Parts(solid.ToMesh(name), detail.ToMesh(name + " details"), stands ? yard.ToMesh(name + " surroundings") : null, stands ? yard.Feet() : null, smoke);
        }

        /// <summary>A parked car's mesh; see <see cref="BuildingProps.Car"/>. The caller owns it.</summary>
        public static Mesh CreateCar(int kind)
        {
            var m = new PropMeshBuilder();
            Car(m, kind);
            return m.ToMesh("Car " + kind);
        }

        /// <summary>A puff of smoke, about one meter across. The caller owns it.</summary>
        public static Mesh CreatePuff()
        {
            var m = new PropMeshBuilder();
            const int rings = 8, sides = 12;
            var grid = new Vector3[rings + 1, sides + 1];
            for (int r = 0; r <= rings; r++)
            for (int s = 0; s <= sides; s++)
            {
                float down = Mathf.PI * r / rings, round = 2f * Mathf.PI * (s % sides) / sides;
                var p = new Vector3(Mathf.Sin(down) * Mathf.Cos(round), Mathf.Cos(down), Mathf.Sin(down) * Mathf.Sin(round));
                grid[r, s] = p * (0.5f * (1f + 0.20f * Wave(3f + 1.7f * p.x + p.y, 3f + 1.7f * p.z - p.y, 9)));
            }

            // Drawn as two halves, each seen from outside.
            for (int half = 0; half < 2; half++)
            {
                var part = new Vector3[rings / 2 + 1, sides + 1];
                for (int r = 0; r <= rings / 2; r++)
                for (int s = 0; s <= sides; s++)
                    part[r, s] = grid[r + half * rings / 2, s];
                m.Sheet(part, (_, __) => new Color(0.74f, 0.78f, 0.86f, 0.70f), half == 0 ? Vector3.up : Vector3.down);
            }

            return m.ToMesh("Smoke puff");
        }

        /// <summary>Draws something that stands on the snow at <paramref name="foot"/> and keeps its shape wherever the ground is.</summary>
        static void Standing(PropMeshBuilder yard, Vector3 foot, System.Action draw)
        {
            yard.Foot = new Vector2(foot.x, foot.z);
            draw();
            yard.Foot = null;
        }

        // ---- Lodge, 32 × 20 m ----

        static Vector3 Lodge(PropMeshBuilder m, PropMeshBuilder d, PropMeshBuilder y)
        {
            const float floor = 0.45f;
            const float hall = 6.4f, hallFront = 6.4f, hallBack = -9.2f, hallEave = 6.2f, hallFall = 0.95f;
            const float wing = 14.7f, wingFront = 4.0f, wingBack = -8.2f, wingEave = 4.7f, wingFall = 0.72f;
            float hallRidge = hallEave + hall * hallFall, wingMiddle = (wingFront + wingBack) / 2f, wingHalf = (wingFront - wingBack) / 2f;
            float wingRidge = wingEave + wingHalf * wingFall;
            var stone = Facing.FieldStone(Stone);
            var siding = Facing.Logs(Wood);

            Foundation(m, -wing, wing, wingBack, wingFront);
            Foundation(m, -hall, hall, hallBack, hallFront);
            Foundation(m, -wing - 1.57f, -wing, wingMiddle - 0.575f, wingMiddle + 0.575f, front: true); // under the big chimney

            // The two wings under one long roof.
            foreach (float side in new[] { -1f, 1f })
            {
                float middle = side * (hall + wing) / 2f, half = (wing - hall) / 2f;
                In(m, new Vector3(middle, 0f, wingFront), 0f, () =>
                {
                    var w = Wall.Level(m, side > 0f ? 11 : 12, half, 0f, wingEave + 0.5f);
                    w.Window(-2.55f, 1.62f, 1.75f, 2.05f, 2, 2, WoodPale);
                    w.Window(2.55f, 1.62f, 1.75f, 2.05f, 2, 2, WoodPale);
                    w.Door(0f, floor, 2.2f, 2.65f, 2, LodgeRed, WoodPale);
                    w.Back(WoodDark).Rows(stone, 0f, 1.45f, 0f).Rows(siding, 1.45f, wingEave + 0.5f);
                    m.Box(new Vector3(0f, 1.45f, 0.10f), new Vector3(2f * half, 0.12f, 0.26f), Shade(Stone, 1.35f), 0.03f);
                });
                In(m, new Vector3(middle, 0f, wingBack), 180f, () =>
                {
                    var w = Wall.Level(m, side > 0f ? 13 : 14, half, 0f, wingEave + 0.5f);
                    foreach (float x in new[] { -2.4f, 0.2f, 2.6f }) w.Window(x, 1.9f, 1.25f, 1.35f, 2, 1, WoodPale, null, 0.6f);
                    w.Back(WoodDark).Rows(stone, 0f, 1.45f, 0f).Rows(siding, 1.45f, wingEave + 0.5f);
                });
                In(m, new Vector3(side * wing, 0f, wingMiddle), side * 90f, () =>
                {
                    var w = Wall.Gable(m, side > 0f ? 15 : 16, wingHalf, 0f, wingEave, wingRidge);
                    if (side > 0f)
                    {
                        foreach (float x in new[] { -3.6f, 0f, 3.6f }) w.Window(x, 1.75f, 1.6f, 1.75f, 2, 2, WoodPale);
                        w.Window(-0.95f, 5.35f, 1.35f, 1.6f, 1, 2, WoodPale);
                        w.Window(0.95f, 5.35f, 1.35f, 1.6f, 1, 2, WoodPale);
                    }
                    else
                        foreach (float x in new[] { -3.8f, 3.8f }) w.Window(x, 1.75f, 1.6f, 1.75f, 2, 2, WoodPale);

                    w.Back(WoodDark).Rows(stone, 0f, 1.45f, 0f).Rows(siding, 1.45f, wingEave).Uprights(Shade(Wood, 0.80f), wingEave);
                    m.Box(new Vector3(0f, wingEave, 0.12f), new Vector3(2f * wingHalf, 0.24f, 0.24f), WoodDark, 0.03f);
                });
                foreach (float z in new[] { wingFront, wingBack })
                    m.Box(new Vector3(side * wing, wingEave / 2f + 0.7f, z), new Vector3(0.42f, wingEave - 1.2f, 0.42f), WoodDark, 0.04f);
            }

            In(m, new Vector3(0f, 0f, wingMiddle), 0f, () => In(d, new Vector3(0f, 0f, wingMiddle), 0f, () => new Roof
            {
                Salt = 21, Length = 2f * wing + 1.7f, Front = wingHalf + 1.25f, Back = wingHalf + 1.0f, Ridge = wingRidge + 0.22f, Fall = wingFall,
                Cover = Facing.Shingles(new Color(0.115f, 0.070f, 0.055f)), FrontBare = 1.15f, BackBare = 0.8f,
            }.Draw(m, d)));

            // Dormers looking out over the terrace.
            foreach (float x in new[] { -11.6f, 11.6f })
                Dormer(m, d, new Vector3(x, 0f, wingFront - 1.35f), 1.35f, wingRidge + 0.22f - wingFall * (wingHalf - 1.35f), 31 + (int)x);

            // The hall: stone corners, and the whole gable in glass behind timber.
            In(m, new Vector3(0f, 0f, hallFront), 0f, () => HallGable(m, hall, floor, hallEave, hallRidge, hallFall));
            In(m, new Vector3(0f, 0f, hallBack), 180f, () =>
            {
                var w = Wall.Gable(m, 41, hall, 0f, hallEave, hallRidge);
                w.Door(-3.6f, 0.15f, 1.3f, 2.2f, 1, LodgeRed, WoodPale, false);
                foreach (float x in new[] { -0.8f, 1.5f, 3.8f }) w.Window(x, 1.9f, 1.3f, 1.35f, 2, 1, WoodPale, null, 0.6f);
                foreach (float x in new[] { -2.3f, 0f, 2.3f }) w.Window(x, 6.6f, 1.2f, 1.7f, 1, 2, WoodPale);
                w.Back(WoodDark).Rows(stone, 0f, 3.9f, 0f).Uprights(Wood, 3.9f);
                m.Box(new Vector3(0f, 3.95f, 0.12f), new Vector3(2f * hall, 0.26f, 0.26f), WoodDark, 0.03f);
            });
            foreach (float side in new[] { -1f, 1f })
                In(m, new Vector3(side * hall, 0f, (hallFront + hallBack) / 2f), side * 90f, () =>
                {
                    var w = Wall.Level(m, side > 0f ? 43 : 44, (hallFront - hallBack) / 2f, 0f, hallEave + 0.3f);
                    // Only the stretch in front of the wings shows.
                    w.Window(-side * 6.55f, 1.62f, 1.1f, 2.05f, 1, 2, WoodPale);
                    w.Back(WoodDark).Rows(stone, 0f, 1.45f, 0f).Rows(siding, 1.45f, hallEave + 0.3f);
                });
            Turned(m, d, 90f, new Vector3(0f, 0f, (hallFront + 2.0f + hallBack - 0.7f) / 2f), new Roof
            {
                Salt = 23, Length = hallFront + 2.0f - (hallBack - 0.7f), Front = hall + 1.15f, Back = hall + 1.15f, Ridge = hallRidge + 0.24f, Fall = hallFall, Thick = 0.24f,
                Cover = Facing.Shingles(new Color(0.115f, 0.070f, 0.055f)), FrontBare = 1.25f, BackBare = 1.25f, SnowThick = 0.50f,
            });

            // Timber truss under the front of the hall's roof, with the lodge's sign: peaks on a round board.
            float truss = hallFront + 1.55f, foot = hallRidge - 0.10f;
            foreach (float side in new[] { -1f, 1f })
            {
                Beam(m, new Vector3(side * (hall + 0.95f), foot - hallFall * (hall + 0.95f), truss), new Vector3(0f, foot, truss), 0.26f, 0.36f, Wood);
                Beam(m, new Vector3(side * 2.9f, foot - hallFall * 2.9f - 0.1f, truss), new Vector3(0f, foot - 4.0f, truss), 0.18f, 0.22f, Wood);
                Beam(m, new Vector3(side * (hall - 0.2f), foot - hallFall * (hall + 0.2f) - 1.4f, hallFront + 0.1f), new Vector3(side * (hall + 0.3f), foot - hallFall * (hall + 0.4f) - 0.1f, truss), 0.20f, 0.20f, WoodDark);
            }

            Beam(m, new Vector3(-4.15f, foot - 4.0f, truss), new Vector3(4.15f, foot - 4.0f, truss), 0.24f, 0.32f, Wood);
            Beam(m, new Vector3(0f, foot - 4.0f, truss), new Vector3(0f, foot - 0.2f, truss), 0.24f, 0.24f, Wood);
            var badge = new Vector3(0f, foot - 2.15f, truss + 0.16f);
            Disc(m, badge, 0.98f, new Color(0.030f, 0.110f, 0.230f), WoodPale);
            Peaks(m, badge + new Vector3(0f, 0f, 0.07f), 0.80f);

            // Porch over the doors.
            const float porch = 3.55f;
            foreach (float x in new[] { -3.65f, 3.65f }) Post(m, new Vector3(x, floor, hallFront + 2.0f), porch - floor, 0.30f, Wood, true);
            m.Box(new Vector3(0f, porch + 0.05f, hallFront + 1.15f), new Vector3(8.2f, 0.30f, 2.4f), WoodDark, 0.03f);
            m.Box(new Vector3(0f, porch + 0.02f, hallFront + 2.32f), new Vector3(8.4f, 0.46f, 0.16f), Wood, 0.03f);
            m.Pillow(new Vector3(0f, porch + 0.19f, hallFront + 1.2f), 8.3f, 2.4f, 0.40f, Snow);
            Sign(m, "LODGE", new Vector3(0f, porch + 0.10f, hallFront + 2.46f), 0.62f, LodgeRed, new Color(0.88f, 0.80f, 0.62f));
            foreach (float x in new[] { -2.95f, 2.95f }) Lamp(d, new Vector3(x, porch - 0.62f, hallFront + 1.9f), 0.34f);

            // Terrace along the whole front, open to the way in.
            const float edge = 8.95f;
            foreach (float side in new[] { -1f, 1f })
            {
                float inner = side * 4.35f, outer = side * 15.5f;
                Deck(m, Mathf.Min(inner, outer), Mathf.Max(inner, outer), wingFront - 0.1f, edge, floor, WoodPale, side > 0f ? 51 : 52);
                Railing(d, new Vector3(side * 4.55f, floor, edge - 0.10f), new Vector3(outer - side * 0.10f, floor, edge - 0.10f), 1.0f, Wood, Shade(Wood, 1.2f));
                Railing(d, new Vector3(outer - side * 0.10f, floor, edge - 0.10f), new Vector3(outer - side * 0.10f, floor, wingFront + 0.3f), 1.0f, Wood, Shade(Wood, 1.2f));
                int k = side > 0f ? 1 : 2;
                foreach (var (x, z, turn) in new[] { (8.2f, 7.35f, 4f), (11.0f, 7.10f, -5f), (13.8f, 7.40f, 3f) })
                {
                    PicnicTable(d, new Vector3(side * x, floor, z), turn, WoodPale, 60 + k * 10 + (int)x);
                    if (x > 9f || side > 0f) Parasol(d, new Vector3(side * x, floor, z), 1.55f, LodgeRed, Cream, 60 + k * 10 + (int)x);
                }

                // Lights from the porch out to the corner of the terrace.
                var corner = new Vector3(outer - side * 0.15f, floor, edge - 0.12f);
                Post(d, corner, 3.5f, 0.12f, WoodDark);
                Lights(d, new Vector3(side * 4.1f, porch + 0.1f, hallFront + 2.3f), corner + Vector3.up * 3.45f, 0.75f);
                Lights(d, corner + Vector3.up * 3.45f, new Vector3(side * wing, wingEave + 0.1f, wingFront + 0.9f), 0.35f);
                Standing(y, new Vector3(side * 8.0f, 0f, edge + 0.52f), () => SkiRack(y, new Vector3(side * 8.0f, 0f, edge + 0.52f), 0f, 5.2f, 0.72f, 70 + k));
                Standing(y, new Vector3(side * 4.85f, 0f, edge + 0.55f), () => Fir(y, new Vector3(side * 4.85f, 0f, edge + 0.55f), 2.3f, true, true, 80 + k));
                Standing(y, new Vector3(side * 14.4f, 0f, edge + 0.6f), () => Banner(y, new Vector3(side * 14.4f, 0f, edge + 0.6f), 7.2f, LodgeRed, Cream, 3 * k));
            }

            Deck(m, -4.35f, 4.35f, hallFront - 0.1f, edge, floor, WoodPale, 53);
            Steps(m, 0f, 8.0f, edge, floor, Shade(Stone, 1.25f), rise: 0.14f); // no step level with the snow

            // Chimneys: a big one up the end of the left wing, a smaller one over the kitchen.
            var smoke = Chimney(m, new Vector3(-wing - 0.42f, -0.3f, wingMiddle), 2.3f, 1.15f, wingRidge + 2.1f, 91);
            Chimney(m, new Vector3(4.1f, hallEave - 1f, -6.4f), 1.35f, 1.1f, 7.6f, 95);

            Standing(y, new Vector3(9.6f, 0f, wingBack - 0.45f), () => Firewood(y, new Vector3(9.6f, 0f, wingBack - 0.45f), 180f, 3.6f, 1.15f, 97));
            Bank(y, new Vector3(-wing + 0.5f, 0f, wingBack - 0.45f), new Vector3(-hall - 0.3f, 0f, wingBack - 0.45f), 1.9f, 0.85f, 101);
            Bank(y, new Vector3(wing + 0.45f, 0f, wingBack + 0.4f), new Vector3(wing + 0.45f, 0f, wingFront - 1.0f), 1.7f, 0.80f, 102);
            Bank(y, new Vector3(-wing - 0.45f, 0f, wingBack + 0.3f), new Vector3(-wing - 0.45f, 0f, wingMiddle - 1.3f), 1.7f, 0.75f, 103);
            Bank(y, new Vector3(-wing - 0.45f, 0f, wingMiddle + 1.3f), new Vector3(-wing - 0.45f, 0f, wingFront - 0.4f), 1.6f, 0.70f, 104);
            return smoke;
        }

        /// <summary>
        /// Courses of cut stone under a building down into the ground, for sites that are not quite level. The front is left
        /// plain unless asked for: a terrace stands before it.
        /// </summary>
        static void Foundation(PropMeshBuilder m, float x0, float x1, float z0, float z1, float top = 0.05f, bool front = false)
        {
            float x = (x0 + x1) / 2f, z = (z0 + z1) / 2f, wide = (x1 - x0) / 2f, deep = (z1 - z0) / 2f, low = top - FoundationMeters;
            m.Box(new Vector3(x, (top + low) / 2f, z), new Vector3(2f * wide, FoundationMeters, 2f * deep), Mortar);
            foreach (var (at, yaw, half) in new[] { (new Vector3(x, 0f, z0), 180f, wide), (new Vector3(x1, 0f, z), 90f, deep), (new Vector3(x0, 0f, z), 270f, deep), (new Vector3(x, 0f, z1), 0f, wide) })
                if (front || yaw > 0f)
                    In(m, at, yaw, () => Wall.Level(m, 17 + (int)yaw + Mathf.RoundToInt(10f * half), half, low, top).Rows(Facing.Blocks(Shade(Stone, 0.95f)), low, top, 0f));
        }

        /// <summary>A stone platform a small building stands on, its slab at <paramref name="floor"/>.</summary>
        static void Platform(PropMeshBuilder m, float x0, float x1, float z0, float z1, float floor)
        {
            Foundation(m, x0 + 0.06f, x1 - 0.06f, z0 + 0.06f, z1 - 0.06f, floor - 0.10f, true);
            m.Box(new Vector3((x0 + x1) / 2f, floor - 0.08f, (z0 + z1) / 2f), new Vector3(x1 - x0, 0.16f, z1 - z0), Shade(Stone, 1.2f), 0.04f);
        }

        /// <summary>How far buildings reach down below their level.</summary>
        const float FoundationMeters = 4.5f;

        /// <summary>The front of the hall: doors, and above them glass up to the roof between heavy timbers.</summary>
        static void HallGable(PropMeshBuilder m, float hall, float floor, float eave, float ridge, float fall)
        {
            const float glass = 4.9f, sill = 3.95f;
            float Top(float x) => ridge - fall * Mathf.Abs(x) - 0.55f;
            var w = Wall.Gable(m, 45, hall, 0f, eave, ridge);
            w.Door(0f, floor, 3.4f, 2.75f, 4, LodgeRed, WoodPale);
            foreach (float x in new[] { -3.3f, 3.3f }) w.Window(x, floor + 0.55f, 1.7f, 2.2f, 2, 2, WoodPale, null, 0.95f, false);
            w.Rows(Facing.FieldStone(Stone), 0f, sill, 0f).Back(Shade(WoodDark, 0.9f));

            // Stone piers left and right of the glass.
            foreach (float side in new[] { -1f, 1f })
                In(m, new Vector3(side * (glass + hall) / 2f, sill, 0.02f), 0f, () =>
                {
                    float half = (hall - glass) / 2f, inner = Top(glass) - sill + 0.4f, outer = eave - sill;
                    new Wall(m, side > 0f ? 46 : 47, 0f, side > 0f ? new[] { new Vector2(-half, inner), new Vector2(half, outer) } : new[] { new Vector2(-half, outer), new Vector2(half, inner) })
                        .Rows(Facing.FieldStone(Stone), 0f, inner, 0.2f);
                });

            const int bays = 6;
            float bay = 2f * glass / bays;
            for (int i = 0; i < bays; i++)
            {
                float x0 = -glass + i * bay, x1 = x0 + bay;
                float[] levels = { sill, sill + 2.1f, sill + 4.2f, 99f };
                for (int k = 0; k + 1 < levels.Length; k++)
                {
                    float low = levels[k], left = Mathf.Min(levels[k + 1], Top(x0)), right = Mathf.Min(levels[k + 1], Top(x1));
                    if (Mathf.Max(left, right) <= low + 0.05f) continue;
                    GablePane(m, x0, x1, low, Mathf.Max(low, left), Mathf.Max(low, right), 0.09f, sill, ridge, 40 + i * 7 + k);
                }
            }

            for (int i = 0; i <= bays; i++)
            {
                float x = -glass + i * bay, top = Top(x);
                bool main = i % 2 == 0;
                m.Box(new Vector3(x, (sill + top) / 2f, 0.16f), new Vector3(main ? 0.26f : 0.14f, top - sill, main ? 0.30f : 0.20f), main ? Wood : WoodPale, 0.03f);
            }

            foreach (float y in new[] { sill + 2.1f, sill + 4.2f })
            {
                float half = Mathf.Min(glass, (ridge - 0.55f - y) / fall);
                m.Box(new Vector3(0f, y, 0.15f), new Vector3(2f * half, 0.17f, 0.20f), WoodPale, 0.02f);
            }

            m.Box(new Vector3(0f, sill, 0.18f), new Vector3(2f * hall, 0.36f, 0.40f), Wood, 0.04f);
            foreach (float side in new[] { -1f, 1f })
                Beam(m, new Vector3(side * glass, Top(glass) + 0.12f, 0.17f), new Vector3(0f, Top(0f) + 0.12f, 0.17f), 0.32f, 0.32f, Wood);
        }

        /// <summary>One pane of the glazed gable, its light fading from the lamps below to the sky's reflection at the top.</summary>
        static void GablePane(PropMeshBuilder m, float x0, float x1, float low, float left, float right, float z, float sill, float ridge, int salt)
        {
            float room = 0.72f + 0.28f * Hash(salt, 3);
            Color At(float y)
            {
                float t = Mathf.Clamp01((y - sill) / (ridge - sill));
                var warm = new Color(0.98f, 0.50f, 0.150f, 0.35f);
                var sky = new Color(0.115f, 0.190f, 0.290f, 0.75f);
                return Shade(Color.Lerp(warm, sky, Mathf.SmoothStep(0f, 1f, t * 1.35f)), room);
            }

            m.Face(Vector3.forward, new[] { At(low), At(low), At(right), At(left) }, new Vector3(x0, low, z), new Vector3(x1, low, z), new Vector3(x1, right, z), new Vector3(x0, left, z));
        }

        /// <summary>Three snowy peaks, the lodge's emblem.</summary>
        static void Peaks(PropMeshBuilder m, Vector3 at, float r)
        {
            foreach (var (x, high, wide, shift) in new[] { (0.42f, 0.70f, 0.52f, 0f), (-0.45f, 0.62f, 0.50f, 0.01f), (0.0f, 1.12f, 0.68f, 0.02f) })
            {
                Vector3 P(float px, float py) => at + new Vector3(px * r, (py - 0.48f) * r, shift);
                m.Face(Vector3.forward, new Color(0.22f, 0.34f, 0.50f), P(x - wide, 0f), P(x, 0f), P(x, high));
                m.Face(Vector3.forward, new Color(0.10f, 0.19f, 0.32f), P(x, 0f), P(x + wide, 0f), P(x, high));
                m.Face(new Vector3(0f, 0f, 1f), Snow, P(x - 0.42f * wide, 0.58f * high) + Vector3.forward * 0.005f, P(x - 0.10f * wide, 0.70f * high) + Vector3.forward * 0.005f, P(x + 0.12f * wide, 0.60f * high) + Vector3.forward * 0.005f, P(x + 0.40f * wide, 0.60f * high) + Vector3.forward * 0.005f, P(x, high) + Vector3.forward * 0.005f);
            }
        }

        /// <summary>A gabled window on a roof: its front at <paramref name="front"/>, its foot where the roof is at that place.</summary>
        static void Dormer(PropMeshBuilder m, PropMeshBuilder d, Vector3 front, float half, float foot, int salt)
        {
            const float rise = 0.85f;
            float eave = foot + 1.55f, ridge = eave + half * rise, deep = 3.6f;
            In(m, front + Vector3.up * foot, 0f, () =>
            {
                var w = Wall.Gable(m, salt, half, -0.4f, eave - foot, ridge - foot);
                w.Window(0f, 0.42f, 1.5f, 1.15f, 2, 1, WoodPale);
                w.Back(WoodDark).Uprights(Shade(Wood, 0.9f), -0.4f);
            });
            foreach (float side in new[] { -1f, 1f })
                In(m, front + new Vector3(side * half, foot, -deep / 2f), side * 90f, () => Wall.Level(m, salt + 3, deep / 2f, -0.4f, eave - foot).Back(WoodDark).Rows(Facing.Siding(Shade(Wood, 0.9f)), -0.4f, eave - foot));
            Turned(m, d, 90f, front + new Vector3(0f, 0f, 0.45f - deep / 2f - 0.225f), new Roof
            {
                Salt = salt + 5, Length = deep + 0.45f, Front = half + 0.42f, Back = half + 0.42f, Ridge = ridge + 0.14f, Fall = rise, Thick = 0.13f, SnowThick = 0.36f,
                Cover = Facing.Shingles(new Color(0.115f, 0.070f, 0.055f)), FrontBare = 0.25f, BackBare = 0.25f, Rafters = false,
            });
        }

        static void Turned(PropMeshBuilder m, PropMeshBuilder d, float yaw, Vector3 at, Roof roof) => In(m, at, yaw, () => In(d, at, yaw, () => roof.Draw(m, d)));

        // ---- Ticket office, 8 × 6 m ----

        static void TicketOffice(PropMeshBuilder m, PropMeshBuilder d, PropMeshBuilder y)
        {
            const float half = 3.0f, front = 0.9f, back = -2.55f, floor = 0.18f, eave = 2.75f, fall = 1.05f;
            float ridge = eave + half * fall, length = front - back, middle = (front + back) / 2f;
            var boards = Facing.Siding(TicketYellow);
            Platform(m, -half - 0.25f, half + 0.25f, back - 0.3f, 2.5f, floor);

            // Three windows to sell from, under the open front of the roof.
            In(m, new Vector3(0f, floor, front), 0f, () =>
            {
                var w = Wall.Gable(m, 111, half, 0f, eave - floor, ridge - floor);
                foreach (float x in new[] { -1.95f, 0f, 1.95f }) w.Window(x, 1.02f, 1.35f, 1.20f, 1, 1, White, null, 1.3f, false);
                w.Back(WoodDark).Rows(boards, 0f, eave - floor, 0.2f).Uprights(Shade(TicketYellow, 0.95f), eave - floor);
                m.Box(new Vector3(0f, eave - floor, 0.10f), new Vector3(2f * half, 0.20f, 0.20f), White, 0.03f);
                m.Box(new Vector3(0f, 0.97f, 0.27f), new Vector3(5.7f, 0.09f, 0.55f), WoodPale, 0.02f);
                foreach (float x in new[] { -2.6f, -1.0f, 1.0f, 2.6f }) m.Box(new Vector3(x, 0.78f, 0.20f), new Vector3(0.09f, 0.34f, 0.34f), Wood, 0.02f);
                m.Box(new Vector3(0f, 0.46f, 0.07f), new Vector3(5.6f, 0.56f, 0.06f), Shade(TicketYellow, 0.72f), 0.02f);
                foreach (float x in new[] { -0.98f, 0.98f }) m.Box(new Vector3(x, 1.62f, 0.12f), new Vector3(0.34f, 0.95f, 0.05f), Iron, 0.01f);
                foreach (float x in new[] { -0.98f, 0.98f })
                for (int i = 0; i < 4; i++)
                    m.Box(new Vector3(x, 1.95f - 0.2f * i, 0.15f), new Vector3(0.24f - 0.05f * (i % 2), 0.035f, 0.01f), White);
                // What is seen through each window: a head behind the counter.
                foreach (float x in new[] { -1.95f, 1.95f })
                {
                    m.Turned(new Vector3(x + 0.12f, 1.42f, -0.085f), new[] { new Vector2(0f, -0.13f), new Vector2(0.10f, -0.08f), new Vector2(0.13f, 0f), new Vector2(0.10f, 0.09f), new Vector2(0f, 0.13f) }, 10, new Color(0.36f, 0.17f, 0.09f, 0.6f));
                    m.Box(new Vector3(x + 0.12f, 1.17f, -0.07f), new Vector3(0.42f, 0.28f, 0.10f), new Color(0.30f, 0.035f, 0.025f, 0.6f), 0.05f);
                }
            });
            In(m, new Vector3(0f, floor, back), 180f, () => Wall.Gable(m, 112, half, 0f, eave - floor, ridge - floor).Window(0f, 1.1f, 1.2f, 1.0f, 2, 1, White, null, 0.5f)
                .Back(WoodDark).Rows(boards, 0f, eave - floor).Uprights(Shade(TicketYellow, 0.95f), eave - floor));
            foreach (float side in new[] { -1f, 1f })
                In(m, new Vector3(side * half, floor, middle), side * 90f, () =>
                {
                    var w = Wall.Level(m, side > 0f ? 113 : 114, length / 2f, 0f, eave - floor + 0.2f);
                    if (side > 0f) w.Door(0.3f, 0f, 1.0f, 2.05f, 1, Wood, White);
                    else w.Window(0f, 1.05f, 1.3f, 1.05f, 2, 1, White);
                    w.Back(WoodDark).Rows(boards, 0f, eave - floor + 0.2f);
                });
            foreach (float x in new[] { -half, half })
            foreach (float z in new[] { front, back })
                m.Box(new Vector3(x, (floor + eave) / 2f, z), new Vector3(0.22f, eave - floor, 0.22f), White, 0.03f);

            const float open = 2.55f;
            float full = open - (back - 0.40f);
            Turned(m, d, 90f, new Vector3(0f, 0f, (open + back - 0.40f) / 2f), new Roof
            {
                Salt = 121, Length = full, Front = half + 0.72f, Back = half + 0.72f, Ridge = ridge + 0.18f, Fall = fall, Thick = 0.16f, SnowThick = 0.42f,
                Cover = Facing.Shingles(new Color(0.150f, 0.062f, 0.034f)), FrontBare = 0.75f, BackBare = 0.75f, Beam = White, Edge = WoodDark, Icicles = 0.3f,
            });

            // Posts and a sign board across the open front.
            foreach (float x in new[] { -3.05f, 3.05f })
            {
                Post(m, new Vector3(x, floor - 0.1f, 2.25f), eave - floor + 0.05f, 0.20f, Wood);
                Beam(m, new Vector3(x, eave - 0.85f, 2.25f), new Vector3(x - Mathf.Sign(x) * 0.8f, eave - 0.02f, 2.25f), 0.12f, 0.14f, Wood);
            }

            Beam(m, new Vector3(-3.35f, eave, 2.25f), new Vector3(3.35f, eave, 2.25f), 0.20f, 0.24f, Wood);
            Sign(m, "TICKETS", new Vector3(0f, eave + 0.42f, 2.42f), 0.50f, new Color(0.10f, 0.040f, 0.022f), new Color(0.95f, 0.62f, 0.10f));
            Ticket(m, new Vector3(0f, eave + 1.66f, front + 0.20f));
            Lights(d, new Vector3(-3.0f, eave - 0.14f, 2.42f), new Vector3(3.0f, eave - 0.14f, 2.42f), 0.24f);
            foreach (float x in new[] { -2.95f, 2.95f }) Lamp(d, new Vector3(x, 1.75f, 2.46f), 0.24f);

            // Where people line up: posts with ropes, leaving three ways to the windows.
            foreach (float x in new[] { -2.9f, -0.98f, 0.98f, 2.9f })
            {
                Vector3 near = new Vector3(x, floor, 1.75f), far = new Vector3(x, 0f, 2.9f);
                foreach (var p in new[] { near, far })
                {
                    d.Tube(p + Vector3.down * (p.y > 0f ? 0.3f : 2.5f), p + Vector3.up * 0.95f, 0.035f, 0.035f, 7, Iron); // long enough for uneven ground
                    d.Turned(p + Vector3.up * 0.95f, new[] { new Vector2(0.035f, 0f), new Vector2(0.065f, 0.05f), new Vector2(0.04f, 0.11f), new Vector2(0f, 0.12f) }, 8, TicketYellow);
                }

                d.Pipe(PropMeshBuilder.Curve(4, near + Vector3.up * 0.86f, Vector3.Lerp(near, far, 0.5f) + Vector3.up * 0.66f, far + Vector3.up * 0.86f), 0.028f, 6, new Color(0.45f, 0.03f, 0.03f));
            }

            Standing(y, new Vector3(-3.75f, 0f, 1.3f), () => Banner(y, new Vector3(-3.75f, 0f, 1.3f), 4.9f, TicketYellow, White, 5));
            Standing(y, new Vector3(3.62f, 0f, 1.35f), () => Fir(y, new Vector3(3.62f, 0f, 1.35f), 1.5f, true, true, 131));
            Bank(y, new Vector3(-2.6f, 0f, back - 0.15f), new Vector3(2.8f, 0f, back - 0.15f), 0.9f, 0.6f, 133);
            Bank(y, new Vector3(-half - 0.3f, 0f, back + 0.1f), new Vector3(-half - 0.3f, 0f, front), 1.1f, 0.55f, 134);
        }

        /// <summary>A lift ticket on a string, the emblem over the windows.</summary>
        static void Ticket(PropMeshBuilder m, Vector3 at) => In(m, Matrix4x4.TRS(at, Quaternion.Euler(0f, 0f, -11f), Vector3.one * 1.35f), () =>
        {
            m.Box(Vector3.zero, new Vector3(1.05f, 0.66f, 0.09f), White, 0.05f);
            m.Box(new Vector3(0f, 0.19f, 0.03f), new Vector3(1.03f, 0.20f, 0.07f), new Color(0.62f, 0.045f, 0.035f), 0.01f);
            m.Box(new Vector3(0.22f, -0.10f, 0.03f), new Vector3(0.42f, 0.05f, 0.05f), Iron);
            m.Box(new Vector3(0.27f, -0.20f, 0.03f), new Vector3(0.32f, 0.05f, 0.05f), Iron);
            In(m, new Vector3(-0.24f, -0.12f, 0.06f), 0f, () => Peaks(m, Vector3.zero, 0.19f));
        });

        // ---- Rental shop, 16 × 12 m ----

        static void RentalShop(PropMeshBuilder m, PropMeshBuilder d, PropMeshBuilder y)
        {
            const float half = 7.1f, front = 3.1f, back = -5.2f, floor = 0.22f, eave = 3.6f, fall = 0.66f;
            const float gate = 2.75f, gateFall = 0.95f;
            float middle = (front + back) / 2f, deep = (front - back) / 2f, ridge = eave + deep * fall;
            var paint = RentalViolet;
            Platform(m, -half - 0.25f, half + 0.25f, back - 0.2f, front + 2.0f, floor);

            // Front: two wide shop windows with skis in them, left and right of the doors.
            In(m, new Vector3(0f, floor, front), 0f, () =>
            {
                var w = Wall.Level(m, 211, half, 0f, eave - floor + 0.4f);
                foreach (float side in new[] { -1f, 1f }) ShopWindow(m, w, side * 4.75f, 0.62f, 3.5f, 2.15f, side > 0f ? 0 : 4);
                w.Door(0f, 0f, 2.6f, 2.5f, 2, Shade(TicketYellow, 0.95f), White);
                w.Back(WoodDark).Rows(Facing.FieldStone(Stone), 0f, 0.55f, 0f).Uprights(paint, 0.55f);
            });
            In(m, new Vector3(0f, floor, back), 180f, () =>
            {
                var w = Wall.Level(m, 212, half, 0f, eave - floor + 0.4f);
                foreach (float x in new[] { -5.2f, -2.6f, 2.6f, 5.2f }) w.Window(x, 1.25f, 1.3f, 1.2f, 2, 2, White, null, 0.6f);
                w.Door(0f, 0f, 1.2f, 2.15f, 1, White, White, false);
                w.Back(WoodDark).Rows(Facing.FieldStone(Stone), 0f, 0.55f, 0f).Uprights(paint, 0.55f);
            });
            foreach (float side in new[] { -1f, 1f })
                In(m, new Vector3(side * half, floor, middle), side * 90f, () =>
                {
                    var w = Wall.Gable(m, side > 0f ? 213 : 214, deep, 0f, eave - floor, ridge - floor);
                    if (side > 0f) w.Door(-0.4f, 0f, 2.7f, 2.6f, 2, White, White, false); // workshop
                    else foreach (float x in new[] { -1.9f, 1.9f }) w.Window(x, 1.15f, 1.7f, 1.45f, 2, 2, White);
                    w.Window(0f, 3.75f, 1.5f, 1.2f, 2, 2, White);
                    w.Back(WoodDark).Rows(Facing.FieldStone(Stone), 0f, 0.55f, 0f).Uprights(paint, 0.55f);
                    if (side > 0f) // crossed braces of a barn door
                        foreach (float x in new[] { -1.07f, 0.27f })
                        {
                            Beam(m, new Vector3(x - 0.55f, 0.15f, 0.0f), new Vector3(x + 0.55f, 2.45f, 0.0f), 0.14f, 0.05f, Shade(White, 0.9f), 0f);
                            Beam(m, new Vector3(x + 0.55f, 0.15f, 0.01f), new Vector3(x - 0.55f, 2.45f, 0.01f), 0.14f, 0.05f, Shade(White, 0.9f), 0f);
                        }
                });
            foreach (float x in new[] { -half, half })
            foreach (float z in new[] { front, back })
                m.Box(new Vector3(x, (floor + eave) / 2f, z), new Vector3(0.26f, eave - floor, 0.26f), White, 0.03f);

            // One roof; in front it runs on over the racks, carried by posts.
            float reach = 2.35f;
            In(m, new Vector3(0f, 0f, middle), 0f, () => In(d, new Vector3(0f, 0f, middle), 0f, () => new Roof
            {
                Salt = 221, Length = 2f * half + 1.3f, Front = deep + reach, Back = deep + 0.75f, Ridge = ridge + 0.20f, Fall = fall, Thick = 0.18f,
                Cover = Facing.Seams(new Color(0.070f, 0.060f, 0.150f)), FrontBare = 1.25f, BackBare = 0.8f, Beam = White, Icicles = 0.35f,
            }.Draw(m, d)));
            float beamZ = front + reach - 0.45f, beamY = eave - fall * (reach - 0.45f) + 0.02f;
            foreach (float x in new[] { -7.2f, -5.0f, -2.75f, 2.75f, 5.0f, 7.2f })
            {
                Post(m, new Vector3(x, 0f, beamZ), beamY, 0.20f, Wood);
                foreach (float s in new[] { -1f, 1f })
                    if (Mathf.Abs(x + s * 0.6f) < 7.3f && Mathf.Abs(x + s * 0.6f) > 2.7f)
                        Beam(m, new Vector3(x, beamY - 0.65f, beamZ), new Vector3(x + s * 0.6f, beamY - 0.05f, beamZ), 0.09f, 0.11f, Wood);
            }

            foreach (float side in new[] { -1f, 1f }) Beam(m, new Vector3(side * 2.65f, beamY, beamZ), new Vector3(side * 7.45f, beamY, beamZ), 0.18f, 0.22f, Wood);

            // A gable over the way in, with crossed skis and the name.
            const float gateFront = 5.45f, gateEave = 3.35f;
            float gateRidge = gateEave + gate * gateFall;
            In(m, new Vector3(0f, 0f, gateFront - 0.55f), 0f, () =>
            {
                Wall.Gable(m, 231, gate, gateEave - 0.35f, gateEave, gateRidge).Back(WoodDark).Uprights(paint, gateEave - 0.35f, eaveShade: 0.2f);
                m.Box(new Vector3(0f, gateEave - 0.28f, 0.06f), new Vector3(2f * gate + 0.3f, 0.24f, 0.26f), White, 0.03f);
                Sign(m, "RENTAL", new Vector3(0f, gateEave + 0.28f, 0.17f), 0.52f, Shade(paint, 0.55f), new Color(0.95f, 0.62f, 0.10f));
                CrossedSkis(m, new Vector3(0f, gateEave + 1.44f, 0.12f), 0.80f, White, Shade(TicketYellow, 0.95f), new Color(0.62f, 0.045f, 0.035f));
            });
            Turned(m, d, 90f, new Vector3(0f, 0f, (gateFront - 0.3f) / 2f), new Roof
            {
                Salt = 223, Length = gateFront + 0.3f, Front = gate + 0.65f, Back = gate + 0.65f, Ridge = gateRidge + 0.18f, Fall = gateFall, Thick = 0.16f, SnowThick = 0.42f,
                Cover = Facing.Seams(new Color(0.070f, 0.060f, 0.150f)), FrontBare = 0.7f, BackBare = 0.7f, Beam = White, Rafters = false,
            });

            // Racks and benches under the roof, a lamp at each side of the doors.
            foreach (float side in new[] { -1f, 1f })
            {
                int k = side > 0f ? 1 : 2;
                // Racks at the outer end, so the shop windows stay in view.
                SkiRack(d, new Vector3(side * 6.1f, floor, front + 1.45f), 0f, 1.75f, 1f, 245 + 3 * k);
                d.Box(new Vector3(side * 3.75f, floor + 0.42f, front + 0.62f), new Vector3(1.9f, 0.07f, 0.40f), WoodPale, 0.02f);
                foreach (float x in new[] { -0.8f, 0.8f }) d.Box(new Vector3(side * 3.75f + x, floor + 0.20f, front + 0.62f), new Vector3(0.09f, 0.42f, 0.34f), WoodDark);
                Lamp(d, new Vector3(side * 1.95f, floor + 2.05f, front + 0.26f), 0.26f);
            }

            Steps(m, 0f, 4.4f, front + 1.95f, floor, Shade(Stone, 1.25f), rise: 0.12f);
            Standing(y, new Vector3(-2.45f, 0f, 5.72f), () => ChalkBoard(y, new Vector3(-2.45f, 0f, 5.72f), 12f, White));
            Standing(y, new Vector3(2.62f, 0f, 5.68f), () => Fir(y, new Vector3(2.62f, 0f, 5.68f), 1.6f, true, true, 251));

            // Vent pipe and roof windows over the workshop.
            d.Tube(new Vector3(4.6f, ridge - 1.4f, -2.6f), new Vector3(4.6f, ridge + 0.95f, -2.6f), 0.15f, 0.15f, 10, Steel);
            d.Turned(new Vector3(4.6f, ridge + 0.95f, -2.6f), new[] { new Vector2(0.15f, 0f), new Vector2(0.28f, 0.10f), new Vector2(0f, 0.28f) }, 10, Steel);
            Bank(y, new Vector3(-half + 0.2f, 0f, back - 0.3f), new Vector3(-0.9f, 0f, back - 0.3f), 1.2f, 0.75f, 261);
            Bank(y, new Vector3(0.9f, 0f, back - 0.3f), new Vector3(half + 0.1f, 0f, back - 0.3f), 1.2f, 0.65f, 262);
            Bank(y, new Vector3(-half - 0.4f, 0f, back + 0.2f), new Vector3(-half - 0.4f, 0f, front - 0.2f), 1.1f, 0.65f, 263);
        }

        /// <summary>A shop window deep enough to stand skis in.</summary>
        static void ShopWindow(PropMeshBuilder m, Wall wall, float x, float y, float width, float height, int first)
        {
            var r = wall.Open(x, y, width, height);
            const float deep = 0.34f;
            var room = new Color(0.72f, 0.40f, 0.150f, 0.45f);
            Vector3 P(float px, float py, float pz) => new Vector3(px, py, pz);
            m.Face(Vector3.forward, new[] { room, room, Shade(room, 0.55f), Shade(room, 0.55f) }, P(r.xMin, r.yMin, -deep), P(r.xMax, r.yMin, -deep), P(r.xMax, r.yMax, -deep), P(r.xMin, r.yMax, -deep));
            var side = Shade(room, 0.7f);
            m.Face(Vector3.right, side, P(r.xMin, r.yMin, 0.05f), P(r.xMin, r.yMax, 0.05f), P(r.xMin, r.yMax, -deep), P(r.xMin, r.yMin, -deep));
            m.Face(Vector3.left, side, P(r.xMax, r.yMin, 0.05f), P(r.xMax, r.yMax, 0.05f), P(r.xMax, r.yMax, -deep), P(r.xMax, r.yMin, -deep));
            m.Face(Vector3.up, Shade(WoodPale, 1.1f), P(r.xMin, r.yMin, 0.05f), P(r.xMax, r.yMin, 0.05f), P(r.xMax, r.yMin, -deep), P(r.xMin, r.yMin, -deep));
            m.Face(Vector3.down, Shade(room, 1.2f), P(r.xMin, r.yMax, 0.05f), P(r.xMax, r.yMax, 0.05f), P(r.xMax, r.yMax, -deep), P(r.xMin, r.yMax, -deep));
            const int shown = 7;
            for (int i = 0; i < shown; i++) Shown(m, new Vector3(r.xMin + (i + 0.7f) * width / (shown + 0.4f), y + 0.02f, -0.18f), first + i);
            foreach (float s in new[] { -1f, 1f })
            {
                m.Box(new Vector3(x + s * (width / 2f + 0.05f), y + height / 2f, 0.07f), new Vector3(0.16f, height + 0.05f, 0.16f), White, 0.02f);
                m.Box(new Vector3(x + s * width / 6f, y + height / 2f, 0.03f), new Vector3(0.07f, height, 0.08f), White, 0.01f);
            }

            m.Box(new Vector3(x, y + height + 0.07f, 0.09f), new Vector3(width + 0.36f, 0.18f, 0.20f), White, 0.02f);
            m.Box(new Vector3(x, y - 0.05f, 0.14f), new Vector3(width + 0.36f, 0.12f, 0.30f), White, 0.02f);
            m.Pillow(new Vector3(x, y + 0.01f, 0.18f), width + 0.2f, 0.18f, 0.08f, Snow);
        }

        // ---- Restaurant, 24 × 16 m ----

        static Vector3 Restaurant(PropMeshBuilder m, PropMeshBuilder d, PropMeshBuilder y)
        {
            const float half = 6.9f, front = 3.2f, back = -7.3f, floor = 0.30f, ground = 3.45f, eave = 6.0f, fall = 0.52f;
            float ridge = eave + half * fall, middle = (front + back) / 2f, deep = (front - back) / 2f;
            var plaster = Cream;
            Foundation(m, -half, half, back, front);
            Foundation(m, -11.0f, -half, -6.6f, 1.0f);
            Foundation(m, half, 11.2f, -6.0f, 1.9f);

            // Ground floor in plaster, upper floor and gable in dark boards.
            void Front(int salt, bool isFront)
            {
                var w = Wall.Gable(m, salt, half, 0f, eave, ridge);
                if (isFront)
                {
                    w.Door(0f, floor, 2.3f, 2.45f, 2, RestaurantRose, WoodPale);
                    foreach (float x in new[] { -4.55f, 4.55f }) w.Window(x, 1.15f, 1.65f, 1.45f, 2, 2, WoodPale, RestaurantRose);
                    foreach (float x in new[] { -1.95f, 1.95f }) w.Window(x, 1.0f, 0.75f, 1.75f, 1, 3, WoodPale, null, 0.9f, false);
                    w.Door(0f, ground + 0.12f, 1.7f, 2.05f, 2, WoodPale, WoodPale);
                    foreach (float x in new[] { -4.4f, 4.4f }) w.Window(x, ground + 0.85f, 1.35f, 1.25f, 2, 2, WoodPale, RestaurantRose);
                    w.Window(-0.85f, 6.75f, 0.95f, 1.05f, 1, 2, WoodPale);
                    w.Window(0.85f, 6.75f, 0.95f, 1.05f, 1, 2, WoodPale);
                }
                else
                {
                    foreach (float x in new[] { -4.4f, 0f, 4.4f }) w.Window(x, 1.25f, 1.2f, 1.15f, 2, 1, WoodPale, null, 0.7f);
                    foreach (float x in new[] { -4.4f, -1.5f, 1.5f, 4.4f }) w.Window(x, ground + 0.85f, 1.15f, 1.2f, 2, 2, WoodPale, RestaurantRose);
                    w.Window(0f, 6.7f, 1.1f, 1.0f, 2, 1, WoodPale);
                }

                w.Back(plaster).Rows(Facing.FieldStone(Stone), 0f, 0.62f, 0f).Rows(Facing.Logs(Shade(Wood, 0.72f)), ground, eave).Uprights(Shade(Wood, 0.62f), eave);
                m.Box(new Vector3(0f, ground, 0.12f), new Vector3(2f * half + 0.2f, 0.30f, 0.30f), WoodDark, 0.04f);
                m.Box(new Vector3(0f, eave, 0.12f), new Vector3(2f * half, 0.20f, 0.24f), WoodDark, 0.03f);
            }

            In(m, new Vector3(0f, 0f, front), 0f, () => Front(311, true));
            In(m, new Vector3(0f, 0f, back), 180f, () => Front(312, false));
            foreach (float side in new[] { -1f, 1f })
                In(m, new Vector3(side * half, 0f, middle), side * 90f, () =>
                {
                    var w = Wall.Level(m, side > 0f ? 313 : 314, deep, 0f, eave + 0.3f);
                    foreach (float x in new[] { -3.4f, 0f, 3.4f }) w.Window(x, ground + 1.0f, 1.2f, 1.2f, 2, 2, WoodPale, RestaurantRose);
                    w.Back(plaster).Rows(Facing.FieldStone(Stone), 0f, 0.62f, 0f).Rows(Facing.Logs(Shade(Wood, 0.72f)), ground, eave + 0.3f);
                });
            foreach (float x in new[] { -half, half })
            foreach (float z in new[] { front, back })
                m.Box(new Vector3(x, (ground + eave) / 2f, z), new Vector3(0.42f, eave - ground, 0.42f), WoodDark, 0.04f);

            // Wide low roof far out over the balcony, on purlins.
            const float over = 2.1f;
            Turned(m, d, 90f, new Vector3(0f, 0f, (front + over + back - 0.7f) / 2f), new Roof
            {
                Salt = 321, Length = front + over - back + 0.7f, Front = half + 1.6f, Back = half + 1.6f, Ridge = ridge + 0.24f, Fall = fall, Thick = 0.22f, SnowThick = 0.58f,
                Cover = Facing.Shingles(new Color(0.170f, 0.036f, 0.040f)), FrontBare = 1.15f, BackBare = 1.15f, Icicles = 0.5f,
            });
            foreach (float x in new[] { -half, -half / 2f, 0f, half / 2f, half })
            {
                float purlin = ridge - fall * Mathf.Abs(x) - 0.10f;
                m.Box(new Vector3(x, purlin, front + over / 2f - 0.1f), new Vector3(0.24f, 0.26f, over + 0.1f), Wood, 0.03f);
                if (x != 0f) Beam(m, new Vector3(x, purlin - 1.0f, front + 0.1f), new Vector3(x, purlin - 0.1f, front + 1.15f), 0.16f, 0.18f, Wood);
            }

            foreach (float side in new[] { -1f, 1f })
                Beam(m, new Vector3(side * 3.1f, ridge - fall * 3.1f - 0.12f, front + over - 0.16f), new Vector3(0f, ridge - fall * 3.1f - 0.12f, front + over - 0.16f), 0.14f, 0.20f, Wood);
            m.Box(new Vector3(0f, ridge - 0.95f, front + over - 0.16f), new Vector3(0.16f, 1.5f, 0.14f), Wood, 0.02f);

            // Balcony with a garland; the name stands on its front.
            const float balcony = 1.45f, wide = 5.9f;
            m.Box(new Vector3(0f, ground + 0.02f, front + balcony / 2f), new Vector3(2f * wide, 0.20f, balcony), Wood, 0.03f);
            m.Box(new Vector3(0f, ground - 0.06f, front + balcony), new Vector3(2f * wide + 0.1f, 0.40f, 0.14f), WoodDark, 0.03f);
            foreach (float x in new[] { -5.6f, -2.7f, 2.7f, 5.6f }) Beam(m, new Vector3(x, ground - 1.0f, front + 0.1f), new Vector3(x, ground - 0.1f, front + balcony - 0.15f), 0.15f, 0.17f, Wood);
            Vector3 left = new Vector3(-wide + 0.08f, ground + 0.12f, front + balcony - 0.08f), right = new Vector3(wide - 0.08f, ground + 0.12f, front + balcony - 0.08f);
            Railing(d, left, right, 0.98f, Wood, Shade(Wood, 1.25f), false);
            foreach (var p in new[] { left, right }) Railing(d, p, new Vector3(p.x, p.y, front + 0.2f), 0.98f, Wood, Shade(Wood, 1.25f), false);
            Garland(d, left + new Vector3(0f, 0.86f, 0.12f), right + new Vector3(0f, 0.86f, 0.12f), 8);
            Sign(m, "RESTAURANT", new Vector3(0f, ground - 0.13f, front + balcony + 0.13f), 0.50f, Shade(RestaurantRose, 0.85f), new Color(0.90f, 0.82f, 0.66f));
            foreach (float x in new[] { -1.55f, 1.55f }) Lamp(d, new Vector3(x, 2.55f, front + 0.30f), 0.27f);

            // Kitchen on one side: stone under a lean-to roof, with the big chimney.
            const float kitchen = 11.0f, kitchenFront = 1.0f, kitchenBack = -6.6f, low = 2.75f;
            float kitchenMiddle = (kitchenFront + kitchenBack) / 2f, kitchenDeep = (kitchenFront - kitchenBack) / 2f;
            In(m, new Vector3(-kitchen, 0f, kitchenMiddle), -90f, () =>
            {
                var w = Wall.Level(m, 331, kitchenDeep, 0f, low);
                w.Door(-2.3f, 0.10f, 1.15f, 2.1f, 1, WoodPale, WoodDark, false);
                foreach (float x in new[] { 0.3f, 2.4f }) w.Window(x, 1.15f, 1.2f, 1.0f, 2, 1, WoodPale, null, 1.1f);
                w.Back(Mortar).Rows(Facing.FieldStone(Stone), 0f, low, 0.2f);
            });
            foreach (var (z, yaw) in new[] { (kitchenFront, 0f), (kitchenBack, 180f) })
                In(m, new Vector3(-(kitchen + half) / 2f, 0f, z), yaw, () =>
                {
                    float w2 = (kitchen - half) / 2f, high = low + 2f * w2 * 0.30f;
                    // Higher toward the house: that is +X seen in front, −X seen behind.
                    var w = new Wall(m, 332 + (int)yaw, 0f, yaw == 0f ? new[] { new Vector2(-w2, low), new Vector2(w2, high) } : new[] { new Vector2(-w2, high), new Vector2(w2, low) });
                    w.Window(0f, 1.2f, 1.5f, 1.15f, 2, 2, WoodPale, null, 1.1f);
                    w.Back(Mortar).Rows(Facing.FieldStone(Stone), 0f, high, 0.2f);
                });
            LeanTo(m, d, -1f, half, kitchen + 0.55f, kitchenBack - 0.35f, kitchenFront + 0.45f, low + (kitchen - half) * 0.30f, 0.30f, new Color(0.170f, 0.036f, 0.040f), 341);
            var smoke = Chimney(m, new Vector3(-8.2f, 1.2f, -5.0f), 1.5f, 1.2f, 7.6f, 345);
            Standing(y, new Vector3(-kitchen - 0.42f, 0f, -0.45f), () => Firewood(y, new Vector3(-kitchen - 0.42f, 0f, -0.45f), -90f, 2.2f, 1.15f, 347));

            // Winter garden on the other: glass all round between timbers.
            const float garden = 11.2f, gardenFront = 1.9f, gardenBack = -6.0f, glassLow = 0.85f, glassHigh = 2.75f;
            In(m, new Vector3(garden, 0f, (gardenFront + gardenBack) / 2f), 90f, () => GlassWall(m, (gardenFront - gardenBack) / 2f, 5, glassLow, glassHigh, 351));
            foreach (var (z, yaw) in new[] { (gardenFront, 0f), (gardenBack, 180f) })
                In(m, new Vector3((garden + half) / 2f, 0f, z), yaw, () =>
                {
                    GlassWall(m, (garden - half) / 2f, 3, glassLow, glassHigh, 352 + (int)yaw);
                    float w2 = (garden - half) / 2f, high = glassHigh + 0.2f + 2f * w2 * 0.28f, s = yaw == 0f ? -1f : 1f;
                    m.Face(Vector3.forward, Shade(Wood, 0.8f), new Vector3(-w2, glassHigh + 0.1f, 0f), new Vector3(w2, glassHigh + 0.1f, 0f), new Vector3(s * w2, high, 0f));
                });
            LeanTo(m, d, 1f, half, garden + 0.5f, gardenBack - 0.35f, gardenFront + 0.45f, glassHigh + 0.25f + (garden - half) * 0.28f, 0.28f, new Color(0.170f, 0.036f, 0.040f), 361);

            // Terrace with round tables left and right of the way in.
            const float edge = 7.05f;
            foreach (float side in new[] { -1f, 1f })
            {
                float inner = side * 2.5f, outer = side * 11.5f, from = side < 0f ? kitchenFront + 0.15f : gardenFront + 0.15f;
                float split = side * (half + 0.1f);
                Deck(m, Mathf.Min(inner, split), Mathf.Max(inner, split), front - 0.05f, edge, floor, WoodPale, side > 0f ? 371 : 372);
                Deck(m, Mathf.Min(split, outer), Mathf.Max(split, outer), from, edge, floor, WoodPale, side > 0f ? 373 : 374);
                Railing(d, new Vector3(inner + side * 0.1f, floor, edge - 0.1f), new Vector3(outer - side * 0.1f, floor, edge - 0.1f), 0.95f, Wood, Shade(Wood, 1.2f));
                Railing(d, new Vector3(outer - side * 0.1f, floor, edge - 0.1f), new Vector3(outer - side * 0.1f, floor, from + 0.2f), 0.95f, Wood, Shade(Wood, 1.2f));
                int k = side > 0f ? 1 : 2;
                foreach (var (x, z) in new[] { (4.3f, 5.55f), (7.1f, 5.35f), (9.9f, 5.55f) })
                {
                    RoundTable(d, new Vector3(side * x, floor, z), 20f * x + 30f * k, WoodPale, RestaurantRose);
                    Parasol(d, new Vector3(side * x, floor, z), 1.38f, RestaurantRose, Cream, 380 + 10 * k + (int)x);
                }

                Standing(y, new Vector3(side * 2.05f, 0f, edge + 0.35f), () => Fir(y, new Vector3(side * 2.05f, 0f, edge + 0.35f), 1.9f, true, true, 390 + k));
                Standing(y, new Vector3(side * 11.0f, 0f, edge + 0.55f), () => Lantern(y, new Vector3(side * 11.0f, 0f, edge + 0.55f), 2.7f));
            }

            Deck(m, -2.5f, 2.5f, front - 0.05f, edge - 0.55f, floor, WoodPale, 375);
            Steps(m, 0f, 4.8f, edge - 0.55f, floor, Shade(Stone, 1.25f), rise: 0.13f);
            Standing(y, new Vector3(2.95f, 0f, edge + 0.55f), () => ChalkBoard(y, new Vector3(2.95f, 0f, edge + 0.55f), -14f, RestaurantRose));

            // The sign by the way in: fork and knife on a round board.
            var post = new Vector3(-3.35f, 0f, edge + 0.55f);
            Standing(y, post, () =>
            {
                Post(y, post + Vector3.down * 0.4f, 3.7f, 0.15f, Wood);
                Beam(y, post + new Vector3(-0.12f, 3.05f, 0f), post + new Vector3(1.05f, 3.05f, 0f), 0.10f, 0.12f, Wood);
                Beam(y, post + new Vector3(0f, 2.55f, 0f), post + new Vector3(0.5f, 3.02f, 0f), 0.07f, 0.08f, Wood);
                Cutlery(y, post + new Vector3(0.62f, 2.38f, 0f), 0.50f);
                y.Pillow(post + new Vector3(0f, 3.30f, 0f), 0.24f, 0.24f, 0.13f, Snow);
            });

            Bank(y, new Vector3(-half + 0.1f, 0f, back - 0.25f), new Vector3(half + 0.2f, 0f, back - 0.25f), 0.85f, 0.75f, 395);
            Bank(y, new Vector3(garden + 0.35f, 0f, gardenBack + 0.2f), new Vector3(garden + 0.35f, 0f, gardenFront - 0.2f), 0.9f, 0.55f, 396);
            return smoke;
        }

        /// <summary>A roof leaning on a wall at <paramref name="wall"/> and falling outward to <paramref name="eave"/> (both along X on one side).</summary>
        static void LeanTo(PropMeshBuilder m, PropMeshBuilder d, float side, float wall, float eave, float z0, float z1, float high, float fall, Color color, int salt) =>
            Turned(m, d, side * 90f, new Vector3(side * (wall + 0.05f), 0f, (z0 + z1) / 2f), new Roof
            {
                Salt = salt, Length = z1 - z0, Front = eave - wall - 0.05f, Back = 0f, Ridge = high + 0.18f, Fall = fall, Thick = 0.16f, SnowThick = 0.44f,
                Cover = Facing.Shingles(color), FrontBare = 0.55f,
            });

        static void GlassWall(PropMeshBuilder m, float half, int bays, float low, float high, int salt)
        {
            var w = Wall.Level(m, salt, half, 0f, high + 0.25f);
            float bay = 2f * half / bays;
            for (int i = 0; i < bays; i++)
            {
                var r = w.Open(-half + (i + 0.5f) * bay, low, bay - 0.18f, high - low);
                Glazing(m, r, 1, 2, WoodPale, 0.70f + 0.25f * Hash(i, salt), 0.05f);
            }

            w.Back(WoodDark).Rows(Facing.FieldStone(Stone), 0f, low - 0.06f, 0f);
            m.Box(new Vector3(0f, low - 0.03f, 0.08f), new Vector3(2f * half + 0.1f, 0.12f, 0.24f), Wood, 0.02f);
            m.Box(new Vector3(0f, high + 0.12f, 0.06f), new Vector3(2f * half + 0.1f, 0.26f, 0.22f), Wood, 0.03f);
            for (int i = 0; i <= bays; i++) m.Box(new Vector3(-half + i * bay, (low + high) / 2f, 0.06f), new Vector3(0.18f, high - low + 0.1f, 0.20f), Wood, 0.02f);
        }

        /// <summary>Fir twigs along a railing in shallow bows, a red ribbon where they are tied up.</summary>
        static void Garland(PropMeshBuilder m, Vector3 a, Vector3 b, int bows)
        {
            for (int i = 0; i < bows; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, (float)i / bows), q = Vector3.Lerp(a, b, (i + 1f) / bows);
                m.Pipe(PropMeshBuilder.Curve(3, p, Vector3.Lerp(p, q, 0.25f) + Vector3.down * 0.20f, Vector3.Lerp(p, q, 0.5f) + Vector3.down * 0.27f, Vector3.Lerp(p, q, 0.75f) + Vector3.down * 0.20f, q), 0.075f, 6, Needles);
                if (i > 0) m.Box(p + new Vector3(0f, -0.04f, 0.07f), new Vector3(0.20f, 0.20f, 0.08f), new Color(0.62f, 0.03f, 0.035f), 0.04f, Quaternion.Euler(0f, 0f, 45f));
            }
        }

        static void Cutlery(PropMeshBuilder m, Vector3 at, float radius)
        {
            foreach (float yaw in new[] { 0f, 180f })
                In(m, at, yaw, () =>
                {
                    Disc(m, Vector3.zero, radius, Shade(RestaurantRose, 0.9f), WoodPale);
                    var metal = new Color(0.86f, 0.80f, 0.66f);
                    m.Box(new Vector3(0.15f, -0.06f, 0.07f), new Vector3(0.05f, 0.56f, 0.03f), metal, 0.01f);
                    for (int i = -1; i <= 1; i++) m.Box(new Vector3(0.15f + 0.05f * i, 0.22f, 0.07f), new Vector3(0.026f, 0.20f, 0.03f), metal);
                    m.Box(new Vector3(0.15f, 0.12f, 0.07f), new Vector3(0.13f, 0.05f, 0.03f), metal);
                    m.Box(new Vector3(-0.15f, -0.18f, 0.07f), new Vector3(0.05f, 0.32f, 0.03f), metal, 0.01f);
                    m.Box(new Vector3(-0.165f, 0.14f, 0.07f), new Vector3(0.09f, 0.36f, 0.03f), metal, 0.02f);
                });
        }

        // ---- Parking lot, 80 × 180 m ----

        /// <summary>A place to park: its middle, and which way a car stands in it (0° its front toward the entrance side, 90° toward +X).</summary>
        public readonly struct Stall
        {
            public Stall(float x, float z, float yaw)
            {
                X = x;
                Z = z;
                Yaw = yaw;
            }

            public float X { get; }
            public float Z { get; }
            public float Yaw { get; }
        }

        /// <summary>The marked places in the parking lot, lane by lane.</summary>
        public static IReadOnlyList<Stall> Stalls() => ParkingLotMesh.Stalls();
    }
}
