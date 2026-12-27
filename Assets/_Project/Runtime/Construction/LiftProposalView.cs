using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Placeholder preview of a lift proposal (Step 4.1): each terminal's footprint outlined on the ground
    /// (lower blue, upper orange; red while that terminal has an error), a ring at its center and an arrow
    /// pointing up the line, and a straight line between the terminals at chair height (green: no
    /// findings, amber: warnings, red: errors). The line is the proposed alignment, not a cable. A terminal
    /// still following the pointer is drawn fainter than a placed one. Step 4.2: stretches where the ground
    /// comes too close to the line are drawn red on the line, each with a red post from the crest up to
    /// the line. Step 4.3: when towers are placed the line runs from support to support over placeholder
    /// towers (a pole from the lowest footing corner to the line, a cross-arm, the footing outlined on the
    /// ground); the red stretches then only show while the towers cannot carry the line, and the part
    /// beyond the last tower is drawn red. Step 4.4: with a cable loop, the line is the closed loop itself
    /// (both strands with sag, through the cross-arm ends, and the half turns at the terminals). Step 4.5:
    /// each station is drawn turned to the line — corner posts and roof outline, the bullwheel circle — with
    /// its anchors as posts with a ring and a facing arrow on the ground (entry cyan, exit magenta, load and
    /// unload white). Step 4.6: chairs of the chosen preset hang along the loop (pooled mesh renderers, no
    /// colliders). Nothing here can be hit by picking. Art pass 2: a built lift stands as a <see cref="LiftModel"/>
    /// instead of these lines; its view carries the chairs only, hung from the model's drawn rope. D73: gondolas carry
    /// cabins, and the chairs of detachable lifts creep through their stations (<see cref="LiftDisplayPace"/>).
    /// </summary>
    public sealed class LiftProposalView
    {
        /// <summary>Height of the outlines above the ground and of the line above the terminals, meters.</summary>
        public const float OutlineLiftMeters = 0.5f;
        public const float LineHeightMeters = 8f;

        /// <summary>Clearance stretches drawn at most (the rest stay in the report and the panel).</summary>
        public const int MaxProblemsShown = 8;

        public static readonly Color LowerColor = new Color(0.15f, 0.45f, 0.95f, 1f);
        public static readonly Color UpperColor = new Color(1f, 0.55f, 0.10f, 1f);
        public static readonly Color ErrorColor = new Color(0.95f, 0.22f, 0.18f, 1f);
        public static readonly Color ValidColor = new Color(0.20f, 0.78f, 0.30f, 1f);
        public static readonly Color WarningColor = new Color(1f, 0.72f, 0.05f, 1f);
        public static readonly Color TowerColor = new Color(0.30f, 0.32f, 0.36f, 1f);
        public static readonly Color EntryColor = new Color(0.10f, 0.78f, 0.88f, 1f);
        public static readonly Color ExitColor = new Color(0.88f, 0.22f, 0.78f, 1f);
        public static readonly Color BoardingColor = new Color(0.97f, 0.97f, 0.97f, 1f);

        /// <summary>Height of an anchor post above the ground, meters.</summary>
        public const float AnchorPostMeters = 4f;

        public static Color AnchorColor(StationAnchorKind kind) =>
            kind == StationAnchorKind.Entry ? EntryColor : kind == StationAnchorKind.Exit ? ExitColor : BoardingColor;

        /// <summary>Cross-arm width of a placeholder tower when the profile has no gauge, meters (otherwise the gauge).</summary>
        public const float CrossArmMeters = 5f;

        /// <summary>Alpha of a terminal that only follows the pointer (not placed yet).</summary>
        public const float PreviewAlpha = 0.55f;

        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly Material _material;
        readonly Mesh _ring;
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
        readonly TerminalVisual _lower;
        readonly TerminalVisual _upper;
        readonly LineRenderer _line;
        readonly LineRenderer _lowerPost;
        readonly LineRenderer _upperPost;
        readonly List<Vector3> _buffer = new List<Vector3>();
        readonly List<LineRenderer> _problemLines = new List<LineRenderer>();
        readonly List<LineRenderer> _crestPosts = new List<LineRenderer>();
        readonly List<TowerVisual> _towers = new List<TowerVisual>();
        readonly LineRenderer _unsupported;
        readonly List<MeshRenderer> _chairs = new List<MeshRenderer>();
        readonly List<ChairPose> _poses = new List<ChairPose>();
        readonly Dictionary<int, Mesh> _chairMeshes = new Dictionary<int, Mesh>();
        readonly Dictionary<(string id, bool open), Mesh> _cabinMeshes = new Dictionary<(string id, bool open), Mesh>();
        readonly List<bool> _doorsOpen = new List<bool>();
        readonly LiftDisplayPace _pace;
        readonly Dictionary<int, Mesh> _riderMeshes = new Dictionary<int, Mesh>();
        readonly List<int> _riderCounts = new List<int>();
        GameObject _chairRoot;
        LiftChairSet _chairsShown;
        Material _chairMaterial;

        sealed class TowerVisual
        {
            public GameObject Root;
            public LineRenderer Pole;
            public LineRenderer Arm;
            public LineRenderer Footing;
        }

        sealed class TerminalVisual
        {
            public GameObject Root;
            public LineRenderer Outline;
            public LineRenderer Arrow;
            public GameObject Ring;
            public LineRenderer Roof;
            public LineRenderer[] Posts;
            public LineRenderer Bullwheel;
            public AnchorVisual[] Anchors;
        }

        sealed class AnchorVisual
        {
            public GameObject Root;
            public LineRenderer Post;
            public LineRenderer Arrow;
            public GameObject Ring;
            public StationAnchorKind Kind;
        }

        /// <summary>The view of a built lift: its model and chairs, no preview lines.</summary>
        public LiftProposalView(Transform parent, Material material, BuiltLift built, TerrainQuery query)
        {
            _material = material;
            Root = new GameObject(built.Name) { hideFlags = HideFlags.DontSave };
            Root.transform.SetParent(parent, false);
            Model = new LiftModel(Root.transform, material, built, query);
            _pace = LiftDisplayPace.For(built.Capacity, Model.StationMeters);
        }

        /// <summary>The proposal preview: lines over the ground.</summary>
        public LiftProposalView(Transform parent, Material material)
        {
            _material = material;
            _ring = PickMarkers.CreateRing(0.55f, 1f, 32);
            Root = new GameObject("Lift proposal preview") { hideFlags = HideFlags.DontSave };
            Root.transform.SetParent(parent, false);
            _lower = CreateTerminal("Lower terminal");
            _upper = CreateTerminal("Upper terminal");
            _line = CreateLine(Root.transform, "Alignment");
            _lowerPost = CreateLine(Root.transform, "Lower post");
            _upperPost = CreateLine(Root.transform, "Upper post");
            _unsupported = CreateLine(Root.transform, "Unsupported line");
        }

        public GameObject Root { get; }

        /// <summary>The lift's model; null for a proposal, which is drawn with lines. The line members below are for proposals only.</summary>
        public LiftModel Model { get; }

        public LineRenderer LowerOutline => _lower.Outline;
        public LineRenderer UpperOutline => _upper.Outline;
        public LineRenderer Line => _line;
        public bool LowerShown => _lower.Root.activeSelf && Root.activeSelf;
        public bool UpperShown => _upper.Root.activeSelf && Root.activeSelf;
        public bool LineShown => _line.gameObject.activeSelf && Root.activeSelf;

        /// <summary>Clearance stretches currently drawn (red segments with a crest post each).</summary>
        public int ProblemsShown { get; private set; }
        public IReadOnlyList<LineRenderer> ProblemLines => _problemLines;
        public IReadOnlyList<LineRenderer> CrestPosts => _crestPosts;

        /// <summary>Towers currently drawn, and their poles (bottom = lowest footing corner, top = line).</summary>
        public int TowersShown { get; private set; }
        public LineRenderer TowerPole(int i) => _towers[i].Pole;
        public LineRenderer TowerFooting(int i) => _towers[i].Footing;
        public LineRenderer UnsupportedLine => _unsupported;

        /// <summary>Chair renderers currently shown, in loop order.</summary>
        public int ChairsShown { get; private set; }
        public MeshRenderer Chair(int i) => _chairs[i];

        /// <summary>The chair mesh used for a seat count (built once).</summary>
        public Mesh ChairMesh(int seats)
        {
            if (!_chairMeshes.TryGetValue(seats, out var mesh) || mesh == null) _chairMeshes[seats] = mesh = ChairMeshFactory.Create(ChairLayout.For(seats));
            return mesh;
        }

        /// <summary>The mesh a preset's chairs or cabins are drawn with (built once); cabins open their doors at the platforms.</summary>
        public Mesh CarrierMesh(LiftPreset preset, bool doorsOpen = false)
        {
            if (preset.Carrier == LiftCarrier.Chair) return ChairMesh(preset.Seats);
            var key = (preset.Id, doorsOpen);
            if (!_cabinMeshes.TryGetValue(key, out var mesh) || mesh == null) _cabinMeshes[key] = mesh = CabinMeshFactory.Create(LiftModel.AccentOf(preset), doorsOpen);
            return mesh;
        }

        /// <summary>Whether cabin <paramref name="chair"/> is drawn with open doors: in a station of a built gondola.</summary>
        public bool DoorsOpen(int chair) => chair < _doorsOpen.Count && _doorsOpen[chair];

        /// <summary>Simulation time the chairs were last placed for (time-driven preview).</summary>
        public double ChairSeconds { get; private set; }

        /// <summary>Rope travel the chairs were last placed for.</summary>
        public double ChairTravel { get; private set; } = double.NaN;

        /// <summary>Riders drawn on each chair (by index), from the last <see cref="ShowChairsAtTravel"/>; empty without riders.</summary>
        public int RidersShown(int chair) => chair < _riderCounts.Count ? _riderCounts[chair] : 0;

        /// <summary>
        /// Shows chairs (or none with null) where they hang at simulation time <paramref name="seconds"/> with
        /// the rope always running (the proposal preview). <paramref name="material"/> must use the faceted
        /// vertex-color shader.
        /// </summary>
        public void ShowChairs(LiftChairSet set, Material material, MapFrame frame, double seconds = 0.0)
        {
            ChairSeconds = seconds;
            ShowChairsAtTravel(set, material, frame, set != null ? set.LineSpeedMetersPerSecond * seconds : 0.0, null);
        }

        /// <summary>
        /// Shows chairs where the rope's travel puts them (a built lift, Step 4.10), with
        /// <paramref name="riders"/>[i] riders drawn on chair i (null: no riders). Renderers and meshes change
        /// only when the set changes; positions whenever the travel does.
        /// </summary>
        public void ShowChairsAtTravel(LiftChairSet set, Material material, MapFrame frame, double travelMeters, IReadOnlyList<int> riders)
        {
            int n = set == null || material == null || !Root.activeSelf ? 0 : set.Count;
            if (_chairRoot == null)
            {
                _chairRoot = new GameObject("Chairs") { hideFlags = HideFlags.DontSave };
                _chairRoot.transform.SetParent(Root.transform, false);
            }

            bool rebuilt = !(ReferenceEquals(set, _chairsShown) && n == ChairsShown && ReferenceEquals(material, _chairMaterial));
            if (rebuilt)
            {
                _chairsShown = set;
                _chairMaterial = material;
                while (_chairs.Count < n)
                {
                    var go = new GameObject("Chair " + _chairs.Count) { hideFlags = HideFlags.DontSave };
                    go.transform.SetParent(_chairRoot.transform, false);
                    go.AddComponent<MeshFilter>();
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.receiveShadows = true;
                    _chairs.Add(mr);
                }

                var mesh = n > 0 ? CarrierMesh(set.Preset) : null;
                _doorsOpen.Clear();
                for (int i = 0; i < _chairs.Count; i++)
                {
                    var mr = _chairs[i];
                    bool show = i < n;
                    if (mr.gameObject.activeSelf != show) mr.gameObject.SetActive(show);
                    if (!show) continue;
                    mr.GetComponent<MeshFilter>().sharedMesh = mesh;
                    mr.sharedMaterial = material;
                }

                ChairsShown = n;
                ChairTravel = double.NaN;
            }

            if (n > 0) ShowRiders(set, material, n, riders);
            if (travelMeters == ChairTravel) return;
            ChairTravel = travelMeters;
            Model?.Turn(travelMeters);
            if (n == 0) return;
            bool doors = _pace != null && set.Preset.Carrier == LiftCarrier.Cabin;
            if (_pace == null) set.PosesAtTravel(travelMeters, _poses);
            for (int i = 0; i < n; i++)
            {
                var pose = _pace == null ? _poses[i] : set.PoseAtDistance(i, _pace.Drawn(set.DistanceAtTravel(i, travelMeters)));
                if (doors) ShowDoors(i, set.Preset, _pace.SlowAt(pose.DistanceMeters) > 0.95);
                var w = frame.MapToWorld(pose.Point, pose.GripElevationMeters - (Model != null ? Model.Line.DropAt(pose.Point) : 0.0));
                var facing = new Vector3((float)pose.HeadingEast, 0f, (float)pose.HeadingNorth);
                _chairs[i].transform.SetPositionAndRotation(new Vector3((float)w.X, (float)w.Y, (float)w.Z), Quaternion.LookRotation(facing, Vector3.up));
            }
        }

        void ShowDoors(int cabin, LiftPreset preset, bool open)
        {
            while (_doorsOpen.Count <= cabin) _doorsOpen.Add(false);
            if (_doorsOpen[cabin] == open) return;
            _doorsOpen[cabin] = open;
            _chairs[cabin].GetComponent<MeshFilter>().sharedMesh = CarrierMesh(preset, open);
        }

        void ShowRiders(LiftChairSet set, Material material, int n, IReadOnlyList<int> riders)
        {
            while (_riderCounts.Count < _chairs.Count) _riderCounts.Add(-1);
            for (int i = 0; i < n; i++)
            {
                int count = riders != null && i < riders.Count ? Mathf.Min(riders[i], set.Preset.Seats) : 0;
                if (_riderCounts[i] == count) continue;
                _riderCounts[i] = count;
                var chair = _chairs[i].transform;
                var holder = chair.childCount > 0 ? chair.GetChild(0) : null;
                if (holder == null)
                {
                    if (count == 0) continue;
                    var go = new GameObject("Riders") { hideFlags = HideFlags.DontSave };
                    go.transform.SetParent(chair, false);
                    go.AddComponent<MeshFilter>();
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    holder = go.transform;
                }

                holder.GetComponent<MeshRenderer>().sharedMaterial = material;
                holder.GetComponent<MeshFilter>().sharedMesh = RiderMesh(set.Preset, count);
                holder.gameObject.SetActive(count > 0);
            }
        }

        /// <summary>The rider mesh for a preset and riders aboard (built once; null for none).</summary>
        public Mesh RiderMesh(LiftPreset preset, int riders)
        {
            if (riders <= 0) return null;
            bool cabin = preset.Carrier == LiftCarrier.Cabin;
            int key = (preset.Seats * 64 + riders) * 2 + (cabin ? 1 : 0);
            if (!_riderMeshes.TryGetValue(key, out var mesh) || mesh == null)
                _riderMeshes[key] = mesh = cabin ? CabinMeshFactory.CreateRiders(preset.Seats, riders) : ChairMeshFactory.CreateRiders(ChairLayout.For(preset.Seats), riders);
            return mesh;
        }

        public bool UnsupportedShown => _unsupported.gameObject.activeSelf && Root.activeSelf;

        /// <summary>Colors last applied (for tests and captures).</summary>
        public Color LowerOutlineColor { get; private set; }
        public Color UpperOutlineColor { get; private set; }
        public Color LineColor { get; private set; }

        /// <summary>
        /// Shows a report: footprints, centers and the line. <paramref name="lowerPlaced"/> and
        /// <paramref name="upperPlaced"/> say which terminals are placed rather than following the pointer.
        /// </summary>
        public void Update(LiftPlacementReport report, bool lowerPlaced, bool upperPlaced, TerrainQuery query, Camera camera, bool visible)
        {
            if (Model != null) throw new System.InvalidOperationException("A built lift's view has no preview lines.");
            bool show = visible && report != null && query != null && camera != null && _material != null && (report.Lower.HasValue || report.Upper.HasValue);
            if (Root.activeSelf != show) Root.SetActive(show);
            if (!show) return;

            var frame = query.Field.Frame;
            float width = 0.5f;
            var cam = camera.transform.position;
            float nearest = float.MaxValue;
            if (report.Lower.HasValue) nearest = Mathf.Min(nearest, Vector3.Distance(cam, Ground(frame, query, report.Lower.Value.Center)));
            if (report.Upper.HasValue) nearest = Mathf.Min(nearest, Vector3.Distance(cam, Ground(frame, query, report.Upper.Value.Center)));
            if (nearest < float.MaxValue) width = Mathf.Clamp(nearest * 0.004f, 0.5f, 16f);

            ShowTerminal(_lower, report.Lower, report.HasErrorAt(TerminalEnd.Lower) ? ErrorColor : LowerColor, lowerPlaced, frame, query, camera, width);
            ShowTerminal(_upper, report.Upper, report.HasErrorAt(TerminalEnd.Upper) ? ErrorColor : UpperColor, upperPlaced, frame, query, camera, width);
            ShowStation(_lower, report.LowerStation, lowerPlaced, frame, query, camera, width);
            ShowStation(_upper, report.UpperStation, upperPlaced, frame, query, camera, width);
            LowerOutlineColor = report.HasErrorAt(TerminalEnd.Lower) ? ErrorColor : LowerColor;
            UpperOutlineColor = report.HasErrorAt(TerminalEnd.Upper) ? ErrorColor : UpperColor;

            bool line = report.Alignment.HasValue && report.Lower.HasValue && report.Upper.HasValue;
            SetActive(_line, line);
            SetActive(_lowerPost, line);
            SetActive(_upperPost, line);
            var plan = line ? report.Towers : null;
            ShowProblems(plan == null || !plan.IsComplete ? (line ? report.Profile : null) : null, frame, query, width, upperPlaced);
            ShowTowers(plan, frame, query, width, upperPlaced);
            if (!line)
            {
                SetActive(_unsupported, false);
                return;
            }

            var color = report.HasErrors ? ErrorColor : report.HasWarnings ? WarningColor : ValidColor;
            if (!upperPlaced) color.a = PreviewAlpha + 0.2f;
            LineColor = color;
            float height = report.Profile != null ? (float)report.Profile.Settings.TerminalLineHeightMeters : LineHeightMeters;
            var a = Ground(frame, query, report.Lower.Value.Center) + Vector3.up * height;
            var b = Ground(frame, query, report.Upper.Value.Center) + Vector3.up * height;
            SetPositions(_lowerPost, a - Vector3.up * height, a, color, width * 0.8f);
            SetPositions(_upperPost, b - Vector3.up * height, b, color, width * 0.8f);
            if (plan == null)
            {
                _line.loop = false;
                SetPositions(_line, a, b, color, width * 1.2f);
                SetActive(_unsupported, false);
                return;
            }

            if (report.Cable != null)
            {
                // The closed cable loop.
                _buffer.Clear();
                var loop = report.Cable.Points;
                for (int i = 0; i < loop.Count - 1; i++) _buffer.Add(World(frame, loop[i].Point, loop[i].ElevationMeters));
                _line.loop = true;
                _line.positionCount = _buffer.Count;
                _line.SetPositions(_buffer.ToArray());
                _line.widthMultiplier = width * 0.8f;
                Tint(_line, color);
                SetActive(_unsupported, false);
                return;
            }

            // The line over the towers; beyond the last support of an incomplete plan, red and straight to the upper terminal.
            _line.loop = false;
            _buffer.Clear();
            _buffer.Add(a);
            foreach (var t in plan.Towers) _buffer.Add(World(frame, t.Point, t.TopMeters));
            if (plan.IsComplete) _buffer.Add(b);
            _line.positionCount = _buffer.Count;
            _line.SetPositions(_buffer.ToArray());
            _line.widthMultiplier = width * 1.2f;
            Tint(_line, color);
            SetActive(_unsupported, !plan.IsComplete);
            if (!plan.IsComplete)
            {
                var red = ErrorColor;
                if (!upperPlaced) red.a = PreviewAlpha + 0.2f;
                SetPositions(_unsupported, _buffer[_buffer.Count - 1], b, red, width * 1.2f);
            }
        }

        void ShowTowers(LiftTowerPlan plan, MapFrame frame, TerrainQuery query, float width, bool placed)
        {
            int n = plan == null ? 0 : plan.Towers.Count;
            while (_towers.Count < n) _towers.Add(CreateTower(_towers.Count + 1));
            var color = TowerColor;
            if (!placed) color.a = PreviewAlpha + 0.2f;
            for (int i = 0; i < _towers.Count; i++)
            {
                var v = _towers[i];
                bool show = i < n;
                if (v.Root.activeSelf != show) v.Root.SetActive(show);
                if (!show) continue;
                var t = plan.Towers[i];
                var prof = plan.Profile.Samples;
                var first = prof[0].Point;
                var last = prof[prof.Count - 1].Point;
                double len = plan.Profile.LengthMeters;
                float de = (float)((last.East - first.East) / len), dn = (float)((last.North - first.North) / len);
                var across = new Vector3(dn, 0f, -de); // world x = east, z = north
                var top = World(frame, t.Point, t.TopMeters);
                SetPositions(v.Pole, World(frame, t.Point, t.FootingLowMeters), top, color, width * 0.9f);
                float arm = (float)plan.Profile.Settings.GaugeMeters;
                if (arm <= 0f) arm = CrossArmMeters;
                SetPositions(v.Arm, top - across * (arm / 2), top + across * (arm / 2), color, width * 0.7f);

                _buffer.Clear();
                foreach (var corner in plan.FootingCorners(t)) _buffer.Add(Ground(frame, query, corner) + Vector3.up * 0.3f);

                v.Footing.loop = true;
                v.Footing.positionCount = 4;
                v.Footing.SetPositions(_buffer.ToArray());
                v.Footing.widthMultiplier = width * 0.5f;
                Tint(v.Footing, color);
            }

            TowersShown = n;
        }

        static Vector3 World(MapFrame frame, MapPoint p, double elevation)
        {
            var w = frame.MapToWorld(p, elevation);
            return new Vector3((float)w.X, (float)w.Y, (float)w.Z);
        }

        TowerVisual CreateTower(int number)
        {
            var root = new GameObject("Tower " + number) { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(Root.transform, false);
            return new TowerVisual { Root = root, Pole = CreateLine(root.transform, "Pole"), Arm = CreateLine(root.transform, "Cross-arm"), Footing = CreateLine(root.transform, "Footing") };
        }

        /// <summary>Red segments on the line over each stretch lacking clearance, and a red post from its crest up to the line.</summary>
        void ShowProblems(LiftProfile profile, MapFrame frame, TerrainQuery query, float width, bool placed)
        {
            int n = profile == null ? 0 : Mathf.Min(profile.Problems.Count, MaxProblemsShown);
            while (_problemLines.Count < n)
            {
                _problemLines.Add(CreateLine(Root.transform, "Clearance stretch " + _problemLines.Count));
                _crestPosts.Add(CreateLine(Root.transform, "Clearance crest " + _crestPosts.Count));
            }

            var color = ErrorColor;
            if (!placed) color.a = PreviewAlpha + 0.2f;
            for (int i = 0; i < _problemLines.Count; i++)
            {
                bool show = i < n;
                SetActive(_problemLines[i], show);
                SetActive(_crestPosts[i], show);
                if (!show) continue;
                var p = profile.Problems[i];
                var start = LineAt(profile, frame, p.StartMeters);
                var end = LineAt(profile, frame, p.EndMeters);
                if ((end - start).sqrMagnitude < 0.25f) end = start + (end - start).normalized * 0.5f + Vector3.up * 0.01f;
                SetPositions(_problemLines[i], start, end, color, width * 1.8f);
                var crestTop = LineAt(profile, frame, p.CrestMeters);
                var w = frame.MapToWorld(p.CrestPoint, p.CrestGroundMeters);
                var crestGround = new Vector3((float)w.X, (float)w.Y, (float)w.Z);
                // Ground above the line: the post goes from the line up to the ground (the part the line cuts through).
                SetPositions(_crestPosts[i], crestGround, crestTop, color, width * 0.8f);
            }

            ProblemsShown = n;
        }

        /// <summary>World position of the straight line at horizontal distance <paramref name="d"/> from the lower terminal.</summary>
        static Vector3 LineAt(LiftProfile profile, MapFrame frame, double d)
        {
            var first = profile.Samples[0];
            var last = profile.Samples[profile.Samples.Count - 1];
            double t = profile.LengthMeters > 0.0 ? System.Math.Max(0.0, System.Math.Min(1.0, d / profile.LengthMeters)) : 0.0;
            var p = new MapPoint(first.Point.East + (last.Point.East - first.Point.East) * t, first.Point.North + (last.Point.North - first.Point.North) * t);
            var w = frame.MapToWorld(p, first.LineMeters + (last.LineMeters - first.LineMeters) * t);
            return new Vector3((float)w.X, (float)w.Y, (float)w.Z);
        }

        /// <summary>The station frame, bullwheel and anchors of one terminal (hidden without a station).</summary>
        void ShowStation(TerminalVisual v, LiftStation? station, bool placed, MapFrame frame, TerrainQuery query, Camera camera, float width)
        {
            bool show = station.HasValue && v.Root.activeSelf;
            SetActive(v.Roof, show);
            foreach (var p in v.Posts) SetActive(p, show);
            SetActive(v.Bullwheel, show);
            if (!show)
            {
                foreach (var a in v.Anchors) if (a.Root.activeSelf) a.Root.SetActive(false);
                return;
            }

            var st = station.Value;
            var frameColor = TowerColor;
            if (!placed) frameColor.a = PreviewAlpha;
            var corners = st.Footprint.Corners();
            _buffer.Clear();
            for (int i = 0; i < 4; i++)
            {
                var ground = Ground(frame, query, corners[i]);
                var roof = World(frame, corners[i], st.RoofMeters);
                SetPositions(v.Posts[i], ground, roof, frameColor, width * 0.6f);
                _buffer.Add(roof);
            }

            v.Roof.loop = true;
            v.Roof.positionCount = 4;
            v.Roof.SetPositions(_buffer.ToArray());
            v.Roof.widthMultiplier = width * 0.6f;
            Tint(v.Roof, frameColor);

            // Bullwheel: a full circle at the cable height around the station center.
            const int segments = 32;
            _buffer.Clear();
            for (int k = 0; k < segments; k++)
            {
                double a = 2 * System.Math.PI * k / segments;
                var p = new MapPoint(st.Center.East + st.BullwheelRadiusMeters * System.Math.Cos(a), st.Center.North + st.BullwheelRadiusMeters * System.Math.Sin(a));
                _buffer.Add(World(frame, p, st.BullwheelElevationMeters));
            }

            v.Bullwheel.loop = true;
            v.Bullwheel.positionCount = segments;
            v.Bullwheel.SetPositions(_buffer.ToArray());
            v.Bullwheel.widthMultiplier = width * 0.5f;
            Tint(v.Bullwheel, frameColor);

            var anchors = st.Anchors;
            for (int i = 0; i < v.Anchors.Length; i++)
            {
                var av = v.Anchors[i];
                bool on = i < anchors.Count;
                if (av.Root.activeSelf != on) av.Root.SetActive(on);
                if (!on) continue;
                var anchor = anchors[i];
                av.Kind = anchor.Kind;
                av.Root.name = anchor.Kind + " anchor";
                var color = AnchorColor(anchor.Kind);
                if (!placed) color.a = PreviewAlpha;
                var foot = World(frame, anchor.Point, anchor.GroundMeters) + Vector3.up * OutlineLiftMeters;
                SetPositions(av.Post, foot, foot + Vector3.up * AnchorPostMeters, color, width * 0.7f);
                var dir = new Vector3((float)anchor.FacingEast, 0f, (float)anchor.FacingNorth);
                var tip = foot + dir * 3f;
                var side = Vector3.Cross(Vector3.up, dir) * 0.8f;
                av.Arrow.positionCount = 5;
                av.Arrow.SetPositions(new[] { foot, tip, tip - dir * 1.1f + side, tip, tip - dir * 1.1f - side });
                av.Arrow.widthMultiplier = width * 0.6f;
                Tint(av.Arrow, color);
                float radius = Mathf.Max(PickMarkers.MinRadiusMeters * 0.6f, Vector3.Distance(camera.transform.position, foot) * PickMarkers.RadiusPerMeterOfDistance * 0.6f);
                av.Ring.transform.SetPositionAndRotation(foot, Quaternion.identity);
                av.Ring.transform.localScale = new Vector3(radius, radius, radius);
                _properties.SetColor(ColorId, color);
                av.Ring.GetComponent<MeshRenderer>().SetPropertyBlock(_properties);
            }
        }

        /// <summary>The post of a station anchor (bottom on the ground at the anchor, top 4 m up), or null when not shown.</summary>
        public LineRenderer AnchorPost(TerminalEnd end, StationAnchorKind kind)
        {
            var v = end == TerminalEnd.Lower ? _lower : _upper;
            foreach (var a in v.Anchors)
                if (a.Root.activeInHierarchy && a.Kind == kind) return a.Post;
            return null;
        }

        public LineRenderer StationRoof(TerminalEnd end) => (end == TerminalEnd.Lower ? _lower : _upper).Roof;
        public LineRenderer Bullwheel(TerminalEnd end) => (end == TerminalEnd.Lower ? _lower : _upper).Bullwheel;

        void ShowTerminal(TerminalVisual v, TerminalFootprint? foot, Color color, bool placed, MapFrame frame, TerrainQuery query, Camera camera, float width)
        {
            bool show = foot.HasValue;
            if (v.Root.activeSelf != show) v.Root.SetActive(show);
            if (!show) return;
            var f = foot.Value;
            if (!placed) color.a = PreviewAlpha;

            // Outline draped on the ground: each edge sampled every 2 m.
            _buffer.Clear();
            for (int e = 0; e < 4; e++)
            {
                var p = f.Corner(e);
                var q = f.Corner((e + 1) % 4);
                double len = System.Math.Sqrt((q.East - p.East) * (q.East - p.East) + (q.North - p.North) * (q.North - p.North));
                int steps = Mathf.Max(1, Mathf.CeilToInt((float)(len / 2.0)));
                for (int k = 0; k < steps; k++)
                    _buffer.Add(Ground(frame, query, new MapPoint(p.East + (q.East - p.East) * k / steps, p.North + (q.North - p.North) * k / steps)) + Vector3.up * OutlineLiftMeters);
            }

            v.Outline.loop = true;
            v.Outline.positionCount = _buffer.Count;
            v.Outline.SetPositions(_buffer.ToArray());
            v.Outline.widthMultiplier = width;
            Tint(v.Outline, color);

            // Arrow: center to beyond the front edge, pointing up the line.
            var center = Ground(frame, query, f.Center) + Vector3.up * OutlineLiftMeters;
            var tip = new MapPoint(f.Center.East + f.DirectionEast * f.LengthMeters, f.Center.North + f.DirectionNorth * f.LengthMeters);
            var tipW = Ground(frame, query, Clamp(frame, tip)) + Vector3.up * OutlineLiftMeters;
            var dir = (tipW - center);
            var side = Vector3.Cross(Vector3.up, dir.normalized) * (float)(f.WidthMeters * 0.2);
            var back = tipW - dir.normalized * (float)(f.LengthMeters * 0.35);
            v.Arrow.positionCount = 5;
            v.Arrow.SetPositions(new[] { center, tipW, back + side, tipW, back - side });
            v.Arrow.widthMultiplier = width;
            Tint(v.Arrow, color);

            float radius = Mathf.Max(PickMarkers.MinRadiusMeters, Vector3.Distance(camera.transform.position, center) * PickMarkers.RadiusPerMeterOfDistance);
            v.Ring.transform.SetPositionAndRotation(center, Quaternion.identity);
            v.Ring.transform.localScale = new Vector3(radius, radius, radius);
            _properties.SetColor(ColorId, color);
            v.Ring.GetComponent<MeshRenderer>().SetPropertyBlock(_properties);
        }

        static MapPoint Clamp(MapFrame frame, MapPoint p) =>
            new MapPoint(System.Math.Max(0.0, System.Math.Min(frame.SizeMeters, p.East)), System.Math.Max(0.0, System.Math.Min(frame.SizeMeters, p.North)));

        static Vector3 Ground(MapFrame frame, TerrainQuery query, MapPoint p)
        {
            var c = Clamp(frame, p);
            var w = frame.MapToWorld(p, query.HeightAt(c));
            return new Vector3((float)w.X, (float)w.Y, (float)w.Z);
        }

        void SetPositions(LineRenderer line, Vector3 a, Vector3 b, Color color, float width)
        {
            line.positionCount = 2;
            line.SetPosition(0, a);
            line.SetPosition(1, b);
            line.widthMultiplier = width;
            Tint(line, color);
        }

        void Tint(Renderer renderer, Color color)
        {
            _properties.SetColor(ColorId, color);
            renderer.SetPropertyBlock(_properties);
        }

        static void SetActive(Component c, bool active)
        {
            if (c.gameObject.activeSelf != active) c.gameObject.SetActive(active);
        }

        TerminalVisual CreateTerminal(string name)
        {
            var root = new GameObject(name) { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(Root.transform, false);
            var ring = new GameObject("Center") { hideFlags = HideFlags.DontSave };
            ring.transform.SetParent(root.transform, false);
            ring.AddComponent<MeshFilter>().sharedMesh = _ring;
            var mr = ring.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            var posts = new LineRenderer[4];
            for (int i = 0; i < 4; i++) posts[i] = CreateLine(root.transform, "Station post " + i);
            var anchors = new AnchorVisual[2];
            for (int i = 0; i < anchors.Length; i++)
            {
                var a = new GameObject("Anchor " + i) { hideFlags = HideFlags.DontSave };
                a.transform.SetParent(root.transform, false);
                var aring = new GameObject("Ring") { hideFlags = HideFlags.DontSave };
                aring.transform.SetParent(a.transform, false);
                aring.AddComponent<MeshFilter>().sharedMesh = _ring;
                var amr = aring.AddComponent<MeshRenderer>();
                amr.sharedMaterial = _material;
                amr.shadowCastingMode = ShadowCastingMode.Off;
                amr.receiveShadows = false;
                anchors[i] = new AnchorVisual { Root = a, Post = CreateLine(a.transform, "Post"), Arrow = CreateLine(a.transform, "Facing"), Ring = aring };
            }

            return new TerminalVisual
            {
                Root = root, Outline = CreateLine(root.transform, "Footprint"), Arrow = CreateLine(root.transform, "Direction"), Ring = ring,
                Roof = CreateLine(root.transform, "Station roof"), Posts = posts, Bullwheel = CreateLine(root.transform, "Bullwheel"), Anchors = anchors,
            };
        }

        LineRenderer CreateLine(Transform parent, string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = _material;
            line.alignment = LineAlignment.View;
            line.numCornerVertices = 2;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            return line;
        }

        public void Destroy()
        {
            foreach (var mesh in _chairMeshes.Values) Destroy(mesh);
            _chairMeshes.Clear();
            foreach (var mesh in _cabinMeshes.Values) Destroy(mesh);
            _cabinMeshes.Clear();
            foreach (var mesh in _riderMeshes.Values) Destroy(mesh);
            _riderMeshes.Clear();
            Model?.Destroy();
            Destroy(Root);
            Destroy(_ring);
        }

        static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
