#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>The menu in the game (12B.6, 12B.7) with made-up saves: saving, leaving with something to lose, time, and the pictures.</summary>
    public partial class ResortUiPlayModeTests
    {
        SampleCampaign _campaign;

        IEnumerator LoadWithSaves()
        {
            _campaign = new SampleCampaign(false);
            yield return Load(b => Object.FindAnyObjectByType<ResortUi>().Campaign = _campaign);
            for (int i = 0; i < 120 && _ui.Menus.Curtain.IsSeen; i++) yield return null;
            Assert.IsFalse(_ui.Menus.Curtain.IsClosed, "the curtain opens by itself");
        }

        /// <summary>The button with exactly these words.</summary>
        PuffButton Push(string words) => Root.Query<PuffButton>().Build().First(b => Showing(b) && b.Query<Label>().Build().Any(l => l.text == words));

        bool Toasted(string words) => Root.Query(className: "toast").Build().Any(t => ((string)t.userData).Contains(words));

        IEnumerator Closed()
        {
            for (int i = 0; i < 300 && _ui.Menus.Curtain.IsClosed && !_campaign.AtTitle && !_campaign.HasQuit; i++) yield return null;
        }

        [UnityTest]
        public IEnumerator Saving_MakesANewSaveOrReplacesOne_WhileTimeStandsStill()
        {
            yield return LoadWithSaves();
            Click(ButtonSaying("Open the resort"));
            var clock = _ui.Traffic.Clock;
            Assert.IsFalse(clock.IsPaused);
            _ui.Open(MainPanel.Menu);
            Assert.IsTrue(clock.IsPaused);
            Click(ButtonSaying("Save Game"));
            yield return Refreshed();
            Assert.AreEqual((MainPanel.SaveGame, true), (_ui.Current, clock.IsPaused));

            int all = _campaign.Saves.Count;
            var name = Find<TextField>("field");
            name.value = " ";
            yield return Refreshed();
            Assert.IsNotNull(Push("Save").Blocked);
            name.value = "开业第一天";
            yield return Refreshed();
            _campaign.Hold = true;
            Click(Push("Save"));
            Assert.IsFalse(Toasted("Game saved"), "not before it is done");
            Assert.AreEqual(MainPanel.SaveGame, _ui.Current);
            _campaign.FinishTask();
            _campaign.Hold = false;
            Assert.IsTrue(Toasted("Game saved: 开业第一天"));
            Assert.AreEqual((all + 1, MainPanel.Menu, true), (_campaign.Saves.Count, _ui.Current, clock.IsPaused));
            var made = _campaign.Saves[0];
            Assert.IsTrue(made.HasPicture);
            var picture = new Texture2D(2, 2);
            byte[] bytes = _campaign.PictureOf(made.Id);
            Assert.IsTrue(picture.LoadImage(bytes));
            Assert.AreEqual((GamePicture.Width, GamePicture.Height), (picture.width, picture.height));
            Assert.Less(bytes.Length, 512 * 1024);
            Assert.Greater(picture.GetPixels32().Select(p => p.r / 16).Distinct().Count(), 4, "there is something on it");
            Object.Destroy(picture);
            Assert.IsNull(_ui.Context.View.targetTexture, "the camera draws to the screen again");

            // In place of another one only after asking.
            _ui.Open(MainPanel.SaveGame);
            yield return Refreshed();
            Click(Root.Query<SaveRow>().Build().First(r => Showing(r) && r.Save.Name == "Before the new quad"));
            Click(ButtonSaying("Replace it"));
            var before = _campaign.Saves.First(s => s.Name == "Before the new quad").SavedAtUtc;
            Assert.IsTrue(Root.Q<QuestionBox>().IsOpen);
            Click(Root.Q<QuestionBox>().Query<PuffButton>().Build().Last());
            Assert.AreEqual(all + 1, _campaign.Saves.Count);
            Assert.Greater(_campaign.Saves.First(s => s.Name == "Before the new quad").SavedAtUtc, before);

            yield return null; // what shows is known only after a frame
            Click(ButtonSaying("Resume"));
            yield return null;
            Assert.AreEqual((MainPanel.None, false), (_ui.Current, clock.IsPaused), "time goes on as before");

            // A pause of the player's outlives the menus.
            Click(Find<VisualElement>("status__time").Query<PuffButton>().Build().First());
            _ui.Open(MainPanel.Menu);
            _ui.Open(MainPanel.LoadGame);
            yield return Refreshed();
            Click(Push("Back")); // not the "Backup found" of a save
            yield return null;
            Click(ButtonSaying("Resume"));
            yield return null;
            Assert.IsTrue(clock.IsPaused);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator Menu_AsksOnceWhenItOpens_WhetherSomethingWouldBeLost()
        {
            yield return LoadWithSaves();
            bool Says(string words) => _ui.Menus.Windows[MainPanel.Menu].Query<Label>().Build().Any(l => l.text.StartsWith(words));
            _ui.Open(MainPanel.Menu);
            yield return Refreshed();
            Assert.IsTrue(Says("What happened since is not saved yet."));
            _campaign.HasUnsavedProgress = false;
            yield return Refreshed();
            Assert.IsTrue(Says("What happened since is not saved yet."), "comparing the whole game is not for every refresh");
            _ui.Open(MainPanel.Settings);
            _ui.Open(MainPanel.Menu);
            Assert.IsTrue(Says("Nothing has happened since."));
            _campaign.HasUnsavedProgress = true;
            _campaign.Rename(_campaign.Saves[0].Id, "Another name");
            yield return Refreshed();
            Assert.IsTrue(Says("What happened since is not saved yet."), "the saves have changed");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator Leaving_AsksWhenSomethingWouldBeLost_AndSavesFirst()
        {
            yield return LoadWithSaves();
            var asked = Root.Q<QuestionBox>();
            _ui.Open(MainPanel.Menu);
            Click(ButtonSaying("Return to Main Menu"));
            Assert.IsTrue(asked.IsOpen);
            Click(ButtonSaying("Cancel"));
            yield return null;
            Assert.AreEqual((false, false, MainPanel.Menu), (asked.IsOpen, _campaign.AtTitle, _ui.Current));

            // The save fails: nothing is left behind.
            int all = _campaign.Saves.Count;
            Click(ButtonSaying("Return to Main Menu"));
            _campaign.FailNext = SaveProblem.Disk;
            Click(ButtonSaying("Save and exit"));
            for (int i = 0; i < 300 && !Toasted("Save failed"); i++) yield return null;
            Assert.IsTrue(Toasted("Save failed"));
            Assert.AreEqual((false, false, all), (_campaign.AtTitle, _ui.Menus.Curtain.IsClosed, _campaign.Saves.Count));

            // It works: saved, then left. Enter answers, but not the same press that asked.
            Click(ButtonSaying("Return to Main Menu"));
            asked.Enter();
            Assert.IsTrue(asked.IsOpen);
            yield return null;
            asked.Enter();
            Assert.IsFalse(asked.IsOpen);
            yield return Closed();
            Assert.AreEqual((true, all + 1), (_campaign.AtTitle, _campaign.Saves.Count));
            Assert.IsTrue(_ui.Menus.Curtain.IsClosed, "until the title is there");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator SavingBeforeLoading_NeverPushesOutTheSaveThatIsLoaded()
        {
            yield return LoadWithSaves();
            var morning = _campaign.Saves.First(s => s.Kind == SaveKind.Automatic && s.CompanyId == _campaign.Current.CompanyId);
            foreach (var save in new[] { morning, _campaign.Saves.First(s => s.Kind == SaveKind.Manual && s.Condition == SaveCondition.Good) })
            {
                _ui.Open(MainPanel.Menu);
                _ui.Open(MainPanel.LoadGame);
                yield return Refreshed();
                Click(Root.Query<SaveRow>().Build().First(r => Showing(r) && r.Save.Id == save.Id));
                Click(ButtonSaying("Load this game"));
                Click(ButtonSaying("Save and load"));
                int all = _campaign.Saves.Count;
                for (int i = 0; i < 300 && _campaign.Saves.Count == all; i++) yield return null;
                Assert.AreEqual(save == morning ? SaveKind.Manual : SaveKind.Automatic, _campaign.Saves[0].Kind, "only so many automatic saves are kept");
                for (int i = 0; i < 10; i++) yield return null; // it loads behind the curtain
                _ui.Menus.Curtain.Open(); // no scene comes after a made-up load
                _campaign.HasUnsavedProgress = true;
            }

            yield return Leave();
        }

        [UnityTest]
        public IEnumerator Quitting_NeedsNoQuestionWithNothingToLose_AndTheWindowAsksToo()
        {
            yield return LoadWithSaves();
            var asked = Root.Q<QuestionBox>();
            _campaign.CloseWindow();
            Assert.IsTrue(asked.IsOpen, "the window was closed with something to lose");
            Click(ButtonSaying("Cancel"));
            Assert.IsFalse(_campaign.HasQuit);

            // Another save: a load that fails leaves the game as it was.
            _ui.Open(MainPanel.LoadGame);
            yield return Refreshed();
            Click(ButtonSaying("Load this game"));
            Click(ButtonSaying("Load without saving"));
            _campaign.FailNext = SaveProblem.Damaged;
            for (int i = 0; i < 300 && !Toasted("Loading failed"); i++) yield return null;
            Assert.IsTrue(Toasted("Loading failed"));
            Assert.IsFalse(_ui.Menus.Curtain.IsClosed);
            Assert.AreEqual(MainPanel.LoadGame, _ui.Current);

            _campaign.HasUnsavedProgress = false;
            _ui.Open(MainPanel.Menu);
            yield return Refreshed();
            Click(ButtonSaying("Quit Game"));
            Assert.AreEqual((false, true), (asked.IsOpen, _campaign.HasQuit));
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator AnAutomaticSave_IsASmallSign_AndLoudOnlyWhenItFails()
        {
            yield return LoadWithSaves();
            var sign = Root.Q<SaveSign>();
            Assert.IsFalse(Showing(sign));
            _campaign.Hold = true;
            _campaign.SaveAutomatically();
            Assert.IsTrue(Showing(sign));
            Assert.AreEqual("Saving…", sign.Q<Label>().text);
            _campaign.FinishTask();
            Assert.AreEqual("Saved", sign.Q<Label>().text);
            Assert.AreEqual(0, Root.Query(className: "toast").Build().Count(), "no word about it");
            _campaign.SaveAutomatically();
            _campaign.FailNext = SaveProblem.Disk;
            _campaign.FinishTask();
            Assert.IsTrue(Toasted("Save failed"));
            Assert.AreEqual(MainPanel.None, _ui.Current);

            // Nothing of it is left when the interface goes.
            _ui.enabled = false;
            Assert.IsNull(_campaign.TakePicture);
            _ui.enabled = true;
            yield return Refreshed();
            yield return Leave();
        }
    }
}
#endif
