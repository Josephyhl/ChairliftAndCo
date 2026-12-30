using System;
using System.Collections.Generic;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The weather today, as it is, and the seven days after it as far as they can be known (Step 9.9): a click on a day shows what it may mean for
    /// guests and lifts. It only reads.
    /// </summary>
    public sealed class ForecastPage : Page
    {
        const int Ahead = 7, MostLifts = 6;
        const float TileWidth = 121f, TileGap = 7f;

        readonly DayTile[] _tiles = new DayTile[Ahead + 1];
        readonly VisualElement _all;
        readonly EmptyNote _over;
        readonly Label _when, _date, _kind, _guests, _guestsAbout, _noLifts;
        readonly Badge _badge;
        readonly Line _low, _high, _snow, _rain, _wind, _gust, _guns, _calendar, _weather, _powder, _closed;
        readonly Line[] _lifts = new Line[MostLifts];
        int _chosen, _today;

        public ForecastPage(UiContext ui) : base(ui)
        {
            var days = Kit.Row();
            for (int i = 0; i < _tiles.Length; i++)
            {
                _tiles[i] = new DayTile(Choose, i == 0).Wide(TileWidth).Margin(right: i == 0 ? 0f : i < Ahead ? TileGap : 0f);
                days.Add(_tiles[i]);
                if (i == 0) days.Add(Kit.Box("forecast__split"));
            }

            var heads = Kit.Row(Heading(T("TODAY")).Wide(TileWidth + 25f), Heading(T("THE NEXT SEVEN DAYS, AS FORECAST")), Kit.Spring(), Kit.Text(T("The further away, the less certain."), "soft small"));

            _badge = new Badge("sun", Palette.Blue, 46f, 14f);
            _when = Heading("").Class("forecast__when");
            _date = Kit.Text("", "big");
            _kind = Kit.Text("", "soft forecast__state");
            var weather = Kit.Column(_when, Kit.Row(_badge, Kit.Column(_date, _kind).Grow().Margin(left: 12f)).Margin(bottom: 9f), _low = new Line(T("Lowest")), _high = new Line(T("Highest")), _snow = new Line(T("Snow|falls")), _rain = new Line(T("Rain")), _wind = new Line(T("Wind on average")), _gust = new Line(T("Strongest gust")), _guns = new Line(T("Snow guns can"))).Grow();
            _guns.Show(ui.Business.SimulateSnow);

            _guests = Kit.Text("", "forecast__guests");
            _guestsAbout = Kit.Text("", "soft small wrap forecast__about");
            var guests = Kit.Column(Heading(T("GUESTS")), _guests, _guestsAbout, _calendar = new Line(""), _weather = new Line(T("The weather")), _powder = new Line(T("Powder day")), _closed = new Line(T("Closed by the weather"))).Grow();
            ui.Tips.On(_guests, T("Guests to expect"), T("With what is open now, at the prices you have set. For days to come the first figure is the average of what could be, the others go from a poor to a good day."));

            var lifts = Kit.Column(Heading(T("LIFTS IN THIS WIND"))).Grow();
            for (int i = 0; i < _lifts.Length; i++) lifts.Add(_lifts[i] = new Line(""));
            _noLifts = Kit.Text(T("There is no lift yet."), "soft");
            lifts.Add(_noLifts);

            var card = new Plate(PlateLook.Card, 18f).Class("row forecast forecast__card").With(weather, Kit.Box("forecast__line"), guests, Kit.Box("forecast__line"), lifts).Margin(top: 14f);
            card.style.alignItems = Align.FlexStart;
            _over = new EmptyNote("forecast", Palette.Blue, T("The winter is over"), T("The next forecast begins when the lifts open again."));
            _all = Kit.Column(heads, days, card);
            this.With(_all, _over);
        }

        /// <summary>The day that is looked at.</summary>
        public int Chosen => _chosen;

        public override void Opened()
        {
            _today = Ui.Business.Day;
            Choose(_today);
        }

        void Choose(int day)
        {
            _chosen = day;
            Refresh();
        }

        public override void Refresh()
        {
            var b = Ui.Business;
            bool over = b.SeasonEnded != null;
            _all.Show(!over);
            _over.Show(over);
            if (over) return;
            if (b.Day != _today)
            {
                // Another day has come: whoever looked at today goes along, and nobody is left with a day that is past.
                if (_chosen == _today || _chosen < b.Day) _chosen = b.Day;
                _today = b.Day;
            }

            for (int i = 0; i < _tiles.Length; i++)
            {
                int day = _today + i;
                var said = i == 0 ? null : b.ExpectedOn(day);
                if (i > 0 && said == null) { _tiles[i].Blank(); continue; }
                var date = b.Calendar.DateOf(day);
                _tiles[i].Set(day, date, b.BusyDay(day).Holiday != null, day == _chosen);
                if (said == null) _tiles[i].Say(b.WeatherOn(day), b.ImpactOn(day), Worst(b.WeatherOn(day)), Guests(day, out _));
                else _tiles[i].Say(said, Hold(said), Slow(said), Guests(day, out _));
            }

            Describe(b, _chosen);
        }

        /// <summary>Who is expected; for a day to come also from a poor to a good one.</summary>
        double Guests(int day, out ForecastRange range)
        {
            var b = Ui.Business;
            range = default;
            if (day == b.Day) return Ui.Planning ? b.Forecast().Total : b.TodaysForecast.Total;
            var f = b.ForecastFor(day);
            var said = b.ExpectedOn(day);
            double of = said.Factor > 0.0 ? 1.0 / said.Factor : 0.0, most = f.Cap;
            double all = f.Expected + f.PassVisits;
            range = new ForecastRange(Math.Min(most, all * said.Factors.Low * of), Math.Min(most, all * said.Factors.High * of));
            return f.Total;
        }

        // What the wind does to the lifts that are open to guests.

        IEnumerable<LiftWindLimits> Limits()
        {
            foreach (var lift in Ui.Lifts.Lifts.Lifts)
                if (lift.Operation.IsOpen) yield return WindWords.LimitsOf(Ui, lift.Preset);
        }

        LiftWindState Worst(DayWeather weather)
        {
            var worst = LiftWindState.Normal;
            foreach (var l in Limits())
                if (l.At(weather.GustKmh) > worst) worst = l.At(weather.GustKmh);
            return worst;
        }

        double Hold(DayForecast said)
        {
            double most = 0.0;
            foreach (var l in Limits()) most = Math.Max(most, said.Chance(m => m.GustKmh >= l.HoldKmh));
            return most;
        }

        double Slow(DayForecast said)
        {
            double most = 0.0;
            foreach (var l in Limits()) most = Math.Max(most, said.Chance(m => m.GustKmh >= l.ReducedKmh));
            return most;
        }

        void Describe(Simulation.ResortBusiness b, int day)
        {
            var said = b.ExpectedOn(day);
            var kind = b.BusyDay(day);
            var w = said?.Likely ?? b.WeatherOn(day);
            _when.text = said == null ? T("TODAY, AS IT IS") : said.Lead == 1 ? T("FORECAST FOR TOMORROW") : T("FORECAST, IN {0} DAYS", Kit.Number(said.Lead));
            _date.text = Ui.DateName(day);
            _kind.text = Words.Weather(w.Kind);
            _badge.Show(Words.IconOf(w.Kind), said == null ? Palette.Teal : Palette.Blue);
            if (Ui.Operations != null)
            {
                double works = Ui.Operations.Snowmaking.OutputAt(w.MinC, w.MaxC, 0.0);
                _guns.Set(works >= 1.0 ? T("make all they can") : works > 0.0 ? T("make {0}", Kit.Percent(works)) : T("make nothing"), works > 0.0 ? (Color?)null : Palette.Bad);
            }

            double guests = Guests(day, out var range);
            if (said == null)
            {
                var impact = b.ImpactOn(day);
                _low.Set(Words.Degrees(w.MinC) + "C");
                _high.Set(Words.Degrees(w.MaxC) + "C");
                _snow.Set(T("{0} cm", Kit.Number(w.SnowCm)));
                _rain.Set(T("{0} mm", Kit.Number(w.RainMm)));
                _wind.Set(T("{0} km/h", Kit.Number(w.WindKmh)));
                _gust.Set(T("{0} km/h", Kit.Number(w.GustKmh)));
                _guests.text = impact.Closed ? T("Nobody") : T("About {0}|guests", Kit.Number(guests));
                _guestsAbout.text = Ui.Planning ? T("will come today") : T("were expected this morning");
                _weather.Set(Kit.Of("×{0:0.00}", impact.Factor), MarketPage.Tint(100.0 * (impact.Factor - 1.0)));
                _powder.Set(impact.PowderDay && !impact.Closed ? T("yes") : T("no"), impact.PowderDay && !impact.Closed ? Palette.Good : (Color?)null);
                _closed.Set(impact.Closed ? T("yes") : T("no"), impact.Closed ? Palette.Bad : (Color?)null);
            }
            else
            {
                _low.Set(Degrees(said.Low));
                _high.Set(Degrees(said.High));
                _snow.Set(Falls(said.SnowChance, said.Snow, false));
                _rain.Set(Falls(said.RainChance, said.Rain, true));
                _wind.Set(T("{0} km/h", Span(said.Wind)));
                _gust.Set(T("{0} km/h", Span(said.Gust)));
                _guests.text = guests < 0.5 ? T("Nobody") : T("About {0}|guests", Kit.Number(guests));
                _guestsAbout.text = T("from {0} to {1}, as the resort is now", Kit.Number(range.Low), Kit.Number(range.High));
                _weather.Set(Kit.Of(said.Factors.High - said.Factors.Low < 0.005 ? "×{0:0.00}" : "×{0:0.00} ({1:0.00}–{2:0.00})", said.Factor, said.Factors.Low, said.Factors.High), MarketPage.Tint(100.0 * (said.Factor - 1.0)));
                _powder.Set(Chance(said.PowderChance), said.PowderChance >= 0.5 ? Palette.Good : (Color?)null);
                _closed.Set(Chance(said.CloseChance), said.CloseChance >= 0.5 ? Palette.Bad : said.CloseChance >= 0.05 ? Palette.Warn : (Color?)null);
            }

            _calendar.Set(T(kind.Name), Kit.Of("×{0:0.00}", kind.Factor), MarketPage.Tint(100.0 * (kind.Factor - 1.0)));
            ShowLifts(said, w);
        }

        /// <summary>One line for each kind of lift there is: they stand the wind alike.</summary>
        void ShowLifts(DayForecast said, DayWeather weather)
        {
            var kinds = new List<(LiftPreset Preset, string Name, int Lifts)>();
            foreach (var lift in Ui.Lifts.Lifts.Lifts)
            {
                if (!lift.Operation.IsOpen) continue;
                int at = kinds.FindIndex(k => k.Preset == lift.Preset);
                if (at < 0) kinds.Add((lift.Preset, lift.Name, 1));
                else kinds[at] = (lift.Preset, kinds[at].Name, kinds[at].Lifts + 1);
            }

            _noLifts.Show(kinds.Count == 0);
            _noLifts.text = Ui.Lifts.Lifts.Lifts.Count == 0 ? T("There is no lift yet.") : T("No lift is open.");
            for (int i = 0; i < _lifts.Length; i++)
            {
                _lifts[i].Show(i < kinds.Count);
                if (i >= kinds.Count) continue;
                var limits = WindWords.LimitsOf(Ui, kinds[i].Preset);
                string name = kinds[i].Lifts == 1 ? Named(kinds[i].Name) : Kit.Number(kinds[i].Lifts) + " × " + T(kinds[i].Preset.Name);
                double hold = said == null ? limits.At(weather.GustKmh) == LiftWindState.Hold ? 1.0 : 0.0 : said.Chance(m => m.GustKmh >= limits.HoldKmh);
                double slow = said == null ? limits.At(weather.GustKmh) == LiftWindState.Normal ? 0.0 : 1.0 : said.Chance(m => m.GustKmh >= limits.ReducedKmh);
                string text = said == null ? hold > 0.0 ? T("wind hold") : slow > 0.0 ? T("reduced speed") : T("runs normally")
                    : hold >= 0.05 ? T("wind hold {0}", Chance(hold)) : slow >= 0.05 ? T("slower {0}", Chance(slow)) : T("should run normally");
                _lifts[i].Set(name, text, hold >= 0.5 ? Palette.Bad : hold >= 0.05 || slow >= 0.5 ? Palette.Warn : (Color?)null);
            }
        }

        /// <summary>"40%", to the next five.</summary>
        internal static string Chance(double share) => share < 0.025 ? T("no|a chance") : Kit.Percent(Math.Round(20.0 * share) / 20.0);

        internal static string Span(ForecastRange r) => Math.Abs(r.High - r.Low) < 0.5 ? Kit.Number(r.Low) : Kit.Number(r.Low) + "–" + Kit.Number(r.High);

        static string Degrees(ForecastRange r) => Math.Abs(r.High - r.Low) < 0.5 ? Words.Degrees(r.Low) + "C" : T("{0} to {1}C", Words.Degrees(r.Low), Words.Degrees(r.High));

        static string Falls(double chance, ForecastRange r, bool rain) => chance < 0.05 ? T("none") : chance > 0.975 ? Deep(Span(r), rain) : T("{0}: {1}", Chance(chance), Deep(Span(r), rain));

        /// <summary>"12 cm" of snow, "3 mm" of rain.</summary>
        static string Deep(string amount, bool rain) => rain ? T("{0} mm", amount) : T("{0} cm", amount);

        /// <summary>One day in the row: its sky, temperatures, what falls, wind and guests, and signs for what it may close, stop or bring.</summary>
        sealed class DayTile : Button
        {
            readonly Label _weekday = Kit.Text("", "bold forecast__weekday"), _date = Kit.Text("", "soft small"), _temperature = Kit.Text("", "bold forecast__temperature");
            readonly Icon _star = new Icon("star", 18f, Palette.Hex(0xD98A00)), _sky = new Icon("sun", 50f);
            readonly Small _fall = new Small("snow"), _wind = new Small("wind"), _guests = new Small("guests");
            readonly Icon _shut = new Icon("warning", 23f, Palette.Bad), _hold = new Icon("wind", 23f), _powder = new Icon("snow", 23f, Palette.Good);
            int _day;

            public DayTile(Action<int> choose, bool observed)
            {
                focusable = false;
                ClearClassList();
                this.Class("forecast__day").Class(observed ? "forecast__day--observed" : null);
                hierarchy.Add(Kit.Row(_weekday, Kit.Spring(), _star));
                hierarchy.Add(_date);
                hierarchy.Add(Kit.Box("center", _sky).Margin(top: 4f, bottom: 2f));
                hierarchy.Add(_temperature);
                hierarchy.Add(_fall.Margin(top: 5f));
                hierarchy.Add(_wind);
                hierarchy.Add(_guests);
                var signs = Kit.Row(_shut, _hold, _powder).Class("forecast__signs");
                hierarchy.Add(signs);
                clicked += () =>
                {
                    if (_day <= 0) return;
                    this.Sound(Cue.Choose);
                    choose(_day);
                };
            }

            public void Blank()
            {
                _day = 0;
                visible = false;
            }

            public void Set(int day, DateTime date, bool holiday, bool chosen)
            {
                _day = day;
                visible = true;
                _weekday.text = Dates.Weekday(date);
                _date.text = Dates.Day(date);
                _star.Show(holiday);
                EnableInClassList("forecast__day--chosen", chosen);
            }

            /// <summary>The day as it is.</summary>
            public void Say(DayWeather w, WeatherImpact impact, LiftWindState lifts, double guests)
            {
                Sky(w);
                _temperature.text = Words.Degrees(w.MinC) + " / " + Words.Degrees(w.MaxC);
                bool rain = w.RainMm > w.SnowCm;
                _fall.Set(rain ? "rain" : "snow", w.RainMm + w.SnowCm == 0 ? T("dry") : Deep(Kit.Number(rain ? w.RainMm : w.SnowCm), rain));
                _wind.Set("wind", T("{0} km/h", Kit.Number(w.GustKmh)));
                _guests.Set("guests", impact.Closed ? T("nobody") : "~" + Kit.Number(guests));
                Signs(impact.Closed ? 1.0 : 0.0, lifts == LiftWindState.Hold ? 1.0 : 0.0, lifts == LiftWindState.Normal ? 0.0 : 1.0, impact.PowderDay ? 1.0 : 0.0);
            }

            /// <summary>The day as forecast.</summary>
            public void Say(DayForecast said, double hold, double slow, double guests)
            {
                Sky(said.Likely);
                _temperature.text = Words.Degrees(said.Likely.MinC) + " / " + Words.Degrees(said.Likely.MaxC);
                bool rain = said.RainChance > said.SnowChance;
                double chance = Math.Max(said.RainChance, said.SnowChance);
                var falls = rain ? said.Rain : said.Snow;
                _fall.Set(rain ? "rain" : "snow", chance < 0.2 ? T("dry") : Deep(chance < 0.8 ? "0–" + Kit.Number(falls.High) : Span(falls), rain));
                _wind.Set("wind", T("{0} km/h", Span(said.Gust)));
                _guests.Set("guests", "~" + Kit.Number(guests));
                Signs(said.CloseChance, hold, slow, said.PowderChance);
            }

            void Sky(DayWeather w) => _sky.Show(Words.IconOf(w.Kind)).Tint(w.Kind switch
            {
                WeatherKind.Clear => Palette.Hex(0xF2A516),
                WeatherKind.Cloudy => Palette.Hex(0x8DA3BD),
                WeatherKind.Rain => Palette.Hex(0x3C8FE0),
                WeatherKind.Rainstorm => Palette.Bad,
                WeatherKind.Snowstorm => Palette.Bad,
                WeatherKind.StrongWind => Palette.Warn,
                _ => Palette.Hex(0x57A5E8),
            });

            /// <summary>A sign shows from one chance in five on.</summary>
            void Signs(double closed, double hold, double slow, double powder)
            {
                _shut.Show(closed >= 0.2);
                _shut.Tint(closed >= 0.5 ? Palette.Bad : Palette.Warn);
                _hold.Show(closed < 0.5 && (hold >= 0.2 || slow >= 0.5));
                _hold.Tint(hold >= 0.5 ? Palette.Bad : Palette.Warn);
                _powder.Show(closed < 0.5 && powder >= 0.2);
            }
        }

        /// <summary>A small icon with a figure.</summary>
        sealed class Small : VisualElement
        {
            readonly Icon _icon;
            readonly Label _text = Kit.Text("", "forecast__small");

            public Small(string icon)
            {
                pickingMode = PickingMode.Ignore;
                _icon = new Icon(icon, 18f, Palette.SoftInk);
                this.Class("row").With(_icon, _text.Margin(left: 5f));
            }

            public void Set(string icon, string text)
            {
                _icon.Show(icon);
                _text.text = text;
            }
        }
    }
}
