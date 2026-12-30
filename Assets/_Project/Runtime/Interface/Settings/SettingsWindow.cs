using System;
using ChairliftCo.Core.Saves;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>How the player wants the game on this computer (M11, 12B.8), in the title and in the game. None of it belongs to a company or is in a save.</summary>
    public sealed class SettingsWindow : Window
    {
        /// <summary>The page for the language.</summary>
        public const int Language = 5;

        public SettingsWindow(UiContext ui, Action close) : base("settings", T("Settings"), Palette.Slate, 1080f, 740f, close,
            (T("General"), new GeneralSettings(ui)), (T("Graphics"), new GraphicsSettings(ui)), (T("Sound"), new SoundSettings(ui)), (T("Controls"), new ControlSettings(ui)), (T("Keys"), new KeysPage(ui)), (LanguageSettings.Tab, new LanguageSettings(ui)))
        {
            var usual = Kit.Push(Palette.Snow, "undo", T("Reset all"), () =>
            {
                ui.Options.Reset();
                if (ui.Campaign != null) (ui.Campaign.Autosave, ui.Campaign.AutosaveMinutes) = (true, AutosaveLimits.Default);
                Refresh();
                ui.Say(T("All settings are back to what they were at first."), ToastKind.Info);
            }, 54f).Class("menu__foot");
            ui.Tips.On(usual, () => (null, T("Puts every setting back to what it was when the game was new.")));
            Body.Add(Kit.Row(Kit.Push(Palette.Snow, "left", T("Back"), close, 54f).Class("menu__foot"), Kit.Text(T("Settings are kept for this computer, whatever game you play."), "soft wrap menu__summary"), usual).Class("menu__footrow"));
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
                games.With(Heading(T("SAVING")), Option(T("Automatic saves"), T("Every morning and evening, on leaving, and while you play."), _save), Option(T("Minutes between them"), null, _minutes));
            if (ui.Business != null)
                games.With(Heading(T("THIS RESORT")).Margin(top: games.childCount > 0 ? 14f : 0f), Option(T("The next day opens by itself"), T("Without the evening's report and time to plan. Kept with this game."), _auto), Option(T("Waiting times at the lifts"), T("The boards beside every lift line."), _boards));
            screen.With(Heading(T("THE SCREEN")), Option(T("Size of buttons and text"), null, _size), Option(T("Reduced motion"), T("Panels come at once, and nothing moves that need not."), _calm),
                Option(T("Moving mountain behind the main menu"), null, _living));
            if (ui.Options.HasReadouts) screen.Add(Option(T("Developer readouts"), T("Raw figures of the simulation, for testing."), _readouts));
            Columns(games, screen);
        }

        public override void Refresh()
        {
            if (Ui.Campaign is ICampaign campaign)
            {
                _save.Set(campaign.Autosave);
                _minutes.Set(T("{0} min", campaign.AutosaveMinutes));
                Ends(_minutes, campaign.AutosaveMinutes <= AutosaveLimits.Least, campaign.AutosaveMinutes >= AutosaveLimits.Most, T("More often would only disturb."), T("Less often would risk too much."));
                if (!campaign.Autosave) _minutes.Less.Blocked = _minutes.More.Blocked = T("Automatic saves are switched off.");
            }

            _size.Set(Options.Size + "%");
            Ends(_size, Options.Size <= UiOptions.Smallest, Options.Size >= UiOptions.Largest, T("Smaller would be hard to read."), T("Larger would hide the mountain."));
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
            _full = new Pills(i => Options.FullScreen = i == 0, T("Full screen"), T("Window"));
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
            _limit = new Pills(i => graphics.Limit = i, Array.ConvertAll(GraphicsOptions.Limits, l => l == 0 ? T("None") : l.ToString()));
            Columns(
                Kit.Column(Heading(T("THE SCREEN")), Option(T("Display"), null, _full), Option(T("Resolution"), null, _resolution), Option(T("VSync"), T("In step with the screen: nothing tears, and the computer stays cooler."), _sync),
                    Option(T("Frame rate limit"), T("Only without VSync."), _limit)),
                Kit.Column(Heading(T("THE PICTURE")), Option(T("Graphics quality"), T("Low is less sharp, and quicker on a small computer."), _quality), Option(T("Shadow quality"), null, _shadows), Option(T("Falling snow and rain"), T("Only what is seen; the weather stays what it is."), _weather)));
        }

        static Vector2Int Now => new Vector2Int(Screen.width, Screen.height);

        public override void Refresh()
        {
            var graphics = Options.Graphics;
            _full.Set(Options.FullScreen ? 0 : 1);
            _resolution.Set(Now.x + " × " + Now.y);
            Ends(_resolution, GraphicsOptions.Next(_sizes, Now, -1) == null, GraphicsOptions.Next(_sizes, Now, 1) == null, T("The screen has no smaller size."), T("The screen has no larger size."));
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
                Kit.Column(Heading(T("THE WHOLE GAME")), Option(T("Volume"), T("Everything you hear."), _all)),
                Kit.Column(Heading(T("ONE BY ONE")), Option(T("Music"), T("Quiet pieces, for the plans, for the day and for the night."), _music), Option(T("Sounds"), T("Buttons, building, and what happens at the resort."), _cues)));
        }

        public override void Refresh()
        {
            Show(_all, Options.Sound.All);
            Show(_music, Options.Sound.Music);
            Show(_cues, Options.Sound.Cues);
        }

        static void Show(Stepper stepper, int percent)
        {
            stepper.Set(percent == 0 ? T("Off") : percent + "%");
            Ends(stepper, percent <= 0, percent >= SoundOptions.Loudest, T("It is off already."), T("This is as loud as it gets."));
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
                Kit.Column(Heading(T("HOW FAST")), Option(T("Moving, turning and tilting"), T("With the keys and the right button. The map you drag stays under the pointer."), _speed), Option(T("Zoom"), T("With the wheel, the trackpad and the keys."), _zoom)),
                Kit.Column(Heading(T("WHICH WAY")), Option(T("Invert zoom"), T("Turning the wheel forward goes away from the mountain."), _zoomTurned), Option(T("Invert tilt"), T("Dragging up looks up."), _tiltTurned)));
        }

        public override void Refresh()
        {
            var camera = Options.Camera;
            _speed.Set(camera.Speed + "%");
            _zoom.Set(camera.Zoom + "%");
            Ends(_speed, camera.Speed <= CameraOptions.Slowest, camera.Speed >= CameraOptions.Fastest, T("Slower would be hard to steer."), T("Faster would be hard to steer."));
            Ends(_zoom, camera.Zoom <= CameraOptions.Slowest, camera.Zoom >= CameraOptions.Fastest, T("Slower would be hard to steer."), T("Faster would be hard to steer."));
            _zoomTurned.Set(camera.ZoomTurned);
            _tiltTurned.Set(camera.TiltTurned);
        }
    }

    /// <summary>What the keys do. Everything can be clicked as well.</summary>
    public sealed class KeysPage : Page
    {
        static (string Heading, (string Keys, string What)[] Lines)[] Groups => new[]
        {
            (T("THE CAMERA"), new[] { ("W A S D", T("Move (or drag with the mouse)")), ("Q E", T("Turn (or drag the right button)")), ("R F", T("Look from higher or lower")), ("Z X", T("Closer, farther (or the wheel)")), ("H", T("Back to where you started")) }),
            (T("TIME"), new[] { (T("Space"), T("Pause and go on")), ("1 2 3 4", T("Real time to a day a minute")), ("5", T("Skip to the evening")), ("P", T("Skip to the next morning")), ("N", T("Open the day")) }),
            (T("PANELS"), new[] { ("L T B", T("Build lifts, trails, buildings")), ("G O J", T("Guests, resort, snow")), ("M V K", T("Money, map views, winter")), (T("Esc"), T("Close, or this menu")) }),
            (T("BUILDING"), new[] { (T("Click"), T("Set a station, point or building")), (T("Enter"), T("Build what is drawn")), (T("Backspace"), T("Take back the last point or building")), ("C", T("The next kind")), ("[ ]", T("Trail width, turn a building")) }),
        };

        public KeysPage(UiContext ui) : base(ui)
        {
            VisualElement left = Kit.Column().Grow(), right = Kit.Column().Grow().Margin(left: 30f);
            var groups = Groups;
            for (int i = 0; i < groups.Length; i++)
            {
                var column = i == 0 || i == 1 ? left : right;
                column.Add(Heading(groups[i].Heading).Margin(top: column.childCount > 0 ? 18f : 0f, bottom: 4f));
                foreach (var (keys, what) in groups[i].Lines)
                {
                    var caps = Kit.Row().Wide(152f);
                    foreach (string key in keys.Split(' ')) if (key.Length > 0) caps.Add(new Plate(PlateLook.Card, 8f).Class("keycap").With(Kit.Text(key, "bold small middle")));
                    column.Add(Kit.Row(caps, Kit.Text(what, "wrap").Grow()).Class("keyline"));
                }
            }

            var row = Kit.Row(left, right);
            row.style.alignItems = Align.FlexStart;
            this.With(Kit.Text(T("Everything can be done with the mouse; these are shortcuts."), "soft").Margin(bottom: 14f), row);
        }

        public override void Refresh()
        {
        }
    }
}
