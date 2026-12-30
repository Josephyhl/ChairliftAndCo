using System;
using ChairliftCo.Core.Economy;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The evening's look back: what the day made, how the guests went home, why, and the way into the next day.</summary>
    public sealed class DayReportWindow : Window
    {
        const int Most = 7;

        readonly UiContext _ui;
        readonly MoodFace _face = new MoodFace(46f);
        readonly Label _result, _verdict, _cash, _moodValue, _moodSmall;
        readonly Tile _guests, _reputation;
        readonly Notes _notes = new Notes();
        readonly VisualElement _goal;
        readonly Label _goalText;
        readonly Meter _goalMeter = new Meter(12f);
        readonly PuffButton _next;

        public DayReportWindow(UiContext ui, Action close, Action openNext, Action<int> accounts) : base("moon", "The day is over", Palette.Blue, 860f, 0f, close)
        {
            _ui = ui;
            _verdict = Kit.Text("", "soft");
            _result = Kit.Text("", "report__result");
            _cash = Kit.Text("", "soft");
            _guests = new Tile("guests", Palette.Green, "Guests who came in");
            _reputation = new Tile("star", Palette.Gold, "Reputation");
            _moodValue = Kit.Text("", "tile__value");
            _moodSmall = Kit.Text("", "tile__small");
            var mood = new Plate(PlateLook.Card, 15f).Class("tile").With(_face, Kit.Column(Kit.Text("Mood on the way home", "tile__label"), _moodValue, _moodSmall).Grow().Margin(left: 13f));
            var hero = new Plate(PlateLook.Card, 18f).Class("report__hero").With(new Badge("money", Palette.Gold, 74f, 37f), Kit.Column(_verdict, _result, _cash).Margin(left: 20f));
            _goalText = Kit.Text("", "bold");
            _goal = new Plate(PlateLook.Ice, 15f).Class("row report__goal").With(new Badge("trophy", Palette.Gold, 40f, 20f), Kit.Column(_goalText, _goalMeter.Margin(top: 7f)).Grow().Margin(left: 14f));
            _next = Kit.Push(Palette.Green, "sun", "", openNext, 58f);
            ui.Tips.On(_next, "Open the resort again", "Prices, meals and switches stay as you leave them now.", "N");
            Body.With(
                Kit.Row(hero.Grow(1.25f), Kit.Gap(14f), Kit.Column(_guests, Kit.Gap(12f), Kit.Row(mood.Grow(1.25f), Kit.Gap(12f), _reputation.Grow())).Grow(2f)).Class("stretch"),
                Kit.Text("HOW IT WENT", "caps").Margin(top: 20f, bottom: 8f), _notes, _goal.Margin(top: 12f),
                Kit.Row(Kit.Push(Palette.Snow, "book", "Accounts", () => accounts(ui.Business.LastDay?.Day ?? 0), 50f), Kit.Gap(10f), Kit.Push(Palette.Snow, "guests", "Guests", () => ui.Open(MainPanel.Guests), 50f), Kit.Gap(10f),
                    ui.Tips.On(Kit.Push(Palette.Snow, "wrench", "Plan first", close, 50f), "Plan first", "Build, set prices and meals; time stands still until you open."), Kit.Spring(), _next).Margin(top: 20f));
        }

        /// <summary>The report of a day with guests was put away.</summary>
        public event Action Read;

        public override void Close()
        {
            bool read = IsOpen && _ui.Business.LastDay != null && _ui.Business.LastDay.Visitors.Admitted > 0;
            base.Close();
            if (read) Read?.Invoke();
        }

        /// <summary>Tells about the day that closed last.</summary>
        public void Tell()
        {
            var b = _ui.Business;
            var day = b.LastDay;
            if (day == null) return;
            var before = b.Days.Count > 1 ? b.Days[b.Days.Count - 2] : null;
            var r = day.Report;
            Title = _ui.DateName(day.Day) + (day.Closed ? ": " + WindWords.ClosedBy(day) : " is over");
            long profit = r.OperatingProfitCents;
            _verdict.text = profit < 0 ? "The resort lost" : "The resort earned";
            _result.text = Kit.Dollars(Math.Abs(profit));
            _result.style.color = profit < 0 ? Palette.Bad : Palette.Good;
            _cash.text = Kit.Dollars(r.ClosingCashCents) + " in cash";
            var v = day.Visitors;
            _guests.Set(Kit.Number(v.Admitted), day.Closed ? day.KeptAway >= 1.0 ? "the weather kept about " + Kit.Number(day.KeptAway) + " away" : null : before == null ? v.LostTotal > 0 ? Kit.Count(v.LostTotal, "more", "more") + " did not stay" : null : Than(v.Admitted - before.Visitors.Admitted));
            bool mood = !double.IsNaN(v.AverageSatisfaction);
            _face.Set(mood ? v.AverageSatisfaction / 100.0 : double.NaN);
            _moodValue.text = mood ? Kit.Number(v.AverageSatisfaction) : "—";
            _moodSmall.text = day.Closed ? "nobody was here" : mood ? v.AverageSatisfaction >= 75.0 ? "happy" : v.AverageSatisfaction >= 60.0 ? "content" : v.AverageSatisfaction >= 50.0 ? "so-so" : "unhappy" : "nobody to ask";
            double change = b.Reputation.LastChange;
            _reputation.Set(Kit.Number(day.Reputation), Math.Abs(change) < 0.05 ? "unchanged" : Kit.Of("{0}{1:0.0} tonight", change > 0.0 ? "+" : "−", Math.Abs(change)));

            _notes.Begin();
            int said = 0;
            foreach (string line in DayReview.Of(day, before, _ui.DateName))
            {
                // The first line repeats the result that stands above in large.
                if (said++ == 0 || said > Most + 1) continue;
                bool bad = line.Contains("went home") || line.Contains("the resort closed") || line.Contains("stayed closed") || line.Contains("wind hold") || line.Contains("got none") || line.Contains("thrown away") || line.Contains("stayed away") || line.Contains("too dear") || line.Contains("Nobody") || line.Contains("raise prices") || line.Contains("more than it sold");
                _notes.Say(bad ? NoteKind.Warning : NoteKind.Info, line);
            }

            string warning = b.CashWarning();
            if (warning != null) _notes.Say(NoteKind.Error, warning);
            _notes.End();

            bool counts = b.GoalCounts;
            _goal.Show(counts);
            if (counts)
            {
                var goal = b.Goal;
                bool reached = b.GoalMetOnDay > 0;
                int met = (goal.EnoughDays ? 1 : 0) + (goal.Days > 0 && goal.ProfitMet ? 1 : 0) + (goal.CashMet ? 1 : 0) + (goal.SatisfactionMet ? 1 : 0);
                _goalText.text = reached ? b.GoalMetOnDay == day.Day ? "Goal reached: a good week! The mountain is yours." : "Goal reached on " + _ui.DateName(b.GoalMetOnDay) + ". Play on as long as you like."
                    : !goal.EnoughDays ? "A good week: day " + goal.Days + " of " + goal.Settings.Days : "A good week: " + met + " of 4 parts done";
                _goalMeter.Set(reached ? 1.0 : !goal.EnoughDays ? goal.Days / (double)goal.Settings.Days : met / 4.0, reached ? Palette.Green.Main : Palette.Gold.Main);
            }
        }

        static string Than(int more) => more == 0 ? "as many as the day before" : Kit.Number(Math.Abs(more)) + (more > 0 ? " more" : " fewer") + " than the day before";

        public override void Refresh()
        {
            bool over = _ui.Business.SeasonEnded != null;
            _next.Say(over ? "How the winter went" : WindWords.WaitsForMorning(_ui) ? "On to the morning" : (WindWords.Shut(_ui) != null ? "Closed too: " : "Open ") + _ui.DateName(_ui.Business.Day));
            _next.Blocked = over ? null : StatusPanel.OpenBlocker(_ui);
        }
    }
}
