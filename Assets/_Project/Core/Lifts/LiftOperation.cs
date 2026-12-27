using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>How a built lift is running (Step 4.10).</summary>
    public enum LiftState
    {
        /// <summary>The rope runs and riders board at the load point.</summary>
        Open,

        /// <summary>No more boarding; the rope runs until every rider has unloaded, then the lift closes.</summary>
        Closing,

        /// <summary>Empty and stopped.</summary>
        Closed,

        /// <summary>The rope is held where it is, riders stay aboard; resuming returns to the state before.</summary>
        Stopped,
    }

    /// <summary>
    /// Operation of one built lift (Step 4.10): its state, how far the rope has run, who rides which chair,
    /// and boardings and unloadings at the stations. Chairs board at the lower load point and unload at the
    /// upper unload point as they pass them (exact passes along the rope, so the result does not depend on
    /// how time is sliced). Until guests exist (M5–M6) riders are simulated: each chair passing the load
    /// point while open takes a fixed share of its seats (<see cref="SimulatedOccupancy"/>), spread evenly
    /// over the dispatches — a labelled development fixture. Closing stops boarding and drains the line;
    /// removal is refused while anyone is aboard.
    /// </summary>
    public sealed class LiftOperation
    {
        readonly int[] _riders;
        readonly List<ChairPass> _unloads = new List<ChairPass>();
        readonly List<ChairPass> _loads = new List<ChairPass>();
        LiftState _resumeTo = LiftState.Open;
        double _occupancy;

        public LiftOperation(LiftCapacity capacity, double startSeconds = 0.0, double simulatedOccupancy = 0.75)
        {
            Capacity = capacity ?? throw new ArgumentNullException(nameof(capacity));
            _riders = new int[capacity.Chairs.Count];
            Seconds = startSeconds;
            TravelMeters = capacity.Chairs.LineSpeedMetersPerSecond * startSeconds;
            SimulatedOccupancy = simulatedOccupancy;
        }

        public LiftCapacity Capacity { get; }
        public LiftChairSet Chairs => Capacity.Chairs;
        public LiftState State { get; private set; } = LiftState.Open;
        public bool RopeRunning => State == LiftState.Open || State == LiftState.Closing;

        /// <summary>Simulation time the operation has been advanced to.</summary>
        public double Seconds { get; private set; }

        /// <summary>How far the rope has run since time zero (chairs stand where this puts them).</summary>
        public double TravelMeters { get; private set; }

        /// <summary>Development fixture: share of seats simulated riders fill (0–1), until guests board (M6).</summary>
        public double SimulatedOccupancy
        {
            get => _occupancy;
            set => _occupancy = Math.Max(0.0, Math.Min(1.0, value));
        }

        /// <summary>Riders on each chair, by chair index.</summary>
        public IReadOnlyList<int> RidersOnChair => _riders;
        public int RidersAboard { get; private set; }
        public int TotalBoarded { get; private set; }
        public int TotalUnloaded { get; private set; }

        /// <summary>Boarding events (time, riders): actual throughput.</summary>
        public ThroughputMeter Boardings { get; } = new ThroughputMeter();

        /// <summary>Why the lift cannot be removed now, or null.</summary>
        public string RemoveBlocker => RidersAboard > 0
            ? RidersAboard + (RidersAboard == 1 ? " rider" : " riders") + " aboard — close it and let it drain"
            : null;

        public bool CanRemove => RemoveBlocker == null;

        /// <summary>"open", "closing — draining 12 riders", "closed", "stopped (rope held, 12 aboard)".</summary>
        public string Describe()
        {
            switch (State)
            {
                case LiftState.Open: return "open";
                case LiftState.Closing: return "closing — draining " + RidersAboard + (RidersAboard == 1 ? " rider" : " riders");
                case LiftState.Closed: return "closed";
                default: return "stopped (rope held, " + RidersAboard + " aboard)";
            }
        }

        /// <summary>Stops boarding; the line drains and the lift closes once empty (at once if already empty).</summary>
        public bool Close()
        {
            if (State == LiftState.Stopped)
            {
                if (_resumeTo != LiftState.Open) return false;
                _resumeTo = LiftState.Closing;
                return true;
            }

            if (State != LiftState.Open) return false;
            State = RidersAboard > 0 ? LiftState.Closing : LiftState.Closed;
            return true;
        }

        /// <summary>Opens a closing or closed lift (boarding again); while stopped, it opens on resume.</summary>
        public bool Open()
        {
            if (State == LiftState.Stopped)
            {
                if (_resumeTo == LiftState.Open) return false;
                _resumeTo = LiftState.Open;
                return true;
            }

            if (State == LiftState.Open) return false;
            State = LiftState.Open;
            return true;
        }

        /// <summary>Holds the rope where it is: nobody boards or unloads until <see cref="Resume"/>.</summary>
        public bool Stop()
        {
            if (!RopeRunning) return false;
            _resumeTo = State;
            State = LiftState.Stopped;
            return true;
        }

        /// <summary>Restarts a stopped rope in the state it had (open, or closing).</summary>
        public bool Resume()
        {
            if (State != LiftState.Stopped) return false;
            State = _resumeTo == LiftState.Closing && RidersAboard == 0 ? LiftState.Closed : _resumeTo;
            return true;
        }

        /// <summary>Simulated riders for the n-th chair passing the load point (evenly spread share of its seats).</summary>
        public int SimulatedRiders(long passNumber)
        {
            double perChair = Chairs.Preset.Seats * _occupancy;
            return (int)(Math.Floor((passNumber + 1) * perChair + 1e-9) - Math.Floor(passNumber * perChair + 1e-9));
        }

        /// <summary>
        /// Runs the lift up to simulation time <paramref name="seconds"/> (earlier times are ignored): the rope
        /// moves at line speed while open or closing; chairs passing the unload point empty, chairs passing the
        /// load point board while open. A closing lift stops exactly when its last rider unloads.
        /// </summary>
        public void AdvanceTo(double seconds)
        {
            if (!(seconds > Seconds)) return;
            if (!RopeRunning)
            {
                Seconds = seconds;
                return;
            }

            double speed = Chairs.LineSpeedMetersPerSecond;
            double from = TravelMeters, to = TravelMeters + speed * (seconds - Seconds);
            double startSeconds = Seconds;
            Chairs.PassesBetween(Capacity.UnloadDistanceMeters, from, to, _unloads);
            Chairs.PassesBetween(Capacity.LoadDistanceMeters, from, to, _loads);
            int u = 0, l = 0;
            while (u < _unloads.Count || l < _loads.Count)
            {
                bool unloadNext = l >= _loads.Count || u < _unloads.Count && _unloads[u].TravelMeters <= _loads[l].TravelMeters;
                if (unloadNext)
                {
                    var pass = _unloads[u++];
                    int r = _riders[pass.ChairIndex];
                    if (r == 0) continue;
                    _riders[pass.ChairIndex] = 0;
                    RidersAboard -= r;
                    TotalUnloaded += r;
                    if (State == LiftState.Closing && RidersAboard == 0)
                    {
                        // Drained: the rope stops right here.
                        TravelMeters = pass.TravelMeters;
                        State = LiftState.Closed;
                        Seconds = seconds;
                        return;
                    }
                }
                else
                {
                    var pass = _loads[l++];
                    if (State != LiftState.Open) continue;
                    int r = SimulatedRiders(pass.Number);
                    if (r <= 0) continue;
                    _riders[pass.ChairIndex] += r;
                    RidersAboard += r;
                    TotalBoarded += r;
                    Boardings.Record(startSeconds + (pass.TravelMeters - from) / speed, r);
                }
            }

            TravelMeters = to;
            Seconds = seconds;
        }
    }
}
