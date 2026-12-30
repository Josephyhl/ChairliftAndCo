using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using ChairliftCo.Runtime.Viewing;
using UnityEngine;
using UnityEngine.InputSystem;
using static ChairliftCo.Core.Languages.Speech;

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
        [Tooltip("The resort's cash; building a lift spends it.")]
        [SerializeField] ResortFunds funds;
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
        readonly Dictionary<LiftPreset, LiftQuote?> _quotes = new Dictionary<LiftPreset, LiftQuote?>();
        LiftPlacementReport _quotesFor;
        int _quotesTrees;
        Funds _ownFunds;
        Funds _fundsOverride;
        readonly LiftNetwork _lifts = new LiftNetwork();
        readonly List<LiftProposalView> _builtViews = new List<LiftProposalView>();
        readonly List<int> _clearingPreview = new List<int>();
        IReadOnlyList<PlacedTree> _previewTrees;
        LiftPlacementReport _previewReport;
        int _reportLiftCount = -1;
        int _reportFacilityVersion = -1;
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

        /// <summary>The material lifts are drawn with: the assigned one, or one made for them.</summary>
        public Material LiftMaterial => ChairMaterialResolved;

        public SimulationClockDriver Clock { get => clock; set => clock = value; }
        public ResortFunds FundsSource { get => funds; set => funds = value; }

        /// <summary>
        /// The cash building spends: a value set here (tests), else the linked <see cref="ResortFunds"/>, else
        /// the tool's own default funds ($50,000).
        /// </summary>
        public Funds Funds
        {
            get => _fundsOverride ?? (funds != null ? funds.Funds : _ownFunds ??= new Funds());
            set => _fundsOverride = value;
        }

        /// <summary>Lifts built so far (Step 4.9).</summary>
        public LiftNetwork Lifts => _lifts;

        /// <summary>Lift prices: those of the cash building spends (Step 8.0).</summary>
        public LiftCostSettings CostSettings => Funds.Settings.Lifts;

        /// <summary>What the last build attempt did ("Lift 1 built for …" or "can't build: …"); null before any.</summary>
        public string LastBuildMessage { get; private set; }

        /// <summary>Raised after a lift is built.</summary>
        public event Action<LiftPlacementTool, BuiltLift> LiftBuilt;

        /// <summary>The lift-line clearing the current proposal would cut (terminal to terminal, terminal-wide); null without a line.</summary>
        public ExclusionZone? ClearingZone
        {
            get
            {
                var report = Report;
                if (report == null || !report.Alignment.HasValue || report.Alignment.Value.IsDegenerate || !report.Lower.HasValue || !report.Upper.HasValue) return null;
                return LineClearing(report, _lifts.PeekId());
            }
        }

        ExclusionZone LineClearing(LiftPlacementReport report, int id)
        {
            var a = report.Alignment.Value;
            var lo = report.Lower.Value.Center;
            var up = report.Upper.Value.Center;
            double back = _settings.LowerLengthMeters / 2, ahead = _settings.UpperLengthMeters / 2;
            var start = new MapPoint(lo.East - a.DirectionEast * back, lo.North - a.DirectionNorth * back);
            var end = new MapPoint(up.East + a.DirectionEast * ahead, up.North + a.DirectionNorth * ahead);
            return ExclusionZone.Corridor(BuiltLift.ClearingName(id), ExclusionKind.Clearing, start, end, CostSettings.ClearingWidthMeters, 0.0);
        }

        /// <summary>Trees the lift line would clear (indices into the forest's trees); empty without a complete line or forest.</summary>
        public IReadOnlyList<int> ClearingPreview
        {
            get
            {
                var report = Proposal != null && Proposal.IsComplete ? Report : null;
                var trees = _forest != null ? _forest.Trees : null;
                if (!ReferenceEquals(report, _previewReport) || !ReferenceEquals(trees, _previewTrees))
                {
                    _previewReport = report;
                    _previewTrees = trees;
                    _clearingPreview.Clear();
                    var zone = report != null ? ClearingZone : null;
                    if (zone.HasValue && trees != null) ForestClearing.FindCleared(trees, zone.Value, _forest.Settings.ExclusionClearanceMeters, _clearingPreview);
                }

                return _clearingPreview;
            }
        }

        /// <summary>Construction quote of the complete proposal (Step 4.9); null until it has a cable loop.</summary>
        public LiftQuote? Quote
        {
            get
            {
                if (Proposal == null || !Proposal.IsComplete) return null;
                return LiftCost.Quote(Report, Chairs, ClearingPreview.Count, CostSettings);
            }
        }

        /// <summary>What the proposal would cost with another lift model on the same line (for choosing one, D73); null until it has a cable loop.</summary>
        public LiftQuote? QuoteFor(LiftPreset preset)
        {
            if (preset == null || Proposal == null || !Proposal.IsComplete || Report?.Cable == null) return null;
            if (!ReferenceEquals(_quotesFor, Report) || _quotesTrees != ClearingPreview.Count)
            {
                _quotes.Clear();
                _quotesFor = Report;
                _quotesTrees = ClearingPreview.Count;
            }

            if (!_quotes.TryGetValue(preset, out var quote))
                _quotes[preset] = quote = LiftCost.Quote(Report, LiftChairSet.Place(Report.Cable, preset), _quotesTrees, CostSettings);
            return quote;
        }

        /// <summary>The first reason the proposal cannot be built (ranked, see <see cref="LiftBuildCheck"/>), or null when it can.</summary>
        public LiftBlocker? Blocker
        {
            get
            {
                if (!IsActive) return new LiftBlocker("off", T("the lift tool is off"));
                if (Proposal == null) return new LiftBlocker("no-terrain", T("no terrain"));
                return LiftBuildCheck.FirstBlocker(Proposal.HasLower, Proposal.HasUpper, Report, Quote, Funds);
            }
        }

        /// <summary>
        /// Builds the proposal if nothing blocks it: spends the quote, clears the lift line, keeps the lift
        /// (it stays drawn and its chairs keep running with the clock) and starts a fresh proposal. Returns
        /// the lift, or null leaving everything unchanged (see <see cref="LastBuildMessage"/>).
        /// </summary>
        public BuiltLift TryBuild()
        {
            var blocker = Blocker;
            if (blocker.HasValue)
            {
                LastBuildMessage = T("can't build: {0}", blocker.Value.Message);
                return null;
            }

            var report = Report;
            var chairs = Chairs;
            var capacity = Capacity;
            var quote = Quote.Value;
            int id = _lifts.PeekId();
            string name = LiftNetwork.DefaultName(id);
            var zone = LineClearing(report, id);
            int cleared = 0;
            // The lift, its clearing, its record and its price go together, or not at all.
            var lift = Funds.TryInvest(quote.Total, "Lift: " + name + " (" + chairs.Preset.Name + ")", LedgerCategory.Construction, LedgerSource.Lift(id, name),
                "build:lift:" + id.ToString(CultureInfo.InvariantCulture), () =>
                {
                    _lifts.TakeId();
                    cleared = _forest != null ? _forest.ClearTrees(zone) : 0;
                    var built = new BuiltLift(id, name, report, chairs, capacity, quote, zone, cleared, CirculationSeconds);
                    _lifts.Add(built);
                    Network?.JoinLifts(_lifts); // trails that were here first (D121)
                    ClearWays(built);
                    return built;
                }, () =>
                {
                    _lifts.Remove(id);
                    LeaveTrails(id);
                    _forest?.RemoveClearing(zone.Name);
                });
            if (lift == null)
            {
                LastBuildMessage = T("can't build: {0}", T("needs {0}, have {1}", Funds.Format(quote.Total), Funds.Format(Funds.Balance)));
                return null;
            }

            LastBuildMessage = string.Format(CultureInfo.InvariantCulture, "{0} built for {1}: {2} · {3} {7}s · {4:#,0} riders/h · {5} tree{6} cleared",
                name, Funds.Format(quote.Total), chairs.Preset.Name, chairs.Count, capacity.IdealRidersPerHour, cleared, cleared == 1 ? "" : "s", chairs.Preset.CarrierName);
            EndDrag(restore: false);
            _click.Cancel();
            SetProposal(new LiftProposal(_query.Field.Frame));
            _hover.Invalidate();
            LiftBuilt?.Invoke(this, lift);
            return lift;
        }

        /// <summary>
        /// Puts saved lifts on ground without any (Step 12.3), with everybody on their seats and in the lines (12.5). Their towers and ropes
        /// follow from where they stand; nothing is paid, felled or announced.
        /// </summary>
        public void Restore(LiftsState state)
        {
            Deactivate();
            if (_lifts.Count > 0) throw new InvalidOperationException("There are lifts already.");
            var forest = terrain.GetComponent<ForestView>();
            foreach (var saved in state.Lines)
            {
                var preset = LiftPreset.All.First(p => p.Id == saved.Preset);
                var report = LiftPlacementCheck.Check(new MapPoint(saved.LowerEast, saved.LowerNorth), new MapPoint(saved.UpperEast, saved.UpperNorth), terrain.Query,
                    forest != null ? forest.Exclusions : null, forest != null ? forest.StarterSites : null, settings: _settings);
                var chairs = LiftChairSet.Place(report.Cable, preset);
                var lift = new BuiltLift(saved.Id, saved.Name, report, chairs, LiftCapacity.For(chairs, report.LowerStation, report.UpperStation), LiftQuote.Of(saved.Quote), LineClearing(report, saved.Id), saved.TreesCleared, saved.BuiltAtSeconds);
                lift.Operation.Restore(saved.Operation);
                _lifts.Add(lift);
            }

            _lifts.NextId = state.NextId;
        }

        /// <summary>The view drawing a built lift (in build order).</summary>
        public LiftProposalView BuiltView(int index) => index < _builtViews.Count ? _builtViews[index] : null;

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

        /// <summary>Selects the next preset in table order (Double → Fixed quad → Express quad → Express six → Gondola → Double).</summary>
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
            Proposal != null && Proposal.Next is TerminalEnd next && !HoveredTerminal.HasValue && _hover.Pick.IsValid ? SnapTerminal(_hover.Pick.Point, next) : (MapPoint?)null;

        /// <summary>How near a terminal comes to the end of a trail before that draws it in, meters. Farther off, up to the station's reach, the two are joined just the same.</summary>
        public const double MagnetMeters = 15.0;

        (LiftProposal Proposal, int Version, int Trails, int Lifts, int Buildings, TerminalEnd End, MapPoint Point) _snapFor;
        MapPoint? _snapped;

        /// <summary>
        /// Where a terminal goes that is put at <paramref name="point"/> (D121): onto the end of a trail that is joined to nothing yet when one is near, the
        /// lower terminal at a trail's bottom and the upper one at a trail's top. From a place it could not stand at, such as the trail itself, it goes there
        /// from as far as a station reaches. It stays when it could not stand at the trail's end.
        /// </summary>
        public MapPoint SnapTerminal(MapPoint point, TerminalEnd end)
        {
            if (Proposal == null || _query == null || Network == null) return point;
            var facilities = GetComponent<FacilityPlacementTool>();
            var plan = facilities != null ? facilities.Plan : null;
            var key = (Proposal, Proposal.Version, Network.Count, _lifts.Count, plan?.Version ?? -1, end, point);
            if (!_snapped.HasValue || !key.Equals(_snapFor)) (_snapFor, _snapped) = (key, Snap());
            return _snapped.Value;

            MapPoint Snap()
            {
                MapPoint? near = null;
                double distance = LiftStationReach.ReachMeters;
                foreach (var trail in Network.Trails)
                {
                    var to = end == TerminalEnd.Lower ? trail.End : trail.Start;
                    double de = to.Point.East - point.East, dn = to.Point.North - point.North, d = Math.Sqrt(de * de + dn * dn);
                    if (!to.IsFree || d > distance) continue;
                    near = to.Point;
                    distance = d;
                }

                if (!near.HasValue) return point;
                var here = CheckWith(end, point, plan);
                if (distance > MagnetMeters && !here.HasErrorAt(end)) return point;
                var there = CheckWith(end, near.Value, plan);
                return there.HasErrorAt(end) || there.HasErrors && !here.HasErrors ? point : near.Value;
            }
        }

        /// <summary>Checks of the proposal with one terminal at another place.</summary>
        LiftPlacementReport CheckWith(TerminalEnd end, MapPoint point, FacilityPlan plan)
        {
            MapPoint? lower = end == TerminalEnd.Lower ? point : Proposal.HasLower ? Proposal.Lower : (MapPoint?)null;
            MapPoint? upper = end == TerminalEnd.Upper ? point : Proposal.HasUpper ? Proposal.Upper : (MapPoint?)null;
            return Check(lower, upper, plan);
        }

        LiftPlacementReport Check(MapPoint? lower, MapPoint? upper, FacilityPlan plan)
        {
            var report = LiftPlacementCheck.Check(lower, upper, _query, _forest != null ? _forest.Exclusions : null, _forest != null ? _forest.StarterSites : null, Network, _settings, _lifts);
            FacilityObstacles.AddTo(report, plan); // Step 7.3: buildings stand in the way
            return report;
        }

        /// <summary>
        /// The trails a terminal of the proposal will be joined to (D121): those whose bottom lies in reach of the lower one or whose top lies in reach of
        /// the upper one. Empty while that terminal has no place.
        /// </summary>
        public List<BuiltTrail> TrailsAt(TerminalEnd end)
        {
            var found = new List<BuiltTrail>();
            var report = Report;
            if (report != null && Network != null && (end == TerminalEnd.Lower ? report.Lower : report.Upper) is TerminalFootprint foot)
                foreach (var trail in Network.Trails)
                    if (foot.DistanceTo(end == TerminalEnd.Lower ? trail.End.Point : trail.Start.Point) <= LiftStationReach.ReachMeters) found.Add(trail);
            return found;
        }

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
                var facilityTool = GetComponent<FacilityPlacementTool>();
                var facilities = facilityTool != null ? facilityTool.Plan : null;
                int facilityVersion = facilities != null ? facilities.Version : -1;
                if (_report == null || !ReferenceEquals(Proposal, _reportProposal) || Proposal.Version != _reportVersion || !Equals(candidate, _reportCandidate) || trails != _reportTrailCount || _lifts.Count != _reportLiftCount
                    || facilityVersion != _reportFacilityVersion)
                {
                    MapPoint? lower = Proposal.HasLower ? Proposal.Lower : candidate;
                    MapPoint? upper = Proposal.HasUpper ? Proposal.Upper : Proposal.HasLower ? candidate : null;
                    _report = lower.HasValue || upper.HasValue ? Check(lower, upper, facilities) : null;
                    _reportProposal = Proposal;
                    _reportVersion = Proposal.Version;
                    _reportCandidate = candidate;
                    _reportTrailCount = trails;
                    _reportLiftCount = _lifts.Count;
                    _reportFacilityVersion = facilityVersion;
                }

                return _report;
            }
        }

        public LiftProposalView View => _view;
        public PickMarkers Markers => _markers;

        /// <summary>Raised when the proposal's terminals change.</summary>
        public event Action<LiftPlacementTool> ProposalChanged;

        /// <summary>Enter could not build what is drawn; <see cref="LastBuildMessage"/> says why.</summary>
        public event Action<LiftPlacementTool> Refused;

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

            if (!IsActive)
            {
                UpdateBuiltVisuals(); // built lifts keep running when the tool is off
                return;
            }

            if (keyboard != null && keyboard.cKey.wasPressedThisFrame && Application.isFocused && !UiFocus.IsTyping) CyclePreset();
            Step(PointerInput.Read(ActiveCamera, panel));
            UpdateVisuals();
        }

        void OnDisable()
        {
            Deactivate();
            DestroyBuiltVisuals();
            DestroyVisuals();
        }

        void OnDestroy()
        {
            DestroyBuiltVisuals();
            DestroyVisuals();
        }

        /// <summary>Enters the mode with an empty proposal, leaving the trail tool first.</summary>
        public void Activate()
        {
            if (IsActive) return;
            var trails = TrailToolResolved;
            if (trails != null && trails.IsActive) trails.Deactivate(); // restores picking before we pause it
            var facilities = GetComponent<FacilityPlacementTool>();
            if (facilities != null && facilities.IsActive) facilities.Deactivate();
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

        /// <summary>Takes back the last terminal placed (Backspace, and the interface's button).</summary>
        public void Undo()
        {
            if (Proposal != null && !IsDragging) Change(() => Proposal.RemoveLast());
        }

        /// <summary>Drops the proposal and starts over; the mode stays on.</summary>
        public void CancelProposal()
        {
            if (Proposal != null && !IsDragging) Change(() => Proposal.Clear());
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
                else if (!Proposal.IsEmpty) CancelProposal();
                else
                {
                    Deactivate();
                    return;
                }
            }

            if (frame.Undo && !IsDragging) Undo();
            if (frame.Confirm && !IsDragging && Proposal.IsComplete)
            {
                if (TryBuild() == null) Refused?.Invoke(this);
                return;
            }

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
                if (_dragEngaged && pick.IsValid) Change(() => Proposal.Move(_drag.Value, SnapTerminal(pick.Point, _drag.Value)));
            }

            if (frame.PrimaryReleased)
            {
                if (IsDragging) EndDrag(restore: false);
                else if (_click.Release(frame, clickSlopPixels) && _hover.Pick.IsValid && Proposal.Next is TerminalEnd next)
                {
                    var point = SnapTerminal(_hover.Pick.Point, next);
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
                _markers = new PickMarkers(transform, MarkerMaterialResolved);
            }

            if (IsActive && _view == null && _markers != null) _view = new LiftProposalView(transform, _markers.Material);

            // The hover ring only shows once both terminals are placed (before that the candidate terminal is the cursor).
            bool ring = IsActive && Proposal != null && Proposal.IsComplete && !HoveredTerminal.HasValue;
            _markers?.Update(camera, ring ? _hover.Pick : TerrainPick.Invalid(PickFailure.Miss), TerrainPick.Invalid(PickFailure.Miss), IsActive);
            _view?.Update(Report, Proposal != null && Proposal.HasLower, Proposal != null && Proposal.HasUpper, _query, camera, IsActive);
            if (_view != null && _query != null) _view.ShowChairs(IsActive ? Chairs : null, ChairMaterialResolved, _query.Field.Frame, CirculationSeconds);
            UpdateBuiltVisuals();
        }

        /// <summary>Snow packed around a station, a little larger than its footprint so it runs into the trails that meet it.</summary>
        const double PackedMarginMeters = 6.0, PackedCornerMeters = 9.0;

        static string PackedName(BuiltLift lift, TerminalEnd end) => BuiltLift.ClearingName(lift.Id) + " " + (end == TerminalEnd.Lower ? "lower" : "upper") + " station";

        void PackStation(BuiltLift lift, TerminalEnd end)
        {
            var foot = end == TerminalEnd.Lower ? lift.Lower : lift.Upper;
            terrain.Groomed?.SetArea(PackedName(lift, end), foot.Center, foot.DirectionEast, foot.DirectionNorth,
                foot.LengthMeters + 2 * PackedMarginMeters, foot.WidthMeters + 2 * PackedMarginMeters, PackedCornerMeters);
        }

        void UnpackStations(BuiltLift lift)
        {
            if (terrain == null) return;
            terrain.Groomed?.Remove(PackedName(lift, TerminalEnd.Lower));
            terrain.Groomed?.Remove(PackedName(lift, TerminalEnd.Upper));
        }

        /// <summary>Draws every built lift (its model: stations, towers, rope) with its chairs at the clock's time.</summary>
        public void UpdateBuiltVisuals()
        {
            if (!enabled || !gameObject.activeInHierarchy) return;
            var query = terrain != null ? terrain.Query : null;
            var material = ChairMaterialResolved;
            if (query == null || material == null) return;
            while (_builtViews.Count < _lifts.Count)
            {
                var lift = _lifts.Lifts[_builtViews.Count];
                _builtViews.Add(new LiftProposalView(transform, material, lift, query));
                PackStation(lift, TerminalEnd.Lower);
                PackStation(lift, TerminalEnd.Upper);
            }

            PackWays();
            AdvanceLifts();
            double seconds = CirculationSeconds;
            for (int i = 0; i < _builtViews.Count; i++)
            {
                var lift = _lifts.Lifts[i];
                var op = lift.Operation;
                _builtViews[i].ShowChairsAtTravel(lift.Chairs, material, query.Field.Frame, op.TravelMeters + op.MetersIn(seconds - op.Seconds), op.RidersOnChair);
            }
        }

        /// <summary>
        /// Runs every built lift up to the clock's last whole tick (boarding, unloading, draining). Where guests ride, their traffic has done so
        /// already and nothing is left to do: how often a day is drawn must not change it, not even in the last digit (D120). While time stands still no
        /// rope runs: after a day the clock may be further than the lifts, and the chairs of the next one must not start elsewhere for it.
        /// </summary>
        public void AdvanceLifts()
        {
            if (clock == null || clock.IsPaused) return;
            double seconds = clock.Clock.ElapsedSeconds, half = 0.5 * clock.Clock.TickDurationSeconds;
            foreach (var lift in _lifts.Lifts)
                if (seconds - lift.Operation.Seconds > half) lift.Operation.AdvanceTo(seconds);
        }

        // ---- Lift controls (Step 4.10) ----

        /// <summary>What the last lift control did ("Lift 1 closing — draining 46 riders", "can't remove Lift 1: …").</summary>
        public string LastControlMessage { get; private set; }

        /// <summary>Raised after a lift is removed.</summary>
        public event Action<LiftPlacementTool, BuiltLift> LiftRemoved;

        string Control(int id, Func<LiftOperation, bool> act, Func<string, string, string> failed)
        {
            var lift = _lifts.Find(id);
            if (lift == null) return LastControlMessage = T("no lift {0}", id);
            AdvanceLifts(); // act at the current time
            bool done = act(lift.Operation);
            string name = Named(lift.Name), state = lift.Operation.Describe();
            return LastControlMessage = done ? T("{0} {1}|a lift, its state", name, state) : failed(name, state);
        }

        /// <summary>Stops boarding; the lift drains and closes.</summary>
        public string CloseLift(int id) => Control(id, op => op.Close(), (lift, state) => T("{0} is not open ({1})", lift, state));

        /// <summary>Opens a closing or closed lift for boarding.</summary>
        public string OpenLift(int id) => Control(id, op => op.Open(), (lift, state) => T("{0} is already open ({1})", lift, state));

        /// <summary>Holds the rope where it is, riders aboard.</summary>
        public string StopLift(int id) => Control(id, op => op.Stop(), (lift, state) => T("{0} is not running ({1})", lift, state));

        /// <summary>Restarts a stopped rope.</summary>
        public string ResumeLift(int id) => Control(id, op => op.Resume(), (lift, state) => T("{0} is not stopped ({1})", lift, state));

        /// <summary>
        /// Removes a built lift if nobody is aboard: its stations, towers, cable and chairs go and its
        /// terminals' ground is free again; the lift line stays cleared and nothing is refunded.
        /// </summary>
        public string RemoveLift(int id)
        {
            var lift = _lifts.Find(id);
            if (lift == null) return LastControlMessage = T("no lift {0}", id);
            AdvanceLifts();
            string blocker = lift.Operation.RemoveBlocker;
            if (blocker != null) return LastControlMessage = T("can't remove {0}: {1}", Named(lift.Name), blocker);
            int index = IndexOf(lift);
            _lifts.Remove(id);
            LeaveTrails(id);
            if (index >= 0 && index < _builtViews.Count)
            {
                _builtViews[index].Destroy();
                _builtViews.RemoveAt(index);
                UnpackStations(lift);
            }

            LiftRemoved?.Invoke(this, lift);
            return LastControlMessage = T("{0} removed (its line stays cleared)", Named(lift.Name));
        }

        /// <summary>Trail ends at a lift that is gone are free again, unless another lift is in reach of them.</summary>
        void LeaveTrails(int liftId)
        {
            if (Network == null) return;
            var forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
            Network.LiftRemoved(liftId, trail =>
            {
                var site = TrailSiteCheck.Check(trail.Centerline, forest != null ? forest.Exclusions : null);
                return (site.StartsAt, site.EndsAt);
            });
            Network.JoinLifts(_lifts);
        }

        // ---- Ways between trail ends and stations (D121) ----

        /// <summary>The widest way between a station and a trail that ends near it, meters.</summary>
        const double MaxWayWidthMeters = 20.0;

        /// <summary>The way from a trail's end to the station it is joined to; false when the snow around the station reaches it.</summary>
        bool TryWay(TrailEnd end, out BuiltLift lift, out MapPoint[] way)
        {
            way = null;
            lift = end.Kind == TrailEndKind.Lift ? _lifts.Find(end.LiftId) : null;
            if (lift == null) return false;
            var foot = end.IsUpperStation ? lift.Upper : lift.Lower;
            if (foot.DistanceTo(end.Point) <= PackedMarginMeters + 0.5) return false;
            way = new[] { end.Point, foot.Nearest(end.Point) };
            return true;
        }

        static double WayWidth(BuiltTrail trail) => Math.Min(MaxWayWidthMeters, trail.WidthMeters);

        /// <summary>Fells the trees that stand between a new lift's stations and the trails they are joined to.</summary>
        void ClearWays(BuiltLift lift)
        {
            if (_forest == null || Network == null) return;
            foreach (var trail in Network.Trails)
            foreach (var end in new[] { trail.Start, trail.End })
                if (TryWay(end, out var at, out var way) && at == lift)
                    _forest.ClearTrees(ExclusionZone.Path(BuiltLift.ClearingName(lift.Id), ExclusionKind.Clearing, way, WayWidth(trail), 0.0));
        }

        readonly List<string> _ways = new List<string>();
        int _waysFor;

        /// <summary>Packs the snow on the ways between stations and trails, again whenever a trail or a lift was joined or left.</summary>
        void PackWays()
        {
            if (terrain.Groomed == null) return;
            int state = 17;
            if (Network != null)
                foreach (var trail in Network.Trails)
                    state = HashCode.Combine(state, trail.Id, trail.Start.LiftId, trail.Start.IsUpperStation, trail.End.LiftId, trail.End.IsUpperStation);
            if (state == _waysFor) return;
            _waysFor = state;
            foreach (var name in _ways) terrain.Groomed.Remove(name);
            _ways.Clear();
            if (Network == null) return;
            foreach (var trail in Network.Trails)
            foreach (var end in new[] { trail.Start, trail.End })
            {
                if (!TryWay(end, out var lift, out var way)) continue;
                string name = BuiltLift.ClearingName(lift.Id) + (end.IsUpperStation ? " upper to " : " lower to ") + BuiltTrail.ClearingName(trail.Id);
                terrain.Groomed.SetTrail(name, way, WayWidth(trail));
                _ways.Add(name);
            }
        }

        int IndexOf(BuiltLift lift)
        {
            for (int i = 0; i < _lifts.Lifts.Count; i++) if (ReferenceEquals(_lifts.Lifts[i], lift)) return i;
            return -1;
        }

        /// <summary>
        /// "Lift 1    Double · open · 46 aboard · 1,152 riders/h measured (1,200 ideal) · simulated riders 75%".
        /// </summary>
        public string LiftStatusLine(BuiltLift lift)
        {
            var c = CultureInfo.InvariantCulture;
            var op = lift.Operation;
            double elapsed = op.Seconds - lift.BuiltAtSeconds;
            double window = Math.Min(3600.0, elapsed);
            string measured = window >= op.Capacity.DispatchIntervalSeconds
                ? string.Format(c, "{0:#,0} riders/h measured", op.Boardings.RidersPerHour(op.Seconds, window))
                : "measuring";
            return string.Format(c, "{0,-9} {1} · {2} · {3} aboard · {4} ({5:#,0} ideal) · simulated riders {6:0}%",
                lift.Name, lift.Preset.Name, op.Describe(), op.RidersAboard, measured, op.Capacity.IdealRidersPerHour, op.SimulatedOccupancy * 100);
        }

        void DestroyBuiltVisuals()
        {
            foreach (var v in _builtViews) v.Destroy();
            _builtViews.Clear();
            _waysFor = 0;
        }

        Material MarkerMaterialResolved
        {
            get
            {
                if (markerMaterial != null) return markerMaterial;
                if (_ownMarkerMaterial == null)
                {
                    var shader = Shader.Find(PickMarkers.ShaderName);
                    if (shader != null) _ownMarkerMaterial = new Material(shader) { name = "Lift marker (runtime)", hideFlags = HideFlags.DontSave };
                }

                return _ownMarkerMaterial;
            }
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
            if (_builtViews.Count > 0) return; // built lifts still draw with the tool's own materials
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

        public const string HintLine = "          click place lower, then upper · drag a terminal to move it · C lift model · Enter build · Backspace undo · Esc cancel · L exit";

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
            string model = string.Format(c, (p.Carrier == LiftCarrier.Cabin ? "Cabins    " : "Chairs    ") + "{0} · {1} seats · {2:0.0} m/s · one every {3:0} s · {4:0.0} m apart", p.Name, p.Seats, p.LineSpeedMetersPerSecond, p.DispatchIntervalSeconds, p.ChairSpacingMeters);
            var set = Chairs;
            if (set == null) return model + "  [C]";
            int lap = (int)Math.Round(set.LapSeconds);
            return model + string.Format(c, " · {0} {4}s ({1} seats) · lap {2}:{3:00}  [C]", set.Count, set.SeatCount, lap / 60, lap % 60, p.CarrierName);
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

        /// <summary>
        /// "Cost      $65,780 (terminals $13,000 · 6 towers $9,612 · rope 1,310 m $7,860 · 88 chairs $35,200 · 12 trees $480) · upkeep $154/day, $89 an hour running · cash $50,000";
        /// empty without a quote.
        /// </summary>
        public string QuoteLine()
        {
            if (!IsActive) return "";
            var quote = Quote;
            if (!quote.HasValue) return "";
            var q = quote.Value;
            var funds = Funds;
            return string.Format(CultureInfo.InvariantCulture, "Cost      {0} (terminals {1} · {2} tower{3} {4} · rope {5:#,0} m {6} · {7} {15}s {8} · {9} tree{10} {11}) · upkeep {12}/day, {16} an hour running · cash {13}{14}",
                Funds.Format(q.Total), Funds.Format(q.Terminals), q.TowerCount, q.TowerCount == 1 ? "" : "s", Funds.Format(q.Towers), q.RopeMeters, Funds.Format(q.Rope),
                q.ChairCount, Funds.Format(q.Chairs), q.Trees, q.Trees == 1 ? "" : "s", Funds.Format(q.Clearing), Funds.Format(q.DailyUpkeep),
                funds.Unlimited ? "unlimited (sandbox)" : Funds.Format(funds.Balance), !funds.CanAfford(q.Total) ? "  · not enough cash" : "", _preset.CarrierName, Funds.Format((long)System.Math.Round(q.HourlyRunning)));
        }

        /// <summary>"Build     ready — Enter builds Lift 1" or "Build     not yet: …" (the first blocking reason); empty while the tool is off.</summary>
        public string BuildLine()
        {
            if (!IsActive || Proposal == null) return "";
            var blocker = Blocker;
            return blocker == null ? "Build     ready — Enter builds " + LiftNetwork.DefaultName(_lifts.PeekId()) : "Build     not yet: " + blocker.Value.Message;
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
            string verdict = "";
            if (Proposal.IsEmpty && LastBuildMessage != null)
            {
                // Until the next terminal is placed, say what the last build did (not what the cursor hovers).
                verdict = " · " + LastBuildMessage;
            }
            else if (report != null && report.HasErrors)
            {
                var first = LiftBuildCheck.FirstBlocker(true, true, report, null, null);
                verdict = " · not valid: " + first.Value.Message;
            }
            else if (Proposal.IsComplete)
            {
                var blocker = Blocker;
                var quote = Quote;
                verdict = blocker == null ? " · ready — Enter builds it for " + Funds.Format(quote.Value.Total)
                    : blocker.Value.Code == "funds" ? " · can't afford it: " + blocker.Value.Message
                    : " · not yet: " + blocker.Value.Message;
            }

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
            if (Proposal.Version == v) return;
            LastBuildMessage = null; // the player moved on: the last build's message no longer applies
            ProposalChanged?.Invoke(this);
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
