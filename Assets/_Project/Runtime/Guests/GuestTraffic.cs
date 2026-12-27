using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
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
    /// Once a lift is built, lifts carry the guests (Steps 5.7–5.9): guests queue at a lift's entry in the
    /// order they arrive (<see cref="LiftQueue"/>), board from the front one per seat as chairs pass the load
    /// point, ride, unload at the top and ski down a run from the top station (<see cref="GuestDescents"/>:
    /// along merges, down forks they choose) to the queue of the lift at its bottom. Lifts carrying guests
    /// advance on the same ticks, so boardings and arrivals do not depend on the frame rate. Until arrivals
    /// exist (M6–M7), expected guests join the queue of each open lift with a run from its top, one per
    /// <see cref="DepartureSpacingSeconds"/>; a guest whose descent ends away from any lift goes back to the
    /// expected pool. Without a lift, guests ski each built trail from its top and go back to the expected
    /// pool at the bottom (the development loop of 5.3). Speeds follow the pitch of each guest's line and its skill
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
        [Tooltip("The built lifts guests queue for and ride (Steps 5.7–5.9); without lifts guests ski each trail from its top.")]
        [SerializeField] LiftPlacementTool liftTool;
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
        readonly Dictionary<LiftOperation, BuiltLift> _liftOf = new Dictionary<LiftOperation, BuiltLift>();
        readonly Dictionary<BuiltLift, double> _lastLiftArrival = new Dictionary<BuiltLift, double>();
        readonly Dictionary<GuestRoute, GuestDescent> _descents = new Dictionary<GuestRoute, GuestDescent>();
        readonly Dictionary<int, int> _rides = new Dictionary<int, int>();
        readonly Dictionary<int, int> _loops = new Dictionary<int, int>();
        readonly List<int> _scratch = new List<int>();
        readonly List<BuiltLift> _liftScratch = new List<BuiltLift>();
        readonly ResortGraphCache _graphs = new ResortGraphCache();
        readonly Dictionary<int, List<RunOption>> _optionsFromTop = new Dictionary<int, List<RunOption>>();
        int _optionsVersion = -1;
        Riders _riders;
        GuestMovement _movement;
        GuestFiguresView _view;
        double _liftTimeOffset;
        bool _liftTimeSet;

        public SimulationClockDriver Clock { get => clock; set => clock = value; }
        public ResortGuests Guests { get => guests; set => guests = value; }
        public TrailDrawingTool TrailTool { get => trailTool; set => trailTool = value; }
        public LiftPlacementTool LiftTool { get => liftTool; set => liftTool = value; }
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

        /// <summary>Whether lifts carry the guests (any lift built), rather than the trail loop.</summary>
        public bool LiftsCarryGuests => liftTool != null && liftTool.Lifts.Count > 0;

        /// <summary>Descents that ended in a lift's queue: a ride and a run back to a lift (Step 5.9).</summary>
        public int CompletedLoops { get; private set; }

        /// <summary>Loops guest <paramref name="guestId"/> completed.</summary>
        public int LoopsOf(int guestId) => _loops.TryGetValue(guestId, out int n) ? n : 0;

        /// <summary>Descents that ended away from any lift (the guest went back to the expected pool).</summary>
        public int LeftTheTrails { get; private set; }

        /// <summary>Guests who unloaded at a top station with no way down from it (back to the expected pool).</summary>
        public int NoWayDown { get; private set; }

        /// <summary>Descents taken although none was suitable for the guest's skill (Step 6.4).</summary>
        public int ForcedDescents { get; private set; }

        /// <summary>Ways down chosen at top stations (Step 6.4).</summary>
        public int ChosenDescents { get; private set; }

        /// <summary>The latest run choice of any guest, or null.</summary>
        public RunChoice LastChoice { get; private set; }

        /// <summary>
        /// "Runs      312 chosen · 0 forced · last: guest 12 (intermediate) Ridgeline → Pine Hollow to Lift 1 bottom
        /// station (best of 9 suitable; 4 too hard)", or null before lifts carry guests.
        /// </summary>
        public string ChoiceLine()
        {
            if (!LiftsCarryGuests) return null;
            string last = "";
            if (LastChoice != null)
            {
                var guest = guests != null ? guests.Roster.Find(LastChoice.GuestId) : null;
                last = string.Format(CultureInfo.InvariantCulture, " · last: guest {0}{1} {2}", LastChoice.GuestId,
                    guest != null ? " (" + guest.Skill.ToString().ToLowerInvariant() + ")" : "", LastChoice.Describe(trailTool != null ? trailTool.Network : null));
            }

            return string.Format(CultureInfo.InvariantCulture, "Runs      {0} chosen · {1} forced{2}", ChosenDescents, ForcedDescents, last);
        }

        /// <summary>The resort graph of the built trails and lifts (Step 6.2), rebuilt only when they change.</summary>
        public ResortGraph Graph
        {
            get
            {
                var forest = terrain != null ? terrain.GetComponent<ForestView>() : null;
                var pad = forest != null && forest.StarterSites != null ? forest.StarterSites.Base.Pad : (MapRect?)null;
                return _graphs.Get(trailTool != null ? trailTool.Network : null, liftTool != null ? liftTool.Lifts : null, pad);
            }
        }

        /// <summary>The ways down from a lift's top station (Step 6.4), listed once per graph.</summary>
        public IReadOnlyList<RunOption> OptionsFromTop(int liftId)
        {
            var graph = Graph;
            if (_optionsVersion != _graphs.Version)
            {
                _optionsFromTop.Clear();
                _optionsVersion = _graphs.Version;
            }

            if (!_optionsFromTop.TryGetValue(liftId, out var options))
            {
                options = RunOptions.From(graph, graph.LiftTop(liftId), trailTool != null ? trailTool.Network : null);
                _optionsFromTop[liftId] = options;
            }

            return options;
        }

        /// <summary>The easiest hardest difficulty among the ways down from a lift's top, or null with none.</summary>
        DifficultyLevel? EasiestFromTop(int liftId)
        {
            DifficultyLevel? easiest = null;
            foreach (var o in OptionsFromTop(liftId))
                if (easiest == null || o.Hardest < easiest) easiest = o.Hardest;
            return easiest;
        }

        /// <summary>The descent guest's route belongs to, or null (a trail-loop run).</summary>
        public GuestDescent DescentOf(GuestRoute route) => route != null && _descents.TryGetValue(route, out var d) ? d : null;

        /// <summary>Simulation time the lifts are advanced to at the end of the last tick.</summary>
        public double LiftSeconds => _liftTimeOffset + (_movement != null ? _movement.ElapsedSeconds : 0.0);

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

        void OnDestroy()
        {
            foreach (var op in _liftOf.Keys)
                if (ReferenceEquals(op.Riders, _riders)) op.Riders = null;
            _liftOf.Clear();
        }

        /// <summary>
        /// Runs <paramref name="ticks"/> simulation ticks. Each tick: the lifts run to the tick's end (boarding
        /// from the queues, unloading onto descents), expected guests join lift queues (or, without lifts, leave
        /// trail tops), guests move, and those reaching the end of their route join the next lift's queue or
        /// go back to the expected pool, in order of arrival.
        /// </summary>
        public void AdvanceTicks(long ticks)
        {
            _arrivals.Clear();
            if (ticks <= 0) return;
            SyncRoutes();
            var movement = Movement;
            var roster = guests != null ? guests.Roster : null;
            if (!_liftTimeSet)
            {
                // Lift time = the clock's time at the end of each tick (the lifts were built on the clock's time).
                double clockSeconds = clock != null ? clock.Clock.ElapsedSeconds : 0.0;
                _liftTimeOffset = System.Math.Max(0.0, clockSeconds - ticks * movement.TickSeconds) - movement.ElapsedSeconds;
                _liftTimeSet = true;
            }

            for (long t = 0; t < ticks; t++)
            {
                double tickEnd = _liftTimeOffset + movement.ElapsedSeconds + movement.TickSeconds;
                bool lifts = LiftsCarryGuests;
                if (lifts)
                {
                    SyncLifts(roster);
                    foreach (var lift in liftTool.Lifts.Lifts) lift.Operation.AdvanceTo(tickEnd);
                    if (roster != null) ArriveAtLifts(roster, tickEnd);
                }
                else if (roster != null) Depart(roster, movement.ElapsedSeconds);

                int before = _arrivals.Count;
                movement.Tick(_arrivals);
                // Same tick: in order of arrival time, then guest id, so queue order never depends on processing order.
                if (_arrivals.Count - before > 1)
                    _arrivals.Sort(before, _arrivals.Count - before, ArrivalOrder.Instance);
                for (int i = before; i < _arrivals.Count; i++) Arrive(roster, _arrivals[i]);
            }
        }

        void Arrive(GuestRoster roster, GuestArrival arrival)
        {
            CompletedRuns++;
            bool known = roster?.Find(arrival.GuestId) != null;
            if (_descents.TryGetValue(arrival.Route, out var descent))
            {
                _descents.Remove(arrival.Route);
                var lift = descent.ToLift;
                if (lift != null && liftTool != null && ReferenceEquals(liftTool.Lifts.Find(lift.Id), lift) && known)
                {
                    lift.Operation.Queue.Join(arrival.GuestId, _liftTimeOffset + arrival.ArrivalSeconds);
                    roster.SetState(arrival.GuestId, GuestState.Queueing);
                    CompletedLoops++;
                    _loops[arrival.GuestId] = LoopsOf(arrival.GuestId) + 1;
                    return;
                }

                LeftTheTrails++;
            }
            else Leave(arrival.Route);

            if (known) roster.SetState(arrival.GuestId, GuestState.Expected);
        }

        sealed class ArrivalOrder : IComparer<GuestArrival>
        {
            public static readonly ArrivalOrder Instance = new ArrivalOrder();

            public int Compare(GuestArrival a, GuestArrival b)
            {
                int c = a.ArrivalSeconds.CompareTo(b.ArrivalSeconds);
                return c != 0 ? c : a.GuestId.CompareTo(b.GuestId);
            }
        }

        /// <summary>Hooks guests onto new lifts; guests queued for removed lifts go back to the expected pool.</summary>
        void SyncLifts(GuestRoster roster)
        {
            _riders ??= new Riders(this);
            var network = liftTool.Lifts;
            foreach (var lift in network.Lifts)
            {
                if (_liftOf.ContainsKey(lift.Operation)) continue;
                _liftOf[lift.Operation] = lift;
                lift.Operation.Riders = _riders;
            }

            if (_liftOf.Count == network.Count) return;
            _liftScratch.Clear();
            foreach (var lift in _liftOf.Values)
                if (!ReferenceEquals(network.Find(lift.Id), lift)) _liftScratch.Add(lift);
            foreach (var lift in _liftScratch)
            {
                _liftOf.Remove(lift.Operation);
                _lastLiftArrival.Remove(lift);
                if (ReferenceEquals(lift.Operation.Riders, _riders)) lift.Operation.Riders = null;
                _scratch.Clear();
                lift.Operation.Queue.Clear(_scratch);
                foreach (int id in _scratch)
                    if (roster?.Find(id) != null) roster.SetState(id, GuestState.Expected);
            }
        }

        /// <summary>
        /// Development arrivals: each open lift with a way down from its top takes the next expected guest who can
        /// ski one of them (Step 6.4: beginners do not go up a lift with only harder runs), one per spacing.
        /// </summary>
        void ArriveAtLifts(GuestRoster roster, double seconds)
        {
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                if (lift.Operation.State != LiftState.Open) continue;
                if (_lastLiftArrival.TryGetValue(lift, out double last) && seconds - last < departureSpacingSeconds - 1e-9) continue;
                var easiest = EasiestFromTop(lift.Id);
                if (easiest == null) continue;
                if (roster.CountIn(GuestState.Expected) == 0) return;
                var guest = NextExpected(roster, easiest.Value);
                if (guest == null) continue;
                lift.Operation.Queue.Join(guest.Id, seconds);
                roster.SetState(guest.Id, GuestState.Queueing);
                _lastLiftArrival[lift] = seconds;
            }
        }

        void Boarded(LiftOperation op, LiftRider rider)
        {
            var roster = guests != null ? guests.Roster : null;
            if (roster?.Find(rider.GuestId) != null) roster.SetState(rider.GuestId, GuestState.Riding);
        }

        void Unloaded(LiftOperation op, LiftRider rider)
        {
            var roster = guests != null ? guests.Roster : null;
            var guest = roster?.Find(rider.GuestId);
            if (guest == null || !_liftOf.TryGetValue(op, out var lift)) return;
            int ride = _rides.TryGetValue(guest.Id, out int n) ? n + 1 : 1;
            _rides[guest.Id] = ride;
            var trails = trailTool != null ? trailTool.Network : null;
            var choice = RunChooser.Choose(guest, OptionsFromTop(lift.Id), roster.Seed, ride, Graph.LiftTop(lift.Id));
            var descent = choice != null ? GuestDescents.FromOption(lift, choice.Chosen.Option, trails, liftTool.Lifts, terrain != null ? terrain.Query : null) : null;
            if (descent == null)
            {
                NoWayDown++;
                roster.SetState(guest.Id, GuestState.Expected);
                return;
            }

            guest.History.Record(choice);
            ChosenDescents++;
            LastChoice = choice;
            if (choice.Forced) ForcedDescents++;

            var route = descent.Route;
            var turns = turnsEnabled ? GuestTurns.For(roster.Seed, guest.Id, guest.Skill, route.WidthMeters) : GuestTurns.None;
            var pace = speedByTerrain ? GuestPace.For(roster.Seed, guest.Id, guest.Skill) : null;
            Movement.Begin(guest.Id, route, pace != null ? pace.MinMetersPerSecond : speedMetersPerSecond, 0.0, turns, pace);
            _descents[route] = descent;
            roster.SetState(guest.Id, GuestState.Skiing);
        }

        sealed class Riders : ILiftRiders
        {
            readonly GuestTraffic _owner;
            public Riders(GuestTraffic owner) => _owner = owner;
            public void Boarded(LiftOperation lift, LiftRider rider) => _owner.Boarded(lift, rider);
            public void Unloaded(LiftOperation lift, LiftRider rider) => _owner.Unloaded(lift, rider);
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

            if (liftTool != null)
            {
                foreach (var lift in liftTool.Lifts.Lifts)
                {
                    var queue = lift.Operation.Queue;
                    for (int i = 0; i < queue.Count; i++)
                    {
                        var guest = roster.Find(queue[i].GuestId);
                        if (guest != null) _view.Show(guest, QueuePose(lift, i));
                    }
                }
            }

            _view.EndFrame();
        }

        /// <summary>Guests in a queue stand in lanes of this many, back from the entry.</summary>
        public const int QueueLaneLength = 8;

        public const double QueuePitchMeters = 1.1;
        public const double QueueLaneGapMeters = 1.4;

        /// <summary>
        /// Where the guest <paramref name="place"/> places from the front of <paramref name="lift"/>'s queue
        /// stands: back from the entry anchor in lanes of <see cref="QueueLaneLength"/> that switch back away
        /// from the station, facing the way the entry faces.
        /// </summary>
        public GuestPose QueuePose(BuiltLift lift, int place)
        {
            var station = lift.Report.LowerStation;
            var entry = station?.Find(StationAnchorKind.Entry);
            var center = lift.Lower.Center;
            var p = entry.HasValue ? entry.Value.Point : center;
            double fe = entry.HasValue ? entry.Value.FacingEast : 0.0, fn = entry.HasValue ? entry.Value.FacingNorth : 1.0;
            double se = fn, sn = -fe; // to the right of the facing
            if (se * (p.East - center.East) + sn * (p.North - center.North) < 0.0)
            {
                se = -se;
                sn = -sn;
            }

            int lane = place / QueueLaneLength, k = place % QueueLaneLength;
            if ((lane & 1) == 1) k = QueueLaneLength - 1 - k;
            double back = k * QueuePitchMeters, side = lane * QueueLaneGapMeters;
            var point = new MapPoint(p.East - fe * back + se * side, p.North - fn * back + sn * side);
            var query = terrain.Query;
            var world = query.Field.Frame.MapToWorld(point, query.HeightAt(point) + SurfaceLiftMeters);
            double heading = System.Math.Atan2(fe, fn) * 180.0 / System.Math.PI;
            return new GuestPose(new Vector3((float)world.X, (float)world.Y, (float)world.Z), (float)heading);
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

        /// <summary>
        /// One line for the panel about lifts carrying guests: "Lifts     12 queueing · 20 riding · 37 loops ·
        /// mean wait 34 s"; null without a lift.
        /// </summary>
        public string LiftStatusLine()
        {
            if (!LiftsCarryGuests) return null;
            int queueing = 0, riding = 0, boarded = 0;
            double waited = 0.0;
            foreach (var lift in liftTool.Lifts.Lifts)
            {
                var op = lift.Operation;
                queueing += op.Queue.Count;
                boarded += op.Queue.TotalBoarded;
                waited += op.Queue.TotalWaitSeconds;
                for (int c = 0; c < op.Chairs.Count; c++)
                for (int s = 0; s < op.SeatsPerChair; s++)
                    if (op.GuestOnSeat(c, s) > 0) riding++;
            }

            string line = string.Format(CultureInfo.InvariantCulture, "Lifts     {0} queueing · {1} riding · {2} loop{3}",
                queueing, riding, CompletedLoops, CompletedLoops == 1 ? "" : "s");
            if (boarded > 0) line += string.Format(CultureInfo.InvariantCulture, " · mean wait {0:0} s", waited / boarded);
            return line;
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

        /// <summary>The first expected guest (by id) who skis runs up to <paramref name="hardest"/>, or null.</summary>
        Guest NextExpected(GuestRoster roster, DifficultyLevel hardest)
        {
            foreach (var guest in roster.Guests)
                if (guest.State == GuestState.Expected && !Movement.IsMoving(guest.Id) && SkillComfort.CanSki(guest.Skill, hardest)) return guest;
            return null;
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
            var goneIds = new HashSet<int>();
            foreach (var trail in gone)
            {
                goneRoutes.Add(_routes[trail]);
                goneIds.Add(trail.Id);
                _routes.Remove(trail);
            }

            // Descents over a removed trail end too.
            foreach (var pair in _descents)
            {
                foreach (int id in goneIds)
                {
                    if (!pair.Value.Uses(id)) continue;
                    goneRoutes.Add(pair.Key);
                    break;
                }
            }

            var roster = guests != null ? guests.Roster : null;
            foreach (int id in Movement.StopWhere(goneRoutes.Contains))
                if (roster?.Find(id) != null) roster.SetState(id, GuestState.Expected);
            foreach (var route in goneRoutes) _descents.Remove(route);
            foreach (var route in goneRoutes)
            {
                _onRoute.Remove(route);
                _lastDeparture.Remove(route);
            }
        }
    }
}
