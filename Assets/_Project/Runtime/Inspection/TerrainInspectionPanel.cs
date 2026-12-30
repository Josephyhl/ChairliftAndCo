using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChairliftCo.Runtime.Inspection
{
    /// <summary>
    /// Development inspection panel: shows the terrain under the pointer (its nearest sample's elevation,
    /// slope, grade, aspect and band, exactly as <see cref="TerrainQuery"/> reports them), marks that
    /// sample on screen, and toggles the slope overlay. Also shows the view heading and a scale reference.
    /// </summary>
    /// <remarks>
    /// Keys: O toggles the slope overlay, I toggles this panel. Step 3.9: while drawing a trail the panel
    /// shows its name field, connections, quote and whether it can be built; with the trail tool off, a
    /// selected built trail shows its details, a rename field and a two-click Remove button. Shortcuts are
    /// ignored while a name field has the keyboard (<see cref="UiFocus"/>).
    /// </remarks>
    [AddComponentMenu("Chairlift & Co./Terrain Inspection Panel")]
    public sealed class TerrainInspectionPanel : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;
        [Tooltip("Camera used for picking; the main camera when empty.")]
        [SerializeField] Camera viewCamera;
        [SerializeField] bool showPanel = true;
        [Tooltip("Construction input test mode whose hover and selection the panel shows (optional).")]
        [SerializeField] TerrainPickingMode picking;
        [Tooltip("Trail drawing tool whose draft the panel shows (optional).")]
        [SerializeField] TrailDrawingTool trailTool;
        [Tooltip("Lift placement tool whose proposal the panel shows (optional).")]
        [SerializeField] LiftPlacementTool liftTool;
        [Tooltip("Facility placement tool whose footprints the panel shows (optional).")]
        [SerializeField] FacilityPlacementTool facilityTool;
        [Tooltip("Guest roster whose counts the panel shows (optional).")]
        [SerializeField] ResortGuests guests;
        [Tooltip("Guest traffic whose skiers the panel counts (optional).")]
        [SerializeField] GuestTraffic traffic;
        [Tooltip("Business panel sharing the screen (optional): clicks on it are not clicks on the terrain.")]
        [SerializeField] BusinessPanel business;

        /// <summary>Panel area in IMGUI coordinates (origin top-left).</summary>
        public static readonly Rect PanelArea = new Rect(12, 12, 560, 660);

        /// <summary>Where the guest inspector shows beside the panel while a guest is selected (Step 6.9).</summary>
        public static readonly Rect GuestArea = new Rect(584, 12, 640, 470);

        /// <summary>[G] selects the guest within this many meters of the pointer.</summary>
        public const double GuestPickMeters = 25.0;

        public const string DraftNameControl = "trail-draft-name";
        public const string RenameControl = "trail-rename";

        static readonly string[] CompassPoints = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        GUIStyle _style;
        Texture2D _swatch;
        int _renameId;
        string _renameText = "";
        int _confirmRemoveId;
        int _pendingRemoveId;
        int _guestId;

        public TerrainView Terrain
        {
            get => terrain;
            set => terrain = value;
        }

        public Camera ViewCamera
        {
            get => viewCamera;
            set => viewCamera = value;
        }

        public bool ShowPanel
        {
            get => showPanel;
            set => showPanel = value;
        }

        public TerrainPickingMode Picking
        {
            get => picking;
            set => picking = value;
        }

        public TrailDrawingTool TrailTool
        {
            get => trailTool;
            set => trailTool = value;
        }

        public LiftPlacementTool LiftTool
        {
            get => liftTool;
            set => liftTool = value;
        }

        public FacilityPlacementTool FacilityTool
        {
            get => facilityTool;
            set => facilityTool = value;
        }

        public ResortGuests Guests
        {
            get => guests;
            set => guests = value;
        }

        public GuestTraffic Traffic
        {
            get => traffic;
            set => traffic = value;
        }

        /// <summary>"Mode      inspect · trail [T] · lift [L] · facility [B]" with the active mode in capitals (facility only with the tool).</summary>
        public string ModeLine()
        {
            bool trail = trailTool != null && trailTool.isActiveAndEnabled && trailTool.IsActive;
            bool lift = liftTool != null && liftTool.isActiveAndEnabled && liftTool.IsActive;
            bool hasFacility = facilityTool != null && facilityTool.isActiveAndEnabled;
            bool facility = hasFacility && facilityTool.IsActive;
            string Mark(string name, bool on) => on ? "[" + name.ToUpperInvariant() + "]" : name;
            string line = "Mode      " + Mark("inspect", !trail && !lift && !facility) + " · " + Mark("trail", trail) + " [T] · " + Mark("lift", lift) + " [L]";
            return hasFacility ? line + " · " + Mark("facility", facility) + " [B]" : line;
        }

        /// <summary>
        /// Whether a screen position (pixels, origin bottom-left) is over the shown panel, so pointer
        /// input there belongs to the panel rather than the terrain.
        /// </summary>
        public bool BlocksPointer(Vector2 screenPosition, float screenHeight)
        {
            var p = new Vector2(screenPosition.x, screenHeight - screenPosition.y);
            if (business != null && business.Covers(p, Screen.width, screenHeight)) return true;
            if (!showPanel || !isActiveAndEnabled) return false;
            return PanelArea.Contains(p) || _guestId != 0 && GuestArea.Contains(p) || LiftPicker.IsShown(liftTool) && LiftPicker.Area(Screen.width, screenHeight).Contains(p);
        }

        /// <summary>The cards for choosing a lift model (D73), shown with the panel while the lift tool is on.</summary>
        public LiftPicker LiftCards => _liftCards ??= new LiftPicker();
        LiftPicker _liftCards;

        /// <summary>The guest the inspector shows (Step 6.9), or 0 for none.</summary>
        public int SelectedGuestId
        {
            get => _guestId;
            set => _guestId = value;
        }

        /// <summary>Selects the guest skiing, walking or queueing nearest <paramref name="point"/> (within <see cref="GuestPickMeters"/>); false when none is near.</summary>
        public bool SelectNearestGuest(MapPoint point)
        {
            var guest = traffic != null ? traffic.NearestGuest(point, GuestPickMeters) : null;
            if (guest == null) return false;
            _guestId = guest.Id;
            return true;
        }

        /// <summary>Selects the next (or previous) guest at the resort by id, wrapping around; false when nobody is there.</summary>
        public bool SelectNextGuest(int step)
        {
            if (guests == null) return false;
            var here = new List<int>();
            foreach (var g in guests.Roster.Guests)
                if (ChairliftCo.Core.Guests.GuestNeeds.Present(g.State)) here.Add(g.Id);
            if (here.Count == 0) return false;
            int at = here.BinarySearch(_guestId);
            if (at >= 0) at = ((at + (step >= 0 ? 1 : -1)) % here.Count + here.Count) % here.Count;
            else
            {
                at = ~at; // the first above the current id
                if (step < 0) at--;
                at = (at % here.Count + here.Count) % here.Count;
            }

            _guestId = here[at];
            return true;
        }

        /// <summary>The guest inspector's lines for the selected guest (empty without one).</summary>
        public List<string> GuestLines() => _guestId != 0 && traffic != null ? traffic.InspectGuest(_guestId) : new List<string>();

        /// <summary>Inspection of the point under the pointer this frame; null when the pointer is off the terrain.</summary>
        public TerrainInspection? Current { get; private set; }

        /// <summary>The game's interface (D96) is there and uses O and G itself.</summary>
        public bool LettersTaken { get; set; }

        void Update()
        {
            UpdateLiftCards();
            var keyboard = UiFocus.IsTyping ? null : Keyboard.current;
            if (keyboard != null)
            {
                if (!LettersTaken && keyboard.oKey.wasPressedThisFrame && terrain != null) terrain.SetSlopeOverlayVisible(!terrain.SlopeOverlayVisible);
                if (keyboard.iKey.wasPressedThisFrame) showPanel = !showPanel;
                if (!LettersTaken && keyboard.gKey.wasPressedThisFrame && Current.HasValue) SelectNearestGuest(Current.Value.Point);
                if (keyboard.periodKey.wasPressedThisFrame) SelectNextGuest(1);
                if (keyboard.commaKey.wasPressedThisFrame) SelectNextGuest(-1);
            }

            if (picking != null && picking.isActiveAndEnabled)
            {
                // Reuse the test mode's hover instead of picking the same pointer twice.
                Current = picking.Hover.IsValid ? picking.Hover.Inspection : (TerrainInspection?)null;
                return;
            }

            var mouse = Mouse.current;
            Current = mouse != null ? Pick(mouse.position.ReadValue()) : null;
        }

        /// <summary>Inspects the terrain under a screen position (pixels, origin bottom-left).</summary>
        public TerrainInspection? Pick(Vector2 screenPosition)
        {
            var camera = viewCamera != null ? viewCamera : Camera.main;
            if (camera == null || terrain == null || terrain.Query == null) return null;

            var pick = TerrainPointer.Pick(terrain, camera, screenPosition);
            return pick.IsValid ? pick.Inspection : (TerrainInspection?)null;
        }

        /// <summary>Inspection of a map point with the terrain's slope window (what the panel and overlay show).</summary>
        public TerrainInspection InspectAt(MapPoint point) => TerrainInspector.Inspect(terrain.Query, point, terrain.SlopeWindowMeters);

        /// <summary>The panel's text lines for an inspection (also used by tests to compare with query results).</summary>
        public static List<string> Describe(TerrainInspection inspection, double windowMeters)
        {
            var c = CultureInfo.InvariantCulture;
            var s = inspection.Slope;
            var lines = new List<string>
            {
                string.Format(c, "Pointer   E {0:0.0} m  N {1:0.0} m  height {2:0.0} m", inspection.Point.East, inspection.Point.North, inspection.HeightAtPoint),
                string.Format(c, "Sample    ({0}, {1}) at E {2:0} m  N {3:0} m", inspection.Sample.Column, inspection.Sample.Row, inspection.SamplePoint.East, inspection.SamplePoint.North),
                string.Format(c, "Elevation {0:0.0} m", inspection.SampleElevation),
                string.Format(c, "Slope     {0:0.0}°  ({1:0.0} % grade, {2:0} m window)", s.InclinationDegrees, s.GradePercent, windowMeters),
                s.HasAspect
                    ? string.Format(c, "Aspect    {0:0}° {1} (faces downhill)", s.AspectDegrees, Compass(s.AspectDegrees))
                    : "Aspect    flat, none",
                "Band      " + SlopeBands.Label(inspection.Band),
            };
            return lines;
        }

        /// <summary>Whether the point lies in a protected starter site, a clearing or open land.</summary>
        public static string DescribeLand(ExclusionMask mask, MapPoint point)
        {
            if (mask == null || !mask.TryFindZone(point, out var zone)) return "Land      open";
            return (zone.Kind == ExclusionKind.Protected ? "Land      protected — " : "Land      cleared — ") + zone.Name;
        }

        /// <summary>One readout line for a pick: map point, elevation, slope and land, or why there is none.</summary>
        public static string DescribePick(string label, TerrainPick pick)
        {
            if (!pick.IsValid)
            {
                return label + " " + (pick.Failure == PickFailure.BlockedByUi ? "over UI" : pick.Failure == PickFailure.Miss ? "none (off terrain)" : "none");
            }

            string land = pick.Land == LandUse.Open ? "open" : (pick.Land == LandUse.Protected ? "protected" : "cleared") + " — " + pick.ZoneName;
            return string.Format(CultureInfo.InvariantCulture, "{0} E {1:0.0} N {2:0.0}  {3:0.0} m  {4:0.0}°  {5}",
                label, pick.Point.East, pick.Point.North, pick.Elevation, pick.SlopeDegrees, land);
        }

        public static string Compass(double bearingDegrees)
        {
            int index = (int)System.Math.Floor((bearingDegrees + 22.5) / 45.0) % 8;
            return CompassPoints[index < 0 ? index + 8 : index];
        }

        void OnDisable()
        {
            UiFocus.IsTyping = false;
            _liftCards?.Refresh(liftTool, false, transform, Screen.width, Screen.height, Vector2.zero);
        }

        void OnDestroy() => _liftCards?.Dispose();

        void UpdateLiftCards()
        {
            if (_liftCards == null && !LiftPicker.IsShown(liftTool)) return;
            var mouse = Mouse.current;
            var at = mouse != null ? mouse.position.ReadValue() : new Vector2(-1f, -1f);
            var pointer = new Vector2(at.x, Screen.height - at.y);
            if (showPanel && LiftPicker.IsShown(liftTool) && mouse != null && mouse.leftButton.wasPressedThisFrame
                && LiftPicker.CardAt(pointer, Screen.width, Screen.height) is LiftPreset chosen) liftTool.Preset = chosen;
            LiftCards.Refresh(liftTool, showPanel, transform, Screen.width, Screen.height, pointer);
        }

        void OnGUI()
        {
            if (!showPanel || terrain == null || terrain.Query == null)
            {
                UiFocus.IsTyping = false;
                return;
            }

            if (Event.current.type == EventType.Layout && _pendingRemoveId != 0)
            {
                // Removing changes the panel's controls, so it waits for the next layout pass.
                if (trailTool != null) trailTool.RemoveTrail(_pendingRemoveId);
                _pendingRemoveId = 0;
                _renameId = 0;
            }

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = false };
                _swatch = Texture2D.whiteTexture;
            }

            var camera = viewCamera != null ? viewCamera : Camera.main;
            GUILayout.BeginArea(PanelArea, GUI.skin.box);
            GUILayout.Label("Terrain inspection", _style);

            if (Current.HasValue)
            {
                foreach (var line in Describe(Current.Value, terrain.SlopeWindowMeters)) GUILayout.Label(line, _style);
                var forest = terrain.GetComponent<ForestView>();
                if (forest != null) GUILayout.Label(DescribeLand(forest.Exclusions, Current.Value.Point), _style);
            }
            else
            {
                GUILayout.Label("Point at the terrain to inspect it.", _style);
            }

            if (picking != null && picking.isActiveAndEnabled)
            {
                GUILayout.Label(DescribePick("Hover    ", picking.Hover), _style);
                GUILayout.Label(DescribePick("Selected ", picking.Selection), _style);
                GUILayout.Label("Select    left click   clear [Esc]", _style);
            }

            bool typingField = false;
            GUILayout.Label(ModeLine(), _style);
            if (facilityTool != null && facilityTool.isActiveAndEnabled && facilityTool.IsActive)
            {
                foreach (string line in new[] { facilityTool.StatusLine(), facilityTool.KindLine(), facilityTool.CostLine(), facilityTool.GroundLine(), facilityTool.AccessLine(), facilityTool.PathsLine(), facilityTool.FoodLine(), facilityTool.OpsLine(traffic != null ? traffic.ServiceSeconds : 0.0), facilityTool.StaffLine() })
                    if (line.Length > 0) GUILayout.Label(line, _style);
                foreach (string line in facilityTool.IssueLines()) GUILayout.Label(line, _style);
                string placed = facilityTool.PlacedLine();
                if (placed.Length > 0) GUILayout.Label(placed, _style);
                GUILayout.Label(FacilityPlacementTool.HintLine, _style);
            }
            else if (liftTool != null && liftTool.isActiveAndEnabled && liftTool.IsActive)
            {
                GUILayout.Label(liftTool.StatusLine(), _style);
                string line = liftTool.MetricsLine();
                if (line.Length > 0) GUILayout.Label(line, _style);
                string stations = liftTool.StationsLine();
                if (stations.Length > 0) GUILayout.Label(stations, _style);
                string profile = liftTool.ProfileLine();
                if (profile.Length > 0) GUILayout.Label(profile, _style);
                string towers = liftTool.TowersLine();
                if (towers.Length > 0) GUILayout.Label(towers, _style);
                string cable = liftTool.CableLine();
                if (cable.Length > 0) GUILayout.Label(cable, _style);
                string chairs = liftTool.ChairsLine();
                if (chairs.Length > 0) GUILayout.Label(chairs, _style);
                string capacity = liftTool.CapacityLine();
                if (capacity.Length > 0) GUILayout.Label(capacity, _style);
                string cost = liftTool.QuoteLine();
                if (cost.Length > 0) GUILayout.Label(cost, _style);
                string build = liftTool.BuildLine();
                if (build.Length > 0) GUILayout.Label(build, _style);
                var chart = liftTool.ProfileChart;
                if (chart != null)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Profile  ", _style, GUILayout.Width(80));
                    GUILayout.Box(chart, GUIStyle.none, GUILayout.Width(LiftPlacementTool.ChartWidth), GUILayout.Height(LiftPlacementTool.ChartHeight));
                    GUILayout.EndHorizontal();
                }

                var issues = liftTool.IssueLines();
                for (int i = 0; i < issues.Count && i < 7; i++) GUILayout.Label(issues[i], _style);
                GUILayout.Label(LiftPlacementTool.HintLine, _style);
            }
            else if (trailTool != null && trailTool.isActiveAndEnabled)
            {
                GUILayout.Label(trailTool.StatusLine(), _style);
                if (trailTool.IsActive && trailTool.Draft != null)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Name     ", _style, GUILayout.Width(80));
                    GUI.SetNextControlName(DraftNameControl);
                    string shown = trailTool.EffectiveDraftName;
                    string typed = GUILayout.TextField(shown, TrailNames.MaxLength + 8, GUILayout.Width(220));
                    if (typed != shown) trailTool.DraftName = typed;
                    typingField = true;
                    GUILayout.EndHorizontal();
                }

                foreach (string line in new[] { trailTool.EndsLine(), trailTool.QuoteLine(), trailTool.DifficultyLine(), trailTool.MetricsLine(), trailTool.BuildLine() })
                    if (line.Length > 0) GUILayout.Label(line, _style);
                if (trailTool.IsActive) GUILayout.Label(TrailDrawingTool.HintLine, _style);
                else typingField |= DrawSelectedTrail();
                GUILayout.Label("Cash      " + (trailTool.Funds.Unlimited ? "unlimited (sandbox), " + Funds.Format(trailTool.Funds.Spent) + " spent" : Funds.Format(trailTool.Funds.Balance))
                    + string.Format(CultureInfo.InvariantCulture, " · {0} trail{1} built", trailTool.BuiltTrails.Count, trailTool.BuiltTrails.Count == 1 ? "" : "s"), _style);
            }

            if (liftTool != null && liftTool.isActiveAndEnabled) DrawBuiltLifts();
            if (facilityTool != null && facilityTool.isActiveAndEnabled && !facilityTool.IsActive && facilityTool.Plan.Count > 0) GUILayout.Label(facilityTool.PlacedLine(), _style);
            if (guests != null)
            {
                var roster = guests.Roster;
                GUILayout.Label(roster.SummaryLine(), _style);
                if (roster.Count > 0)
                {
                    var mix = roster.Mix();
                    GUILayout.Label(mix.ProfileLine(), _style);
                    GUILayout.Label(roster.MixLine(), _style);
                    GUILayout.Label(mix.BudgetLine(), _style);
                    GUILayout.Label(mix.BudgetBandsLine(), _style);
                }
            }

            if (trailTool != null && liftTool != null && (trailTool.Network.Count > 0 || liftTool.Lifts.Count > 0))
            {
                var graph = Graph();
                GUILayout.Label(graph.SummaryLine(), _style);
                GUILayout.Label(ResortReach.FromBase(graph, ResortPaths.OpenLifts(liftTool.Lifts)).SummaryLine(trailTool.Network, liftTool.Lifts), _style);
            }

            if (traffic != null)
            {
                string day = traffic.DayLine();
                if (day != null) GUILayout.Label(day, _style);
                GUILayout.Label(traffic.StatusLine(), _style);
                string lifts = traffic.LiftStatusLine();
                if (lifts != null) GUILayout.Label(lifts, _style);
                string waits = traffic.WaitLine();
                if (waits != null) GUILayout.Label(waits, _style);
                string runs = traffic.ChoiceLine();
                if (runs != null) GUILayout.Label(runs, _style);
                string picks = traffic.LiftChoiceLine();
                if (picks != null) GUILayout.Label(picks, _style);
                string needs = traffic.NeedsLine();
                if (needs != null) GUILayout.Label(needs, _style);
                string parkingLine = traffic.ParkingLine();
                if (parkingLine != null) GUILayout.Label(parkingLine, _style);
                string tickets = traffic.TicketsLine();
                if (tickets != null) GUILayout.Label(tickets, _style);
                string rentals = traffic.RentalsLine();
                if (rentals != null) GUILayout.Label(rentals, _style);
                string meals = traffic.MealsLine();
                if (meals != null) GUILayout.Label(meals, _style);
                string mood = traffic.MoodLine();
                if (mood != null) GUILayout.Label(mood, _style);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Guests    inspect: [G] near the pointer · [,] [.] previous/next", _style);
                if (GUILayout.Button("◀", GUILayout.Width(28))) SelectNextGuest(-1);
                if (GUILayout.Button("▶", GUILayout.Width(28))) SelectNextGuest(1);
                GUILayout.EndHorizontal();
            }

            if (camera != null)
            {
                float heading = camera.transform.eulerAngles.y;
                GUILayout.Label(string.Format(CultureInfo.InvariantCulture, "View      heading {0:0}° {1}; north is {2:0}° {3}",
                    heading, Compass(heading), Mathf.Abs(Mathf.DeltaAngle(heading, 0f)), Mathf.DeltaAngle(heading, 0f) <= 0 ? "to the left" : "to the right"), _style);
                GUILayout.Label(ScaleLine(camera), _style);
            }

            GUILayout.Label(string.Format("Slope overlay {0}  [O]   panel [I]", terrain.SlopeOverlayVisible ? "on" : "off"), _style);
            if (terrain.SlopeOverlayVisible)
            {
                for (int band = 0; band < 4; band++)
                {
                    GUILayout.BeginHorizontal();
                    var previous = GUI.color;
                    GUI.color = TerrainView.BandColors[band];
                    GUILayout.Label(_swatch, GUILayout.Width(14), GUILayout.Height(14));
                    GUI.color = previous;
                    GUILayout.Label(SlopeBands.Label((SlopeBand)band), _style);
                    GUILayout.EndHorizontal();
                }
            }

            GUILayout.EndArea();

            if (_guestId != 0 && traffic != null)
            {
                GUILayout.BeginArea(GuestArea, GUI.skin.box);
                GUILayout.BeginHorizontal();
                GUILayout.Label("Guest inspector", _style);
                if (GUILayout.Button("◀", GUILayout.Width(28))) SelectNextGuest(-1);
                if (GUILayout.Button("▶", GUILayout.Width(28))) SelectNextGuest(1);
                if (GUILayout.Button("Close", GUILayout.Width(60))) _guestId = 0;
                GUILayout.EndHorizontal();
                foreach (var line in GuestLines()) GUILayout.Label(line, _style);
                GUILayout.EndArea();
            }

            if (Current.HasValue && camera != null) DrawMarker(camera, Current.Value);
            UpdateTyping(typingField);
        }

        readonly ResortGraphCache _graphs = new ResortGraphCache();

        /// <summary>The resort graph of the built trails and lifts (Step 6.2), rebuilt only when either network changes.</summary>
        ResortGraph Graph()
        {
            var forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
            var pad = forest != null && forest.StarterSites != null ? forest.StarterSites.Base.Pad : (MapRect?)null;
            return _graphs.Get(trailTool.Network, liftTool.Lifts, pad);
        }

        /// <summary>Keyboard focus: Enter or Escape leaves a name field, a click outside the panel too.</summary>
        void UpdateTyping(bool fieldShown)
        {
            var e = Event.current;
            if (GUIUtility.keyboardControl != 0)
            {
                bool leave = !fieldShown
                    || e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.keyCode == KeyCode.Escape)
                    || e.type == EventType.MouseDown && !PanelArea.Contains(e.mousePosition);
                if (leave)
                {
                    if (e.type == EventType.KeyDown && e.keyCode != KeyCode.Escape && GUI.GetNameOfFocusedControl() == RenameControl) ApplyRename();
                    GUIUtility.keyboardControl = 0;
                    if (e.type == EventType.KeyDown) e.Use();
                }
            }

            UiFocus.IsTyping = fieldShown && GUIUtility.keyboardControl != 0;
        }

        /// <summary>The built trail under the picking selection (trail tool off), or null.</summary>
        public BuiltTrail SelectedTrail
        {
            get
            {
                if (trailTool == null || trailTool.IsActive || picking == null || !picking.isActiveAndEnabled || !picking.HasSelection) return null;
                return trailTool.Network.FindAt(picking.Selection.Point);
            }
        }

        /// <summary>Panel lines describing a built trail (also used by tests).</summary>
        public static List<string> DescribeTrail(BuiltTrail trail, TrailNetwork network, LiftNetwork lifts = null, ResortGraph graph = null)
        {
            var c = CultureInfo.InvariantCulture;
            string service = LiftLoops.ServiceOf(trail, lifts, network, graph);
            var lines = new List<string>
            {
                string.Format(c, "Trail     {0} {1} — {2} · {3} · traffic — skiers/h", trail.Difficulty.Symbol, trail.Name, trail.Difficulty.Name,
                    trail.IsOpen ? "open" : service != null ? "closed until skiers arrive · " + service : "closed (no lift serves it yet)"),
                TrailDrawingTool.DescribeProfile(trail.Profile),
                string.Format(c, "Width     {0:0} m · built for {1} · upkeep {2} + grooming {5}/day · {3} tree{4} cleared", trail.WidthMeters,
                    Funds.Format(trail.Quote.Total), Funds.Format(trail.Quote.DailyMaintenance), trail.TreesCleared, trail.TreesCleared == 1 ? "" : "s", Funds.Format(trail.Quote.NightlyGrooming)),
                "Ends      " + TrailDrawingTool.DescribeEnd(trail.Start, true, network) + " · " + TrailDrawingTool.DescribeEnd(trail.End, false, network),
            };
            return lines;
        }

        /// <summary>Step 4.10: each built lift's status with its controls (close/open, stop/resume, remove).</summary>
        void DrawBuiltLifts()
        {
            var lifts = liftTool.Lifts.Lifts;
            if (lifts.Count == 0) return;
            foreach (var lift in lifts.ToArray())
            {
                GUILayout.Label(liftTool.LiftStatusLine(lift), _style);
                if (trailTool != null) GUILayout.Label(LiftLoops.Describe(lift, trailTool.Network, Graph()), _style);
                var op = lift.Operation;
                GUILayout.BeginHorizontal();
                GUILayout.Space(80);
                if (op.IsOpen && GUILayout.Button("Close", GUILayout.Width(80))) liftTool.CloseLift(lift.Id);
                if ((op.State == LiftState.Closing || op.State == LiftState.Closed) && GUILayout.Button("Open", GUILayout.Width(80))) liftTool.OpenLift(lift.Id);
                if (op.RopeRunning && GUILayout.Button("Stop", GUILayout.Width(80))) liftTool.StopLift(lift.Id);
                if (op.State == LiftState.Stopped && GUILayout.Button("Resume", GUILayout.Width(80))) liftTool.ResumeLift(lift.Id);
                if (GUILayout.Button("Remove", GUILayout.Width(80))) liftTool.RemoveLift(lift.Id);
                GUILayout.EndHorizontal();
            }

            if (liftTool.LastControlMessage != null) GUILayout.Label("          " + liftTool.LastControlMessage, _style);
        }

        bool DrawSelectedTrail()
        {
            var trail = SelectedTrail;
            if (trail == null)
            {
                _renameId = 0;
                _confirmRemoveId = 0;
                if (trailTool.LastNetworkMessage.Length > 0) GUILayout.Label("Trails    " + trailTool.LastNetworkMessage, _style);
                return false;
            }

            if (_renameId != trail.Id)
            {
                _renameId = trail.Id;
                _renameText = trail.Name;
                _confirmRemoveId = 0;
            }

            foreach (var line in DescribeTrail(trail, trailTool.Network, liftTool != null ? liftTool.Lifts : null, liftTool != null ? Graph() : null)) GUILayout.Label(line, _style);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Rename   ", _style, GUILayout.Width(80));
            GUI.SetNextControlName(RenameControl);
            _renameText = GUILayout.TextField(_renameText, TrailNames.MaxLength + 8, GUILayout.Width(220));
            if (GUILayout.Button("Apply", GUILayout.Width(60))) ApplyRename();
            GUILayout.EndHorizontal();

            string blocker = trailTool.RemovalBlocker(trail.Id);
            GUILayout.BeginHorizontal();
            bool enabled = GUI.enabled;
            GUI.enabled = blocker == null;
            string label = _confirmRemoveId == trail.Id ? "Click again to remove " + trail.Name : "Remove trail";
            if (GUILayout.Button(label, GUILayout.Width(260)))
            {
                if (_confirmRemoveId == trail.Id)
                {
                    _pendingRemoveId = trail.Id;
                    _confirmRemoveId = 0;
                }
                else
                {
                    _confirmRemoveId = trail.Id;
                }
            }

            GUI.enabled = enabled;
            if (blocker != null) GUILayout.Label("can't remove: " + blocker, _style);
            GUILayout.EndHorizontal();
            if (trailTool.LastNetworkMessage.Length > 0) GUILayout.Label("Trails    " + trailTool.LastNetworkMessage, _style);
            return true;
        }

        void ApplyRename()
        {
            if (_renameId == 0 || trailTool == null) return;
            if (trailTool.RenameTrail(_renameId, _renameText) == null) _renameText = trailTool.Network.Find(_renameId).Name;
        }

        string ScaleLine(Camera camera)
        {
            // Ground distance covered by 100 pixels at the distance of the screen center's terrain point.
            var center = camera.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f));
            if (terrain.Picker == null || !terrain.Picker.TryRaycast(center.origin.ToVector3d(), center.direction.ToVector3d(), camera.farClipPlane, out var hit))
                return "Scale     (screen center is off the terrain)";
            double distance = (hit - camera.transform.position.ToVector3d()).Length;
            double metersPer100 = 100.0 * 2.0 * distance * System.Math.Tan(camera.fieldOfView * 0.5 * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
            return string.Format(CultureInfo.InvariantCulture, "Scale     100 px ≈ {0:0} m at screen center", metersPer100);
        }

        void DrawMarker(Camera camera, TerrainInspection inspection)
        {
            var world = terrain.HeightField.Frame.MapToWorld(inspection.SamplePoint, inspection.SampleElevation).ToVector3();
            var screen = camera.WorldToScreenPoint(world);
            if (screen.z <= 0f) return;
            float x = screen.x, y = Screen.height - screen.y;
            var previous = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(x - 7, y - 1, 15, 3), _swatch);
            GUI.DrawTexture(new Rect(x - 1, y - 7, 3, 15), _swatch);
            GUI.color = Color.yellow;
            GUI.DrawTexture(new Rect(x - 6, y, 13, 1), _swatch);
            GUI.DrawTexture(new Rect(x, y - 6, 1, 13), _swatch);
            GUI.color = previous;
        }
    }
}
