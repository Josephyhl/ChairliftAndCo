using ChairliftCo.Core.Simulation;
using UnityEngine;

namespace ChairliftCo.Runtime.Simulation
{
    /// <summary>
    /// Drives a <see cref="SimulationClock"/> from Unity's unscaled frame time.
    /// Simulation speed is the clock's own setting and ignores <see cref="Time.timeScale"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Simulation Clock Driver")]
    public sealed class SimulationClockDriver : MonoBehaviour
    {
        [Tooltip("Fixed simulated seconds per tick. Applied when the clock is created (entering Play Mode).")]
        [SerializeField] double tickDurationSeconds = SimulationClock.DefaultTickDurationSeconds;

        [Tooltip("Simulated seconds per real second. Changes apply immediately in Play Mode.")]
        [SerializeField] double speed = SimulationClock.DefaultSpeed;

        [Tooltip("Start with the simulation paused.")]
        [SerializeField] bool startPaused;

        [Tooltip("Most ticks completed per frame. 0 = unlimited. Extra ticks are kept as backlog, never discarded.")]
        [SerializeField] int maxTicksPerFrame;

        SimulationClock _clock;

        /// <summary>The driven clock. Created on first access using the configured values.</summary>
        public SimulationClock Clock => EnsureClock();

        public double SimulationTimeSeconds => Clock.ElapsedSeconds;
        public long TickCount => Clock.TickCount;
        public double Speed => Clock.Speed;
        public bool IsPaused => Clock.IsPaused;
        public long BacklogTicks => Clock.BacklogTicks;

        /// <summary>Ticks completed during the most recent <see cref="Step"/>.</summary>
        public long LastStepTicks { get; private set; }

        public void Pause() => Clock.Pause();

        public void Resume() => Clock.Resume();

        public void SetSpeed(double value)
        {
            Clock.SetSpeed(value);
            speed = value;
        }

        /// <summary>A new operating day (Step 8.3): the clock counts from zero again at the same speed, and no ticks are owed.</summary>
        public void StartDay()
        {
            Clock.Restart();
            LastStepTicks = 0;
        }

        /// <summary>Advances the clock by an unscaled real-time delta. Called every frame by <see cref="Update"/>.</summary>
        public long Step(double unscaledDeltaSeconds)
        {
            LastStepTicks = Clock.Advance(unscaledDeltaSeconds);
            return LastStepTicks;
        }

        void Awake() => EnsureClock();

        /// <summary>
        /// Seconds of a frame that count. When the computer cannot keep up (a great crowd at the fastest speed), time runs slower than asked for; otherwise
        /// each frame would have more to catch up on than the last, until the picture stands still.
        /// </summary>
        const float LongestFrame = 1f / 15f;

        /// <summary>How long a frame takes while the clock runs <see cref="FlatOut"/>: most of it is the simulation's, and the picture still moves.</summary>
        const float FlatOutFrame = 0.1f;

        /// <summary>
        /// Real seconds of a frame that ticks may take: with a great crowd at the fastest speed <see cref="LongestFrame"/> alone would let in 280 ticks,
        /// up to half a second of work, and the picture would move two or three times a second. Time runs slower instead.
        /// </summary>
        const double TicksShare = 1.0 / 30.0;

        /// <summary>Time is never held back below this speed (the one before the fastest), however long its ticks take: nobody who asks for more gets less.</summary>
        const double NeverSlowerThan = 30.0;

        double _stride, _strideBegan, _tickCost;

        /// <summary>
        /// Whoever works out the ticks of a frame says how long that took, in real seconds. It decides how many the next frames get, never what happens in
        /// one. Another program in the way only ever makes ticks longer: what is quicker than expected is believed soon, what is slower little by little.
        /// </summary>
        public void TicksTook(long ticks, double realSeconds)
        {
            if (ticks <= 0 || !(realSeconds > 0.0)) return;
            double cost = realSeconds / ticks;
            if (!(_tickCost > 0.0)) _tickCost = cost;
            else _tickCost = cost < _tickCost ? 0.5 * (_tickCost + cost) : System.Math.Min(cost, 1.1 * _tickCost);
        }

        /// <summary>How much of a frame that took <paramref name="realSeconds"/> counts at the present speed: no more than the computer keeps up with.</summary>
        public double SecondsThatCount(double realSeconds)
        {
            double counts = System.Math.Min(realSeconds, LongestFrame);
            if (!(_tickCost > 0.0) || Speed <= NeverSlowerThan) return counts;
            double simulated = System.Math.Max(TicksShare / _tickCost * Clock.TickDurationSeconds, counts * NeverSlowerThan);
            return System.Math.Min(counts, simulated / Speed);
        }

        /// <summary>Whether the clock runs as fast as the computer can instead of at its <see cref="Speed"/> (D120).</summary>
        public bool FlatOut { get; set; }

        void Update()
        {
            if (!FlatOut || IsPaused)
            {
                _stride = 0.0;
                Step(SecondsThatCount(Time.unscaledDeltaTime));
                return;
            }

            // Simulated seconds for this frame: more than for the last one if that was quick, fewer if it was slow. By the real time it took: on a Mac
            // unscaledDeltaTime may tell 8 ms of a frame of 440.
            double now = Time.realtimeSinceStartupAsDouble, took = System.Math.Max(0.001, now - _strideBegan);
            _strideBegan = now;
            _stride = _stride > 0.0 ? System.Math.Max(1.0, System.Math.Min(600.0, _stride * System.Math.Min(2.0, FlatOutFrame / took))) : 10.0;
            Step(_stride / Speed);
        }

        void OnValidate()
        {
            tickDurationSeconds = Clamp(tickDurationSeconds, SimulationClock.MinTickDurationSeconds,
                SimulationClock.MaxTickDurationSeconds, SimulationClock.DefaultTickDurationSeconds);
            speed = Clamp(speed, 0.01, SimulationClock.MaxSpeed, SimulationClock.DefaultSpeed);
            if (maxTicksPerFrame < 0)
            {
                maxTicksPerFrame = 0;
            }

            if (_clock != null)
            {
                _clock.SetSpeed(speed);
                _clock.MaxTicksPerAdvance = maxTicksPerFrame == 0 ? SimulationClock.Unlimited : maxTicksPerFrame;
            }
        }

        SimulationClock EnsureClock()
        {
            if (_clock == null)
            {
                _clock = new SimulationClock(tickDurationSeconds, speed, startPaused);
                if (maxTicksPerFrame > 0)
                {
                    _clock.MaxTicksPerAdvance = maxTicksPerFrame;
                }
            }

            return _clock;
        }

        static double Clamp(double value, double min, double max, double fallback)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return fallback;
            }

            return value < min ? min : value > max ? max : value;
        }
    }
}
