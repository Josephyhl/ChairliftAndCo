using System;
using System.Collections.Generic;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Guests
{
    /// <summary>Where a moving guest is: its route, distance now and at the start of the last tick, and speed.</summary>
    public readonly struct GuestProgress
    {
        public GuestProgress(int guestId, GuestRoute route, double distanceMeters, double previousDistanceMeters, double speedMetersPerSecond, GuestTurns turns = null, GuestPace pace = null, bool givingWay = false,
            double shiftMeters = 0.0, double previousShiftMeters = 0.0)
        {
            ShiftMeters = shiftMeters;
            PreviousShiftMeters = previousShiftMeters;
            Turns = turns ?? GuestTurns.None;
            Pace = pace;
            IsGivingWay = givingWay;
            GuestId = guestId;
            Route = route;
            DistanceMeters = distanceMeters;
            PreviousDistanceMeters = previousDistanceMeters;
            SpeedMetersPerSecond = speedMetersPerSecond;
        }

        public int GuestId { get; }
        public GuestRoute Route { get; }
        public double DistanceMeters { get; }
        public double PreviousDistanceMeters { get; }
        public double SpeedMetersPerSecond { get; }

        /// <summary>The guest's turns on this route (Step 5.4); <see cref="GuestTurns.None"/> for straight down the line.</summary>
        public GuestTurns Turns { get; }

        /// <summary>The guest's pace (Step 5.5), or null for a fixed speed.</summary>
        public GuestPace Pace { get; }

        /// <summary>Whether spacing (Step 5.6) held the guest back in its last tick.</summary>
        public bool IsGivingWay { get; }

        /// <summary>Sideways step from its own line to pass someone (Step 5.6; + right of travel), now and at the start of the last tick.</summary>
        public double ShiftMeters { get; }
        public double PreviousShiftMeters { get; }

        /// <summary>Sideways step for display between ticks (see <see cref="InterpolatedDistance"/>).</summary>
        public double InterpolatedShift(double alpha)
        {
            if (!(alpha > 0.0)) return PreviousShiftMeters;
            if (alpha >= 1.0) return ShiftMeters;
            return PreviousShiftMeters + (ShiftMeters - PreviousShiftMeters) * alpha;
        }

        /// <summary>Where the guest is drawn between ticks: on its own line, stepped aside, inside the trail.</summary>
        public MapPoint InterpolatedPoint(double alpha) => Turns.PointOn(Route, InterpolatedDistance(alpha), InterpolatedShift(alpha));

        /// <summary>Distance for display between ticks: <paramref name="alpha"/> 0 = start of the last tick, 1 = now.</summary>
        public double InterpolatedDistance(double alpha)
        {
            if (!(alpha > 0.0)) return PreviousDistanceMeters;
            if (alpha >= 1.0) return DistanceMeters;
            return PreviousDistanceMeters + (DistanceMeters - PreviousDistanceMeters) * alpha;
        }
    }

    /// <summary>A guest that reached the end of its route, and exactly when (simulated seconds, between ticks).</summary>
    public readonly struct GuestArrival
    {
        public GuestArrival(int guestId, GuestRoute route, double arrivalSeconds, long tick)
        {
            GuestId = guestId;
            Route = route;
            ArrivalSeconds = arrivalSeconds;
            Tick = tick;
        }

        public int GuestId { get; }
        public GuestRoute Route { get; }

        /// <summary>Simulated time of arrival: the tick's start plus the remaining distance over the speed.</summary>
        public double ArrivalSeconds { get; }

        /// <summary>The tick (1-based count of <see cref="GuestMovement.Tick()"/> calls) in which the guest arrived.</summary>
        public long Tick { get; }
    }

    /// <summary>
    /// Moves guests by distance along their routes (Step 5.3), one fixed simulation tick at a time, so
    /// where a guest is and when it arrives depend only on the number of ticks, never on the frame rate.
    /// Each tick a guest covers speed × tick seconds of ground: along the centerline that is that distance
    /// divided by its turns' stretch (Step 5.4: crossing the trail makes the line longer), clamped at the
    /// end of its route; arriving guests are reported (in guest id order) and removed. The previous
    /// distance is kept for drawing between ticks. A guest begun with a <see cref="GuestPace"/> (Step 5.5)
    /// first updates its speed each tick: toward the target for the pitch of its own line where it stands,
    /// at limited acceleration or braking, always within its pace's [min, max]; it then moves at that speed
    /// for the whole tick. Without a pace the speed stays as set.
    /// With <see cref="Spacing"/> (Step 5.6) each guest's speed for the tick is further held so it keeps its
    /// distance to whoever is in its way (see <see cref="GuestSpacing"/>), from everyone's positions and speeds at
    /// the start of the tick; a paced guest then picks up speed again at its pace's acceleration. A guest held
    /// behind a slower one steps sideways off its line to pass, and drifts back once clear (the total offset
    /// always stays inside the trail).
    /// </summary>
    public sealed partial class GuestMovement
    {
        sealed class Mover
        {
            public int Id;
            public GuestRoute Route;
            public double Distance;
            public double Previous;
            public double Speed;
            public GuestTurns Turns;
            public GuestPace Pace;
            public double Current; // speed actually skied in the last tick
            public bool GivingWay;
            public double Shift, PreviousShift;
            public double Stretch, Target; // of its line where it stands at the start of this tick (see Look)
            public int Near; // where on its route it was looked up last
        }

        SpacingAgent[] _agents = new SpacingAgent[0];
        double[] _limits = new double[0];
        int[] _sides = new int[0];

        // Sorted by guest id, so ticks and arrivals are in a fixed order.
        readonly List<Mover> _movers = new List<Mover>();

        public GuestMovement(double tickSeconds)
        {
            if (!(tickSeconds > 0.0) || double.IsInfinity(tickSeconds))
                throw new ArgumentOutOfRangeException(nameof(tickSeconds), tickSeconds, "Tick length must be positive and finite.");
            TickSeconds = tickSeconds;
        }

        public double TickSeconds { get; }

        /// <summary>Ticks advanced so far.</summary>
        public long TickCount { get; private set; }

        /// <summary>Simulated seconds advanced so far (derived from the tick count, so it never drifts).</summary>
        public double ElapsedSeconds => TickCount * TickSeconds;

        public int MovingCount => _movers.Count;

        /// <summary>Local spacing between guests (Step 5.6), or null for none: guests then ski through each other.</summary>
        public GuestSpacing Spacing { get; set; }

        /// <summary>Guests that spacing held back in the last tick.</summary>
        public int GivingWayCount
        {
            get
            {
                int n = 0;
                foreach (var m in _movers) if (m.GivingWay) n++;
                return n;
            }
        }

        /// <summary>
        /// Puts a guest on a route at <paramref name="startDistanceMeters"/>; a guest follows one route at a time.
        /// With a <paramref name="pace"/>, <paramref name="speedMetersPerSecond"/> is the starting speed (held within the pace's limits).
        /// </summary>
        public void Begin(int guestId, GuestRoute route, double speedMetersPerSecond, double startDistanceMeters = 0.0, GuestTurns turns = null, GuestPace pace = null)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            ValidateSpeed(speedMetersPerSecond);
            if (double.IsNaN(startDistanceMeters) || startDistanceMeters < 0.0 || startDistanceMeters > route.LengthMeters)
                throw new ArgumentOutOfRangeException(nameof(startDistanceMeters), startDistanceMeters, "Must be on the route.");
            int index = IndexOf(guestId);
            if (index >= 0) throw new InvalidOperationException($"Guest {guestId} is already moving.");
            double speed = pace != null ? pace.Clamp(speedMetersPerSecond) : speedMetersPerSecond;
            _movers.Insert(~index, new Mover { Id = guestId, Route = route, Distance = startDistanceMeters, Previous = startDistanceMeters, Speed = speed, Current = speed, Turns = turns ?? GuestTurns.None, Pace = pace });
        }

        public bool IsMoving(int guestId) => IndexOf(guestId) >= 0;

        public bool TryGetProgress(int guestId, out GuestProgress progress)
        {
            int index = IndexOf(guestId);
            if (index < 0)
            {
                progress = default;
                return false;
            }

            progress = Progress(_movers[index]);
            return true;
        }

        /// <summary>Every moving guest, in id order.</summary>
        public IEnumerable<GuestProgress> Moving
        {
            get
            {
                foreach (var m in _movers) yield return Progress(m);
            }
        }

        /// <summary>The route the <paramref name="index"/>-th moving guest is on, how far it still has to go there and how fast it goes; the short way for who looks at all of them.</summary>
        public GuestRoute OnItsWay(int index, out double metersLeft, out double metersPerSecond)
        {
            var m = _movers[index];
            metersLeft = m.Route.LengthMeters - m.Distance;
            metersPerSecond = m.Current;
            return m.Route;
        }

        /// <summary>Changes a moving guest's speed from the next tick on (held within its pace's limits, which then keep adjusting it).</summary>
        public void SetSpeed(int guestId, double speedMetersPerSecond)
        {
            ValidateSpeed(speedMetersPerSecond);
            int index = IndexOf(guestId);
            if (index < 0) throw new InvalidOperationException($"Guest {guestId} is not moving.");
            var m = _movers[index];
            m.Speed = m.Pace != null ? m.Pace.Clamp(speedMetersPerSecond) : speedMetersPerSecond;
            m.Current = m.Speed;
        }

        /// <summary>Takes a guest off its route without arriving; false if it was not moving.</summary>
        public bool Stop(int guestId)
        {
            int index = IndexOf(guestId);
            if (index < 0) return false;
            _movers.RemoveAt(index);
            return true;
        }

        /// <summary>Takes every guest on routes matching <paramref name="match"/> off them; returns their ids in order.</summary>
        public List<int> StopWhere(Func<GuestRoute, bool> match)
        {
            if (match == null) throw new ArgumentNullException(nameof(match));
            var stopped = new List<int>();
            for (int i = _movers.Count - 1; i >= 0; i--)
            {
                if (!match(_movers[i].Route)) continue;
                stopped.Add(_movers[i].Id);
                _movers.RemoveAt(i);
            }

            stopped.Reverse();
            return stopped;
        }

        /// <summary>Advances every moving guest by one tick; returns the guests that arrived in it, in id order.</summary>
        public List<GuestArrival> Tick()
        {
            var arrivals = new List<GuestArrival>();
            Tick(arrivals);
            return arrivals;
        }

        /// <summary>Advances one tick, adding arrivals to <paramref name="arrivals"/>.</summary>
        public void Tick(List<GuestArrival> arrivals)
        {
            if (arrivals == null) throw new ArgumentNullException(nameof(arrivals));
            double tickStart = ElapsedSeconds;
            TickCount++;
            bool spaced = Spacing != null && _movers.Count > 1;
            foreach (var m in _movers) Look(m);
            TickLaps.Lap(5);
            if (spaced) ComputeLimits();
            int write = 0;
            for (int read = 0; read < _movers.Count; read++)
            {
                var m = _movers[read];
                m.Previous = m.Distance;
                m.PreviousShift = m.Shift;
                double length = m.Route.LengthMeters;
                if (m.Pace != null)
                    m.Speed = m.Pace.Approach(m.Speed, m.Target, TickSeconds);
                double speed = m.Speed;
                m.GivingWay = false;
                if (spaced && _limits[read] < speed)
                {
                    speed = _limits[read];
                    m.GivingWay = true;
                    if (m.Pace != null) m.Speed = speed; // regains speed at its pace's acceleration
                }

                m.Current = speed;
                if (spaced || m.Shift != 0.0) StepAside(m, spaced ? _sides[read] : 0);
                // Centerline rate = ground speed / stretch (1 without turns), taken at the tick's midpoint.
                double rate = speed / m.Stretch;
                if (!ReferenceEquals(m.Turns, GuestTurns.None))
                    rate = speed / m.Turns.StretchOn(m.Route, Math.Min(length, m.Distance + 0.5 * rate * TickSeconds), ref m.Near);
                double next = m.Distance + rate * TickSeconds;
                if (next >= length)
                {
                    double arrival = tickStart + (length - m.Distance) / rate;
                    arrivals.Add(new GuestArrival(m.Id, m.Route, arrival, TickCount));
                    continue; // removed
                }

                m.Distance = next;
                _movers[write++] = m;
            }

            _movers.RemoveRange(write, _movers.Count - write);
            TickLaps.Lap(10);
        }

        /// <summary>Advances <paramref name="ticks"/> ticks (as from <c>SimulationClock.Advance</c>), adding arrivals in order.</summary>
        public void Tick(long ticks, List<GuestArrival> arrivals)
        {
            if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks), ticks, "Must not be negative.");
            for (long i = 0; i < ticks; i++) Tick(arrivals);
        }

        static GuestProgress Progress(Mover m) => new GuestProgress(m.Id, m.Route, m.Distance, m.Previous, m.Current, m.Turns, m.Pace, m.GivingWay, m.Shift, m.PreviousShift);

        /// <summary>Steps toward <paramref name="side"/> to pass, or back toward its own line when 0; never more than the free half-width.</summary>
        void StepAside(Mover m, int side)
        {
            var settings = Spacing != null ? Spacing.Settings : null;
            double step = (settings?.SideStepMetersPerSecond ?? 1.2) * TickSeconds;
            double back = (settings?.ReturnMetersPerSecond ?? 0.4) * TickSeconds;
            double free = GuestTurns.MaxOffsetMeters(m.Route.WidthMeters);
            if (side != 0) m.Shift = Math.Max(-free, Math.Min(free, m.Shift + side * step));
            else m.Shift = m.Shift > 0.0 ? Math.Max(0.0, m.Shift - back) : Math.Min(0.0, m.Shift + back);
        }

        /// <summary>The stretch of the guest's line where it stands and the speed it wants there: used by both spacing and the move, worked out once a tick.</summary>
        static void Look(Mover m)
        {
            m.Stretch = m.Turns.StretchOn(m.Route, m.Distance, ref m.Near);
            m.Target = m.Pace != null ? m.Pace.TargetSpeedOn(m.Route, m.Distance, m.Stretch, ref m.Near) : m.Speed;
        }

        /// <summary>Spacing limits for every mover from their positions and speeds at the start of this tick.</summary>
        void ComputeLimits()
        {
            int count = _movers.Count;
            if (_agents.Length < count)
            {
                int size = Math.Max(count, 2 * _agents.Length);
                _agents = new SpacingAgent[size];
                _limits = new double[size];
                _sides = new int[size];
            }

            for (int i = 0; i < count; i++)
            {
                var m = _movers[i];
                ref var a = ref _agents[i];
                a.Id = m.Id;
                m.Turns.Along(m.Route, m.Distance, m.Shift, ref m.Near, out a.East, out a.North);
                a.Speed = m.Current;
                a.DesiredSpeed = m.Target;
                a.DirectionEast = a.DirectionNorth = a.OffsetMeters = 0.0;
            }

            TickLaps.Lap(6);
            Spacing.Place(_agents, count);
            TickLaps.Lap(7);
            for (int i = 0; i < count; i++)
            {
                _limits[i] = double.PositiveInfinity;
                _sides[i] = 0;
                if (!Spacing.HasCompany(i)) continue; // nobody near: which way it skis does not matter
                var m = _movers[i];
                double heading = m.Turns.HeadingOn(m.Route, m.Distance, 1.0, ref m.Near) * Math.PI / 180.0;
                ref var a = ref _agents[i];
                a.DirectionEast = Math.Sin(heading);
                a.DirectionNorth = Math.Cos(heading);
                a.OffsetMeters = m.Turns.OffsetAt(m.Distance, m.Route.LengthMeters) + m.Shift;
            }

            TickLaps.Lap(8);
            Spacing.Hold(_agents, count, _limits, _sides);
            TickLaps.Lap(9);
        }

        static void ValidateSpeed(double speed)
        {
            if (!(speed > 0.0) || double.IsInfinity(speed))
                throw new ArgumentOutOfRangeException(nameof(speed), speed, "Speed must be positive and finite.");
        }

        int IndexOf(int guestId)
        {
            int lo = 0, hi = _movers.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int id = _movers[mid].Id;
                if (id == guestId) return mid;
                if (id < guestId) lo = mid + 1;
                else hi = mid - 1;
            }

            return ~lo;
        }
    }
}
