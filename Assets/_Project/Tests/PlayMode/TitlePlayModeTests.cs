#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Showcase;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>
    /// The title (12B.1, 12B.2) with made-up saves: what it offers with and without a save, the mountain behind it, which is nobody's game, and
    /// that nothing of it is left when it is gone.
    /// </summary>
    public partial class TitlePlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Title.unity";

        TitleScreen _title;
        SampleCampaign _campaign;

        /// <param name="before">What to change in the made-up saves before the title shows them.</param>
        IEnumerator Load(System.Action<SampleCampaign> before = null, bool still = true)
        {
            PlayerPrefs.SetInt("title.moving", still ? 0 : 1);
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            while (!load.isDone) yield return null;
            _title = Object.FindAnyObjectByType<TitleScreen>();
            _campaign = new SampleCampaign();
            before?.Invoke(_campaign);
            _title.Campaign = _campaign;
            _title.enabled = false; // it may have begun with saves of its own
            _title.enabled = true;
            for (int frame = 0; frame < 600 && (_title.Context == null || !_title.Showcase.Ready || _title.Curtain.IsClosed); frame++) yield return null;
            Assert.IsTrue(_title.Showcase.Ready, "the mountain stands");
            Assert.IsFalse(_title.Curtain.IsClosed, "the curtain opens when it does");
        }

        [TearDown]
        public void Forget() => PlayerPrefs.DeleteKey("title.moving");

        static IEnumerator Leave()
        {
            var scene = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("After the title " + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(scene);
            yield return null;
        }

        VisualElement Root => _title.GetComponent<UIDocument>().rootVisualElement;

        static bool Showing(VisualElement e)
        {
            for (var at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }

        /// <summary>The button with these words that shows, or null.</summary>
        PuffButton Button(string words) => Root.Query<PuffButton>().Build().Where(b => Showing(b) && b.Query<Label>().Build().Any(l => l.text == words)).FirstOrDefault();

        /// <summary>What is behind the curtain begins when it is closed.</summary>
        static IEnumerator Until(System.Func<bool> done)
        {
            for (int i = 0; i < 300 && !done(); i++) yield return null;
            Assert.IsTrue(done());
        }

        static void Click(VisualElement e)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = e;
            e.SendEvent(submit);
        }

        [UnityTest]
        public IEnumerator WithASave_ContinueComesFirst_AndSaysWhichOne_AndLoadsIt()
        {
            yield return Load(c => c.Hold = true);
            var go = Button("Continue");
            Assert.IsNotNull(go);
            Assert.AreSame(Palette.Green, go.Tone);
            Assert.AreSame(Palette.Night, Button("New Game").Tone);
            Assert.IsTrue(go.Query<Label>().Build().Any(l => l.text.Contains(_campaign.Latest.ResortName)), "the save it goes on with");
            Click(go);
            yield return Until(() => _campaign.Loading != null);
            Assert.IsTrue(_title.Curtain.IsClosed, "the curtain is closed while it loads");
            _campaign.FailNext = SaveProblem.Damaged;
            _campaign.FinishTask();
            yield return null;
            Assert.IsFalse(_title.Curtain.IsClosed, "a load that failed leaves the title as it was");
            Assert.IsNotNull(Root.Q(className: "toast"), "and says so");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator WithoutSaves_ANewGameComesFirst()
        {
            yield return Load(c => { foreach (var save in c.Saves) c.Delete(save.Id); });
            Assert.IsNull(Button("Continue"));
            Assert.AreSame(Palette.Green, Button("New Game").Tone);
            Click(Button("Quit"));
            Assert.IsTrue(_campaign.HasQuit);
            yield return Leave();
        }

        TextField Field(int index) => Root.Query<TextField>().Build().Where(Showing).ElementAt(index);

        bool Says(string words) => Root.Query<Label>().Build().Any(l => Showing(l) && l.text.Contains(words));

        [UnityTest]
        public IEnumerator ANewGame_StartsOnlyWithTheLastButton_WithWhatWasChosen()
        {
            yield return Load();
            Click(Button("New Game"));
            yield return null;
            Assert.IsInstanceOf<NewGameWindow>(_title.Open);
            var next = Button("Choose the difficulty");
            Assert.AreEqual("The resort needs a name.", next.Blocked);
            Click(next);
            Assert.IsNotNull(Button("Choose the difficulty"), "nothing happens without a name");

            Field(1).value = new string('x', NewCompany.LongestName + 1);
            _title.Open.Refresh();
            Assert.IsNotNull(next.Blocked, "too long");
            Field(1).value = "  雪山度假村 ";
            _title.Open.Refresh();
            Assert.IsNull(next.Blocked);
            foreach (string line in WorldRegion.All[0].StartsWith) Assert.IsTrue(Says(line), line);
            Click(next);
            yield return null;

            // Every figure of every level is the preset's own.
            foreach (var preset in DifficultyPreset.All)
            {
                Assert.IsTrue(Says(preset.Name), preset.Name);
                Assert.IsTrue(Says(preset.About), preset.About);
                if (!preset.UnlimitedCash) Assert.IsTrue(Says(Kit.Dollars(100 * preset.StartingCashDollars)));
            }

            var cards = Root.Query<BuildCard>().Build().Where(Showing).ToList();
            Assert.AreEqual(DifficultyPreset.All.Count, cards.Count);
            Assert.IsTrue(cards[(int)GameDifficulty.Normal].Selected, "Normal is offered first");
            Click(cards[(int)GameDifficulty.Sandbox]);
            Assert.IsTrue(cards[(int)GameDifficulty.Sandbox].Selected);
            Assert.IsFalse(cards[(int)GameDifficulty.Normal].Selected);
            Assert.IsTrue(Says("Storms close the resort"), "the sandbox leaves something to choose");
            Assert.IsFalse(_campaign.Started != null, "looking around starts nothing");

            Click(Button("Start the game"));
            Assert.IsTrue(_title.Curtain.IsClosed);
            yield return Until(() => _campaign.Started != null);
            Assert.AreEqual("雪山度假村", _campaign.Started.ResortName);
            Assert.AreEqual(GameDifficulty.Sandbox, _campaign.Started.Difficulty);
            Assert.AreEqual(NewCompany.DefaultYear, _campaign.Started.Year);
            Assert.IsTrue(_title.Curtain.IsClosed);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator Back_GoesFromTheDifficultyToTheNames_AndThenToTheMenu()
        {
            yield return Load();
            Click(Button("New Game"));
            yield return null;
            Field(1).value = "Birch Hill";
            _title.Open.Refresh();
            Click(Button("Choose the difficulty"));
            Click(Button("Back"));
            Assert.AreEqual(0, _title.Open.Current);
            Assert.AreEqual("Birch Hill", Field(1).value, "nothing typed is lost");
            Click(Button("Back"));
            Assert.IsNull(_title.Open);
            Assert.IsNull(_campaign.Started);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator TheMountainBehindIt_IsNobodysGame_AndLeavesNothingBehind()
        {
            yield return Load(still: false);
            Assert.IsNull(Object.FindAnyObjectByType<ResortBusiness>());
            Assert.IsNull(Object.FindAnyObjectByType<GuestTraffic>());
            Assert.IsNull(Object.FindAnyObjectByType<ResortUi>());
            Assert.IsNull(Object.FindAnyObjectByType<BusinessPanel>());
            Assert.IsNull(Object.FindAnyObjectByType<TerrainInspectionPanel>());
            Assert.IsTrue(UiFocus.IsTyping, "no key starts a tool");

            // Every picture comes up, and the camera moves in it.
            var show = _title.Showcase;
            for (int i = 0; i < ShowcaseShot.All.Length; i++)
            {
                Assert.AreEqual(i, show.Shot);
                var at = show.View.transform.position;
                show.Step(3f);
                Assert.AreNotEqual(at, show.View.transform.position);
                for (float t = 3f; t < ShowcaseShot.All[i].Seconds; t += 0.5f) show.Step(0.5f);
                yield return null;
            }

            // Held still it is the first picture and stays so.
            _title.Context.Options.MovingBackground = false;
            yield return null;
            yield return null;
            var still = show.View.transform.position;
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(0, show.Shot);
            Assert.AreEqual(still, show.View.transform.position);

            yield return Leave();
            Assert.IsNull(Object.FindAnyObjectByType<ChairliftCo.Runtime.Terrain.TerrainView>());
            Assert.IsNull(UiFocus.Covers);
            Assert.IsFalse(UiFocus.IsTyping, "the keys are free again");
            Assert.AreEqual(0, Resources.FindObjectsOfTypeAll<PanelSettings>().Count(p => p.name.EndsWith("(Clone)")), "its copy of the panel is gone");
        }
    }
}
#endif
