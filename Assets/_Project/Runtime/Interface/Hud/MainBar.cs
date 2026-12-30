using System;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The panels a main button opens.</summary>
    public enum MainPanel
    {
        None,
        Lifts,
        Trails,
        Buildings,
        Guests,
        Resort,
        Snow,
        Money,
        MapViews,
        Season,
        Menu,

        /// <summary>From here on what the menu leads to: time stands still there too, and Esc goes back to the menu.</summary>
        SaveGame,
        LoadGame,
        Settings,
    }

    /// <summary>The row of large buttons at the bottom left: everything the game can do starts here.</summary>
    public sealed class MainBar : VisualElement
    {
        readonly PuffButton[] _buttons = new PuffButton[(int)MainPanel.Menu + 1];

        public MainBar(Tips tips, Action<MainPanel> open)
        {
            var plate = new Plate(PlateLook.Night, 22f, true, 21).Class("mainbar").Solid();
            this.Class("mainbar-place");
            Add(plate);

            PuffButton Tile(MainPanel panel, Tone tone, string icon, string name, string key, string tip)
            {
                var button = new PuffButton(tone, () => open(panel), 18f, 6f).Size(88f, 92f);
                button.Face.Class("column");
                button.Holding(new Icon(icon, 50f, tone.On), Kit.Text(name, "tile__name"));
                button.Face.style.flexDirection = FlexDirection.Column;
                _buttons[(int)panel] = button;
                return tips.On(button, name, tip, key);
            }

            plate.With(
                Tile(MainPanel.Lifts, Palette.Amber, "lift", T("Lifts"), "L", T("Build chairlifts and gondolas: they bring guests up.")),
                Tile(MainPanel.Trails, Palette.Blue, "trail", T("Trails"), "T", T("Draw the runs that bring guests back down.")),
                Tile(MainPanel.Buildings, Palette.Coral, "building", T("Buildings"), "B", T("Tickets, rentals, food and parking.")),
                Divider(),
                Tile(MainPanel.Guests, Palette.Green, "guests", T("Guests"), "G", T("Who is here, how they feel and what bothers them.")),
                Tile(MainPanel.Resort, Palette.Teal, "resort", T("Resort"), "O", T("Every lift, trail and building in one list.")),
                Tile(MainPanel.Snow, Palette.Ice, "snow", T("Snow"), "J", T("Make snow, look after the water and send the snowcats out.")),
                Tile(MainPanel.Money, Palette.Gold, "money", T("Money"), "M", T("Prices, accounts and the bank.")),
                Tile(MainPanel.MapViews, Palette.Purple, "map", T("Map"), "V", T("See slopes, difficulty and waiting times on the mountain.")),
                Tile(MainPanel.Season, Palette.Blue, "calendar", T("Winter"), "K", T("How the winter has gone and what lies ahead.")),
                Divider(),
                Tile(MainPanel.Menu, Palette.Slate, "menu", T("Menu"), T("Esc"), T("Save, load, settings and leaving.")));
        }

        public PuffButton this[MainPanel panel] => _buttons[(int)panel];

        static VisualElement Divider() => Kit.Box("mainbar__divider");

        /// <summary>Lights the button whose panel is open.</summary>
        public void Mark(MainPanel panel)
        {
            for (int i = 0; i < _buttons.Length; i++)
                if (_buttons[i] != null)
                    _buttons[i].Selected = i == (int)panel;
        }
    }
}
