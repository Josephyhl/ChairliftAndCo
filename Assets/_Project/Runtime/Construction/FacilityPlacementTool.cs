using System.Globalization;
using System.Text;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using UnityEngine.InputSystem;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Places facility footprints (Step 7.1). [B] toggles the tool (leaving the trail and lift tools); the footprint of the
    /// chosen facility follows the pointer, [C] picks the next facility, [ and ] turn it by 15°, a click places it, Backspace
    /// removes the latest placed footprint, Esc leaves. The preview shows the outline, the entrance with its approach, and
    /// the way from the approach to the base with its distance, height difference and whether the entrance faces it.
    /// Step 7.2: every candidate is checked (<see cref="FacilityPlacementCheck"/>) against the ground, the placed facilities,
    /// built lifts and trails and protected land; one with an error is drawn red, its reasons are listed and a click is refused.
    /// A placed facility stands there as a finished building (<see cref="FacilityModels"/>, D75); its outline is drawn only while the
    /// tool is on. All are cleared when the terrain is rebuilt.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FacilityPlacementTool : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;
        [Tooltip("Camera used for picking; the main camera when empty.")]
        [SerializeField] Camera viewCamera;
        [Tooltip("Inspection panel whose area blocks pointer input (optional).")]
        [SerializeField] TerrainInspectionPanel panel;
        [Tooltip("Construction input test mode paused while the tool is active (optional).")]
        [SerializeField] TerrainPickingMode picking;
        [Tooltip("Material for the footprint lines; a runtime pick-marker material when empty.")]
        [SerializeField] Material markerMaterial;
        [SerializeField, Min(0f)] float clickSlopPixels = 6f;

        public const string HintLine = "          click build · [C] facility · [ ] turn 15° · Backspace sell last · Esc or B exit";

        [Tooltip("The resort's cash; building spends from it (optional: the tool keeps its own otherwise).")]
        [SerializeField] ResortFunds funds;
        Funds _ownFunds;
        Funds _fundsOverride;
        readonly FacilityPlan _plan = new FacilityPlan();
        readonly Restaurants _restaurants = new Restaurants();
        readonly TicketWindows _tickets = new TicketWindows();
        readonly Rentals _rentals = new Rentals();
        readonly Parking _parking = new Parking();
        System.Collections.Generic.List<FacilityPath> _paths = new System.Collections.Generic.List<FacilityPath>();
        (int plan, int lifts, TerrainQuery query) _pathsKey = (-1, -1, null);

        readonly HoverTracker _hover = new HoverTracker();
        ClickTracker _click;
        bool _pickingWasEnabled;
        TerrainQuery _query;
        TerrainQuery _planQuery;
        MapRect? _planPad;
        ForestView _forest;
        FacilityFootprintView _view;
        FacilityModels _models;
        Material _ownMaterial, _ownBuildingMaterial;

        readonly FacilityPlacementSettings _settings = new FacilityPlacementSettings();
        FacilityPlacementReport _report;
        (int draft, MapPoint point, TerrainQuery query, int plan, int lifts, int trails) _reportKey;

        public TerrainView Terrain { get => terrain; set => terrain = value; }
        public Camera ViewCamera { get => viewCamera; set => viewCamera = value; }
        public TerrainInspectionPanel Panel { get => panel; set => panel = value; }
        public TerrainPickingMode Picking { get => picking; set => picking = value; }
        public Material MarkerMaterial { get => markerMaterial; set => markerMaterial = value; }
        public ResortFunds FundsSource { get => funds; set => funds = value; }

        /// <summary>The cash building spends: a value set here (tests), else the linked <see cref="ResortFunds"/>, else the tool's own.</summary>
        public Funds Funds
        {
            get => _fundsOverride ?? (funds != null ? funds.Funds : _ownFunds ??= new Funds());
            set => _fundsOverride = value;
        }

        public bool IsActive { get; private set; }

        /// <summary>The facility and facing the next click places; kept between placements and activations.</summary>
        public FacilityDraft Draft { get; } = new FacilityDraft();

        /// <summary>The built facilities: the starter lodge (when the map has a base) and what was built since (Step 7.3).</summary>
        public FacilityPlan Plan
        {
            get
            {
                SyncTerrain();
                return _plan;
            }
        }

        /// <summary>The seats of every built dining room (Step 7.3), kept in step with <see cref="Plan"/>.</summary>
        public DiningRoomSet DiningRooms => Restaurants.Rooms;

        /// <summary>The restaurant of every built dining room (Step 7.4): food for the day, seats and lines; kept in step with <see cref="Plan"/>.</summary>
        public Restaurants Restaurants
        {
            get
            {
                _restaurants.Sync(Plan);
                return _restaurants;
            }
        }

        /// <summary>The ticket windows of the built lodges and ticket offices and today's admissions (Step 7.5), kept in step with <see cref="Plan"/>.</summary>
        public TicketWindows TicketWindows
        {
            get
            {
                _tickets.Sync(Plan);
                return _tickets;
            }
        }

        /// <summary>The rental desks of the built lodges and rental shops and their sets (Step 7.6), kept in step with <see cref="Plan"/>.</summary>
        public Rentals Rentals
        {
            get
            {
                _rentals.Sync(Plan);
                return _rentals;
            }
        }

        /// <summary>The parking lots and their spaces (Step 7.7), nearest the base pad first, kept in step with <see cref="Plan"/>.</summary>
        public Parking Parking
        {
            get
            {
                var plan = Plan;
                _parking.Sync(plan, _forest != null && _forest.StarterSites != null ? _forest.StarterSites.Base.Pad.Center : (MapPoint?)null);
                return _parking;
            }
        }

        /// <summary>Meals per day change by this much per − or = press (Step 7.4).</summary>
        public const int MealsStep = 10;

        /// <summary>The restaurant whose food − and = set: the one under the pointer, else the nearest to it, else the first.</summary>
        public Restaurant FoodTarget
        {
            get
            {
                var all = Restaurants.All;
                if (all.Count == 0) return null;
                if (!_hover.Pick.IsValid) return all[0];
                var p = _hover.Pick.Point;
                Restaurant best = null;
                double bestD = double.PositiveInfinity;
                foreach (var r in all)
                {
                    if (r.Site.Footprint.Contains(p)) return r;
                    var c = r.Site.Footprint.Center;
                    double d = (c.East - p.East) * (c.East - p.East) + (c.North - p.North) * (c.North - p.North);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = r;
                    }
                }

                return best;
            }
        }

        /// <summary>What the ingredients of the meals ordered cost at the next opening, at every restaurant that opens then.</summary>
        public long FoodDollars
        {
            get
            {
                long meals = 0;
                foreach (var r in Restaurants.All)
                    if (r.Site.OpensNext) meals += r.MealsPerDay;
                return meals * Funds.Settings.IngredientDollars;
            }
        }

        /// <summary>Why <paramref name="restaurant"/> cannot prepare <paramref name="more"/> more meals a day, or null: the cash has to cover the next opening's food with them.</summary>
        public string MealsBlocker(Restaurant restaurant, int more = MealsStep)
        {
            long dollars = FoodDollars + (restaurant.Site.OpensNext ? more : restaurant.MealsPerDay + more) * Funds.Settings.IngredientDollars;
            return Funds.CanAfford(dollars) ? null : T("the food of the next day would cost {0}, and you have {1}", Funds.Format(dollars), Funds.Format(Funds.Balance));
        }

        /// <summary>
        /// Why the day cannot open with the meals ordered, or null: the cash was spent since on something else. The usual number of
        /// meals is a running cost like the others and is owed even without cash.
        /// </summary>
        public string FoodBlocker
        {
            get
            {
                if (Funds.CanAfford(FoodDollars)) return null;
                foreach (var r in Restaurants.All)
                    if (r.Site.OpensNext && r.MealsPerDay > r.UsualMeals)
                        return T("the meals ordered cost {0}, and you have {1}: prepare fewer at {2}", Funds.Format(FoodDollars), Funds.Format(Funds.Balance), Named(r.Name));
                return null;
            }
        }

        /// <summary>
        /// The owner sets how many meals <paramref name="restaurant"/> prepares per day (from the next opening; Step 7.4): by
        /// <paramref name="delta"/>, never below zero and never more than the cash can pay for. Returns the new figure.
        /// </summary>
        public int AdjustMeals(Restaurant restaurant, int delta)
        {
            if (restaurant == null) return 0;
            if (delta > 0 && MealsBlocker(restaurant, delta) is string blocker)
            {
                LastMessage = T("{0} can't prepare more: {1}", Named(restaurant.Name), blocker);
                return restaurant.MealsPerDay;
            }

            restaurant.MealsPerDay = System.Math.Max(0, restaurant.MealsPerDay + delta);
            LastMessage = T("{0} prepares {1} meals a day from the next opening", Named(restaurant.Name), restaurant.MealsPerDay);
            return restaurant.MealsPerDay;
        }

        /// <summary>
        /// The owner opens or closes a building from the next opening on (Step 8.8): closed it serves nobody and costs only its
        /// upkeep. The last ticket window and the last parking lot stay open. False, with <see cref="LastMessage"/> saying why.
        /// </summary>
        public bool SetOpen(FacilitySite site, bool open)
        {
            if (site == null) return false;
            if (!Plan.SetOpen(site, open))
            {
                LastMessage = T("{0} can't close: {1}", Named(site.Name), Plan.ClosingBlocker(site));
                return false;
            }

            LastMessage = open ? T("{0} opens from the next opening", Named(site.Name)) : T("{0} stays closed from the next opening", Named(site.Name));
            return true;
        }

        /// <summary>The building under the pointer, or null (Step 7.8: whose operations the panel shows).</summary>
        public FacilitySite OpsTarget
        {
            get
            {
                if (!_hover.Pick.IsValid) return null;
                var p = _hover.Pick.Point;
                foreach (var site in Plan.Sites)
                    if (site.Footprint.Contains(p))
                        return site;
                return null;
            }
        }

        /// <summary>What a building can take at its present size.</summary>
        public FacilityCapacity CapacityOf(FacilitySite site) => FacilityLevels.Of(site, TicketWindows.Operations, Restaurants.Settings);

        /// <summary>The next size of a building and what it changes (Step 8.7); null at the largest.</summary>
        public FacilityUpgradeQuote UpgradeOf(FacilitySite site) => site == null ? null : FacilityUpgrades.Preview(site, Funds.Settings, TicketWindows.Operations, Restaurants.Settings);

        /// <summary>What a day of a building costs at its present size, wages included (Step 8.7).</summary>
        public FacilityDayCost DayCostOf(FacilitySite site) => FacilityUpgrades.DayCost(site, Funds.Settings, TicketWindows.Operations, Restaurants.Settings);

        /// <summary>
        /// Enlarges a building by one size (Step 8.7): paid once, its guests, lines and stock untouched. False, with
        /// <see cref="LastMessage"/> saying why, at the largest size or without the cash.
        /// </summary>
        public bool TryUpgrade(FacilitySite site)
        {
            var quote = UpgradeOf(site);
            if (quote == null)
            {
                LastMessage = site == null ? T("Nothing to enlarge") : T("{0} is as large as it gets", Named(site.Name));
                return false;
            }

            if (!FacilityUpgrades.TryUpgrade(Plan, site, Funds))
            {
                LastMessage = T("{0} can't be enlarged: {1}", Named(site.Name), T("needs {0}, have {1}", Funds.Format(quote.CostDollars), Funds.Format(Funds.Balance)));
                return false;
            }

            LastMessage = T("{0} is now {1} for {2}", Named(site.Name), T(quote.Next.Name + "|a building").ToLowerInvariant(), Funds.Format(quote.CostDollars));
            FacilityEnlarged?.Invoke(this, site);
            return true;
        }

        /// <summary>
        /// "Ops       Ticket office 1 · staff 1 (1 administrator) · 4 machines · 2 serving · 3 waiting · next wait 1 min · …" (Step 7.8):
        /// the automatic staff and the lines of the building under the pointer at simulation time <paramref name="now"/>; empty
        /// when the pointer is on none.
        /// </summary>
        public string OpsLine(double now)
        {
            var site = OpsTarget;
            if (site == null) return "";
            var staff = FacilityStaffing.Of(site, TicketWindows.Operations, Restaurants.Settings);
            var parts = new System.Collections.Generic.List<string> { site.Name, staff.Total > 0 ? "staff " + staff.Describe() : "automated, no staff" };
            var point = TicketWindows.PointOf(site.Id);
            if (point != null) parts.Add("tickets " + point.Describe(now));
            var desk = Rentals.Of(site.Id);
            if (desk != null && desk.IsOpen) parts.Add("rentals " + desk.DescribeLine(now) + " · " + desk.Available + "/" + desk.Sets + " sets");
            var food = Restaurants.Of(site.Id);
            if (food != null) parts.Add(string.Format(CultureInfo.InvariantCulture, "kitchen {0}/{1} stations busy · {2} served · {3}/{4} seats", food.StationsBusy(now), food.Stations, food.Served, food.Room.InUse, food.Room.Seats));
            var lot = Parking.Of(site.Id);
            if (lot != null) parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}/{1} spaces used", lot.Used, lot.Spaces));
            return "Ops       " + string.Join(" · ", parts);
        }

        /// <summary>"Staff     automatic 10 (1 ticket clerk, 2 rental, 4 kitchen, 3 floor) · buildings cost $1,800 a day, wages included" (Steps 7.8, 8.7): every building's automatic staff and daily cost.</summary>
        public string StaffLine()
        {
            var ops = TicketWindows.Operations;
            var food = Restaurants.Settings;
            int a = 0, t = 0, r = 0, k = 0, f = 0;
            long day = 0;
            foreach (var site in Plan.Sites)
            {
                if (!site.IsOpen) continue;
                var s = FacilityStaffing.Of(site, ops, food);
                a += s.Administrators;
                t += s.TicketClerks;
                r += s.RentalAttendants;
                k += s.KitchenStaff;
                f += s.FloorStaff;
                day += DayCostOf(site).Open;
            }

            var all = new FacilityStaff(a, t, r, k, f);
            return all.Total == 0 ? "" : "Staff     automatic " + all.Describe() + " · buildings cost " + Funds.Format(day) + " a day, wages included";
        }

        /// <summary>"Food      Base Lodge 60 meals/day · 60 meals · 12 sold · 48 left · 96 seats, 9 in use"; empty without a restaurant.</summary>
        public string FoodLine()
        {
            var r = FoodTarget;
            if (r == null) return "";
            return "Food      " + r.Name + " " + r.MealsPerDay + " meals/day · " + r.Describe();
        }

        /// <summary>The walking paths of every built facility (Step 7.3): to the base and to nearby lift stations.</summary>
        public System.Collections.Generic.IReadOnlyList<FacilityPath> Paths
        {
            get
            {
                var plan = Plan;
                var lifts = LiftNetwork;
                var key = (plan.Version, lifts?.Count ?? 0, _query);
                if (!key.Equals(_pathsKey))
                {
                    _paths = new System.Collections.Generic.List<FacilityPath>();
                    var pad = _forest != null && _forest.StarterSites != null ? _forest.StarterSites.Base.Pad : (MapRect?)null;
                    foreach (var site in plan.Sites) _paths.AddRange(FacilityPaths.For(site.Footprint, pad, lifts, _settings));
                    _pathsKey = key;
                }

                return _paths;
            }
        }

        /// <summary>The walking paths of one built facility.</summary>
        public System.Collections.Generic.List<FacilityPath> PathsOf(FacilitySite site)
        {
            var pad = _forest != null && _forest.StarterSites != null ? _forest.StarterSites.Base.Pad : (MapRect?)null;
            return FacilityPaths.For(site.Footprint, pad, LiftNetwork, _settings);
        }

        /// <summary>Whether the cash covers the draft's build cost.</summary>
        public bool DraftAffordable => Funds.CanAfford(BuildDollars(Draft.Kind));

        /// <summary>What building a facility costs (Step 8.0: from the economy settings of the cash it spends).</summary>
        public long BuildDollars(FacilityKind kind) => Funds.Settings.Of(kind).BuildDollars;

        /// <summary>What the last placement attempt said ("Placed Lodge 1 facing S", or why not); null before any.</summary>
        public string LastMessage { get; private set; }

        /// <summary>A building stands, is larger or is gone now. Putting back a saved game raises none of these.</summary>
        public event System.Action<FacilityPlacementTool, FacilitySite> FacilityBuilt, FacilityEnlarged, FacilitySold;

        /// <summary>The kind of the next building or the way it faces has changed.</summary>
        public event System.Action<FacilityPlacementTool> DraftChanged;

        /// <summary>A click could not build anything there; <see cref="LastMessage"/> says why.</summary>
        public event System.Action<FacilityPlacementTool> Refused;

        /// <summary>The terrain under the pointer.</summary>
        public TerrainPick Hover => _hover.Pick;

        public FacilityFootprintView View => _view;

        /// <summary>The buildings on the placed footprints and under the pointer (D75); null before any was shown.</summary>
        public FacilityModels Models => _models;

        /// <summary>The footprint the next click would place: the draft at the pointer while the tool is active and the pointer is on the terrain.</summary>
        public FacilityFootprint? Candidate => IsActive && _hover.Pick.IsValid ? Draft.At(_hover.Pick.Point, ReservedBase) : (FacilityFootprint?)null;

        /// <summary>Whether the candidate may be placed: checked with no errors (Step 7.2).</summary>
        public bool CandidateFits => Report is FacilityPlacementReport r && !r.HasErrors;

        /// <summary>Whether a click would build the candidate: it fits and the cash covers it (Step 7.3).</summary>
        public bool CandidateBuildable => CandidateFits && DraftAffordable;

        public FacilityPlacementSettings Settings => _settings;

        /// <summary>The map's reserved base; null without one.</summary>
        BaseSite ReservedBase => _forest != null ? _forest.StarterSites?.Base : null;

        /// <summary>Where guests come from: the base pad's center, if the terrain has starter sites.</summary>
        public MapPoint? BaseTarget
        {
            get
            {
                var forest = _forest != null ? _forest : terrain != null ? terrain.GetComponent<ForestView>() : null;
                return forest != null && forest.StarterSites != null ? forest.StarterSites.Base.Pad.Center : (MapPoint?)null;
            }
        }

        /// <summary>The candidate's access report; null without a candidate.</summary>
        public FacilityAccessReport Access => Report?.Access;

        /// <summary>
        /// The candidate's placement check (Step 7.2); null without a candidate. Cached by draft version, pointer point,
        /// terrain, placed footprints, built lifts and built trails.
        /// </summary>
        public FacilityPlacementReport Report
        {
            get
            {
                var candidate = Candidate;
                if (!candidate.HasValue || _query == null) return _report = null;
                var key = (Draft.Version, candidate.Value.Center, _query, Plan.Version, LiftNetwork?.Count ?? 0, TrailNetwork?.Count ?? 0);
                if (_report == null || !key.Equals(_reportKey)) _report = Check(candidate.Value);
                _reportKey = key;
                return _report;
            }
        }

        /// <summary>Checks a footprint against everything on the map now (Step 7.2).</summary>
        public FacilityPlacementReport Check(FacilityFootprint footprint)
        {
            SyncTerrain();
            if (_query == null) return null;
            return FacilityPlacementCheck.Check(footprint, _query, BaseTarget, Plan, LiftNetwork, TrailNetwork,
                _forest != null ? _forest.Exclusions : null, _forest != null ? _forest.StarterSites : null, _settings);
        }

        internal ChairliftCo.Core.Lifts.LiftNetwork LiftNetwork
        {
            get
            {
                var lifts = GetComponent<LiftPlacementTool>();
                return lifts != null ? lifts.Lifts : null;
            }
        }

        ChairliftCo.Core.Trails.TrailNetwork TrailNetwork
        {
            get
            {
                var trails = GetComponent<TrailDrawingTool>();
                return trails != null ? trails.Network : null;
            }
        }

        Camera ActiveCamera => viewCamera != null ? viewCamera : Camera.main;

        void LateUpdate()
        {
            var keyboard = Keyboard.current;
            bool keys = keyboard != null && Application.isFocused && !UiFocus.IsTyping;
            if (keys && keyboard.bKey.wasPressedThisFrame)
            {
                if (IsActive) Deactivate();
                else Activate();
            }

            if (IsActive)
            {
                if (keys && keyboard.cKey.wasPressedThisFrame) CycleKind(keyboard.shiftKey.isPressed ? -1 : 1);
                Step(PointerInput.Read(ActiveCamera, panel));
            }

            UpdateVisuals();
        }

        void OnDisable()
        {
            Deactivate();
            DestroyVisuals();
        }

        void OnDestroy() => DestroyVisuals();

        /// <summary>Enters the tool, leaving the trail and lift tools first.</summary>
        public void Activate()
        {
            if (IsActive) return;
            var trails = GetComponent<TrailDrawingTool>();
            if (trails != null && trails.IsActive) trails.Deactivate(); // each restores picking before we pause it
            var lifts = GetComponent<LiftPlacementTool>();
            if (lifts != null && lifts.IsActive) lifts.Deactivate();
            IsActive = true;
            if (picking != null)
            {
                _pickingWasEnabled = picking.enabled;
                picking.ClearSelection();
                picking.enabled = false;
            }

            _query = null;
            _hover.Invalidate();
            LastMessage = null;
        }

        /// <summary>Leaves the tool; placed footprints stay.</summary>
        public void Deactivate()
        {
            if (!IsActive) return;
            _click.Cancel();
            _hover.Reset();
            IsActive = false;
            if (picking != null && _pickingWasEnabled) picking.enabled = true;
            _view?.ShowCandidate(null, false, null, _query, ActiveCamera);
            _models?.ShowCandidate(null, false, _query);
        }

        /// <summary>Picks the next (or previous) facility.</summary>
        public void CycleKind(int step = 1)
        {
            Draft.CycleKind(step);
            DraftChanged?.Invoke(this);
        }

        /// <summary>Turns the next footprint by <paramref name="steps"/> × 15° (positive clockwise).</summary>
        public void Rotate(int steps)
        {
            Draft.Rotate(steps);
            DraftChanged?.Invoke(this);
        }

        /// <summary>Applies one frame of pointer input while the tool is active.</summary>
        public void Step(in PointerFrame frame)
        {
            if (!IsActive) return;
            var camera = ActiveCamera;
            SyncTerrain();
            if (_query == null) return;

            if (frame.Cancel)
            {
                Deactivate();
                return;
            }

            if (frame.Undo) TakeBackLast();

            if (frame.WidthStep != 0) Rotate(frame.WidthStep);

            _hover.Update(frame, terrain, camera, _forest != null ? _forest.Exclusions : null);
            if (frame.PrimaryPressed) _click.Press(frame);
            else _click.Track(frame);
            if (frame.PrimaryReleased && _click.Release(frame, clickSlopPixels) && _hover.Pick.IsValid && TryPlace(_hover.Pick.Point) == null) Refused?.Invoke(this);
        }

        /// <summary>Places the draft's facility at <paramref name="center"/>; null (with <see cref="LastMessage"/> saying why) if its check finds an error.</summary>
        public FacilitySite TryPlace(MapPoint center)
        {
            SyncTerrain();
            if (_query == null)
            {
                LastMessage = T("No terrain to place on");
                return null;
            }

            var footprint = Draft.At(center, ReservedBase);
            var report = Check(footprint);
            if (report.HasErrors)
            {
                LastMessage = T("{0} can't go here: {1}", T(footprint.Spec.Name), report.FirstError);
                return null;
            }

            long cost = BuildDollars(footprint.Kind);
            int id = _plan.PeekId();
            int cleared = 0;
            // The building, the ground cleared for it and its price go together, or not at all.
            var site = Funds.TryInvest(cost, "Facility: " + footprint.Spec.Name, LedgerCategory.Construction, new LedgerSource(LedgerSourceKind.Facility, id, _plan.NextName(footprint.Kind)),
                "build:facility:" + id.ToString(CultureInfo.InvariantCulture), () =>
                {
                    var placed = _plan.Place(footprint);
                    if (_forest != null)
                    {
                        cleared += _forest.ClearTrees(placed.Clearing);
                        foreach (var path in PathsOf(placed)) cleared += _forest.ClearTrees(FacilityPaths.Clearing(placed, path)); // a way through the trees
                    }

                    return placed;
                }, () =>
                {
                    _plan.Remove(id);
                    _forest?.RemoveClearing(FacilitySite.ClearingName(id));
                });
            if (site == null)
            {
                LastMessage = T("{0} can't be built: {1}", T(footprint.Spec.Name), T("needs {0}, have {1}", Funds.Format(cost), Funds.Format(Funds.Balance)));
                return null;
            }

            LastMessage = cleared == 0 ? T("Built {0} facing {1} ({2:0}°) for {3}", Named(site.Name), T(footprint.FacingCompass + "|a direction"), footprint.FacingDegrees, Funds.Format(cost))
                : cleared == 1 ? T("Built {0} facing {1} ({2:0}°) for {3}, {4} tree cleared", Named(site.Name), T(footprint.FacingCompass + "|a direction"), footprint.FacingDegrees, Funds.Format(cost), cleared)
                : T("Built {0} facing {1} ({2:0}°) for {3}, {4} trees cleared", Named(site.Name), T(footprint.FacingCompass + "|a direction"), footprint.FacingDegrees, Funds.Format(cost), cleared);
            FacilityBuilt?.Invoke(this, site);
            return site;
        }

        /// <summary>What a building the player built would sell for now: a share of what it is still worth (Step 8.10); 0 for one that came with the resort.</summary>
        public long SaleDollars(FacilitySite site) => Bank.SaleDollars(Funds.Ledger.BookOf(LedgerSource.Of(site)), Funds.Settings.Financing);

        /// <summary>Why a building cannot be sold, or null.</summary>
        public string SaleBlocker(FacilitySite site) => site == null || site.Starter ? T("it came with the resort and stays") : Plan.ClosingBlocker(site);

        /// <summary>
        /// Sells a building for its <see cref="SaleDollars"/> and gives its ground back to the forest: together, or not at all. False,
        /// with <see cref="LastMessage"/> saying why, when it has to stay.
        /// </summary>
        public bool Sell(FacilitySite site)
        {
            string blocker = SaleBlocker(site);
            if (blocker != null)
            {
                LastMessage = T("{0} can't be sold: {1}", site != null ? Named(site.Name) : T("That building"), blocker);
                return false;
            }

            long price = SaleDollars(site);
            if (!Plan.Remove(site.Id)) return false;
            _forest?.RemoveClearing(site.Clearing.Name);
            if (price > 0) Funds.Receive(LedgerCategory.AssetSales, price, LedgerSource.Of(site), site.Name + ": sold", "sell:facility:" + site.Id.ToString(CultureInfo.InvariantCulture));
            LastMessage = T("Sold {0} for {1}", Named(site.Name), Funds.Format(price));
            FacilitySold?.Invoke(this, site);
            return true;
        }

        /// <summary>Asks the player before Backspace sells the latest building; set by the interface. Without it the building goes at once.</summary>
        public System.Action<FacilitySite> AskToSell { get; set; }

        void TakeBackLast()
        {
            var last = Plan.Count > 0 ? Plan.Sites[Plan.Count - 1] : null;
            if (AskToSell != null && SaleBlocker(last) == null) AskToSell(last);
            else SellLast();
        }

        /// <summary>Sells the latest facility built; the starter lodge and lot stay. Null when there is none to sell.</summary>
        public FacilitySite SellLast()
        {
            var last = Plan.Count > 0 ? Plan.Sites[Plan.Count - 1] : null;
            if (last == null || last.Starter)
            {
                LastMessage = last != null ? T("{0} came with the resort and stays", Named(Plan.Sites[0].Name)) : T("Nothing to sell");
                return null;
            }

            return Sell(last) ? last : null;
        }

        /// <summary>The buildings and what goes on in them (Step 12.5).</summary>
        public BuildingsState Capture() => BuildingsState.Of(Plan, TicketWindows, Rentals, Parking, Restaurants);

        /// <summary>Puts saved buildings in place of those the map came with (Step 12.3). Nothing is paid, felled or announced.</summary>
        public void Restore(BuildingsState state)
        {
            Deactivate();
            state.Restore(Plan, _tickets, _rentals, _parking, _restaurants, Funds);
        }

        void SyncTerrain()
        {
            var query = terrain != null ? terrain.Query : null;
            if (!ReferenceEquals(query, _query))
            {
                _click.Cancel();
                _query = query;
                _forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
                _hover.Invalidate();
            }

            // Keyed on the terrain and the base pad (the forest may plan its starter sites after the terrain changes).
            var pad = _forest != null && _forest.StarterSites != null ? _forest.StarterSites.Base.Pad : (MapRect?)null;
            if (query != null && (!ReferenceEquals(query, _planQuery) || !Equals(pad, _planPad)))
            {
                // A new map: what was built on the old ground is gone; the inherited lodge stands on the new base pad.
                if (_forest != null)
                    foreach (var site in _plan.Sites)
                        if (!site.Starter)
                            _forest.RemoveClearing(site.Clearing.Name);
                _plan.Clear();
                if (_forest != null && _forest.StarterSites != null) StarterFacilities.AddTo(_plan, _forest.StarterSites);
                _planQuery = query;
                _planPad = pad;
            }
        }

        /// <summary>Draws the buildings on the placed footprints and, while active, the outlines and the candidate.</summary>
        public void UpdateVisuals()
        {
            if (!enabled || !gameObject.activeInHierarchy) return;
            var query = terrain != null ? terrain.Query : null;
            if (!IsActive && Plan.Count == 0 && _view == null) return;
            if (!IsActive) SyncTerrain();
            if (_view == null)
            {
                var material = MaterialResolved;
                if (material == null) return;
                _view = new FacilityFootprintView(transform, material);
            }

            var camera = ActiveCamera;
            _view.ShowPlaced(IsActive ? Plan.Sites : null, query, camera); // finished buildings need no outline
            var candidate = Candidate;
            _view.ShowCandidate(candidate, CandidateBuildable, candidate.HasValue ? Access : null, query, camera);
            if (query == null || BuildingMaterial == null) return;
            _models ??= new FacilityModels(transform, BuildingMaterial, terrain);
            _models.ShowPlaced(Plan.Sites, query);
            _models.ShowCandidate(candidate, CandidateBuildable, query);
            _models.Animate(Time.timeAsDouble);
        }

        public void DestroyVisuals()
        {
            _view?.Destroy();
            _view = null;
            _models?.Destroy();
            _models = null;
            Release(ref _ownMaterial);
            Release(ref _ownBuildingMaterial);
        }

        static void Release(ref Material material)
        {
            if (material == null) return;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
            material = null;
        }

        /// <summary>What buildings are drawn with: the trees' vertex-color material, or one made for them.</summary>
        Material BuildingMaterial
        {
            get
            {
                var forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
                if (forest != null && forest.Material != null) return forest.Material;
                if (_ownBuildingMaterial == null)
                {
                    var shader = Shader.Find(ConiferMeshFactory.ShaderName);
                    if (shader != null) _ownBuildingMaterial = new Material(shader) { name = "Facility buildings (runtime)", hideFlags = HideFlags.DontSave };
                }

                return _ownBuildingMaterial;
            }
        }

        Material MaterialResolved
        {
            get
            {
                if (markerMaterial != null) return markerMaterial;
                if (_ownMaterial == null)
                {
                    var shader = Shader.Find(PickMarkers.ShaderName);
                    if (shader != null) _ownMaterial = new Material(shader) { name = "Facility footprint (runtime)", hideFlags = HideFlags.DontSave };
                }

                return _ownMaterial;
            }
        }

        // Panel lines

        /// <summary>"Facility  placing Lodge — click to place" / "mode off [B] · 2 placed", with the last message.</summary>
        public string StatusLine()
        {
            if (!IsActive)
                return Plan.Count == 0 ? "Facility  mode off  [B]" : string.Format(CultureInfo.InvariantCulture, "Facility  mode off  [B] · {0} building{1}", Plan.Count, Plan.Count == 1 ? "" : "s");
            string state = Candidate is FacilityFootprint f
                ? !CandidateFits ? f.Spec.Name + " can't go here — " + Report.FirstError
                : !DraftAffordable ? f.Spec.Name + " needs " + Funds.Format(BuildDollars(f.Kind)) + ", have " + Funds.Format(Funds.Balance)
                : "building " + f.Spec.Name + " — click to build"
                : "point at the terrain to build a " + Draft.Spec.Name.ToLowerInvariant();
            return "Facility  " + state + (LastMessage != null ? " · " + LastMessage : "");
        }

        /// <summary>"Kind      Lodge 32 × 20 m · entrance 6 m · ticket window · … · facing S (180°)"; empty while inactive.</summary>
        public string KindLine()
        {
            if (!IsActive) return "";
            var s = Draft.Spec;
            double facing = Candidate?.FacingDegrees ?? Draft.FacingDegrees;
            return string.Format(CultureInfo.InvariantCulture, "Kind      {0} {1:0} × {2:0} m · entrance {3:0} m · {4} · facing {5} ({6:0}°)",
                s.Name, s.WidthMeters, s.DepthMeters, s.EntranceWidthMeters, s.Services, FacilityFootprint.Compass(facing), facing);
        }

        /// <summary>"Build     $60,000 · 3 kitchen stations · 64 seats · $820 a day · have $1,000,000"; empty while inactive.</summary>
        public string CostLine()
        {
            if (!IsActive) return "";
            var s = Draft.Spec;
            var capacity = FacilityLevels.Base(s, TicketWindows.Operations, Restaurants.Settings);
            var day = FacilityUpgrades.DayCost(s, Funds.Settings, TicketWindows.Operations, Restaurants.Settings);
            return "Build     " + Funds.Format(BuildDollars(s.Kind)) + " · " + capacity.Describe(s.Kind) + " · " + Funds.Format(day.Open) + " a day · have " + Funds.Format(Funds.Balance);
        }

        /// <summary>"Walk      Base 23 m · Lift 1 bottom station 41 m" for the candidate; empty without one.</summary>
        public string PathsLine()
        {
            var r = IsActive ? Report : null;
            return r != null && r.Paths.Count > 0 ? "Walk      " + FacilityPaths.Describe(r.Paths) : "";
        }

        /// <summary>"Access    entrance … · Base 140 m away, …"; empty without a candidate.</summary>
        public string AccessLine()
        {
            var access = IsActive ? Access : null;
            return access != null ? "Access    " + access.Describe() : "";
        }

        /// <summary>"Ground    427.1–428.3 m (1.2 m)" for the candidate; empty without one.</summary>
        public string GroundLine()
        {
            var r = IsActive ? Report : null;
            return r != null ? string.Format(CultureInfo.InvariantCulture, "Ground    {0:0.0}–{1:0.0} m under it ({2:0.0} m){3}", r.GroundMinMeters, r.GroundMaxMeters, r.GroundRangeMeters, r.OnBasePad ? " · on the base pad" : "") : "";
        }

        /// <summary>The candidate's issues, errors first ("          ✗ it overlaps Lodge 1"), at most <paramref name="max"/>.</summary>
        public System.Collections.Generic.List<string> IssueLines(int max = 6)
        {
            var lines = new System.Collections.Generic.List<string>();
            var r = IsActive ? Report : null;
            if (r == null) return lines;
            foreach (var issue in r.Issues)
            {
                if (issue.Severity == FacilityIssueSeverity.Info) continue;
                if (lines.Count == max)
                {
                    lines.Add("          …");
                    break;
                }

                lines.Add("          " + issue.Line);
            }

            return lines;
        }

        /// <summary>"Built     Base Lodge (starter), Restaurant 1 · 160 seats · 3 walks"; empty when none.</summary>
        public string PlacedLine()
        {
            var plan = Plan;
            if (plan.Count == 0) return "";
            var sb = new StringBuilder("Built     ");
            int shown = 0;
            foreach (var site in plan.Sites)
            {
                if (shown == 6)
                {
                    sb.Append(", …");
                    break;
                }

                if (shown++ > 0) sb.Append(", ");
                sb.Append(site.Name);
                if (site.Starter) sb.Append(" (starter)");
            }

            int seats = DiningRooms.Seats;
            if (seats > 0) sb.Append(" · ").Append(seats).Append(" seats");
            int paths = Paths.Count;
            sb.Append(" · ").Append(paths).Append(paths == 1 ? " walk" : " walks");
            return sb.ToString();
        }
    }
}
