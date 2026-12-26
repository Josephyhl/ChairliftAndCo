using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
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
    /// <remarks>Keys: O toggles the slope overlay, I toggles this panel.</remarks>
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

        /// <summary>Panel area in IMGUI coordinates (origin top-left).</summary>
        public static readonly Rect PanelArea = new Rect(12, 12, 520, 560);

        static readonly string[] CompassPoints = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        GUIStyle _style;
        Texture2D _swatch;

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

        /// <summary>
        /// Whether a screen position (pixels, origin bottom-left) is over the shown panel, so pointer
        /// input there belongs to the panel rather than the terrain.
        /// </summary>
        public bool BlocksPointer(Vector2 screenPosition, float screenHeight)
        {
            if (!showPanel || !isActiveAndEnabled) return false;
            return PanelArea.Contains(new Vector2(screenPosition.x, screenHeight - screenPosition.y));
        }

        /// <summary>Inspection of the point under the pointer this frame; null when the pointer is off the terrain.</summary>
        public TerrainInspection? Current { get; private set; }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.oKey.wasPressedThisFrame && terrain != null) terrain.SetSlopeOverlayVisible(!terrain.SlopeOverlayVisible);
                if (keyboard.iKey.wasPressedThisFrame) showPanel = !showPanel;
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

        void OnGUI()
        {
            if (!showPanel || terrain == null || terrain.Query == null) return;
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

            if (trailTool != null && trailTool.isActiveAndEnabled)
            {
                GUILayout.Label(trailTool.StatusLine(), _style);
                string difficulty = trailTool.DifficultyLine();
                if (difficulty.Length > 0) GUILayout.Label(difficulty, _style);
                string profile = trailTool.MetricsLine();
                if (profile.Length > 0) GUILayout.Label(profile, _style);
                if (trailTool.IsActive) GUILayout.Label(TrailDrawingTool.HintLine, _style);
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

            if (Current.HasValue && camera != null) DrawMarker(camera, Current.Value);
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
