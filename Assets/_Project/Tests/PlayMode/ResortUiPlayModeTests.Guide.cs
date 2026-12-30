using System.Collections;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>The first session with the guide (Step 14.7), played with the buttons a new player has.</summary>
    public partial class ResortUiPlayModeTests
    {
        Button Named(string name)
        {
            var button = Root.Q<Button>(name);
            Assert.IsNotNull(button, "no button " + name);
            return button;
        }

        PuffButton BarButton(MainPanel panel) => Root.Q<MainBar>()[panel];

        [UnityTest, Timeout(300_000)]
        public IEnumerator TheFirstSteps_LeadThroughTheFirstDay_AndAreDoneByDoing()
        {
            yield return Load(b =>
            {
                b.Preseason = true;
                b.Funds.Settings.Region.Season.Opens = DateRuleOfNovember();
                b.FixedWeather = day => new DayWeather(-9, -4, snowCm: day >= 3 && day < 9 ? 14 : 0);
            }, covered: false);
            _ui.ShowWelcome();
            yield return Refreshed();
            Assert.IsFalse(_ui.Guide.IsOpen);
            Click(Named("welcome-guide"));
            yield return Refreshed();
            Assert.IsTrue(_ui.Guide.IsOpen);
            Assert.IsNull(Root.Query<Label>().Build().Where(l => Showing(l) && l.text == "Welcome to your mountain").FirstOrDefault(), "the welcome has gone");
            var beacon = Root.Q<Beacon>();

            void Is(FirstStep step) => Assert.AreEqual(step, _ui.Guide.Steps.Current);
            Is(FirstStep.LookAround);
            Assert.IsNotNull(beacon.Target, "the camera's buttons are pointed at");
            _ui.CameraController.Apply(new CameraInput { PanRightMeters = 200.0, ZoomFactor = 0.6 });
            yield return Refreshed();
            Is(FirstStep.MeetTheLift);
            Assert.IsNull(beacon.Target);
            Click(Named("guide-show"));
            yield return Refreshed();
            Is(FirstStep.LookAtLifts);
            Assert.IsNotNull(_ui.Context.Selection.Lift);
            var card = Root.Q<LiftCard>();
            Assert.IsTrue(card.IsOpen);
            Assert.IsFalse(card.worldBound.Overlaps(_ui.Guide.worldBound), $"the card {card.worldBound} leaves the guide {_ui.Guide.worldBound} in sight");
            Assert.Greater(card.worldBound.xMin, 0.5f * Root.worldBound.width, "cards stand at the right");
            Assert.Less(_ui.Guide.worldBound.xMax, 0.5f * Root.worldBound.width, "the guide at the left");

            // Everything the game is played with, one after the other: asked for, explained while it is open, and read.
            // The guns are off until the player turns them on (D127): done with the page's own buttons, here after a detour.
            IEnumerator TurnOnTheGuns()
            {
                Is(FirstStep.TurnOnTheSnowGuns);
                var mountain = Business.Operations;
                Assert.AreEqual(2, mountain.Snow.Trails.Count(t => t.Care.GunsAreOff), "as the game begins");
                Assert.IsTrue(Showing(Root.Q<SnowWindow>()), "the page stays open for it");
                Assert.AreSame(Root.Q<SnowWindow>().Depths, beacon.Target, "the ring is around the depths");
                Assert.IsTrue(Showing(Named("guide-pass")) && !Showing(Named("guide-read")), "to be done, not to be read");
                Root.Q<SnowWindow>().Work.On(mountain.Snow.Trails.Single(t => !t.Care.HasGuns));
                _ui.Open(MainPanel.Snow);
                yield return Refreshed();
                Is(FirstStep.TurnOnTheSnowGuns);
                Assert.AreSame(BarButton(MainPanel.Snow), beacon.Target);
                Click(Named("guide-show"));
                yield return Refreshed();
                Assert.IsTrue(Root.Q<SnowWindow>().Work.Of(mountain).Care.GunsAreOff, "it shows a trail that has guns");
                Press("50");
                Assert.AreEqual(1, mountain.Snow.Trails.Count(t => t.Care.Target == Core.Snow.SnowTarget.Standard));
                yield return Refreshed();
            }

            string Told() => string.Join(" ", _ui.Guide.Query<Label>().Build().Where(Showing).Select(l => l.text));
            var said = new System.Collections.Generic.HashSet<string>();
            foreach (var (step, panel) in new[] { (FirstStep.LookAtLifts, MainPanel.Lifts), (FirstStep.LookAtTrails, MainPanel.Trails), (FirstStep.LookAtBuildings, MainPanel.Buildings), (FirstStep.LookAtMoney, MainPanel.Money) })
            {
                Is(step);
                Assert.AreSame(BarButton(panel), beacon.Target, "the ring is around " + panel);
                Assert.IsFalse(Showing(Named("guide-read")));
                said.Add(Told());
                Click(BarButton(panel));
                yield return Refreshed();
                Is(step);
                Assert.IsNull(beacon.Target, "found");
                Assert.IsTrue(said.Add(Told()), "it tells what " + panel + " is for");
                Assert.IsFalse(Showing(Named("guide-pass")));
                if (panel == MainPanel.Lifts) Click(BarButton(panel)); // closing it is as good as "Got it"
                else Click(Named("guide-read"));
                yield return Refreshed();
            }

            Is(FirstStep.LookAtTheTrailsSnow);
            foreach (var step in new[] { FirstStep.LookAtTheTrailsSnow, FirstStep.LookAtSnowGuns, FirstStep.LookAtSnowcats, FirstStep.LookAtTheReservoir })
            {
                if (step == FirstStep.LookAtSnowcats) yield return TurnOnTheGuns();
                Is(step);
                var ring = (Button)beacon.Target;
                if (step == FirstStep.LookAtTheTrailsSnow) Assert.AreSame(BarButton(MainPanel.Snow), ring);
                else Assert.IsTrue(ring.ClassListContains("tab"), "the ring is around the page's tab in the open window");
                Assert.IsTrue(said.Add(Told()));
                if (step == FirstStep.LookAtSnowcats) Click(Named("guide-show")); // or be taken there
                else Click(ring);
                yield return Refreshed();
                Is(step);
                Assert.IsTrue(said.Add(Told()), "it tells what " + step + " is for");
                Assert.IsNull(beacon.Target);
                Click(Named("guide-read"));
                yield return Refreshed();
            }

            Assert.AreEqual(0, Business.Traffic.FacilityTool.Funds.Ledger.Entries.Count(e => e.Category == Core.Economy.LedgerCategory.Construction), "looking has cost nothing");
            Is(FirstStep.WaitForSnow);
            Assert.IsFalse(Showing(Root.Q<SnowWindow>()), "after the last page the mountain is in sight again");
            var open = (Button)beacon.Target;
            for (int day = 0; day < 16 && _ui.Guide.Steps.Current == FirstStep.WaitForSnow; day++)
            {
                Click(open);
                yield return Refreshed();
            }

            Is(FirstStep.OpenTheSeason);
            Assert.AreSame(open, beacon.Target, "the same button opens the season");
            Click(open);
            yield return Refreshed();
            Assert.AreEqual(DayPhase.Open, Business.Phase);
            Is(FirstStep.SetThePace);
            Click((Button)beacon.Target);
            yield return Refreshed();
            Is(FirstStep.MeetAGuest);
            while (Business.Phase == DayPhase.Open && !Business.Guests.Roster.Guests.Any(g => g.State == GuestState.Skiing)) Business.Traffic.AdvanceTicks(100);
            Click(Named("guide-show"));
            yield return Refreshed();
            Assert.IsNotNull(_ui.Context.Selection.Guest);
            Is(FirstStep.ReadTheEvening);
            _ui.Context.Selection.Clear();
            Business.RunDay();
            yield return Refreshed();
            Is(FirstStep.ReadTheEvening);
            Click(ButtonSaying("Plan first"));
            yield return Refreshed();
            Is(FirstStep.MakeItBetter);
            Business.Funds.Unlimited = true;
            Assert.IsTrue(_ui.Traffic.FacilityTool.TryUpgrade(_ui.Traffic.FacilityTool.Plan.Sites.First(s => s.Kind == FacilityKind.Lodge)), _ui.Traffic.FacilityTool.LastMessage);
            yield return Refreshed();
            Assert.IsFalse(_ui.Guide.IsOpen, "all done");
            Assert.IsNull(beacon.Target);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator TheFirstSteps_StayInSight_BesideAWindow_AlsoWithALargeInterface()
        {
            yield return Load();
            int before = _ui.Context.Options.Size;
            var settings = _ui.GetComponent<UIDocument>().panelSettings;
            var target = settings.targetTexture;
            var screen = new RenderTexture(1920, 1080, 24);
            settings.targetTexture = screen;
            try
            {
                foreach (int size in new[] { 100, 130 })
                {
                    _ui.Context.Options.Size = size;
                    _ui.OpenAt(MainPanel.Snow, SnowWindow.Overview);
                    yield return Refreshed();
                    var window = Root.Q<SnowWindow>();
                    float alone = window.worldBound.xMin;
                    _ui.BeginGuide();
                    yield return Refreshed();
                    Assert.Greater(_ui.Guide.worldBound.width, 100f);
                    Assert.IsFalse(window.worldBound.Overlaps(_ui.Guide.worldBound), $"at {size} %: the window {window.worldBound} leaves the guide {_ui.Guide.worldBound} in sight");
                    Assert.LessOrEqual(window.worldBound.xMax, Root.worldBound.xMax, "and stays on the screen");
                    _ui.Guide.End(false);
                    yield return Refreshed();
                    Assert.AreEqual(alone, window.worldBound.xMin, 0.5f, "back in the middle");
                    _ui.Open(MainPanel.Snow);
                }
            }
            finally
            {
                _ui.Context.Options.Size = before;
                settings.targetTexture = target;
                Object.Destroy(screen);
            }

            yield return Leave();
        }

        static Core.Seasons.DateRule DateRuleOfNovember() => Core.Seasons.DateRule.Nth(1, System.DayOfWeek.Sunday, 11);

        [UnityTest]
        public IEnumerator TheFirstSteps_CanBePassed_OrLeft_AndComeBackFromHowToPlay()
        {
            yield return Load();
            _ui.ShowWelcome();
            yield return Refreshed();
            Click(Named("welcome-alone"));
            yield return Refreshed();
            Assert.IsFalse(_ui.Guide.IsOpen, "who knows the way is left alone");
            _ui.BeginGuide();
            yield return Refreshed();
            var step = _ui.Guide.Steps.Current;
            Click(Named("guide-pass"));
            yield return Refreshed();
            Assert.Greater(_ui.Guide.Steps.Current, step);
            Click(Named("guide-end"));
            yield return Refreshed();
            Assert.IsFalse(_ui.Guide.IsOpen);
            _ui.BeginGuide();
            yield return Refreshed();
            Assert.IsTrue(_ui.Guide.IsOpen);
            for (int i = 0; i < FirstSteps.Count && _ui.Guide.IsOpen; i++)
            {
                Click(Named("guide-pass"));
                yield return null;
            }

            Assert.IsFalse(_ui.Guide.IsOpen, "passed all the way through");
            yield return Leave();
        }
    }
}
