using System;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Winter;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The map views over the main bar (Steps 11.5–11.7, D96): one button for each, and what its colors mean.</summary>
    public sealed class MapPanel : VisualElement
    {
        static (MapView View, string Icon, string Name, string About)[] Choices => new[]
        {
            (MapView.Waits, "wait", T("Waiting times"), T("How long the lines at lifts and counters are.")),
            (MapView.Crowding, "guests", T("Crowding"), T("How full every trail is, by its own room.")),
            (MapView.Connections, "line", T("Connections"), T("Where guests cannot get to, or not away from.")),
            (MapView.Difficulty, "trail", T("Difficulty"), T("Every trail in the color of its rating.")),
            (MapView.Steepness, "steep", T("Steepness"), T("How steep the whole mountain is.")),
            (MapView.Snow, "snow", T("Snow|its surface"), T("What every stretch of trail is like to ski on.")),
            (MapView.SnowDepth, "snow-depth", T("Snow depth"), T("How deep the snow lies. The thinnest stretch decides whether a trail can open.")),
            (MapView.Snowmaking, "snowgun", T("Snow guns"), T("Where snow guns stand, how good they are and which ones run.")),
            (MapView.Grooming, "snowcat", T("Grooming"), T("What the snowcats have groomed since the last evening, and what is due the next night.")),
        };

        readonly UiContext _ui;
        readonly PuffButton[] _buttons = new PuffButton[Choices.Length];
        readonly VisualElement _legend;
        readonly Label _about;
        readonly Switch _boards;
        readonly VisualElement _boardsRow;
        MapView? _explained;

        public MapPanel(UiContext ui, Action close)
        {
            _ui = ui;
            this.Class("build pop");
            var plate = new Plate(PlateLook.Snow, 22f, true, 61).Header(Palette.Purple, 58f).Class("build__plate").Solid();
            _boards = new Switch(on => ui.Traffic.WaitBoardsEnabled = on);
            var head = Kit.Box("build__head", new Icon("map", 38f), Kit.Text(T("Map views"), "build__title"), Kit.Spring(), new PuffButton(Palette.Red, close, 12f, 4f).Size(38f, 40f).Margin(left: 24f).Holding(new Icon("cross", 23f)));
            var row = Kit.Row().Margin(top: 16f, left: 16f, right: 8f);
            var snow = Kit.Row().Margin(top: 9f, left: 16f, right: 8f);
            snow.Show(ui.Business.SimulateSnow);
            for (int i = 0; i < Choices.Length; i++)
            {
                var (view, icon, name, about) = Choices[i];
                var button = new PuffButton(Palette.Snow, () => Choose(view), 16f, 5f).Size(148f, 80f).Margin(right: 9f);
                button.Face.style.flexDirection = FlexDirection.Column;
                button.Holding(new Icon(icon, 34f, Palette.Purple.Dark), Kit.Text(name, "bold"));
                _buttons[i] = ui.Tips.On(button, name, about);
                (view >= MapView.Snow ? snow : row).Add(button);
            }

            _about = Kit.Text("", "soft");
            _legend = Kit.Row().Class("legend");
            _boardsRow = Kit.Row(Kit.Text(T("Boards at the lifts"), "small").Margin(right: 10f), _boards);
            plate.With(head, row, snow, new Plate(PlateLook.Ice, 14f).Class("row legendbox").With(Kit.Column(_about, _legend).Grow(), _boardsRow));
            Add(plate);
            this.Show(false);
        }

        public bool IsOpen { get; private set; }

        /// <summary>Closing it puts the mountain's own colors back.</summary>
        public void Open(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            this.Sound(open ? Cue.Open : Cue.Close);
            this.Show(open);
            if (open)
            {
                if (_ui.Views.Current == MapView.None) _ui.Views.Show(MapView.Waits);
                Refresh();
                schedule.Execute(() => AddToClassList("pop--in"));
            }
            else
            {
                RemoveFromClassList("pop--in");
                _ui.Views.Show(MapView.None);
            }
        }

        void Choose(MapView view)
        {
            _ui.Views.Show(view);
            Refresh();
        }

        public void Refresh()
        {
            var view = _ui.Views.Current;
            var choices = Choices;
            for (int i = 0; i < choices.Length; i++)
            {
                bool on = choices[i].View == view;
                _buttons[i].Tone = on ? Palette.Purple : Palette.Snow;
                _buttons[i].Selected = on;
                foreach (var child in _buttons[i].Face.Children())
                {
                    if (child is Icon icon) icon.Tint(on ? Color.white : Palette.Purple.Dark);
                    else if (child is Label label) label.style.color = on ? Color.white : Palette.Ink;
                }
            }

            _boards.Set(_ui.Traffic.WaitBoardsEnabled);
            _boardsRow.Show(view == MapView.Waits);
            if (_explained == view) return;
            _explained = view;
            Explain(view);
        }

        void Explain(MapView view)
        {
            _legend.Clear();
            _about.text = T("Choose what to see.");
            foreach (var choice in Choices) if (choice.View == view) _about.text = choice.About;
            void Key(Color color, string text, VisualElement on = null) => _legend.Add(Kit.Row(new Swatch(color, on), Kit.Text(text, "small").Margin(left: 8f)).Class("legend__key"));
            void Mark(DifficultyLevel level, string text) => _legend.Add(Kit.Row(new DifficultyMark(24f, level), Kit.Text(text, "small").Margin(left: 8f)).Class("legend__key"));
            var s = new DifficultySettings();
            switch (view)
            {
                case MapView.Waits:
                    Key(MapViews.Fine, T("under {0}", Kit.Span(MapViews.ShortWaitSeconds)));
                    Key(MapViews.Careful, T("up to {0}", Kit.Span(MapViews.LongWaitSeconds)));
                    Key(MapViews.Trouble, T("longer"));
                    Key(MapViews.Nothing, T("not running"));
                    break;
                case MapView.Crowding:
                    Key(MapViews.Nothing, T("empty"));
                    Key(MapViews.Fine, T("plenty of room"));
                    Key(MapViews.Careful, T("busy: {0:0} a hectare", TrailCrowds.BusyPerHectare));
                    Key(MapViews.Trouble, T("crowded: {0:0}", TrailCrowds.CrowdedPerHectare));
                    break;
                case MapView.Connections:
                    Key(MapViews.Fine, T("guests ski and ride it"));
                    Key(MapViews.Careful, T("nobody gets there"));
                    Key(MapViews.Trouble, T("no way on from it"));
                    break;
                case MapView.Difficulty:
                    Mark(DifficultyLevel.Green, T("easy"));
                    Mark(DifficultyLevel.Blue, T("medium"));
                    Mark(DifficultyLevel.Black, T("hard"));
                    Mark(DifficultyLevel.DoubleBlack, T("experts"));
                    break;
                case MapView.Snow:
                    foreach (SnowCondition condition in Enum.GetValues(typeof(SnowCondition))) Key(MapViews.ColorOf(condition), Words.Condition(condition).ToLowerInvariant(), new Icon(SnowStyle.IconOf(condition), 19f, SnowStyle.InkOf(condition)));
                    break;
                case MapView.SnowDepth:
                    Key(MapViews.Trouble, T("too little to open"));
                    Key(MapViews.ColorOf(SnowCondition.Moguls), T("thin"));
                    Key(MapViews.ColorOf(SnowCondition.Slush), T("fair"));
                    Key(MapViews.Fine, T("good"));
                    break;
                case MapView.Snowmaking:
                    Key(MapViews.ColorOfGun(0), T("none|a snow gun"));
                    for (int level = 1; level <= 3; level++) Key(MapViews.ColorOfGun(level), T("level {0}", level));
                    break;
                case MapView.Grooming:
                    Key(MapViews.Fine, T("groomed"));
                    Key(MapViews.Careful, T("due next night"));
                    Key(MapViews.Trouble, T("no time for it"));
                    Key(MapViews.Nothing, T("not due"));
                    break;
                case MapView.Steepness:
                    var bands = TerrainView.BandColors;
                    Key(bands[0], T("under {0:0}°", s.BlueFromDegrees));
                    Key(bands[1], T("from {0:0}°", s.BlueFromDegrees));
                    Key(bands[2], T("from {0:0}°", s.BlackFromDegrees));
                    Key(bands[3], T("from {0:0}°", s.DoubleBlackFromDegrees));
                    break;
            }
        }

        /// <summary>A patch of one color, larger with an icon on it.</summary>
        sealed class Swatch : VisualElement
        {
            public Swatch(Color color, VisualElement on = null)
            {
                pickingMode = PickingMode.Ignore;
                this.Size(on == null ? 26f : 34f, on == null ? 18f : 26f);
                if (on != null)
                {
                    style.alignItems = Align.Center;
                    style.justifyContent = Justify.Center;
                    Add(on);
                }

                generateVisualContent += c =>
                {
                    var r = new Rect(0f, 0f, layout.width, layout.height);
                    Paint.Fill(c.painter2D, r, 6f, Color.white);
                    Paint.Fill(c.painter2D, new Rect(2f, 2f, r.width - 4f, r.height - 4f), 4.5f, color.Fade(1f));
                };
            }
        }
    }
}
