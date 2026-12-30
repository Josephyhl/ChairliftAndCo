using System;
using System.Linq;
using ChairliftCo.Core.Simulation;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 9.2: the speeds a player can choose, and that a speed changes how soon a result comes, never the result.</summary>
    public class GameSpeedsTests
    {
        [Test]
        public void Speeds_StartWithRealTime_GetFaster_AndEveryOneIsFoundByItsNumber()
        {
            Assert.AreEqual(1.0, GameSpeeds.All[0]);
            CollectionAssert.AreEqual(GameSpeeds.All.OrderBy(s => s), GameSpeeds.All);
            CollectionAssert.AllItemsAreUnique(GameSpeeds.All);
            CollectionAssert.AllItemsAreUnique(Enumerable.Range(0, GameSpeeds.All.Count).Select(GameSpeeds.Name));
            Assert.That(GameSpeeds.Start, Is.InRange(0, GameSpeeds.All.Count - 1));
            for (int i = 0; i < GameSpeeds.All.Count; i++) Assert.AreEqual(i, GameSpeeds.IndexOf(GameSpeeds.All[i]));
            Assert.AreEqual((0, 1, 2, 3), (GameSpeeds.IndexOf(0.5), GameSpeeds.IndexOf(8.0), GameSpeeds.IndexOf(40.0), GameSpeeds.IndexOf(1e6)), "the nearest one");
            Assert.AreEqual(30.0, GameSpeeds.All[GameSpeeds.IndexOf(100.0)], "a game saved at the fastest speed of 0.2.0");
            Assert.AreEqual("10× · a day of skiing takes about 42 min", GameSpeeds.Describe(1, 25_200.0));
            Assert.AreEqual("420× · a day of skiing takes about 1 min", GameSpeeds.Describe(3, 25_200.0));
            Assert.AreEqual("1× · a day of skiing takes about 7 hours", GameSpeeds.Describe(0, 25_200.0));
        }

        /// <summary>The same uneven frames at every speed: the clock runs the ticks of the simulated time, one by one and in order.</summary>
        [Test]
        public void EverySpeed_RunsTheSameTicks_ForTheSameSimulatedTime()
        {
            const double simulated = 600.0;
            foreach (double speed in GameSpeeds.All)
            {
                var random = new Random(7);
                var clock = new SimulationClock();
                clock.SetSpeed(speed);
                double left = simulated / speed;
                long ticks = 0;
                while (left > 1e-9)
                {
                    double frame = Math.Min(left, 0.004 + 0.03 * random.NextDouble());
                    ticks += clock.Advance(frame);
                    left -= frame;
                }

                Assert.That(ticks, Is.InRange(5999L, 6000L), speed + "×");
                Assert.AreEqual(ticks, clock.TickCount);
                Assert.AreEqual(ticks * clock.TickDurationSeconds, clock.ElapsedSeconds, 1e-6);
            }
        }
    }
}
