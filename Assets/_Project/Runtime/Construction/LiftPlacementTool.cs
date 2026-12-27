using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using ChairliftCo.Runtime.Viewing;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Lift placement mode (Step 4.1): proposes a chairlift's lower and upper terminals. L toggles the mode
    /// (leaving the trail tool if it was on; T likewise leaves this mode). The lower terminal follows the
    /// pointer until a click places it; then the upper terminal follows the pointer, joined by the proposed
    /// line, until a second click places it. Drag a placed terminal to move it; Backspace/Delete removes the
    /// last placed terminal; Escape cancels a drag, then the proposal, then leaves the mode. Dragging empty
    /// terrain still pans the camera, and the camera keys, zoom and rotation keep working.
    /// </summary>
    /// <remarks>
    /// The proposal is plain data (<see cref="LiftProposal"/>) checked by <see cref="LiftPlacementCheck"/>
    /// every change: nothing in the world — trees, trails, money, terrain — changes, and leaving the mode
    /// discards it. A proposal with no errors is only "OK so far": clearance, towers and cost come later.
    /// While active the mode takes pointer input from <see cref="TerrainPickingMode"/>.
    /// </remarks>
    [DefaultExecutionOrder(200)]
    [AddComponentMenu("Chairlift & Co./Lift Placement Tool")]
    public sealed class LiftPlacementTool : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;
        [Tooltip("Camera used for picking; the main camera when empty.")]
        [SerializeField] Camera viewCamera;
        [Tooltip("Camera controls whose left-drag pan is held while a terminal is dragged (optional).")]
        [SerializeField] OrbitCameraController cameraController;
        [Tooltip("Inspection panel: blocks input under it and shows the proposal (optional).")]
        [SerializeField] TerrainInspectionPanel panel;
        [Tooltip("Inspection-style picking mode, paused while this mode is active (optional).")]
        [SerializeField] TerrainPickingMode picking;
        [Tooltip("Trail tool: its built trails are checked against the terminals, and the two tools take turns (optional).")]
        [SerializeField] TrailDrawingTool trailTool;
        [Tooltip("Marker material (ChairliftCo/Pick Marker). Created at runtime from the shader when empty.")]
        [SerializeField] Material markerMaterial;
        [Tooltip("Chair material (ChairliftCo/Faceted Vertex Color, e.g. the conifer material). Created at runtime from the shader when empty.")]
        [SerializeField] Material chairMaterial;
        [Tooltip("Simulation clock that carries the chairs round the loop; without one they stand still.")]
        [SerializeField] SimulationClockDriver clock;
        [SerializeField, Min(0f)] float clickSlopPixels = 6f;
        [Tooltip("How close (pixels) the pointer must be to a terminal center to grab it.")]
        [SerializeField, Min(1f)] float grabRadiusPixels = 14f;

        readonly HoverTracker _hover = new HoverTracker();
        readonly LiftPlacementSettings _settings = new LiftPlacementSettings();
        ClickTracker _click;
        TerrainQuery _query;
        ForestView _forest;
        PickMarkers _markers;
        LiftProposalView _view;
        Material _ownMarkerMaterial;
        Material _ownChairMaterial;
        LiftPreset _preset = LiftPreset.FixedQuad;
        LiftChairSet _chairs;
        LiftCapacity _capacity;
        bool _pickingWasEnabled;

        TerminalEnd? _drag;
        bool _dragEngaged;
        Vector2 _dragStart;
        MapPoint _dragOriginal;

        LiftPlacementReport _report;
        int _reportVersion = -1;
        LiftProposal _reportProposal;
        MapPoint? _reportCandidate;
        int _reportTrailCount = -1;

        public TerrainView Terrain { get => terrain; set => terrain = value; }
        public Camera ViewCamera { get => viewCamera; set => viewCamera = value; }
        public OrbitCameraController CameraController { get => cameraController; set => cameraController = value; }
        public TerrainInspectionPanel Panel { get => panel; set => panel = value; }
        public TerrainPickingMode Picking { get => picking; set => picking = value; }
        public TrailDrawingTool TrailTool { get => trailTool; set => trailTool = value; }
        public Material MarkerMaterial { get => markerMaterial; set => markerMaterial = value; }
        public float ClickSlopPixels { get => clickSlopPixels; set => clickSlopPixels = Mathf.Max(0f, value); }

        /// <summary>Terminal sizes and limits (proposed defaults).</summary>
        public LiftPlacementSettings Settings => _settings;

        public Material ChairMaterial { get => chairMaterial; set => chairMaterial = value; }

        public SimulationClockDriver Clock { get => clock; set => clock = value; }

        /// <summary>
        /// Simulation time the chairs are drawn at (Step 4.7): the clock's elapsed time plus the fraction of
        /// the next tick already banked, so motion is smooth between fixed ticks; 0 without a clock.
        /// </summary>
        public double CirculationSeconds
        {
            get
            {
                if (clock == null) return 0.0;
                var c = clock.Clock;
                return c.ElapsedSeconds + c.InterpolationAlpha * c.TickDurationSeconds;
            }
        }

        /// <summary>The lift model being proposed (Step 4.6); C cycles through the design's presets.</summary>
        public LiftPreset Preset
        {
            get => _preset;
            set
            {
                if (value == null || ReferenceEquals(value, _preset)) return;
                _preset = value;
                _chairs = null;
                PresetChanged?.Invoke(this);
            }
        }

        public event Action<LiftPlacementTool> PresetChanged;

        /// <summary>Selects the next preset in table order (Double → Fixed quad → Express quad → Double).</summary>
        public void CyclePreset()
        {
            var all = LiftPreset.All;
            int i = 0;
            for (int k = 0; k < all.Count; k++) if (ReferenceEquals(all[k], _preset)) i = k;
            Preset = all[(i + 1) % all.Count];
        }

        /// <summary>Chairs of the current preset spread over the proposal's cable loop; null without a loop.</summary>
        public LiftChairSet Chairs
        {
            get
            {
                var cable = Report?.Cable;
                if (cable == null) return _chairs = null;
                if (_chairs == null || !ReferenceEquals(_chairs.Loop, cable) || !ReferenceEquals(_chairs.Preset, _preset)) _chairs = LiftChairSet.Place(cable, _preset);
                return _chairs;
            }
        }

        /// <summary>Dispatch, ride and capacity of the current chairs (Step 4.8); null without a loop.</summary>
        public LiftCapacity Capacity
        {
            get
            {
                var set = Chairs;
                if (set == null) return _capacity = null;
                if (_capacity == null || !ReferenceEquals(_capacity.Chairs, set)) _capacity = LiftCapacity.For(set, Report.LowerStation, Report.UpperStation);
                return _capacity;
            }
        }

        public bool IsActive { get; private set; }

        /// <summary>The lift being proposed; null while inactive or without terrain.</summary>
        public LiftProposal Proposal { get; private set; }

        /// <summary>The terrain under the pointer.</summary>
        public TerrainPick Hover => _hover.Pick;

        /// <summary>The placed terminal under the pointer (or being dragged); null if none.</summary>
        public TerminalEnd? HoveredTerminal { get; private set; }

        public bool IsDragging => _drag.HasValue;

        /// <summary>
        /// Where the next terminal would go: the pointer's terrain point while a terminal is still to be
        /// placed and the pointer is on the terrain (not over a placed terminal); null otherwise.
        /// </summary>
        public MapPoint? Candidate =>
            Proposal != null && Proposal.Next.HasValue && !HoveredTerminal.HasValue && _hover.Pick.IsValid ? _hover.Pick.Point : (MapPoint?)null;

        /// <summary>
        /// Checks of the proposal with the candidate standing in for the terminal not yet placed; null
        /// without a proposal or anything to show.
        /// </summary>
        public LiftPlacementReport Report
        {
            get
            {
                if (Proposal == null || _query == null) return null;
                var candidate = Candidate;
                int trails = Network != null ? Network.Count : 0;
                if (_report == null || !ReferenceEquals(Proposal, _reportProposal) || Proposal.Version != _reportVersion || !Equals(candidate, _reportCandidate) || trails != _reportTrailCount)
                {
                    MapPoint? lower = Proposal.HasLower ? Proposal.Lower : candidate;
                    MapPoint? upper = Proposal.HasUpper ? Proposal.Upper : Proposal.HasLower ? candidate : null;
                    _report = lower.HasValue || upper.HasValue
                        ? LiftPlacementCheck.Check(lower, upper, _query, _forest != null ? _forest.Exclusions : null, _forest != null ? _forest.StarterSites : null, Network, _settings)
                        : null;
                    _reportProposal = Proposal;
                    _reportVersion = Proposal.Version;
                    _reportCandidate = candidate;
                    _reportTrailCount = trails;
                }

                return _report;
            }
        }

        public LiftProposalView View => _view;
        public PickMarkers Markers => _markers;

        /// <summary>Raised when the proposal's terminals change.</summary>
        public event Action<LiftPlacementTool> ProposalChanged;

        TrailNetwork Network => TrailToolResolved != null ? TrailToolResolved.Network : null;
        TrailDrawingTool TrailToolResolved => trailTool != null ? trailTool : GetComponent<TrailDrawingTool>();
        Camera ActiveCamera => viewCamera != null ? viewCamera : Camera.main;

        void LateUpdate()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.lKey.wasPressedThisFrame && Application.isFocused && !UiFocus.IsTyping)
            {
                if (IsActive) Deactivate();
                else Activate();
            }

            if (!IsActive) return;
            if (keyboard != null && keyboard.cKey.wasPressedThisFrame && Application.isFocused && !UiFocus.IsTyping) CyclePreset();
            Step(PointerInput.Read(ActiveCamera, panel));
            UpdateVisuals();
        }

        void OnDisable()
        {
            Deactivate();
            DestroyVisuals();
        }

        void OnDestroy() => DestroyVisuals();

        /// <summary>Enters the mode with an empty proposal, leaving the trail tool first.</summary>
        public void Activate()
        {
            if (IsActive) return;
            var trails = TrailToolResolved;
            if (trails != null && trails.IsActive) trails.Deactivate(); // restores picking before we pause it
            IsActive = true;
            if (picking != null)
            {
                _pickingWasEnabled = picking.enabled;
                picking.ClearSelection();
                picking.enabled = false;
            }

            _query = null;
            _hover.Invalidate();
        }

        /// <summary>Leaves the mode, discarding the proposal (nothing else was changed by it) and its preview.</summary>
        public void Deactivate()
        {
            if (!IsActive) return;
            EndDrag(restore: true);
            _click.Cancel();
            SetProposal(null);
            _query = null;
            HoveredTerminal = null;
            _hover.Reset();
            IsActive = false;
            if (picking != null && _pickingWasEnabled) picking.enabled = true;
            DestroyVisuals(); // no preview objects outlive the mode
        }

        /// <summary>Applies one frame of pointer input while the mode is active.</summary>
        public void Step(in PointerFrame frame)
        {
            if (!IsActive) return;
            var camera = ActiveCamera;
            var query = terrain != null ? terrain.Query : null;
            if (!ReferenceEquals(query, _query) || Proposal == null && query != null)
            {
                EndDrag(restore: false);
                _click.Cancel();
                _query = query;
                _forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
                SetProposal(query != null ? new LiftProposal(query.Field.Frame) : null);
                _hover.Invalidate();
            }

            if (Proposal == null) return;

            if (frame.Cancel)
            {
                if (IsDragging) EndDrag(restore: true);
                else if (!Proposal.IsEmpty) Change(() => Proposal.Clear());
                else
                {
                    Deactivate();
                    return;
                }
            }

            if (frame.Undo && !IsDragging) Change(() => Proposal.RemoveLast());

            _hover.Update(frame, terrain, camera, _forest != null ? _forest.Exclusions : null);
            HoveredTerminal = IsDragging ? _drag : FindTerminalUnder(frame, camera);

            if (frame.PrimaryPressed)
            {
                if (HoveredTerminal.HasValue && frame.HasPointer && !frame.OverUi && !frame.CameraModifier) BeginDrag(HoveredTerminal.Value, frame.Position);
                else _click.Press(frame);
            }
            else
            {
                _click.Track(frame);
            }

            if (IsDragging && frame.HasPointer)
            {
                if (!_dragEngaged && Vector2.Distance(frame.Position, _dragStart) > clickSlopPixels) _dragEngaged = true;
                var pick = _hover.Pick;
                if (_dragEngaged && pick.IsValid) Change(() => Proposal.Move(_drag.Value, pick.Point));
            }

            if (frame.PrimaryReleased)
            {
                if (IsDragging) EndDrag(restore: false);
                else if (_click.Release(frame, clickSlopPixels) && _hover.Pick.IsValid && Proposal.Next.HasValue)
                {
                    var point = _hover.Pick.Point;
                    Change(() => Proposal.Place(point));
                }
            }
        }

        /// <summary>Places the hover marker and the proposal preview.</summary>
        public void UpdateVisuals()
        {
            if (!enabled || !gameObject.activeInHierarchy) return;
            var camera = ActiveCamera;
            if (IsActive && _markers == null)
            {
                var material = markerMaterial;
                if (material == null)
                {
                    if (_ownMarkerMaterial == null)
                    {
                        var shader = Shader.Find(PickMarkers.ShaderName);
                        if (shader != null) _ownMarkerMaterial = new Material(shader) { name = "Lift marker (runtime)", hideFlags = HideFlags.DontSave };
                    }

                    material = _ownMarkerMaterial;
                }

                _markers = new PickMarkers(transform, material);
            }

            if (IsActive && _view == null && _markers != null) _view = new LiftProposalView(transform, _markers.Material);

            // The hover ring only shows once both terminals are placed (before that the candidate terminal is the cursor).
            bool ring = IsActive && Proposal != null && Proposal.IsComplete && !HoveredTerminal.HasValue;
            _markers?.Update(camera, ring ? _hover.Pick : TerrainPick.Invalid(PickFailure.Miss), TerrainPick.Invalid(PickFailure.Miss), IsActive);
            _view?.Update(Report, Proposal != null && Proposal.HasLower, Proposal != null && Proposal.HasUpper, _query, camera, IsActive);
            if (_view != null && _query != null) _view.ShowChairs(IsActive ? Chairs : null, ChairMaterialResolved, _query.Field.Frame, CirculationSeconds);
        }

        public void DestroyVisuals()
        {
            _markers?.Destroy();
            _markers = null;
            _view?.Destroy();
            _view = null;
            if (_chart != null)
            {
                if (Application.isPlaying) Destroy(_chart);
                else DestroyImmediate(_chart);
                _chart = null;
                _chartFor = null;
            }
            if (_ownMarkerMaterial != null)
            {
                if (Application.isPlaying) Destroy(_ownMarkerMaterial);
                else DestroyImmediate(_ownMarkerMaterial);
                _ownMarkerMaterial = null;
            }

            if (_ownChairMaterial != null)
            {
                if (Application.isPlaying) Destroy(_ownChairMaterial);
                else DestroyImmediate(_ownChairMaterial);
                _ownChairMaterial = null;
            }
        }

        // ---- Panel lines ----

        public const string HintLine = "          click place lower, then upper · drag a terminal to move it · C chair model · Backspace undo · Esc cancel · L exit";

        Material ChairMaterialResolved
        {
            get
            {
                if (chairMaterial != null) return chairMaterial;
                if (_ownChairMaterial == null)
                {
                    var shader = Shader.Find(ChairMeshFactory.ShaderName);
                    if (shader != null) _ownChairMaterial = new Material(shader) { name = "Chair (runtime)", hideFlags = HideFlags.DontSave, enableInstancing = true };
                }

                return _ownChairMaterial;
            }
        }

        /// <summary>"Chairs    Fixed quad · 4 seats · 2.5 m/s · one every 6 s · 15.0 m apart · 87 chairs (348 seats) · lap 8:44  [C]"; the model alone without a loop.</summary>
        public string ChairsLine()
        {
            if (!IsActive) return "";
            var c = CultureInfo.InvariantCulture;
            var p = _preset;
            string model = string.Format(c, "Chairs    {0} · {1} seats · {2:0.0} m/s · one every {3:0} s · {4:0.0} m apart", p.Name, p.Seats, p.LineSpeedMetersPerSecond, p.DispatchIntervalSeconds, p.ChairSpacingMeters);
            var set = Chairs;
            if (set == null) return model + "  [C]";
            int lap = (int)Math.Round(set.LapSeconds);
            return model + string.Format(c, " · {0} chairs ({1} seats) · lap {2}:{3:00}  [C]", set.Count, set.SeatCount, lap / 60, lap % 60);
        }

        /// <summary>
        /// "Capacity  2,400 riders/h ideal (4 seats × 3,600 / 6 s) · ride 4:16 at 2.48 m/s · 171 riders aboard when full";
        /// the ideal alone without a loop.
        /// </summary>
        public string CapacityLine()
        {
            if (!IsActive) return "";
            var c = CultureInfo.InvariantCulture;
            var p = _preset;
            string ideal = string.Format(c, "Capacity  {0:#,0} riders/h ideal ({1} seats × 3,600 / {2:0.#} s)", p.IdealRidersPerHour, p.Seats, p.DispatchIntervalSeconds);
            var cap = Capacity;
            if (cap == null) return ideal;
            int ride = (int)Math.Round(cap.RideSeconds);
            return ideal + string.Format(c, " · ride {0}:{1:00} at {2:0.00} m/s · {3:0} riders aboard when full", ride / 60, ride % 60, cap.Chairs.LineSpeedMetersPerSecond, cap.RidersAboardWhenFull);
        }

        public string StatusLine()
        {
            if (!IsActive) return "Lift      mode off  [L]";
            if (Proposal == null) return "Lift      no terrain";
            var report = Report;
            string next = Proposal.Next == TerminalEnd.Lower ? "click to place the lower terminal"
                : Proposal.Next == TerminalEnd.Upper ? "click to place the upper terminal"
                : IsDragging ? "moving the " + (_drag == TerminalEnd.Lower ? "lower" : "upper") + " terminal"
                : "proposal placed";
            string verdict = report == null ? ""
                : report.HasErrors ? " · not valid: " + report.FirstError.Value.Message
                : Proposal.IsComplete ? " · OK so far (cost comes in a later step)" : "";
            return "Lift      " + next + verdict;
        }

        /// <summary>Preliminary metrics of the line (placed or following the pointer); empty without two terminals.</summary>
        public string MetricsLine()
        {
            var a = Report?.Alignment;
            return a.HasValue ? DescribeAlignment(a.Value) : "";
        }

        /// <summary>
        /// "Clearance clear · lowest 8.0 m above ground" or "Clearance 1 stretch short · worst: ground 51.6 m above the line at 388 m";
        /// empty without a profile.
        /// </summary>
        public string ProfileLine()
        {
            var profile = Report?.Profile;
            return profile == null ? "" : DescribeProfile(profile);
        }

        /// <summary>Profile chart size in pixels.</summary>
        public const int ChartWidth = 420, ChartHeight = 90;

        Texture2D _chart;
        LiftPlacementReport _chartFor;

        /// <summary>The ground profile of the current proposal as a small texture (redrawn when the report changes); null without a profile.</summary>
        public Texture2D ProfileChart
        {
            get
            {
                var report = Report;
                if (report?.Profile == null) return null;
                if (_chart == null) _chart = new Texture2D(ChartWidth, ChartHeight, TextureFormat.RGBA32, false) { name = "Lift profile (runtime)", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
                if (!ReferenceEquals(_chartFor, report))
                {
                    var color = report.HasErrors ? LiftProposalView.ErrorColor : report.HasWarnings ? LiftProposalView.WarningColor : LiftProposalView.ValidColor;
                    LiftProfileChart.Draw(_chart, report.Profile, color, report.Towers);
                    _chartFor = report;
                }

                return _chart;
            }
        }

        public static string DescribeProfile(LiftProfile profile)
        {
            var c = CultureInfo.InvariantCulture;
            if (profile.IsClear)
                return string.Format(c, "Clearance clear · lowest {0:0.0} m above ground (straight line, no sag)", profile.LowestClearanceMeters);
            ClearanceProblem worst = profile.Problems[0];
            foreach (var p in profile.Problems) if (p.ShortfallMeters > worst.ShortfallMeters) worst = p;
            string what = worst.GroundAboveLine
                ? string.Format(c, "ground {0:0.0} m above the line", -worst.LowestClearanceMeters)
                : string.Format(c, "{0:0.0} m of {1:0.0} m", worst.LowestClearanceMeters, worst.RequiredAtCrestMeters);
            int n = profile.Problems.Count;
            return string.Format(c, "Clearance straight line: {0} stretch{1} short · worst: {2} at {3:0} m", n, n == 1 ? "" : "es", what, worst.CrestMeters);
        }

        /// <summary>"Towers    5 · longest span 99 m (max 100) · tallest 20.0 m (8–20 m)" or why towers cannot carry the line; empty without a plan.</summary>
        public string TowersLine()
        {
            var plan = Report?.Towers;
            return plan == null ? "" : DescribeTowers(plan);
        }

        /// <summary>"Cable     loop 1,012 m · up 499 m · down 499 m · 2 × 180° turns, r 2.5 m · sag up to 2.0 m"; empty without a loop.</summary>
        public string CableLine()
        {
            var cable = Report?.Cable;
            return cable == null ? "" : DescribeCable(cable);
        }

        public static string DescribeCable(LiftCableLoop cable) => string.Format(CultureInfo.InvariantCulture,
            "Cable     loop {0:#,0} m · up {1:0} m · down {2:0} m · 2 × 180° turns, r {3:0.0} m · sag up to {4:0.0} m · closed",
            cable.LengthMeters, cable.UpStrandMeters, cable.DownStrandMeters, cable.BullwheelRadiusMeters, cable.MaxSagMeters);

        /// <summary>"Stations  lower faces 7° (entry → load) · upper faces 187° (unload → exit to the 97° side)"; empty without a station.</summary>
        public string StationsLine()
        {
            var r = Report;
            if (r == null || !r.LowerStation.HasValue && !r.UpperStation.HasValue) return "";
            return DescribeStations(r.LowerStation, r.UpperStation);
        }

        public static string DescribeStations(LiftStation? lower, LiftStation? upper)
        {
            var c = CultureInfo.InvariantCulture;
            var parts = new List<string>();
            if (lower.HasValue) parts.Add(string.Format(c, "lower faces {0}° (entry behind → load under the up strand)", Compass(lower.Value.FacingDegrees)));
            if (upper.HasValue)
            {
                var exit = upper.Value.Find(StationAnchorKind.Exit);
                parts.Add(string.Format(c, "upper faces {0}° (unload → exit toward {1}°)", Compass(upper.Value.FacingDegrees), Compass(exit.HasValue ? exit.Value.FacingDegrees : 0.0)));
            }

            return "Stations  " + string.Join(" · ", parts);
        }

        /// <summary>A bearing rounded to whole degrees, 0–359.</summary>
        static int Compass(double degrees) => ((int)Math.Round(degrees) % 360 + 360) % 360;

        public static string DescribeTowers(LiftTowerPlan plan)
        {
            var c = CultureInfo.InvariantCulture;
            var s = plan.Settings;
            if (!plan.IsComplete) return "Towers    cannot carry the line: " + plan.FailureReason;
            return string.Format(c, "Towers    {0} · longest span {1:0.0} m (max {2:0}) · tallest {3:0.0} m ({4:0}–{5:0} m) · cable kept {6:0} m above ground",
                plan.Towers.Count, plan.LongestSpanMeters, s.MaxSpanMeters, plan.TallestTowerMeters, s.MinTowerHeightMeters, s.MaxTowerHeightMeters, plan.Profile.Settings.MinimumClearanceMeters);
        }

        /// <summary>Errors and warnings (most important first), one per line; info lines after them.</summary>
        public List<string> IssueLines()
        {
            var lines = new List<string>();
            var report = Report;
            if (report == null) return lines;
            foreach (var severity in new[] { LiftIssueSeverity.Error, LiftIssueSeverity.Warning, LiftIssueSeverity.Info })
                foreach (var issue in report.Issues)
                    if (issue.Severity == severity)
                        lines.Add((severity == LiftIssueSeverity.Error ? "  ✖ " : severity == LiftIssueSeverity.Warning ? "  ! " : "  · ") + issue.Message);
            return lines;
        }

        /// <summary>"Line      lower 427 m → upper 649 m · rise 222 m · horizontal 600 m · straight 640 m (preliminary) · 20.3°".</summary>
        public static string DescribeAlignment(LiftAlignment a) => string.Format(CultureInfo.InvariantCulture,
            "Line      lower {0:0} m → upper {1:0} m · rise {2:0.0} m · horizontal {3:0} m · straight {4:0} m (preliminary, not cable) · {5:0.0}° average",
            a.LowerElevationMeters, a.UpperElevationMeters, a.RiseMeters, a.HorizontalMeters, a.InclinedMeters, a.InclinationDegrees);

        // ---- Internals ----

        void Change(Action edit)
        {
            int v = Proposal.Version;
            edit();
            if (Proposal.Version != v) ProposalChanged?.Invoke(this);
        }

        TerminalEnd? FindTerminalUnder(in PointerFrame frame, Camera camera)
        {
            if (!frame.HasPointer || frame.OverUi || camera == null || _query == null) return null;
            TerminalEnd? best = null;
            float bestDistance = grabRadiusPixels;
            foreach (var end in new[] { TerminalEnd.Upper, TerminalEnd.Lower })
            {
                if (!Proposal.Has(end)) continue;
                var p = Proposal.PointOf(end);
                var world = _query.Field.Frame.MapToWorld(p, _query.HeightAt(p));
                var screen = camera.WorldToScreenPoint(new Vector3((float)world.X, (float)world.Y, (float)world.Z));
                if (screen.z <= 0f) continue;
                float d = Vector2.Distance(new Vector2(screen.x, screen.y), frame.Position);
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = end;
                }
            }

            return best;
        }

        void BeginDrag(TerminalEnd end, Vector2 position)
        {
            _drag = end;
            _dragEngaged = false;
            _dragStart = position;
            _dragOriginal = Proposal.PointOf(end);
            _click.Cancel();
            if (cameraController != null) cameraController.PrimaryDragCaptured = true;
        }

        void EndDrag(bool restore)
        {
            if (!_drag.HasValue) return;
            var end = _drag.Value;
            if (restore && Proposal != null && Proposal.Has(end)) Change(() => Proposal.Move(end, _dragOriginal));
            _drag = null;
            _dragEngaged = false;
            if (cameraController != null) cameraController.PrimaryDragCaptured = false;
        }

        void SetProposal(LiftProposal proposal)
        {
            if (ReferenceEquals(proposal, Proposal)) return;
            Proposal = proposal;
            _report = null;
            ProposalChanged?.Invoke(this);
        }
    }
}
