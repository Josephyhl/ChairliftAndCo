#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Demo;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>What is heard in the game (14.6): whatever the player does is one sound and the right one, and the music goes with the time of day.</summary>
    public partial class ResortUiPlayModeTests
    {
        /// <summary>Does something, and compares what is heard of it. News count only where they are expected: the resort has some of its own.</summary>
        IEnumerator Hear(string what, System.Action act, params Cue[] expected)
        {
            yield return new WaitForSecondsRealtime(0.1f); // another moment than whatever came before
            var heard = new List<Cue>();
            void Note(Cue cue)
            {
                if (!Cues.IsNews(cue) || expected.Contains(cue)) heard.Add(cue);
            }

            _ui.Sound.Played += Note;
            act();
            yield return new WaitForSecondsRealtime(0.15f); // what trails behind belongs to it
            yield return null;
            _ui.Sound.Played -= Note;
            CollectionAssert.AreEqual(expected, heard, what + ": " + string.Join(", ", heard));
        }

        [UnityTest]
        public IEnumerator EveryKindOfButton_HasItsSound_AndOnlyOne()
        {
            yield return Load();
            var context = _ui.Context;
            Button Tile(string name) => Up<Button>(Root.Query<Label>(className: "tile__name").Build().Single(l => l.text == name));
            yield return Hear("a message", () => context.Say("Something good.", ToastKind.Good), Cue.Good);
            yield return Hear("a window", () => Click(Tile("Guests")), Cue.Open);
            yield return Hear("another page of it", () => Click(Root.Query<Button>(className: "tab").Build().Where(Showing).ElementAt(1)), Cue.Choose);
            yield return Hear("another window", () => Click(Tile("Money")), Cue.Open);
            yield return Hear("which is put away", () => Click(Tile("Money")), Cue.Close);
            yield return Hear("the trail panel", () => Click(Tile("Trails")), Cue.Open);
            yield return Hear("something switched on", () => Click(Find<Switch>("switch")), Cue.SwitchOn);
            yield return Hear("and off", () => Click(Find<Switch>("switch")), Cue.SwitchOff);
            yield return Hear("the tool put away with its key", () => context.Trails.Deactivate(), Cue.Close);

            yield return Hear("a building is picked", () => context.Selection.Select(context.Buildings.Restaurants.All.Single().Site), Cue.Pick);
            yield return Refreshed();
            Stepper Meals() => Root.Query<Stepper>().Build().Where(Showing).First();
            yield return Hear("more meals", () => Click(Meals().More), Cue.StepUp);
            yield return Hear("fewer meals", () => Click(Meals().Less), Cue.StepDown);
            LeaveCash(700);
            yield return Refreshed();
            Assert.IsNotNull(Meals().More.Blocked);
            yield return Hear("more than there is cash for", () => Click(Meals().More), Cue.Denied);

            yield return Hear("a question", () => context.Ask(new Question { Title = "Is it?", Yes = "It is" }), Cue.Question);
            yield return Refreshed();
            yield return Hear("answered with no", () => Click(Push("Keep it")), Cue.Close);
            yield return Leave();
        }

        [UnityTest, Timeout(300_000)]
        public IEnumerator WhatIsBuilt_Enlarged_AndTakenDown_IsHeard()
        {
            yield return Load();
            Business.Funds.Unlimited = true;
            var context = _ui.Context;
            int lifts = context.Lifts.Lifts.Count, trails = context.Trails.Network.Count;

            var lift = DemoResortPlan.FindLift("Meadow Double");
            _ui.Open(MainPanel.Lifts);
            context.Lifts.Preset = lift.Preset;
            yield return Refreshed();
            yield return Hear("the lower station", () => Place(context, lift.Lower), Cue.Point);
            yield return Hear("the upper station", () => Place(context, lift.Upper), Cue.Point);
            yield return Hear("taken back", () => context.Lifts.Undo(), Cue.Undo);
            yield return Hear("and set again", () => Place(context, lift.Upper), Cue.Point);
            yield return Refreshed();
            yield return Hear("a new lift", () => Click(Find<PuffButton>("build__go")), Cue.BuildLift);
            var chair = context.Lifts.Lifts.Lifts.Last();
            Assert.AreEqual(lifts + 1, context.Lifts.Lifts.Count);

            var run = DemoResortPlan.FindTrail("Meadow");
            _ui.Open(MainPanel.Trails);
            context.Trails.SetWidth(run.WidthMeters - TrailDrawingTool.WidthStepMeters);
            yield return Refreshed();
            foreach (int i in new[] { 0, 3, 6, 8, 11, run.Points.Count - 1 }) yield return Hear("point " + i, () => Draw(context, run.Points[i]), Cue.Point);
            yield return Hear("wider", () => context.Trails.SetWidth(run.WidthMeters), Cue.Turn);
            yield return Hear("the last point taken back", () => context.Trails.Undo(), Cue.Undo);
            yield return Hear("and set again", () => Draw(context, run.Points[run.Points.Count - 1]), Cue.Point);
            yield return Refreshed();
            Assert.IsNull(Find<PuffButton>("build__go").Blocked);
            yield return Hear("a new trail", () => Click(Find<PuffButton>("build__go")), Cue.BuildTrail);
            var trail = context.Trails.Network.Trails.Last();
            Assert.AreEqual(trails + 1, context.Trails.Network.Count);

            var tool = context.Buildings;
            _ui.Open(MainPanel.Buildings);
            tool.Draft.SetKind(FacilityKind.RentalShop);
            yield return Hear("turned", () => tool.Rotate(1), Cue.Turn);
            tool.Rotate(-1);
            var spot = (from north in Enumerable.Range(33, 16) from east in Enumerable.Range(127, 20) select new MapPoint(10.0 * east, 10.0 * north)).First(p => !tool.Check(tool.Draft.At(p)).HasErrors);
            yield return Refreshed();
            yield return Hear("a new building", () => Put(context, spot), Cue.BuildBuilding);
            var shop = tool.Plan.Sites.Last();
            Assert.AreEqual(FacilityKind.RentalShop, shop.Kind);
            yield return Hear("another in the same place", () => Put(context, spot), Cue.Denied);
            yield return Hear("the shop is picked", () => context.Selection.Select(shop), Cue.Pick);
            yield return Refreshed();
            yield return Hear("and grows", () => Click(ButtonSaying(Funds.Format(tool.UpgradeOf(shop).CostDollars))), Cue.Upgrade);
            yield return Refreshed();
            yield return Hear("to be sold?", () => Click(ButtonSaying("Sell")), Cue.Question);
            yield return Refreshed();
            yield return Hear("it is", () => Click(Root.Q<QuestionBox>().Query<PuffButton>().Build().Last()), Cue.Money);

            context.Selection.Select(trail);
            yield return Refreshed();
            Click(Push("Remove"));
            yield return Refreshed();
            yield return Hear("the trail is given up", () => Click(Root.Q<QuestionBox>().Query<PuffButton>().Build().Last()), Cue.Remove);
            context.Selection.Select(chair);
            yield return Refreshed();
            Click(Push("Remove"));
            yield return Refreshed();
            yield return Hear("the lift is taken down", () => Click(Root.Q<QuestionBox>().Query<PuffButton>().Build().Last()), Cue.Remove);
            Assert.AreEqual((lifts, trails), (context.Lifts.Lifts.Count, context.Trails.Network.Count));
            yield return Leave();
        }

        static void Draw(UiContext context, MapPoint point) => Tap(OnScreen(context, point), f => context.Trails.Step(f));
        static void Put(UiContext context, MapPoint point) => Tap(OnScreen(context, point), f => context.Buildings.Step(f));

        /// <summary>A click of the mouse.</summary>
        static void Tap(Vector2 at, System.Action<PointerFrame> step)
        {
            PointerFrame over = PointerFrame.At(at), down = over, up = over;
            (down.PrimaryPressed, up.PrimaryReleased) = (true, true);
            step(over);
            step(down);
            step(up);
        }

        [UnityTest, Timeout(300_000)]
        public IEnumerator TheDay_HasItsTunes_AndTheMusicGoesWithIt()
        {
            yield return Load();
            var sound = _ui.Sound;
            Assert.IsNull(sound.Piece, "nothing is played behind the curtain");
            yield return Wait.Until(() => sound.Piece != null, 10f);
            Assert.AreEqual(Mood.Planning, sound.Mood);
            var plans = sound.Piece;
            CollectionAssert.Contains(sound.Bank.Of(Mood.Planning), plans);
            float usual = Mathf.Pow(SoundOptions.UsualMusic / 100f, 2f);
            Assert.AreEqual(usual, sound.MusicGain, 0.001f);
            var music = sound.GetComponents<AudioSource>().Single(s => s.clip == sound.Piece);
            Assert.IsTrue(music.isPlaying);

            yield return Hear("the lifts start", () => Click(ButtonSaying("Open the resort")), Cue.DayOpen);
            Assert.AreEqual(Mood.Day, sound.Mood);
            Assert.Less(sound.MusicGain, 0.6f * usual, "the music makes room for the tune");
            PuffButton Clock(int button) => Find<VisualElement>("status__time").Query<PuffButton>().Build().ElementAt(button);
            yield return Hear("time stands still", () => Click(Clock(0)), Cue.Pause);
            yield return Hear("and goes on", () => Click(Clock(0)), Cue.Resume);
            for (int i = 0; i < 4; i++) yield return Hear("speed " + (i + 1), () => Click(Clock(i + 1)), Cue.Speed1 + i);
            yield return Wait.Until(() => sound.Piece != null && sound.Piece != plans && sound.MusicGain > 0.999f * usual, 15f);
            CollectionAssert.Contains(sound.Bank.Of(Mood.Day), sound.Piece, "the day's own music follows");
            Assert.AreEqual((sound.Piece, true), (music.clip, music.isPlaying));
            Assert.AreEqual(usual, sound.MusicGain, 0.001f, "as loud as ever");

            var heard = new List<Cue>();
            sound.Played += heard.Add;
            yield return RunTheDay();
            CollectionAssert.Contains(heard, Business.LastDay.Report.OperatingProfitCents < 0 ? Cue.DayBad : Cue.DayGood, string.Join(", ", heard));
            Assert.AreEqual(1, heard.Count(Cues.IsTune), string.Join(", ", heard));
            Assert.AreEqual(Mood.Planning, sound.Mood, "the lifts stand and it is still light: time for plans");
            Business.PassNight(Business.Operations.Hours + 3.0);
            yield return null;
            Assert.AreEqual(Mood.Night, sound.Mood, "at " + Business.Hour);
            yield return Hear("a new day", () => Click(Root.Q<PuffButton>("skip-night")), Cue.Morning);
            Assert.AreEqual(Mood.Planning, sound.Mood);

            // The ways to be quicker (D120): a day let go by has the tune of its morning and not that of a lost day; skipping is the highest speed.
            yield return new WaitForSecondsRealtime(10.5f); // mornings are not rung in more often than that
            yield return Hear("a day let go by", () => Click(Root.Q<PuffButton>("skip-night")), Cue.Morning);
            Assert.AreEqual(DayClosure.ByChoice, Business.LastDay.Closure);
            yield return Hear("the lifts start again", () => Click(ButtonSaying("Open the resort")), Cue.DayOpen);
            yield return Hear("the rest of the day is skipped", () => Click(Root.Q<PuffButton>("skip-to-evening")), Cue.Speed4);
            yield return Leave();
        }
    }

    public partial class TitlePlayModeTests
    {
        [UnityTest]
        public IEnumerator TheTitle_HasAPieceOfItsOwn_AndTheFirstNotesOfAGameOutliveIt()
        {
            yield return Load(c => c.Hold = true);
            var sound = _title.Sound;
            yield return Wait.Until(() => sound.Piece != null, 5f);
            CollectionAssert.Contains(sound.Bank.Of(Mood.Title), sound.Piece);
            var heard = new List<Cue>();
            sound.Played += heard.Add;
            Click(Button("Continue"));
            yield return Until(() => _campaign.Loading != null);
            CollectionAssert.AreEqual(new[] { Cue.Start }, heard);
            yield return Until(() => sound.Piece == null); // the curtain is closed
            yield return Leave();
            var start = GameObject.Find("Sound of " + Cue.Start);
            Assert.IsNotNull(start, "it is heard on in the next scene");
            Assert.IsTrue(start.GetComponent<AudioSource>().isPlaying);
            Object.Destroy(start);
        }
    }
}
#endif
