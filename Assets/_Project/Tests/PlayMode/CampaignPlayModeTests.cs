using System;
using System.Collections;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Viewing;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>Companies in the real scene (M12): started, saved by the player and by themselves, loaded, spoiled and left, with files in a folder of the test's own.</summary>
    public class CampaignPlayModeTests
    {
        string _folder;
        Campaign _title;

        static Campaign Campaign => Object.FindAnyObjectByType<Campaign>();
        static ResortBusiness Business => Object.FindAnyObjectByType<ResortBusiness>();

        [SetUp]
        public void OwnFolder()
        {
            _folder = Path.Combine(Application.temporaryCachePath, "campaign-" + Guid.NewGuid().ToString("N"));
            Runtime.Simulation.Campaign.DataFolder = _folder;
            _title = new GameObject("Title").AddComponent<Campaign>(); // as beside the title screen
            _autosave = _title.Autosave;
            _minutes = _title.AutosaveMinutes;
            _title.Autosave = true;
        }

        bool _autosave;
        int _minutes;

        [UnityTearDown]
        public IEnumerator EmptyScene()
        {
            var campaign = Campaign;
            if (campaign != null) (campaign.Autosave, campaign.AutosaveMinutes) = (_autosave, _minutes);
            var old = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("After " + Guid.NewGuid().ToString("N")));
            yield return SceneManager.UnloadSceneAsync(old);
            Runtime.Simulation.Campaign.DataFolder = null;
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        /// <summary>Until the resort of the next scene stands.</summary>
        static IEnumerator Standing(Campaign before)
        {
            for (float end = Time.realtimeSinceStartup + 60f; Time.realtimeSinceStartup < end;)
            {
                var now = Campaign;
                if (now != null && now != before)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(now.Current?.ResortName), "its name is known before it stands");
                    if (now.Loading == null) yield break;
                }

                yield return null;
            }

            Assert.Fail("The resort does not stand after a minute.");
        }

        static IEnumerator Done(SaveTask task)
        {
            yield return Wait.Until(() => task.IsDone);
            Assert.IsTrue(task.IsDone, task.Kind + " has not ended");
        }

        static IEnumerator Good(SaveTask task)
        {
            yield return Done(task);
            Assert.IsTrue(task.Succeeded, task.Kind + ": " + task.Problem + " " + task.Message);
        }

        IEnumerator Started(GameDifficulty difficulty = GameDifficulty.Normal)
        {
            Assert.IsTrue(_title.AtTitle);
            Assert.IsNull(_title.Current);
            _title.StartNew(new NewCompany { CompanyName = "Birch Holdings", ResortName = "Birch Hill", Difficulty = difficulty, Year = 2031, Seed = 77 });
            yield return Standing(_title);
        }

        [UnityTest]
        public IEnumerator ANewCompany_IsWhatWasChosen_AndCanBeStartedAgain()
        {
            yield return Started(GameDifficulty.Easy);
            var campaign = Campaign;
            var now = campaign.Current;
            Assert.AreEqual(("Birch Holdings", "Birch Hill", GameDifficulty.Easy, new DateTime(2031, 11, 1), 1, 150_000_00L), (now.CompanyName, now.ResortName, now.Difficulty, now.GameTime.Date, now.Day, now.CashCents));
            Assert.AreEqual(77, Business.Guests.Seed);
            Assert.AreEqual(3, Business.Traffic.TrailTool.Network.Count);
            Assert.IsTrue(campaign.HasUnsavedProgress, "it is nowhere but here");
            Assert.IsNull(campaign.Loading);

            Business.Bank.Borrow(10_000);
            Business.StartOver();
            yield return Standing(campaign);
            Assert.AreEqual((150_000_00L, 0L, "Birch Hill", GameDifficulty.Easy), (Campaign.Current.CashCents, Campaign.Current.LoanCents, Campaign.Current.ResortName, Campaign.Current.Difficulty));
            Assert.AreNotEqual(now.CompanyId, Campaign.Current.CompanyId, "another company: the first one's saves are its own");
        }

        [UnityTest]
        public IEnumerator AGame_IsSavedAndLoaded_InTheMiddleOfADay()
        {
            yield return Started();
            var campaign = Campaign;
            var picture = new Texture2D(16, 9);
            byte[] png = picture.EncodeToPNG();
            Object.Destroy(picture);
            campaign.TakePicture = () => png;
            Business.FixedWeather = _ => new DayWeather(-9, -4, snowCm: 14);
            for (int day = 0; day < 20 && !Business.CanOpenSeason; day++) Business.WaitADay();
            Assert.IsTrue(Business.OpenSeason(), string.Join(", ", Business.OpeningChecks().Where(c => c.Missing != null).Select(c => c.Missing)) + (Business.IsNight ? " night" : "") + " day " + Business.Day);
            Business.Clock.SetSpeed(420.0);
            yield return Wait.Until(() => Business.Traffic.ServiceSeconds >= 2 * 3600, 120f);
            Object.FindAnyObjectByType<OrbitCameraController>().Look(new Core.Viewing.CameraPose(new Core.Spatial.Vector3d(120, 0, -300), 33, 41, 777));
            var trails = Business.Traffic.TrailTool.Network;
            Assert.IsNull(trails.Rename(trails.Trails[0].Id, "Renamed"));
            Business.AutoContinue = true;
            var save = campaign.Save("At eleven");
            yield return Good(save);
            Assert.AreEqual(("At eleven", SaveKind.Manual, true), (save.Save.Name, save.Save.Kind, save.Save.HasPicture));
            CollectionAssert.AreEqual(png, campaign.PictureOf(save.Save.Id));
            Assert.Greater(Business.Guests.Roster.Count, 0);
            Assert.IsTrue(campaign.HasUnsavedProgress, "the game has gone on");
            long later = Business.Clock.TickCount;

            var load = campaign.Load(save.Save.Id);
            SaveSummary now = null;
            load.Finished += t => now = Campaign.Current; // before it goes on
            Assert.AreSame(load, campaign.Loading);
            Assert.AreEqual(SaveProblem.Busy, campaign.Load(save.Save.Id).Problem);
            yield return Standing(campaign);
            Assert.IsTrue(load.Succeeded, load.Message);
            Assert.AreEqual((save.Save.CompanyId, save.Save.CashCents, save.Save.Day, save.Save.GameTime), (now.CompanyId, now.CashCents, now.Day, now.GameTime));
            Assert.AreEqual((DayPhase.Open, 420.0, false), (Business.Phase, Business.Clock.Speed, Business.Clock.IsPaused));
            Assert.IsTrue(Business.AutoContinue);
            Assert.AreEqual("Renamed", Business.Traffic.TrailTool.Network.Trails[0].Name);
            var pose = Object.FindAnyObjectByType<OrbitCameraController>().Rig.Pose;
            Assert.AreEqual((33.0, 41.0, 777.0), (pose.YawDegrees, pose.PitchDegrees, pose.Distance));
            Assert.AreEqual(120.0, pose.Focus.X, 1e-6);
            yield return Wait.Until(() => Business.Clock.TickCount >= later);
            Assert.GreaterOrEqual(Business.Clock.TickCount, later, "it goes on");
            Assert.IsNull(Business.Funds.Ledger.Check());

            // Saved while only a menu holds the time, and while the player does.
            foreach (bool held in new[] { true, false })
            {
                campaign = Campaign;
                Business.TimePasses = false;
                campaign.TimeHeld = held;
                save = campaign.Save("Standing still");
                yield return Good(save);
                yield return Good(campaign.Load(save.Save.Id));
                yield return Standing(campaign);
                Assert.AreEqual((held, 420.0), (Business.TimePasses, Business.Clock.Speed));
            }
        }

        [UnityTest]
        public IEnumerator TheFirstSteps_GoOnWhereTheyWere_WhenTheirCompanyIsLoaded()
        {
            static IEnumerator Shown()
            {
                yield return Wait.Until(() => Object.FindAnyObjectByType<Runtime.Interface.ResortUi>()?.Guide != null);
            }

            static Runtime.Interface.GuideCard Guide() => Object.FindAnyObjectByType<Runtime.Interface.ResortUi>().Guide;

            yield return Started();
            yield return Shown();
            string key = "guide.step." + Campaign.Current.CompanyId;
            try
            {
                Assert.IsFalse(Guide().IsOpen, "nobody is led who has not asked for it");
                var campaign = Campaign;
                var before = campaign.Save("Before the tour");
                yield return Good(before);
                Object.FindAnyObjectByType<Runtime.Interface.ResortUi>().BeginGuide();
                var pass = Guide().Q<UnityEngine.UIElements.Button>("guide-pass");
                using (var submit = UnityEngine.UIElements.NavigationSubmitEvent.GetPooled())
                {
                    submit.target = pass;
                    pass.SendEvent(submit);
                }

                yield return Wait.Until(() => PlayerPrefs.HasKey(key));
                Assert.IsFalse(campaign.HasUnsavedProgress, "the tour is no part of the game that is saved");
                yield return Good(campaign.Load(before.Save.Id));
                yield return Standing(campaign);
                yield return Shown();
                Assert.IsTrue(Guide().IsOpen, "it goes on");
                Assert.AreEqual(Core.Overview.FirstStep.MeetTheLift, Guide().Steps.Current, "where it was");
                Guide().End(false);
                campaign = Campaign;
                yield return Good(campaign.Load(before.Save.Id));
                yield return Standing(campaign);
                yield return Shown();
                Assert.IsFalse(Guide().IsOpen, "who has left it is not asked again");
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
            }
        }

        [UnityTest]
        public IEnumerator WhatWouldBeLost_IsKnown_AlsoWhenTimeStandsStill()
        {
            yield return Started();
            var campaign = Campaign;
            var save = campaign.Save("First");
            yield return Good(save);
            Assert.IsFalse(campaign.HasUnsavedProgress);
            Business.Clock.SetSpeed(10.0);
            Object.FindAnyObjectByType<OrbitCameraController>().Look(new Core.Viewing.CameraPose(new Core.Spatial.Vector3d(0, 0, 0), 5, 50, 500));
            Assert.IsFalse(campaign.HasUnsavedProgress, "looking around is no progress");
            Business.SetTicketPrice(31);
            Assert.IsTrue(campaign.HasUnsavedProgress, "a price is");

            yield return Good(campaign.Load(save.Save.Id));
            yield return Standing(campaign);
            Assert.IsFalse(Campaign.HasUnsavedProgress, "loaded, and nothing has happened");
            Business.Operations.Snow.Trails.First().Care.Target = SnowTarget.Maximum;
            Assert.IsTrue(Campaign.HasUnsavedProgress, "an order for the night is");
            yield return Good(Campaign.Overwrite(save.Save.Id));
            Assert.AreEqual((1, "First"), (Campaign.Saves.Count, Campaign.Saves[0].Name));
            Assert.IsFalse(Campaign.HasUnsavedProgress);
            yield return Good(Campaign.Load(save.Save.Id));
            yield return Standing(null);
            Assert.IsFalse(Campaign.HasUnsavedProgress);
            yield return Good(Campaign.Delete(save.Save.Id));
            Assert.IsTrue(Campaign.HasUnsavedProgress, "the game is in no file any more");
            Assert.AreEqual(SaveProblem.Missing, Campaign.Overwrite("nothing").Problem);
            Assert.AreEqual(SaveProblem.BadName, Campaign.Save("  ").Problem);
        }

        [UnityTest]
        public IEnumerator TheGame_SavesItself()
        {
            yield return Started();
            var campaign = Campaign;
            int started = 0;
            campaign.SaveStarted += t => started += t.Automatic ? 1 : 0;
            Business.OpenDay(); // a day of getting ready is over at once
            yield return null;
            yield return Written(campaign, 1);
            Assert.AreEqual(("End of the day", SaveKind.Automatic), (campaign.Latest.Name, campaign.Latest.Kind));
            Business.SkipToMorning();
            yield return null;
            yield return Written(campaign, 2);
            Assert.AreEqual("Morning", campaign.Latest.Name);
            for (int day = 0; day < 4; day++)
            {
                Business.WaitADay(); // evening and morning in one frame: one save
                yield return null;
                yield return Written(campaign, 3 + day);
            }

            Assert.AreEqual((6, 5), (started, campaign.Saves.Count), "the latest five are kept");
            campaign.Autosave = false;
            Business.WaitADay();
            yield return null;
            Assert.AreEqual(6, started);

            // Leaving: with automatic saves it saves and goes, without it asks.
            SaveTask asked = null;
            int asks = 0;
            campaign.QuitAsked += t => (asked, asks) = (t, asks + 1);
            Assert.IsFalse(campaign.MayQuit());
            Assert.IsTrue(asks == 1 && asked == null);
            campaign.Autosave = true;
            Assert.IsFalse(campaign.MayQuit());
            yield return Written(campaign, 7);
            Assert.AreEqual(("On leaving", 1), (campaign.Latest.Name, asks));
            Assert.IsTrue(campaign.MayQuit());

            // The last day of a winter (this one is short) is kept beside the latest five.
            var last = Business.Calendar.DateOf(Business.Day);
            Business.Economy.Region.Season.Closes = Core.Seasons.DateRule.On(last.Month, last.Day);
            Business.OpenDay();
            Assert.IsNotNull(Business.SeasonEnded);
            yield return null;
            yield return Written(campaign, 8);
            Assert.AreEqual(("Winter 2031", SaveKind.SeasonEnd), (campaign.Latest.Name, campaign.Latest.Kind));
            Assert.AreEqual(6, campaign.Saves.Count);
            Assert.IsTrue(Business.ContinueToNextSeason());
            for (int day = 0; day < 6; day++)
            {
                Business.WaitADay();
                yield return null;
                yield return Written(campaign, 9 + day);
            }

            Assert.AreEqual((5, 1), (campaign.Saves.Count(s => s.Kind == SaveKind.Automatic), campaign.Saves.Count(s => s.Kind == SaveKind.SeasonEnd)));

            IEnumerator Written(Campaign c, int count)
            {
                yield return Wait.Until(() => started >= count && !c.HasUnsavedProgress);
                Assert.AreEqual(count, started);
                Assert.IsFalse(c.HasUnsavedProgress);
            }
        }

        [UnityTest]
        public IEnumerator Companies_StayApart_AlsoOneThatWasSentRound()
        {
            yield return Started(GameDifficulty.Easy);
            var campaign = Campaign;
            var easy = campaign.Save("Easy");
            yield return Good(easy);
            campaign.StartNew(new NewCompany { CompanyName = "Birch Holdings", ResortName = "Cold Brook", Difficulty = GameDifficulty.Hard });
            yield return Standing(campaign);
            campaign = Campaign;
            Business.Bank.Borrow(7_000);
            var hard = campaign.Save("Hard");
            yield return Good(hard);
            Assert.AreNotEqual(easy.Save.CompanyId, hard.Save.CompanyId, "the same name, but another company");

            var export = campaign.Export(easy.Save.Id);
            yield return Good(export);
            Assert.AreEqual(new[] { export.Path }, campaign.FilesToImport().ToArray());
            var import = campaign.Import(export.Path);
            yield return Good(import);
            Assert.AreEqual(3, campaign.Saves.Select(s => s.CompanyId).Distinct().Count());

            foreach (var (save, cash, resort, level) in new[] { (import.Save, 150_000_00L, "Birch Hill", GameDifficulty.Easy), (hard.Save, 37_000_00L, "Cold Brook", GameDifficulty.Hard), (easy.Save, 150_000_00L, "Birch Hill", GameDifficulty.Easy) })
            {
                campaign = Campaign;
                yield return Good(campaign.Load(save.Id));
                yield return Standing(campaign);
                var now = Campaign.Current;
                Assert.AreEqual((save.CompanyId, cash, resort, level), (now.CompanyId, now.CashCents, now.ResortName, now.Difficulty));
                Assert.AreEqual(CompanyEconomy.Of(level, SandboxOptions.Default, NewCompany.DefaultYear).WageDollars, Business.Economy.WageDollars);
                Assert.IsNull(Business.Funds.Ledger.Check());
                Assert.IsFalse(Campaign.HasUnsavedProgress);
            }
        }

        [UnityTest]
        public IEnumerator AnEarlierVersionsGame_HasNothingToLose_JustAfterItWasLoaded()
        {
            var import = _title.Import(Path.Combine(Application.dataPath, "_Project/Tests/EditMode/Saves/noon-v1.chairlift"));
            yield return Good(import);
            var load = _title.Load(import.Save.Id);
            bool? something = null;
            load.Finished += _ => something = Campaign.HasUnsavedProgress; // before it goes on
            yield return Standing(_title);
            Assert.IsTrue(load.Succeeded, load.Message);
            Assert.AreEqual(false, something);
        }

        [UnityTest]
        public IEnumerator ASaveThatFails_LosesNothing()
        {
            yield return Started();
            var campaign = Campaign;
            Directory.CreateDirectory(_folder);
            string saves = Path.Combine(_folder, "Saves");
            if (Directory.Exists(saves)) Directory.Delete(saves, true);
            File.WriteAllText(saves, "a file where the folder should be");
            var save = campaign.Save("Nowhere");
            yield return Done(save);
            Assert.AreEqual(SaveProblem.Disk, save.Problem);
            Assert.IsNotEmpty(save.Message);
            Assert.IsTrue(campaign.HasUnsavedProgress);

            SaveTask asked = null;
            campaign.QuitAsked += t => asked = t;
            Assert.IsFalse(campaign.MayQuit());
            yield return Wait.Until(() => asked != null);
            Assert.AreEqual(SaveProblem.Disk, asked?.Problem, "the player is asked");
            File.Delete(saves);
            yield return Good(campaign.Save("Somewhere"));
            Assert.IsFalse(campaign.HasUnsavedProgress);
        }

        [UnityTest]
        public IEnumerator ASpoiledSave_LeavesTheRunningGameAlone_AndOneThatCannotStandLeadsToTheTitle()
        {
            yield return Started();
            var campaign = Campaign;
            var save = campaign.Save("Whole");
            yield return Good(save);
            string file = Directory.GetFiles(Path.Combine(_folder, "Saves"), save.Save.Id + ".chairlift", SearchOption.AllDirectories).Single();
            byte[] whole = File.ReadAllBytes(file), broken = (byte[])whole.Clone();
            broken[broken.Length - 40] ^= 0x55;
            File.WriteAllBytes(file, broken);
            var load = campaign.Load(save.Save.Id);
            yield return Done(load);
            Assert.AreEqual(SaveProblem.Damaged, load.Problem);
            Assert.IsNull(campaign.Loading);
            Assert.AreSame(campaign, Campaign, "the same scene");
            Assert.IsNotNull(campaign.Current);
            Assert.IsTrue(Business.OpenDay(), "it goes on");

            // A game that is whole, but whose ground is another one: that shows only when it is put back.
            var other = new SaveStore(Path.Combine(_folder, "Saves"));
            File.WriteAllBytes(file, whole);
            var (summary, game) = other.Load(save.Save.Id);
            var company = CompanyFile.Read(game, summary.SchemaVersion);
            company.Resorts[0].Ground.Checksum++;
            var changed = other.Save(summary, null, CompanyFile.Write(company));
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("ground"));
            load = campaign.Load(changed.Id);
            yield return Done(load);
            Assert.AreEqual(SaveProblem.Failed, load.Problem);
            yield return Wait.Until(() => Campaign != null && Campaign.AtTitle);
            yield return null;
            Assert.IsTrue(Campaign.AtTitle);
            Assert.AreSame(load, Campaign.Loading, "the title can say what happened");
            Assert.IsNull(Campaign.Current);
        }
    }
}
