using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The menu: going on, the sandbox, starting over and quitting; how the game looks; and what the keys do.</summary>
    public sealed class MenuWindow : Window
    {
        public MenuWindow(UiContext ui, UiOptions options, Action help, Action close) : base("menu", "Menu", Palette.Slate, 940f, 600f, close, ("Game", new GamePage(ui, options, help, close)), ("Keys", new KeysPage(ui)))
        {
        }
    }

    public sealed class GamePage : Page
    {
        readonly UiOptions _options;
        readonly Stepper _size;
        readonly Switch _auto, _boards, _full, _readouts;
        readonly PuffButton _sandbox, _over;
        readonly Label _note;

        public GamePage(UiContext ui, UiOptions options, Action help, Action close) : base(ui)
        {
            _options = options;
            PuffButton Large(Tone tone, string icon, string text, Action act) => Kit.Push(tone, icon, text, act, 58f).Class("menu__button").Margin(bottom: 12f);
            _sandbox = Large(Palette.Purple, "sandbox", "Sandbox", () => ui.Ask(new Question
            {
                Icon = "sandbox", Tone = Palette.Purple, Title = "Go on without limits?", Yes = "Open the sandbox", No = "Not now",
                Text = "You can build whatever you like, whatever it costs. There is no goal in the sandbox, and no way back but starting over.",
                Do = () =>
                {
                    ui.Business.EnterSandbox();
                    ui.Say("The sandbox is open. Build away!", ToastKind.Good);
                },
            }));
            _over = Large(Palette.Amber, "restart", "Start over", () => ui.Ask(new Question
            {
                Icon = "restart", Tone = Palette.Red, Title = "Start over?", Yes = "Start over", No = "Keep playing", Text = "This resort is lost: every lift, trail and building, and the money too.",
                Do = () => ui.Business.StartOver(),
            }));
            var quit = Large(Palette.Red, "power", "Quit", () => ui.Ask(new Question { Icon = "power", Tone = Palette.Red, Title = "Quit the game?", Yes = "Quit", No = "Stay", Text = "This resort is not kept: next time you start from the beginning.", Do = GameExit.Quit }));
            ui.Tips.On(_sandbox, "Sandbox", "Play without counting the money.");
            var left = Kit.Column(Large(Palette.Green, "play", "Back to the mountain", close), Large(Palette.Blue, "question", "How to play", help), _sandbox, _over, quit).Wide(300f);

            _size = new Stepper(d =>
            {
                options.Size = UiOptions.Clamp(options.Size + 10 * d);
                Refresh();
            }, 92f, 40f);
            _auto = new Switch(on => ui.Business.AutoContinue = on);
            _boards = new Switch(on => ui.Traffic.WaitBoardsEnabled = on);
            _full = new Switch(on => options.FullScreen = on);
            _readouts = new Switch(on => options.Readouts = on);
            var right = Kit.Column(
                Heading("OPTIONS"),
                Option("Size of buttons and text", null, _size),
                Option("Full screen", null, _full),
                Option("The next day opens by itself", "Without the evening's report and time to plan.", _auto),
                Option("Waiting times at the lifts", "The boards beside every lift line.", _boards)).Grow().Margin(left: 34f);
            if (options.HasReadouts) right.Add(Option("Developer readouts", "Raw figures of the simulation, for testing.", _readouts));
            _note = Kit.Text("", "soft small wrap");
            var row = Kit.Row(left, right);
            row.style.alignItems = Align.FlexStart;
            this.With(row, Kit.Spring(), _note);
        }

        static VisualElement Option(string name, string about, VisualElement control)
        {
            var words = Kit.Column(Kit.Text(name, "bold"));
            if (about != null) words.Add(Kit.Text(about, "soft small wrap"));
            return new Plate(PlateLook.Ice, 13f).Class("row option").With(words.Grow().Margin(right: 14f), control);
        }

        public override void Refresh()
        {
            _size.Set(_options.Size + "%");
            _size.Less.Blocked = _options.Size <= UiOptions.Smallest ? "Smaller would be hard to read." : null;
            _size.More.Blocked = _options.Size >= UiOptions.Largest ? "Larger would hide the mountain." : null;
            _auto.Set(Ui.Business.AutoContinue);
            _boards.Set(Ui.Traffic.WaitBoardsEnabled);
            _full.Set(_options.FullScreen);
            _readouts.Set(_options.Readouts);
            _sandbox.Blocked = Ui.Funds.Unlimited ? "You are in the sandbox already." : null;
            _over.Blocked = Ui.Business.CanStartOver ? null : "This map cannot be loaded again from here.";
            _note.text = "Chairlift & Co. " + Application.version + " · " + Ui.DateName(Ui.Business.Day);
        }
    }

    /// <summary>What the keys do. Everything can be clicked as well.</summary>
    public sealed class KeysPage : Page
    {
        static readonly (string Heading, (string Keys, string What)[] Lines)[] Groups =
        {
            ("THE CAMERA", new[] { ("W A S D", "Move (or drag with the mouse)"), ("Q E", "Turn (or drag the right button)"), ("R F", "Look from higher or lower"), ("Z X", "Closer, farther (or the wheel)"), ("H", "Back to where you started") }),
            ("TIME", new[] { ("Space", "Pause and go on"), ("1 2 3 4", "Real time to very fast"), ("P", "Skip to morning"), ("N", "Open the day") }),
            ("PANELS", new[] { ("L T B", "Build lifts, trails, buildings"), ("G O J", "Guests, resort, snow"), ("M V K", "Money, map views, winter"), ("Esc", "Close, or this menu") }),
            ("BUILDING", new[] { ("Click", "Set a station, point or building"), ("Enter", "Build what is drawn"), ("Backspace", "Take back the last point or building"), ("C", "The next kind"), ("[ ]", "Trail width, turn a building") }),
        };

        public KeysPage(UiContext ui) : base(ui)
        {
            VisualElement left = Kit.Column().Grow(), right = Kit.Column().Grow().Margin(left: 30f);
            for (int i = 0; i < Groups.Length; i++)
            {
                var column = i == 0 || i == 1 ? left : right;
                column.Add(Heading(Groups[i].Heading).Margin(top: column.childCount > 0 ? 18f : 0f, bottom: 4f));
                foreach (var (keys, what) in Groups[i].Lines)
                {
                    var caps = Kit.Row().Wide(152f);
                    foreach (string key in keys.Split(' ')) if (key.Length > 0) caps.Add(new Plate(PlateLook.Card, 8f).Class("keycap").With(Kit.Text(key, "bold small middle")));
                    column.Add(Kit.Row(caps, Kit.Text(what, "wrap").Grow()).Class("keyline"));
                }
            }

            var row = Kit.Row(left, right);
            row.style.alignItems = Align.FlexStart;
            this.With(Kit.Text("Everything can be done with the mouse; these are shortcuts.", "soft").Margin(bottom: 14f), row);
        }

        public override void Refresh()
        {
        }
    }
}
