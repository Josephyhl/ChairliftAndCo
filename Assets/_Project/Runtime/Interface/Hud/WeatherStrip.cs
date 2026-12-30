using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Weather;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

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
        readonly Detail _low = new Detail(T("Lowest")), _high = new Detail(T("Highest")), _snow = new Detail(T("Snow|fallen")), _rain = new Detail(T("Rain|fallen")), _steady = new Detail(T("Wind now")), _gust = new Detail(T("Strongest gust")), _guests = new Detail(T("Guests")), _lifts = new Detail(T("Lifts"));

        public WeatherStrip(UiContext ui)
        {
            _ui = ui;
            var row = new Plate(PlateLook.Well, 14f).Class("row weather").With(_icon, _now.Margin(left: 9f), _range.Margin(left: 7f), Kit.Spring(), _fall.Margin(right: 9f), _wind.Margin(right: 8f), _more);
            var ahead = ui.Tips.On(new PuffButton(Palette.Blue, () => ui.OpenAt(MainPanel.Season, SeasonWindow.Weather), 11f, 4f).Size(44f, 42f).Holding(new Icon("forecast", 25f)), T("The next seven days"), T("The weather forecast, with what it may mean for guests and lifts."));
            ahead.name = "forecast";
            ui.Tips.On(row, () => (Words.Weather(Weather.Kind), Tip()));
            row.OnClick(e => Unfold(!Unfolded));
            _details = new Plate(PlateLook.Well, 14f).Class("weather__details").With(_title,
                Kit.Row(Kit.Column(_low, _snow, _steady).Grow(), Kit.Gap(22f), Kit.Column(_high, _rain, _gust).Grow()).Margin(top: 5f),
                Kit.Box("weather__divider"), _guests, _lifts);
            ui.Tips.On(_guests, () => (T("What the weather does to the guests"), WindWords.Parts(_ui.Business.ImpactOn(Shown), Weather)));
            ui.Tips.On(_lifts, () => (T("The lifts in this wind"), LiftsTip()));
            _guests.OnClick(e => ui.OpenAt(MainPanel.Season, SeasonWindow.Market));
            _lifts.OnClick(e => ui.OpenAt(MainPanel.Resort, ResortWindow.Lifts));
            this.With(_details, Kit.Row(row.Grow(), ahead.Margin(left: 7f)));
            Unfold(false);
        }

        DayWeather Weather => _ui.Business.WeatherOn(Shown);

        /// <summary>The day on the panel: the last one of a winter until the player goes on to the next.</summary>
        int Shown => _ui.Business.Today;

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
            _now.text = Words.Degrees(_ui.Business.WeatherNow.TemperatureAt(hour));
            _range.text = Words.Degrees(w.MinC).TrimEnd('°') + "/" + Words.Degrees(w.MaxC);
            bool rain = w.RainMm > 0 && w.RainMm > w.SnowCm;
            _fall.Show(w.SnowCm > 0 || w.RainMm > 0);
            _fall.Set(rain ? "rain" : "snow", rain ? T("{0} mm", Kit.Number(w.RainMm)) : T("{0} cm", Kit.Number(w.SnowCm)), rain && w.RainMm >= 5 ? Palette.WarnOnNight : Color.white);
            _wind.Set("wind", Kit.Number(w.WindKmh) + "/" + Kit.Number(w.GustKmh), w.GustKmh >= DayWeather.StrongGustKmh ? Palette.BadOnNight : w.GustKmh >= 45 ? Palette.WarnOnNight : Color.white);
            if (!Unfolded) return;
            var impact = _ui.Business.ImpactOn(Shown);
            _title.text = (impact.PowderDay && !impact.Closed ? T("Powder day! ") : "") + Words.Weather(w.Kind) + (w.Spell == WeatherSpell.Cold ? T(", colder than usual") : w.Spell == WeatherSpell.Warm ? T(", warmer than usual") : "");
            _low.Set(Words.Degrees(w.MinC) + "C");
            _high.Set(Words.Degrees(w.MaxC) + "C");
            _snow.Set(T("{0} cm", Kit.Number(w.SnowCm)));
            _rain.Set(T("{0} mm", Kit.Number(w.RainMm)));
            _steady.Set(T("{0} km/h", Kit.Number(_ui.Business.WeatherNow.WindAt(hour))));
            _gust.Set(T("{0} km/h", Kit.Number(w.GustKmh)));
            _guests.Set(WindWords.Effect(impact), impact.Factor < 0.995 ? Palette.WarnOnNight : impact.Factor > 1.005 ? Palette.GoodOnNight : Color.white);
            var (lifts, color) = Lifts(impact.Closed);
            _lifts.Set(lifts, color);
        }

        /// <summary>What the wind does to the lifts: now while they run, else what it will do today.</summary>
        (string Text, Color Color) Lifts(bool closed)
        {
            if (closed || _ui.Business.SeasonEnded != null) return (T("closed"), closed ? Palette.BadOnNight : Color.white);
            int held = 0, slow = 0;
            if (_ui.Planning)
            {
                foreach (var (_, wind) in WindWords.Ahead(_ui))
                    if (wind.Worst == LiftWindState.Hold) held++;
                    else slow++;
                if (held > 0) return (T("{0} will stand still", Kit.Count(held, "lift")), Palette.BadOnNight);
                return slow > 0 ? (T("{0} will run slower", Kit.Count(slow, "lift")), Palette.WarnOnNight) : (T("no trouble expected"), Color.white);
            }

            foreach (var lift in _ui.Lifts.Lifts.Lifts)
                if (lift.Operation.State == LiftState.WindHold) held++;
                else if (lift.Operation.State == LiftState.Open && lift.Operation.Wind == LiftWindState.Reduced) slow++;
            if (held > 0) return (T("{0} on wind hold", Kit.Number(held)), Palette.BadOnNight);
            return slow > 0 ? (T("{0} at reduced speed", Kit.Number(slow)), Palette.WarnOnNight) : (T("not held back"), Color.white);
        }

        string LiftsTip()
        {
            string text = T("Every kind of lift stands a different wind. The Resort panel shows them all.");
            var ahead = WindWords.Ahead(_ui);
            for (int i = 0; i < ahead.Count && i < 4; i++) text += "\n" + (ahead[i].Wind.Worst == LiftWindState.Hold ? T("{0}: wind hold {1}.", Named(ahead[i].Lift.Name), WindWords.Hours(_ui, ahead[i].Wind)) : T("{0}: slower {1}.", Named(ahead[i].Lift.Name), WindWords.Hours(_ui, ahead[i].Wind)));
            return ahead.Count > 4 ? text + "\n" + T("And {0} more.", Kit.Number(ahead.Count - 4)) : text;
        }

        string Tip()
        {
            var w = Weather;
            string now = Words.Degrees(_ui.Business.WeatherNow.TemperatureAt(_ui.Business.Hour)), least = Words.Degrees(w.MinC), most = Words.Degrees(w.MaxC);
            string text = _ui.Business.IsNight && !_ui.Business.Preparing ? T("Now {0}C; {1} to {2} on the day to come.", now, least, most) : T("Now {0}C; {1} to {2} today.", now, least, most);
            if (w.SnowCm > 0) text += "\n" + T("{0} cm of snow.", Kit.Number(w.SnowCm));
            if (w.RainMm > 0) text += "\n" + T("{0} mm of rain.", Kit.Number(w.RainMm));
            return text + "\n" + T("Wind {0} km/h on average, gusts up to {1} km/h.", Kit.Number(w.WindKmh), Kit.Number(w.GustKmh)) + "\n" + WindWords.Parts(_ui.Business.ImpactOn(Shown), w);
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
                this.Class("row weather__line").With(Kit.Text(name, "night-soft weather__name"), Kit.Spring(), _value);
            }

            public void Set(string value) => _value.text = value;

            public void Set(string value, Color color)
            {
                _value.text = value;
                _value.style.color = color;
            }
        }
    }
}
