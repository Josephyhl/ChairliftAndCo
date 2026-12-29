using System;

namespace ChairliftCo.Core.Simulation
{
    /// <summary>The time of the day in ticks, what is left over of one, and how fast it runs (Step 12.5).</summary>
    [Serializable]
    public struct ClockState
    {
        public long Ticks, PendingNanos;
        public double CarryNanos, Speed;
        public bool Paused;
    }

    public sealed partial class SimulationClock
    {
        public ClockState Capture() => new ClockState { Ticks = _tickCount, PendingNanos = _pendingNanos, CarryNanos = _carryNanos, Speed = _speed, Paused = _paused };

        public void Restore(ClockState s)
        {
            if (s.Ticks < 0 || s.PendingNanos < 0 || !(Math.Abs(s.CarryNanos) <= 1.0)) throw new ArgumentException("The clock cannot show that.");
            SetSpeed(s.Speed);
            (_tickCount, _pendingNanos, _carryNanos, _paused) = (s.Ticks, s.PendingNanos, s.CarryNanos, s.Paused);
        }
    }
}
