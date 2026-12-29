using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// A built lift as it stands on the mountain (art pass 2, owner A4/A8): steel towers with sheave trains, the haul
    /// rope, stations with a turning bullwheel, an operator's hut and a loading area. Fixed-grip lifts get an open
    /// station, its bullwheel lying on one leaning column, the expresses an enclosed shell and gondolas a longer hall over
    /// timber legs with boarding decks beside the cabins (D73); each preset has its own accent color. Everything
    /// is generated from the checked placement — original shapes, no imported models — and only for show: nothing here
    /// has a collider or feeds the simulation. The rope follows <see cref="LiftDisplayLine"/>.
    /// </summary>
    public sealed class LiftModel
    {
        // Vertex colors, linear.
        static readonly Color Steel = new Color(0.105f, 0.125f, 0.160f);
        static readonly Color SteelLight = new Color(0.30f, 0.33f, 0.38f);
        static readonly Color SteelDark = new Color(0.040f, 0.048f, 0.062f);
        static readonly Color Rubber = new Color(0.018f, 0.020f, 0.026f);
        static readonly Color RopeColor = new Color(0.030f, 0.034f, 0.045f);
        static readonly Color Concrete = new Color(0.33f, 0.33f, 0.35f);
        static readonly Color Glass = new Color(0.022f, 0.045f, 0.075f, 0.80f); // as in BuildingKit: lit from inside at night
        static readonly Color Snow = new Color(0.86f, 0.90f, 0.97f);
        static readonly Color Wood = new Color(0.27f, 0.125f, 0.055f);
        static readonly Color WoodDark = new Color(0.125f, 0.058f, 0.028f);

        /// <summary>Rope radius (drawn a little thicker than a real 40 mm rope) and its least width on screen.</summary>
        const float RopeRadius = 0.035f;
        const float RopePixels = 1.6f;

        /// <summary>Half the clear width between the two lines of chairs, where station columns can stand.</summary>
        const float Aisle = 0.95f;

        /// <summary>How far the rope runs level in front of a terminal: to the mouth of its station.</summary>
        const float OpenStationMeters = 4.6f;
        const float EnclosedStationMeters = 7.4f;
        const float HallMeters = 10.0f;

        readonly Material _material;
        readonly TerrainQuery _query;
        readonly MapFrame _frame;
        readonly List<Mesh> _meshes = new List<Mesh>();
        readonly List<Transform> _wheels = new List<Transform>();
        readonly float _gauge;
        readonly float _wheelRadius;
        readonly bool _enclosed;
        readonly bool _cabins;
        readonly float _carrierHalf;
        readonly Color _accent;

        public LiftModel(Transform parent, Material material, BuiltLift lift, TerrainQuery query)
        {
            _material = material;
            _query = query;
            _frame = query.Field.Frame;
            _enclosed = lift.Preset.Detachable;
            _cabins = lift.Preset.Carrier == LiftCarrier.Cabin;
            _carrierHalf = _cabins ? CabinMeshFactory.HalfWidth : (float)ChairLayout.For(lift.Preset.Seats).WidthMeters / 2f + 0.1f;
            _accent = AccentOf(lift.Preset);
            var report = lift.Report;
            _gauge = (float)report.Towers.Profile.Settings.GaugeMeters;
            _wheelRadius = (float)report.Cable.BullwheelRadiusMeters;
            StationMeters = _cabins ? HallMeters : _enclosed ? EnclosedStationMeters : OpenStationMeters;
            Line = LiftDisplayLine.For(report, query, StationMeters, _cabins ? CabinMeshFactory.RopeRaiseMeters : 0.0);

            Root = new GameObject("Model") { hideFlags = HideFlags.DontSave };
            Root.transform.SetParent(parent, false);
            BuildRope(report.Cable);
            foreach (var tower in report.Towers.Towers) BuildTower(report, tower);
            BuildStation(report.Lower.Value, TerminalEnd.Lower);
            BuildStation(report.Upper.Value, TerminalEnd.Upper);
        }

        public GameObject Root { get; }

        /// <summary>The line the rope and chairs are drawn on.</summary>
        public LiftDisplayLine Line { get; }

        /// <summary>How far the rope runs level in front of each terminal: to the mouth of its station.</summary>
        public float StationMeters { get; }

        /// <summary>Towers standing.</summary>
        public int TowerCount { get; private set; }

        /// <summary>Bullwheels that can be seen turning (the express hides its wheels in the station).</summary>
        public int WheelCount => _wheels.Count;

        /// <summary>The color a preset's lifts are recognized by (linear).</summary>
        public static Color AccentOf(LiftPreset preset) =>
            preset.Carrier == LiftCarrier.Cabin ? new Color(0.010f, 0.300f, 0.330f)
            : preset.Detachable && preset.Seats > 4 ? new Color(0.205f, 0.050f, 0.350f)
            : preset.Detachable ? new Color(0.62f, 0.045f, 0.035f)
            : preset.Seats <= 2 ? new Color(0.86f, 0.41f, 0.025f)
            : new Color(0.025f, 0.19f, 0.50f);

        /// <summary>Turns the bullwheels to where <paramref name="travelMeters"/> of rope brings them.</summary>
        public void Turn(double travelMeters)
        {
            // The up strand lies right of uphill, so from above the wheels turn counterclockwise.
            double turns = travelMeters / (2.0 * System.Math.PI * _wheelRadius);
            float angle = (float)(-360.0 * (turns - System.Math.Floor(turns)));
            foreach (var wheel in _wheels) wheel.localRotation = Quaternion.Euler(0f, angle, 0f);
        }

        public void Destroy()
        {
            foreach (var mesh in _meshes) Release(mesh);
            _meshes.Clear();
            _wheels.Clear();
            Release(Root);
        }

        static void Release(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        // ---- Rope ----

        void BuildRope(LiftCableLoop cable)
        {
            var path = new List<Vector3>();
            var points = cable.Points;
            foreach (var p in points) path.Add(World(p.Point, p.ElevationMeters - Line.DropAt(p.Point)));

            // Keep a point where the rope bends or every few meters; long straight runs need few.
            var kept = new List<Vector3> { path[0] };
            int last = 0;
            for (int i = 1; i < path.Count - 1; i++)
            {
                var before = (path[i] - path[last]).normalized;
                var after = (path[i + 1] - path[i]).normalized;
                if (Vector3.Dot(before, after) > 0.99998f && (path[i] - path[last]).sqrMagnitude < 144f) continue;
                kept.Add(path[i]);
                last = i;
            }

            kept.Add(path[path.Count - 1]);
            var mesh = new PropMeshBuilder { MinPixels = RopePixels };
            mesh.Pipe(kept, RopeRadius, 5, RopeColor);
            // Its hair-thin shadow would only flicker in the shadow map.
            Add(Root.transform, "Rope", mesh, ShadowCastingMode.Off);
        }

        // ---- Towers ----

        void BuildTower(LiftPlacementReport report, LiftTower tower)
        {
            var foot = report.Lower.Value;
            var forward = new Vector3((float)foot.DirectionEast, 0f, (float)foot.DirectionNorth);
            // Tower space: origin at rope height over the footing, +Z up the line.
            var frame = Matrix4x4.TRS(World(tower.Point, tower.TopMeters), Quaternion.LookRotation(forward, Vector3.up), Vector3.one);
            var m = new PropMeshBuilder { Transform = frame };
            float half = _gauge / 2f;
            float ground = -(float)tower.HeightMeters; // relative to the rope
            float low = -(float)(tower.TopMeters - tower.FootingLowMeters);
            double d = tower.DistanceMeters;
            float pitch = Mathf.Atan2((float)(Line.ElevationAt(d + 1.5) - Line.ElevationAt(d - 1.5)), 3f) * Mathf.Rad2Deg;

            // Footing: a concrete drum in the snow, a drift against it, a bolted flange.
            m.Turned(Vector3.zero, new[] { new Vector2(0.95f, low - 0.6f), new Vector2(0.95f, ground + 0.42f), new Vector2(0.86f, ground + 0.50f), new Vector2(0f, ground + 0.50f) }, 14, Concrete);
            m.Turned(Vector3.zero, new[] { new Vector2(0.93f, ground + 0.46f), new Vector2(0.86f, ground + 0.60f), new Vector2(0.62f, ground + 0.68f), new Vector2(0.3f, ground + 0.68f) }, 14, Snow);
            m.Turned(Vector3.zero, new[] { new Vector2(0.58f, ground + 0.60f), new Vector2(0.58f, ground + 0.76f), new Vector2(0.3f, ground + 0.76f) }, 12, SteelDark);

            // Pole in two tapered sections, padded where skiers pass.
            const float armY = -0.98f;
            float mid = Mathf.Lerp(ground, armY, 0.55f);
            float stout = _cabins ? 0.09f : 0f; // cabins are heavy: thicker poles
            m.MinPixels = 1.1f;
            m.Tube(new Vector3(0f, ground + 0.5f, 0f), new Vector3(0f, mid, 0f), 0.40f + stout, 0.33f + stout, 12, Steel, caps: false);
            m.Tube(new Vector3(0f, mid, 0f), new Vector3(0f, armY + 0.1f, 0f), 0.32f + stout, 0.26f + stout, 12, Steel, caps: false);
            m.MinPixels = 0f;
            m.Turned(Vector3.zero, new[] { new Vector2(0.30f, mid - 0.09f), new Vector2(0.44f + stout, mid - 0.09f), new Vector2(0.44f + stout, mid + 0.09f), new Vector2(0.30f, mid + 0.09f) }, 12, SteelDark);
            m.Turned(Vector3.zero, new[] { new Vector2(0.44f, ground + 0.8f), new Vector2(0.56f, ground + 0.9f), new Vector2(0.55f, ground + 2.5f), new Vector2(0.36f + stout, ground + 2.6f) }, 12, _accent);
            m.Turned(Vector3.zero, new[] { new Vector2(0.565f, ground + 1.55f), new Vector2(0.56f, ground + 1.85f) }, 12, Snow);

            // Cross-arm: a box beam, deeper at the pole, with accent ends.
            m.Box(new Vector3(0f, armY, 0f), new Vector3(_gauge - 0.5f, 0.30f, 0.32f), Steel, 0.03f);
            m.Box(new Vector3(0f, armY - 0.06f, 0f), new Vector3(1.5f, 0.52f, 0.44f), Steel, 0.05f);
            m.Pillow(new Vector3(0f, armY + 0.2f, 0f), 1.3f, 0.42f, 0.14f, Snow);

            // Lifting frame over the rope.
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (half - 0.72f);
                m.Tube(new Vector3(x, armY + 0.1f, 0f), new Vector3(x, 1.05f, 0f), 0.075f, 0.065f, 6, Steel);
                m.Tube(new Vector3(x, 0.45f, 0f), new Vector3(x - side * 0.62f, 1.05f, 0f), 0.045f, 0.045f, 5, Steel);
            }

            m.Box(new Vector3(0f, 1.10f, 0f), new Vector3(_gauge + 0.5f, 0.15f, 0.17f), Steel, 0.02f);
            m.Pillow(new Vector3(0f, 1.17f, 0f), _gauge + 0.4f, 0.17f, 0.09f, Snow);

            int wheels = _cabins ? 10 : _enclosed ? 8 : 6;
            foreach (float side in new[] { -1f, 1f }) SheaveTrain(m, frame * Matrix4x4.TRS(new Vector3(side * half, 0f, 0f), Quaternion.Euler(-pitch, 0f, 0f), Vector3.one), wheels, side, under: true);
            foreach (float side in new[] { -1f, 1f }) Catwalk(m, frame * Matrix4x4.TRS(new Vector3(side * (half - 0.62f), -0.80f, 0f), Quaternion.Euler(-pitch, 0f, 0f), Vector3.one), side);
            m.Transform = frame;

            // Ladder up the back of the pole.
            for (float y = ground + 2.9f; y < armY - 0.2f; y += 0.42f)
                m.Box(new Vector3(0f, y, -0.52f), new Vector3(0.42f, 0.035f, 0.035f), SteelLight);
            foreach (float x in new[] { -0.21f, 0.21f })
                m.Box(new Vector3(x, (ground + 2.8f + armY) / 2f, -0.52f), new Vector3(0.04f, armY - ground - 2.8f, 0.05f), SteelLight);

            Add(Root.transform, "Tower " + tower.Number, m);
            TowerCount++;
        }

        /// <summary>A row of rubber-lined wheels the rope runs on (or is held down by), on rocking beams.</summary>
        void SheaveTrain(PropMeshBuilder m, Matrix4x4 place, int wheels, float side, bool under)
        {
            m.Transform = place;
            const float r = 0.20f, spacing = 0.47f;
            float s = under ? -1f : 1f;
            float y = s * (r + RopeRadius);
            float inside = -side * 0.16f; // beams run on the pole's side; chairs pass on the other
            for (int i = 0; i < wheels; i++)
            {
                float z = (i - (wheels - 1) / 2f) * spacing;
                m.Tube(new Vector3(-0.055f, y, z), new Vector3(0.055f, y, z), r, r, 12, Rubber);
                m.Tube(new Vector3(-0.065f, y, z), new Vector3(0.065f, y, z), r * 0.62f, r * 0.62f, 10, SteelLight);
            }

            for (int i = 0; i < wheels; i += 2)
            {
                float z = (i + 0.5f - (wheels - 1) / 2f) * spacing;
                m.Box(new Vector3(inside, y, z), new Vector3(0.07f, 0.13f, spacing + 0.26f), Steel, 0.015f);
                m.Box(new Vector3(inside, y + s * 0.16f, z), new Vector3(0.09f, 0.26f, 0.12f), SteelDark);
            }

            float length = (wheels - 1) * spacing;
            m.Box(new Vector3(inside * 1.15f, y + s * 0.34f, 0f), new Vector3(0.12f, 0.20f, length * 0.78f), _accent, 0.02f);
            m.Box(new Vector3(inside * 1.3f, y + s * 0.52f, 0f), new Vector3(0.24f, 0.26f, 0.42f), Steel, 0.02f);
        }

        static void Catwalk(PropMeshBuilder m, Matrix4x4 place, float side)
        {
            m.Transform = place;
            m.Box(Vector3.zero, new Vector3(0.42f, 0.05f, 3.3f), SteelLight);
            m.Pillow(new Vector3(0f, 0.02f, 0f), 0.36f, 3.1f, 0.07f, Snow);
            float rail = -side * 0.2f;
            foreach (float z in new[] { -1.6f, -0.55f, 0.55f, 1.6f })
                m.Box(new Vector3(rail, 0.42f, z), new Vector3(0.035f, 0.84f, 0.035f), SteelLight);
            m.Box(new Vector3(rail, 0.84f, 0f), new Vector3(0.04f, 0.04f, 3.24f), SteelLight);
            m.Box(new Vector3(rail, 0.45f, 0f), new Vector3(0.03f, 0.03f, 3.24f), SteelLight);
        }

        // ---- Stations ----

        void BuildStation(TerminalFootprint foot, TerminalEnd end)
        {
            bool lower = end == TerminalEnd.Lower;
            // Station space: origin at the bullwheel's center at rope height, +Z toward the line.
            var uphill = new Vector3((float)foot.DirectionEast, 0f, (float)foot.DirectionNorth);
            var toLine = lower ? uphill : -uphill;
            double ropeMeters = lower ? Line.LowerMeters : Line.UpperMeters;
            var place = Matrix4x4.TRS(World(foot.Center, ropeMeters), Quaternion.LookRotation(toLine, Vector3.up), Vector3.one);
            float Ground(float x, float z)
            {
                var p = place.MultiplyPoint3x4(new Vector3(x, 0f, z));
                var map = _frame.WorldToMap(new WorldPosition(p.x, p.y, p.z));
                return _query.TryGetHeight(new MapPoint(map.East, map.North), out double height) ? (float)(height - ropeMeters) : -(float)LiftDisplayLine.BoardingRopeMeters;
            }

            var root = new GameObject(lower ? "Lower station" : "Upper station") { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(Root.transform, false);
            root.transform.SetPositionAndRotation(place.GetColumn(3), place.rotation);

            var m = new PropMeshBuilder();
            if (_cabins) HallStation(m, lower ? 1f : -1f, Ground);
            else if (_enclosed) EnclosedStation(m, Ground);
            else
            {
                OpenStation(m, Ground);
                BuildWheel(root.transform);
            }

            // Up strand: right of uphill. The hut stands across from it, where nobody lines up or skis off.
            float up = lower ? 1f : -1f;
            if (!_cabins) Hut(m, new Vector3(-up * Mathf.Max(6.2f, _gauge / 2f + _carrierHalf + 1.7f), 0f, lower ? 1.6f : -1.0f), up, Ground);
            if (lower) LoadingArea(m, up * _gauge / 2f, Ground);
            Add(root.transform, "Station", m);
        }

        /// <summary>
        /// Fixed-grip station: the bullwheel lies open on one column leaning away from the pull of the rope, its drive on
        /// top; a slim mast at the mouth holds the rope down where it starts to climb.
        /// </summary>
        void OpenStation(PropMeshBuilder m, System.Func<float, float, float> ground)
        {
            const float mouth = OpenStationMeters;

            // The leaning column on its block, with a strut behind it.
            const float foot = 2.3f, back = -0.75f;
            float g = ground(0f, foot);
            Block(m, new Vector3(0f, g, foot), 1.7f, 2.0f);
            m.Tube(new Vector3(0f, g + 0.2f, foot), new Vector3(0f, -0.22f, 0f), 0.44f, 0.34f, 14, Steel, caps: false);
            m.Tube(new Vector3(0f, g + 0.42f, foot - 0.12f), new Vector3(0f, g + 0.72f, foot - 0.28f), 0.56f, 0.55f, 14, SteelDark);
            float gBack = ground(0f, back);
            Block(m, new Vector3(0f, gBack, back), 1.1f, 1.1f);
            m.Tube(new Vector3(0f, gBack + 0.2f, back), new Vector3(0f, -0.55f, 0.28f), 0.15f, 0.13f, 10, Steel, caps: false);
            m.Box(new Vector3(0f, -0.28f, 0.05f), new Vector3(1.0f, 0.20f, 1.2f), SteelDark, 0.04f);

            // Drive on the hub: gearbox and motor in the lift's color, a cap of snow.
            m.Tube(new Vector3(0f, 0.10f, 0f), new Vector3(0f, 0.42f, 0f), 0.46f, 0.42f, 16, SteelDark);
            m.Box(new Vector3(0f, 0.78f, 0.12f), new Vector3(1.10f, 0.78f, 1.55f), _accent, 0.13f);
            m.Box(new Vector3(0f, 0.70f, 0.12f), new Vector3(1.13f, 0.11f, 1.58f), Snow * 0.92f, 0.02f);
            foreach (float side in new[] { -1f, 1f })
            for (int k = 0; k < 3; k++)
                m.Box(new Vector3(side * 0.55f, 0.88f + 0.08f * k, 0.12f), new Vector3(0.04f, 0.035f, 0.9f), SteelDark);
            m.Tube(new Vector3(0f, 0.72f, 0.85f), new Vector3(0f, 0.72f, 1.55f), 0.27f, 0.27f, 12, SteelLight);
            m.Pillow(new Vector3(0f, 1.15f, 0.12f), 1.16f, 1.6f, 0.27f, Snow);

            // Mast at the mouth.
            float gm = ground(0f, mouth);
            Block(m, new Vector3(0f, gm, mouth), 1.0f, 1.0f);
            m.Tube(new Vector3(0f, gm + 0.2f, mouth), new Vector3(0f, 0.80f, mouth), 0.20f, 0.17f, 12, Steel, caps: false);
            m.Turned(new Vector3(0f, 0f, mouth), new[] { new Vector2(0.20f, gm + 0.5f), new Vector2(0.31f, gm + 0.58f), new Vector2(0.31f, gm + 1.9f), new Vector2(0.20f, gm + 1.98f) }, 12, _accent);
            m.Box(new Vector3(0f, 0.80f, mouth), new Vector3(_gauge - 0.3f, 0.22f, 0.26f), Steel, 0.03f);
            m.Pillow(new Vector3(0f, 0.90f, mouth), _gauge - 0.5f, 0.26f, 0.12f, Snow);
            foreach (float side in new[] { -1f, 1f }) SheaveTrain(m, Matrix4x4.Translate(new Vector3(side * _gauge / 2f, 0f, mouth)), 4, side, under: false);
            m.Transform = Matrix4x4.identity;
        }

        /// <summary>A concrete block in the snow with a drift on its top.</summary>
        static void Block(PropMeshBuilder m, Vector3 ground, float width, float depth)
        {
            m.Box(ground + Vector3.down * 0.45f, new Vector3(width, 1.5f, depth), Concrete, 0.07f);
            m.Pillow(ground + Vector3.up * 0.29f, width * 0.98f, depth * 0.98f, 0.13f, Snow);
        }

        /// <summary>Express station: a long glazed shell over the rope on two columns; the chairs circle under it.</summary>
        void EnclosedStation(PropMeshBuilder m, System.Func<float, float, float> ground)
        {
            const float mouth = EnclosedStationMeters;
            Column(m, 0f, 0.2f, 0.52f, 0.1f, ground);
            Column(m, 0f, mouth - 1.6f, 0.46f, 0.1f, ground);

            const float y0 = -0.10f, y1 = 2.75f;
            float w = _gauge / 2f + Mathf.Max(1.35f, _carrierHalf + 0.15f);
            var shell = new[]
            {
                new Vector2(w - 0.45f, y0), new Vector2(w - 0.08f, y0 + 0.16f), new Vector2(w, y0 + 0.50f), // belly
                new Vector2(w + 0.02f, y0 + 0.72f),                                                          // white line
                new Vector2(w - 0.02f, y0 + 1.02f),                                                          // color
                new Vector2(w - 0.24f, y0 + 1.80f),                                                          // glass
                new Vector2(w - 0.62f, y1 - 0.42f), new Vector2(w - 1.35f, y1 - 0.12f), new Vector2(w - 2.4f, y1),
            };
            Shell(m, shell, -_wheelRadius - 2.1f, mouth + 0.3f, 1.5f,
                i => i == 0 ? SteelDark : i == 2 ? Snow * 0.92f : i == 4 ? Glass : _accent, Glass);

            // Window posts.
            for (float z = -2.6f; z < mouth - 0.6f; z += 1.55f)
            foreach (float side in new[] { -1f, 1f })
                m.Box(new Vector3(side * (w - 0.12f), y0 + 1.41f, z), new Vector3(0.09f, 0.84f, 0.12f), _accent, 0f, Quaternion.Euler(0f, 0f, side * 15.8f));

            float length = mouth + _wheelRadius + 2.4f;
            m.Pillow(new Vector3(0f, y1 - 0.22f, (mouth - _wheelRadius - 1.8f) / 2f), 2f * w - 1.75f, length - 1.5f, 0.58f, Snow);
            Ends(m, w, y0, y1, -_wheelRadius - 2.1f, mouth + 0.3f);
        }

        /// <summary>
        /// Gondola station: a long hall roof over the cabins and the platforms beside them, on slanted timber legs, with
        /// a band of glass all round; under it a boarding deck on the up side (<paramref name="up"/> along X), and across from it
        /// the glazed control room, where nobody walks.
        /// </summary>
        void HallStation(PropMeshBuilder m, float up, System.Func<float, float, float> ground)
        {
            const float mouth = HallMeters;
            float back = -_wheelRadius - 2.3f;
            Column(m, 0f, 0.2f, 0.56f, 0.1f, ground);
            Column(m, 0f, mouth - 2.0f, 0.48f, 0.1f, ground);

            const float y0 = -0.10f, y1 = 3.15f;
            float w = _gauge / 2f + 2.15f;
            var shell = new[]
            {
                new Vector2(w - 0.55f, y0), new Vector2(w - 0.10f, y0 + 0.14f), new Vector2(w, y0 + 0.42f), // belly
                new Vector2(w + 0.02f, y0 + 0.62f),                                                         // white line
                new Vector2(w - 0.02f, y0 + 0.92f),                                                         // color
                new Vector2(w - 0.34f, y0 + 1.95f),                                                         // glass
                new Vector2(w - 0.70f, y1 - 0.52f), new Vector2(w - 1.60f, y1 - 0.16f), new Vector2(w - 2.9f, y1),
            };
            Shell(m, shell, back, mouth + 0.4f, 1.9f,
                i => i == 0 ? SteelDark : i == 2 ? Snow * 0.92f : i == 4 ? Glass : _accent, Glass);
            for (float z = back + 2.0f; z < mouth - 0.9f; z += 1.7f)
            foreach (float side in new[] { -1f, 1f })
                m.Box(new Vector3(side * (w - 0.17f), y0 + 1.435f, z), new Vector3(0.11f, 1.10f, 0.14f), _accent, 0f, Quaternion.Euler(0f, 0f, side * 17.3f));
            m.Pillow(new Vector3(0f, y1 - 0.26f, (mouth + 0.4f + back) / 2f), 2f * w - 2.0f, mouth - back - 1.4f, 0.70f, Snow);
            Ends(m, w, y0, y1, back, mouth + 0.4f);

            // Timber legs in pairs leaning together under the eaves; the way off the lift at 3 m stays free between them.
            foreach (float z in new[] { -2.6f, 0.4f, 6.6f })
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (w + 0.45f), g = ground(x, z);
                Block(m, new Vector3(x, g - 0.12f, z), 0.75f, 0.75f);
                foreach (float lean in new[] { -0.75f, 0.75f })
                    m.Tube(new Vector3(x, g + 0.1f, z), new Vector3(side * (w - 0.32f), y0 + 0.14f, z + lean), 0.13f, 0.11f, 8, Wood);
            }

            // Boarding deck: planks laid on the snow along the cabins' doors.
            float inner = _gauge / 2f + _carrierHalf + 0.10f;
            const float plank = 0.36f;
            int k = 0;
            for (float z = -1.6f; z < 6.0f; z += plank, k++)
            {
                float x = up * (inner + 0.72f);
                m.Box(new Vector3(x, ground(x, z) + 0.02f, z), new Vector3(1.44f, 0.16f, plank - 0.03f), k % 2 == 0 ? Wood : Color.Lerp(Wood, WoodDark, 0.35f), 0.015f);
            }

            // Edge line by the doors in the lift's color.
            for (float z = -1.4f; z < 5.8f; z += 1.2f)
            {
                float x = up * inner;
                m.Box(new Vector3(x, ground(x, z + 0.6f) + 0.03f, z + 0.6f), new Vector3(0.12f, 0.18f, 1.2f), _accent, 0.01f);
            }

            // Control room across from the deck: timber below, glass above, tucked under the roof.
            float cx = -up * (inner + 0.95f), low = Mathf.Min(ground(cx, 0f), ground(cx, 4f)), floor = Mathf.Max(ground(cx, 0f), ground(cx, 4f));
            m.Box(new Vector3(cx, (low - 0.4f + floor + 1.1f) / 2f, 2.3f), new Vector3(1.5f, floor - low + 1.5f, 3.4f), Wood, 0.05f);
            m.Box(new Vector3(cx, floor + 1.70f, 2.3f), new Vector3(1.42f, 1.25f, 3.3f), Glass, 0.03f);
            foreach (float z in new[] { 0.66f, 1.75f, 2.85f, 3.94f })
                m.Box(new Vector3(cx, floor + 1.70f, z), new Vector3(1.52f, 1.25f, 0.10f), WoodDark);
            m.Box(new Vector3(cx, floor + 2.40f, 2.3f), new Vector3(1.7f, 0.16f, 3.6f), _accent, 0.03f);
        }

        /// <summary>
        /// A hood along +Z from <paramref name="z0"/> to <paramref name="z1"/> with rounded ends. <paramref name="half"/> is
        /// the right half of its cross-section from the bottom edge up to the roof; <paramref name="color"/> colors each step of it.
        /// </summary>
        static void Shell(PropMeshBuilder m, Vector2[] half, float z0, float z1, float nose, System.Func<int, Color> color, Color ends)
        {
            int n = half.Length;
            float bottom = half[0].y;
            var rings = new List<Vector3[]>();
            void Ring(float z, float scale)
            {
                var ring = new Vector3[2 * n];
                for (int i = 0; i < n; i++)
                {
                    var p = new Vector2(half[i].x * scale, bottom + (half[i].y - bottom) * Mathf.Lerp(1f, scale, 0.6f));
                    ring[i] = new Vector3(p.x, p.y, z);
                    ring[2 * n - 1 - i] = new Vector3(-p.x, p.y, z);
                }

                rings.Add(ring);
            }

            var steps = new[] { (0f, 0.80f), (0.10f, 0.875f), (0.30f, 0.94f), (0.60f, 0.985f), (1f, 1f) };
            foreach (var (along, scale) in steps) Ring(z0 + nose * along, scale);
            for (int k = steps.Length - 1; k >= 0; k--) Ring(z1 - nose * steps[k].Item1, steps[k].Item2);
            m.Loft(rings, (_, i) => i < n - 1 ? color(i) : i == n - 1 ? color(n - 2) : i < 2 * n - 1 ? color(2 * n - 2 - i) : ends, ends);
        }

        /// <summary>
        /// The ends of a shell from <see cref="Shell"/>: a glazed gable with the white line carried round at the back, and at the
        /// mouth a panel between the two dark openings the chairs come and go through.
        /// </summary>
        void Ends(PropMeshBuilder m, float w, float y0, float y1, float back, float mouth)
        {
            float half = 0.8f * w, top = y0 + (y1 - y0) * 0.86f;
            m.Box(new Vector3(0f, y0 + 0.20f, back), new Vector3(2f * half - 0.5f, 0.36f, 0.10f), _accent, 0.02f);
            m.Box(new Vector3(0f, y0 + 0.47f, back), new Vector3(2f * half - 0.06f, 0.17f, 0.12f), Snow * 0.92f, 0.02f);
            for (int k = -2; k <= 2; k++)
            {
                float x = k * half * 0.36f, high = Mathf.Abs(k) == 2 ? Mathf.Lerp(y0, top, 0.80f) : top;
                m.Box(new Vector3(x, (y0 + 0.5f + high) / 2f, back), new Vector3(0.10f, high - y0 - 0.5f, 0.10f), _accent);
            }

            m.Box(new Vector3(0f, (y0 + 0.02f + top) / 2f, mouth), new Vector3(1.7f, top - y0 - 0.04f, 0.14f), _accent, 0.04f);
            m.Box(new Vector3(0f, y0 + 0.47f, mouth + 0.02f), new Vector3(1.72f, 0.17f, 0.14f), Snow * 0.92f, 0.02f);
            m.Box(new Vector3(0f, y0 + 1.40f, mouth + 0.03f), new Vector3(1.2f, 0.85f, 0.14f), Glass, 0.02f);
        }

        static void Column(PropMeshBuilder m, float x, float z, float radius, float top, System.Func<float, float, float> ground)
        {
            float g = ground(x, z);
            m.Turned(new Vector3(x, 0f, z), new[] { new Vector2(radius + 0.38f, g - 1.2f), new Vector2(radius + 0.38f, g + 0.28f), new Vector2(radius + 0.28f, g + 0.36f), new Vector2(radius - 0.05f, g + 0.36f) }, 14, Concrete);
            m.Turned(new Vector3(x, 0f, z), new[] { new Vector2(radius + 0.35f, g + 0.32f), new Vector2(radius + 0.26f, g + 0.44f), new Vector2(radius - 0.05f, g + 0.48f) }, 14, Snow);
            m.Tube(new Vector3(x, g + 0.3f, z), new Vector3(x, top, z), radius, radius * 0.92f, 14, Steel, caps: false);
        }

        /// <summary>The bullwheel: a flat disc with round openings, a grooved rim the rope lies in, and its hub.</summary>
        void BuildWheel(Transform station)
        {
            const int openings = 8;
            var wheel = new PropMeshBuilder();
            float r = _wheelRadius, inner = 0.42f, outer = r - 0.14f;
            wheel.Turned(Vector3.zero, new[] { new Vector2(outer, -0.11f), new Vector2(r + 0.05f, -0.11f), new Vector2(r - 0.03f, 0f), new Vector2(r + 0.05f, 0.11f), new Vector2(outer, 0.11f) }, 48, SteelDark);
            wheel.Perforated(inner, outer, 0.05f, openings, 0.60f * r, 0.205f * r, _accent);
            wheel.Tube(new Vector3(0f, -0.20f, 0f), new Vector3(0f, 0.16f, 0f), 0.52f, 0.52f, 18, SteelLight);
            var part = Add(station, "Bullwheel", wheel);
            part.localPosition = Vector3.zero;
            _wheels.Add(part);
        }

        /// <summary>The operator's hut: a log cabin with a snowed-in roof, its window toward the chairs (<paramref name="facing"/> along X).</summary>
        void Hut(PropMeshBuilder m, Vector3 at, float facing, System.Func<float, float, float> ground)
        {
            const float w = 2.5f, d = 3.0f;
            float floor = float.MinValue, low = float.MaxValue;
            foreach (float x in new[] { -w / 2f, w / 2f })
            foreach (float z in new[] { -d / 2f, d / 2f })
            {
                float g = ground(at.x + x, at.z + z);
                floor = Mathf.Max(floor, g);
                low = Mathf.Min(low, g);
            }

            floor += 0.12f;
            m.Transform = Matrix4x4.TRS(new Vector3(at.x, floor, at.z), Quaternion.Euler(0f, facing > 0f ? 90f : -90f, 0f), Vector3.one);
            // Hut space: +Z faces the chairs, X along the line.
            m.Box(new Vector3(0f, (low - floor - 0.3f) / 2f, 0f), new Vector3(d + 0.2f, floor - low + 0.3f, w + 0.2f), Concrete, 0.04f);
            const int logs = 8;
            const float log = 0.29f;
            for (int k = 0; k < logs; k++)
            {
                float y = (k + 0.5f) * log;
                m.Box(new Vector3(0f, y, 0f), new Vector3(d, log, w), k % 2 == 0 ? Wood : Color.Lerp(Wood, WoodDark, 0.35f), 0.07f);
            }

            float top = logs * log;
            foreach (float x in new[] { -1f, 1f })
            foreach (float z in new[] { -1f, 1f })
                m.Box(new Vector3(x * d / 2f, top / 2f, z * w / 2f), new Vector3(0.2f, top, 0.2f), WoodDark, 0.02f);

            // Wide window, door beside it, small window on the end.
            m.Box(new Vector3(-0.45f, 1.45f, w / 2f), new Vector3(1.55f, 0.98f, 0.10f), Snow * 0.85f, 0.02f);
            m.Box(new Vector3(-0.45f, 1.45f, w / 2f + 0.03f), new Vector3(1.38f, 0.80f, 0.10f), Glass);
            m.Box(new Vector3(0.92f, 1.02f, w / 2f), new Vector3(0.78f, 2.0f, 0.12f), _accent, 0.02f);
            m.Box(new Vector3(0.92f, 1.45f, w / 2f + 0.03f), new Vector3(0.42f, 0.55f, 0.10f), Glass);
            foreach (float x in new[] { -1f, 1f }) m.Box(new Vector3(x * d / 2f, 1.45f, 0f), new Vector3(0.12f, 0.75f, 0.95f), Glass);

            // Pitched roof along X: gables, two leaves, and a thick quilt of snow on each.
            const float pitch = 28f, eave = 0.42f;
            float rise = Mathf.Tan(pitch * Mathf.Deg2Rad) * w / 2f;
            foreach (float x in new[] { -1f, 1f })
                m.Face(new Vector3(x, 0f, 0f), WoodDark, new Vector3(x * d / 2f, top, -w / 2f), new Vector3(x * d / 2f, top + rise, 0f), new Vector3(x * d / 2f, top, w / 2f));
            float leaf = (w / 2f + eave) / Mathf.Cos(pitch * Mathf.Deg2Rad);
            var hut = m.Transform;
            foreach (float z in new[] { -1f, 1f })
            {
                var q = Quaternion.Euler(z * pitch, 0f, 0f);
                var ridge = new Vector3(0f, top + rise + 0.04f, 0f);
                m.Transform = hut * Matrix4x4.TRS(ridge, q, Vector3.one);
                m.Box(new Vector3(0f, 0.02f, z * leaf / 2f), new Vector3(d + 0.7f, 0.10f, leaf), WoodDark, 0.02f);
                m.Pillow(new Vector3(0f, 0.08f, z * (leaf / 2f - 0.04f)), d + 0.72f, leaf + 0.10f, 0.36f, Snow);
            }

            m.Transform = hut;
            m.Tube(new Vector3(0.9f, top + 0.3f, -0.55f), new Vector3(0.9f, top + rise + 1.0f, -0.55f), 0.09f, 0.09f, 8, SteelDark);
            m.Transform = Matrix4x4.identity;
        }

        /// <summary>Where riders line up and board: two boards in the snow and a wooden rail fence on either side of the line.</summary>
        void LoadingArea(PropMeshBuilder m, float strand, System.Func<float, float, float> ground)
        {
            // Cabins are boarded from their deck: no boards across their way.
            float lane = Mathf.Max(1.35f, _cabins ? 0f : _carrierHalf + 0.1f);
            if (!_cabins)
                foreach (float z in new[] { -4.2f, 2.0f })
                {
                    float y = ground(strand, z) + 0.05f;
                    m.Box(new Vector3(strand, y, z), new Vector3(2f * lane, 0.14f, 0.30f), _accent, 0.03f);
                }

            foreach (float x in new[] { strand - lane - 0.4f, strand + lane + 0.4f })
            {
                Vector3? previous = null;
                for (int k = 0; k < 4; k++)
                {
                    float z = -5.2f - 1.6f * k;
                    var foot = new Vector3(x, ground(x, z), z);
                    m.Tube(foot + Vector3.down * 0.4f, foot + Vector3.up * 1.12f, 0.075f, 0.065f, 7, WoodDark);
                    m.Tube(foot + Vector3.up * 1.10f, foot + Vector3.up * 1.18f, 0.085f, 0.05f, 7, Snow);
                    if (previous.HasValue)
                        foreach (float height in new[] { 0.50f, 0.92f })
                            m.Tube(previous.Value + Vector3.up * height, foot + Vector3.up * height, 0.05f, 0.05f, 6, Wood);
                    previous = foot;
                }
            }
        }

        // ---- Shared ----

        Vector3 World(MapPoint p, double elevation)
        {
            var w = _frame.MapToWorld(p, elevation);
            return new Vector3((float)w.X, (float)w.Y, (float)w.Z);
        }

        Transform Add(Transform parent, string name, PropMeshBuilder builder, ShadowCastingMode shadows = ShadowCastingMode.On)
        {
            var mesh = builder.ToMesh(name);
            _meshes.Add(mesh);
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = shadows;
            return go.transform;
        }
    }
}
