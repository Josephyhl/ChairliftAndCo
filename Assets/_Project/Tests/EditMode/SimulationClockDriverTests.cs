using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    public class SimulationClockDriverTests
    {
        GameObject _go;

        [SetUp]
        public void SetUp() => _go = new GameObject("DriverTest");

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

        [Test]
        public void Step_AdvancesClockWithDefaults()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();

            Assert.AreEqual(2L, driver.Step(0.25));
            Assert.AreEqual(2L, driver.TickCount);
            Assert.AreEqual(2L, driver.LastStepTicks);
            Assert.AreEqual(0.2, driver.SimulationTimeSeconds, 1e-9);
            Assert.AreEqual(1.0, driver.Speed);
            Assert.IsFalse(driver.IsPaused);
        }

        [Test]
        public void PauseSpeedAndResume_AreForwardedToClock()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();

            driver.SetSpeed(2.0);
            Assert.AreEqual(2L, driver.Step(0.1));

            driver.Pause();
            Assert.IsTrue(driver.IsPaused);
            Assert.AreEqual(0L, driver.Step(1.0));

            driver.Resume();
            Assert.AreEqual(2L, driver.Step(0.1));
            Assert.AreEqual(4L, driver.TickCount);
        }

        const double Frame = 1.0 / 15.0; // the most of one that counts

        static void Work(SimulationClockDriver driver, int frames, double tickSeconds)
        {
            for (int i = 0; i < frames; i++) driver.TicksTook(100, 100 * tickSeconds);
        }

        [Test]
        public void AFrameCountsInFull_UntilItsTicksTakeTooLong()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();
            driver.SetSpeed(420.0);
            Assert.AreEqual(0.02, driver.SecondsThatCount(0.02), 1e-9);
            Assert.AreEqual(Frame, driver.SecondsThatCount(2.0), 1e-6, "a hitch is not caught up on");

            Work(driver, 1, 0.00001); // a quiet resort: 10 µs a tick
            Assert.AreEqual(Frame, driver.SecondsThatCount(2.0), 1e-6);

            Work(driver, 100, 0.0005); // a full one: half a millisecond
            Assert.AreEqual(1.0 / 30.0, driver.Step(driver.SecondsThatCount(0.05)) * 0.0005, 0.001, "the ticks of a frame take a thirtieth of a second");

            Work(driver, 100, 0.00001); // everybody has gone home
            Assert.AreEqual(Frame, driver.SecondsThatCount(2.0), 1e-6);
        }

        [Test]
        public void OnlyTheFastestSpeedIsHeldBack_AndNeverBelowTheOneBefore()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();
            Work(driver, 100, 0.05); // a computer far too slow
            foreach (double speed in new[] { 1.0, 10.0, 30.0 })
            {
                driver.SetSpeed(speed);
                Assert.AreEqual(0.04, driver.SecondsThatCount(0.04), 1e-9, speed + "×");
            }

            driver.SetSpeed(420.0);
            Assert.AreEqual(30.0 * 0.04, 420.0 * driver.SecondsThatCount(0.04), 1e-6);
        }

        [Test]
        public void AnotherProgramInTheWay_HoldsTheClockBackOnlyALittle()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();
            driver.SetSpeed(420.0);
            Work(driver, 100, 0.0005);
            double usual = driver.SecondsThatCount(Frame);
            driver.TicksTook(60, 0.4); // a frame in which the computer was busy with something else
            Assert.Greater(driver.SecondsThatCount(Frame), 0.9 * usual);
            Work(driver, 3, 0.0005);
            Assert.AreEqual(usual, driver.SecondsThatCount(Frame), 0.02 * usual);
        }
    }
}
