using ChairliftCo.Core.Lifts;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The interface (D96) says the simulation's reasons in fewer words, and never loses one it does not know.</summary>
    public class WordsTests
    {
        [TestCase("skied Pine Hollow to Lift 1 bottom station", "Skied Pine Hollow")]
        [TestCase("skied Ridgeline → Cascade to Summit bottom station", "Skied Ridgeline → Cascade")]
        [TestCase("skied Road to Nowhere", "Skied Road to Nowhere")]
        [TestCase("new today: 100 % of Pine Hollow to Lift 1 bottom station", "First time on Pine Hollow")]
        [TestCase("new today: 40 % of Birch Run to Lift 1 bottom station", "Partly new: Birch Run")]
        [TestCase("waited 9 min for Lift 1 (comfortable up to 6 min)", "Waited 9 min for Lift 1 (comfortable up to 6 min)")]
        public void Memory_LeavesOutTheStation_AndKeepsTheRest(string reason, string expected) => Assert.AreEqual(expected, Words.Memory(reason));

        [Test]
        public void EveryLift_HasAPlaceOnTheMountain()
        {
            foreach (var preset in LiftPreset.All) Assert.IsNotEmpty(Words.Place(preset.Role), preset.Name);
        }
    }
}
