using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The winter as a calendar (Step 9.5): a month at a time, weekends and holidays in their own colors, how many guests each day
    /// brought or should bring. A click on a day shows what is known about it.
    /// </summary>
    public sealed class CalendarPage : Page
    {
        const int Weeks = 6, MostHolidays = 4;
        const float CellWidth = 86f, CellHeight = 70f, CellGap = 5f;

        readonly Label _month, _date, _kind, _factor, _guests, _guestsAbout;
        readonly PuffButton _earlier, _later;
        readonly DayCell[] _cells = new DayCell[Weeks * 7];
        readonly Badge _badge;
        readonly Notes _notes = new Notes();
        readonly VisualElement _ahead = Kit.Column();
        readonly List<HolidayRow> _holidays = new List<HolidayRow>();
        DateTime _shown;
        int _chosen, _planned;

        public CalendarPage(UiContext ui) : base(ui)
        {
            _month = Kit.Text("", "big calendar__month");
            _earlier = ui.Tips.On(new PuffButton(Palette.Blue, () => Turn(-1), 11f, 4f).Size(40f, 42f).Holding(new Icon("left", 22f)), T("The month before"));
            _later = ui.Tips.On(new PuffButton(Palette.Blue, () => Turn(1), 11f, 4f).Size(40f, 42f).Holding(new Icon("right", 22f)), T("The month after"));
            var today = Kit.Push(Palette.Snow, "calendar", T("Today"), () => Choose(Ui.Business.PlannedDay), 40f);
            var head = Kit.Row(_earlier, _month, _later, Kit.Spring(), today).Margin(bottom: 8f);
            var names = Kit.Row();
            var grid = Kit.Column();
            for (int i = 0; i < 7; i++) names.Add(Kit.Text(Dates.Weekday((DayOfWeek)i), "soft small calendar__weekday").Wide(CellWidth).Margin(right: CellGap));
            for (int week = 0; week < Weeks; week++)
            {
                var row = Kit.Row();
                for (int i = 0; i < 7; i++)
                {
                    var cell = new DayCell(Choose).Size(CellWidth, CellHeight).Margin(right: CellGap, bottom: CellGap);
                    _cells[7 * week + i] = cell;
                    row.Add(cell);
                }

                grid.Add(row);
            }

            var left = Kit.Column(head, names, grid).Wide(7f * (CellWidth + CellGap));

            _date = Kit.Text("", "big");
            _kind = Kit.Text("", "bold");
            _factor = Kit.Text("", "soft");
            _badge = new Badge("calendar", Palette.Blue, 50f, 15f);
            _guests = Kit.Text("", "forecast__guests");
            _guestsAbout = Kit.Text("", "soft wrap");
            var card = new Plate(PlateLook.Card, 18f).Class("forecast").With(Kit.Row(_badge, Kit.Column(_date, _kind).Grow().Margin(left: 14f)), _factor.Margin(top: 10f), Kit.Box("table__divider").Margin(top: 12f, bottom: 12f), _guests, _guestsAbout, _notes.Margin(top: 8f));
            for (int i = 0; i < MostHolidays; i++)
            {
                var row = new HolidayRow(Choose);
                _holidays.Add(row);
                _ahead.Add(row);
            }

            var right = Kit.Column(card, Heading(T("HOLIDAYS AHEAD")).Margin(top: 18f), _ahead).Grow().Margin(left: 18f);
            var sides = Kit.Row(left, right).Grow();
            sides.style.alignItems = Align.FlexStart;
            Add(sides);
        }

        /// <summary>The day that is looked at.</summary>
        public int Chosen => _chosen;

        public override void Opened()
        {
            _planned = Ui.Business.PlannedDay;
            Choose(_planned);
        }

        /// <summary>Looks at an operating day and its month.</summary>
        void Choose(int day)
        {
            _chosen = day;
            var date = Ui.Business.Calendar.DateOf(day);
            _shown = new DateTime(date.Year, date.Month, 1);
            Refresh();
        }

        void Turn(int months)
        {
            _shown = _shown.AddMonths(months);
            Refresh();
        }

        public override void Refresh()
        {
            var b = Ui.Business;
            var calendar = b.Calendar;
            if (b.PlannedDay != _planned)
            {
                // The day has moved on: whoever was looking at it goes along.
                bool along = _chosen == _planned;
                _planned = b.PlannedDay;
                if (along) { Choose(_planned); return; }
            }

            int season = calendar.SeasonOf(_chosen);
            DateTime opens = calendar.OpeningOf(season), closes = calendar.ClosingOf(season);
            _month.text = Dates.MonthAndYear(_shown);
            _earlier.Blocked = _shown <= opens ? T("The winter begins on {0}.", Dates.LongDay(opens)) : null;
            _later.Blocked = _shown.AddMonths(1) > closes ? T("The winter ends on {0}.", Dates.LongDay(closes)) : null;
            var first = _shown.AddDays(-(int)_shown.DayOfWeek);
            for (int i = 0; i < _cells.Length; i++)
            {
                var date = first.AddDays(i);
                if (date.Month != _shown.Month) { _cells[i].Blank(); continue; }
                int? day = date >= opens && date <= closes ? calendar.DayOn(date) : null;
                if (day == null) _cells[i].Closed(date);
                else _cells[i].Set(day.Value, b.BusyDay(day.Value), BeforeOpening(b, day.Value) ? "" : Kit.Number(GuestsOn(day.Value)), day.Value < b.Day, day.Value == b.Day, day.Value == _chosen);
            }

            Describe(b, _chosen);
            ShowHolidays(b, season);
        }

        /// <summary>Whether it is a finished day of getting ready for the winter.</summary>
        static bool BeforeOpening(ResortBusiness b, int day) => day < b.Day && b.Days[day - 1].Closure == Core.Economy.DayClosure.Preseason;

        /// <summary>Guests let in on a finished day; else who is expected.</summary>
        double GuestsOn(int day)
        {
            var b = Ui.Business;
            if (day < b.Day) return b.Days[day - 1].Visitors.Admitted;
            return day == b.Day && !Ui.Planning ? b.TodaysForecast.Total : b.ForecastFor(day).Total;
        }

        void Describe(ResortBusiness b, int day)
        {
            var kind = b.BusyDay(day);
            _date.text = Ui.DateName(day);
            _kind.text = kind.Holiday != null ? T(kind.Name) : kind.IsWeekend ? T("Weekend") : T("Weekday");
            _badge.Show(kind.Holiday != null ? "star" : "calendar", kind.Holiday != null ? Palette.Gold : kind.IsWeekend ? Palette.Teal : Palette.Blue);
            _factor.text = T("×{0:0.00} of an ordinary day", kind.Factor);
            _notes.Begin();
            if (BeforeOpening(b, day))
            {
                _guests.text = T("Getting ready");
                _guestsAbout.text = T("The resort was not open for the season yet.");
                _notes.Say(NoteKind.Info, Weather(b.Days[day - 1].Weather));
                _notes.Say(NoteKind.Info, T("It cost {0}.", Kit.Dollars(b.Days[day - 1].Report.ExpenseCents)));
            }
            else if (day < b.Day)
            {
                var done = b.Days[day - 1];
                var v = done.Visitors;
                _guests.text = Kit.Count(v.Admitted, "guest");
                _guestsAbout.text = v.LostTotal > 0 ? T("got in; {0} more did not.", Kit.Number(v.LostTotal)) : T("got in, and nobody was turned away.");
                long profit = done.Report.OperatingProfitCents;
                if (done.Closure == Core.Economy.DayClosure.NoTrail) _notes.Say(NoteKind.Warning, T("Closed: no trail was open."));
                else if (done.Closure == Core.Economy.DayClosure.ByChoice) _notes.Say(NoteKind.Info, Together(T("Closed, as you decided."), Weather(done.Weather)));
                else if (done.Closed) _notes.Say(NoteKind.Warning, T("Closed: {0}. The weather kept about {1} guests away.", WindWords.Closure(done.Impact.Closure, done.Weather), Kit.Number(done.KeptAway)));
                else if (done.Weather != null) _notes.Say(NoteKind.Info, Together(Weather(done.Weather), done.HeldHours >= 0.1 ? T("The lifts stood on wind hold for {0:0.0} hours.", done.HeldHours) : ""));
                _notes.Say(profit < 0 ? NoteKind.Warning : NoteKind.Good, profit < 0 ? T("The day lost {0}.", Kit.Dollars(-profit)) : T("The day earned {0}.", Kit.Dollars(profit)));
                if (!double.IsNaN(v.AverageSatisfaction)) _notes.Say(NoteKind.Info, T("Mood on the way home: {0} of 100.", Kit.Number(v.AverageSatisfaction)));
            }
            else
            {
                bool running = day == b.Day && !Ui.Planning;
                var f = running ? b.TodaysForecast : b.ForecastFor(day);
                _guests.text = T("About {0}", Kit.Count((long)Math.Round(f.Total), "guest"));
                _guestsAbout.text = running ? T("were expected this morning.") : day == b.Day ? b.Preparing ? T("if the resort were open for the season.") : T("with what is open now, at the prices you have set.") : T("if the resort, its prices and its reputation were as today.");
                if (day == b.Day)
                {
                    string shut = WindWords.Shut(Ui);
                    _notes.Say(shut != null ? NoteKind.Warning : NoteKind.Info, shut != null ? T("Closed: {0}.", shut) : Weather(b.WeatherOn(day)));
                }

                int ahead = day - b.Day;
                if (ahead > 0) _notes.Say(NoteKind.Info, ahead == 1 ? T("Tomorrow.") : T("In {0} days.", Kit.Number(ahead)));
                var said = b.ExpectedOn(day);
                if (said != null) _notes.Say(said.CloseChance >= 0.2 ? NoteKind.Warning : NoteKind.Info, Together(T("Forecast: {0}, {1} to {2}.", Words.Weather(said.Likely.Kind).ToLowerInvariant(), Words.Degrees(said.Likely.MinC), Words.Degrees(said.Likely.MaxC)), said.CloseChance >= 0.05 ? T("The weather may close the resort: {0}.", ForecastPage.Chance(said.CloseChance)) : ""));
            }

            if (b.Calendar.IsLastOfSeason(day)) _notes.Say(NoteKind.Info, T("The last day of the winter."));
            _notes.End();
        }

        /// <summary>"Snow, −6° to −1°, 12 cm of snow."</summary>
        static string Weather(DayWeather w)
        {
            string text = T("{0}, {1} to {2}", Words.Weather(w.Kind), Words.Degrees(w.MinC), Words.Degrees(w.MaxC));
            if (w.SnowCm > 0) text = T("{0}, {1}", text, T("{0} cm of snow", Kit.Number(w.SnowCm)));
            if (w.RainMm > 0) text = T("{0}, {1}", text, T("{0} mm of rain", Kit.Number(w.RainMm)));
            return T("{0}.", text);
        }

        void ShowHolidays(ResortBusiness b, int season)
        {
            int n = 0, last = b.Calendar.LastDayOf(season);
            HolidayPeriod before = null;
            for (int day = Math.Max(b.Day, b.Calendar.FirstDayOf(season)); day <= last && n < _holidays.Count; day++)
            {
                var holiday = b.BusyDay(day).Holiday;
                if (holiday != null && holiday != before)
                {
                    int to = day;
                    while (to < last && b.BusyDay(to + 1).Holiday == holiday) to++;
                    _holidays[n++].Set(holiday, day, day == to ? Ui.DateName(day) : Ui.DateRange(day, to), day - b.Day);
                }

                before = holiday;
            }

            for (int i = n; i < _holidays.Count; i++) _holidays[i].Show(false);
        }

        /// <summary>One day of the month: its number and its guests; a click looks at it.</summary>
        sealed class DayCell : Button, IIdleButton
        {
            readonly Label _number = Kit.Text("", "calendar__number"), _guests = Kit.Text("", "calendar__guests");
            readonly Icon _star = new Icon("star", 17f, Palette.Hex(0xD98A00));
            int _day;

            public DayCell(Action<int> choose)
            {
                focusable = false;
                ClearClassList();
                this.Class("calendar__cell");
                hierarchy.Add(Kit.Row(_number, Kit.Spring(), _star));
                hierarchy.Add(Kit.Spring());
                hierarchy.Add(_guests);
                clicked += () =>
                {
                    if (_day <= 0) return;
                    this.Sound(Cue.Choose);
                    choose(_day);
                };
            }

            bool IIdleButton.Idle => _day == 0;

            public void Blank()
            {
                _day = 0;
                visible = false;
            }

            public void Closed(DateTime date)
            {
                Look(0, date.Day, "", false, false, false, false, false);
                EnableInClassList("calendar__cell--closed", true);
            }

            public void Set(int day, CalendarDay kind, string guests, bool past, bool today, bool chosen)
            {
                Look(day, kind.Date.Day, guests, kind.IsWeekend, kind.Holiday != null, past, today, chosen);
                EnableInClassList("calendar__cell--closed", false);
            }

            void Look(int day, int number, string guests, bool weekend, bool holiday, bool past, bool today, bool chosen)
            {
                _day = day;
                visible = true;
                _number.text = number.ToString(CultureInfo.InvariantCulture);
                _guests.text = guests;
                _star.Show(holiday);
                EnableInClassList("calendar__cell--weekend", weekend && !holiday);
                EnableInClassList("calendar__cell--holiday", holiday);
                EnableInClassList("calendar__cell--past", past);
                EnableInClassList("calendar__cell--today", today);
                EnableInClassList("calendar__cell--chosen", chosen);
            }
        }

        /// <summary>A holiday to come: its name, when, and how busy; a click goes there.</summary>
        sealed class HolidayRow : VisualElement
        {
            readonly Label _name = Kit.Text("", "bold"), _when = Kit.Text("", "soft small"), _factor = Kit.Text("", "bold");
            int _day;

            public HolidayRow(Action<int> choose)
            {
                var row = new ListRow(() => choose(_day), new Icon("star", 24f, Palette.Hex(0xD98A00)), Kit.Column(_name, _when).Grow().Margin(left: 12f), _factor.Margin(right: 8f));
                row.Class("calendar__holiday");
                Add(row);
            }

            public void Set(HolidayPeriod holiday, int day, string when, int ahead)
            {
                _day = day;
                _name.text = T(holiday.Name);
                _when.text = ahead <= 0 ? T("{0}, now", when) : ahead == 1 ? T("{0}, tomorrow", when) : T("{0}, in {1} days", when, Kit.Number(ahead));
                _factor.text = Kit.Of("×{0:0.00}", holiday.Factor);
                this.Show(true);
            }
        }
    }
}
