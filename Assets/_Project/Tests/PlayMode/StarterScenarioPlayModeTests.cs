using System.Collections;
using ChairliftCo.Core.Economy;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>The starter scene as the player gets it (Step 8.10): a day opens on demand, and starting over brings the beginning back.</summary>
    public class StarterScenarioPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/StarterResort.unity";

        static IEnumerator Ready()
        {
            for (int frame = 0; frame < 60; frame++)
            {
                var business = Object.FindAnyObjectByType<ResortBusiness>();
                if (business != null && business.Funds != null && (business.NoTrailOpen || business.Traffic.Offer().Skiable)) yield break;
                yield return null;
            }

            Assert.Fail("The starter resort was not ready within 60 frames.");
        }

        [UnityTest]
        public IEnumerator TheScenario_WaitsForThePlayer_AndCanBeStartedOver()
        {
            SceneManager.LoadScene(ScenePath); // in the build's scene list
            yield return null;
            yield return Ready();
            var business = Object.FindAnyObjectByType<ResortBusiness>();
            Assert.AreEqual((DayPhase.Planning, 1, 50_000L), (business.Phase, business.Day, business.Funds.Balance));

            Assert.AreEqual(20_000, business.Bank.Borrow(20_000));
            business.EnterSandbox();
            Assert.IsTrue(business.OpenDay());
            for (int frame = 0; frame < 5; frame++) yield return null;
            Assert.Less(business.Funds.Balance, 70_000, "the day's costs are paid");

            Assert.IsTrue(business.CanStartOver);
            business.StartOver();
            yield return null;
            yield return Ready();
            var again = Object.FindAnyObjectByType<ResortBusiness>();
            Assert.AreNotSame(business, again);
            Assert.AreEqual((DayPhase.Planning, 1, 50_000L, 0L), (again.Phase, again.Day, again.Funds.Balance, again.Bank.DebtDollars));
            Assert.AreEqual((0, true, SolvencyState.Sound), (again.Days.Count, again.GoalCounts, again.Solvency.State));

            // Leave the other tests an empty scene.
            var starter = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("After the starter scenario"));
            yield return SceneManager.UnloadSceneAsync(starter);
        }
    }
}
