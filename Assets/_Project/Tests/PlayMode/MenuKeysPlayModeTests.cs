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
    /// <summary>The menus without a mouse (12B.10): the ring walks over what can be pressed and nothing behind it, and no danger is one key away.</summary>
    public partial class TitlePlayModeTests
    {
        void Move(NavigationMoveEvent.Direction way)
        {
            using var move = NavigationMoveEvent.GetPooled(way);
            move.target = Root.focusController.focusedElement as VisualElement ?? Root;
            Root.SendEvent(move);
        }

        VisualElement Ringed => Root.focusController.focusedElement as VisualElement;

        [UnityTest]
        public IEnumerator TheKeys_WalkOverWhatIsOnTop_AndNothingElse()
        {
            yield return Load();
            Move(NavigationMoveEvent.Direction.Down);
            Assert.AreSame(Button("Continue"), Ringed);
            Assert.IsTrue(Root.ClassListContains("ui--keys"), "the ring can be seen");
            Move(NavigationMoveEvent.Direction.Down);
            Assert.AreSame(Button("New Game"), Ringed);
            Move(NavigationMoveEvent.Direction.Down);
            var opener = Button("Load Game");
            Assert.AreSame(opener, Ringed);
            Click(opener);
            yield return null;

            // Every place that Tab reaches is in the window, and it comes around.
            var seen = new System.Collections.Generic.HashSet<VisualElement>();
            for (int i = 0; i < 60; i++)
            {
                Move(NavigationMoveEvent.Direction.Next);
                yield return null;
                Assert.IsTrue(_title.Open.Contains(Ringed), "outside of the window: " + Ringed);
                if (!seen.Add(Ringed)) break;
            }

            Assert.IsTrue(seen.OfType<SaveRow>().Count() == _campaign.Saves.Count, "every save can be reached");
            Assert.IsTrue(seen.Contains(Button("Load this game")) && seen.Contains(Button("Delete")) && seen.Contains(Button("Back")));

            // In front of a question only its answers, and the harmless one first.
            Assert.IsNotNull(Ringed);
            Click(Button("Delete"));
            Assert.IsNull(Ringed, "Enter does not press again what asked");
            yield return null;
            Move(NavigationMoveEvent.Direction.Next);
            Assert.AreSame(Button("Keep it"), Ringed);
            Root.Q<QuestionBox>().Enter();
            Assert.IsTrue(Root.Q<QuestionBox>().IsOpen, "Enter alone deletes nothing");
            Click(Ringed);
            Assert.AreEqual(7, _campaign.Saves.Count);
            Click(Button("Back"));
            Assert.AreSame(opener, Ringed, "back where it came from");
            _campaign.Hold = true;
            Click(Button("Continue"));
            Assert.IsNull(Ringed, "nothing behind the curtain has the keys");
            yield return Until(() => _campaign.Loading != null);
            var first = _campaign.Loading;
            _title.Load(_campaign.Latest);
            for (int i = 0; i < 40; i++) yield return null;
            Assert.AreSame(first, _campaign.Loading, "one at a time");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator EveryPaleButton_SaysWhy()
        {
            yield return Load(c => c.ReadingSaves = false);
            for (int window = 0; window < 3; window++)
            {
                _title.Show(window);
                yield return null;
                foreach (var button in Root.Query<PuffButton>().Build().Where(b => Showing(b) && !b.enabledInHierarchy).ToList())
                    Assert.IsNotNull(button.Blocked, "a dead button without a reason in window " + window);
            }

            yield return Leave();
        }
    }
}
#endif
