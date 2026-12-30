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

        /// <summary>A resort so full that its ticks take the computer longer than 100× allows.</summary>
        sealed class TooMuchToDo : MonoBehaviour
        {
            public SimulationClockDriver Driver;
            public float LongestFrame;

            void LateUpdate()
            {
                LongestFrame = Mathf.Max(LongestFrame, Time.unscaledDeltaTime);
                System.Threading.Thread.Sleep((int)System.Math.Min(5000.0, Driver.LastStepTicks * 100.0 / 70.0)); // 0.1 s a tick, at 70 times real time
            }
        }

        [UnityTest]
        public IEnumerator WhenTheComputerCannotKeepUp_TimeRunsSlower_AndTheFramesStayShort()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();
            driver.SetSpeed(100.0);
            yield return null;
            yield return null;
            var work = _go.AddComponent<TooMuchToDo>();
            work.Driver = driver;
            yield return new WaitForSecondsRealtime(3f);

            Assert.Less(work.LongestFrame, 0.4f, "each frame had more to catch up on than the last");
            Assert.AreEqual(0L, driver.BacklogTicks);
            Assert.Greater(driver.SimulationTimeSeconds, 90.0);
        }

        /// <summary>A crowd at the fastest speed whose ticks take 2 ms each, and which says so.</summary>
        sealed class Crowd : MonoBehaviour
        {
            public SimulationClockDriver Driver;

            void LateUpdate()
            {
                double began = Time.realtimeSinceStartupAsDouble, ends = began + Driver.LastStepTicks * 0.002;
                while (Time.realtimeSinceStartupAsDouble < ends) { }
                Driver.TicksTook(Driver.LastStepTicks, Time.realtimeSinceStartupAsDouble - began);
            }
        }

        [UnityTest]
        public IEnumerator AGreatCrowdAtTheFastestSpeed_StillMovesSmoothly()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();
            driver.SetSpeed(420.0);
            _go.AddComponent<Crowd>().Driver = driver;
            yield return new WaitForSecondsRealtime(1f);

            int frames = Time.frameCount;
            double from = Time.realtimeSinceStartupAsDouble, simulated = driver.SimulationTimeSeconds;
            yield return new WaitForSecondsRealtime(3f);
            double took = Time.realtimeSinceStartupAsDouble - from;
            Assert.Greater((Time.frameCount - frames) / took, 15.0, "frames a second");
            Assert.Greater((driver.SimulationTimeSeconds - simulated) / took, 25.0, "and most of the time still goes to the simulation");
        }

        /// <summary>D120: skipping gives every frame as much as fits, whether the resort is quiet or crowded, at whatever speed the clock is set to.</summary>
        [UnityTest]
        public IEnumerator FlatOut_TheClockRunsAsFastAsTheComputerCan_AndThePictureStillMoves()
        {
            var driver = _go.AddComponent<SimulationClockDriver>();
            driver.FlatOut = true;
            var work = _go.AddComponent<TooMuchToDo>();
            work.Driver = driver;
            yield return new WaitForSecondsRealtime(3f);
            Assert.Less(work.LongestFrame, 0.4f);
            Assert.Greater(driver.SimulationTimeSeconds, 90.0, "though the speed is real time");

            double before = driver.SimulationTimeSeconds;
            Object.Destroy(work);
            yield return new WaitForSecondsRealtime(1f);
            Assert.Greater(driver.SimulationTimeSeconds - before, 1000.0);
            driver.FlatOut = false;
            before = driver.SimulationTimeSeconds;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.Less(driver.SimulationTimeSeconds - before, 2.0);
        }
    }
}
