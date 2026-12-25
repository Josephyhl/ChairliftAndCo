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
    }
}
