#if UNITY_EDITOR
using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;

namespace ChairliftCo.Runtime.Winter.Preview
{
    /// <summary>
    /// Plays the scenarios in the art preview scene (M10 art): Page Up and Page Down change the scenario, Home and End the hour, the
    /// numbers 0–2 the map view, and Pause lets the time run. The gallery test drives the same object. Editor only.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class WinterPreviewer : MonoBehaviour
    {
        [SerializeField] WinterStage stage;
        [SerializeField] TerrainView terrain;
        [SerializeField] TrailDrawingTool trails;
        [SerializeField] DemoResortBuilder builder;

        [Tooltip("Hours a second while the time runs.")]
        [SerializeField] float hoursPerSecond = 0.4f;

        List<WinterScenario> _scenarios;
        int _index;
        bool _running;

        public WinterStage Stage => stage;
        public TerrainView Terrain => terrain;
        public TrailDrawingTool Trails => trails;
        public DemoResortBuilder Builder => builder;

        /// <summary>The scenarios on this resort; null until it is built.</summary>
        public IReadOnlyList<WinterScenario> Scenarios => _scenarios;

        public WinterScenario Current => _scenarios?[_index];

        public void Link(WinterStage winter, TerrainView ground, TrailDrawingTool trailTool, DemoResortBuilder demo) => (stage, terrain, trails, builder) = (winter, ground, trailTool, demo);

        void Update()
        {
            if (_scenarios == null)
            {
                if (builder.LastReport == null) return;
                _scenarios = WinterScenario.All(trails.Network, p => terrain.Query.HeightAt(p));
                var reservoirs = Reservoirs();
                foreach (var scenario in _scenarios) scenario.Reservoirs = reservoirs;
                Show(2);
            }

            if (_running) Current.HourOfDay = (Current.HourOfDay + hoursPerSecond * Time.unscaledDeltaTime) % 24.0;
        }

        /// <summary>One of each size on the gentle ground by the base.</summary>
        List<ReservoirView> Reservoirs()
        {
            var sites = new List<ReservoirView>();
            foreach (var (size, east, north, level) in new[] { (ReservoirSize.Small, 520.0, 330.0, 0.85), (ReservoirSize.Medium, 640.0, 250.0, 0.6), (ReservoirSize.Large, 390.0, 240.0, 0.95) })
            {
                sites.Add(new ReservoirView(sites.Count + 1, (int)size + 1, new MapPoint(east, north), 0.0, level));
                terrain.GetComponent<ForestView>()?.ClearTrees(ExclusionZone.Corridor("Reservoir " + size, ExclusionKind.Clearing, new MapPoint(east - 0.5, north), new MapPoint(east + 0.5, north), 2.0 * ReservoirMeshes.Of(size).SiteRadius, 0.0));
            }

            return sites;
        }

        public void Show(int index)
        {
            _index = (index + _scenarios.Count) % _scenarios.Count;
            stage.Conditions = Current;
        }

        public void Show(string scenario) => Show(_scenarios.FindIndex(s => s.Name == scenario));

        /// <summary>Puts a camera where the player's would be: looking at a place from a direction, down by an angle, from a distance.</summary>
        public void Look(Camera camera, MapPoint at, float yaw, float pitch, float distance, float up = 0f)
        {
            var focus = terrain.transform.TransformPoint(terrain.HeightField.Frame.MapToWorld(at, terrain.Query.HeightAt(at) + up).ToVector3());
            var turn = Quaternion.Euler(pitch, yaw, 0f);
            camera.transform.SetPositionAndRotation(focus - turn * Vector3.forward * distance, turn);
        }

        void OnGUI()
        {
            if (_scenarios == null) return;
            var e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.PageDown) Show(_index + 1);
                else if (e.keyCode == KeyCode.PageUp) Show(_index - 1);
                else if (e.keyCode == KeyCode.Home) Current.HourOfDay = (Current.HourOfDay + 23.5) % 24.0;
                else if (e.keyCode == KeyCode.End) Current.HourOfDay = (Current.HourOfDay + 0.5) % 24.0;
                else if (e.keyCode == KeyCode.Pause) _running = !_running;
                else if (e.keyCode >= KeyCode.Alpha0 && e.keyCode <= KeyCode.Alpha2) stage.Cover.View = (SnowMapView)(e.keyCode - KeyCode.Alpha0);
            }

            GUI.Label(new Rect(12, 8, 900, 24), $"{Current.Name}   {Current.Date:MMM d}   {(int)Current.HourOfDay:00}:{(int)(Current.HourOfDay * 60) % 60:00}   (Page Up/Down, Home/End, Pause, 0–2)");
        }
    }
}
#endif
