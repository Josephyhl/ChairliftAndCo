using System.Linq;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Saves;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>What the menus and the saves have agreed on (M12.8): presets, new companies, tasks, and the sample the menus are built with.</summary>
    public sealed class CampaignContractTests
    {
        [Test]
        public void NormalIsTheEconomyAsItWasBalanced()
        {
            var normal = DifficultyPreset.Of(GameDifficulty.Normal);
            var economy = new EconomySettings();
            Assert.AreEqual(economy.StartingCashDollars, normal.StartingCashDollars);
            Assert.AreEqual((1.0, 1.0, 1.0), (normal.ConstructionCost, normal.OperatingCost, normal.Demand));
            Assert.AreEqual((economy.Financing.DailyInterest, economy.Financing.OverdraftInterest, economy.Financing.GraceDays), (normal.LoanInterest, normal.OverdraftInterest, normal.GraceDays));
        }

        [Test]
        public void EveryLevelIsHarderThanTheOneBefore()
        {
            DifficultyPreset easy = DifficultyPreset.Of(GameDifficulty.Easy), normal = DifficultyPreset.Of(GameDifficulty.Normal), hard = DifficultyPreset.Of(GameDifficulty.Hard);
            foreach (var (easier, harder) in new[] { (easy, normal), (normal, hard) })
            {
                Assert.Greater(easier.StartingCashDollars, harder.StartingCashDollars);
                Assert.Less(easier.ConstructionCost, harder.ConstructionCost);
                Assert.Less(easier.OperatingCost, harder.OperatingCost);
                Assert.Greater(easier.Demand, harder.Demand);
                Assert.Less(easier.LoanInterest, harder.LoanInterest);
                Assert.Greater(easier.GraceDays, harder.GraceDays);
            }

            Assert.IsTrue(DifficultyPreset.Of(GameDifficulty.Sandbox).UnlimitedCash);
        }

        [Test]
        public void ANewCompanyNeedsNamesARegionAndAYear()
        {
            Assert.IsNotNull(new NewCompany().Problem(), "the resort has no name yet");
            Assert.IsNull(new NewCompany { ResortName = "Birch Hill" }.Problem());
            Assert.IsNotNull(new NewCompany { ResortName = new string('x', NewCompany.LongestName + 1) }.Problem());
            Assert.IsNotNull(new NewCompany { ResortName = "Birch\nHill" }.Problem());
            Assert.IsNotNull(new NewCompany { ResortName = "Birch Hill", RegionId = "nowhere" }.Problem());
            Assert.IsNotNull(new NewCompany { ResortName = "Birch Hill", Year = 1 }.Problem());
            var sandbox = new NewCompany { ResortName = "Birch Hill", Difficulty = GameDifficulty.Sandbox, Sandbox = new SandboxOptions { OperatingCost = 1.0, Demand = double.NaN } };
            Assert.IsNotNull(sandbox.Problem());
        }

        [Test]
        public void ATaskEndsOnceAndTellsWhoeverListensLater()
        {
            var task = new SaveTask(SaveTaskKind.Save);
            int told = 0;
            task.Finished += _ => told++;
            Assert.IsNaN(task.Progress);
            task.Fail(SaveProblem.Disk, "The disk is full.");
            task.Finished += _ => told++;
            Assert.AreEqual(2, told);
            Assert.IsFalse(task.Succeeded);
            Assert.Throws<System.InvalidOperationException>(() => task.Succeed());
        }

        [Test]
        public void TheSampleHasEveryKindAndConditionAndCanBePlayedWith()
        {
            var sample = new SampleCampaign();
            CollectionAssert.AreEquivalent(new[] { SaveCondition.Good, SaveCondition.Recoverable, SaveCondition.Damaged, SaveCondition.Newer }, sample.Saves.Select(s => s.Condition).Distinct());
            CollectionAssert.AreEquivalent(new[] { SaveKind.Manual, SaveKind.Automatic, SaveKind.SeasonEnd }, sample.Saves.Select(s => s.Kind).Distinct());
            sample.StartNew(new NewCompany { ResortName = "Birch Hill" });
            sample.Hold = true;
            var task = sample.Save("Mine");
            Assert.IsFalse(task.IsDone);
            sample.FinishTask();
            Assert.IsTrue(task.Succeeded);
            Assert.AreEqual("Mine", sample.Latest.Name);
            sample.Hold = false;
            sample.FailNext = SaveProblem.Disk;
            Assert.AreEqual(SaveProblem.Disk, sample.Delete(task.Save.Id).Problem);
            Assert.IsTrue(sample.Delete(task.Save.Id).Succeeded);
        }
    }
}
