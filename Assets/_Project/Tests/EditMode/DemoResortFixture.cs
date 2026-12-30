using System;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The demo resort built with the real tools (5 lifts, 21 trails), with a clock, a guest roster and guest
    /// traffic linked to the lifts, for tests of guests on lifts (Steps 5.7–5.9). Guests use the development loop (everyone in at
    /// once, nobody leaves) unless <c>timed</c> asks for timed arrivals and departures (Step 6.8). Dispose to clean up.
    /// </summary>
    sealed class DemoResortFixture : IDisposable
    {
        readonly GameObject _terrainObject, _cameraObject, _simulationObject;
        readonly Material _treeMaterial, _guestMaterial;

        public TerrainView View { get; }
        public TrailDrawingTool Trails { get; }
        public LiftPlacementTool Lifts { get; }

        /// <summary>The facility tool (Step 7.3): the Base Lodge stands on the pad while the demo is built, as in the scene.</summary>
        public FacilityPlacementTool Facilities { get; }
        public SimulationClockDriver Clock { get; }
        public ResortGuests Guests { get; }
        public GuestTraffic Traffic { get; private set; }

        /// <summary>The player's cash, shared by every tool.</summary>
        public Funds Funds { get; }

        public DemoBuildReport Report { get; }

        /// <summary>When the winters of M9 opened.</summary>
        public static DateRule Thanksgiving => DateRule.Nth(4, System.DayOfWeek.Thursday, 11);

        readonly bool _timed, _restaurants;

        /// <param name="restaurants">Link the traffic to the facility tool so restaurants serve hungry guests (Step 7.4).</param>
        /// <param name="layout">The whole demo resort, or what a new game starts with (Step 8.2).</param>
        /// <param name="funds">The player's cash; $50,000 unless given.</param>
        public DemoResortFixture(int guests = 60, bool timed = false, bool restaurants = false, ResortLayout? layout = ResortLayout.Demo, Funds funds = null)
        {
            _timed = timed;
            _restaurants = restaurants;
            _terrainObject = new GameObject("Terrain (demo resort fixture)");
            View = _terrainObject.AddComponent<TerrainView>();
            View.Preset = TerrainPreset.DemoResort;
            _treeMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            var forest = _terrainObject.AddComponent<ForestView>();
            var serialized = new SerializedObject(forest);
            serialized.FindProperty("material").objectReferenceValue = _treeMaterial;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            forest.Terrain = View;
            View.Generate();

            _cameraObject = new GameObject("Camera (demo resort fixture)");
            var camera = _cameraObject.AddComponent<Camera>();
            _simulationObject = new GameObject("SimulationRoot (demo resort fixture)");
            Clock = _simulationObject.AddComponent<SimulationClockDriver>();
            funds ??= new Funds();
            Funds = funds;
            Trails = _terrainObject.AddComponent<TrailDrawingTool>();
            Trails.Terrain = View;
            Trails.ViewCamera = camera;
            Trails.Funds = funds;
            Lifts = _terrainObject.AddComponent<LiftPlacementTool>();
            Lifts.Terrain = View;
            Lifts.ViewCamera = camera;
            Lifts.TrailTool = Trails;
            Lifts.Funds = funds;
            Lifts.Clock = Clock;
            Facilities = _terrainObject.AddComponent<FacilityPlacementTool>();
            Facilities.Terrain = View;
            Facilities.ViewCamera = camera;
            Facilities.Funds = funds;
            var builder = _terrainObject.AddComponent<DemoResortBuilder>();
            builder.Terrain = View;
            builder.LiftTool = Lifts;
            builder.TrailTool = Trails;
            builder.BuildOnStart = false;
            if (layout.HasValue)
            {
                builder.Layout = layout.Value;
                var report = builder.Build();
                Assert.IsTrue(report.Complete, report.ToString());
                Report = report;
            }

            Guests = _simulationObject.AddComponent<ResortGuests>();
            Guests.Terrain = View;
            Guests.InitialGuests = guests;
            _guestMaterial = new Material(Shader.Find(ConiferMeshFactory.ShaderName));
            Traffic = NewTraffic();
        }

        /// <summary>A fresh guest traffic on the same lifts and trails (after destroying the old one and resetting roster and clock).</summary>
        public GuestTraffic NewTraffic()
        {
            var traffic = _simulationObject.AddComponent<GuestTraffic>();
            traffic.Clock = Clock;
            traffic.Guests = Guests;
            traffic.TrailTool = Trails;
            traffic.LiftTool = Lifts;
            traffic.Terrain = View;
            traffic.Material = _guestMaterial;
            traffic.TimedArrivals = _timed;
            if (_restaurants) traffic.FacilityTool = Facilities;
            return Traffic = traffic;
        }

        /// <summary>The day cycle on this resort (Step 8.3), in its planning period; its days run with <c>RunDay</c>.</summary>
        /// <param name="ordinary">Every day is an ordinary one, whatever its date (Step 9.5); else the calendar counts.</param>
        /// <param name="snow">With real snow (M10); else every trail is always groomed, as the milestones before it were balanced.</param>
        /// <param name="preseason">Winters begin on November 1, with days of getting ready (Step 10.13); else at Thanksgiving, open from the first day on.</param>
        /// <param name="guns">The snow guns are at work, as after a player has turned them on; else they are off, as every game begins (D127).</param>
        public ResortBusiness NewBusiness(bool ordinary = true, bool snow = false, bool preseason = false, bool guns = true)
        {
            Funds.Settings.Snowmaking.AtFirst = guns ? Core.Snow.SnowTarget.Standard : Core.Snow.SnowTarget.Off;
            var season = Funds.Settings.Region.Season;
            if (!preseason && season.Opens.In(2026) == new System.DateTime(2026, 11, 1)) season.Opens = Thanksgiving;
            var business = _simulationObject.AddComponent<ResortBusiness>();
            business.Clock = Clock;
            business.Guests = Guests;
            business.Traffic = Traffic;
            business.OpenAtStart = false;
            business.SimulateSnow = snow;
            business.Preseason = preseason;
            if (ordinary) business.FixedModifiers = DemandModifiers.Neutral;
            business.Hold();
            return business;
        }

        public void Dispose()
        {
            Lifts.DestroyVisuals();
            Trails.DestroyVisuals();
            Object.DestroyImmediate(_simulationObject);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
            Object.DestroyImmediate(_treeMaterial);
            Object.DestroyImmediate(_guestMaterial);
        }
    }
}
