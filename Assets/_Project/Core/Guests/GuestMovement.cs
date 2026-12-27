using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Guests
{
    /// <summary>Where a moving guest is: its route, distance now and at the start of the last tick, and speed.</summary>
    public readonly struct GuestProgress
    {
        public GuestProgress(int guestId, GuestRoute route, double distanceMeters, double previousDistanceMeters, double speedMetersPerSecond, GuestTurns turns = null)
        {
            Turns = turns ?? GuestTurns.None;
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
    /// distance is kept for drawing between ticks. Speeds are set per guest (fixed until Step 5.5).
    /// </summary>
    public sealed class GuestMovement
    {
        sealed class Mover
        {
            public int Id;
            public GuestRoute Route;
            public double Distance;
            public double Previous;
            public double Speed;
            public GuestTurns Turns;
        }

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

        /// <summary>Puts a guest on a route at <paramref name="startDistanceMeters"/>; a guest follows one route at a time.</summary>
        public void Begin(int guestId, GuestRoute route, double speedMetersPerSecond, double startDistanceMeters = 0.0, GuestTurns turns = null)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            ValidateSpeed(speedMetersPerSecond);
            if (double.IsNaN(startDistanceMeters) || startDistanceMeters < 0.0 || startDistanceMeters > route.LengthMeters)
                throw new ArgumentOutOfRangeException(nameof(startDistanceMeters), startDistanceMeters, "Must be on the route.");
            int index = IndexOf(guestId);
            if (index >= 0) throw new InvalidOperationException($"Guest {guestId} is already moving.");
            _movers.Insert(~index, new Mover { Id = guestId, Route = route, Distance = startDistanceMeters, Previous = startDistanceMeters, Speed = speedMetersPerSecond, Turns = turns ?? GuestTurns.None });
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

        /// <summary>Changes a moving guest's speed from the next tick on.</summary>
        public void SetSpeed(int guestId, double speedMetersPerSecond)
        {
            ValidateSpeed(speedMetersPerSecond);
            int index = IndexOf(guestId);
            if (index < 0) throw new InvalidOperationException($"Guest {guestId} is not moving.");
            _movers[index].Speed = speedMetersPerSecond;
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
            int write = 0;
            for (int read = 0; read < _movers.Count; read++)
            {
                var m = _movers[read];
                m.Previous = m.Distance;
                double length = m.Route.LengthMeters;
                // Centerline rate = ground speed / stretch (1 without turns), taken at the tick's midpoint.
                double rate = m.Speed / m.Turns.StretchOn(m.Route, m.Distance);
                if (!ReferenceEquals(m.Turns, GuestTurns.None))
                    rate = m.Speed / m.Turns.StretchOn(m.Route, Math.Min(length, m.Distance + 0.5 * rate * TickSeconds));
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
        }

        /// <summary>Advances <paramref name="ticks"/> ticks (as from <c>SimulationClock.Advance</c>), adding arrivals in order.</summary>
        public void Tick(long ticks, List<GuestArrival> arrivals)
        {
            if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks), ticks, "Must not be negative.");
            for (long i = 0; i < ticks; i++) Tick(arrivals);
        }

        static GuestProgress Progress(Mover m) => new GuestProgress(m.Id, m.Route, m.Distance, m.Previous, m.Speed, m.Turns);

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
