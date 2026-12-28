using System.Globalization;
using System.Text;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using UnityEngine.InputSystem;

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

        public const string HintLine = "          click place · [C] facility · [ ] turn 15° · Backspace remove last · Esc or B exit";

        readonly HoverTracker _hover = new HoverTracker();
        ClickTracker _click;
        bool _pickingWasEnabled;
        TerrainQuery _query;
        TerrainQuery _planQuery;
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

        public bool IsActive { get; private set; }

        /// <summary>The facility and facing the next click places; kept between placements and activations.</summary>
        public FacilityDraft Draft { get; } = new FacilityDraft();

        /// <summary>The footprints placed so far.</summary>
        public FacilityPlan Plan { get; } = new FacilityPlan();

        /// <summary>What the last placement attempt said ("Placed Lodge 1 facing S", or why not); null before any.</summary>
        public string LastMessage { get; private set; }

        /// <summary>The terrain under the pointer.</summary>
        public TerrainPick Hover => _hover.Pick;

        public FacilityFootprintView View => _view;

        /// <summary>The buildings on the placed footprints and under the pointer (D75); null before any was shown.</summary>
        public FacilityModels Models => _models;

        /// <summary>The footprint the next click would place: the draft at the pointer while the tool is active and the pointer is on the terrain.</summary>
        public FacilityFootprint? Candidate => IsActive && _hover.Pick.IsValid ? Draft.At(_hover.Pick.Point, ReservedBase) : (FacilityFootprint?)null;

        /// <summary>Whether the candidate may be placed: checked with no errors (Step 7.2).</summary>
        public bool CandidateFits => Report is FacilityPlacementReport r && !r.HasErrors;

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

        ChairliftCo.Core.Lifts.LiftNetwork LiftNetwork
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
        public void CycleKind(int step = 1) => Draft.CycleKind(step);

        /// <summary>Turns the next footprint by <paramref name="steps"/> × 15° (positive clockwise).</summary>
        public void Rotate(int steps) => Draft.Rotate(steps);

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

            if (frame.Undo)
            {
                var removed = Plan.RemoveLast();
                LastMessage = removed != null ? "Removed " + removed.Name : "Nothing to remove";
            }

            if (frame.WidthStep != 0) Rotate(frame.WidthStep);

            _hover.Update(frame, terrain, camera, _forest != null ? _forest.Exclusions : null);
            if (frame.PrimaryPressed) _click.Press(frame);
            else _click.Track(frame);
            if (frame.PrimaryReleased && _click.Release(frame, clickSlopPixels) && _hover.Pick.IsValid) TryPlace(_hover.Pick.Point);
        }

        /// <summary>Places the draft's facility at <paramref name="center"/>; null (with <see cref="LastMessage"/> saying why) if its check finds an error.</summary>
        public FacilitySite TryPlace(MapPoint center)
        {
            SyncTerrain();
            if (_query == null)
            {
                LastMessage = "No terrain to place on";
                return null;
            }

            var footprint = Draft.At(center, ReservedBase);
            var report = Check(footprint);
            if (report.HasErrors)
            {
                LastMessage = footprint.Spec.Name + " can't go here: " + report.FirstError;
                return null;
            }

            var site = Plan.Place(footprint);
            LastMessage = string.Format(CultureInfo.InvariantCulture, "Placed {0} facing {1} ({2:0}°)", site.Name, footprint.FacingCompass, footprint.FacingDegrees);
            return site;
        }

        void SyncTerrain()
        {
            var query = terrain != null ? terrain.Query : null;
            if (ReferenceEquals(query, _query)) return;
            _click.Cancel();
            _query = query;
            _forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
            _hover.Invalidate();
            if (query != null && _planQuery != null && !ReferenceEquals(query, _planQuery))
            {
                // A rebuilt terrain: footprints placed on the old ground are gone.
                while (Plan.RemoveLast() != null) { }
            }

            if (query != null) _planQuery = query;
        }

        /// <summary>Draws the buildings on the placed footprints and, while active, the outlines and the candidate.</summary>
        public void UpdateVisuals()
        {
            if (!enabled || !gameObject.activeInHierarchy) return;
            var query = terrain != null ? terrain.Query : null;
            if (!IsActive && Plan.Count == 0 && _view == null) return;
            if (query != null && _planQuery != null && !ReferenceEquals(query, _planQuery) && !IsActive) SyncTerrain();
            if (_view == null)
            {
                var material = MaterialResolved;
                if (material == null) return;
                _view = new FacilityFootprintView(transform, material);
            }

            var camera = ActiveCamera;
            _view.ShowPlaced(IsActive ? Plan.Sites : null, query, camera); // finished buildings need no outline
            var candidate = Candidate;
            _view.ShowCandidate(candidate, CandidateFits, candidate.HasValue ? Access : null, query, camera);
            if (query == null || BuildingMaterial == null) return;
            _models ??= new FacilityModels(transform, BuildingMaterial, terrain, terrain.GetComponent<ForestView>());
            _models.ShowPlaced(Plan.Sites, query);
            _models.ShowCandidate(candidate, CandidateFits, query);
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
                return Plan.Count == 0 ? "Facility  mode off  [B]" : string.Format(CultureInfo.InvariantCulture, "Facility  mode off  [B] · {0} footprint{1} placed", Plan.Count, Plan.Count == 1 ? "" : "s");
            string state = Candidate is FacilityFootprint f
                ? CandidateFits ? "placing " + f.Spec.Name + " — click to place" : f.Spec.Name + " can't go here — " + Report.FirstError
                : "point at the terrain to place a " + Draft.Spec.Name.ToLowerInvariant();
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

        /// <summary>"Placed    Lodge 1, Restaurant 1 (2 footprints; checks and buildings come later)"; empty when none.</summary>
        public string PlacedLine()
        {
            if (Plan.Count == 0) return "";
            var sb = new StringBuilder("Placed    ");
            int shown = 0;
            foreach (var site in Plan.Sites)
            {
                if (shown == 6)
                {
                    sb.Append(", …");
                    break;
                }

                if (shown++ > 0) sb.Append(", ");
                sb.Append(site.Name);
            }

            sb.AppendFormat(CultureInfo.InvariantCulture, " ({0} {1})", Plan.Count, Plan.Count == 1 ? "facility" : "facilities");
            return sb.ToString();
        }
    }
}
