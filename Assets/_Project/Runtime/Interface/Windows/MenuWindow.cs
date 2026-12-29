using System;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The menu in the game (M11, 12B.6): going on, saving, loading, the settings and the ways out at the left; whose game this is and when it was
    /// last saved at the right. In a scene without saves there is no saving, loading or title, and starting over instead.
    /// </summary>
    public sealed class MenuWindow : Window
    {
        readonly UiContext _ui;
        readonly PuffButton _sandbox, _over;
        readonly Label _resort, _company, _last, _more, _version;
        readonly Icon _sign;
        readonly Line _date, _level, _cash, _played;
        bool? _safe;

        public MenuWindow(UiContext ui, Departure departure, Action<MainPanel> open, Action help, Action close) : base("menu", "Menu", Palette.Slate, 860f, 640f, close)
        {
            _ui = ui;
            bool saves = ui.Campaign != null;
            PuffButton Large(Tone tone, string icon, string text, Action act) => Kit.Push(tone, icon, text, act, 58f).Class("menu__button").Margin(bottom: 12f);
            var left = Kit.Column(Large(Palette.Green, "play", "Resume", close)).Wide(310f);
            if (saves) left.With(Large(Palette.Blue, "save", "Save Game", () => open(MainPanel.SaveGame)), Large(Palette.Blue, "history", "Load Game", () => open(MainPanel.LoadGame)));
            left.With(Large(Palette.Slate, "settings", "Settings", () => open(MainPanel.Settings)), Large(Palette.Slate, "question", "How to Play", help));
            _over = Large(Palette.Amber, "restart", "Start Over", () => ui.Ask(new Question
            {
                Icon = "restart", Title = "Start over?", Yes = "Start over", No = "Keep playing", Text = "This resort is lost: every lift, trail and building, and the money too.",
                Do = () => ui.Business.StartOver(),
            }));
            if (saves) left.Add(Large(Palette.Amber, "home", "Return to Main Menu", departure.ToTitle));
            else left.Add(_over);
            left.Add(Large(Palette.Red, "power", "Quit Game", saves ? () => departure.Quit() : () => ui.Ask(new Question
            {
                Icon = "power", Title = "Quit the game?", Yes = "Quit", No = "Stay", Text = "This resort is not kept: next time you start from the beginning.", Do = GameExit.Quit,
            })));

            _resort = Kit.Text("Chairlift & Co.", "bold wrap menu__resort");
            _company = Kit.Text("", "soft wrap");
            var card = new Plate(PlateLook.Card, 16f).Class("menu__card").With(_resort, _company.Margin(bottom: 10f), _date = new Line("Date"), _level = new Line("Difficulty"), _cash = new Line("Cash"), _played = new Line("Played"));
            _last = Kit.Text("", "bold wrap");
            _more = Kit.Text("", "soft small wrap");
            var saved = new Plate(PlateLook.Ice, 15f).Class("row option").With(_sign = new Icon("save", 30f), Kit.Column(_last, _more).Grow().Margin(left: 14f));
            _sandbox = Kit.Push(Palette.Purple, "sandbox", "Open", () => ui.Ask(new Question
            {
                Icon = "sandbox", Tone = Palette.Purple, Title = "Go on without limits?", Yes = "Open the sandbox", No = "Not now",
                Text = "You can build whatever you like, whatever it costs. There is no goal in the sandbox, and no way back but starting over.",
                Do = () =>
                {
                    ui.Business.EnterSandbox();
                    AskAgain();
                    ui.Say("The sandbox is open. Build away!", ToastKind.Good);
                },
            }));
            ui.Tips.On(_sandbox, () => ("Sandbox", _sandbox.Blocked));
            var sandbox = new Plate(PlateLook.Ice, 15f).Class("row option").With(Kit.Column(Kit.Text("Sandbox", "bold"), Kit.Text("Go on without counting the money.", "soft small wrap")).Grow().Margin(right: 14f), _sandbox);
            _version = Kit.Text("", "soft small");
            foreach (var line in new[] { _level, _played }) line.Show(saves);
            saved.Show(saves);
            var row = Kit.Row(left, Kit.Column(card, saved, sandbox, Kit.Spring(), _version).Grow().Margin(left: 30f)).Class("stretch").Grow();
            Body.Add(row);
        }

        public override void Open()
        {
            AskAgain();
            base.Open();
        }

        /// <summary>The menu is new or the saves are: whether something would be lost is asked once more. While time stands still that compares the whole game, so it is not asked at every refresh.</summary>
        public void AskAgain() => _safe = null;

        public override void Refresh()
        {
            _date.Set(_ui.DateName(_ui.Business.Day) + ", " + _ui.Business.Calendar.DateOf(_ui.Business.Day).Year);
            _cash.Set(_ui.Funds.Unlimited ? "no limit" : Kit.Dollars(_ui.Funds.BalanceCents));
            _sandbox.Blocked = _ui.Funds.Unlimited ? "You are in the sandbox already." : null;
            _over.Blocked = _ui.Business.CanStartOver ? null : "This map cannot be loaded again from here.";
            _version.text = "Chairlift & Co. " + Application.version;
            if (_ui.Campaign?.Current is not SaveSummary now) return;
            _resort.text = now.ResortName;
            _company.text = now.CompanyName;
            _level.Set(DifficultyPreset.Of(now.Difficulty).Name);
            _played.Set(SaveWords.Played(now.PlaytimeSeconds));
            bool safe = _safe ??= !_ui.Campaign.HasUnsavedProgress;
            _sign.Show(safe ? "check" : "save").Tint(safe ? Palette.Good : Palette.Amber.Dark);
            _last.text = SaveWords.Last(Departure.LastOf(_ui.Campaign));
            _more.text = (safe ? "Nothing has happened since." : "What happened since is not saved yet.")
                + (_ui.Campaign.Autosave ? Kit.Of(" The game saves itself every {0} minutes of play.", _ui.Campaign.AutosaveMinutes) : " Automatic saves are switched off.");
        }
    }
}
