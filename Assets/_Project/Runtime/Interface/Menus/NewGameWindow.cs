using System;
using System.Collections.Generic;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// A new company (12B.3, 12B.4): its name, the first resort and where it lies, and how hard the business is. Everything offered and every
    /// figure comes from <see cref="WorldRegion"/> and <see cref="DifficultyPreset"/>. Nothing is made until the green button on the second page.
    /// </summary>
    public sealed class NewGameWindow : Window
    {
        const int Company = 0, Level = 1;

        readonly NewCompany _choice;
        readonly PuffButton _back, _next;
        readonly Label _summary;
        readonly Action<NewCompany> _start;
        readonly Action _close;

        /// <param name="choice">What was chosen already, when the window is put up anew.</param>
        public NewGameWindow(UiContext ui, Action<NewCompany> start, Action close, NewCompany choice = null) : this(ui, choice ?? new NewCompany(), start, close)
        {
        }

        NewGameWindow(UiContext ui, NewCompany choice, Action<NewCompany> start, Action close)
            : base("resort", T("New Game"), Palette.Teal, 1080f, 740f, close, (T("Your company"), new CompanyPage(ui, choice)), (T("Difficulty"), new LevelPage(ui, choice)))
        {
            _choice = choice;
            _start = start;
            _close = close;
            _back = Kit.Push(Palette.Snow, "left", T("Back"), Back, 54f).Class("menu__foot");
            _next = Kit.Push(Palette.Green, "right", T("Choose the difficulty"), Next, 54f).Class("menu__foot");
            _summary = Kit.Text("", "soft wrap menu__summary");
            ui.Tips.On(_next, () => (null, null)); // only why it cannot be used
            Body.Add(Kit.Row(_back, _summary, _next).Class("menu__footrow"));
            RegisterCallback<ChangeEvent<string>>(e =>
            {
                if (e.target is TextField) Refresh(); // the button is ready as soon as the name is
            });
        }

        /// <summary>What would be started.</summary>
        public NewCompany Choice => _choice;

        /// <summary>One page back, or out of the window.</summary>
        public void Back()
        {
            if (Current == Level) Turn(Company);
            else _close();
        }

        void Next()
        {
            if (Current == Company)
            {
                Turn(Level);
                Refresh();
            }
            else if (_choice.Problem() == null) _start(_choice);
        }

        public override void Refresh()
        {
            base.Refresh();
            bool last = Current == Level;
            _next.Say(last ? T("Start the game") : T("Choose the difficulty"));
            _next.Blocked = _choice.Problem();
            string resort = string.IsNullOrWhiteSpace(_choice.ResortName) ? T("Your resort") : _choice.ResortName.Trim();
            string region = T(WorldRegion.Find(_choice.RegionId).Name), begins = Dates.LongDayAndYear(new DateTime(_choice.Year, 11, 1));
            var preset = DifficultyPreset.Of(_choice.Difficulty);
            _summary.text = _next.Blocked ?? (!last ? T("{0}, {1}. The first winter begins on {2}.", resort, region, begins)
                : preset.UnlimitedCash ? T("{0}, {1}. The first winter begins on {2}, with all the money you need.", resort, region, begins)
                : T("{0}, {1}. The first winter begins on {2}, with {3}.", resort, region, begins, Kit.Dollars(100 * preset.StartingCashDollars)));
        }

        /// <summary>Names, year and region.</summary>
        sealed class CompanyPage : Page
        {
            readonly NewCompany _choice;
            readonly TextField _company, _resort;
            readonly Stepper _year;
            readonly Label _region, _about;
            readonly VisualElement _picture, _starts;
            readonly Pills _regions;
            string _shown;

            public CompanyPage(UiContext ui, NewCompany choice) : base(ui)
            {
                _choice = choice;
                _company = Name(choice.CompanyName, "", text => choice.CompanyName = text);
                _resort = Name(choice.ResortName, T("For example Birch Hill"), text => choice.ResortName = text);
                _year = new Stepper(d =>
                {
                    choice.Year = Mathf.Clamp(choice.Year + d, NewCompany.FirstYear, NewCompany.LastYear);
                    Refresh();
                }, 122f, 42f);
                var left = Kit.Column(Heading(T("COMPANY")), _company, Heading(T("FIRST RESORT")).Margin(top: 24f), _resort, Heading(T("FIRST WINTER")).Margin(top: 24f), _year,
                    Kit.Text(T("A company can own more than one resort one day. It begins with this one."), "soft small wrap").Margin(top: 26f)).Wide(360f);

                _picture = Kit.Box("region__picture");
                _region = Kit.Text("", "bold region__name");
                _about = Kit.Text("", "wrap region__about");
                _starts = Kit.Box("region__starts");
                var names = new List<string>();
                foreach (var region in WorldRegion.All) names.Add(T(region.Name));
                _regions = new Pills(i => choice.RegionId = WorldRegion.All[i].Id, names.ToArray());
                _regions.Show(names.Count > 1);
                var card = new Plate(PlateLook.Card, 16f).Class("region").With(_picture, _region, _about, Heading(T("WHAT IS THERE ALREADY")).Margin(top: 12f, bottom: 4f), _starts);
                var row = Kit.Row(left, Kit.Column(Kit.Row(Heading(T("REGION")), Kit.Spring(), _regions), card).Grow().Margin(left: 34f));
                row.style.alignItems = Align.FlexStart;
                Add(row);
            }

            static TextField Name(string text, string example, Action<string> changed)
            {
                var field = new TextField { value = text, maxLength = 2 * NewCompany.LongestName, tripleClickSelectsLine = true }.Class("field menu__name");
                field.textEdition.placeholder = example;
                field.textEdition.hidePlaceholderOnFocus = false;
                field.RegisterValueChangedCallback(e => changed(e.newValue));
                return Typing.Watch(field);
            }

            public override void Opened()
            {
                _company.SetValueWithoutNotify(_choice.CompanyName);
                _resort.SetValueWithoutNotify(_choice.ResortName);
                if (string.IsNullOrWhiteSpace(_choice.ResortName)) _resort.schedule.Execute(_resort.Focus); // the one thing only the player can say
            }

            public override void Refresh()
            {
                _year.Set(Kit.Of("{0}–{1:00}", _choice.Year, (_choice.Year + 1) % 100));
                _year.Less.Blocked = _choice.Year <= NewCompany.FirstYear ? T("Nobody had chairlifts like these before.") : null;
                _year.More.Blocked = _choice.Year >= NewCompany.LastYear ? T("The calendar ends here.") : null;
                if (_shown == _choice.RegionId) return;
                if (_shown != null) _picture.RemoveFromClassList("region__picture--" + _shown);
                _shown = _choice.RegionId;
                var region = WorldRegion.Find(_shown);
                _picture.AddToClassList("region__picture--" + _shown); // Menus.uss has a picture for each region
                _region.text = T("{0}, {1}|a place in the world", T(region.Name), T(region.WorldName));
                _about.text = T(region.About);
                _starts.Clear();
                foreach (string line in region.StartsWith) _starts.Add(Kit.Box("note region__start", new Icon("check", 20f, Palette.Good), Kit.Text(T(line), "wrap note__text")));
                for (int i = 0; i < WorldRegion.All.Count; i++) if (WorldRegion.All[i].Id == _shown) _regions.Set(i);
            }
        }

        /// <summary>Four cards, and what the sandbox leaves to the player.</summary>
        sealed class LevelPage : Page
        {
            readonly NewCompany _choice;
            readonly List<(GameDifficulty Level, BuildCard Card)> _cards = new List<(GameDifficulty, BuildCard)>();
            readonly VisualElement _sandbox;
            readonly Label _bills;
            readonly Stepper _costs, _guests;
            readonly Switch _storms;

            public LevelPage(UiContext ui, NewCompany choice) : base(ui)
            {
                _choice = choice;
                var row = Kit.Row().Class("levels");
                foreach (var preset in DifficultyPreset.All)
                {
                    var card = Card(preset, () => choice.Difficulty = preset.Difficulty);
                    _cards.Add((preset.Difficulty, card));
                    row.Add(card);
                }

                _costs = new Stepper(d => Set(o => o.OperatingCost = Stepped(o.OperatingCost, d, SandboxOptions.LeastCost, SandboxOptions.MostCost)), 84f);
                _guests = new Stepper(d => Set(o => o.Demand = Stepped(o.Demand, d, SandboxOptions.LeastDemand, SandboxOptions.MostDemand)), 84f);
                _storms = new Switch(on => Set(o => o.StormsClose = on));
                _sandbox = Kit.Row(
                    Setting(T("Running costs"), _costs), Setting(T("Guests"), _guests), Setting(T("Storms close the resort"), _storms)).Class("levels__sandbox");
                _bills = Kit.Text("", "wrap");
                this.With(row, new Plate(PlateLook.Ice, 15f).Class("levels__more").With(
                    Kit.Row(new Icon("info", 28f, Palette.Blue.Main), Kit.Column(_bills, Kit.Text(T("The weather and the snow are the same at every level. A company keeps its level."), "soft small wrap").Margin(top: 3f)).Grow().Margin(left: 14f)),
                    _sandbox));
            }

            sealed class Options
            {
                public double OperatingCost, Demand;
                public bool StormsClose;
            }

            void Set(Action<Options> change)
            {
                var o = new Options { OperatingCost = _choice.Sandbox.OperatingCost, Demand = _choice.Sandbox.Demand, StormsClose = _choice.Sandbox.StormsClose };
                change(o);
                _choice.Sandbox = new SandboxOptions { OperatingCost = o.OperatingCost, Demand = o.Demand, StormsClose = o.StormsClose };
                Refresh();
            }

            /// <summary>Ten percent more or less.</summary>
            static double Stepped(double share, int steps, double least, double most) => Math.Clamp(Math.Round(10.0 * share + steps) / 10.0, least, most);

            static VisualElement Setting(string name, VisualElement control) => Kit.Row(Kit.Text(name, "bold").Margin(right: 14f), control).Class("levels__setting");

            BuildCard Card(DifficultyPreset preset, Action choose)
            {
                bool own = preset.Adjustable;
                var facts = Kit.Column(Kit.Text(T(preset.About), "soft wrap levels__about"),
                    new Line(T("Starting cash"), preset.UnlimitedCash ? T("no limit") : Kit.Dollars(100 * preset.StartingCashDollars)),
                    Fact(T("Building|what it costs"), Share(preset.ConstructionCost, T("free")), 1.0 - preset.ConstructionCost),
                    Fact(T("Running costs"), own ? T("you choose") : Share(preset.OperatingCost, T("none")), own ? 0.0 : 1.0 - preset.OperatingCost),
                    Fact(T("Guests"), own ? T("you choose") : Share(preset.Demand, T("none")), own ? 0.0 : preset.Demand - 1.0),
                    new Line(T("Unpaid bills"), Bills(preset))).Class("levels__facts");
                var card = new BuildCard(ToneOf(preset.Difficulty), T(preset.Name), facts, () =>
                {
                    choose();
                    Refresh();
                }).Class("levels__card");
                card.Picture.Class("center").Add(own ? new Badge("sandbox", Palette.Purple, 70f, 19f) : (VisualElement)new DifficultyMark(70f, MarkOf(preset.Difficulty)));
                if (preset.Difficulty == new NewCompany().Difficulty) card.hierarchy.Add(Kit.Box("levels__best", Kit.Text(T("Recommended"), "bold small night")));
                return card;
            }

            /// <summary>What differs from Normal, in the color of good or bad news.</summary>
            static VisualElement Fact(string name, string value, double better) => new Line(name).Set(value, better > 0.001 ? Palette.Good : better < -0.001 ? Palette.Bad : Palette.Ink);

            static string Share(double share, string nothing)
            {
                int change = (int)Math.Round(100.0 * (share - 1.0));
                return share <= 0.0 ? nothing : change == 0 ? T("as usual|a level") : (change > 0 ? "+" : "−") + Math.Abs(change) + "%";
            }

            static string Bills(DifficultyPreset preset) => preset.Bankruptcy == BankruptcyRule.None ? T("never matter") : preset.GraceDays == 0 ? T("due at once") : T("{0} to pay", Kit.Count(preset.GraceDays, "day"));

            static Tone ToneOf(GameDifficulty level) => level == GameDifficulty.Easy ? Palette.Green : level == GameDifficulty.Normal ? Palette.Blue : level == GameDifficulty.Hard ? Palette.Slate : Palette.Purple;

            static DifficultyLevel MarkOf(GameDifficulty level) => level == GameDifficulty.Easy ? DifficultyLevel.Green : level == GameDifficulty.Normal ? DifficultyLevel.Blue : DifficultyLevel.Black;

            public override void Refresh()
            {
                foreach (var (level, card) in _cards) card.Selected = level == _choice.Difficulty;
                var preset = DifficultyPreset.Of(_choice.Difficulty);
                _sandbox.Show(preset.Adjustable);
                _bills.text = preset.Adjustable ? T("Lifts, trails, buildings and machines cost nothing, the money never runs out and nothing can close the company. You set the rest:")
                    : preset.GraceDays == 0 ? T("When a day ends below zero, the bills must be paid before the next day opens.")
                    : T("The company may close {0} below zero. After that the bills must be paid before the next day opens.", Kit.Count(preset.GraceDays, "day"));
                var o = _choice.Sandbox;
                _costs.Set(Kit.Percent(o.OperatingCost));
                _guests.Set(Kit.Percent(o.Demand));
                _costs.Less.Blocked = o.OperatingCost <= SandboxOptions.LeastCost ? T("A day costs nothing already.") : null;
                _costs.More.Blocked = o.OperatingCost >= SandboxOptions.MostCost ? T("This is as dear as it gets.") : null;
                _guests.Less.Blocked = o.Demand <= SandboxOptions.LeastDemand ? T("Fewer would leave the lifts empty.") : null;
                _guests.More.Blocked = o.Demand >= SandboxOptions.MostDemand ? T("More would not fit on the mountain.") : null;
                _storms.Set(o.StormsClose);
            }
        }
    }
}
