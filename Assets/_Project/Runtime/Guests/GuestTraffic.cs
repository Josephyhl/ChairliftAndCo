using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;

namespace ChairliftCo.Runtime.Guests
{
    /// <summary>
    /// Guests skiing the built trails (Step 5.3). Every simulation tick of the linked clock it sends the
    /// next expected guest from the roster to the top of each trail that has room (one departure per
    /// <see cref="DepartureSpacingSeconds"/>, at most <see cref="GuestsPerTrail"/> on a trail) and moves
    /// everyone by distance along the trail's centerline (<see cref="GuestMovement"/>), so arrival times
    /// do not depend on the frame rate. Each guest carves its own seeded S-turns inside the trail (Step 5.4,
    /// <see cref="GuestTurns"/>: never closer than the edge margin to the trail's edge). Every frame it
    /// draws the figures between the last two ticks on the trail surface, facing along their own line,
    /// pitched with the slope and leaning into each turn.
    /// Development loop until lifts carry guests (5.8–5.9) and arrivals exist (M6–M7): a guest who reaches
    /// the bottom goes back to the expected pool. Speeds follow the pitch of each guest's line and its skill
    /// (Step 5.5, <see cref="GuestPace"/>): routes carry the terrain's elevation, every guest leaves the top
    /// at its slowest speed and stays within its skill's minimum and maximum; with speed by terrain off,
    /// everyone skis at one fixed speed. Guests keep their distance to whoever is in their way, on any trail
    /// (Step 5.6, <see cref="GuestSpacing"/>), and ski past where their turns carry them apart.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)] // after SimulationClockDriver advanced the clock this frame
    [AddComponentMenu("Chairlift & Co./Guest Traffic")]
    public sealed class GuestTraffic : MonoBehaviour
    {
        public const float DefaultSpeedMetersPerSecond = 8f;
        public const int DefaultGuestsPerTrail = 12;
        public const float DefaultDepartureSpacingSeconds = 4f;

        /// <summary>The trail surface floats this far above the terrain (TrailRibbon); feet stand on it.</summary>
        public const float SurfaceLiftMeters = 0.08f;

        [SerializeField] SimulationClockDriver clock;
        [SerializeField] ResortGuests guests;
        [SerializeField] TrailDrawingTool trailTool;
        [SerializeField] TerrainView terrain;
        [Tooltip("Material for the guest figures (the faceted vertex-color shader).")]
        [SerializeField] Material material;
        [Tooltip("Fixed speed for every guest when speed by terrain is off.")]
        [SerializeField, Min(0.5f)] float speedMetersPerSecond = DefaultSpeedMetersPerSecond;
        [Tooltip("Speed by pitch and skill within each skill's limits (Step 5.5); off = the fixed speed.")]
        [SerializeField] bool speedByTerrain = true;
        [Tooltip("Guests keep their distance to the guest ahead and give way at merges (Step 5.6); off = they ski through each other.")]
        [SerializeField] bool spacingEnabled = true;
        [SerializeField, Min(0)] int guestsPerTrail = DefaultGuestsPerTrail;
        [SerializeField, Min(0.1f)] float departureSpacingSeconds = DefaultDepartureSpacingSeconds;
        [Tooltip("S-turns inside the trail (Step 5.4); off = straight down the centerline.")]
        [SerializeField] bool turnsEnabled = true;

        readonly Dictionary<BuiltTrail, GuestRoute> _routes = new Dictionary<BuiltTrail, GuestRoute>();
        readonly Dictionary<GuestRoute, double> _lastDeparture = new Dictionary<GuestRoute, double>();
        readonly Dictionary<GuestRoute, int> _onRoute = new Dictionary<GuestRoute, int>();
        readonly List<GuestArrival> _arrivals = new List<GuestArrival>();
        GuestMovement _movement;
        GuestFiguresView _view;

        public SimulationClockDriver Clock { get => clock; set => clock = value; }
        public ResortGuests Guests { get => guests; set => guests = value; }
        public TrailDrawingTool TrailTool { get => trailTool; set => trailTool = value; }
        public TerrainView Terrain { get => terrain; set => terrain = value; }
        public Material Material { get => material; set => material = value; }
        public float SpeedMetersPerSecond { get => speedMetersPerSecond; set => speedMetersPerSecond = Mathf.Max(0.5f, value); }
        public int GuestsPerTrail { get => guestsPerTrail; set => guestsPerTrail = Mathf.Max(0, value); }
        public float DepartureSpacingSeconds { get => departureSpacingSeconds; set => departureSpacingSeconds = Mathf.Max(0.1f, value); }
        public bool TurnsEnabled { get => turnsEnabled; set => turnsEnabled = value; }
        public bool SpeedByTerrain { get => speedByTerrain; set => speedByTerrain = value; }

        public bool SpacingEnabled
        {
            get => spacingEnabled;
            set
            {
                spacingEnabled = value;
                if (_movement != null) _movement.Spacing = value ? _movement.Spacing ?? new GuestSpacing() : null;
            }
        }

        /// <summary>The movement state, created with the clock's tick length on first use.</summary>
        public GuestMovement Movement => _movement ??= new GuestMovement(clock != null ? clock.Clock.TickDurationSeconds : 0.1)
        {
            Spacing = spacingEnabled ? new GuestSpacing() : null,
        };

        /// <summary>Guests who finished a run so far.</summary>
        public int CompletedRuns { get; private set; }

        /// <summary>Arrivals of the last <see cref="AdvanceTicks"/>, in order.</summary>
        public IReadOnlyList<GuestArrival> LastArrivals => _arrivals;

        public GuestFiguresView View => _view;

        void Update()
        {
            if (clock == null) return;
            AdvanceTicks(clock.LastStepTicks);
            DrawFrame(clock.Clock.InterpolationAlpha);
        }

        void OnDisable()
        {
            _view?.Destroy();
            _view = null;
        }

        /// <summary>Runs <paramref name="ticks"/> simulation ticks: departures, then movement, then arrivals.</summary>
        public void AdvanceTicks(long ticks)
        {
            _arrivals.Clear();
            if (ticks <= 0) return;
            SyncRoutes();
            var movement = Movement;
            var roster = guests != null ? guests.Roster : null;
            for (long t = 0; t < ticks; t++)
            {
                if (roster != null) Depart(roster, movement.ElapsedSeconds);
                int before = _arrivals.Count;
                movement.Tick(_arrivals);
                for (int i = before; i < _arrivals.Count; i++)
                {
                    var arrival = _arrivals[i];
                    Leave(arrival.Route);
                    CompletedRuns++;
                    if (roster?.Find(arrival.GuestId) != null) roster.SetState(arrival.GuestId, GuestState.Expected);
                }
            }
        }

        /// <summary>Draws every moving guest at <paramref name="alpha"/> between the last two ticks (0–1).</summary>
        public void DrawFrame(double alpha)
        {
            if (guests == null || terrain == null || terrain.Query == null || _movement == null) return;
            _view ??= new GuestFiguresView(material, transform);
            var roster = guests.Roster;
            _view.BeginFrame();
            foreach (var progress in _movement.Moving)
            {
                var guest = roster.Find(progress.GuestId);
                if (guest == null) continue;
                _view.Show(guest, PoseAt(progress.Route, progress.InterpolatedDistance(alpha), progress.SpeedMetersPerSecond, progress.Turns, progress.InterpolatedShift(alpha)));
            }

            _view.EndFrame();
        }

        /// <summary>
        /// The figure pose <paramref name="distanceMeters"/> down <paramref name="route"/> on the guest's own line
        /// (its <paramref name="turns"/>, stepped aside by <paramref name="shiftMeters"/> to pass): on the trail
        /// surface, facing along the line, pitched by the descent along it and leaning by its radius.
        /// </summary>
        public GuestPose PoseAt(GuestRoute route, double distanceMeters, double speed, GuestTurns turns = null, double shiftMeters = 0.0)
        {
            turns ??= GuestTurns.None;
            var query = terrain.Query;
            var frame = query.Field.Frame;
            var point = turns.PointOn(route, distanceMeters, shiftMeters);
            var world = frame.MapToWorld(point, query.HeightAt(point) + SurfaceLiftMeters);

            // Pitch: the descent along the guest's line over ± 2 m of centerline (positive downhill tips it forward).
            const double half = 2.0;
            double from = System.Math.Max(0.0, distanceMeters - half), to = System.Math.Min(route.LengthMeters, distanceMeters + half);
            double pitch = 0.0;
            if (to - from > 1e-6)
            {
                var a = turns.PointOn(route, from, shiftMeters);
                var b = turns.PointOn(route, to, shiftMeters);
                double run = System.Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));
                double drop = query.HeightAt(a) - query.HeightAt(b);
                if (run > 1e-6) pitch = System.Math.Atan2(drop, run) * 180.0 / System.Math.PI;
            }

            double lean = GuestLean.Degrees(speed, turns.TurnRadiusOn(route, distanceMeters));
            return new GuestPose(new Vector3((float)world.X, (float)world.Y, (float)world.Z), (float)turns.HeadingOn(route, distanceMeters), (float)pitch, (float)lean);
        }

        /// <summary>One line for the panel: how many are skiing on how many trails, runs finished, how many give way and their mean speed.</summary>
        public string StatusLine()
        {
            int moving = _movement != null ? _movement.MovingCount : 0;
            int trails = trailTool != null ? trailTool.BuiltTrails.Count : 0;
            string line = string.Format(CultureInfo.InvariantCulture, "Skiing    {0} guest{1} on {2} trail{3} · {4} run{5} finished",
                moving, moving == 1 ? "" : "s", trails, trails == 1 ? "" : "s", CompletedRuns, CompletedRuns == 1 ? "" : "s");
            if (moving == 0) return line;
            double sum = 0.0;
            foreach (var progress in _movement.Moving) sum += progress.SpeedMetersPerSecond;
            int giving = _movement.GivingWayCount;
            if (giving > 0) line += string.Format(CultureInfo.InvariantCulture, " · {0} giving way", giving);
            return line + string.Format(CultureInfo.InvariantCulture, " · mean {0:0} km/h", 3.6 * sum / moving);
        }

        void Depart(GuestRoster roster, double now)
        {
            if (guestsPerTrail <= 0) return;
            foreach (var route in _routes.Values)
            {
                _onRoute.TryGetValue(route, out int count);
                if (count >= guestsPerTrail) continue;
                if (_lastDeparture.TryGetValue(route, out double last) && now - last < departureSpacingSeconds - 1e-9) continue;
                var guest = NextExpected(roster);
                if (guest == null) return;
                var turns = turnsEnabled ? GuestTurns.For(roster.Seed, guest.Id, guest.Skill, route.WidthMeters) : GuestTurns.None;
                var pace = speedByTerrain ? GuestPace.For(roster.Seed, guest.Id, guest.Skill) : null;
                Movement.Begin(guest.Id, route, pace != null ? pace.MinMetersPerSecond : speedMetersPerSecond, 0.0, turns, pace);
                roster.SetState(guest.Id, GuestState.Skiing);
                _onRoute[route] = count + 1;
                _lastDeparture[route] = now;
            }
        }

        Guest NextExpected(GuestRoster roster)
        {
            if (roster.CountIn(GuestState.Expected) == 0) return null;
            foreach (var guest in roster.Guests)
                if (guest.State == GuestState.Expected && !Movement.IsMoving(guest.Id)) return guest;
            return null;
        }

        void Leave(GuestRoute route)
        {
            if (_onRoute.TryGetValue(route, out int count)) _onRoute[route] = System.Math.Max(0, count - 1);
        }

        /// <summary>Routes for the trails built now; guests on removed trails go back to the expected pool.</summary>
        void SyncRoutes()
        {
            var trails = trailTool != null ? trailTool.BuiltTrails : null;
            var current = new HashSet<BuiltTrail>();
            if (trails != null)
            {
                foreach (var trail in trails)
                {
                    current.Add(trail);
                    if (!_routes.ContainsKey(trail) && trail.Centerline != null && trail.Centerline.Count >= 2)
                        _routes[trail] = GuestRoute.FromTrail(trail, terrain != null ? terrain.Query : null);
                }
            }

            var gone = new List<BuiltTrail>();
            foreach (var trail in _routes.Keys)
                if (!current.Contains(trail)) gone.Add(trail);
            if (gone.Count == 0) return;

            var goneRoutes = new HashSet<GuestRoute>();
            foreach (var trail in gone)
            {
                goneRoutes.Add(_routes[trail]);
                _routes.Remove(trail);
            }

            var roster = guests != null ? guests.Roster : null;
            foreach (int id in Movement.StopWhere(goneRoutes.Contains))
                if (roster?.Find(id) != null) roster.SetState(id, GuestState.Expected);
            foreach (var route in goneRoutes)
            {
                _onRoute.Remove(route);
                _lastDeparture.Remove(route);
            }
        }
    }
}
