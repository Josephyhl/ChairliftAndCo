using System.Collections;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>Checks the driver inside Unity's real Update loop.</summary>
    public class SimulationClockDriverPlayModeTests
    {
        GameObject _go;
        float _previousTimeScale;

        [SetUp]
        public void SetUp()
        {
            _previousTimeScale = Time.timeScale;
            _go = new GameObject("SimulationRoot (test)");
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = _previousTimeScale;
            Object.Destroy(_go);
        }

        [UnityTest]
        public IEnumerator Clock_AdvancesInPlayMode_EvenWhenTimeScaleIsZero()
        {
            Time.timeScale = 0f;
            var driver = _go.AddComponent<SimulationClockDriver>();
            double realStart = Time.realtimeSinceStartupAsDouble;

            yield return new WaitForSecondsRealtime(0.6f);

            double realElapsed = Time.realtimeSinceStartupAsDouble - realStart;
            Assert.GreaterOrEqual(driver.TickCount, 3L, "Clock should tick from unscaled time while timeScale is 0.");
            Assert.LessOrEqual(driver.SimulationTimeSeconds, realElapsed + 0.1,
                "At speed 1, simulated time cannot run ahead of real time by more than a tick.");
        }

        [UnityTest]
        public IEnumerator Clock_StopsWhilePaused()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();
            yield return null;

            driver.Pause();
            long ticksAtPause = driver.TickCount;
            yield return new WaitForSecondsRealtime(0.3f);

            Assert.AreEqual(ticksAtPause, driver.TickCount);
        }
    }
}
