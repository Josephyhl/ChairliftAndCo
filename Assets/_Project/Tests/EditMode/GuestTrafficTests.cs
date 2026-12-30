using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Step 5.3 in the game: guests ski a trail built through the trail tool on the default seed, sent off
    /// spaced, moved by simulation ticks and drawn on the trail surface; the same arrivals at 30 and 144 fps.
    /// Step 5.5: speeds follow the terrain under each guest within its skill's limits (or one fixed speed).
    /// </summary>
    public class GuestTrafficTests
    {
        const int Width = 1600, Height = 900;

        /// <summary>The green run of the M3 gate, top to bottom.</summary>
        static readonly MapPoint[] Run = { new MapPoint(1270, 560), new MapPoint(1396, 461) };

        GameObject _terrainObject, _cameraObject, _simulationObject;
        TerrainView _view;
        Camera _camera;
        RenderTexture _target;
        TrailDrawingTool _tool;
        ResortGuests _guests;
        SimulationClockDriver _clock;
        GuestTraffic _traffic;
        Material _material;

        [SetUp]
        public void SetUp()
        {
            _terrainObject = new GameObject("Terrain (guest traffic)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _view.Generate();
            _cameraObject = new GameObject("Camera (guest traffic)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.farClipPlane = 8000f;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;
            _tool = _terrainObject.AddComponent<TrailDrawingTool>();
            _tool.Terrain = _view;
            _tool.ViewCamera = _camera;
            _tool.Funds = new Funds();

            _simulationObject = new GameObject("SimulationRoot (guest traffic)");
            _clock = _simulationObject.AddComponent<SimulationClockDriver>();
            _guests = _simulationObject.AddComponent<ResortGuests>();
            _guests.Terrain = _view;
            _guests.InitialGuests = 40;
            _material = new Material(Shader.Find(ConiferMeshFactory.ShaderName));
            _traffic = NewTraffic();
        }

        GuestTraffic NewTraffic()
        {
            var traffic = _simulationObject.AddComponent<GuestTraffic>();
            traffic.Clock = _clock;
            traffic.Guests = _guests;
            traffic.TrailTool = _tool;
            traffic.Terrain = _view;
            traffic.Material = _material;
            traffic.TimedArrivals = false; // the development loop these tests were written for (Steps 5.3–5.6)
            return traffic;
        }

        [TearDown]
        public void TearDown()
        {
            _tool.DestroyVisuals();
            Object.DestroyImmediate(_simulationObject);
            Object.DestroyImmediate(_material);
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
        }

        Vector2 Screen(MapPoint p)
        {
            var w = MapFrame.Default.MapToWorld(p, _view.Query.HeightAt(p));
            var s = _camera.WorldToScreenPoint(new Vector3((float)w.X, (float)w.Y, (float)w.Z));
            return new Vector2(s.x, s.y);
        }

        BuiltTrail BuildRun()
        {
            var mid = new MapPoint((Run[0].East + Run[1].East) / 2, (Run[0].North + Run[1].North) / 2);
            var w = MapFrame.Default.MapToWorld(mid, _view.Query.HeightAt(mid));
            var rotation = Quaternion.Euler(70f, 0f, 0f);
            _camera.transform.SetPositionAndRotation(new Vector3((float)w.X, (float)w.Y, (float)w.Z) - rotation * Vector3.forward * 500f, rotation);
            _tool.Activate();
            _tool.Step(default);
            foreach (var p in Run)
            {
                var at = Screen(p);
                var press = PointerFrame.At(at);
                press.PrimaryPressed = true;
                var release = PointerFrame.At(at);
                release.PrimaryReleased = true;
                foreach (var f in new[] { PointerFrame.At(at), press, release }) _tool.Step(f);
            }

            _tool.Step(PointerFrame.At(new Vector2(20, 20)));
            _tool.DraftName = "Meadow";
            var trail = _tool.TryConfirm();
            Assert.IsNotNull(trail, _tool.LastConfirmMessage);
            _tool.Deactivate();
            return trail;
        }

        [Test]
        public void Guests_SkiTheBuiltTrail_SpacedApart_OnItsSurface_AndFinishRuns()
        {
            _traffic.GuestsPerTrail = 5;
            _traffic.DepartureSpacingSeconds = 4f;
            _traffic.SpeedMetersPerSecond = 8f;
            var roster = _guests.Roster;

            _traffic.AdvanceTicks(10);
            Assert.AreEqual(0, _traffic.Movement.MovingCount, "no trail, nobody skis");

            var trail = BuildRun();
            var route = GuestRoute.FromTrail(trail);
            _traffic.AdvanceTicks(1);
            Assert.AreEqual(1, _traffic.Movement.MovingCount, "the first guest leaves at once");
            Assert.AreEqual(1, roster.CountIn(GuestState.Skiing));
            Assert.AreEqual(1, roster.Present);
            _traffic.AdvanceTicks(39);
            Assert.AreEqual(1, _traffic.Movement.MovingCount, "next one only after 4 s");
            _traffic.AdvanceTicks(1);
            Assert.AreEqual(2, _traffic.Movement.MovingCount);

            // Run long enough for several laps; never more than five on the trail, counts always agree.
            // Speeds follow the terrain, each within its skill's limits.
            var limits = new GuestSpeedSettings();
            var speeds = new HashSet<double>();
            double slowest = double.MaxValue, fastest = 0.0;
            long firstArrivalTick = 0;
            int maxMoving = 0;
            for (int t = 0; t < 1200; t++)
            {
                _traffic.AdvanceTicks(1);
                if (firstArrivalTick == 0 && _traffic.LastArrivals.Count > 0) firstArrivalTick = _traffic.LastArrivals[0].Tick;
                maxMoving = Mathf.Max(maxMoving, _traffic.Movement.MovingCount);
                Assert.AreEqual(_traffic.Movement.MovingCount, roster.CountIn(GuestState.Skiing), $"tick {t}: skiing guests are the moving ones");
                foreach (var progress in _traffic.Movement.Moving)
                {
                    var skill = limits.For(roster.Find(progress.GuestId).Skill);
                    double v = progress.SpeedMetersPerSecond;
                    double least = progress.IsGivingWay ? new GuestSpacingSettings().FloorMetersPerSecond : skill.MinMetersPerSecond;
                    Assert.That(v, Is.InRange(least, skill.MaxMetersPerSecond), $"tick {t}: guest {progress.GuestId} within its skill's speeds (giving way: down to the floor)");
                    Assert.IsNotNull(progress.Pace);
                    speeds.Add(System.Math.Round(v, 3));
                    slowest = System.Math.Min(slowest, v);
                    fastest = System.Math.Max(fastest, v);
                }
            }

            TestContext.WriteLine($"trail {route.LengthMeters:0.0} m, mean pitch {trail.Profile.AverageAngleDegrees:0.0}°, steepest {trail.Profile.SteepestSustainedDegrees:0.0}°; first arrival tick {firstArrivalTick}; {_traffic.CompletedRuns} runs; speeds {slowest:0.00}–{fastest:0.00} m/s; {_traffic.StatusLine()}");
            Assert.AreEqual(5, maxMoving);
            Assert.Greater(speeds.Count, 100, "speeds change with the slope and differ between guests");
            Assert.Greater(fastest, slowest + 2.0);
            double topSpeed = limits.For(GuestSkill.Expert).MaxMetersPerSecond;
            Assert.GreaterOrEqual(firstArrivalTick, 10 + (long)(route.LengthMeters / topSpeed / 0.1), "nobody outruns the fastest skill's limit");
            Assert.Greater(_traffic.CompletedRuns, 10);
            StringAssert.StartsWith("Skiing    5 guests on 1 trail", _traffic.StatusLine());
            StringAssert.EndsWith(" km/h", _traffic.StatusLine());

            // Drawn on the trail surface on their own line, inside the trail, facing along the line.
            var camera = Camera.main;
            GameObject own = null;
            if (camera == null) camera = (own = new GameObject("Camera") { tag = "MainCamera" }).AddComponent<Camera>();
            var middle = route.PointAt(0.5 * route.LengthMeters);
            camera.transform.position = MapFrame.Default.MapToWorld(middle, _view.Query.HeightAt(middle) + 60.0).ToVector3();
            _traffic.DrawFrame(0.5);
            Assert.AreEqual(5, _traffic.View.ShownCount);
            foreach (var progress in _traffic.Movement.Moving)
            {
                var figure = _traffic.View.Figure(progress.GuestId).transform;
                double s = progress.InterpolatedDistance(0.5);
                var point = progress.Turns.PointOn(route, s, progress.InterpolatedShift(0.5));
                var world = MapFrame.Default.MapToWorld(point, _view.Query.HeightAt(point) + GuestTraffic.SurfaceLiftMeters);
                Assert.LessOrEqual(GuestTurnsTests.DistanceToLine(route, point), GuestTurns.MaxOffsetMeters(trail.WidthMeters) + 0.05, "inside the trail");
                var sample = route.Sample(s);
                Assert.AreEqual((float)world.X, figure.position.x, 1e-3f);
                Assert.AreEqual((float)world.Y, figure.position.y, 1e-3f, "feet on the trail surface");
                Assert.AreEqual((float)world.Z, figure.position.z, 1e-3f);
                var forward = figure.forward;
                float heading = (float)(progress.Turns.HeadingOn(route, s) * System.Math.PI / 180.0);
                var along = new Vector2(Mathf.Sin(heading), Mathf.Cos(heading));
                Assert.Greater(Vector2.Dot(new Vector2(forward.x, forward.z).normalized, along), 0.99f, "facing along its own line");
                Assert.Greater(along.x * (float)sample.DirectionEast + along.y * (float)sample.DirectionNorth, 0.3f, "and still down the trail");
                double drop = _view.Query.HeightAt(progress.Turns.PointOn(route, s - 2)) - _view.Query.HeightAt(progress.Turns.PointOn(route, s + 2));
                if (System.Math.Abs(drop) > 0.05) Assert.AreEqual(-System.Math.Sign(drop), System.Math.Sign(forward.y), "tipped forward downhill, back uphill");
            }

            // From far off they are at the same places in simpler figures, upright, and it makes no difference to them (Step 13.5).
            var before = _traffic.Movement.Moving.ToDictionary(p => p.GuestId, p => (p.DistanceMeters, _traffic.View.Figure(p.GuestId).transform.position));
            camera.transform.position += 2000f * Vector3.up;
            _traffic.DrawFrame(0.5);
            Assert.AreEqual(5, _traffic.View.ShownCount);
            foreach (var progress in _traffic.Movement.Moving)
            {
                var figure = _traffic.View.Figure(progress.GuestId);
                Assert.AreEqual(before[progress.GuestId], (progress.DistanceMeters, figure.transform.position));
                Assert.AreEqual(0f, figure.transform.forward.y, 1e-4f);
                Assert.Less(figure.GetComponent<MeshFilter>().sharedMesh.vertexCount, 300);
            }

            Object.DestroyImmediate(own);
        }

        [Test]
        public void SpeedByTerrainOff_EveryoneSkisTheFixedSpeed()
        {
            _traffic.GuestsPerTrail = 5;
            _traffic.SpeedByTerrain = false;
            _traffic.SpeedMetersPerSecond = 8f;
            var route = GuestRoute.FromTrail(BuildRun());
            long firstArrivalTick = 0;
            for (int t = 0; t < 600 && firstArrivalTick == 0; t++)
            {
                _traffic.AdvanceTicks(1);
                if (_traffic.LastArrivals.Count > 0) firstArrivalTick = _traffic.LastArrivals[0].Tick;
                foreach (var progress in _traffic.Movement.Moving)
                {
                    Assert.AreEqual(8.0, progress.SpeedMetersPerSecond, 1e-6);
                    Assert.IsNull(progress.Pace);
                }
            }

            long straightTick = (long)System.Math.Ceiling(route.LengthMeters / 8.0 / 0.1 - 1e-9);
            Assert.That(firstArrivalTick, Is.InRange(straightTick, straightTick + (long)(0.15 * straightTick)),
                "first guest arrives after its line's length / speed: a little longer than the centerline");
        }

        [Test]
        public void Arrivals_AreTheSame_At30And144FramesPerSecond()
        {
            BuildRun();
            var at30 = Record(1.0 / 30);
            Object.DestroyImmediate(_traffic);
            _guests.ResetRoster();
            _clock.Clock.Reset();
            _traffic = NewTraffic();
            var at144 = Record(1.0 / 144);

            TestContext.WriteLine($"{at30.Count} arrivals; first {at30.First()}; last {at30.Last()}");
            Assert.Greater(at30.Count, 20);
            // Compare up to tick 1150 (115 s), clear of where the two frame sequences stop feeding time.
            CollectionAssert.AreEqual(at30.Where(a => a.tick <= 1150).ToList(), at144.Where(a => a.tick <= 1150).ToList(), "same guests arrive in the same ticks at the same times");
        }

        List<(int guest, long tick, double seconds)> Record(double frameSeconds)
        {
            var arrivals = new List<(int, long, double)>();
            for (double fed = 0; fed < 120.0; fed += frameSeconds)
            {
                _clock.Step(frameSeconds);
                _traffic.AdvanceTicks(_clock.LastStepTicks);
                foreach (var a in _traffic.LastArrivals) arrivals.Add((a.GuestId, a.Tick, System.Math.Round(a.ArrivalSeconds, 9)));
                _traffic.DrawFrame(_clock.Clock.InterpolationAlpha);
            }

            return arrivals;
        }

        [Test]
        public void RemovingTheTrail_SendsItsSkiersBackToTheExpectedPool()
        {
            var trail = BuildRun();
            _traffic.AdvanceTicks(200);
            int moving = _traffic.Movement.MovingCount;
            Assert.Greater(moving, 1);
            _traffic.DrawFrame(1.0);
            Assert.AreEqual(moving, _traffic.View.ShownCount);

            Assert.IsNull(_tool.RemoveTrail(trail.Id));
            _traffic.AdvanceTicks(1);
            _traffic.DrawFrame(1.0);
            Assert.AreEqual(0, _traffic.Movement.MovingCount);
            Assert.AreEqual(0, _guests.Roster.CountIn(GuestState.Skiing));
            Assert.AreEqual(_guests.Roster.Count, _guests.Roster.CountIn(GuestState.Expected));
            Assert.AreEqual(0, _traffic.View.ShownCount, "their figures are hidden");
        }
    }
}
