using System;
using System.Collections.Generic;
using static ChairliftCo.Core.Languages.Speech;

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

        /// <summary>Open, but in too much wind (Step 9.8): nobody boards, the riders aboard are brought up, and it goes on by itself.</summary>
        WindHold,
    }

    /// <summary>A guest boarding or unloading a chair: who, when, which chair and which seat (Steps 5.8–5.9).</summary>
    public readonly struct LiftRider
    {
        public LiftRider(int guestId, double seconds, int chairIndex, int seat)
        {
            GuestId = guestId;
            Seconds = seconds;
            ChairIndex = chairIndex;
            Seat = seat;
        }

        public int GuestId { get; }

        /// <summary>Exact simulation time the chair passed the load or unload point.</summary>
        public double Seconds { get; }

        public int ChairIndex { get; }
        public int Seat { get; }
    }

    /// <summary>Hears every guest boarding and unloading a lift that carries guests (Steps 5.8–5.9).</summary>
    public interface ILiftRiders
    {
        void Boarded(LiftOperation lift, LiftRider rider);
        void Unloaded(LiftOperation lift, LiftRider rider);
    }

    /// <summary>
    /// Operation of one built lift (Step 4.10): its state, how far the rope has run, who rides which chair,
    /// and boardings and unloadings at the stations. Chairs board at the lower load point and unload at the
    /// upper unload point as they pass them (exact passes along the rope, so the result does not depend on
    /// how time is sliced). With <see cref="Riders"/> set, guests board from the front of <see cref="Queue"/>
    /// (Steps 5.7–5.8), one guest per seat, and the listener hears each boarding and unloading. Without it
    /// riders are simulated: each chair passing the load point while open takes a fixed share of its seats
    /// (<see cref="SimulatedOccupancy"/>), spread evenly over the dispatches — a labelled development
    /// fixture. Closing stops boarding and drains the line; removal is refused while anyone is aboard.
    /// </summary>
    public sealed partial class LiftOperation
    {
        /// <summary>Seat value for a simulated rider (no guest id).</summary>
        public const int SimulatedRider = -1;

        readonly int[] _riders;
        readonly int[] _seats; // chair × seats: 0 empty, SimulatedRider, or a guest id
        readonly List<int> _boarding = new List<int>();
        readonly List<ChairPass> _unloads = new List<ChairPass>();
        readonly List<ChairPass> _loads = new List<ChairPass>();
        LiftState _state = LiftState.Open, _resumeTo = LiftState.Open;
        readonly LiftWindWatch _wind = new LiftWindWatch();
        LiftWindSettings _windSettings;
        LiftWindLimits _windLimits;
        double _reducedSpeed = 1.0;
        double _occupancy;

        public LiftOperation(LiftCapacity capacity, double startSeconds = 0.0, double simulatedOccupancy = 0.75)
        {
            Capacity = capacity ?? throw new ArgumentNullException(nameof(capacity));
            _riders = new int[capacity.Chairs.Count];
            _seats = new int[capacity.Chairs.Count * capacity.Chairs.Preset.Seats];
            Seconds = startSeconds;
            TravelMeters = capacity.Chairs.LineSpeedMetersPerSecond * startSeconds;
            SimulatedOccupancy = simulatedOccupancy;
        }

        public LiftCapacity Capacity { get; }
        public LiftChairSet Chairs => Capacity.Chairs;

        public LiftState State
        {
            get => _state == LiftState.Open && Wind == LiftWindState.Hold ? LiftState.WindHold : _state;
            private set => _state = value;
        }

        /// <summary>Open as far as the owner is concerned: running, or only waiting for the wind to calm down (Step 9.8).</summary>
        public bool IsOpen => _state == LiftState.Open;

        /// <summary>The rope moves; on wind hold only until the last rider is up.</summary>
        public bool RopeRunning => _state == LiftState.Closing || _state == LiftState.Open && (Wind != LiftWindState.Hold || RidersAboard > 0);

        /// <summary>Whether the owner keeps it open: open now, or stopped and open again on <see cref="Resume"/>.</summary>
        public bool KeptOpen => IsOpen || _state == LiftState.Stopped && _resumeTo == LiftState.Open;

        /// <summary>What the wind lets it do now (Step 9.8).</summary>
        public LiftWindState Wind => _wind.State;

        /// <summary>Rope speed against the usual: 1, or less in the wind.</summary>
        public double SpeedFactor => Wind == LiftWindState.Normal ? 1.0 : _reducedSpeed;

        /// <summary>Seconds between two chairs at the speed the rope has now. A slower rope brings them later, so it carries as many fewer riders an hour.</summary>
        public double IntervalSeconds => Capacity.DispatchIntervalSeconds / SpeedFactor;

        /// <summary>The ride at the speed the rope has now.</summary>
        public double RideSeconds => Capacity.RideSeconds / SpeedFactor;

        /// <summary>Riders an hour it can take now: none on wind hold.</summary>
        public double RidersPerHourNow => Wind == LiftWindState.Hold ? 0.0 : Capacity.IdealRidersPerHour * SpeedFactor;

        /// <summary>How long it stood on wind hold today, and how long it ran slower, while it would have been open (Step 9.8).</summary>
        public double HeldSeconds { get; private set; }

        public double SlowSeconds { get; private set; }

        /// <summary>
        /// Follows the wind (Step 9.8): called with the gusts of the moment before the lift runs on. Worse counts at once, better after the
        /// recovery.
        /// </summary>
        /// <param name="countSeconds">How much of the day this stands for, for <see cref="HeldSeconds"/> and <see cref="SlowSeconds"/>; 0 outside opening hours.</param>
        public void FeelWind(LiftWindSettings settings, double gustKmh, double seconds, double countSeconds)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (!ReferenceEquals(settings, _windSettings))
            {
                _windSettings = settings;
                _windLimits = settings.Of(Chairs.Preset);
            }

            _reducedSpeed = settings.ReducedSpeed;
            _wind.Next(_windLimits.At(gustKmh), seconds, 60.0 * settings.RecoveryMinutes);
            if (!KeptOpen || Wind == LiftWindState.Normal) return;
            if (Wind == LiftWindState.Hold) HeldSeconds += countSeconds;
            else SlowSeconds += countSeconds;
        }

        /// <summary>Calm again: between two days nothing is held.</summary>
        public void ClearWind() => _wind.Clear();

        /// <summary>Simulation time the operation has been advanced to.</summary>
        public double Seconds { get; private set; }

        /// <summary>How long the rope has run today (Step 8.3; its electricity, 8.8).</summary>
        public double RunningSeconds { get; private set; }

        /// <summary>How far the rope has run since time zero (chairs stand where this puts them).</summary>
        public double TravelMeters { get; private set; }

        /// <summary>Development fixture: share of seats simulated riders fill (0–1), until guests board (M6).</summary>
        public double SimulatedOccupancy
        {
            get => _occupancy;
            set => _occupancy = Math.Max(0.0, Math.Min(1.0, value));
        }

        /// <summary>The boarding queue at the lower station (Step 5.7); guests board from it while <see cref="Riders"/> is set.</summary>
        public LiftQueue Queue { get; } = new LiftQueue();

        /// <summary>
        /// Who hears boardings and unloadings. Set: guests from <see cref="Queue"/> board instead of simulated
        /// riders. Keep it set while guests are aboard, or their unloading goes unheard.
        /// </summary>
        public ILiftRiders Riders { get; set; }

        /// <summary>Seats on each chair.</summary>
        public int SeatsPerChair => Chairs.Preset.Seats;

        /// <summary>Who sits on a seat: 0 empty, <see cref="SimulatedRider"/>, or a guest id.</summary>
        public int GuestOnSeat(int chairIndex, int seat)
        {
            if (seat < 0 || seat >= SeatsPerChair) throw new ArgumentOutOfRangeException(nameof(seat), seat, "No such seat.");
            return _seats[chairIndex * SeatsPerChair + seat];
        }

        /// <summary>The chair and seat guest <paramref name="guestId"/> rides, or false when not aboard.</summary>
        public bool TryFindRider(int guestId, out int chairIndex, out int seat)
        {
            int k = guestId > 0 ? Array.IndexOf(_seats, guestId) : -1;
            chairIndex = k >= 0 ? k / SeatsPerChair : -1;
            seat = k >= 0 ? k % SeatsPerChair : -1;
            return k >= 0;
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
            ? RidersAboard == 1 ? T("{0} rider aboard — close it and let it drain", RidersAboard) : T("{0} riders aboard — close it and let it drain", RidersAboard)
            : null;

        public bool CanRemove => RemoveBlocker == null;

        /// <summary>"open", "closing — draining 12 riders", "closed", "stopped (rope held, 12 aboard)".</summary>
        public string Describe()
        {
            switch (State)
            {
                case LiftState.Open: return T("open|a lift");
                case LiftState.Closing: return RidersAboard == 1 ? T("closing — draining {0} rider", RidersAboard) : T("closing — draining {0} riders", RidersAboard);
                case LiftState.Closed: return T("closed|a lift");
                case LiftState.WindHold: return RidersAboard == 0 ? T("on wind hold") : RidersAboard == 1 ? T("on wind hold — bringing up {0} rider", RidersAboard) : T("on wind hold — bringing up {0} riders", RidersAboard);
                default: return T("stopped (rope held, {0} aboard)", RidersAboard);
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

            if (!IsOpen) return false;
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

            if (IsOpen) return false;
            State = LiftState.Open;
            return true;
        }

        /// <summary>Holds the rope where it is: nobody boards or unloads until <see cref="Resume"/>.</summary>
        public bool Stop()
        {
            if (!RopeRunning) return false;
            _resumeTo = _state;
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
        /// Takes everyone off the chairs without unloading them at the top (Step 8.3: staff clear a lift left stopped at night);
        /// the guests' ids go to <paramref name="into"/>. A closing lift is then closed.
        /// </summary>
        public void ClearRiders(List<int> into = null)
        {
            for (int k = 0; k < _seats.Length; k++)
            {
                if (_seats[k] > 0) into?.Add(_seats[k]);
                _seats[k] = 0;
            }

            Array.Clear(_riders, 0, _riders.Length);
            RidersAboard = 0;
            if (State == LiftState.Closing) State = LiftState.Closed;
            else if (State == LiftState.Stopped && _resumeTo == LiftState.Closing) _resumeTo = LiftState.Closed;
        }

        /// <summary>
        /// A new operating day (Step 8.3): time starts at 0 again and the day's figures with it; the chairs stand where they
        /// stopped and the lift keeps the state the owner left it in. Refused while anyone is aboard.
        /// </summary>
        public void StartDay()
        {
            if (RidersAboard > 0) throw new InvalidOperationException(RidersAboard + " riders are still aboard.");
            Seconds = 0.0;
            RunningSeconds = 0.0;
            TotalBoarded = TotalUnloaded = 0;
            Boardings.Clear();
            Queue.StartDay();
            ClearWind();
            HeldSeconds = SlowSeconds = 0.0;
        }

        /// <summary>How far the rope runs in so many seconds as things are now: for drawing it between two ticks.</summary>
        public double MetersIn(double seconds) => RopeRunning && seconds > 0.0 ? Chairs.LineSpeedMetersPerSecond * SpeedFactor * seconds : 0.0;

        /// <summary>
        /// Runs the lift up to simulation time <paramref name="seconds"/> (earlier times are ignored): the rope
        /// moves at line speed while open or closing; chairs passing the unload point empty, chairs passing the
        /// load point board while open. A closing lift stops exactly when its last rider unloads, and so does one on wind hold.
        /// </summary>
        public void AdvanceTo(double seconds)
        {
            if (!(seconds > Seconds)) return;
            if (!RopeRunning)
            {
                Seconds = seconds;
                return;
            }

            double speed = Chairs.LineSpeedMetersPerSecond * SpeedFactor;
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
                    double at = startSeconds + (pass.TravelMeters - from) / speed;
                    int first = pass.ChairIndex * SeatsPerChair;
                    for (int s = 0; s < SeatsPerChair; s++)
                    {
                        int guest = _seats[first + s];
                        _seats[first + s] = 0;
                        if (guest > 0) Riders?.Unloaded(this, new LiftRider(guest, at, pass.ChairIndex, s));
                    }

                    if (!RopeRunning || State == LiftState.Closing && RidersAboard == 0)
                    {
                        // Drained: the rope stops right here.
                        TravelMeters = pass.TravelMeters;
                        RunningSeconds += at - startSeconds;
                        if (State == LiftState.Closing) State = LiftState.Closed;
                        Seconds = seconds;
                        return;
                    }
                }
                else
                {
                    var pass = _loads[l++];
                    if (State != LiftState.Open) continue;
                    double at = startSeconds + (pass.TravelMeters - from) / speed;
                    int first = pass.ChairIndex * SeatsPerChair;
                    int free = SeatsPerChair - _riders[pass.ChairIndex];
                    int r;
                    if (Riders != null)
                    {
                        _boarding.Clear();
                        r = Queue.TakeFront(free, at, _boarding);
                    }
                    else r = Math.Min(free, SimulatedRiders(pass.Number));

                    if (r <= 0) continue;
                    _riders[pass.ChairIndex] += r;
                    RidersAboard += r;
                    TotalBoarded += r;
                    Boardings.Record(at, r);
                    int next = 0;
                    for (int s = 0; s < SeatsPerChair && next < r; s++)
                    {
                        if (_seats[first + s] != 0) continue; // one rider per seat
                        int guest = Riders != null ? _boarding[next] : SimulatedRider;
                        _seats[first + s] = guest;
                        next++;
                        if (guest > 0) Riders.Boarded(this, new LiftRider(guest, at, pass.ChairIndex, s));
                    }
                }
            }

            TravelMeters = to;
            RunningSeconds += seconds - startSeconds;
            Seconds = seconds;
        }
    }
}
