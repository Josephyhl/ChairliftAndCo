using System;
using System.Collections;
using System.Linq;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    // The snow in the interface (M10).
    public partial class ResortUiPlayModeTests
    {
        /// <summary>Plenty of snow before the season and frost from then on.</summary>
        static void Snowy(ResortBusiness business) => business.FixedWeather = day => day < 1 ? new DayWeather(-8, -3, snowCm: 12) : new DayWeather(-9, -4);

        /// <summary>Clicks the last button with exactly this on it: what a window says comes after the bar below it.</summary>
        void Press(string text)
        {
            var button = Root.Query<TextElement>().Build().Where(l => l.text == text && Showing(l)).Select(l => l as Button ?? Up<Button>(l)).LastOrDefault(b => b != null);
            Assert.IsNotNull(button, "no button says " + text);
            Click(button);
        }

        [UnityTest]
        public IEnumerator TheSnow_IsOnTheMap_AndOnTheTrailsCard()
        {
            yield return Load(Snowy, covered: false);
            var context = _ui.Context;
            var snow = context.Operations.Snow;
            Click(ButtonSaying("Map"));
            yield return Refreshed();
            foreach (var (button, text) in new[] { ("Snow", Words.Condition(snow.Trails.First().MainCondition(snow.Settings))), ("Snow depth", "cm at its thinnest") })
            {
                Press(button);
                yield return Refreshed();
                Assert.AreEqual(snow.Trails.Sum(t => t.Segments.Count), context.Views.Colored.Count, "every stretch has its color");
                Assert.AreEqual(snow.Trails.Count, context.Views.Signs.Count);
                StringAssert.Contains(text, context.Views.Signs.Single(s => s.Text == snow.Trails.First().Trail.Name).Small);
            }

            var trail = snow.Trails.First();
            context.Visit(trail.Trail);
            yield return Refreshed();
            CollectionAssert.Contains(Texts("fact__value"), Words.Condition(trail.MainCondition(snow.Settings)));
            CollectionAssert.Contains(Texts("fact__value"), Kit.Of("{0:0}–{1:0} cm", trail.ThinnestCm, trail.DeepestCm));
            yield return Leave();
        }

        /// <summary>Step 10.11: every trail's opening and what the night costs on one page, the alert and the card that lead there, and two more map views.</summary>
        [UnityTest]
        public IEnumerator TheSnowOverview_TellsWhatOpensAndWhatTheNightCosts_AndTheMapShowsGunsAndGrooming()
        {
            yield return Load(b => b.FixedWeather = _ => new DayWeather(-9, -4), covered: false);
            var context = _ui.Context;
            var mountain = context.Operations;
            var trails = mountain.Snow.Trails.ToList();
            var (first, hollow) = (trails[0], trails.Single(t => t.Trail.Name == "Pine Hollow"));
            Cover(17.0);
            first.Care.Grooming = GroomingPolicy.Daily;
            for (int i = 0; i < hollow.Segments.Count; i++) hollow.Put(i, new SnowPack { NaturalCm = 6.0 });
            mountain.Assess();
            yield return Refreshed();
            Click(AlertSaying("Pine Hollow is closed"));
            yield return Refreshed();
            Assert.AreEqual((MainPanel.Snow, "2 of 3"), (_ui.Current, Texts("tile__value")[0]));
            CollectionAssert.Contains(Texts("soft"), "Needs 9 cm more");
            Assert.AreEqual(0.0, SnowGunsPage.Ahead(context).Cents, "nobody has turned the guns on (D127)");
            _ui.Open(MainPanel.Snow);
            Cover(5.0);
            yield return Refreshed();
            Click(AlertSaying("Snow guns are off"));
            yield return Refreshed();
            CollectionAssert.Contains(Texts("tile__small"), "all switched off");
            Press(first.Trail.Name);
            Press("50");
            trails.Single(t => t.Care.GunsAreOff).Care.Target = SnowTarget.Standard;
            Cover(17.0);
            for (int i = 0; i < hollow.Segments.Count; i++) hollow.Put(i, new SnowPack { NaturalCm = 6.0 });
            mountain.Assess();
            Press("Overview");
            for (int i = 0; i < 20 && AlertSaying("Snow guns are off") != null; i++) yield return Refreshed(); // an alert is not gone at once
            Assert.IsNull(AlertSaying("Snow guns are off"));
            var ahead = SnowGunsPage.Ahead(context);
            Assert.Greater(ahead.Cents, 0.0);
            Assert.AreEqual("About " + Kit.Dollars((long)Math.Round(ahead.Cents + 100.0 * mountain.GroomingAhead().Dollars)), Texts("tile__value")[2]);

            context.OpenSnow(hollow.Trail);
            yield return Refreshed();
            Assert.AreEqual("Pine Hollow", Texts("snow__name").Single());
            CollectionAssert.Contains(Texts("line__value"), "None stand here");
            Press("Keep closed");
            Assert.IsTrue(hollow.Care.Closed);
            Press("Snow guns");
            Assert.IsNotNull(ButtonSaying("All of it"), "the page for snow guns, at the same trail");
            Assert.AreEqual("Pine Hollow", Texts("snow__name").Single());
            _ui.Open(MainPanel.Snow);

            context.Views.Show(MapView.Snowmaking);
            Assert.AreEqual("No snow guns", context.Views.Signs.Single(s => s.Text == "Pine Hollow").Small);
            context.Views.Show(MapView.Grooming);
            Assert.AreEqual("Due next night", context.Views.Signs.Single(s => s.Text == first.Trail.Name).Small);
            mountain.RunTo(mountain.Hours + 21.0);
            context.Views.Show(MapView.Snowmaking);
            StringAssert.EndsWith(" guns run", context.Views.Signs.Single(s => s.Text == first.Trail.Name).Small);
            context.Views.Show(MapView.Grooming);
            Assert.AreEqual("Groomed", context.Views.Signs.Single(s => s.Text == first.Trail.Name).Small);
            _ui.OpenAt(MainPanel.Snow, SnowWindow.Overview);
            yield return Refreshed();
            Assert.AreEqual(Kit.Dollars((long)Math.Round(mountain.Night.Cents(mountain.Snowmaking.Settings) + mountain.Night.GroomingCents)), Texts("tile__value")[3]);
            Assert.Greater(mountain.Night.GroomingCents, 0.0);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator SnowGunsAndSnowcats_AreBoughtAndToldWhatToDo_InTheSnowWindow()
        {
            yield return Load(Snowy, covered: false);
            var mountain = _ui.Context.Operations;
            var guns = mountain.Snowmaking;
            Press("Snow");
            yield return Refreshed();
            Assert.AreEqual(MainPanel.Snow, _ui.Current);
            var hollow = mountain.Snow.Trails.Single(t => t.Trail.Name == "Pine Hollow");
            Assert.AreEqual(2, mountain.Snow.Trails.Count(t => t.Care.Guns.All(level => level == 1)), "the inherited ones");
            Assert.IsFalse(hollow.Care.HasGuns);

            Press("Snowmaking");
            Press("Pine Hollow");
            Press("Lower half");
            yield return null;
            var half = hollow.Segments.Skip(hollow.Segments.Count / 2).Select(s => s.Index).ToList();
            long price = guns.Quote(hollow, half, 1), cash = Business.Funds.Balance;
            Assert.Greater(price, 0);
            Press("Set up for " + Funds.Format(price));
            Assert.IsTrue(hollow.Care.GunsAreOff, "what is new is off as well, and says so");
            yield return null;
            CollectionAssert.Contains(Texts("toast__text"), "Snow guns stand on Pine Hollow. They are off: choose how deep the snow should get.");
            Press("80");
            Press("First");
            Assert.AreEqual(cash - price, Business.Funds.Balance);
            Assert.AreEqual(half, hollow.Segments.Where(s => hollow.Care.Guns[s.Index] == 1).Select(s => s.Index));
            Assert.AreEqual((SnowTarget.Maximum, CarePriority.High), (hollow.Care.Target, hollow.Care.Snowmaking));
            yield return Refreshed();
            Assert.IsNotNull(Up<PuffButton>(ButtonSaying("They stand already")).Blocked);

            Press("Snowcats");
            yield return Refreshed();
            Press("Never");
            Assert.AreEqual(GroomingPolicy.Never, hollow.Care.Grooming, "the trail chosen before");
            Press("Every 2nd");
            Assert.AreEqual(GroomingPolicy.EverySecondDay, hollow.Care.Grooming);
            Business.Funds.Unlimited = true;
            yield return Refreshed();
            Press("$100,000");
            Assert.AreEqual(new[] { GroomerKind.Used, GroomerKind.Standard }, mountain.Grooming.Fleet.Select(cat => cat.Kind));
            CollectionAssert.Contains(Texts("tile__value"), Kit.Count(mountain.GroomingAhead().Trails.Count, "trail"));

            Press("Reservoir");
            yield return Refreshed();
            CollectionAssert.Contains(Texts("accounts__profit"), Kit.Number(guns.WaterCubicMeters) + " m³");
            Press("$60,000");
            Assert.AreEqual(1, guns.ReservoirLevel);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator TheNight_IsWatchedOrSkipped_FromTheStatusPanel()
        {
            yield return Load(Snowy, covered: false);
            Assert.IsFalse(Business.IsNight, "the first day begins in the morning");
            Assert.IsTrue(Business.OpenDay());
            yield return RunTheDay();
            Assert.IsTrue(Showing(Root.Q("skip-night")));
            Assert.AreEqual("The evening before", Text("status__day"));
            double evening = Business.Hour;
            yield return Refreshed();
            Assert.AreEqual(evening, Business.Hour, "time stands still until the player lets it go on");

            Root.Q<StatusPanel>().SetSpeed(3);
            for (int i = 0; i < 20; i++) yield return null;
            Assert.IsTrue(Business.TimePasses);
            Assert.Greater(Business.Hour, evening);
            Assert.AreEqual(DayPhase.Planning, Business.Phase);
            Assert.AreEqual(0, _ui.Traffic.Guests.Roster.Present);
            Root.Q<StatusPanel>().TogglePause();
            double stopped = Business.Hour;
            yield return Refreshed();
            Assert.AreEqual(stopped, Business.Hour);

            Click(Root.Q("skip-night"));
            Assert.AreEqual(9.0, Business.Hour, 1e-9);
            yield return Refreshed();
            Assert.AreEqual(DayPhase.Planning, Business.Phase, "opening is the player's");
            Assert.AreEqual(300_00, Business.Funds.Entries.Where(e => e.Day == 2 && e.Category == LedgerCategory.Grooming).Sum(e => e.Cents));
            yield return Leave();
        }

        /// <summary>D120: an open day is skipped to its evening or to the next morning; what comes out is what a watched day brings.</summary>
        [UnityTest, Timeout(300_000)]
        public IEnumerator ADay_IsSkipped_ToTheEveningOrTheNextMorning_AndComesOutTheSame()
        {
            string Books() => string.Join("\n", Business.Funds.Entries.Select(e => e.Day + " " + e.Category + " " + e.Cents + " " + e.Source)) + "\n" + Business.LastDay.Visitors.AverageSatisfaction.ToString("R") + " " + Business.Reputation.Score.ToString("R") + " " + Business.Operations.Snowmaking.WaterCubicMeters.ToString("R");

            yield return Load(Quiet, covered: false);
            for (int day = 0; day < 2; day++) Business.RunDay();
            Business.SkipToMorning();
            string watched = Books();
            yield return Leave();

            yield return Load(Quiet, covered: false);
            yield return Refreshed();
            Assert.IsFalse(Showing(Root.Q("skip-to-evening")) || Showing(Root.Q("skip-to-morning")));
            Click(ButtonSaying("Open the resort"));
            yield return Refreshed();
            Assert.IsTrue(Showing(Root.Q("skip-to-evening")) && Showing(Root.Q("skip-to-morning")) && !Showing(Root.Q("skip-night")));
            Click(Root.Q("skip-to-evening"));
            yield return Refreshed();
            Assert.AreEqual((SkipTo.Evening, "Skipping ahead", true), (Business.Skipping, Text("status__day"), Root.Q<PuffButton>("skip-to-evening").Selected));

            // On the way the player watches again.
            Root.Q<StatusPanel>().TogglePause();
            double at = _ui.Traffic.LiftSeconds;
            yield return Refreshed();
            Assert.AreEqual((SkipTo.Nowhere, at, DayPhase.Open), (Business.Skipping, _ui.Traffic.LiftSeconds, Business.Phase));
            Root.Q<StatusPanel>().SetSpeed(0);
            yield return Refreshed();
            Assert.Less(_ui.Traffic.LiftSeconds, at + 60.0, "at the speed that was chosen");

            Click(Root.Q("skip-to-evening"));
            yield return Wait.Until(() => Business.Phase == DayPhase.Planning, 60f);
            yield return Refreshed();
            Assert.AreEqual((2, true, SkipTo.Nowhere), (Business.Day, Business.IsNight, Business.Skipping), "its evening");
            Assert.IsTrue(ButtonSaying("Plan first") != null, "with the day's report");
            Click(Root.Q("skip-night"));
            yield return Refreshed();

            Click(ButtonSaying("Open the resort"));
            Click(Root.Q("skip-to-morning"));
            Assert.AreEqual((DayPhase.Open, SkipTo.Morning), (Business.Phase, Business.Skipping));
            yield return Wait.Until(() => Business.Phase == DayPhase.Planning, 60f);
            yield return Refreshed();
            Assert.AreEqual((3, 9.0, false), (Business.Day, Business.Hour, Business.TimePasses), "the next morning, and the player opens");
            Assert.IsTrue(ButtonSaying("Plan first") != null, "with the day's report");
            Assert.AreEqual(watched, Books());
            yield return Leave();
        }

        static void Quiet(ResortBusiness b)
        {
            Snowy(b);
            b.FixedModifiers = new DemandModifiers(0.08, 1.0);
        }

        /// <summary>D120: the moon also lets a day of an open winter go by. What was meant for the night does not cost a day.</summary>
        [UnityTest]
        public IEnumerator AfterTheOpening_TheMoonWaitsADay_AndASecondClickForTheNightDoesNot()
        {
            yield return Load(Quiet, covered: false);
            var status = Root.Q<StatusPanel>();
            var moon = Root.Q("skip-night");
            yield return new UnityEngine.WaitForSecondsRealtime(1f);
            Assert.IsTrue(Showing(moon) && Showing(ButtonSaying("Open the resort")));
            long quiet = Business.QuietDayDollars(false);
            Click(moon);
            Assert.AreEqual((2, 9.0, DayPhase.Planning, DayClosure.ByChoice), (Business.Day, Business.Hour, Business.Phase, Business.LastDay.Closure));
            var report = Business.LastDay.Report;
            Assert.AreEqual(quiet * 100, report.ExpenseCents - report.Of(LedgerCategory.Snowmaking) - report.Of(LedgerCategory.Grooming) - report.Of(LedgerCategory.Depreciation) - report.Of(LedgerCategory.Interest), "what the button said");
            yield return Refreshed();
            Assert.IsEmpty(Texts("window__title"), "a day without guests needs no report");
            Assert.IsTrue(Root.Query<Label>().Build().Any(l => Showing(l) && l.text.Contains("closed, as you decided")), "but a word");
            status.SkipToMorning(); // the key
            Assert.AreEqual((3, 9.0), (Business.Day, Business.Hour), "day after day");

            // The calendar remembers it.
            _ui.OpenAt(MainPanel.Season, SeasonWindow.Calendar);
            yield return Refreshed();
            Click(Root.Query<Button>(className: "calendar__cell").Build().First(c => c.visible && c.ClassListContains("calendar__cell--past")));
            yield return Refreshed();
            Assert.IsTrue(Root.Query<Label>().Build().Any(l => Showing(l) && l.text.StartsWith("Closed, as you decided. ")));
            _ui.Open(MainPanel.Season);

            Business.RunDay();
            yield return Refreshed();
            Assert.AreEqual((4, true), (Business.Day, Business.IsNight));
            for (int i = 0; i < 3; i++) Click(moon);
            Assert.AreEqual((4, 9.0, DayClosure.None), (Business.Day, Business.Hour, Business.LastDay.Closure), "the other clicks were for the night too");
            yield return new UnityEngine.WaitForSecondsRealtime(1f);
            Click(moon);
            Assert.AreEqual((5, DayClosure.ByChoice), (Business.Day, Business.LastDay.Closure));
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator WithoutAnOpenTrail_TheStatusPanelWaitsForSnow_AndATrailIsKeptClosedFromItsCard()
        {
            yield return Load(b => b.FixedWeather = _ => new DayWeather(-9, -4), covered: false);
            yield return Refreshed();
            Assert.AreEqual(("Stay closed today", "No trail is open"), (Text("status__open"), Text("status__opentext")));
            Assert.IsTrue(Showing(ButtonSaying("Stay closed today")));
            Assert.IsNotNull(Root.Query<Label>(className: "alert__title").Build().Where(l => Showing(l) && l.text == "No trail is open").FirstOrDefault());
            _ui.Context.Tips.Refresh();
            Root.Q<StatusPanel>().OpenDay();
            yield return Refreshed();
            Assert.AreEqual((2, DayPhase.Planning, DayClosure.NoTrail), (Business.Day, Business.Phase, Business.LastDay.Closure));
            Assert.AreEqual("On to the morning", Text("status__open"));
            Root.Q<StatusPanel>().OpenDay();
            Assert.AreEqual((2, 9.0), (Business.Day, Business.Hour), "the night has passed, nothing has opened");

            var mountain = Business.Operations;
            Cover(17.0);
            yield return Refreshed();
            Assert.AreEqual("Open the resort", Text("status__open"));
            var birch = _ui.Context.Trails.Network.Trails.Single(t => t.Name == "Birch Run");
            _ui.Context.Selection.Select(birch);
            yield return Refreshed();
            Assert.IsTrue(Showing(ButtonSaying("Keep closed")));
            Assert.IsNotNull(Root.Query<Label>().Build().Where(l => Showing(l) && l.text.StartsWith("Thin cover, 17 cm")).FirstOrDefault());
            double guests = Business.Forecast().Total;
            Click(ButtonSaying("Keep closed"));
            yield return Refreshed();
            Assert.IsFalse(mountain.IsOpen(birch.Id));
            Assert.Less(Business.Forecast().Total, guests);
            Click(ButtonSaying("Let it open"));
            Assert.IsTrue(mountain.IsOpen(birch.Id));
            yield return Leave();
        }

        static void November(ResortBusiness b)
        {
            b.Preseason = true;
            b.Funds.Settings.Region.Season = new Core.Seasons.SeasonSettings();
            b.FixedWeather = _ => new DayWeather(-9, -4);
        }

        /// <summary>Step 10.13: days of getting ready go by one at a time, and the resort opens for the season when the player says so.</summary>
        [UnityTest, Timeout(300_000)]
        public IEnumerator TheWinter_IsOpenedByThePlayer_OnceTheResortIsReady()
        {
            yield return Load(November, covered: false);
            yield return Refreshed();
            string Alerts() => string.Join(" | ", Texts("alert__title"));
            Assert.AreEqual(("Sun, Nov 1", "Not open yet"), (Text("status__date"), Text("status__season")));
            Assert.AreEqual(("Wait a day", "No trail is open yet"), (Text("status__open"), Text("status__opentext")));
            Assert.IsFalse(Showing(Root.Q("skip-night")), "one button is enough while there is one thing to do");
            StringAssert.DoesNotContain("No trail is open", Alerts());

            // The winter's page tells what is missing and what waiting costs.
            _ui.OpenAt(MainPanel.Season, SeasonWindow.Winter);
            yield return Refreshed();
            var plan = Root.Q<OpeningPlan>();
            Assert.IsTrue(Showing(plan));
            string[] Says() => plan.Query<Label>().Build().Where(Showing).Select(l => l.text).ToArray();
            CollectionAssert.IsSupersetOf(Says(), new[] { "A lift that runs", "A trail from it back to the base: no trail is open yet", "Tickets and parking", "Weather to open in", Funds.Format(Business.QuietDayDollars(true)), Funds.Format(Business.QuietDayDollars(false)) });
            Assert.IsTrue(Says().Any(t => t.Contains("Thanksgiving: Thu, Nov 26, in 25 days")), string.Join(" | ", Says()));
            _ui.Open(MainPanel.Season);

            Click(ButtonSaying("Wait a day"));
            yield return Refreshed();
            Assert.AreEqual((2, DayPhase.Planning, DayClosure.Preseason, 9.0), (Business.Day, Business.Phase, Business.LastDay.Closure, Business.Hour));
            Assert.IsEmpty(Texts("window__title"), "a day without guests needs no report");
            Assert.Less(Business.Funds.BalanceCents, 50_000_00);
            Assert.AreEqual(Business.QuietDayDollars(true) * 100, Business.LastDay.Report.ExpenseCents - Business.LastDay.Report.Of(LedgerCategory.Snowmaking) - Business.LastDay.Report.Of(LedgerCategory.Depreciation), "what the plan said");

            // Time can also be let run: the day of the morning is used up, and nobody comes.
            Root.Q<StatusPanel>().SetSpeed(3);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.AreEqual((3, true, true), (Business.Day, Business.TimePasses, Business.IsNight));
            Assert.AreEqual(("On to the morning", "Mon, Nov 2"), (Text("status__open"), Text("status__date")), "it is still that day");
            Root.Q<StatusPanel>().TogglePause();
            Click(ButtonSaying("On to the morning"));

            Cover(60.0);
            yield return Refreshed();
            Assert.AreEqual((3, "Open for Season"), (Business.Day, Text("status__open")));
            StringAssert.Contains("Ready to open", Alerts());
            StringAssert.StartsWith("About ", Text("status__opentext"));
            Click(Root.Q("skip-night"));
            yield return Refreshed();
            Assert.AreEqual((4, DayPhase.Planning, "Open for Season"), (Business.Day, Business.Phase, Text("status__open")), "ready does not mean open");
            Click(ButtonSaying("Open for Season"));
            yield return Refreshed();
            Assert.AreEqual((DayPhase.Open, 4, false), (Business.Phase, Business.OpenedOn, Business.Preparing));
            Assert.AreEqual("Day 4 of 151", Text("status__season"));

            // The calendar remembers the days before.
            _ui.OpenAt(MainPanel.Season, SeasonWindow.Calendar);
            yield return Refreshed();
            Click(Root.Query<Button>(className: "calendar__cell").Build().Single(c => c.visible && c.Q<Label>(className: "calendar__number").text == "2" && c.ClassListContains("calendar__cell--past")));
            yield return Refreshed();
            Assert.AreEqual("Getting ready", Text("forecast__guests"));
            yield return Leave();
        }
    }
}
