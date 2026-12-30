using System;
using ChairliftCo.Core.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    public class SimulationClockTests
    {
        const long TickNanos = 100_000_000L; // default 0.1 s
        const double Tolerance = 1e-9;

        [Test]
        public void InitialState_IsZeroedWithDefaults()
        {
            var clock = new SimulationClock();

            Assert.AreEqual(0L, clock.TickCount);
            Assert.AreEqual(0.0, clock.ElapsedSeconds);
            Assert.AreEqual(0.0, clock.PendingSeconds);
            Assert.AreEqual(0.1, clock.TickDurationSeconds);
            Assert.AreEqual(TickNanos, clock.TickDurationNanoseconds);
            Assert.AreEqual(1.0, clock.Speed);
            Assert.IsFalse(clock.IsPaused);
            Assert.AreEqual(SimulationClock.Unlimited, clock.MaxTicksPerAdvance);
        }

        [Test]
        public void Advance_ExactlyOneTick_CompletesOneTick()
        {
            var clock = new SimulationClock();

            Assert.AreEqual(1L, clock.Advance(0.1));
            Assert.AreEqual(1L, clock.TickCount);
            Assert.AreEqual(TickNanos, clock.ElapsedNanoseconds);
            Assert.AreEqual(0.1, clock.ElapsedSeconds);
            Assert.AreEqual(0.0, clock.PendingSeconds);
        }

        [Test]
        public void Advance_SeveralTicks_CompletesAllAndKeepsRemainder()
        {
            var clock = new SimulationClock();

            Assert.AreEqual(3L, clock.Advance(0.35));
            Assert.AreEqual(3L, clock.TickCount);
            Assert.AreEqual(0.3, clock.ElapsedSeconds, Tolerance);
            Assert.AreEqual(0.05, clock.PendingSeconds, Tolerance);
            Assert.AreEqual(0.5, clock.InterpolationAlpha, Tolerance);
        }

        [Test]
        public void Advance_FractionalDeltas_AccumulateUntilATickCompletes()
        {
            var clock = new SimulationClock();

            Assert.AreEqual(0L, clock.Advance(0.04));
            Assert.AreEqual(0L, clock.Advance(0.04));
            Assert.AreEqual(0.08, clock.PendingSeconds, Tolerance);
            Assert.AreEqual(1L, clock.Advance(0.04));
            Assert.AreEqual(0.02, clock.PendingSeconds, Tolerance);
        }

        [Test]
        public void Advance_TenHundredths_CompleteExactlyOneTick()
        {
            // Summing 0.01 ten times in double gives 0.09999999999999999, which a naive
            // accumulator would leave just short of the 0.1 s tick.
            var clock = new SimulationClock();
            long ticks = 0;
            for (int i = 0; i < 10; i++)
            {
                ticks += clock.Advance(0.01);
            }

            Assert.AreEqual(1L, ticks);
            Assert.AreEqual(0.0, clock.PendingSeconds);
        }

        [Test]
        public void PauseAndResume_StopTimeAndKeepPendingFraction()
        {
            var clock = new SimulationClock();
            clock.Advance(0.05);

            clock.Pause();
            Assert.IsTrue(clock.IsPaused);
            Assert.AreEqual(0L, clock.Advance(10.0));
            Assert.AreEqual(0L, clock.TickCount);
            Assert.AreEqual(0.05, clock.PendingSeconds, Tolerance);

            clock.Resume();
            Assert.IsFalse(clock.IsPaused);
            Assert.AreEqual(1L, clock.Advance(0.05));
            Assert.AreEqual(1L, clock.TickCount);
        }

        [Test]
        public void SetSpeed_ScalesSimulatedTime()
        {
            var clock = new SimulationClock();

            clock.SetSpeed(2.0);
            Assert.AreEqual(2L, clock.Advance(0.1));

            clock.SetSpeed(0.5);
            Assert.AreEqual(1L, clock.Advance(0.2));

            clock.SetSpeed(10.0);
            Assert.AreEqual(10L, clock.Advance(0.1));

            Assert.AreEqual(13L, clock.TickCount);
            Assert.AreEqual(10.0, clock.Speed);
        }

        [Test]
        public void Reset_RestoresInitialState()
        {
            var clock = new SimulationClock(0.1, 1.0);
            clock.Advance(1.234);
            clock.SetSpeed(3.0);
            clock.Pause();

            clock.Reset();

            Assert.AreEqual(0L, clock.TickCount);
            Assert.AreEqual(0.0, clock.ElapsedSeconds);
            Assert.AreEqual(0.0, clock.PendingSeconds);
            Assert.AreEqual(1.0, clock.Speed);
            Assert.IsFalse(clock.IsPaused);
            Assert.AreEqual(1L, clock.Advance(0.1), "No sub-nanosecond carry survives a reset.");
        }

        [Test]
        public void Reset_RestoresConfiguredStartValues()
        {
            var clock = new SimulationClock(0.25, 4.0, startPaused: true);
            clock.Resume();
            clock.SetSpeed(1.0);
            clock.Advance(1.0);

            clock.Reset();

            Assert.AreEqual(4.0, clock.Speed);
            Assert.IsTrue(clock.IsPaused);
            Assert.AreEqual(0.25, clock.TickDurationSeconds);
        }

        [TestCase(-0.001)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        [TestCase(SimulationClock.MaxDeltaSeconds + 1.0)]
        public void Advance_InvalidDelta_ThrowsAndLeavesStateUnchanged(double delta)
        {
            var clock = new SimulationClock();
            clock.Advance(0.15);

            Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(delta));
            Assert.AreEqual(1L, clock.TickCount);
            Assert.AreEqual(0.05, clock.PendingSeconds, Tolerance);
        }

        [TestCase(0.0)]
        [TestCase(-1.0)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(SimulationClock.MaxSpeed + 0.5)]
        public void SetSpeed_InvalidValue_ThrowsAndKeepsSpeed(double speed)
        {
            var clock = new SimulationClock();
            clock.SetSpeed(2.0);

            Assert.Throws<ArgumentOutOfRangeException>(() => clock.SetSpeed(speed));
            Assert.AreEqual(2.0, clock.Speed);
        }

        [TestCase(0.0)]
        [TestCase(-0.1)]
        [TestCase(0.0001)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void Constructor_InvalidTickDuration_Throws(double tick)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationClock(tick));
        }

        [TestCase(0.0)]
        [TestCase(double.NaN)]
        public void Constructor_InvalidSpeed_Throws(double speed)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationClock(0.1, speed));
        }

        [Test]
        public void MaxTicksPerAdvance_BelowOne_Throws()
        {
            var clock = new SimulationClock();
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.MaxTicksPerAdvance = 0);
        }

        [TestCase(24)]
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        [TestCase(240)]
        public void SixtySecondsAtAnyFrameRate_CompletesSixHundredTicks(int framesPerSecond)
        {
            var clock = new SimulationClock();
            double delta = 1.0 / framesPerSecond;
            long ticks = 0;
            for (int frame = 0; frame < 60 * framesPerSecond; frame++)
            {
                ticks += clock.Advance(delta);
            }

            Assert.AreEqual(600L, ticks);
            Assert.AreEqual(600L, clock.TickCount);
            Assert.AreEqual(60.0, clock.ElapsedSeconds);
        }

        [Test]
        public void IrregularFrames_MatchOneLargeAdvanceOfTheSameTotal()
        {
            var random = new Random(20261225);
            var framed = new SimulationClock();
            double total = 0.0;
            for (int frame = 0; frame < 5000; frame++)
            {
                double delta = 0.001 + random.NextDouble() * 0.05;
                total += delta;
                framed.Advance(delta);
            }

            var single = new SimulationClock();
            single.Advance(total);

            Assert.AreEqual(single.TickCount, framed.TickCount);
            Assert.AreEqual(single.PendingSeconds, framed.PendingSeconds, 1e-8);
        }

        [Test]
        public void LargeDelta_IsFullyConvertedToTicks()
        {
            var clock = new SimulationClock();

            Assert.AreEqual(36_000L, clock.Advance(3600.0));
            Assert.AreEqual(3600.0, clock.ElapsedSeconds);
        }

        [Test]
        public void LargeDelta_WithTickCap_KeepsBacklogInsteadOfDiscarding()
        {
            var clock = new SimulationClock { MaxTicksPerAdvance = 10 };

            Assert.AreEqual(10L, clock.Advance(5.0));
            Assert.AreEqual(40L, clock.BacklogTicks);

            long released = 0;
            for (int i = 0; i < 4; i++)
            {
                released += clock.Advance(0.0);
            }

            Assert.AreEqual(40L, released);
            Assert.AreEqual(0L, clock.BacklogTicks);
            Assert.AreEqual(50L, clock.TickCount);
            Assert.AreEqual(5.0, clock.ElapsedSeconds);
        }

        [Test]
        public void MaximumDeltaAtMaximumSpeed_DoesNotOverflow()
        {
            var clock = new SimulationClock(0.1, SimulationClock.MaxSpeed);

            Assert.AreEqual(864_000_000L, clock.Advance(SimulationClock.MaxDeltaSeconds));
            Assert.AreEqual(86_400_000.0, clock.ElapsedSeconds, "a day at 1,000×");
        }
    }
}
