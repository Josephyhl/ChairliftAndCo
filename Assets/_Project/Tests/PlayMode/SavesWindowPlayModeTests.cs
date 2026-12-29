#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>The save browser (12B.5) in the title, with every kind and condition of made-up save.</summary>
    public partial class TitlePlayModeTests
    {
        IEnumerator OpenSaves(System.Action<SampleCampaign> before = null)
        {
            yield return Load(before);
            Click(Button("Load Game"));
            yield return null;
            Assert.IsInstanceOf<SavesWindow>(_title.Open);
        }

        string[] Rows() => Root.Query<SaveRow>().Build().Where(Showing).Select(r => r.Save.Name).ToArray();

        void Choose(string save) => Click(Root.Query<SaveRow>().Build().First(r => r.Save.Name == save));

        void Pill(string words) => Click(Root.Query<UnityEngine.UIElements.Button>(className: "pill").Build().First(b => Showing(b) && b.text == words));

        bool HasToast(string words) => Root.Query(className: "toast").Build().Any(t => ((string)t.userData).Contains(words));

        [UnityTest]
        public IEnumerator TheSaves_AreFilteredSortedAndToldApart()
        {
            yield return OpenSaves();
            Assert.AreEqual(_campaign.Saves.Count, Rows().Length);
            Assert.AreEqual(_campaign.Saves[0].Name, Rows()[0], "the latest is first");
            Assert.AreEqual(_campaign.Saves.Select(s => s.CompanyId).Distinct().Count(), Root.Query(className: "save__company").Build().Count());
            Pill("Automatic");
            CollectionAssert.AreEqual(new[] { "Morning" }, Rows());
            Pill("Season end");
            CollectionAssert.AreEqual(new[] { "Winter 2026–27" }, Rows());
            Pill("All");
            Pill("Progress");
            CollectionAssert.AreEqual(new[] { "From the future", "Winter 2026–27", "Morning", "Before the new quad", "Forty lifts", "Broken", "First snow" }, Rows());
            Pill("Name");
            CollectionAssert.AreEqual(new[] { "Before the new quad", "Morning", "Winter 2026–27", "Broken", "First snow", "Forty lifts", "From the future" }, Rows());

            // What cannot be loaded says why, and nothing happens.
            foreach (string bad in new[] { "Broken", "From the future" })
            {
                Choose(bad);
                Assert.IsNotNull(Button("Load this game").Blocked, bad);
                Click(Button("Load this game"));
                Assert.IsFalse(_title.Curtain.IsClosed);
            }

            Assert.IsTrue(Says("9.0.0"), "the version it needs");
            Choose("First snow");
            Click(Button("Recover the backup"));
            Assert.IsTrue(HasToast("Backup recovered"));
            Assert.IsNull(Button("Load this game").Blocked, "it can be loaded now");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator WhatCannotBeRead_ComesLast_AndIsNotTheFirstChoice()
        {
            yield return OpenSaves(c =>
            {
                var latest = c.Saves[0];
                (latest.Condition, latest.Name, latest.CompanyId, latest.CompanyName, latest.ResortName) = (SaveCondition.Damaged, "Unreadable save", null, null, null);
            });
            Assert.AreEqual("Unreadable save", Rows().Last());
            Assert.AreEqual(SaveCondition.Good, Root.Query<SaveRow>(className: "listrow--on").Build().Single().Save.Condition);
            Assert.IsNull(Button("Load this game").Blocked);

            Choose("Unreadable save");
            Click(Button("Export"));
            Assert.AreEqual(Button("Export").Blocked, Root.Query<Label>(className: "tip__text").Build().Single(Showing).text, "why not, said once");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator ASave_IsDeletedOnlyAfterAsking_RenamedExportedAndBroughtIn()
        {
            yield return OpenSaves();
            int all = _campaign.Saves.Count;
            Choose("Morning");
            Click(Button("Delete"));
            Assert.AreEqual(all, _campaign.Saves.Count, "it asks first");
            Click(Button("Keep it"));
            Assert.AreEqual(all, _campaign.Saves.Count);
            Click(Button("Delete"));
            Click(Button("Delete it"));
            Assert.AreEqual(all - 1, _campaign.Saves.Count);
            CollectionAssert.DoesNotContain(Rows(), "Morning");
            Assert.AreEqual(1, Root.Query(className: "listrow--on").Build().Count(), "another one is chosen");

            Choose("Before the new quad");
            Click(Button("Rename"));
            var words = Field(0);
            words.value = "  ";
            Assert.IsNotNull(Root.Q<QuestionBox>().Query<PuffButton>().Build().First(b => b.Query<Label>().Build().Any(l => l.text == "Rename")).Blocked);
            words.value = "吊椅之前";
            Click(Root.Q<QuestionBox>().Query<PuffButton>().Build().First(b => b.Query<Label>().Build().Any(l => l.text == "Rename")));
            CollectionAssert.Contains(Rows(), "吊椅之前");

            Click(Button("Export"));
            Assert.IsTrue(HasToast("Export complete"));
            _campaign.FailNext = SaveProblem.Disk;
            Click(Button("Export"));
            Assert.IsTrue(HasToast("Export failed"));

            _title.Open.Turn(1);
            yield return null;
            Click(Root.Query<ListRow>().Build().First(Showing));
            Assert.IsTrue(HasToast("Import complete"));
            Assert.AreEqual(0, _title.Open.Current, "back at the saves");
            Assert.AreEqual(all, _campaign.Saves.Count);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator WhileATaskRuns_NothingElseCanBeAsked_AndNoSuccessIsClaimed()
        {
            yield return OpenSaves(c => c.Hold = true);
            Choose("Morning");
            Click(Button("Export"));
            Assert.IsTrue(Says("Exporting…"));
            Assert.IsNotNull(Button("Delete").Blocked);
            Assert.IsNotNull(Button("Load this game").Blocked);
            Assert.IsFalse(HasToast("complete"), "not before it is done");
            _campaign.FinishTask();
            Assert.IsTrue(HasToast("Export complete"));
            Assert.IsNull(Button("Delete").Blocked);

            // A load that fails comes back to where it was asked for.
            Click(Button("Load this game"));
            Assert.IsTrue(_title.Curtain.IsClosed);
            yield return Until(() => _campaign.Loading != null);
            _campaign.FailNext = SaveProblem.Damaged;
            _campaign.FinishTask();
            Assert.IsFalse(_title.Curtain.IsClosed);
            Assert.IsInstanceOf<SavesWindow>(_title.Open);
            Assert.IsTrue(HasToast("Loading failed"));
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator ADoubleClickOnAFile_BringsItInOnce()
        {
            yield return OpenSaves(c => c.Hold = true);
            int all = _campaign.Saves.Count;
            _title.Open.Turn(1);
            yield return null;
            var file = Root.Query<ListRow>().Build().First(Showing);
            Click(file);
            Click(file);
            _campaign.FinishTask();
            _campaign.FinishTask();
            Assert.AreEqual(all + 1, _campaign.Saves.Count);
            Assert.IsTrue(HasToast("Import complete"));
            Assert.IsFalse(HasToast("Import failed"));
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator Pictures_AreReadWhenSeen_AndGivenBack()
        {
            var picture = new Texture2D(16, 9);
            byte[] bytes = picture.EncodeToPNG();
            Object.Destroy(picture);
            int read = 0;
            yield return OpenSaves(c =>
            {
                var playing = new SampleCampaign(false) { TakePicture = () => bytes };
                playing.Save("With a picture");
                c.TakePicture = null;
                _withPictures = playing;
            });
            Assert.AreEqual(0, Kept(), "none has a picture");
            _title.enabled = false;
            _withPictures.ReturnToTitle();
            _title.Campaign = _campaign = _withPictures;
            _title.enabled = true;
            yield return Wait.Until(() => _title.Context != null && !_title.Curtain.IsClosed);
            Click(Button("Load Game"));
            for (int i = 0; i < 20 && read == 0; i++)
            {
                yield return null;
                read = Kept();
            }

            Assert.AreEqual(1, read, "once for the list and the card together");
            Click(Button("Back"));
            yield return null;
            Assert.AreEqual(0, Kept(), "the memory is given back");
            Click(Button("Load Game"));
            for (int i = 0; i < 20 && Kept() == 0; i++) yield return null;
            yield return null;
            var shown = Root.Query<SavePicture>().Build().Where(p => p.style.backgroundImage.value.texture != null).ToList();
            Assert.AreEqual((1, 2), (Kept(), shown.Count), "and read again when it is opened again");
            Pill("Name");
            for (int i = 0; i < 5; i++) yield return null;
            Assert.AreEqual(2, Root.Query<SavePicture>().Build().Where(p => p.style.backgroundImage.value.texture != null).ToList().Count, "and there in another order too");
            yield return Leave();
        }

        SampleCampaign _withPictures;

        static int Kept() => Resources.FindObjectsOfTypeAll<Texture2D>().Count(t => t.name == "Picture of a save");

        [UnityTest]
        public IEnumerator WithNothingToShow_ItSaysWhy()
        {
            yield return OpenSaves(c =>
            {
                foreach (var save in c.Saves) c.Delete(save.Id);
                c.ReadingSaves = true;
            });
            Assert.IsTrue(Says("Reading your saves…"));
            _campaign.ReadingSaves = false;
            _title.Open.Refresh();
            Assert.IsTrue(Says("No saves yet"));
            Assert.IsNotNull(Button("Load this game").Blocked);
            yield return Leave();
        }
    }
}
#endif
