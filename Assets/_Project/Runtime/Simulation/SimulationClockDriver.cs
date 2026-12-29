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
        /// Seconds of a frame that count. When the computer cannot keep up (a great crowd at 100×), time runs slower than asked for; otherwise
        /// each frame would have more to catch up on than the last, until the picture stands still.
        /// </summary>
        const float LongestFrame = 1f / 15f;

        void Update() => Step(Mathf.Min(Time.unscaledDeltaTime, LongestFrame));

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
