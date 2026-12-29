using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>One chair passing the load point: the n-th dispatch since time zero, which chair, and when.</summary>
    public readonly struct ChairDispatch
    {
        public ChairDispatch(long number, int chairIndex, double timeSeconds)
        {
            Number = number;
            ChairIndex = chairIndex;
            TimeSeconds = timeSeconds;
        }

        public long Number { get; }
        public int ChairIndex { get; }
        public double TimeSeconds { get; }
    }

    /// <summary>
    /// Dispatch and capacity of a lift (Step 4.8), derived from its circulating chairs: a chair passes the
    /// load point every dispatch interval, so the ideal throughput is seats × 3,600 / interval whatever the
    /// line's length or speed. Speed only shortens the ride (load to unload along the up strand) and with
    /// it the number of riders aboard at once. Actual throughput is measured from boarding events
    /// (<see cref="ThroughputMeter"/>), so it drops when chairs leave the load point part-empty.
    /// </summary>
    public sealed class LiftCapacity
    {
        LiftCapacity(LiftChairSet chairs, double loadDistance, double unloadDistance)
        {
            Chairs = chairs;
            LoadDistanceMeters = loadDistance;
            UnloadDistanceMeters = unloadDistance;
        }

        public LiftChairSet Chairs { get; }

        /// <summary>Where riders board and leave, as distances along the loop (both on the up strand).</summary>
        public double LoadDistanceMeters { get; }
        public double UnloadDistanceMeters { get; }

        public double DispatchIntervalSeconds => Chairs.HeadwaySeconds;
        public double DispatchesPerHour => 3600.0 / DispatchIntervalSeconds;
        public double IdealRidersPerHour => Chairs.Preset.Seats * DispatchesPerHour;

        public double RideMeters => UnloadDistanceMeters - LoadDistanceMeters;
        public double RideSeconds => RideMeters / Chairs.LineSpeedMetersPerSecond;

        /// <summary>Chairs between load and unload at any moment (on average).</summary>
        public double ChairsRidingUp => RideSeconds / DispatchIntervalSeconds;

        /// <summary>Riders aboard at once when every seat is filled.</summary>
        public double RidersAboardWhenFull => ChairsRidingUp * Chairs.Preset.Seats;

        /// <summary>Load at the lower station's load anchor and unload at the upper's unload anchor, both projected onto the up strand.</summary>
        public static LiftCapacity For(LiftChairSet chairs, LiftStation? lower, LiftStation? upper)
        {
            if (chairs == null) throw new ArgumentNullException(nameof(chairs));
            var loop = chairs.Loop;
            double load = 0.0, unload = loop.UpStrandMeters;
            var l = lower?.Find(StationAnchorKind.Load);
            if (l.HasValue)
            {
                double d = loop.NearestDistance(l.Value.Point, CablePart.UpStrand);
                if (d >= 0) load = d;
            }

            var u = upper?.Find(StationAnchorKind.Unload);
            if (u.HasValue)
            {
                double d = loop.NearestDistance(u.Value.Point, CablePart.UpStrand);
                if (d >= 0) unload = d;
            }

            if (unload <= load) { load = 0.0; unload = loop.UpStrandMeters; }
            return new LiftCapacity(chairs, load, unload);
        }

        /// <summary>
        /// Chairs passing the load point after <paramref name="fromSeconds"/> and up to and including
        /// <paramref name="toSeconds"/>, in time order (fills <paramref name="into"/>). Consecutive simulation
        /// ticks therefore see every dispatch exactly once.
        /// </summary>
        public void DispatchesBetween(double fromSeconds, double toSeconds, List<ChairDispatch> into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            if (!(toSeconds > fromSeconds)) return;
            double interval = DispatchIntervalSeconds;
            // Chair k reaches the load point when k × spacing + speed × t = load (mod loop), so dispatch j
            // happens at first + j × interval and carries chair (-j) mod count.
            double first = LoadDistanceMeters / Chairs.LineSpeedMetersPerSecond;
            long j = (long)Math.Floor((fromSeconds - first) / interval) + 1;
            while (first + (j - 1) * interval > fromSeconds) j--;
            int n = Chairs.Count;
            for (; ; j++)
            {
                double t = first + j * interval;
                if (t <= fromSeconds) continue;
                if (t > toSeconds) break;
                int chair = (int)(((-j) % n + n) % n);
                into.Add(new ChairDispatch(j, chair, t));
            }
        }
    }

    /// <summary>
    /// Actual throughput from boarding events (Step 4.8): riders who boarded in a time window, scaled to an
    /// hour. Events are recorded in time order.
    /// </summary>
    public sealed partial class ThroughputMeter
    {
        readonly List<(double time, int riders)> _boardings = new List<(double, int)>();

        public int TotalRiders { get; private set; }
        public int Boardings => _boardings.Count;

        public void Record(double timeSeconds, int riders)
        {
            if (riders < 0) throw new ArgumentOutOfRangeException(nameof(riders));
            if (_boardings.Count > 0 && timeSeconds < _boardings[_boardings.Count - 1].time) throw new ArgumentException("Boardings must be recorded in time order.", nameof(timeSeconds));
            _boardings.Add((timeSeconds, riders));
            TotalRiders += riders;
        }

        /// <summary>Forgets every boarding (a new operating day starts at zero, Step 8.3).</summary>
        public void Clear()
        {
            _boardings.Clear();
            TotalRiders = 0;
        }

        /// <summary>Riders who boarded after <paramref name="fromSeconds"/> and up to <paramref name="toSeconds"/>.</summary>
        public int RidersBetween(double fromSeconds, double toSeconds)
        {
            int sum = 0;
            foreach (var b in _boardings)
                if (b.time > fromSeconds && b.time <= toSeconds) sum += b.riders;
            return sum;
        }

        /// <summary>Riders per hour over the window ending at <paramref name="endSeconds"/>.</summary>
        public double RidersPerHour(double endSeconds, double windowSeconds = 3600.0)
        {
            if (!(windowSeconds > 0)) throw new ArgumentOutOfRangeException(nameof(windowSeconds));
            return RidersBetween(endSeconds - windowSeconds, endSeconds) * 3600.0 / windowSeconds;
        }
    }
}
