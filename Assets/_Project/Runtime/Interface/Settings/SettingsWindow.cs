using System;
using ChairliftCo.Core.Saves;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>How the player wants the game on this computer (M11, 12B.8), in the title and in the game. None of it belongs to a company or is in a save.</summary>
    public sealed class SettingsWindow : Window
    {
        public SettingsWindow(UiContext ui, Action close) : base("settings", "Settings", Palette.Slate, 1080f, 740f, close,
            ("General", new GeneralSettings(ui)), ("Graphics", new GraphicsSettings(ui)), ("Sound", new SoundSettings(ui)), ("Controls", new ControlSettings(ui)), ("Keys", new KeysPage(ui)))
        {
            var usual = Kit.Push(Palette.Snow, "undo", "Reset all", () =>
            {
                ui.Options.Reset();
                if (ui.Campaign != null) (ui.Campaign.Autosave, ui.Campaign.AutosaveMinutes) = (true, AutosaveLimits.Default);
                Refresh();
                ui.Say("All settings are back to what they were at first.", ToastKind.Info);
            }, 54f).Class("menu__foot");
            ui.Tips.On(usual, () => (null, "Puts every setting back to what it was when the game was new."));
            Body.Add(Kit.Row(Kit.Push(Palette.Snow, "left", "Back", close, 54f).Class("menu__foot"), Kit.Text("Settings are kept for this computer, whatever game you play.", "soft wrap menu__summary"), usual).Class("menu__footrow"));
        }
    }

    /// <summary>A page of settings: a name, a word of explanation and the control for each.</summary>
    public abstract class SettingsPage : Page
    {
        protected SettingsPage(UiContext ui) : base(ui)
        {
        }

        protected UiOptions Options => Ui.Options;

        protected static VisualElement Option(string name, string about, VisualElement control)
        {
            var words = Kit.Column(Kit.Text(name, "bold"));
            if (about != null) words.Add(Kit.Text(about, "soft small wrap"));
            return new Plate(PlateLook.Ice, 13f).Class("row option").With(words.Grow().Margin(right: 14f), control);
        }

        /// <summary>A number that goes up and down by steps.</summary>
        protected Stepper Steps(Action<int> step, float width = 92f) => new Stepper(d =>
        {
            step(d);
            Refresh();
        }, width, 40f);

        protected static void Ends(Stepper stepper, bool least, bool most, string atLeast, string atMost)
        {
            stepper.Less.Blocked = least ? atLeast : null;
            stepper.More.Blocked = most ? atMost : null;
        }

        /// <summary>Two columns side by side.</summary>
        protected void Columns(VisualElement left, VisualElement right)
        {
            foreach (var side in new[] { left, right })
            {
                side.style.flexGrow = 1f;
                side.style.flexBasis = 0f;
            }

            var row = Kit.Row(left, right.Margin(left: 24f));
            row.style.alignItems = Align.FlexStart;
            Add(row);
        }
    }

    /// <summary>Saving by itself, the interface, and what the resort does by itself.</summary>
    public sealed class GeneralSettings : SettingsPage
    {
        readonly Stepper _size, _minutes;
        readonly Switch _save, _calm, _living, _auto, _boards, _readouts;

        public GeneralSettings(UiContext ui) : base(ui)
        {
            _save = new Switch(on =>
            {
                ui.Campaign.Autosave = on;
                Refresh();
            });
            _minutes = Steps(d => ui.Campaign.AutosaveMinutes = Mathf.Clamp(ui.Campaign.AutosaveMinutes + 5 * d, AutosaveLimits.Least, AutosaveLimits.Most));
            _size = Steps(d => Options.Size = UiOptions.Clamp(Options.Size + 10 * d));
            _calm = new Switch(on =>
            {
                Options.ReducedMotion = on;
                Refresh();
            });
            _living = new Switch(on => Options.MovingBackground = on);
            _auto = new Switch(on => ui.Business.AutoContinue = on);
            _boards = new Switch(on => ui.Traffic.WaitBoardsEnabled = on);
            _readouts = new Switch(on => Options.Readouts = on);
            VisualElement games = Kit.Column(), screen = Kit.Column();
            if (ui.Campaign != null)
                games.With(Heading("SAVING"), Option("Automatic saves", "Every morning and evening, on leaving, and while you play.", _save), Option("Minutes between them", null, _minutes));
            if (ui.Business != null)
                games.With(Heading("THIS RESORT").Margin(top: games.childCount > 0 ? 14f : 0f), Option("The next day opens by itself", "Without the evening's report and time to plan. Kept with this game.", _auto), Option("Waiting times at the lifts", "The boards beside every lift line.", _boards));
            screen.With(Heading("THE SCREEN"), Option("Size of buttons and text", null, _size), Option("Reduced motion", "Panels come at once, and nothing moves that need not.", _calm),
                Option("Moving mountain behind the main menu", null, _living));
            if (ui.Options.HasReadouts) screen.Add(Option("Developer readouts", "Raw figures of the simulation, for testing.", _readouts));
            Columns(games, screen);
        }

        public override void Refresh()
        {
            if (Ui.Campaign is ICampaign campaign)
            {
                _save.Set(campaign.Autosave);
                _minutes.Set(campaign.AutosaveMinutes + " min");
                Ends(_minutes, campaign.AutosaveMinutes <= AutosaveLimits.Least, campaign.AutosaveMinutes >= AutosaveLimits.Most, "More often would only disturb.", "Less often would risk too much.");
                if (!campaign.Autosave) _minutes.Less.Blocked = _minutes.More.Blocked = "Automatic saves are switched off.";
            }

            _size.Set(Options.Size + "%");
            Ends(_size, Options.Size <= UiOptions.Smallest, Options.Size >= UiOptions.Largest, "Smaller would be hard to read.", "Larger would hide the mountain.");
            _calm.Set(Options.ReducedMotion);
            _living.Set(Options.MovingBackground && !Options.ReducedMotion);
            _living.SetEnabled(!Options.ReducedMotion);
            if (Options.HasReadouts) _readouts.Set(Options.Readouts);
            if (Ui.Business == null) return;
            _auto.Set(Ui.Business.AutoContinue);
            _boards.Set(Ui.Traffic.WaitBoardsEnabled);
        }
    }

    /// <summary>The window, and how the picture is made.</summary>
    public sealed class GraphicsSettings : SettingsPage
    {
        readonly Pills _full, _quality, _shadows, _limit;
        readonly Stepper _resolution;
        readonly Switch _weather, _sync;
        readonly System.Collections.Generic.List<Vector2Int> _sizes = GraphicsOptions.Sizes();

        public GraphicsSettings(UiContext ui) : base(ui)
        {
            var graphics = Options.Graphics;
            _full = new Pills(i => Options.FullScreen = i == 0, "Full screen", "Window");
            _resolution = Steps(d =>
            {
                if (GraphicsOptions.Next(_sizes, Now, d) is Vector2Int size) Screen.SetResolution(size.x, size.y, Screen.fullScreenMode);
            }, 176f);
            _quality = new Pills(i => graphics.Quality = i, GraphicsOptions.Qualities);
            _shadows = new Pills(i => graphics.Shadows = i, GraphicsOptions.ShadowQualities);
            _weather = new Switch(on => graphics.Weather = on);
            _sync = new Switch(on =>
            {
                graphics.Sync = on;
                Refresh();
            });
            _limit = new Pills(i => graphics.Limit = i, Array.ConvertAll(GraphicsOptions.Limits, l => l == 0 ? "None" : l.ToString()));
            Columns(
                Kit.Column(Heading("THE SCREEN"), Option("Display", null, _full), Option("Resolution", null, _resolution), Option("VSync", "In step with the screen: nothing tears, and the computer stays cooler.", _sync),
                    Option("Frame rate limit", "Only without VSync.", _limit)),
                Kit.Column(Heading("THE PICTURE"), Option("Graphics quality", "Low is less sharp, and quicker on a small computer.", _quality), Option("Shadow quality", null, _shadows), Option("Falling snow and rain", "Only what is seen; the weather stays what it is.", _weather)));
        }

        static Vector2Int Now => new Vector2Int(Screen.width, Screen.height);

        public override void Refresh()
        {
            var graphics = Options.Graphics;
            _full.Set(Options.FullScreen ? 0 : 1);
            _resolution.Set(Now.x + " × " + Now.y);
            Ends(_resolution, GraphicsOptions.Next(_sizes, Now, -1) == null, GraphicsOptions.Next(_sizes, Now, 1) == null, "The screen has no smaller size.", "The screen has no larger size.");
            _quality.Set(graphics.Quality);
            _shadows.Set(graphics.Shadows);
            _weather.Set(graphics.Weather);
            _sync.Set(graphics.Sync);
            _limit.Set(graphics.Limit);
            _limit.SetEnabled(!graphics.Sync);
        }
    }

    /// <summary>How loud it is: everything together, and the music and the sounds against each other.</summary>
    public sealed class SoundSettings : SettingsPage
    {
        readonly Stepper _all, _music, _cues;

        public SoundSettings(UiContext ui) : base(ui)
        {
            _all = Steps(d => Options.Sound.All += SoundOptions.Step * d);
            _music = Steps(d => Options.Sound.Music += SoundOptions.Step * d);
            _cues = Steps(d => Options.Sound.Cues += SoundOptions.Step * d);
            Columns(
                Kit.Column(Heading("THE WHOLE GAME"), Option("Volume", "Everything you hear.", _all)),
                Kit.Column(Heading("ONE BY ONE"), Option("Music", "Quiet pieces, for the plans, for the day and for the night.", _music), Option("Sounds", "Buttons, building, and what happens at the resort.", _cues)));
        }

        public override void Refresh()
        {
            Show(_all, Options.Sound.All);
            Show(_music, Options.Sound.Music);
            Show(_cues, Options.Sound.Cues);
        }

        static void Show(Stepper stepper, int percent)
        {
            stepper.Set(percent == 0 ? "Off" : percent + "%");
            Ends(stepper, percent <= 0, percent >= SoundOptions.Loudest, "It is off already.", "This is as loud as it gets.");
        }
    }

    /// <summary>How the camera is steered.</summary>
    public sealed class ControlSettings : SettingsPage
    {
        readonly Stepper _speed, _zoom;
        readonly Switch _zoomTurned, _tiltTurned;

        public ControlSettings(UiContext ui) : base(ui)
        {
            _speed = Steps(d => Options.Camera.Speed += 20 * d);
            _zoom = Steps(d => Options.Camera.Zoom += 20 * d);
            _zoomTurned = new Switch(on => Options.Camera.ZoomTurned = on);
            _tiltTurned = new Switch(on => Options.Camera.TiltTurned = on);
            Columns(
                Kit.Column(Heading("HOW FAST"), Option("Moving, turning and tilting", "With the keys and the right button. The map you drag stays under the pointer.", _speed), Option("Zoom", "With the wheel, the trackpad and the keys.", _zoom)),
                Kit.Column(Heading("WHICH WAY"), Option("Invert zoom", "Turning the wheel forward goes away from the mountain.", _zoomTurned), Option("Invert tilt", "Dragging up looks up.", _tiltTurned)));
        }

        public override void Refresh()
        {
            var camera = Options.Camera;
            _speed.Set(camera.Speed + "%");
            _zoom.Set(camera.Zoom + "%");
            Ends(_speed, camera.Speed <= CameraOptions.Slowest, camera.Speed >= CameraOptions.Fastest, "Slower would be hard to steer.", "Faster would be hard to steer.");
            Ends(_zoom, camera.Zoom <= CameraOptions.Slowest, camera.Zoom >= CameraOptions.Fastest, "Slower would be hard to steer.", "Faster would be hard to steer.");
            _zoomTurned.Set(camera.ZoomTurned);
            _tiltTurned.Set(camera.TiltTurned);
        }
    }

    /// <summary>What the keys do. Everything can be clicked as well.</summary>
    public sealed class KeysPage : Page
    {
        static readonly (string Heading, (string Keys, string What)[] Lines)[] Groups =
        {
            ("THE CAMERA", new[] { ("W A S D", "Move (or drag with the mouse)"), ("Q E", "Turn (or drag the right button)"), ("R F", "Look from higher or lower"), ("Z X", "Closer, farther (or the wheel)"), ("H", "Back to where you started") }),
            ("TIME", new[] { ("Space", "Pause and go on"), ("1 2 3 4", "Real time to a day a minute"), ("5", "Skip to the evening"), ("P", "Skip to the next morning"), ("N", "Open the day") }),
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
