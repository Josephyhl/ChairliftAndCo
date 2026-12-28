using ChairliftCo.Core.Weather;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The day's weather in one row of the status panel (Step 9.7); a click unfolds the rest of it.</summary>
    public sealed class WeatherStrip : VisualElement
    {
        readonly UiContext _ui;
        readonly Icon _icon = new Icon("sun", 30f), _more = new Icon("up", 18f, Palette.NightText);
        readonly Label _now = Kit.Text("", "night weather__now"), _range = Kit.Text("", "night-soft weather__range");
        readonly Chip _fall = new Chip("snow"), _wind = new Chip("wind");
        readonly VisualElement _details;
        readonly Label _title = Kit.Text("", "night weather__title");
        readonly Detail _low = new Detail("Lowest"), _high = new Detail("Highest"), _snow = new Detail("Snow"), _rain = new Detail("Rain"), _steady = new Detail("Wind now"), _gust = new Detail("Strongest gust");

        public WeatherStrip(UiContext ui)
        {
            _ui = ui;
            var row = new Plate(PlateLook.Well, 14f).Class("row weather").With(_icon, _now.Margin(left: 10f), _range.Margin(left: 9f), Kit.Spring(), _fall.Margin(right: 12f), _wind.Margin(right: 9f), _more);
            ui.Tips.On(row, () => (Words.Weather(Weather.Kind), Tip()));
            row.RegisterCallback<ClickEvent>(e => Unfold(!Unfolded));
            _details = new Plate(PlateLook.Well, 14f).Class("weather__details").With(_title,
                Kit.Row(Kit.Column(_low, _snow, _steady).Grow(), Kit.Gap(22f), Kit.Column(_high, _rain, _gust).Grow()).Margin(top: 5f));
            this.With(_details, row);
            Unfold(false);
        }

        DayWeather Weather => _ui.Business.WeatherOn(Shown);

        /// <summary>The day on the panel: the last one of a winter until the player goes on to the next.</summary>
        int Shown => _ui.Business.SeasonEnded != null ? _ui.Business.Day - 1 : _ui.Business.Day;

        public bool Unfolded { get; private set; }

        public void Unfold(bool on)
        {
            Unfolded = on;
            _details.Show(on);
            _more.Show(on ? "down" : "up");
        }

        public void Refresh()
        {
            var w = Weather;
            double hour = _ui.Business.Hour;
            _icon.Show(Words.IconOf(w.Kind)).Tint(TintOf(w.Kind));
            _now.text = Words.Degrees(w.TemperatureAt(hour));
            _range.text = Words.Degrees(w.MinC) + " to " + Words.Degrees(w.MaxC);
            bool rain = w.RainMm > 0 && w.RainMm > w.SnowCm;
            _fall.Show(w.SnowCm > 0 || w.RainMm > 0);
            _fall.Set(rain ? "rain" : "snow", rain ? Kit.Number(w.RainMm) + " mm" : Kit.Number(w.SnowCm) + " cm", rain && w.RainMm >= 5 ? Palette.WarnOnNight : Color.white);
            _wind.Set("wind", Kit.Number(w.WindKmh) + " / " + Kit.Number(w.GustKmh), w.GustKmh >= DayWeather.StrongGustKmh ? Palette.BadOnNight : w.GustKmh >= 45 ? Palette.WarnOnNight : Color.white);
            if (!Unfolded) return;
            _title.text = Words.Weather(w.Kind) + (w.Spell == WeatherSpell.Cold ? ", colder than usual" : w.Spell == WeatherSpell.Warm ? ", warmer than usual" : "");
            _low.Set(Words.Degrees(w.MinC) + "C");
            _high.Set(Words.Degrees(w.MaxC) + "C");
            _snow.Set(Kit.Number(w.SnowCm) + " cm");
            _rain.Set(Kit.Number(w.RainMm) + " mm");
            _steady.Set(Kit.Number(w.WindAt(hour)) + " km/h");
            _gust.Set(Kit.Number(w.GustKmh) + " km/h");
        }

        string Tip()
        {
            var w = Weather;
            string text = "Now " + Words.Degrees(w.TemperatureAt(_ui.Business.Hour)) + "C; " + Words.Degrees(w.MinC) + " to " + Words.Degrees(w.MaxC) + " today.";
            if (w.SnowCm > 0) text += "\n" + Kit.Number(w.SnowCm) + " cm of snow.";
            if (w.RainMm > 0) text += "\n" + Kit.Number(w.RainMm) + " mm of rain.";
            return text + "\nWind " + Kit.Number(w.WindKmh) + " km/h on average, gusts up to " + Kit.Number(w.GustKmh) + " km/h.";
        }

        public static Color TintOf(WeatherKind kind) => kind switch
        {
            WeatherKind.Clear => Palette.Hex(0xFFCF5A),
            WeatherKind.Rain => Palette.Hex(0x7DB8F5),
            WeatherKind.Rainstorm => Palette.BadOnNight,
            WeatherKind.Snowstorm => Palette.BadOnNight,
            WeatherKind.StrongWind => Palette.WarnOnNight,
            WeatherKind.Cloudy => Palette.Hex(0xC9D8EA),
            _ => Color.white,
        };

        /// <summary>A small icon with an amount.</summary>
        sealed class Chip : VisualElement
        {
            readonly Icon _icon;
            readonly Label _text = Kit.Text("", "night weather__chip");

            public Chip(string icon)
            {
                pickingMode = PickingMode.Ignore;
                _icon = new Icon(icon, 20f, Palette.NightText);
                this.Class("row").With(_icon, _text.Margin(left: 5f));
            }

            public void Set(string icon, string text, Color color)
            {
                _icon.Show(icon);
                _text.text = text;
                _text.style.color = color;
            }
        }

        /// <summary>A name and an amount on the night panel.</summary>
        sealed class Detail : VisualElement
        {
            readonly Label _value = Kit.Text("", "night weather__detail");

            public Detail(string name)
            {
                pickingMode = PickingMode.Ignore;
                this.Class("row weather__line").With(Kit.Text(name, "night-soft weather__name"), Kit.Spring(), _value);
            }

            public void Set(string value) => _value.text = value;
        }
    }
}
