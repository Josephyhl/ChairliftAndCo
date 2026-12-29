using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The winter: how it has gone so far, and what lies ahead (M9).</summary>
    public sealed class SeasonWindow : Window
    {
        public const int Winter = 0, Calendar = 1, Market = 2, Appeal = 3, Weather = 4;

        public SeasonWindow(UiContext ui, Action close) : base("calendar", "Winter", Palette.Blue, 1080f, 700f, close, ("So far", new WinterPage(ui)), ("Calendar", new CalendarPage(ui)), ("Market", new MarketPage(ui)), ("Appeal", new AppealPage(ui)), ("Weather", new ForecastPage(ui)))
        {
        }
    }

    /// <summary>The current winter's figures, month by month.</summary>
    public sealed class WinterPage : Page
    {
        readonly Label _title, _dates, _left;
        readonly Meter _progress = new Meter(14f);
        readonly SeasonFigures _figures;
        readonly OpeningPlan _opening;
        readonly EmptyNote _empty;
        int _shown = -1;

        public WinterPage(UiContext ui) : base(ui)
        {
            _title = Kit.Text("", "big");
            _dates = Kit.Text("", "soft");
            _left = Kit.Text("", "bold");
            _figures = new SeasonFigures(ui).Grow();
            _opening = new OpeningPlan(ui).Grow();
            _empty = new EmptyNote("calendar", Palette.Blue, "The winter has only just begun", "Every evening the day is added here.");
            this.With(Kit.Row(Kit.Column(_title, _dates), Kit.Spring(), _left), _progress.Margin(top: 8f, bottom: 16f), _opening, _figures, _empty);
        }

        public override void Opened() => _shown = -1;

        /// <summary>"Most resorts here open around Thanksgiving: Thu, Nov 26, in 25 days."</summary>
        public static string Usual(Simulation.ResortBusiness b)
        {
            int day = b.Calendar.FirstDayOf(b.Season), last = b.Calendar.LastDayOf(b.Season);
            while (day < last && b.BusyDay(day).Holiday == null) day++;
            var feast = b.BusyDay(day).Holiday;
            if (feast == null) return "";
            int ahead = day - b.Today;
            return "Most resorts here open around " + feast.Name + ": " + b.Calendar.Describe(day) + (ahead > 0 ? ", in " + Kit.Count(ahead, "day") : ahead == 0 ? ", today" : ", " + Kit.Count(-ahead, "day") + " ago") + ".";
        }

        public override void Refresh()
        {
            var b = Ui.Business;
            _opening.Show(b.Preparing);
            if (b.Preparing) _opening.Refresh();
            var calendar = b.Calendar;
            // Between two winters the one that ended is still the one to look at.
            int season = b.SeasonEnded?.Season ?? b.Season, days = calendar.DaysIn(season);
            int done = b.SeasonEnded != null ? days : calendar.DayOfSeason(b.Day) - (Ui.Planning ? 1 : 0);
            _title.text = "Winter " + calendar.NameOf(season);
            _dates.text = calendar.OpeningOf(season).ToString("MMMM d, yyyy", CultureInfo.InvariantCulture) + " to " + calendar.ClosingOf(season).ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
            _left.text = b.SeasonEnded != null ? "Over" : "Day " + calendar.DayOfSeason(b.Day) + " of " + days + (calendar.IsLastOfSeason(b.Day) ? ", the last one" : ", " + Kit.Count(calendar.DaysLeftAfter(b.Day), "day") + " after it");
            _progress.Set(done / (double)days, Palette.Blue.Main);
            int stamp = b.Preparing ? -2 : b.Days.Count;
            if (_shown == stamp) return;
            _shown = stamp;
            var summary = b.Preparing ? null : b.SummaryOf(season);
            _figures.Show(summary != null);
            _empty.Show(summary == null && !b.Preparing);
            if (summary != null) _figures.Set(summary);
        }
    }

    /// <summary>What the opening of the winter still needs, and what waiting for it costs (Step 10.13).</summary>
    public sealed class OpeningPlan : VisualElement
    {
        readonly UiContext _ui;
        readonly Notes _checks = new Notes(), _hints = new Notes();
        readonly Line _before = new Line("A day of getting ready"), _snow = new Line("Snow guns and snowcats, next 24 hours"), _after = new Line("Once open, a day with every trail closed"), _spent = new Line("Spent on it so far"), _cash = new Line("Cash"), _lasts = new Line("Lasts for");
        readonly PuffButton _toSnow;

        public OpeningPlan(UiContext ui)
        {
            _ui = ui;
            pickingMode = PickingMode.Ignore;
            _toSnow = Kit.Push(Palette.Ice, "snow", "Look after the snow", () => ui.OpenSnow(null), 50f);
            var needs = new Plate(PlateLook.Card, 18f).Class("forecast").With(Kit.Text("TO OPEN FOR THE SEASON", "caps page__heading"), _checks.Margin(top: 6f), Kit.Box("table__divider").Margin(top: 12f, bottom: 10f), _hints, Kit.Row(_toSnow).Margin(top: 14f));
            var costs = new Plate(PlateLook.Card, 18f).Class("forecast").With(Kit.Text("WHAT IT COSTS", "caps page__heading"), _before.Margin(top: 6f), _snow, _after, Kit.Box("table__divider").Margin(top: 10f, bottom: 10f), _spent, _cash, _lasts);
            this.With(Kit.Row(needs.Grow(), Kit.Gap(16f), costs.Grow()));
            this[0].style.alignItems = Align.FlexStart;
        }

        public void Refresh()
        {
            var b = _ui.Business;
            _checks.Begin();
            foreach (var check in b.OpeningChecks()) _checks.Say(check.Missing == null ? NoteKind.Good : NoteKind.Error, check.What + (check.Missing == null ? "" : ": " + char.ToLowerInvariant(check.Missing[0]) + check.Missing.Substring(1)));
            _checks.End();
            _hints.Begin();
            _hints.Say(NoteKind.Info, WinterPage.Usual(b));
            _hints.Say(NoteKind.Info, "You choose the day. Whoever opens on the first few centimeters may have to close again soon.");
            _hints.End();
            long before = b.QuietDayDollars(true), snow = b.Operations == null ? 0 : (long)Math.Round(SnowGunsPage.Ahead(_ui).Cents / 100.0) + b.Operations.GroomingAhead().Dollars;
            _before.Set(Funds.Format(before));
            _snow.Set("about " + Funds.Format(snow));
            _after.Set(Funds.Format(b.QuietDayDollars(false)));
            var summary = b.SummaryOf(b.Season);
            _spent.Set(Kit.Dollars(summary?.Report.ExpenseCents ?? 0));
            _cash.Set(Kit.Dollars(b.Funds.BalanceCents), b.Funds.BalanceCents < 0 ? Palette.Bad : (Color?)null);
            long days = Math.Max(0, b.Funds.Balance) / Math.Max(1, before + snow);
            _lasts.Set(b.Funds.Unlimited ? "ever" : Kit.Count(days, "more day") + " like this", days < 7 && !b.Funds.Unlimited ? Palette.Bad : (Color?)null);
        }
    }

    /// <summary>A winter in figures: headline tiles and a row for each month.</summary>
    public sealed class SeasonFigures : VisualElement
    {
        static readonly string[] Heads = { "Month", "Days", "Guests", "A day", "Income", "Costs", "Profit" };
        static readonly float[] HeadWidths = { 0f, 76f, 118f, 96f, 150f, 150f, 150f };

        readonly UiContext _ui;
        readonly Tile _profit, _guests, _busiest, _mood, _cash, _passes;
        readonly VisualElement _rows = Kit.Column();
        readonly Label _weather = Kit.Text("", "soft wrap");

        public SeasonFigures(UiContext ui)
        {
            _ui = ui;
            pickingMode = PickingMode.Ignore;
            _profit = new Tile("trend-up", Palette.Green, "Profit");
            _guests = new Tile("guests", Palette.Green, "Guests");
            _busiest = new Tile("ski", Palette.Teal, "Busiest day");
            _mood = new Tile("heart", Palette.Coral, "Mood on the way home");
            _cash = new Tile("wallet", Palette.Gold, "Cash");
            _passes = new Tile("pass", Palette.Blue, "Season passes sold");
            ui.Tips.On(_profit, "Profit", "What the winter's days earned, less what running the resort cost. Building and interest come on top.");
            var head = Kit.Row().Class("table__head");
            for (int i = 0; i < Heads.Length; i++) head.Add(i == 0 ? Kit.Text(Heads[i], "soft small").Grow() : Kit.Text(Heads[i], "soft small right").Wide(HeadWidths[i]));
            this.With(Kit.Row(_profit.Grow(), Kit.Gap(12f), _guests.Grow(), Kit.Gap(12f), _busiest.Grow()),
                Kit.Row(_mood.Grow(), Kit.Gap(12f), _cash.Grow(), Kit.Gap(12f), _passes.Grow()).Margin(top: 12f),
                new Plate(PlateLook.Card, 16f).Class("table").With(head, _rows).Margin(top: 16f),
                Kit.Row(new Icon("snow", 24f, Palette.SoftInk), _weather.Grow().Margin(left: 10f)).Margin(top: 12f));
        }

        public void Set(SeasonSummary s)
        {
            var r = s.Report;
            long profit = r.OperatingProfitCents;
            _profit.Badged(profit < 0 ? "trend-down" : "trend-up", profit < 0 ? Palette.Red : Palette.Green).Set(Kit.Change(profit), Kit.Dollars(r.RevenueCents) + " earned" + (r.InterestCents > 0 ? ", " + Kit.Dollars(r.InterestCents) + " interest" : ""), profit < 0 ? Palette.Bad : Palette.Good);
            _guests.Set(Kit.Number(s.Guests), Kit.Number(s.GuestsPerDay) + " a day" + (s.Lost > 0 ? ", " + Kit.Number(s.Lost) + " did not get in" : ""));
            _busiest.Set(Kit.Number(s.Busiest.Visitors.Admitted), _ui.DateName(s.Busiest.Day));
            _mood.Set(double.IsNaN(s.Satisfaction) ? "—" : Kit.Number(s.Satisfaction), "reputation " + Kit.Number(s.Reputation));
            _cash.Set(Kit.Dollars(r.ClosingCashCents), s.DebtCents > 0 ? Kit.Dollars(s.DebtCents) + " owed to the bank" : "no debt", r.ClosingCashCents < 0 ? Palette.Bad : (Color?)null);
            _passes.Set(Kit.Number(s.PassesSold), Kit.Count(s.Holders, "holder"));
            var said = new List<string> { Kit.Number(s.SnowCm) + " cm of snow and " + Kit.Number(s.RainMm) + " mm of rain" };
            if (s.PowderDays > 0) said.Add(Kit.Count(s.PowderDays, "powder day"));
            if (s.PreseasonDays > 0 && (s.OpenedOn > 0 || _ui.Business.SeasonEnded != null)) said.Insert(0, s.OpenedOn > 0 ? "Open since " + _ui.DateName(s.OpenedOn) : "Never open");
            if (s.ClosedDays > 0) said.Add(Kit.Count(s.ClosedDays, "day") + " closed");
            if (s.HeldHours >= 0.5) said.Add(Kit.Count((long)Math.Round(s.HeldHours), "hour") + " of wind holds");
            _weather.text = string.Join(", ", said) + ". The weather " + (Math.Abs(s.ByWeather) < 0.5 ? "changed little." : s.ByWeather < 0.0 ? "kept about " + Kit.Number(-s.ByWeather) + " guests away." : "brought about " + Kit.Number(s.ByWeather) + " guests more.");
            _rows.Clear();
            foreach (var m in s.Months) Row(m.Name, m.OpenDays, m.Guests, m.Report, false);
            if (s.Months.Count < 2) return;
            _rows.Add(Kit.Box("table__divider"));
            Row("The winter", s.Days.Count - s.PreseasonDays, s.Guests, r, true);
        }

        void Row(string name, int days, int guests, FinancialReport r, bool total)
        {
            string[] cells = { name, Kit.Number(days), Kit.Number(guests), Kit.Number(guests / (double)Math.Max(1, days)), Kit.Dollars(r.RevenueCents), Kit.Dollars(r.ExpenseCents), Kit.Change(r.OperatingProfitCents) };
            var row = Kit.Row().Class("table__row").Class(total ? "table__row--total" : null);
            for (int i = 0; i < cells.Length; i++)
            {
                var cell = Kit.Text(cells[i], i == 0 ? "bold" : total || i == cells.Length - 1 ? "bold right" : "right");
                if (i == 0) cell.Grow();
                else cell.Wide(HeadWidths[i]);
                if (i == cells.Length - 1) cell.style.color = r.OperatingProfitCents < 0 ? Palette.Bad : Palette.Good;
                row.Add(cell);
            }

            _rows.Add(row);
        }
    }

    /// <summary>The look back when a winter is over, and the way into the next one.</summary>
    public sealed class SeasonReportWindow : Window
    {
        readonly UiContext _ui;
        readonly SeasonFigures _figures;
        readonly Notes _notes = new Notes();
        readonly PuffButton _next;

        public SeasonReportWindow(UiContext ui, Action close, Action accounts, Action next) : base("trophy", "The winter is over", Palette.Gold, 1000f, 0f, close)
        {
            _ui = ui;
            _figures = new SeasonFigures(ui);
            _next = Kit.Push(Palette.Green, "snow", "", next, 58f);
            ui.Tips.On(_next, "Go on to the next winter", "The resort, its money, its loans and its name stay as they are. The summer costs nothing.");
            Body.With(_figures, _notes.Margin(top: 14f),
                Kit.Row(Kit.Push(Palette.Snow, "book", "Accounts", accounts, 50f), Kit.Gap(10f), ui.Tips.On(Kit.Push(Palette.Snow, "wrench", "Look around first", close, 50f), "Look around first", "Build and plan as long as you like."), Kit.Spring(), _next).Margin(top: 18f));
        }

        /// <summary>Tells about the winter that has ended.</summary>
        public void Tell()
        {
            var s = _ui.Business.SeasonEnded;
            if (s == null) return;
            var calendar = _ui.Business.Calendar;
            Title = "Winter " + s.Name + " is over";
            _figures.Set(s);
            _next.Say("On to winter " + calendar.NameOf(s.Season + 1));
            _notes.Begin();
            _notes.Say(NoteKind.Info, (_ui.Business.Preseason ? "The next winter begins on " + _ui.DateName(calendar.FirstDayOf(s.Season + 1)) + ", and you open when you are ready." : "The next winter opens on " + _ui.DateName(calendar.FirstDayOf(s.Season + 1)) + ".") + " Nothing is charged over the summer, and loans cost no interest until then.");
            if (s.Holders > 0) _notes.Say(NoteKind.Info, "The passes of " + Kit.Count(s.Holders, "holder") + " have run out. About " + Kit.Number(_ui.Business.PassForecast().Sales) + " will be bought on the opening day.");
            _notes.End();
        }
    }
}
