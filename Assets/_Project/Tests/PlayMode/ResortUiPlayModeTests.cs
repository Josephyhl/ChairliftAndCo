using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>
    /// The interface in the scene a new game starts in (M11, D96): its figures are those of the simulation, every main button opens
    /// and closes its panel, tools leave nothing behind when they are put away, and an alert leads to what it is about.
    /// </summary>
    public partial class ResortUiPlayModeTests
    {
        const string ScenePath = "Assets/_Project/Scenes/StarterResort.unity";

        ResortUi _ui;

        ResortBusiness Business => _ui.Business;

        /// <param name="before">What to change in the scene before its first frame.</param>
        /// <param name="covered">With good snow on every trail; else what the weather has left there.</param>
        IEnumerator Load(System.Action<ResortBusiness> before = null, bool covered = true)
        {
            void Loaded(Scene scene, LoadSceneMode mode)
            {
                var business = Object.FindAnyObjectByType<ResortBusiness>();
                business.Preseason = false; // open from Thanksgiving on, unless the test is about getting ready
                business.Funds.Settings.Region.Season.Opens = DateRule.Nth(4, System.DayOfWeek.Thursday, 11);
                before?.Invoke(business);
            }

            SceneManager.sceneLoaded += Loaded;
            SceneManager.LoadScene(ScenePath); // in the build's scene list
            yield return null;
            SceneManager.sceneLoaded -= Loaded;
            for (int frame = 0; frame < 120; frame++)
            {
                _ui = Object.FindAnyObjectByType<ResortUi>();
                if (_ui != null && _ui.Context != null && (_ui.Traffic.AllTrailsClosed || _ui.Traffic.Offer().Skiable))
                {
                    if (!covered) yield break;
                    Cover(100.0);
                    yield return Refreshed();
                    yield break;
                }

                yield return null;
            }

            Assert.Fail("The interface was not up within 120 frames.");
        }

        /// <summary>Lays snow on every trail.</summary>
        void Cover(double cm)
        {
            var mountain = Business.Operations;
            foreach (var trail in mountain.Snow.Trails)
                for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, new SnowPack { NaturalCm = cm });
            mountain.Assess();
        }

        /// <summary>Leaves the other tests an empty scene.</summary>
        static IEnumerator Leave()
        {
            var scene = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("After the interface " + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        /// <summary>Long enough for the figures to be written again.</summary>
        static IEnumerator Refreshed()
        {
            yield return new WaitForSecondsRealtime(0.3f);
            yield return null;
        }

        VisualElement Root => _ui.GetComponent<UIDocument>().rootVisualElement;

        static bool Showing(VisualElement e)
        {
            for (var at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }

        T Find<T>(string cssClass) where T : VisualElement
        {
            var found = Root.Query<T>(className: cssClass).Build().Where(Showing).FirstOrDefault();
            Assert.IsNotNull(found, "nothing shows with class " + cssClass);
            return found;
        }

        string Text(string cssClass) => Find<Label>(cssClass).text;

        static void Click(VisualElement e)
        {
            if (e is Button)
            {
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = e;
                e.SendEvent(submit);
            }
            else
            {
                using var click = ClickEvent.GetPooled();
                click.target = e;
                e.SendEvent(click);
            }
        }

        static T Up<T>(VisualElement e) where T : VisualElement
        {
            while (e != null && !(e is T)) e = e.hierarchy.parent;
            return (T)e;
        }

        /// <summary>The button with a text on it or in it.</summary>
        Button ButtonSaying(string text)
        {
            var label = Root.Query<TextElement>().Build().Where(l => Showing(l) && l.text != null && l.text.StartsWith(text)).FirstOrDefault();
            Assert.IsNotNull(label, "nothing says " + text);
            return label as Button ?? Up<Button>(label);
        }

        [UnityTest]
        public IEnumerator Figures_AreThoseOfTheSimulation_FromPlanningThroughTheMorning()
        {
            yield return Load();
            yield return Refreshed();
            Assert.AreEqual(("$50,000", "Open the resort"), (Text("status__cash"), Text("status__open")));
            Assert.IsFalse(_ui.InspectionPanel.enabled || _ui.BusinessPanel.enabled, "no readouts for development in a player's game");
            _ui.OpenAt(MainPanel.Guests, 2);
            yield return Refreshed();
            Assert.IsTrue(Find<VisualElement>("table__row--total").Query<Label>().Build().Select(l => l.text).Skip(1).All(t => t == "–"), "nobody has come before the first day");
            _ui.Open(MainPanel.Guests);
            yield return null;

            Business.SetTicketPrice(45); // a cheap day, so that lines form
            Click(ButtonSaying("Open the resort"));
            Assert.AreEqual(DayPhase.Open, Business.Phase, "the large button opens the day");
            _ui.Traffic.Clock.Pause(); // the figures hold still while they are compared
            for (int hour = 1; hour <= 3; hour++)
            {
                _ui.Traffic.AdvanceTicks(36_000);
                yield return Refreshed();
                var roster = _ui.Traffic.Guests.Roster;
                var mood = MoodSummary.Of(roster.Guests);
                var values = Root.Query<Label>(className: "status__value").Build().Select(l => l.text).ToArray();
                CollectionAssert.AreEqual(new[] { Kit.Number(roster.Present), Kit.Number(mood.Average), Kit.Number(Business.Reputation.Score) }, values, "guests, mood and reputation after " + hour + " h");
                Assert.AreEqual(Kit.Dollars(Business.Funds.BalanceCents), Text("status__cash"));
                Assert.AreEqual(Kit.Change(Business.Report(ReportPeriod.Today).NetCashCents), Text("status__today"));
                Assert.AreEqual(_ui.Traffic.Day.TimeOfDay(_ui.Traffic.LiftSeconds), Text("status__clock"));
                TestContext.WriteLine($"{Text("status__clock")}: {string.Join(" · ", values)} · {Text("status__cash")} ({Text("status__today")})");
            }

            Assert.Greater(_ui.Traffic.Guests.Roster.Present, 30, "a morning with guests was compared");

            // The guests' window counts the same crowd.
            Click(ButtonSaying("Guests"));
            _ui.OpenAt(MainPanel.Guests, 2);
            yield return Refreshed();
            var total = Find<VisualElement>("table__row--total").Query<Label>().Build().Select(l => l.text).ToArray();
            var account = _ui.Traffic.Account();
            string Cell(int n) => n == 0 ? "–" : Kit.Number(n);
            CollectionAssert.AreEqual(new[] { "Everyone", Cell(account.Expected), Cell(account.Present), Cell(account.Left), Cell(account.TurnedAway), Cell(account.Recovered), Cell(account.Total) }, total.Take(7).ToArray());

            // The map: the wait to expect now and the one measured so far are named apart, and skiers count by the snow they have.
            var lift = _ui.Context.Lifts.Lifts.Lifts[0];
            var queue = lift.Operation.Queue;
            for (int i = 0; i < 2_000 && queue.Count < 6; i++) _ui.Traffic.AdvanceTicks(50); // until a group comes down together
            Click(ButtonSaying("Map"));
            yield return Refreshed();
            var views = _ui.Context.Views;
            Assert.AreEqual(MapView.Waits, views.Current);
            Assert.IsTrue(queue.Count > 2 && queue.MeanWaitSeconds >= 5.0, $"there is a line ({queue.Count}), and guests have waited ({queue.MeanWaitSeconds:0} s)");
            double expected = LiftWaits.Seconds(queue.Count, lift.Operation.SeatsPerChair, lift.Operation.Capacity.DispatchIntervalSeconds);
            var sign = views.Signs.Single(s => s.Text.StartsWith(lift.Name));
            Assert.AreEqual((lift.Name + ": " + Kit.Wait(expected), Kit.Number(queue.Count) + " in line · measured today " + Kit.Span(queue.MeanWaitSeconds)), (sign.Text, sign.Small));
            TestContext.WriteLine(sign.Text + " · " + sign.Small);

            views.Show(MapView.Crowding);
            var trails = _ui.Context.Trails.Network;
            var skiers = _ui.Traffic.Guests.Roster.Guests.Where(g => g.State == GuestState.Skiing).Select(g => _ui.Traffic.PositionOf(g.Id)).Where(p => p.HasValue).Select(p => trails.FindAt(p.Value)).Where(t => t != null).GroupBy(t => t).ToList();
            Assert.Greater(skiers.Count, 0, "somebody skis");
            CollectionAssert.AreEquivalent(skiers.Select(g => Kit.Count(g.Count(), "guest") + ", " + Kit.Of("{0:0} per hectare", g.Count() / (g.Key.Profile.SurfaceLengthMeters * g.Key.WidthMeters / 10_000.0))), views.Signs.Select(s => s.Text + ", " + s.Small));
            TestContext.WriteLine(string.Join(" · ", views.Signs.Select(s => s.Text + ", " + s.Small)));
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator MainButtons_OpenAndCloseTheirPanels_AndToolsLeaveNothingBehind()
        {
            yield return Load();
            var context = _ui.Context;
            long cash = Business.Funds.BalanceCents;
            int lifts = context.Lifts.Lifts.Count, trails = context.Trails.Network.Count, buildings = context.Buildings.Plan.Sites.Count;
            foreach (var (name, panel) in new[]
            {
                ("Lifts", MainPanel.Lifts), ("Trails", MainPanel.Trails), ("Buildings", MainPanel.Buildings), ("Guests", MainPanel.Guests),
                ("Resort", MainPanel.Resort), ("Money", MainPanel.Money), ("Map", MainPanel.MapViews), ("Winter", MainPanel.Season), ("Menu", MainPanel.Menu),
            })
            {
                var button = Root.Query<Label>(className: "tile__name").Build().Where(l => l.text == name).Select(l => Up<Button>(l)).Single();
                Click(button);
                yield return null;
                Assert.AreEqual(panel, _ui.Current, name);
                Assert.AreEqual((panel == MainPanel.Lifts, panel == MainPanel.Trails, panel == MainPanel.Buildings), (context.Lifts.IsActive, context.Trails.IsActive, context.Buildings.IsActive), name + ": the tool that is on");
                Click(button);
                yield return null;
                Assert.AreEqual(MainPanel.None, _ui.Current, name + " again");
                Assert.IsFalse(context.Lifts.IsActive || context.Trails.IsActive || context.Buildings.IsActive);
            }

            // A lift is drawn too short, the panel says why it cannot be built, and putting it away leaves the mountain as it was.
            _ui.Open(MainPanel.Lifts);
            var at = context.Lifts.Lifts.Lifts[0].Lower.Center;
            Place(context, new MapPoint(at.East - 260.0, at.North + 60.0));
            yield return Refreshed();
            CheckTheCardUnderThePointer(context, new MapPoint(at.East - 260.0, at.North + 360.0));
            Place(context, new MapPoint(at.East - 260.0, at.North + 140.0));
            yield return Refreshed();
            Assert.IsNotNull(context.Lifts.Proposal);
            Assert.IsFalse(context.Lifts.Proposal.IsEmpty);
            var build = Find<PuffButton>("build__go");
            StringAssert.Contains("apart", build.Blocked, "a lift of 80 m cannot be built");
            TestContext.WriteLine("Refused: " + build.Blocked);
            Click(build);
            yield return null;
            Assert.AreEqual(lifts, context.Lifts.Lifts.Count);
            _ui.Open(MainPanel.Guests); // another panel puts the tool away
            yield return null;
            Assert.IsFalse(context.Lifts.IsActive);
            Assert.IsTrue(context.Lifts.Proposal == null || context.Lifts.Proposal.IsEmpty, "nothing stays drawn");
            Assert.AreEqual((cash, lifts, trails, buildings), (Business.Funds.BalanceCents, context.Lifts.Lifts.Count, context.Trails.Network.Count, context.Buildings.Plan.Sites.Count));
            yield return Leave();
        }

        /// <summary>What the card tells about a place stays while the pointer is on the card, or it would shrink away from under the pointer and grow back for ever; what is changed meanwhile shows.</summary>
        void CheckTheCardUnderThePointer(UiContext context, MapPoint place)
        {
            var tool = context.Lifts;
            var card = Root.Q<DraftCard>();
            string Length() => card.Query<Fact>().Build().Select(f => f.Query<Label>().Build().Select(l => l.text).ToArray()).Single(t => t[0] == "Length")[1];
            Vector2 onMountain = OnScreen(context, place), middle = card.Q(className: "side__plate").worldBound.center;
            var pixels = context.View.pixelRect;
            var onCard = new Vector2(middle.x / Root.layout.width * pixels.width, (1f - middle.y / Root.layout.height) * pixels.height);
            Assert.IsTrue(_ui.Covers(onCard), "the card is there");
            void Look(Vector2 screen)
            {
                var frame = PointerFrame.At(screen);
                frame.OverUi = screen == onCard;
                tool.Step(frame);
                card.Refresh(screen);
            }

            Look(onMountain);
            string told = Length();
            Assert.AreNotEqual("—", told, "a lift to the place under the pointer is told about");
            Look(onCard);
            Assert.IsNull(tool.Candidate);
            Assert.AreEqual(told, Length(), "and stays to be read");
            var model = tool.Preset;
            tool.CyclePreset(); // as its key does
            Look(onCard);
            Assert.AreEqual((tool.Preset.Name, "—"), (Text("side__title"), Length()), "another model shows at once");
            tool.Preset = model;
            Look(onMountain);
            Assert.AreEqual(told, Length());
        }

        static Vector2 OnScreen(UiContext context, MapPoint point)
        {
            var world = context.Terrain.HeightField.Frame.MapToWorld(point, context.Terrain.Query.HeightAt(point));
            return context.View.WorldToScreenPoint(new Vector3((float)world.X, (float)world.Y, (float)world.Z));
        }

        static void Place(UiContext context, MapPoint point)
        {
            var frame = PointerFrame.At(OnScreen(context, point));
            context.Lifts.Step(frame);
            var down = frame;
            down.PrimaryPressed = true;
            context.Lifts.Step(down);
            var up = frame;
            up.PrimaryReleased = true;
            context.Lifts.Step(up);
        }

        [UnityTest]
        public IEnumerator AnAlert_ShowsOnce_LeadsToItsLift_AndGoesWhenTheMatterIsOver()
        {
            yield return Load();
            var context = _ui.Context;
            var lift = context.Lifts.Lifts.Lifts[0];
            context.Lifts.CloseLift(lift.Id);
            for (int i = 0; i < 4; i++) yield return Refreshed();
            Label[] About() => Root.Query<Label>(className: "alert__title").Build().Where(l => Showing(l) && l.text.Contains(lift.Name)).ToArray();
            Assert.AreEqual(1, About().Length, "told once, however often it is seen");
            Assert.IsTrue(context.Selection.IsEmpty);
            Click(Up<Plate>(About()[0]));
            yield return null;
            Assert.AreSame(lift, context.Selection.Lift, "the alert leads to the lift");
            Assert.AreEqual(LiftState.Closed, lift.Operation.State);

            context.Lifts.OpenLift(lift.Id);
            yield return new WaitForSecondsRealtime(3.4f); // the time an alert is held
            yield return Refreshed();
            Assert.AreEqual(0, About().Length, "the matter is over");
            yield return Leave();
        }

        /// <summary>The plate of the alert with a title, or null when none has it.</summary>
        Plate AlertSaying(string title) => Up<Plate>(Root.Query<Label>(className: "alert__title").Build().Where(l => Showing(l) && l.text == title).ToList().SingleOrDefault());

        /// <summary>Spends all cash but so many dollars.</summary>
        void LeaveCash(long dollars) => Business.Funds.Charge(LedgerCategory.Overhead, Business.Funds.Balance - dollars, LedgerSource.Resort, "Spent on something else");

        [UnityTest]
        public IEnumerator AnAlertPutAwayWhileCashIsLow_ComesBackWhenItIsGone()
        {
            yield return Load();
            Business.FixedWeather = day => day == 1 ? new ChairliftCo.Core.Weather.DayWeather(-9, -4, 70, 0, 35, 55, 1.0) : ChairliftCo.Core.Weather.DayWeather.Calm; // the first day's bills are in the books at once
            yield return Refreshed();
            Click(ButtonSaying("Stay closed today"));
            yield return Refreshed();
            Click(ButtonSaying("Plan first"));
            LeaveCash(1_000);
            yield return Refreshed();
            Click(AlertSaying("Cash is getting low").Q<Button>(className: "alert__away"));
            for (int i = 0; i < 2; i++) yield return Refreshed();
            Assert.IsNull(AlertSaying("Cash is getting low"), "it was put away");

            LeaveCash(-500);
            for (int i = 0; i < 2; i++) yield return Refreshed();
            var gone = AlertSaying("Out of cash");
            Assert.IsNotNull(gone, string.Join(" | ", Texts("alert__title")));
            Click(gone);
            yield return Refreshed();
            Assert.AreEqual(MainPanel.Money, _ui.Current, "and leads to the bank");
            Click(gone.Q<Button>(className: "alert__away"));
            for (int i = 0; i < 2; i++) yield return Refreshed();
            Assert.IsNull(AlertSaying("Out of cash"), "this one can be put away as well");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator Meals_SayWhatTheyCost_AndStopWhereTheCashDoes()
        {
            yield return Load();
            var context = _ui.Context;
            var kitchen = context.Buildings.Restaurants.All.Single();
            context.Selection.Select(kitchen.Site);
            yield return Refreshed();
            Stepper Order() => Root.Query<Stepper>().Build().Where(Showing).First();
            CollectionAssert.Contains(Texts("small"), "$700 each morning", "a hundred meals at seven dollars");

            LeaveCash(800);
            yield return Refreshed();
            Click(Order().More);
            yield return Refreshed();
            CollectionAssert.Contains(Texts("small"), "$770 each morning");
            Assert.AreEqual("The food of the next day would cost $840, and you have $800.", Order().More.Blocked);
            Click(Order().More);
            Assert.AreEqual(110, kitchen.MealsPerDay, "what cannot be paid for is not ordered");

            // Spent on something else since: the day waits until fewer are ordered.
            LeaveCash(750);
            yield return Refreshed();
            const string Dear = "The meals ordered cost $770, and you have $750: prepare fewer at Base Lodge.";
            var open = (PuffButton)ButtonSaying("Open the resort");
            Assert.AreEqual(Dear, open.Blocked);
            CollectionAssert.Contains(Texts("note__text"), Dear);
            Click(open);
            yield return null;
            Assert.AreEqual(DayPhase.Planning, Business.Phase);
            Click(Order().Less);
            yield return Refreshed();
            Assert.AreEqual((100, (string)null), (kitchen.MealsPerDay, open.Blocked));
            CollectionAssert.DoesNotContain(Texts("note__text"), Dear);

            // Closed it buys nothing.
            context.Buildings.SetOpen(kitchen.Site, false);
            yield return Refreshed();
            Assert.AreEqual(kitchen.Site.OpensNext ? 700 : 0, context.Buildings.FoodDollars);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator Trails_ForgetALift_AsSoonAsItIsTakenDown()
        {
            yield return Load();
            var context = _ui.Context;
            var lift = context.Lifts.Lifts.Lifts[0];
            var trail = context.Trails.Network.Trails.First(t => t.End.LiftId == lift.Id);
            context.Selection.Select(trail);
            yield return Refreshed();
            CollectionAssert.Contains(Texts("note__text"), "Ends at " + lift.Name + " bottom station.");

            context.Lifts.RemoveLift(lift.Id); // while its card is open
            yield return Refreshed();
            CollectionAssert.Contains(Texts("note__text"), "Ends in the open: guests are left standing there.");
            foreach (var each in context.Trails.Network.Trails)
            {
                context.Selection.Select(each);
                yield return Refreshed();
                Assert.IsFalse(Texts("note__text").Any(t => t.Contains(lift.Name)), each.Name + ": " + string.Join(" | ", Texts("note__text")));
            }

            _ui.OpenAt(MainPanel.Resort, ResortWindow.Trails);
            yield return Refreshed();
            CollectionAssert.Contains(Texts("small"), "Ends in the open");
            Assert.IsFalse(Texts("small").Any(t => t.Contains(lift.Name + " ")), "nor does the list name it");
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator TheMapView_ThatWasOn_ComesBackWhenTheTrailPanelCloses()
        {
            yield return Load();
            var context = _ui.Context;
            Switch Steepness() => Find<Switch>("switch");
            foreach (var way in new System.Action[] { () => _ui.Open(MainPanel.Trails), () => _ui.Open(MainPanel.Money), () => context.Trails.Deactivate() })
            {
                _ui.Open(MainPanel.Trails);
                yield return Refreshed();
                Click(Steepness());
                yield return Refreshed();
                Assert.AreEqual((MapView.Steepness, true), (context.Views.Current, context.Terrain.SlopeOverlayVisible));
                Assert.IsTrue(Steepness().ClassListContains("switch--on"));
                way();
                yield return Refreshed();
                Assert.AreEqual((MapView.None, false), (context.Views.Current, context.Terrain.SlopeOverlayVisible), "the mountain has its own colors again");
                if (_ui.Current != MainPanel.None) _ui.Open(_ui.Current);
            }

            // Over another view it is only a guest.
            _ui.Open(MainPanel.Trails);
            context.Views.Show(MapView.Difficulty);
            Click(Steepness());
            Assert.AreEqual(MapView.Steepness, context.Views.Current);
            Click(Steepness());
            Assert.AreEqual((MapView.Difficulty, false), (context.Views.Current, context.Terrain.SlopeOverlayVisible), "switched off");
            Click(Steepness());
            _ui.Open(MainPanel.Trails);
            yield return Refreshed();
            Assert.AreEqual((MapView.Difficulty, false), (context.Views.Current, context.Terrain.SlopeOverlayVisible), "or gone with the panel");

            // The map's own panel starts from what is on, and takes it away with it.
            _ui.Open(MainPanel.MapViews);
            yield return Refreshed();
            Assert.AreEqual(MapView.Difficulty, context.Views.Current);
            _ui.Open(MainPanel.MapViews);
            yield return Refreshed();
            Assert.AreEqual(MapView.None, context.Views.Current);
            yield return Leave();
        }

        IEnumerator RunTheDay()
        {
            int day = Business.Day;
            for (int i = 0; Business.Day == day && i < 400; i++)
            {
                _ui.Traffic.AdvanceTicks(2_000);
                yield return null;
            }

            Assert.AreEqual((day + 1, DayPhase.Planning), (Business.Day, Business.Phase), "the day is over");
            for (int i = 0; i < 3; i++) yield return Refreshed();
        }

        string[] Texts(string cssClass) => Root.Query<Label>(className: cssClass).Build().Where(Showing).Select(l => l.text).ToArray();

        /// <summary>Step 11.3: the evening's profit leads to its lines, and every line to the postings that make it, to the cent.</summary>
        [UnityTest, Timeout(300_000)]
        public IEnumerator Accounts_EveryLineOpensToThePostingsThatMakeIt()
        {
            yield return Load(b => b.FixedModifiers = DemandModifiers.Neutral); // on a busy day the kitchen sells out at noon, and a row goes with it
            Click(ButtonSaying("Open the resort"));
            _ui.Traffic.Clock.Pause();
            ListRow[] Lines() => Root.Query<ListRow>(className: "listrow--account").Build().Where(r => Showing(r) && r.Q<Meter>() != null).ToArray();
            ListRow LineOf(LedgerCategory category) => Lines().Single(r => r.Q<Label>().text == AccountsPage.NameOf(category));

            // While the day runs the figures change in rows that stay, or they could not be clicked.
            _ui.Traffic.AdvanceTicks(3 * 36_000);
            _ui.OpenAt(MainPanel.Money, MoneyWindow.Accounts);
            yield return Refreshed();
            var tickets = LineOf(LedgerCategory.Tickets);
            string noon = tickets.Query<Label>().Build().Last().text;
            _ui.Traffic.AdvanceTicks(9_000);
            yield return Refreshed();
            Assert.AreSame(tickets, LineOf(LedgerCategory.Tickets), "the row is still there");
            string now = tickets.Query<Label>().Build().Last().text;
            Assert.AreEqual(Kit.Dollars(Business.Report(ReportPeriod.Today).Of(LedgerCategory.Tickets)), now);
            Assert.AreNotEqual(noon, now, "with the new figure");

            yield return RunTheDay();
            Click(ButtonSaying("Accounts"));
            yield return Refreshed();
            Assert.AreEqual(MainPanel.Money, _ui.Current, "the report leads to the accounts");
            Assert.AreEqual("Last day", Root.Query<Button>(className: "pill--on").Build().Where(Showing).Single().text);
            var report = Business.LastDay.Report;
            Assert.AreEqual(Kit.Dollars(System.Math.Abs(report.OperatingProfitCents)), Text("accounts__profit"));
            long profit = 0;
            int lines = 0, postings = 0;
            for (int i = 0; i < LedgerCategories.Count; i++)
            {
                var category = (LedgerCategory)i;
                if (LedgerCategories.ProfitSign(category) == 0 || LedgerCategories.Section(category) == LedgerSection.Financing || report.Of(category) == 0) continue;
                var line = LineOf(category);
                Assert.AreEqual(Kit.Dollars(report.Of(category)), line.Query<Label>().Build().Last().text, category + ": the line");
                Click(line);
                yield return null;
                var entries = (List<LedgerEntry>)Find<ListView>("list").itemsSource;
                Assert.IsTrue(entries.Count > 0 && entries.All(e => e.Category == category && e.Day == 1), category + ": its postings of that day");
                Assert.AreEqual(report.Of(category), entries.Sum(e => e.Cents), category + ": they add up to the line");
                profit += entries.Sum(e => e.ProfitCents);
                postings += entries.Count;
                lines++;
            }

            Assert.AreEqual(Lines().Length, lines, "every line was opened");
            Assert.AreEqual(report.OperatingProfitCents, profit, "and all of them to the evening's profit");
            TestContext.WriteLine($"{lines} lines, {postings} postings, profit {ChairliftCo.Core.Economy.Money.Format(profit)}");

            // In the evening the guests' window asks the guests the report asked.
            _ui.OpenAt(MainPanel.Guests, 0);
            yield return Refreshed();
            Assert.AreEqual(Kit.Number(Business.LastDay.Visitors.AverageSatisfaction), Text("mood__score"));
            yield return Leave();
        }

        /// <summary>What stands in the way of a new day is said on its button, and neither the menu nor a key can hold up or spoil what is behind it.</summary>
        [UnityTest]
        public IEnumerator TheDay_WaitsForOverdueBills_PutsTheMenuAway_AndTheInterfaceCanBeSwitchedOff()
        {
            yield return Load();
            yield return Refreshed();
            var context = _ui.Context;
            var funds = Business.Funds;
            funds.Charge(LedgerCategory.Overhead, 60_000, LedgerSource.Resort, "A bill larger than the cash");
            for (int day = 0; day < 2; day++) Business.Solvency.EndDay(funds.BalanceCents, Business.WithinReach, funds.Settings.Financing);
            Assert.AreEqual(SolvencyState.MustSettle, Business.Solvency.State);
            yield return Refreshed();
            var open = (PuffButton)ButtonSaying("Open the resort");
            Assert.IsNotNull(open.Blocked);
            Assert.AreEqual((Business.CashWarning(), "Pay the bills first"), (open.Blocked, Text("status__opentext")));
            Click(open);
            yield return null;
            Assert.AreEqual(DayPhase.Planning, Business.Phase);
            Business.Bank.Borrow(20_000);
            yield return Refreshed();
            Assert.IsNull(open.Blocked, "they were paid with borrowed money");

            // The keys that move the camera do not walk into the trail's name, where the letters after them would be typed.
            _ui.Open(MainPanel.Trails);
            yield return Refreshed();
            foreach (var way in new[] { NavigationMoveEvent.Direction.Up, NavigationMoveEvent.Direction.Left, NavigationMoveEvent.Direction.Down, NavigationMoveEvent.Direction.Right })
            {
                using var move = NavigationMoveEvent.GetPooled(way);
                move.target = Root;
                Root.SendEvent(move);
                yield return null;
                Assert.IsNull(Root.focusController.focusedElement, way + " takes hold of something");
            }

            _ui.Open(MainPanel.Menu);
            yield return null;
            Click(open);
            yield return null;
            Assert.AreEqual((DayPhase.Open, MainPanel.None, false), (Business.Phase, _ui.Current, _ui.Traffic.Clock.IsPaused), "the day runs and the menu is gone");

            // A stopped lift takes the switch at its word: it closes when it goes on, and costs only its upkeep from then on.
            var lift = context.Lifts.Lifts.Lifts[0];
            Switch Knob() => Find<Switch>("switch");
            string Cost() => Root.Query<Fact>().Build().Where(Showing).Select(f => f.Query<Label>().Build().Select(l => l.text).ToArray()).Single(t => t[0] == "Costs a day")[1];
            context.Selection.Select(lift);
            yield return Refreshed();
            Assert.AreEqual(Funds.Format((long)System.Math.Round(lift.Quote.DailyUpkeep + lift.Quote.HourlyRunning * 7.0)), Cost());
            Click(ButtonSaying("Emergency stop"));
            yield return Refreshed();
            Assert.IsTrue(Knob().ClassListContains("switch--on"));
            Click(Knob());
            yield return Refreshed();
            Assert.IsFalse(Knob().ClassListContains("switch--on"), "the switch stays where it was put");
            Assert.AreEqual((LiftState.Stopped, Funds.Format(lift.Quote.DailyUpkeep)), (lift.Operation.State, Cost()));
            Click(ButtonSaying("Go on"));
            yield return Refreshed();
            Assert.AreNotEqual(LiftState.Open, lift.Operation.State);

            // Without the interface the readouts for development are back; it can come back as well.
            _ui.enabled = false;
            yield return null;
            Assert.IsNull(_ui.Context);
            Assert.IsTrue(_ui.InspectionPanel.enabled && _ui.BusinessPanel.enabled);
            _ui.enabled = true;
            yield return Refreshed();
            Click(ButtonSaying("Money"));
            yield return Refreshed();
            Assert.AreEqual(MainPanel.Money, _ui.Current);
            Assert.AreEqual(Kit.Dollars(funds.BalanceCents), Text("status__cash"));
            yield return Leave();
        }

        /// <summary>A release leaves the tools for development out of its scene (ReleaseScene, D108).</summary>
        /// <summary>The pixel in the middle of a part of the interface.</summary>
        Vector2 PixelOn(VisualElement e)
        {
            var pixels = _ui.Context.View.pixelRect;
            var at = Root.WorldToLocal(e.worldBound.center);
            return new Vector2(pixels.x + at.x / Root.layout.width * pixels.width, pixels.y + (1f - at.y / Root.layout.height) * pixels.height);
        }

        /// <summary>How the pointer looks at a place on the screen.</summary>
        PointerLook LookAt(Vector2 pixel)
        {
            var frame = PointerFrame.At(pixel);
            frame.OverUi = _ui.Covers(pixel);
            _ui.Point(frame);
            return _ui.Pointer.Look;
        }

        PointerLook LookOn(VisualElement e) => LookAt(PixelOn(e));

        /// <summary>A place on the screen where the pointer is on nothing but snow.</summary>
        Vector2 Snow()
        {
            var pixels = _ui.Context.View.pixelRect;
            for (int i = 0; i < 400; i++)
            {
                var at = new Vector2(pixels.width * (0.3f + 0.4f * (i % 20) / 20f), pixels.height * (0.35f + 0.4f * (i / 20) / 20f));
                if (!_ui.Covers(at) && new WorldPicker(_ui.Context).At(at) == null && _ui.Context.Terrain.Picker.TryRaycast(Exact(_ui.Context.View.ScreenPointToRay(at).origin), Exact(_ui.Context.View.ScreenPointToRay(at).direction), 9000, out _)) return at;
            }

            Assert.Fail("no bare snow in the middle of the screen");
            return default;
        }

        static Vector3d Exact(Vector3 v) => new Vector3d(v.x, v.y, v.z);

        [UnityTest]
        public IEnumerator ThePointer_SaysWhatAClickWouldDo_AndClosesItsHandOnWhatItDrags()
        {
            yield return Load();
            yield return Refreshed();
            Assert.IsTrue(_ui.Pointer.HasPictures, "the style sheet names the pictures");
            _ui.ShowWelcome(); // it lies over the middle of the screen
            yield return Refreshed();
            Assert.AreEqual(PointerLook.Hand, LookOn(ButtonSaying("I know my way")));
            Click(ButtonSaying("I know my way"));
            yield return null;
            var snow = Snow();
            Assert.AreEqual(PointerLook.Arrow, LookAt(snow), "nothing to click on bare snow");
            Assert.AreEqual(PointerLook.Arrow, LookAt(new Vector2(-50f, -50f)));

            // the interface: buttons, what opens something without being a button, and what is only there to be read
            Assert.AreEqual(PointerLook.Hand, LookOn(ButtonSaying("Open the resort")));
            Assert.AreEqual(PointerLook.Hand, LookOn(Find<VisualElement>("status__money")));
            Assert.AreEqual(PointerLook.Hand, LookOn(Find<VisualElement>("status__datewell")));
            Assert.AreEqual(PointerLook.Hand, LookOn(Find<VisualElement>("goal__head")));
            Assert.AreEqual(PointerLook.Arrow, LookOn(Find<VisualElement>("goal__body")), "figures are only read");

            // the world: a lift opens its card, its station can be found from the camera
            var lift = _ui.Context.Lifts.Lifts.Lifts[0];
            Vector2 station = _ui.Context.View.WorldToScreenPoint(_ui.Context.Places.StationOf(lift, false).center);
            Assert.AreEqual(PointerLook.Hand, LookAt(station), "the lower station of " + lift.Name);

            // dragging and turning the mountain, also when the pointer runs over a button
            var camera = _ui.CameraController;
            PointerLook Steered(Vector2 from, Vector2 to, bool turns)
            {
                var input = new Core.Viewing.CameraInput();
                camera.Steer(new Runtime.Viewing.CameraPointer { Position = from, Pressed = true, Drags = !turns, Turns = turns }, ref input);
                camera.Steer(new Runtime.Viewing.CameraPointer { Position = to, Drags = !turns, Turns = turns }, ref input);
                return LookOn(ButtonSaying("Open the resort"));
            }

            Assert.AreEqual(PointerLook.Grab, Steered(snow, snow + new Vector2(60f, 10f), false));
            Assert.AreEqual(PointerLook.Turn, Steered(snow, snow + new Vector2(60f, 10f), true));
            camera.LetGo();
            Assert.AreEqual(PointerLook.Hand, LookOn(ButtonSaying("Open the resort")));

            // a window: its page is read, what it lists opens, and what cannot be used now promises nothing
            _ui.OpenAt(MainPanel.Money, MoneyWindow.Bank);
            yield return Refreshed();
            var blocked = Root.Query<PuffButton>().Build().Where(b => Showing(b) && b.Blocked != null && b.worldBound.width > 1f).FirstOrDefault();
            Assert.IsNotNull(blocked, "without a loan there is nothing to pay back");
            Assert.AreEqual(PointerLook.Arrow, LookOn(blocked));
            var header = Find<VisualElement>("window__header");
            Assert.AreEqual(PointerLook.Arrow, LookOn(Find<Label>("window__title")));
            header.CapturePointer(PointerId.mousePointerId);
            Assert.AreEqual(PointerLook.Grab, LookAt(snow), "a window held by its header");
            header.ReleasePointer(PointerId.mousePointerId);
            _ui.Open(MainPanel.Money);

            // building: what is drawn begins on the snow, so nothing is promised there
            _ui.Open(MainPanel.Trails);
            yield return Refreshed();
            Assert.AreEqual(PointerLook.Arrow, LookAt(snow));
            _ui.Open(MainPanel.Trails);

            // a name to be typed
            _ui.Context.Selection.Select(_ui.Context.Trails.Network.Trails[0]);
            yield return Refreshed();
            Click(Up<Button>(Find<VisualElement>("icon--pencil")));
            yield return Refreshed();
            Assert.AreEqual(PointerLook.Text, LookOn(Find<TextField>("field")), "the trail's name");

            // switched off, the system has its own pointer back
            _ui.enabled = false;
            Assert.IsNull(_ui.Pointer);
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator Menu_OffersNoReadouts_WhereThereAreNone_AndTheGameIsWhole()
        {
            yield return Load(b =>
            {
                Object.DestroyImmediate(Object.FindAnyObjectByType<ChairliftCo.Runtime.Inspection.BusinessPanel>());
                Object.DestroyImmediate(Object.FindAnyObjectByType<ChairliftCo.Runtime.Inspection.TerrainInspectionPanel>());
                Object.DestroyImmediate(Object.FindAnyObjectByType<ChairliftCo.Runtime.Construction.TerrainPickingMode>());
            });
            _ui.Open(MainPanel.Menu);
            yield return Refreshed();
            Assert.IsFalse(Root.Query<Label>().Build().Any(l => l.text == "Developer readouts"));
            Assert.AreEqual(1, Root.Query<Label>().Build().Where(l => l.text == "Waiting times at the lifts").ToList().Count);
            _ui.Open(MainPanel.Menu);
            foreach (var (panel, on) in new (MainPanel, System.Func<bool>)[] { (MainPanel.Lifts, () => _ui.Context.Lifts.IsActive), (MainPanel.Trails, () => _ui.Context.Trails.IsActive), (MainPanel.Buildings, () => _ui.Context.Buildings.IsActive) })
            {
                _ui.Open(panel);
                yield return Refreshed();
                Assert.IsTrue(on(), panel + " can be built");
            }

            _ui.Open(MainPanel.Buildings);
            Click(ButtonSaying("Open the resort"));
            _ui.Traffic.AdvanceTicks(6_000);
            yield return Refreshed();
            Assert.AreEqual(DayPhase.Open, Business.Phase);
            Assert.Greater(_ui.Traffic.Guests.Roster.Present, 0);
            yield return Leave();
        }

        /// <summary>Steps 9.2 and 9.3: the status says what part of the day it is; the camera and the panels work while time stands still; and the menu does not undo a pause of the player's.</summary>
        [UnityTest, Timeout(300_000)]
        public IEnumerator TheDaysStages_AreShown_AndAPauseOfThePlayersStays()
        {
            yield return Load();
            Click(ButtonSaying("Open the resort"));
            var clock = _ui.Traffic.Clock;
            var times = Find<VisualElement>("status__time").Query<PuffButton>().Build().ToList(); // pause, the four speeds, and the two ways to skip
            Assert.AreEqual(7, times.Count);
            yield return Refreshed();
            Assert.AreEqual("Open until 16:00", Text("status__day"));
            Click(times[4]);
            Assert.AreEqual((420.0, false), (clock.Speed, clock.IsPaused));
            Click(times[0]);
            Assert.IsTrue(clock.IsPaused);

            // While time stands still the camera moves and the panels open; the resort does not go on.
            double at = _ui.Traffic.LiftSeconds;
            long cash = Business.Funds.BalanceCents;
            _ui.Context.Selection.Select(_ui.Context.Lifts.Lifts.Lifts[0]);
            _ui.Open(MainPanel.Season);
            for (int i = 0; i < 4; i++) yield return Refreshed();
            Assert.AreEqual((at, cash, MainPanel.Season), (_ui.Traffic.LiftSeconds, Business.Funds.BalanceCents, _ui.Current));
            Business.SetTicketPrice(70);
            Assert.AreEqual(70, Business.Prices.TicketDollars);

            // The menu stops the clock and lets it go on, but what the player does to it meanwhile stays.
            Click(times[1]);
            Assert.IsFalse(clock.IsPaused);
            _ui.Open(MainPanel.Menu);
            Assert.IsTrue(clock.IsPaused);
            _ui.Open(MainPanel.Menu);
            Assert.IsFalse(clock.IsPaused, "the menu's own pause ends with it");
            _ui.Open(MainPanel.Menu);
            Click(times[1]);
            Assert.IsFalse(clock.IsPaused);
            Click(times[0]);
            _ui.Open(MainPanel.Menu);
            Assert.IsTrue(clock.IsPaused, "the player's pause does not");

            void Until(double hour) => _ui.Traffic.AdvanceTicks((long)System.Math.Round(((hour - 9.0) * 3_600.0 - _ui.Traffic.LiftSeconds) * 10.0));
            Until(12.0);
            yield return null;
            Until(15.1);
            yield return Refreshed();
            Assert.AreEqual("Ticket sales over", Text("status__day"));
            Until(15.6);
            yield return Refreshed();
            Assert.AreEqual("Last chair at 16:00", Text("status__day"));
            Until(16.02);
            yield return Refreshed();
            StringAssert.StartsWith("Closed, ", Text("status__day"));
            StringAssert.EndsWith(" leaving", Text("status__day"));
            yield return RunTheDay();
            Assert.IsTrue(clock.IsPaused, "the clock stops every evening");
            Assert.AreEqual("Thu, Nov 26 is over", Texts("window__title").Single());
            yield return Leave();
        }

        /// <summary>Step 9.1: after a winter's last day no day opens until the player has looked back on it and goes on; the next winter keeps what the resort is.</summary>
        [UnityTest, Timeout(300_000)]
        public IEnumerator TheWinterEnds_WithALookBack_AndGoesOnToTheNext()
        {
            // Thanksgiving weekend of 2026 is all of this short winter.
            yield return Load(b => b.Funds.Settings.Region.Season = new SeasonSettings { Opens = DateRule.Nth(4, System.DayOfWeek.Thursday, 11), Closes = DateRule.Nth(4, System.DayOfWeek.Thursday, 11).Plus(1) });
            yield return Refreshed();
            Assert.AreEqual(("Thu, Nov 26", "Thanksgiving"), (Text("status__date"), Text("status__season")));
            Business.Bank.Borrow(5_000);
            Click(ButtonSaying("Open the resort"));
            yield return RunTheDay();
            Assert.IsNull(Business.SeasonEnded);
            Click(ButtonSaying("Open Fri, Nov 27"));
            yield return Refreshed();
            Assert.AreEqual(("Fri, Nov 27", "Thanksgiving"), (Text("status__date"), Text("status__season")));
            yield return RunTheDay();

            var winter = Business.SeasonEnded;
            Assert.AreEqual((2, Business.Days.Sum(d => d.Visitors.Admitted)), (winter.Days.Count, winter.Guests));
            Assert.AreEqual(("Fri, Nov 27", "Winter 2026 is over"), (Text("status__date"), Text("status__season")));
            Assert.IsFalse(Business.OpenDay(), "the winter is over");
            Click(ButtonSaying("How the winter went"));
            yield return Refreshed();
            Assert.AreEqual("Winter 2026 is over", Texts("window__title").Single(), "the evening's report made way");
            CollectionAssert.Contains(Texts("tile__value"), Kit.Change(winter.Report.OperatingProfitCents));
            CollectionAssert.Contains(Texts("tile__value"), Kit.Number(winter.Guests));

            var (cash, debt, fame, lifts, trails, buildings) = (Business.Funds.BalanceCents, Business.Funds.Ledger.DebtCents, Business.Reputation.Score,
                _ui.Context.Lifts.Lifts.Lifts.Count, _ui.Context.Trails.BuiltTrails.Count, _ui.Context.Buildings.Plan.Sites.Count);
            Click(ButtonSaying("Look around first"));
            yield return Refreshed();
            Assert.AreEqual((0, "The winter is over"), (Texts("window__title").Length, Text("status__open")), "building goes on in between");
            Click(ButtonSaying("The winter is over"));
            yield return Refreshed();
            Click(ButtonSaying("On to winter 2027"));
            Cover(100.0); // the summer took the snow
            yield return Refreshed();
            Assert.IsNull(Business.SeasonEnded);
            Assert.AreEqual(("Thu, Nov 25", "Thanksgiving", "Open the resort"), (Text("status__date"), Text("status__season"), Text("status__open")));
            Assert.AreEqual((cash, debt, fame, lifts, trails, buildings), (Business.Funds.BalanceCents, Business.Funds.Ledger.DebtCents, Business.Reputation.Score,
                _ui.Context.Lifts.Lifts.Lifts.Count, _ui.Context.Trails.BuiltTrails.Count, _ui.Context.Buildings.Plan.Sites.Count), "the summer changes nothing");
            Click(ButtonSaying("Open the resort"));
            Assert.AreEqual((DayPhase.Open, 3), (Business.Phase, Business.Day));
            yield return Leave();
        }

        /// <summary>Step 9.5: the calendar shows busy days before they come, and what they were once they are over.</summary>
        [UnityTest]
        public IEnumerator TheCalendar_ShowsBusyDays_AndEveryDayCanBeLookedAt()
        {
            yield return Load(b => b.FixedWeather = _ => ChairliftCo.Core.Weather.DayWeather.Calm); // the dates alone: Thanksgiving is often a powder day
            yield return Refreshed();
            Assert.AreEqual("Thanksgiving", Text("status__season"), "the first day is a holiday");
            Click(Up<Plate>(Find<Label>("status__date")));
            yield return Refreshed();
            var page = Root.Q<CalendarPage>();
            Assert.IsTrue(Showing(page), "the date leads to the calendar");
            string[] Says() => page.Query<Label>().Build().Where(Showing).Select(l => l.text).ToArray();
            Assert.AreEqual(("November 2026", 1), (Text("calendar__month"), page.Chosen));
            CollectionAssert.Contains(Says(), "×1.50 of an ordinary day");
            Assert.AreEqual("About " + Kit.Count((long)System.Math.Round(Business.Forecast().Total), "guest"), Text("forecast__guests"));
            Assert.AreEqual(5, page.Query<Label>(className: "calendar__guests").Build().Count(l => Showing(l) && l.resolvedStyle.visibility == Visibility.Visible && l.text != ""), "November has five days of the season");

            // A holiday ahead, then a day of its month.
            Click(ButtonSaying("Christmas"));
            yield return Refreshed();
            int feast = Business.Calendar.DayOn(new System.DateTime(2026, 12, 24)).Value;
            Assert.AreEqual(("December 2026", feast), (Text("calendar__month"), page.Chosen));
            CollectionAssert.Contains(Says(), "Thu, Dec 24");
            CollectionAssert.Contains(Says(), "×2.00 of an ordinary day");
            Assert.AreEqual("About " + Kit.Count((long)System.Math.Round(Business.ForecastFor(feast).Total), "guest"), Text("forecast__guests"));
            Assert.Greater(Business.ForecastFor(feast).Total, 1.3 * Business.Forecast().Total, "it is busier than Thanksgiving");
            Click(Up<Button>(page.Query<Label>(className: "calendar__number").Build().Where(l => Showing(l) && l.text == "8").First()));
            yield return Refreshed();
            CollectionAssert.Contains(Says(), "×0.65 of an ordinary day", "Tuesday, December 8");

            // Looking changes nothing; the finished day shows what it was.
            Assert.AreEqual((1, DayPhase.Planning), (Business.Day, Business.Phase));
            var day = Business.RunDay();
            Click(ButtonSaying("Winter"));
            yield return Refreshed();
            if (_ui.Current != MainPanel.Season) _ui.Open(MainPanel.Season);
            yield return Refreshed();
            Click(ButtonSaying("Calendar"));
            yield return Refreshed();
            Assert.AreEqual(2, page.Chosen, "the day being planned");
            Click(Up<Button>(page.Query<Label>(className: "calendar__number").Build().Where(l => Showing(l) && l.text == "26").First()));
            yield return Refreshed();
            Assert.AreEqual(Kit.Count(day.Visitors.Admitted, "guest"), Text("forecast__guests"));
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator TheMarket_KeepsWantingToCome_ApartFromGettingIn()
        {
            yield return Load();
            yield return Refreshed();
            Click(ButtonSaying("Winter"));
            yield return Refreshed();
            Click(ButtonSaying("Market"));
            yield return Refreshed();
            var forecast = Business.Forecast();
            CollectionAssert.AreEqual(new[] { "1,500 a day", "250 a day", Kit.Number(forecast.Total) }, Texts("market__value"), "the region, an ordinary day and this one");
            CollectionAssert.Contains(Root.Query<Label>().Build().Where(Showing).Select(l => l.text).ToArray(), "Nobody has come yet");

            Business.OpenDay();
            _ui.Traffic.Clock.Pause();
            _ui.Traffic.AdvanceTicks(72_000);
            yield return Refreshed();
            var visitors = _ui.Traffic.Visitors();
            int waiting = _ui.Traffic.Account().Expected, admitted = _ui.Traffic.TicketWindows.Records.Count;
            Assert.Greater(waiting, 0, "more are on their way");
            Assert.Greater(visitors.LostTotal, 0, "sixty sets are not enough for a day like this");
            Assert.AreEqual(Kit.Count(admitted, "guest") + " got in", Text("forecast__guests"));
            CollectionAssert.Contains(Root.Query<Label>().Build().Where(Showing).Select(l => l.text).ToArray(), "of " + Kit.Number(visitors.Visitors - waiting) + " who came, " + Kit.Number(waiting) + " still on their way");
            TestContext.WriteLine(visitors.Describe());
            Click(ButtonSaying("No rental gear left"));
            yield return Refreshed();
            Assert.AreEqual(MainPanel.Buildings, _ui.Current, "a reason leads to where it can be helped");
            yield return Leave();
        }

        /// <summary>Step 9.6: the player sees what the resort is worth to the region, who comes for it by now, why, and what to build next.</summary>
        [UnityTest, Timeout(120_000)]
        public IEnumerator TheAppeal_SaysWhyTheyCome_AndWhatWouldBringMore()
        {
            yield return Load();
            yield return Refreshed();
            Click(ButtonSaying("Winter"));
            yield return Refreshed();
            Click(ButtonSaying("Appeal"));
            yield return Refreshed();
            var appeal = Business.Appeal;
            CollectionAssert.AreEqual(new[] { Kit.Number(appeal.Target) + " a day", Kit.Number(Business.Awareness.Demand) + " a day" }, Texts("market__value"), "what it is worth, and who comes for it by now");
            Assert.AreEqual(ResortAppeal.Factors, Root.Query(className: "appeal__factor").Build().Count(Showing), "every reason to come is there");
            var advice = AppealAdvice.For(appeal, Business.Economy.Region.Appeal, Business.Economy.Region.Market);
            Assert.Greater(advice.Count, 0);
            var said = Root.Query<Label>().Build().Where(Showing).Select(l => l.text).ToArray();
            foreach (var step in advice.Take(4)) CollectionAssert.Contains(said, "+" + Kit.Number(step.Guests) + " a day");
            Click(ButtonSaying("Another lift"));
            yield return Refreshed();
            Assert.AreEqual(MainPanel.Lifts, _ui.Current, "advice leads to where it can be done");
            yield return Leave();
        }

        /// <summary>Step 9.7: the day's weather stands in the status panel in one row; a click unfolds all of it.</summary>
        [UnityTest, Timeout(120_000)]
        public IEnumerator TheWeather_IsInTheStatusPanel_AndUnfolds()
        {
            yield return Load();
            var today = Business.WeatherOn(1);
            Assert.AreEqual(today, new ChairliftCo.Core.Weather.WeatherSequence(Business.Economy.Region.Climate, Business.Guests.Seed, Business.Calendar).On(1), "from the seed, the climate and the date alone");
            yield return Refreshed();
            Assert.AreEqual(Words.Degrees(today.TemperatureAt(9.0)), Text("weather__now"), "at opening time while the player plans");
            Assert.AreEqual(Words.Degrees(today.MinC).TrimEnd('°') + "/" + Words.Degrees(today.MaxC), Text("weather__range"));
            CollectionAssert.IsEmpty(Texts("weather__detail"), "folded");

            Business.FixedWeather = _ => new ChairliftCo.Core.Weather.DayWeather(-9, -1, 12, 0, 20, 41, 0.9);
            Click(Root.Q(className: "weather"));
            yield return Refreshed();
            CollectionAssert.AreEquivalent(new[] { "−9°C", "−1°C", "12 cm", "0 mm", "41 km/h", "+56%", "no trouble expected" }, Texts("weather__detail").Where((_, i) => i != 2), "low, snow, wind now, high, rain, strongest gust, guests (12 cm the day before as well), lifts");
            Assert.AreEqual("Powder day! Snow", Text("weather__title"));
            Assert.AreEqual(MainPanel.None, _ui.Current, "the row unfolds in its place");
            Assert.IsTrue(Business.OpenDay());
            _ui.Traffic.Clock.Pause();
            _ui.Traffic.AdvanceTicks(18_000);
            yield return Refreshed();
            Assert.AreEqual(Words.Degrees(Business.WeatherOn(1).TemperatureAt(9.5)), Text("weather__now"), "it changes through the day");
            Click(Root.Q(className: "weather"));
            yield return Refreshed();
            CollectionAssert.IsEmpty(Texts("weather__detail"));
            yield return Leave();
        }

        /// <summary>The gate of M11: a bottleneck is found, something is done about it, and the next evening shows that it worked, with what the player sees and clicks alone.</summary>
        /// <summary>The forecast (Step 9.9): from the status panel, day by day, and looking at it changes nothing.</summary>
        [UnityTest, Timeout(120_000)]
        public IEnumerator TheForecast_OpensFromTheStatusPanel_AndOnlyLooks()
        {
            yield return Load();
            var storm = new ChairliftCo.Core.Weather.DayWeather(-9, -4, 75, 0, 45, 72, 1.0);
            Business.FixedWeather = day => day == 2 ? storm : ChairliftCo.Core.Weather.DayWeather.Calm;
            yield return Refreshed();
            long cash = Business.Funds.BalanceCents;
            double today = Business.Forecast().Total;
            Click(Root.Q<Button>("forecast"));
            yield return Refreshed();
            Assert.AreEqual(MainPanel.Season, _ui.Current);
            var tiles = Root.Query<Button>(className: "forecast__day").Build().Where(t => Showing(t) && t.visible).ToList();
            CollectionAssert.AreEqual(new[] { "Thu", "Fri", "Sat", "Sun", "Mon", "Tue", "Wed", "Thu" }, tiles.Select(t => t.Q<Label>(className: "forecast__weekday").text), "today and seven more");
            Assert.AreEqual("TODAY, AS IT IS", Text("forecast__when"));
            string Of(string name) => Root.Query<Line>().Build().Where(Showing).Select(l => l.Query<Label>().Build().Select(x => x.text).ToArray()).First(t => t[0] == name)[1];
            Assert.AreEqual(("−4°C", "0 cm"), (Of("Lowest"), Of("Snow")));

            string[] Said() => Root.Q(className: "forecast__card").Query<Label>().Build().Where(Showing).Select(l => l.text).ToArray();
            Click(tiles[1]);
            yield return Refreshed();
            Assert.AreEqual(("FORECAST FOR TOMORROW", "Extreme snowstorm"), (Text("forecast__when"), Text("forecast__state")));
            StringAssert.Contains(" to ", Of("Lowest"));
            StringAssert.EndsWith("%", Of("Closed by the weather"));
            StringAssert.StartsWith("wind hold ", Of(_ui.Context.Lifts.Lifts.Lifts[0].Name));
            var first = Said();
            Click(tiles[2]);
            yield return Refreshed();
            StringAssert.EndsWith("%", Of("Powder day"));

            // Closed and opened again it says the same, and nothing else has moved.
            _ui.Open(MainPanel.Season);
            yield return Refreshed();
            Assert.AreEqual(MainPanel.None, _ui.Current);
            Click(Root.Q<Button>("forecast"));
            yield return Refreshed();
            Click(Root.Query<Button>(className: "forecast__day").Build().Where(Showing).ToList()[1]);
            yield return Refreshed();
            CollectionAssert.AreEqual(first, Said());
            Assert.AreEqual((cash, today, 1, DayPhase.Planning), (Business.Funds.BalanceCents, Business.Forecast().Total, Business.Day, Business.Phase));
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator TheWeather_ClosesTheResort_WithAReport_AndPowderFollows()
        {
            yield return Load();
            Business.FixedWeather = day => day == 1 ? new ChairliftCo.Core.Weather.DayWeather(-9, -4, 70, 0, 35, 55, 1.0) : ChairliftCo.Core.Weather.DayWeather.Calm;
            Cover(100.0); // other weather is another winter
            yield return Refreshed();
            Assert.AreEqual(("Stay closed today", "70 cm of snow: too much to open"), (Text("status__open"), Text("status__opentext")));
            Click(Root.Q(className: "weather"));
            yield return Refreshed();
            CollectionAssert.IsSubsetOf(new[] { "nobody comes", "closed" }, Texts("weather__detail"));
            CollectionAssert.Contains(Texts("alert__title"), "The weather closes the resort");
            Click(Up<Plate>(Root.Query<Label>(className: "alert__title").Build().Single(l => Showing(l) && l.text == "The weather closes the resort")));
            yield return Refreshed();
            Assert.AreEqual(MainPanel.Resort, _ui.Current, "the alert leads to the lifts");
            _ui.Open(MainPanel.Resort);

            long before = Business.Funds.BalanceCents;
            Click(ButtonSaying("Stay closed today"));
            yield return Refreshed();
            Assert.AreEqual((2, DayPhase.Planning, true), (Business.Day, Business.Phase, _ui.Traffic.Clock.IsPaused), "the day is over at once");
            Assert.Less(Business.Funds.BalanceCents, before);
            Assert.AreEqual("Thu, Nov 26: closed by the weather", Texts("window__title").Single());
            Assert.IsTrue(Texts("note__text").Any(t => t.Contains("kept the resort closed (70 cm of snow)")), string.Join(" | ", Texts("note__text")));
            StringAssert.StartsWith("the weather kept about ", Texts("tile__small").First(t => t.Contains("weather")));
            Assert.AreEqual("+60%", Texts("weather__detail").First(t => t.EndsWith("%")), "powder the day after");
            CollectionAssert.Contains(Texts("alert__title"), "Powder day!");
            Assert.AreEqual("Open the resort", Text("status__open"));

            // The winter keeps the closed day on record.
            Click(ButtonSaying("Plan first"));
            _ui.OpenAt(MainPanel.Season, SeasonWindow.Calendar);
            yield return Refreshed();
            Click(Root.Query<Button>(className: "calendar__cell").Build().Single(c => c.visible && c.Q<Label>(className: "calendar__number").text == "26" && c.ClassListContains("calendar__cell--past")));
            yield return Refreshed();
            Assert.IsTrue(Texts("note__text").Any(t => t.StartsWith("Closed: 70 cm of snow.")), string.Join(" | ", Texts("note__text")));
            yield return Leave();
        }

        [UnityTest]
        public IEnumerator TheWind_StopsTheChair_TheAlertLeadsToIt_AndTheMarketCountsWhoWasLost()
        {
            yield return Load();
            Business.FixedWeather = _ => new ChairliftCo.Core.Weather.DayWeather(-4, 2, windKmh: 35, gustKmh: 75, gustHour: 11.0, gustHours: 2.0);
            Cover(100.0); // other weather is another winter
            var lift = _ui.Context.Lifts.Lifts.Lifts[0];
            Label Alert(string title) => Root.Query<Label>(className: "alert__title").Build().Where(l => Showing(l) && l.text == title).ToList().SingleOrDefault();
            yield return Refreshed();
            Assert.IsNotNull(Alert(lift.Name + " will stand still"), string.Join(" | ", Texts("alert__title")));
            _ui.Context.Selection.Select(lift);
            yield return Refreshed();
            Assert.IsTrue(Texts("note__text").Any(t => t.StartsWith("Wind hold today from ")), string.Join(" | ", Texts("note__text")));
            string Of(string name) => Root.Query<Fact>().Build().Where(Showing).Select(f => f.Query<Label>().Build().Select(l => l.text).ToArray()).Single(t => t[0] == name)[1];
            Assert.AreEqual(("45 km/h", "65 km/h"), (Of("Slows down at"), Of("Stops at")));
            _ui.Context.Selection.Clear();

            Assert.IsTrue(Business.OpenDay());
            _ui.Traffic.Clock.Pause();
            _ui.Traffic.AdvanceTicks(72_000);
            for (int i = 0; i < 3; i++) yield return Refreshed();
            Assert.AreEqual((LiftState.WindHold, true), (lift.Operation.State, _ui.Traffic.AdmissionsSuspended));
            Assert.AreEqual("Lifts on wind hold", Text("status__day"));
            Assert.IsNull(Alert(lift.Name + " is on wind hold"), "told once");
            Click(Up<Plate>(Alert("Every lift is on wind hold")));
            yield return Refreshed();
            Assert.AreSame(lift, _ui.Context.Selection.Lift);
            Assert.IsTrue(Texts("note__text").Any(t => t.StartsWith("Too much wind: nobody gets on.")), string.Join(" | ", Texts("note__text")));
            Click(Root.Q(className: "weather"));
            for (int i = 0; i < 2; i++) yield return Refreshed();
            var camera = Root.Q(className: "camera-place").worldBound;
            Assert.LessOrEqual(Root.Query(className: "side").Build().Single(Showing).worldBound.yMax, camera.yMin, "the unfolded weather covers nothing of the card");
            Assert.LessOrEqual(camera.yMax, Root.Q(className: "status-place").worldBound.yMin, "nor the camera buttons");

            _ui.OpenAt(MainPanel.Season, SeasonWindow.Market);
            yield return Refreshed();
            CollectionAssert.Contains(Texts("bold"), "Every lift was on wind hold");
            Assert.IsTrue(Texts("line__name").Any(t => t.StartsWith("Strong wind, ×")), string.Join(" | ", Texts("line__name")));
            yield return Leave();
        }

        [UnityTest, Timeout(300_000)]
        public IEnumerator Bottleneck_OfRentalGear_IsOverWithAShop_ThatDayAndTheNextMorning()
        {
            yield return Load(b => b.FixedModifiers = DemandModifiers.Neutral);
            var context = _ui.Context;
            var tool = context.Buildings;
            Click(ButtonSaying("Open the resort"));
            _ui.Traffic.Clock.Pause();
            for (int i = 0; i < 60 && _ui.Traffic.Visitors().Lost.All(l => l.Key != "no rental sets left" || l.Value < 5); i++)
            {
                _ui.Traffic.AdvanceTicks(2_000);
                yield return null;
            }

            yield return Refreshed();
            var dry = AlertSaying("Base Lodge is out of gear");
            Assert.IsNotNull(dry, string.Join(" | ", Texts("alert__title")));
            Click(dry);
            yield return Refreshed();
            const string NoGear = "No gear left. A rental shop or a larger building would help.";
            CollectionAssert.Contains(Texts("note__text"), NoGear);

            tool.Draft.SetKind(FacilityKind.RentalShop);
            FacilitySite shop = null;
            for (double north = 330; north <= 480 && shop == null; north += 10)
            for (double east = 1270; east <= 1460 && shop == null; east += 10)
                if (!tool.Check(tool.Draft.At(new MapPoint(east, north))).HasErrors) shop = tool.TryPlace(new MapPoint(east, north));
            Assert.IsNotNull(shop, tool.LastMessage);
            yield return new WaitForSecondsRealtime(3.4f); // the time an alert is held
            yield return Refreshed();
            Assert.IsNull(AlertSaying("Base Lodge is out of gear"), "whoever comes now gets a set at the shop");
            CollectionAssert.DoesNotContain(Texts("note__text"), NoGear);

            yield return RunTheDay();
            Assert.GreaterOrEqual(Business.LastDay.Visitors.Lost.Single(l => l.Key == "no rental sets left").Value, 5);
            Assert.IsFalse(Texts("alert__title").Any(t => t.Contains("rental gear")), "nothing is left to do about it: " + string.Join(" | ", Texts("alert__title")));
            yield return Leave();
        }

        [UnityTest, Timeout(300_000)]
        public IEnumerator Bottleneck_IsSeenInTheEvening_PutRightFromItsAlert_AndGoneTheNextEvening()
        {
            yield return Load(b => b.FixedModifiers = DemandModifiers.Neutral); // two days alike but for the meals
            Click(ButtonSaying("Open the resort"));
            yield return RunTheDay();
            Assert.AreEqual("Thu, Nov 26 is over", Texts("window__title").Single());
            Assert.IsTrue(Texts("note__text").Any(t => t.Contains("wanted a meal and got none")), "the report tells it: " + string.Join(" | ", Texts("note__text")));
            long first = Business.LastDay.Report.OperatingProfitCents;

            // The alert is still there while the owner plans, and leads to the lodge that was sold out.
            yield return new WaitForSecondsRealtime(3.4f);
            var alert = Root.Query<Label>(className: "alert__title").Build().Where(l => Showing(l) && l.text.Contains("stayed hungry")).Single();
            Click(Up<Plate>(alert));
            yield return Refreshed();
            var lodge = _ui.Context.Selection.Building;
            Assert.IsNotNull(lodge, "the alert leads to a building");
            var kitchen = _ui.Context.Buildings.Restaurants.Of(lodge.Id);
            int before = kitchen.MealsPerDay, hungry = kitchen.LeftHungry;
            Assert.Greater(hungry, 0);
            int clicks = hungry / 10 + 2; // ten meals a click, and some to spare: no two days are the same
            for (int i = 0; i < clicks; i++) Click(Root.Query<Stepper>().Build().Where(Showing).First().More);
            Assert.AreEqual(before + 10 * clicks, kitchen.MealsPerDay, clicks + " clicks on +");
            yield return new WaitForSecondsRealtime(3.4f);
            yield return Refreshed();
            Assert.IsFalse(Texts("alert__title").Any(t => t.Contains("stayed hungry")), "enough was done about it");

            Click(ButtonSaying("Open the resort"));
            yield return RunTheDay();
            Assert.AreEqual("Fri, Nov 27 is over", Texts("window__title").Single());
            Assert.IsFalse(Texts("note__text").Any(t => t.Contains("wanted a meal and got none")), string.Join(" | ", Texts("note__text")));
            Assert.IsFalse(Texts("alert__title").Any(t => t.Contains("stayed hungry")));
            Assert.AreEqual(0, kitchen.LeftHungry);
            TestContext.WriteLine($"{hungry} hungry with {before} meals, none with {kitchen.MealsPerDay}; profit {Kit.Dollars(first)}, then {Kit.Dollars(Business.LastDay.Report.OperatingProfitCents)}");
            yield return Leave();
        }
    }
}
