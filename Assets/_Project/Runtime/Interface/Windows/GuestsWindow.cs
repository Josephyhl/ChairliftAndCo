using System;
using System.Collections.Generic;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Overview;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The guests: how they feel and why, every one of them by name, and who comes to this mountain.</summary>
    public sealed class GuestsWindow : Window
    {
        public GuestsWindow(UiContext ui, Action close) : base("guests", T("Guests"), Palette.Green, 1080f, 700f, close,
            (T("How they feel"), new MoodPage(ui)), (T("Everyone"), new EveryonePage(ui)), (T("Who comes"), new CrowdPage(ui)))
        {
        }
    }

    /// <summary>The mood of the guests here, what made it, and what to do about the worst of it.</summary>
    public sealed class MoodPage : Page
    {
        const int Most = 8;

        readonly MoodFace _face = new MoodFace(132f);
        readonly Label _whose, _score, _word, _needs, _note, _advice, _adviceWhy;
        readonly SplitBar _split;
        readonly Share _happy, _content, _unhappy;
        readonly List<DriverRow> _rows = new List<DriverRow>();
        readonly VisualElement _page, _adviceBox;
        readonly EmptyNote _empty;
        readonly PuffButton _show;
        Action _act;

        public MoodPage(UiContext ui) : base(ui)
        {
            _whose = Kit.Text("", "soft middle wrap");
            _score = Kit.Text("", "mood__score middle");
            _word = Kit.Text("", "bold middle mood__word");
            Color happy = MoodFace.ColorOf(0.9f), content = MoodFace.ColorOf(0.55f), unhappy = MoodFace.ColorOf(0.25f);
            _split = new SplitBar(12f, happy, content, unhappy).Margin(top: 18f, bottom: 10f);
            _happy = new Share(0.92, T("Happy"));
            _content = new Share(0.55, T("Content"));
            _unhappy = new Share(0.2, T("Unhappy"));
            _needs = Kit.Text("", "wrap soft middle small").Margin(top: 12f);
            var left = new Plate(PlateLook.Card, 18f).Class("mood__card").With(_whose, Kit.Box("center", _face).Margin(top: 12f), _score, _word, _split, _happy, _content, _unhappy, _needs);
            _note = Kit.Text("", "wrap soft").Margin(bottom: 8f);
            var right = Kit.Column(Heading(T("WHAT PLEASES THEM AND WHAT BOTHERS THEM")), _note).Grow().Margin(left: 26f);
            for (int i = 0; i < Most; i++)
            {
                var row = new DriverRow(ui);
                _rows.Add(row);
                right.Add(row);
            }

            _advice = Kit.Text("", "bold wrap");
            _adviceWhy = Kit.Text("", "wrap soft small");
            _show = Kit.Push(Palette.Green, "right", "", () => _act?.Invoke(), 46f).Margin(left: 14f);
            _adviceBox = new Plate(PlateLook.Ice, 15f).Class("row mood__advice").With(new Badge("info", Palette.Blue, 42f, 21f), Kit.Column(_advice, _adviceWhy).Grow().Margin(left: 14f), _show);
            right.With(Kit.Spring(), _adviceBox);
            _page = Kit.Row(left, right).Grow();
            _page.style.alignItems = Align.Stretch;
            _empty = new EmptyNote("guests", Palette.Green, T("Nobody has been here yet"), T("Open the resort, and your guests will tell you what they think of it."));
            this.With(_page, _empty);
        }

        public override void Refresh()
        {
            var guests = Ui.Guests.Roster.Guests;
            bool planning = Ui.Planning;
            var last = Ui.Business.LastDay;
            // In the evening those who got in are asked, as the day's report does.
            bool Stayed(Guest g) => planning ? g.State == GuestState.Departed && Ui.Buildings.TicketWindows.Of(g.Id) != null : GuestNeeds.Present(g.State);
            int here = 0, happy = 0, unhappy = 0, hungry = 0, tired = 0;
            double sum = 0.0;
            foreach (var g in guests)
            {
                if (!Stayed(g)) continue;
                here++;
                double score = g.Satisfaction.Score;
                sum += score;
                if (score >= MoodSummary.HappyFrom) happy++;
                else if (score < MoodSummary.UnhappyBelow) unhappy++;
                if (!planning && g.Needs.Hungry) hungry++;
                if (!planning && g.Needs.Tired) tired++;
            }

            _page.Show(here > 0);
            _empty.Show(here == 0);
            if (here == 0)
            {
                if (!planning) _empty.Say(T("Nobody is here right now"), Ui.Now < Ui.Traffic.Day.CloseSeconds * 0.5 ? T("The first cars are on their way.") : T("Everybody has gone home."));
                else if (last != null) _empty.Say(T("Nobody stayed on {0}", Ui.DateName(last.Day)), T("Look at the day's report to see why."));
                return;
            }

            double mood = sum / here;
            _whose.text = planning ? T("How the guests of {0} went home", Ui.DateName(last?.Day ?? Ui.Business.Day)) : T("{0} here now", Kit.Count(here, "guest"));
            _face.Set(mood / 100.0);
            _score.text = Kit.Number(mood);
            _word.text = mood >= 85.0 ? T("Delighted") : mood >= MoodSummary.HappyFrom ? T("Happy") : mood >= 62.0 ? T("Content") : mood >= MoodSummary.UnhappyBelow ? T("So-so") : T("Unhappy");
            _split.Set(happy, here - happy - unhappy, unhappy);
            _happy.Set(happy, here);
            _content.Set(here - happy - unhappy, here);
            _unhappy.Set(unhappy, here);
            _needs.text = planning ? "" : hungry + tired == 0 ? T("Nobody is hungry or tired.") : T("{0} hungry · {1} tired", Kit.Number(hungry), Kit.Number(tired));
            _needs.Show(_needs.text.Length > 0);
            _note.text = T("Guests arrive with a mood of {0:0}. Since then every guest gained or lost, on average:", Ui.Guests.Settings.Satisfaction.Start);

            var drivers = MoodDrivers.Of(guests, Stayed).FindAll(d => Math.Abs(d.Points) >= 0.05);
            double most = 5.0;
            foreach (var d in drivers) most = Math.Max(most, Math.Abs(d.Points));
            for (int i = 0; i < _rows.Count; i++)
            {
                _rows[i].Show(i < drivers.Count);
                if (i < drivers.Count) _rows[i].Set(drivers[i], most, here);
            }

            MoodDriver? worst = null;
            foreach (var d in drivers) if (d.Points <= -0.5 && (worst == null || d.Points < worst.Value.Points)) worst = d;
            _adviceBox.Show(worst.HasValue);
            if (worst.HasValue) Advise(worst.Value.Driver);
        }

        /// <summary>What helps against a complaint, and a button that goes there.</summary>
        void Advise(SatisfactionDriver driver)
        {
            void Say(string advice, string why, string button, Action act)
            {
                _advice.text = advice;
                _adviceWhy.text = why;
                _show.Say(button);
                _act = act;
            }

            void Map(string advice, string why, MapView view) => Say(advice, why, T("Show on the map"), () =>
            {
                Ui.Open(MainPanel.MapViews);
                Ui.Views.Show(view);
            });

            switch (driver)
            {
                case SatisfactionDriver.Waits:
                case SatisfactionDriver.Impatience: Map(T("Shorten the lines"), T("Another lift nearby or a faster kind moves more guests."), MapView.Waits); break;
                case SatisfactionDriver.ForcedRuns: Map(T("Give them an easier way down"), T("From somewhere a run is too hard for those who end up there."), MapView.Difficulty); break;
                case SatisfactionDriver.NoWayDown:
                case SatisfactionDriver.Recovery: Map(T("Connect every top station"), T("Guests are stuck where no trail leads back to a lift."), MapView.Connections); break;
                case SatisfactionDriver.Snow: Map(T("Look after the snow"), T("See where it is thin, hard or icy."), MapView.Snow); break;
                case SatisfactionDriver.Walks: Map(T("Spare them the walking"), T("Let trails end at a lift, and put buildings close to one."), MapView.Connections); break;
                case SatisfactionDriver.Hunger:
                case SatisfactionDriver.Fatigue: Say(T("Give them a warm meal and a seat"), T("A restaurant, a larger lodge or more meals a day."), T("Build"), () => Ui.Open(MainPanel.Buildings)); break;
                case SatisfactionDriver.Service: Say(T("Serve everyone"), T("More meals, more rental sets, or another building for them."), T("Buildings"), () => Ui.OpenAt(MainPanel.Resort, ResortWindow.Buildings)); break;
                case SatisfactionDriver.OverBudget: Say(T("Look at your prices"), T("Some guests cannot pay for what they want."), T("Prices"), () => Ui.OpenAt(MainPanel.Money, MoneyWindow.Prices)); break;
                case SatisfactionDriver.Parking: Say(T("Build more parking"), T("Cars turn around when no space is left."), T("Build"), () => Ui.Open(MainPanel.Buildings)); break;
                case SatisfactionDriver.Closures: Say(T("Keep the lifts running"), T("A lift that closes sends its line away."), T("Lifts"), () => Ui.OpenAt(MainPanel.Resort, ResortWindow.Lifts)); break;
                default: Say(T("Give them more to ski"), T("New runs, and lifts that bring them there."), T("Draw a trail"), () => Ui.Open(MainPanel.Trails)); break;
            }
        }

        /// <summary>How many of the guests feel one way.</summary>
        sealed class Share : VisualElement
        {
            readonly Label _count, _share;

            public Share(double mood, string name)
            {
                this.Class("row mood__share").pickingMode = PickingMode.Ignore;
                _count = Kit.Text("", "bold right").Wide(56f);
                _share = Kit.Text("", "soft right").Wide(56f);
                this.With(new MoodFace(28f).Set(mood), Kit.Text(name).Margin(left: 11f), Kit.Spring(), _count, _share);
            }

            public void Set(int n, int of)
            {
                _count.text = Kit.Number(n);
                _share.text = Kit.Percent(n / (double)Math.Max(1, of));
            }
        }

        /// <summary>One thing that moves the mood: what, how much, and how many it touched.</summary>
        sealed class DriverRow : VisualElement
        {
            readonly Icon _icon = new Icon("heart", 26f, Palette.SoftInk);
            readonly Label _name, _points, _guests;
            readonly SwayBar _bar = new SwayBar(18f);
            SatisfactionDriver _driver;

            public DriverRow(UiContext ui)
            {
                this.Class("row mood__driver");
                _name = Kit.Text("", "bold").Wide(168f).Margin(left: 12f);
                _points = Kit.Text("", "bold right").Wide(58f);
                _guests = Kit.Text("", "soft small right").Wide(104f);
                this.With(_icon, _name, _bar.Grow().Margin(right: 12f), _points, _guests);
                ui.Tips.On(this, () => (Words.Driver(_driver), Words.About(_driver)));
            }

            public void Set(MoodDriver d, double most, int here)
            {
                _driver = d.Driver;
                _icon.Show(Words.IconOf(d.Driver));
                _name.text = Words.Driver(d.Driver);
                _bar.Set(d.Points / most);
                _points.text = GuestSatisfaction.Points(d.Points);
                _points.style.color = d.Points >= 0.0 ? Palette.Good : Palette.Bad;
                _guests.text = d.Guests >= here ? T("everyone") : Kit.Count(d.Guests, "guest");
            }
        }
    }

    /// <summary>Everyone at the resort in a list that can be sorted and narrowed down; a click goes to the guest.</summary>
    public sealed class EveryonePage : Page
    {
        const double SortSeconds = 2.0;

        static (string Name, Func<Guest, bool> Takes)[] Filters => new (string, Func<Guest, bool>)[]
        {
            (T("Everyone"), g => true),
            (T("Unhappy"), g => g.Satisfaction.Score < MoodSummary.UnhappyBelow),
            (T("Skiing"), g => g.State == GuestState.Skiing),
            (T("In line"), g => g.State == GuestState.Queueing),
            (T("On a lift"), g => g.State == GuestState.Riding),
            (T("Indoors"), g => g.State == GuestState.InService),
            (T("On foot"), g => g.State == GuestState.Walking),
        };

        readonly List<Guest> _guests = new List<Guest>();
        readonly ListView _list;
        readonly Pills _filter, _order;
        readonly EmptyNote _empty;
        readonly Label _count;
        double _sorted = double.NegativeInfinity;
        bool _over;

        public EveryonePage(UiContext ui) : base(ui)
        {
            var names = new string[Filters.Length];
            for (int i = 0; i < names.Length; i++) names[i] = Filters[i].Name;
            _filter = new Pills(i => Sort(), names).Set(0);
            _order = new Pills(i => Sort(), T("Saddest"), T("Happiest"), T("By name")).Set(0);
            _count = Kit.Text("", "soft small").Margin(top: 10f, bottom: 6f, left: 4f);
            _list = new ListView(_guests, 62f, () => new GuestRow(ui), (e, i) => ((GuestRow)e).Set(_guests[i]))
            {
                selectionType = SelectionType.None, virtualizationMethod = CollectionVirtualizationMethod.FixedHeight, showBorder = false, horizontalScrollingEnabled = false, focusable = false,
            }.Class("list");
            _list.RegisterCallback<PointerEnterEvent>(e => _over = true);
            _list.RegisterCallback<PointerLeaveEvent>(e => _over = false);
            _empty = new EmptyNote("guests", Palette.Green, "", "");
            this.With(Kit.Row(_filter, Kit.Spring(), _order), _count, _list.Grow(), _empty);
        }

        public override void Opened() => Sort();

        public override void Refresh()
        {
            // While the pointer is on the list it holds still, so that a click hits the guest it is meant for.
            if (!_over && Time.realtimeSinceStartupAsDouble - _sorted > SortSeconds) Sort();
            else _list.RefreshItems();
        }

        void Sort()
        {
            _sorted = Time.realtimeSinceStartupAsDouble;
            var takes = Filters[Math.Max(0, _filter.Current)].Takes;
            _guests.Clear();
            int here = 0;
            foreach (var g in Ui.Guests.Roster.Guests)
            {
                if (!GuestNeeds.Present(g.State)) continue;
                here++;
                if (takes(g)) _guests.Add(g);
            }

            _guests.Sort((a, b) =>
            {
                int by = _order.Current == 2 ? string.CompareOrdinal(Ui.NameOf(a), Ui.NameOf(b)) : a.Satisfaction.Score.CompareTo(b.Satisfaction.Score);
                if (_order.Current == 1) by = -by;
                return by != 0 ? by : a.Id.CompareTo(b.Id);
            });
            _list.RefreshItems();
            _list.Show(_guests.Count > 0);
            _count.Show(_guests.Count > 0);
            _count.text = _filter.Current <= 0 ? T("{0} at the resort", Kit.Count(here, "guest")) : T("{0} of {1}", Kit.Number(_guests.Count), Kit.Count(here, "guest"));
            _empty.Show(_guests.Count == 0);
            if (_guests.Count > 0) return;
            if (here == 0) _empty.Say(T("Nobody is here right now"), Ui.Planning ? T("Open the resort, and they will come.") : T("Guests arrive through the morning."));
            else _empty.Say(T("Nobody|in the list"), _filter.Current == 1 ? T("Not one unhappy guest. Well done!") : T("At this moment there is no guest like that."));
        }

        sealed class GuestRow : VisualElement
        {
            readonly UiContext _ui;
            readonly VisualElement _portrait = Kit.Box("portrait portrait--small");
            readonly Icon _doing = new Icon("ski", 26f, Palette.SoftInk);
            readonly MoodFace _face = new MoodFace(34f);
            readonly Label _name, _kind, _now, _runs, _money, _mood;
            Guest _guest;

            public GuestRow(UiContext ui)
            {
                _ui = ui;
                _name = Kit.Text("", "bold");
                _kind = Kit.Text("", "soft small");
                _now = Kit.Text("", "wrap").Grow().Margin(left: 11f, right: 12f);
                _runs = Kit.Text("", "soft").Wide(86f);
                _money = Kit.Text("", "soft right").Wide(76f);
                _mood = Kit.Text("", "big right").Wide(50f);
                Add(new ListRow(() => _ui.Visit(_guest), _portrait, Kit.Column(_name, _kind).Wide(260f).Margin(left: 13f), _doing, _now, _runs, _money, Kit.Gap(20f), _face, _mood, Kit.Gap(6f), new Icon("right", 22f, Palette.FaintInk)).Class("guestrow"));
            }

            public void Set(Guest g)
            {
                if (!ReferenceEquals(_guest, g))
                {
                    _guest = g;
                    _name.text = _ui.NameOf(g);
                    _kind.text = Words.Profile(g.Profile) + " · " + Words.Skill(g.Skill);
                    var picture = _ui.Pictures.Of(g);
                    if (picture != null) _portrait.style.backgroundImage = new StyleBackground(picture);
                }

                _doing.Show(GuestCard.IconOf(g.State));
                _now.text = Words.Short(Words.Doing(_ui, g).Now);
                _runs.text = Kit.Count(g.History.Descents, "run|skied");
                _money.text = Core.Economy.Funds.Format(g.Needs.BudgetLeft);
                _face.Set(g.Satisfaction.Score / 100.0);
                _mood.text = Kit.Number(g.Satisfaction.Score);
            }
        }
    }

    /// <summary>The day's guests by kind and skill, where they all are, and why some went away.</summary>
    public sealed class CrowdPage : Page
    {
        static readonly float[] Widths = { 0f, 108f, 96f, 108f, 118f, 124f, 78f, 96f };
        static string[] Heads => new[] { "", T("On their way"), T("Here"), T("Gone home"), T("Turned away"), T("Brought down"), T("All|together"), T("Mood") };

        readonly SegmentRow _all;
        readonly List<(SegmentRow Row, Func<GuestSegments, GuestSegment> Of)> _rows = new List<(SegmentRow, Func<GuestSegments, GuestSegment>)>();
        readonly Tile _expected, _passes, _renting, _boards;
        readonly Notes _lost = new Notes();
        readonly Label _lostHeading, _noneLost;

        public CrowdPage(UiContext ui) : base(ui)
        {
            _expected = new Tile("car", Palette.Green, T("Guests today"));
            _passes = new Tile("pass", Palette.Blue, T("With a season pass"));
            _renting = new Tile("rental", Palette.Coral, T("Rent their gear"));
            _boards = new Tile("snowboard", Palette.Purple, T("On a snowboard"));
            var table = new Plate(PlateLook.Card, 16f).Class("table");
            var head = Kit.Row().Class("table__head");
            for (int i = 0; i < Heads.Length; i++) head.Add(i == 0 ? Kit.Text(Heads[i], "soft small").Grow() : Kit.Text(Heads[i], "soft small right").Wide(Widths[i]));
            table.Add(head);
            void Row(string icon, string name, Func<GuestSegments, GuestSegment> of)
            {
                var row = new SegmentRow(icon, name);
                _rows.Add((row, of));
                table.Add(row);
            }

            for (int p = 0; p < GuestMix.ProfileCount; p++)
            {
                var kind = (GuestProfileKind)p;
                Row(kind == GuestProfileKind.Passholder ? "pass" : kind == GuestProfileKind.Enthusiast ? "heart" : kind == GuestProfileKind.FirstTimer ? "star" : "ticket", Words.Profiles(kind), s => s[kind]);
            }

            table.Add(Kit.Box("table__divider"));
            for (int k = 0; k < GuestMix.SkillCount; k++)
            {
                var skill = (GuestSkill)k;
                Row("ski", Words.Skiers(skill), s => s[skill]);
            }

            table.Add(Kit.Box("table__divider"));
            _all = new SegmentRow("guests", T("Everyone"), "table__row--total");
            table.Add(_all);
            _lostHeading = Heading(T("WHY GUESTS DID NOT STAY")).Margin(top: 15f);
            _noneLost = Kit.Text(T("Everyone who came could be let in."), "soft");
            this.With(Kit.Row(_expected.Grow(), Kit.Gap(12f), _passes.Grow(), Kit.Gap(12f), _renting.Grow(), Kit.Gap(12f), _boards.Grow()).Margin(bottom: 14f), table, _lostHeading, _lost, _noneLost);
            ui.Tips.On(_passes, T("Season passes"), T("They paid once and come as often as they like."));
            ui.Tips.On(_renting, T("Rental gear"), T("They need a set from a lodge or a rental shop before they can ski."));
        }

        public override void Refresh()
        {
            // Before the first day the list holds guests nobody has sold a ticket to yet.
            var guests = Ui.Planning && Ui.Business.LastDay == null ? Array.Empty<Guest>() : Ui.Guests.Roster.Guests;
            var mix = GuestMix.Of(guests);
            var segments = GuestSegments.Of(guests, Ui.Traffic.Departures);
            _expected.Named(Ui.Planning && Ui.Business.LastDay != null ? T("Guests on {0}", Ui.DateName(Ui.Business.LastDay.Day)) : T("Guests today")).Set(Kit.Number(mix.Count));
            void Part(Tile tile, int n) => tile.Set(Kit.Number(n), mix.Count > 0 ? T("{0} of them", Kit.Percent(n / (double)mix.Count)) : null);
            Part(_passes, mix.SeasonPasses);
            Part(_renting, mix.Renting);
            Part(_boards, mix.Snowboarders);
            foreach (var (row, of) in _rows) row.Set(of(segments));
            _all.Set(segments.Everyone);
            _lost.Begin();
            int reasons = 0;
            foreach (var pair in Ui.Traffic.Visitors().Lost)
                if (reasons++ < 3) _lost.Say(NoteKind.Warning, T("{0}: {1}.", Kit.Count(pair.Value, "guest"), Retell(pair.Key)));
            _lost.End();
            _noneLost.Show(reasons == 0);
            _lostHeading.Show(mix.Count > 0);
            if (mix.Count == 0) _noneLost.text = T("Nobody has come yet.");
            else _noneLost.text = T("Everyone who came could be let in.");
        }

        sealed class SegmentRow : VisualElement
        {
            readonly Label[] _cells = new Label[Heads.Length - 2];
            readonly MoodFace _face = new MoodFace(24f);
            readonly Label _mood;

            public SegmentRow(string icon, string name, string classes = null)
            {
                this.Class("row table__row").Class(classes).pickingMode = PickingMode.Ignore;
                Add(new Icon(icon, 24f, Palette.SoftInk));
                Add(Kit.Text(name, "bold").Grow().Margin(left: 11f));
                for (int i = 0; i < _cells.Length; i++) Add(_cells[i] = Kit.Text("", i == _cells.Length - 1 ? "bold right" : "right").Wide(Widths[i + 1]));
                _mood = Kit.Text("", "bold right").Wide(40f);
                Add(Kit.Row(Kit.Spring(), _face, _mood).Wide(Widths[Widths.Length - 1]));
            }

            public void Set(GuestSegment s)
            {
                int[] figures = { s.Expected, s.Here, s.GoneHome, s.TurnedAway, s.BroughtDown, s.All };
                for (int i = 0; i < figures.Length; i++)
                {
                    _cells[i].text = figures[i] == 0 ? "–" : Kit.Number(figures[i]);
                    _cells[i].style.color = figures[i] == 0 ? Palette.FaintInk : i == 3 || i == 4 ? Palette.Bad : Palette.Ink;
                }

                _face.Set(s.Mood / 100.0);
                _face.visible = !double.IsNaN(s.Mood);
                _mood.text = double.IsNaN(s.Mood) ? "–" : Kit.Number(s.Mood);
            }
        }
    }
}
