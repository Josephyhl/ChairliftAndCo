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
    /// Trail drawing tool (Step 3.2): builds a <see cref="TrailDraft"/> centerline on the terrain.
    /// T toggles the tool. Click adds a control point at the end; drag a control point to move it (the
    /// camera does not pan meanwhile); Backspace/Delete removes the last point; Escape cancels a drag,
    /// then the draft, then leaves the tool. Dragging empty terrain still pans the camera. Enter builds the
    /// trail (Step 3.6): the trees its corridor covers (highlighted while drawing) are cleared, its surface
    /// stays, and a fresh draft starts. Step 3.9 adds the quote and funds, the player's name for the trail,
    /// junctions (an end placed on a built trail snaps to its centerline and joins it), protected station
    /// sites, and renaming and removing built trails.
    /// </summary>
    /// <remarks>
    /// The draft is plain data: nothing else (trees, money, trails) changes until Enter confirms it, so
    /// cancelling or leaving the tool discards it with no side effects; a refused confirmation changes
    /// nothing either. Built trails live in <see cref="Network"/> with their surfaces and signs under this
    /// object; a terrain rebuild discards them. While active the tool takes over
    /// pointer input from <see cref="TerrainPickingMode"/> (disabled meanwhile, restored on exit).
    /// </remarks>
    [DefaultExecutionOrder(200)]
    [AddComponentMenu("Chairlift & Co./Trail Drawing Tool")]
    public sealed class TrailDrawingTool : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;
        [Tooltip("Camera used for picking; the main camera when empty.")]
        [SerializeField] Camera viewCamera;
        [Tooltip("Camera controls whose left-drag pan is held while a control point is dragged (optional).")]
        [SerializeField] OrbitCameraController cameraController;
        [Tooltip("Inspection panel: blocks input under it and shows the draft (optional).")]
        [SerializeField] TerrainInspectionPanel panel;
        [Tooltip("Inspection-style picking mode, paused while this tool is active (optional).")]
        [SerializeField] TerrainPickingMode picking;
        [Tooltip("Marker material (ChairliftCo/Pick Marker). Created at runtime from the shader when empty.")]
        [SerializeField] Material markerMaterial;
        [Tooltip("Trail surface material (ChairliftCo/Trail Ribbon). Created at runtime from the shader when empty.")]
        [SerializeField] Material ribbonMaterial;
        [Tooltip("Sign lettering material (ChairliftCo/Sign Text). Created at runtime from the shader when empty.")]
        [SerializeField] Material signTextMaterial;
        [Tooltip("The resort's cash that building spends (optional; without it the tool keeps its own default funds).")]
        [SerializeField] ResortFunds funds;
        [SerializeField, Min(0f)] float clickSlopPixels = 6f;
        [Tooltip("How close (pixels) the pointer must be to a control point to grab it.")]
        [SerializeField, Min(1f)] float grabRadiusPixels = 12f;

        readonly HoverTracker _hover = new HoverTracker();
        ClickTracker _click;
        TerrainQuery _query;
        ForestView _forest;
        PickMarkers _markers;
        TrailDraftView _view;

        readonly TrailPath _path = new TrailPath();
        readonly TrailCorridor _corridor = new TrailCorridor();
        readonly TrailRibbon _ribbon = new TrailRibbon();
        readonly TrailMetrics _metrics = new TrailMetrics();
        readonly DifficultySettings _difficulty = new DifficultySettings();
        DifficultyRating? _rating;
        TrailSigns _builtSigns;
        readonly List<GameObject> _builtSignObjects = new List<GameObject>();
        readonly TrailNetwork _network = new TrailNetwork();
        Funds _ownFunds;
        Funds _fundsOverride;
        readonly List<int> _clearingPreview = new List<int>();
        IReadOnlyList<PlacedTree> _previewTrees;
        int _highlightVersion = -1;
        TrailDraft _highlightDraft;
        bool _highlighting;

        readonly List<TrailRibbonMesh> _builtMeshes = new List<TrailRibbonMesh>();
        GameObject _builtRoot;
        TerrainQuery _builtQuery;
        Material _builtMaterial;
        double _preferredWidth = TrailDraft.DefaultWidthMeters;
        TrailDraft _pathDraft;
        int _pathVersion = -1;

        int _dragIndex = -1;
        bool _dragEngaged;
        Vector2 _dragStart;
        MapPoint _dragOriginal;
        (TrailDraft Draft, MapPoint At, MapPoint Clicked)? _drawnIn, _drawnInBeforeDrag;
        bool _pickingWasEnabled;

        public TerrainView Terrain { get => terrain; set => terrain = value; }
        public Camera ViewCamera { get => viewCamera; set => viewCamera = value; }
        public OrbitCameraController CameraController { get => cameraController; set => cameraController = value; }
        public TerrainInspectionPanel Panel { get => panel; set => panel = value; }
        public TerrainPickingMode Picking { get => picking; set => picking = value; }
        public Material MarkerMaterial { get => markerMaterial; set => markerMaterial = value; }
        public Material RibbonMaterial { get => ribbonMaterial; set => ribbonMaterial = value; }
        public Material SignTextMaterial { get => signTextMaterial; set => signTextMaterial = value; }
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

        /// <summary>Built trails, their names and junctions.</summary>
        public TrailNetwork Network => _network;

        LiftNetwork _liftsOverride;

        /// <summary>
        /// The built lifts trail ends can reach (M4 gate): a value set here (tests), else the lift tool's on the
        /// same object, else none.
        /// </summary>
        public LiftNetwork Lifts
        {
            get
            {
                if (_liftsOverride != null) return _liftsOverride;
                var tool = GetComponent<LiftPlacementTool>();
                return tool != null ? tool.Lifts : null;
            }
            set => _liftsOverride = value;
        }

        /// <summary>Trail prices (proposed defaults from the design's economy section).</summary>
        public TrailCostSettings CostSettings => Funds.Settings.Trails;

        /// <summary>Shortest trail that can be built (horizontal centerline length), meters.</summary>
        public const double MinimumLengthMeters = 30.0;

        /// <summary>
        /// The name the player typed for the trail being drawn; empty means the suggested name
        /// (<see cref="TrailNetwork.SuggestName"/>). Cleared after each build.
        /// </summary>
        public string DraftName { get; set; } = "";

        /// <summary>The level of the snow guns the next trail comes with: only what a resort inherits has any (Step 10.5).</summary>
        internal int DraftSnowGuns { get; set; }

        /// <summary>The name the draft will be built with.</summary>
        public string EffectiveDraftName => string.IsNullOrWhiteSpace(DraftName) ? _network.SuggestName() : TrailNames.Normalize(DraftName);
        public float ClickSlopPixels { get => clickSlopPixels; set => clickSlopPixels = Mathf.Max(0f, value); }
        public float GrabRadiusPixels { get => grabRadiusPixels; set => grabRadiusPixels = Mathf.Max(1f, value); }

        public bool IsActive { get; private set; }

        /// <summary>The trail being drawn; null while the tool is inactive or there is no terrain.</summary>
        public TrailDraft Draft { get; private set; }

        /// <summary>
        /// The draft's smoothed, resampled centerline (Step 3.3), rebuilt when the draft changes; null while
        /// there is no draft.
        /// </summary>
        public TrailPath Path
        {
            get
            {
                if (Draft == null || _query == null) return null;
                if (!ReferenceEquals(Draft, _pathDraft) || Draft.Version != _pathVersion)
                {
                    _path.Rebuild(Draft.Points, _query.Field.Frame);
                    _corridor.Rebuild(_path, Draft.WidthMeters, _query.Field.Frame);
                    _ribbon.Rebuild(_path, _corridor, _query);
                    _metrics.Compute(_path, _query);
                    _rating = _metrics.IsValid ? TrailDifficulty.Rate(_metrics.ToProfile(), Draft.WidthMeters, _difficulty) : (DifficultyRating?)null;
                    _pathDraft = Draft;
                    _pathVersion = Draft.Version;
                    UpdateClearingPreview();
                }

                return _path;
            }
        }

        /// <summary>The draft's corridor (both edges and self-intersections, Step 3.4); null while there is no draft.</summary>
        public TrailCorridor Corridor => Path != null ? _corridor : null;

        /// <summary>The draft's surface draped on the terrain (Step 3.5); null while there is no draft.</summary>
        public TrailRibbon Ribbon => Path != null ? _ribbon : null;

        /// <summary>Length, drop and pitch of the draft (Step 3.7); null while there is no draft.</summary>
        public TrailMetrics Metrics => Path != null ? _metrics : null;

        /// <summary>Difficulty of the draft (Step 3.8); null without a two-point draft.</summary>
        public DifficultyRating? Rating => Path != null ? _rating : null;

        /// <summary>Difficulty bands and adjustments (provisional values from the design).</summary>
        public DifficultySettings DifficultySettings => _difficulty;

        /// <summary>Difficulty signs of <see cref="BuiltTrails"/> (same order).</summary>
        public IReadOnlyList<GameObject> BuiltTrailSigns => _builtSignObjects;

        /// <summary>
        /// Trees (indices into the forest's current trees) that building the draft would clear: those
        /// within the forest's clearance of its corridor. Empty without a forest or a two-point draft.
        /// </summary>
        public IReadOnlyList<int> ClearingPreview
        {
            get
            {
                var path = Path;
                if (path == null) return Array.Empty<int>();
                var trees = _forest != null ? _forest.Trees : null;
                if (!ReferenceEquals(trees, _previewTrees)) UpdateClearingPreview(); // the forest changed
                return _clearingPreview;
            }
        }

        /// <summary>Trails built (confirmed) since the terrain was last built, oldest first.</summary>
        public IReadOnlyList<BuiltTrail> BuiltTrails => _network.Trails;

        /// <summary>What building the draft would cost; null without a two-point draft.</summary>
        public TrailQuote? Quote
        {
            get
            {
                var m = Metrics;
                if (m == null || !m.IsValid || Draft == null || Draft.Count < 2) return null;
                return TrailCost.Quote(m.SurfaceLengthMeters, Draft.WidthMeters, ClearingPreview.Count, CostSettings);
            }
        }

        /// <summary>What the draft's top connects to (a built trail it starts from, a station site, or nothing); null without a two-point draft.</summary>
        public TrailEnd? DraftStart => DraftEnd(start: true);

        /// <summary>What the draft's bottom connects to; null without a two-point draft.</summary>
        public TrailEnd? DraftFinish => DraftEnd(start: false);

        /// <summary>Message about the last removal or rename attempt; empty before the first.</summary>
        public string LastNetworkMessage { get; private set; } = "";

        /// <summary>Raised after a built trail is removed.</summary>
        public event Action<TrailDrawingTool, BuiltTrail> TrailRemoved;

        /// <summary>Surface meshes of <see cref="BuiltTrails"/> (same order).</summary>
        public IReadOnlyList<TrailRibbonMesh> BuiltTrailMeshes => _builtMeshes;

        /// <summary>Message about the last build attempt (built, or why not); empty before the first.</summary>
        public string LastConfirmMessage { get; private set; } = "";

        /// <summary>Whether <see cref="LastConfirmMessage"/> says why a trail could not be built.</summary>
        public bool WasRefused { get; private set; }

        void Refuse(string blocker) => (LastConfirmMessage, WasRefused) = (T("can't build: {0}", blocker), true);

        /// <summary>Raised after a trail is built and its trees cleared.</summary>
        public event Action<TrailDrawingTool, BuiltTrail> TrailBuilt;

        /// <summary>Width step of the [ and ] keys, meters.</summary>
        public const double WidthStepMeters = 2.0;

        /// <summary>The terrain under the pointer.</summary>
        public TerrainPick Hover => _hover.Pick;

        /// <summary>Control point under the pointer (or being dragged); −1 if none.</summary>
        public int HoveredPoint { get; private set; } = -1;

        public bool IsDragging => _dragIndex >= 0;
        public int DraggedPoint => _dragIndex;

        /// <summary>Result of the last attempt to add a point; null before the first.</summary>
        public DraftEditResult? LastAddResult { get; private set; }

        public TrailDraftView View => _view;
        public PickMarkers Markers => _markers;

        /// <summary>Raised when the draft's points change.</summary>
        public event Action<TrailDrawingTool> DraftChanged;

        /// <summary>Enter could not build what is drawn (<see cref="LastConfirmMessage"/> says why), or a click was outside the map.</summary>
        public event Action<TrailDrawingTool> Refused;

        Camera ActiveCamera => viewCamera != null ? viewCamera : Camera.main;

        void LateUpdate()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tKey.wasPressedThisFrame && Application.isFocused && !UiFocus.IsTyping)
            {
                if (IsActive) Deactivate();
                else Activate();
            }

            SyncBuiltWithTerrain();
            if (!IsActive) return;
            Step(PointerInput.Read(ActiveCamera, panel));
            UpdateVisuals();
        }

        void OnDisable()
        {
            Deactivate();
            DestroyVisuals();
        }

        void OnDestroy()
        {
            DestroyVisuals();
            DiscardBuilt(removeClearings: false);
        }

        /// <summary>Enters the tool with an empty draft.</summary>
        public void Activate()
        {
            if (IsActive) return;
            var lift = GetComponent<LiftPlacementTool>();
            if (lift != null && lift.IsActive) lift.Deactivate(); // one construction mode at a time; restores picking first
            var facilities = GetComponent<FacilityPlacementTool>();
            if (facilities != null && facilities.IsActive) facilities.Deactivate();
            IsActive = true;
            if (picking != null)
            {
                _pickingWasEnabled = picking.enabled;
                picking.ClearSelection();
                picking.enabled = false;
            }

            _query = null; // Step starts a draft for the current terrain
            _hover.Invalidate();
            LastAddResult = null;
        }

        /// <summary>Leaves the tool, discarding the draft (nothing else was changed by it).</summary>
        public void Deactivate()
        {
            if (!IsActive) return;
            EndDrag(restore: true);
            _click.Cancel();
            SetDraft(null);
            _query = null;
            HoveredPoint = -1;
            _hover.Reset();
            IsActive = false;
            if (picking != null && _pickingWasEnabled) picking.enabled = true;
            UpdateVisuals();
        }

        /// <summary>Takes back the last point of the draft (Backspace, and the interface's button).</summary>
        public void Undo()
        {
            if (Draft == null || IsDragging) return;
            int v = Draft.Version;
            if (Draft.RemoveLast() && Draft.Count > 1) DrawInLast(Draft.Points[Draft.Count - 1]);
            Notify(v);
        }

        /// <summary>Drops the draft and starts over; the tool stays on.</summary>
        public void CancelDraft()
        {
            if (Draft == null || IsDragging) return;
            int v = Draft.Version;
            Draft.Clear();
            Notify(v);
        }

        /// <summary>Sets the width of the draft and of those after it; returns it within the limits.</summary>
        public double SetWidth(double meters)
        {
            if (Draft == null) return _preferredWidth;
            int v = Draft.Version;
            _preferredWidth = Draft.SetWidth(meters);
            Notify(v);
            return _preferredWidth;
        }

        /// <summary>Applies one frame of pointer input while the tool is active.</summary>
        public void Step(in PointerFrame frame)
        {
            if (!IsActive) return;
            var camera = ActiveCamera;
            var query = terrain != null ? terrain.Query : null;
            SyncBuiltWithTerrain();
            if (!ReferenceEquals(query, _query) || Draft == null && query != null)
            {
                // New or rebuilt terrain: a draft on the old one means nothing.
                EndDrag(restore: false);
                _click.Cancel();
                _query = query;
                _forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
                TrailDraft fresh = null;
                if (query != null)
                {
                    fresh = new TrailDraft(query.Field.Frame);
                    fresh.SetWidth(_preferredWidth); // the last width chosen carries over to the next trail
                }

                SetDraft(fresh);
                _hover.Invalidate();
            }

            if (Draft == null) return;

            if (frame.Cancel)
            {
                if (IsDragging) EndDrag(restore: true);
                else if (!Draft.IsEmpty) CancelDraft();
                else
                {
                    Deactivate();
                    return;
                }
            }

            if (frame.Undo && !IsDragging) Undo();

            if (frame.Confirm && !IsDragging)
            {
                if (TryConfirm() == null) Refused?.Invoke(this);
                if (Draft == null) return;
            }

            if (frame.WidthStep != 0) SetWidth(Draft.WidthMeters + frame.WidthStep * WidthStepMeters);

            _hover.Update(frame, terrain, camera, _forest != null ? _forest.Exclusions : null);
            HoveredPoint = IsDragging ? _dragIndex : FindPointUnder(frame, camera);

            if (frame.PrimaryPressed)
            {
                if (HoveredPoint >= 0 && frame.HasPointer && !frame.OverUi && !frame.CameraModifier) BeginDrag(HoveredPoint, frame.Position);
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
                if (_dragEngaged && pick.IsValid)
                {
                    int v = Draft.Version;
                    if (_dragIndex == 0) Draft.Move(0, SnapEnd(pick.Point, start: true));
                    else if (_dragIndex == Draft.Count - 1) DrawInLast(pick.Point);
                    else Draft.Move(_dragIndex, pick.Point);
                    Notify(v);
                }
            }

            if (frame.PrimaryReleased)
            {
                if (IsDragging)
                {
                    EndDrag(restore: false);
                }
                else if (_click.Release(frame, clickSlopPixels) && _hover.Pick.IsValid)
                {
                    int v = Draft.Version;
                    LastAddResult = AddEnd(_hover.Pick.Point);
                    Notify(v);
                    if (LastAddResult == DraftEditResult.OutsideMap) Refused?.Invoke(this);
                }
            }
        }

        /// <summary>Places the hover marker and the draft preview.</summary>
        public void UpdateVisuals()
        {
            if (!enabled || !gameObject.activeInHierarchy)
            {
                return;
            }

            var camera = ActiveCamera;
            if (IsActive && _markers == null) _markers = new PickMarkers(transform, markerMaterial);
            if (IsActive && _view == null) _view = new TrailDraftView(transform, _markers.Material, ribbonMaterial, signTextMaterial);
            if (_view != null) _view.SignLabel = Draft != null ? EffectiveDraftName : "";

            // The hover ring marks where a click adds a point (at the station or the trail that draws it in); over a control point the point itself lights up.
            var hover = IsActive && HoveredPoint < 0 ? _hover.Pick : TerrainPick.Invalid(PickFailure.Miss);
            if (hover.IsValid && Draft != null && terrain.Picker != null)
            {
                var at = SnapEnd(hover.Point, Draft.IsEmpty);
                if (!at.Equals(hover.Point)) hover = terrain.Picker.PickAt(at, _forest != null ? _forest.Exclusions : null);
            }

            _markers?.Update(camera, hover, TerrainPick.Invalid(PickFailure.Miss), IsActive);
            _view?.Update(Draft, Path, Corridor, Ribbon, Metrics, Rating, _query, camera, HoveredPoint, IsActive);
            UpdateHighlight();
        }

        /// <summary>Marks the trees the draft would clear in the forest; unmarks them when inactive.</summary>
        void UpdateHighlight()
        {
            bool want = IsActive && Draft != null && _forest != null && Draft.Count >= 2;
            if (!want)
            {
                if (_highlighting && _forest != null) _forest.ClearHighlight();
                _highlighting = false;
                _highlightDraft = null;
                return;
            }

            var preview = ClearingPreview; // refreshes the path and preview first
            if (_highlighting && ReferenceEquals(Draft, _highlightDraft) && Draft.Version == _highlightVersion && ReferenceEquals(_forest.Trees, _previewTrees)) return;
            _forest.HighlightTrees(preview);
            _highlighting = true;
            _highlightDraft = Draft;
            _highlightVersion = Draft.Version;
        }

        void UpdateClearingPreview()
        {
            _previewTrees = _forest != null ? _forest.Trees : null;
            _clearingPreview.Clear();
            if (_previewTrees == null || Draft == null || _path.Points.Count < 2) return;
            ForestClearing.FindCleared(_previewTrees, _path.Points, Draft.WidthMeters, _forest.Settings.ExclusionClearanceMeters, _clearingPreview);
        }

        /// <summary>Why the draft cannot be built now, or null if it can.</summary>
        public string ConfirmBlocker()
        {
            if (!IsActive || Draft == null) return T("no trail being drawn");
            var path = Path;
            if (Draft.Count < 2 || path == null || path.Points.Count < 2) return T("add at least two points");
            var corridor = Corridor;
            if (path.CrossesItself || corridor.SelfIntersects) return T("fix the shape first") + ShapeNote(path, corridor);
            if (corridor.EdgeLeavesMap) return T("keep the trail on the map");
            if (path.LengthMeters < MinimumLengthMeters) return T("make it at least {0:0} m long", MinimumLengthMeters);
            var metrics = Metrics;
            if (metrics == null || !metrics.IsValid) return T("add at least two points");
            if (metrics.VerticalDropMeters <= 0.0) return T("it ends higher than it starts — draw it downhill");
            var site = TrailSiteCheck.Check(path.Points, _forest != null ? _forest.Exclusions : null);
            if (site.Blocker != null) return T("it {0}", site.Blocker);
            var facilities = GetComponent<FacilityPlacementTool>();
            string building = FacilityObstacles.TrailBlocker(path.Points, Draft.WidthMeters, facilities != null ? facilities.Plan : null);
            if (building != null) return T("it {0}", building); // Step 7.3: buildings stand in the way
            var from = DraftEnd(true);
            var to = DraftEnd(false);
            if (from.HasValue && to.HasValue && from.Value.Kind == TrailEndKind.Lift && !from.Value.IsUpperStation
                && to.Value.Kind == TrailEndKind.Lift && to.Value.LiftId == from.Value.LiftId)
                return T("a connector leads to another lift — end it at a different lift's bottom station");
            string name = _network.NameProblem(EffectiveDraftName);
            if (name != null) return name;
            var quote = Quote;
            var funds = Funds;
            if (quote.HasValue && !funds.CanAfford(quote.Value.Total))
                return T("needs {0}, have {1}", Funds.Format(quote.Value.Total), Funds.Format(funds.Balance));
            return null;
        }

        TrailEnd? DraftEnd(bool start)
        {
            var path = Path;
            if (path == null || Draft.Count < 2 || path.Points.Count < 2) return null;
            var point = start ? Draft.Points[0] : Draft.Points[Draft.Count - 1];
            if (_network.TryFindJunction(point, out var junction) && Distance(junction.Point, point) <= JunctionToleranceMeters) return junction;
            var end = start ? path.Points[0] : path.Points[path.Points.Count - 1];
            // A run starts at a lift's top station (riders unload there) and ends at a lift's bottom station; a
            // connector (Step 6.5a) starts at a lift's bottom station and glides down to another lift's bottom.
            if (LiftStationReach.EndAt(Lifts, point, start, end) is TrailEnd station
                && (start || !station.IsUpperStation || !(DraftEnd(start: true) is TrailEnd top && station.IsSameStation(top)))) return station;
            var site = TrailSiteCheck.Check(path.Points, _forest != null ? _forest.Exclusions : null);
            string name = start ? site.StartsAt : site.EndsAt;
            return name != null ? TrailEnd.AtStation(name, end) : TrailEnd.Open(end);
        }

        /// <summary>How far a draft end may sit from a built centerline and still count as joining it, meters.</summary>
        public const double JunctionToleranceMeters = 0.5;

        /// <summary>A point on a built trail's surface moves to its centerline (a junction); elsewhere it stays.</summary>
        public MapPoint SnapToJunction(MapPoint point) => _network.TryFindJunction(point, out var junction) ? junction.Point : point;

        /// <summary>How far a station may lie above a point clicked for a trail's bottom and still draw it in: guests do not ski uphill, meters.</summary>
        const double MaxClimbToStationMeters = 2.0;

        /// <summary>
        /// Where a trail's top or bottom goes that was put at <paramref name="point"/> (D121): built trails and lift stations are magnets. On a trail's
        /// surface it moves to the centerline, near a station up to the snow packed around it; elsewhere it stays.
        /// </summary>
        public MapPoint SnapEnd(MapPoint point, bool start)
        {
            if (_network.TryFindJunction(point, out var junction)) return junction.Point;
            if (!(LiftStationReach.EndAt(Lifts, point, start, point) is TrailEnd end)) return point;
            var lift = Lifts.Find(end.LiftId);
            var at = (end.IsUpperStation ? lift.Upper : lift.Lower).ApronToward(point, LiftStationReach.ApronMeters);
            bool climbs = !start && _query != null && _query.TryGetHeight(point, out double from) && _query.TryGetHeight(at, out double to) && to - from > MaxClimbToStationMeters;
            return climbs ? point : at; // from there it is a short walk
        }

        /// <summary>What a trail's top or bottom put at <paramref name="point"/> would join: "Fox Run", "Lift 1 top station"; null for nothing.</summary>
        public string JoinsAt(MapPoint point, bool start)
        {
            if (_network.TryFindJunction(point, out var junction)) return _network.Find(junction.TrailId)?.Name;
            return LiftStationReach.EndAt(Lifts, point, start, point)?.StationName;
        }

        /// <summary>Adds a point at the end of the draft; the one before it is no end any more and goes back to where it was clicked.</summary>
        DraftEditResult AddEnd(MapPoint clicked)
        {
            int last = Draft.Count - 1;
            var before = LastDrawnIn;
            if (last > 0 && before.HasValue) Draft.Move(last, before.Value.Clicked);
            var at = SnapEnd(clicked, start: Draft.IsEmpty);
            var result = Draft.Add(at);
            if (result == DraftEditResult.Added) _drawnIn = at.Equals(clicked) ? null : ((TrailDraft, MapPoint, MapPoint)?)(Draft, at, clicked);
            else if (last > 0 && before.HasValue) Draft.Move(last, before.Value.At);
            return result;
        }

        /// <summary>Puts the draft's last point at a place, or at what draws it in there.</summary>
        void DrawInLast(MapPoint place)
        {
            int last = Draft.Count - 1;
            var at = SnapEnd(place, start: false);
            if (Draft.Move(last, at)) _drawnIn = at.Equals(place) ? null : ((TrailDraft, MapPoint, MapPoint)?)(Draft, at, place);
        }

        /// <summary>Where the draft's last point was put, when something near drew it in; null when it lies where it was put.</summary>
        (TrailDraft Draft, MapPoint At, MapPoint Clicked)? LastDrawnIn =>
            _drawnIn.HasValue && ReferenceEquals(_drawnIn.Value.Draft, Draft) && Draft.Count > 0 && Draft.Points[Draft.Count - 1].Equals(_drawnIn.Value.At) ? _drawnIn : null;

        static double Distance(MapPoint a, MapPoint b)
        {
            double de = a.East - b.East, dn = a.North - b.North;
            return Math.Sqrt(de * de + dn * dn);
        }

        /// <summary>
        /// Builds the draft if it can be built: clears the trees its corridor covers, keeps its surface as a
        /// built trail and starts a fresh draft of the same width. Returns the trail, or null (see
        /// <see cref="LastConfirmMessage"/>) leaving everything unchanged.
        /// </summary>
        public BuiltTrail TryConfirm()
        {
            string blocker = ConfirmBlocker();
            if (blocker != null)
            {
                Refuse(blocker);
                return null;
            }

            // Everything was checked above: the trail, its trees and its cost go together, or not at all.
            var path = Path;
            var quote = Quote.Value;
            var start = DraftStart.Value;
            var finish = DraftFinish.Value;
            string name = EffectiveDraftName;
            int id = _network.NextId;
            var zone = ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, path.Points, Draft.WidthMeters, 0.0);
            var rating = _rating ?? TrailDifficulty.Rate(_metrics.ToProfile(), Draft.WidthMeters, _difficulty);
            int cleared = 0;
            var trail = Funds.TryInvest(quote.Total, "Trail: " + name, LedgerCategory.Construction, LedgerSource.Trail(id, name),
                "build:trail:" + id.ToString(CultureInfo.InvariantCulture), () =>
                {
                    _network.TakeId();
                    if (_highlighting && _forest != null) _forest.ClearHighlight();
                    _highlighting = false;
                    cleared = _forest != null ? _forest.ClearTrees(zone) : 0;
                    var built = new BuiltTrail(id, Draft.Points, path.Points, Draft.WidthMeters, zone, cleared, _metrics.ToProfile(), rating, name, quote, start, finish, DraftSnowGuns);
                    _network.Add(built);
                    return built;
                }, () =>
                {
                    _network.Remove(id);
                    _forest?.RemoveClearing(zone.Name);
                });
            if (trail == null)
            {
                Refuse(T("needs {0}, have {1}", Funds.Format(quote.Total), Funds.Format(Funds.Balance)));
                return null;
            }

            _builtQuery = _query;
            AddBuiltMesh(trail);
            AddBuiltSign(trail, path.Points, _corridor.Left, _corridor.Right);
            WasRefused = false;
            LastConfirmMessage = string.Format(CultureInfo.InvariantCulture, "{0} built for {1}: {2} {3}, {4:0} m, drop {5:0} m, {6:0} m wide, {7} tree{8} cleared",
                trail.Name, Funds.Format(quote.Total), rating.Symbol, rating.Name, trail.Profile.SurfaceLengthMeters, trail.Profile.VerticalDropMeters, trail.WidthMeters, cleared, cleared == 1 ? "" : "s");
            DraftName = "";
            DraftSnowGuns = 0;

            var fresh = new TrailDraft(_query.Field.Frame);
            fresh.SetWidth(_preferredWidth);
            _hover.Invalidate();
            LastAddResult = null;
            SetDraft(fresh);
            TrailBuilt?.Invoke(this, trail);
            return trail;
        }

        /// <summary>
        /// Puts saved trails on the empty ground (Step 12.3), shaped again from the points they were drawn with. Nothing is paid, felled or
        /// announced: that happened when they were built, and the clearings come back with the forest.
        /// </summary>
        public void Restore(TrailsState state)
        {
            Deactivate();
            DiscardBuilt(removeClearings: false);
            _query = _builtQuery = terrain.Query;
            foreach (var saved in state.Trails)
            {
                _path.Rebuild(saved.Points.Select(p => new MapPoint(p.Item1, p.Item2)).ToArray(), _query.Field.Frame);
                _corridor.Rebuild(_path, saved.WidthMeters, _query.Field.Frame);
                _ribbon.Rebuild(_path, _corridor, _query);
                _metrics.Compute(_path, _query);
                var profile = _metrics.ToProfile();
                var trail = BuiltTrail.Of(saved, _path.Points, profile, TrailDifficulty.Rate(profile, saved.WidthMeters, _difficulty));
                _network.Add(trail);
                AddBuiltMesh(trail);
                AddBuiltSign(trail, _path.Points, _corridor.Left, _corridor.Right);
            }

            _network.ContinueFrom(state.NextId);
            _network.JoinLifts(Lifts); // a game from before D121 has ends that lie at a station and do not know it
            _query = null;
            _pathDraft = null;
        }

        void AddBuiltMesh(BuiltTrail trail)
        {
            var material = ribbonMaterial != null ? ribbonMaterial : _view != null ? _view.RibbonMaterial : null;
            if (material == null && _builtMaterial == null)
            {
                var shader = Shader.Find(TrailDraftView.RibbonShaderName);
                if (shader != null) _builtMaterial = new Material(shader) { name = "Trail Ribbon (built, runtime)", hideFlags = HideFlags.DontSave };
            }

            if (material == null) material = _builtMaterial;
            if (_builtRoot == null)
            {
                _builtRoot = new GameObject("Built trails") { hideFlags = HideFlags.DontSave };
                _builtRoot.transform.SetParent(transform, false);
            }

            var mesh = new TrailRibbonMesh(_builtRoot.transform, material);
            mesh.GameObject.name = BuiltTrail.ClearingName(trail.Id);
            mesh.SetTint(Color.white);
            mesh.Apply(_ribbon, trail.WidthMeters);
            _builtMeshes.Add(mesh);

            // A built trail is part of the mountain's snow: the terrain paints it, and the strip only stands in for
            // terrain materials that cannot.
            if (terrain != null && terrain.Groomed != null)
            {
                terrain.Groomed.SetTrail(BuiltTrail.ClearingName(trail.Id), trail.Centerline, trail.WidthMeters);
                mesh.Renderer.enabled = !terrain.PaintsGroomedSnow;
            }
        }

        void AddBuiltSign(BuiltTrail trail, IReadOnlyList<MapPoint> centerline, IReadOnlyList<MapPoint> left, IReadOnlyList<MapPoint> right)
        {
            if (_builtSigns == null) _builtSigns = new TrailSigns(null, signTextMaterial);
            GameObject sign = null;
            if (_builtSigns.Material != null && TrailSigns.TryPlacement(centerline, left, right, _query, out var position, out float yaw))
            {
                sign = _builtSigns.Create(_builtRoot.transform, BuiltTrail.ClearingName(trail.Id) + " sign");
                _builtSigns.Place(sign, trail.Difficulty.Level, trail.Name, position, yaw);
            }

            _builtSignObjects.Add(sign); // same order as the trails; null if it could not be placed
        }

        /// <summary>Sign maker of the built trails' signs (to read what they show); null before the first build.</summary>
        public TrailSigns BuiltSigns => _builtSigns;

        /// <summary>
        /// Renames a built trail and its sign. Returns why not (nothing changed), or null.
        /// </summary>
        public string RenameTrail(int id, string name)
        {
            string problem = _network.Rename(id, name);
            if (problem != null)
            {
                LastNetworkMessage = "can't rename: " + problem;
                return problem;
            }

            var trail = _network.Find(id);
            int index = IndexOf(id);
            var sign = index >= 0 ? _builtSignObjects[index] : null;
            if (sign != null) _builtSigns.Place(sign, trail.Difficulty.Level, trail.Name, sign.transform.position, sign.transform.eulerAngles.y);
            LastNetworkMessage = "renamed to " + trail.Name;
            return null;
        }

        /// <summary>Why a built trail cannot be removed now, or null.</summary>
        public string RemovalBlocker(int id) => _network.RemovalBlocker(id);

        /// <summary>
        /// Removes a built trail: its surface, sign and network entry go; the cleared trees stay cleared
        /// (felled trees do not grow back) and nothing is refunded. Refused, changing nothing, while another
        /// trail joins it. Returns why not, or null.
        /// </summary>
        public string RemoveTrail(int id)
        {
            var trail = _network.Find(id);
            string blocker = _network.RemovalBlocker(id);
            if (blocker != null)
            {
                LastNetworkMessage = "can't remove: " + blocker;
                return blocker;
            }

            int index = IndexOf(id);
            _network.Remove(id);
            if (terrain != null) terrain.Groomed?.Remove(BuiltTrail.ClearingName(id));
            if (index >= 0)
            {
                _builtMeshes[index].Destroy();
                _builtMeshes.RemoveAt(index);
                if (_builtSignObjects[index] != null) _builtSigns.Release(_builtSignObjects[index]);
                _builtSignObjects.RemoveAt(index);
            }

            LastNetworkMessage = trail.Name + " removed (its clearing stays)";
            TrailRemoved?.Invoke(this, trail);
            return null;
        }

        int IndexOf(int id)
        {
            var trails = _network.Trails;
            for (int i = 0; i < trails.Count; i++) if (trails[i].Id == id) return i;
            return -1;
        }

        /// <summary>Built trails belong to the terrain they were built on; a rebuilt terrain discards them.</summary>
        void SyncBuiltWithTerrain()
        {
            if (_network.Count == 0) return;
            var query = terrain != null ? terrain.Query : null;
            if (ReferenceEquals(query, _builtQuery)) return;
            DiscardBuilt(removeClearings: true);
        }

        void DiscardBuilt(bool removeClearings)
        {
            var forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
            if (removeClearings && forest != null)
                foreach (var trail in _network.Trails) forest.RemoveClearing(trail.Clearing.Name);
            if (terrain != null && terrain.Groomed != null)
                foreach (var trail in _network.Trails) terrain.Groomed.Remove(BuiltTrail.ClearingName(trail.Id));
            foreach (var mesh in _builtMeshes) mesh.Destroy();
            _builtMeshes.Clear();
            _builtSignObjects.Clear(); // children of the built root, destroyed with it
            _builtSigns?.Destroy();
            _builtSigns = null;
            _network.Clear();
            _builtQuery = null;
            if (_builtRoot != null)
            {
                if (Application.isPlaying) Destroy(_builtRoot);
                else DestroyImmediate(_builtRoot);
            }

            _builtRoot = null;
            if (!removeClearings && _builtMaterial != null)
            {
                if (Application.isPlaying) Destroy(_builtMaterial);
                else DestroyImmediate(_builtMaterial);
                _builtMaterial = null;
            }
        }

        public void DestroyVisuals()
        {
            if (_highlighting && _forest != null) _forest.ClearHighlight();
            _highlighting = false;
            _markers?.Destroy();
            _markers = null;
            _view?.Destroy();
            _view = null;
        }

        /// <summary>Readout lines for the inspection panel.</summary>
        public string StatusLine()
        {
            if (!IsActive) return "Trail     tool off  [T]";
            if (Draft == null) return "Trail     no terrain";
            if (Draft.IsEmpty && LastConfirmMessage.Length > 0 && !WasRefused) return "Trail     " + LastConfirmMessage + " · click to start the next";
            string last = LastAddResult == DraftEditResult.TooClose ? "  (too close to the last point)"
                : LastAddResult == DraftEditResult.OutsideMap ? "  (outside the map)" : "";
            var path = Path;
            var corridor = Corridor;
            int clears = Draft.Count >= 2 ? ClearingPreview.Count : 0;
            string clearing = Draft.Count >= 2 && _forest != null ? string.Format(CultureInfo.InvariantCulture, ", clears {0} tree{1}", clears, clears == 1 ? "" : "s") : "";
            string refused = WasRefused ? "  (" + LastConfirmMessage + ")" : "";
            return string.Format(CultureInfo.InvariantCulture, "Trail     {0} point{1}, {2:0} m, {3:0} m wide{4}{5}{6}{7}{8}",
                Draft.Count, Draft.Count == 1 ? "" : "s", path != null ? path.LengthMeters : 0.0, Draft.WidthMeters, clearing,
                IsDragging ? "  · moving point " + (_dragIndex + 1) : "", ShapeNote(path, corridor), last, refused);
        }

        /// <summary>
        /// Cost readout of the draft for the panel: "Cost      $10,760 (base $1,000 · grading $7,200 · 64 trees $2,560) · upkeep $96 + grooming $144/day · cash $50,000";
        /// empty without a two-point draft.
        /// </summary>
        public string QuoteLine()
        {
            if (!IsActive || Draft == null || Draft.Count < 2) return "";
            var quote = Quote;
            if (!quote.HasValue) return "";
            var q = quote.Value;
            var funds = Funds;
            return string.Format(CultureInfo.InvariantCulture, "Cost      {0} (base {1} · grading {2} · {3} tree{4} {5}) · upkeep {6} + grooming {9}/day · cash {7}{8}",
                Funds.Format(q.Total), Funds.Format(q.BaseCost), Funds.Format(q.Grading), q.Trees, q.Trees == 1 ? "" : "s", Funds.Format(q.Clearing),
                Funds.Format(q.DailyMaintenance), funds.Unlimited ? "unlimited (sandbox)" : Funds.Format(funds.Balance),
                !funds.CanAfford(q.Total) ? "  · not enough cash" : "", Funds.Format(q.NightlyGrooming));
        }

        /// <summary>"Build     Enter to build" or "Build     not yet: …" for the panel; empty without a two-point draft.</summary>
        public string BuildLine()
        {
            if (!IsActive || Draft == null || Draft.Count < 2) return "";
            string blocker = ConfirmBlocker();
            return blocker == null ? "Build     ready — Enter builds " + EffectiveDraftName : "Build     not yet: " + blocker;
        }

        /// <summary>Where the draft's ends connect: "Ends      starts from Fox Run · ends at the Base pad"; empty without a two-point draft.</summary>
        public string EndsLine()
        {
            if (!IsActive || Draft == null || Draft.Count < 2) return "";
            var start = DraftStart;
            var finish = DraftFinish;
            if (!start.HasValue || !finish.HasValue) return "";
            return "Ends      " + DescribeEnd(start.Value, true, _network) + " · " + DescribeEnd(finish.Value, false, _network);
        }

        /// <summary>"starts from Fox Run", "ends at the Base pad", "top on open snow".</summary>
        public static string DescribeEnd(TrailEnd end, bool start, TrailNetwork network)
        {
            switch (end.Kind)
            {
                case TrailEndKind.Trail:
                    var other = network != null ? network.Find(end.TrailId) : null;
                    string name = other != null ? other.Name : BuiltTrail.ClearingName(end.TrailId);
                    return (start ? "starts from " : "joins ") + name + string.Format(CultureInfo.InvariantCulture, " at {0:0} m", end.DistanceMeters);
                case TrailEndKind.Station:
                case TrailEndKind.Lift:
                    return (start ? "starts at the " : "ends at the ") + end.StationName;
                default:
                    return start ? "top on open snow" : "bottom on open snow";
            }
        }

        /// <summary>Profile readout of the draft for the panel; empty without a two-point draft.</summary>
        public string MetricsLine()
        {
            if (!IsActive || Draft == null || Draft.Count < 2) return "";
            var m = Metrics;
            if (m == null || !m.IsValid) return "";
            return DescribeProfile(m.ToProfile());
        }

        /// <summary>Difficulty readout of the draft for the panel; empty without a rating.</summary>
        public string DifficultyLine()
        {
            if (!IsActive || Draft == null || Draft.Count < 2) return "";
            var rating = Rating;
            return rating.HasValue ? DescribeDifficulty(rating.Value) : "";
        }

        /// <summary>"Difficulty ■ Blue square — 62% of it blue (10–20°), average 12.3°, steepest 17.2°".</summary>
        public static string DescribeDifficulty(DifficultyRating rating) =>
            "Difficulty " + rating.Symbol + " " + rating.Name + " — " + rating.DecidingFactor();

        /// <summary>"Profile   drop … · surface … · average …° · steepest …° over … m" and any uphill warning.</summary>
        public static string DescribeProfile(TrailProfile p)
        {
            string line = string.Format(CultureInfo.InvariantCulture, "Profile   drop {0:0} m · surface {1:0} m · average {2:0.0}° · steepest {3:0.0}° over {4:0} m",
                p.VerticalDropMeters, p.SurfaceLengthMeters, p.AverageAngleDegrees, p.SteepestSustainedDegrees, p.WindowMeters);
            if (p.VerticalDropMeters < 0.0) return line + "  · ends higher than it starts";
            if (p.HasSustainedUphill) return line + string.Format(CultureInfo.InvariantCulture, "  · uphill stretch (climbs {0:0.0}°)", p.SteepestClimbDegrees);
            return line;
        }

        /// <summary>The most important shape problem of the draft, or empty.</summary>
        public static string ShapeNote(TrailPath path, TrailCorridor corridor)
        {
            if (path == null || corridor == null || path.Points.Count < 2) return "";
            if (path.CrossesItself || corridor.Overlaps) return "  · " + T("overlaps itself");
            if (corridor.TooTight) return "  · " + T("turn too tight for this width (radius {0:0} m)", corridor.MinTurnRadiusMeters);
            if (corridor.EdgesCross) return "  · " + T("edges cross");
            if (corridor.EdgeLeavesMap) return "  · " + T("edge leaves the map");
            if (path.StraightenedSpans > 0) return "  · " + T("tight turn eased");
            return "";
        }

        public const string HintLine = "          click add · drag move · [ ] width · Enter build · Backspace undo · Esc cancel · T exit\n          start or end near a lift station or on a built trail to join it";

        int FindPointUnder(in PointerFrame frame, Camera camera)
        {
            if (!frame.HasPointer || frame.OverUi || camera == null || _query == null) return -1;
            var points = Draft.Points;
            var mapFrame = _query.Field.Frame;
            int best = -1;
            float bestDistance = grabRadiusPixels;
            for (int i = 0; i < points.Count; i++)
            {
                var world = mapFrame.MapToWorld(points[i], _query.HeightAt(points[i]));
                var screen = camera.WorldToScreenPoint(new Vector3((float)world.X, (float)world.Y, (float)world.Z));
                if (screen.z <= 0f) continue;
                float d = Vector2.Distance(new Vector2(screen.x, screen.y), frame.Position);
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }

            return best;
        }

        void BeginDrag(int index, Vector2 position)
        {
            _dragIndex = index;
            _dragEngaged = false;
            _dragStart = position;
            _dragOriginal = Draft.Points[index];
            _drawnInBeforeDrag = _drawnIn;
            _click.Cancel();
            if (cameraController != null) cameraController.PrimaryDragCaptured = true;
        }

        void EndDrag(bool restore)
        {
            if (_dragIndex < 0) return;
            if (restore && Draft != null && _dragIndex < Draft.Count)
            {
                int v = Draft.Version;
                Draft.Move(_dragIndex, _dragOriginal);
                _drawnIn = _drawnInBeforeDrag;
                Notify(v);
            }

            _dragIndex = -1;
            _dragEngaged = false;
            if (cameraController != null) cameraController.PrimaryDragCaptured = false;
        }

        void SetDraft(TrailDraft draft)
        {
            if (ReferenceEquals(draft, Draft)) return;
            Draft = draft;
            DraftChanged?.Invoke(this);
        }

        void Notify(int versionBefore)
        {
            if (Draft.Version == versionBefore) return;
            if (WasRefused) (LastConfirmMessage, WasRefused) = ("", false);
            DraftChanged?.Invoke(this);
        }
    }
}
