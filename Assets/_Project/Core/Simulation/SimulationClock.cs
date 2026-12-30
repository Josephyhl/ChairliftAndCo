using System;

namespace ChairliftCo.Core.Simulation
{
    /// <summary>
    /// Deterministic fixed-step simulation clock.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Time bookkeeping is done in whole simulated nanoseconds (<see cref="long"/>), not by
    /// repeatedly adding doubles. Each <see cref="Advance"/> call converts its real delta to
    /// simulated nanoseconds, rounds to the nearest whole nanosecond and carries the
    /// sub-nanosecond residue into the next call. Tick decisions are then pure integer
    /// arithmetic, so the tick count depends only on the total simulated time fed in, not on
    /// how it was split into frames. Splitting the same total differently can change the
    /// result only when that total lies within about one nanosecond of a tick boundary.
    /// </para>
    /// <para>
    /// <see cref="ElapsedSeconds"/> is derived from the integer tick count instead of being
    /// accumulated, so it never drifts. As a double it is exact to the nanosecond for roughly
    /// the first 104 simulated days (2^53 ns).
    /// </para>
    /// <para>
    /// Large frame delays are never discarded. All time fed in becomes ticks or stays pending.
    /// With <see cref="MaxTicksPerAdvance"/> set, ticks beyond the cap remain in the backlog and
    /// are released by later calls. While paused, real time does not advance the simulation.
    /// </para>
    /// </remarks>
    public sealed partial class SimulationClock
    {
        public const double DefaultTickDurationSeconds = 0.1;
        public const double DefaultSpeed = 1.0;

        /// <summary>Upper bound for <see cref="Speed"/>. Speed must also be greater than zero; use <see cref="Pause"/> to stop time.</summary>
        public const double MaxSpeed = 1000.0;

        /// <summary>Smallest accepted tick duration (1 ms).</summary>
        public const double MinTickDurationSeconds = 0.001;

        /// <summary>Largest accepted tick duration (1 h).</summary>
        public const double MaxTickDurationSeconds = 3600.0;

        /// <summary>Largest real delta accepted by a single <see cref="Advance"/> call (1 day).</summary>
        public const double MaxDeltaSeconds = 86400.0;

        public const long NanosecondsPerSecond = 1_000_000_000L;

        public const long Unlimited = long.MaxValue;

        readonly long _tickNanos;
        readonly double _initialSpeed;
        readonly bool _initiallyPaused;

        long _tickCount;
        long _pendingNanos;
        double _carryNanos;
        double _speed;
        bool _paused;
        long _maxTicksPerAdvance = Unlimited;

        public SimulationClock(
            double tickDurationSeconds = DefaultTickDurationSeconds,
            double initialSpeed = DefaultSpeed,
            bool startPaused = false)
        {
            if (double.IsNaN(tickDurationSeconds) || double.IsInfinity(tickDurationSeconds) ||
                tickDurationSeconds < MinTickDurationSeconds || tickDurationSeconds > MaxTickDurationSeconds)
            {
                throw new ArgumentOutOfRangeException(nameof(tickDurationSeconds), tickDurationSeconds,
                    $"Tick duration must be between {MinTickDurationSeconds} and {MaxTickDurationSeconds} seconds.");
            }

            ValidateSpeed(initialSpeed, nameof(initialSpeed));

            _tickNanos = (long)Math.Round(tickDurationSeconds * NanosecondsPerSecond);
            _initialSpeed = initialSpeed;
            _initiallyPaused = startPaused;
            Reset();
        }

        /// <summary>Fixed duration of one tick, quantized to whole nanoseconds.</summary>
        public double TickDurationSeconds => (double)_tickNanos / NanosecondsPerSecond;

        public long TickDurationNanoseconds => _tickNanos;

        /// <summary>Number of completed ticks since construction or the last <see cref="Reset"/>.</summary>
        public long TickCount => _tickCount;

        /// <summary>Simulated time covered by completed ticks, in nanoseconds.</summary>
        public long ElapsedNanoseconds => checked(_tickCount * _tickNanos);

        /// <summary>Simulated time covered by completed ticks. Advances in whole-tick steps.</summary>
        public double ElapsedSeconds => (double)ElapsedNanoseconds / NanosecondsPerSecond;

        /// <summary>Simulated time received but not yet consumed by a completed tick.</summary>
        public double PendingSeconds => (double)_pendingNanos / NanosecondsPerSecond;

        /// <summary>Whole ticks waiting to be released because of <see cref="MaxTicksPerAdvance"/>.</summary>
        public long BacklogTicks => _pendingNanos / _tickNanos;

        /// <summary>Fraction of the next tick already accumulated, in [0, 1). Useful for render interpolation.</summary>
        public double InterpolationAlpha => (double)(_pendingNanos % _tickNanos) / _tickNanos;

        public double Speed => _speed;

        public bool IsPaused => _paused;

        /// <summary>Most ticks one <see cref="Advance"/> call may complete. Extra ticks stay in the backlog.</summary>
        public long MaxTicksPerAdvance
        {
            get => _maxTicksPerAdvance;
            set
            {
                if (value < 1)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "Must be at least 1 (use Unlimited for no cap).");
                }

                _maxTicksPerAdvance = value;
            }
        }

        /// <summary>
        /// Advances the clock by real (unscaled) time multiplied by <see cref="Speed"/>.
        /// </summary>
        /// <returns>Number of ticks completed by this call.</returns>
        public long Advance(double realDeltaSeconds)
        {
            if (double.IsNaN(realDeltaSeconds) || double.IsInfinity(realDeltaSeconds) ||
                realDeltaSeconds < 0.0 || realDeltaSeconds > MaxDeltaSeconds)
            {
                throw new ArgumentOutOfRangeException(nameof(realDeltaSeconds), realDeltaSeconds,
                    $"Elapsed time must be a finite value between 0 and {MaxDeltaSeconds} seconds.");
            }

            if (_paused)
            {
                return 0;
            }

            double simulatedNanos = realDeltaSeconds * _speed * NanosecondsPerSecond + _carryNanos;
            double wholeNanos = Math.Round(simulatedNanos, MidpointRounding.ToEven);
            _carryNanos = simulatedNanos - wholeNanos;
            _pendingNanos = checked(_pendingNanos + (long)wholeNanos);

            return ReleaseTicks();
        }

        public void Pause() => _paused = true;

        public void Resume() => _paused = false;

        public void SetSpeed(double speed)
        {
            ValidateSpeed(speed, nameof(speed));
            _speed = speed;
        }

        /// <summary>Starts counting from zero again (a new operating day, Step 8.3), keeping the speed and whether it is paused.</summary>
        public void Restart()
        {
            _tickCount = 0;
            _pendingNanos = 0;
            _carryNanos = 0.0;
        }

        /// <summary>Restores the state right after construction: no ticks, no pending time, initial speed and pause state.</summary>
        public void Reset()
        {
            _tickCount = 0;
            _pendingNanos = 0;
            _carryNanos = 0.0;
            _speed = _initialSpeed;
            _paused = _initiallyPaused;
        }

        long ReleaseTicks()
        {
            long ready = _pendingNanos / _tickNanos;
            long released = ready < _maxTicksPerAdvance ? ready : _maxTicksPerAdvance;
            if (released == 0)
            {
                return 0;
            }

            _pendingNanos -= released * _tickNanos;
            _tickCount = checked(_tickCount + released);
            return released;
        }

        static void ValidateSpeed(double speed, string paramName)
        {
            if (double.IsNaN(speed) || double.IsInfinity(speed) || speed <= 0.0 || speed > MaxSpeed)
            {
                throw new ArgumentOutOfRangeException(paramName, speed,
                    $"Speed must be greater than 0 and at most {MaxSpeed}. Use Pause() to stop time.");
            }
        }
    }
}
