using System;
using ChairliftCo.Core.Economy;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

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

        public DayReportWindow(UiContext ui, Action close, Action openNext, Action<int> accounts) : base("moon", T("The day is over"), Palette.Blue, 860f, 0f, close)
        {
            _ui = ui;
            _verdict = Kit.Text("", "soft");
            _result = Kit.Text("", "report__result");
            _cash = Kit.Text("", "soft");
            _guests = new Tile("guests", Palette.Green, T("Guests who came in"));
            _reputation = new Tile("star", Palette.Gold, T("Reputation"));
            _moodValue = Kit.Text("", "tile__value");
            _moodSmall = Kit.Text("", "tile__small");
            var mood = new Plate(PlateLook.Card, 15f).Class("tile").With(_face, Kit.Column(Kit.Text(T("Mood on the way home"), "tile__label"), _moodValue, _moodSmall).Grow().Margin(left: 13f));
            var hero = new Plate(PlateLook.Card, 18f).Class("report__hero").With(new Badge("money", Palette.Gold, 74f, 37f), Kit.Column(_verdict, _result, _cash).Margin(left: 20f));
            _goalText = Kit.Text("", "bold");
            _goal = new Plate(PlateLook.Ice, 15f).Class("row report__goal").With(new Badge("trophy", Palette.Gold, 40f, 20f), Kit.Column(_goalText, _goalMeter.Margin(top: 7f)).Grow().Margin(left: 14f));
            _next = Kit.Push(Palette.Green, "sun", "", openNext, 58f);
            ui.Tips.On(_next, T("Open the resort again"), T("Prices, meals and switches stay as you leave them now."), "N");
            Body.With(
                Kit.Row(hero.Grow(1.25f), Kit.Gap(14f), Kit.Column(_guests, Kit.Gap(12f), Kit.Row(mood.Grow(1.25f), Kit.Gap(12f), _reputation.Grow())).Grow(2f)).Class("stretch"),
                Kit.Text(T("HOW IT WENT"), "caps").Margin(top: 20f, bottom: 8f), _notes, _goal.Margin(top: 12f),
                Kit.Row(Kit.Push(Palette.Snow, "book", T("Accounts"), () => accounts(ui.Business.LastDay?.Day ?? 0), 50f), Kit.Gap(10f), Kit.Push(Palette.Snow, "guests", T("Guests"), () => ui.Open(MainPanel.Guests), 50f), Kit.Gap(10f),
                    ui.Tips.On(Kit.Push(Palette.Snow, "wrench", T("Plan first"), close, 50f), T("Plan first"), T("Build, set prices and meals; time stands still until you open.")), Kit.Spring(), _next).Margin(top: 20f));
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
            Title = day.Closed ? T("{0}: {1}", _ui.DateName(day.Day), WindWords.ClosedBy(day)) : T("{0} is over", _ui.DateName(day.Day));
            long profit = r.OperatingProfitCents;
            _verdict.text = profit < 0 ? T("The resort lost") : T("The resort earned");
            _result.text = Kit.Dollars(Math.Abs(profit));
            _result.style.color = profit < 0 ? Palette.Bad : Palette.Good;
            _cash.text = T("{0} in cash", Kit.Dollars(r.ClosingCashCents));
            var v = day.Visitors;
            _guests.Set(Kit.Number(v.Admitted), day.Closed ? day.KeptAway >= 1.0 ? T("the weather kept about {0} away", Kit.Number(day.KeptAway)) : null : before == null ? v.LostTotal > 0 ? T("{0} more did not stay", Kit.Number(v.LostTotal)) : null : Than(v.Admitted - before.Visitors.Admitted));
            bool mood = !double.IsNaN(v.AverageSatisfaction);
            _face.Set(mood ? v.AverageSatisfaction / 100.0 : double.NaN);
            _moodValue.text = mood ? Kit.Number(v.AverageSatisfaction) : "—";
            _moodSmall.text = day.Closed ? T("nobody was here") : mood ? v.AverageSatisfaction >= 75.0 ? T("happy") : v.AverageSatisfaction >= 60.0 ? T("content") : v.AverageSatisfaction >= 50.0 ? T("so-so") : T("unhappy") : T("nobody to ask");
            double change = b.Reputation.LastChange;
            _reputation.Set(Kit.Number(day.Reputation), Math.Abs(change) < 0.05 ? T("unchanged") : T("{0}{1:0.0} tonight", change > 0.0 ? "+" : "−", Math.Abs(change)));

            _notes.Begin();
            int said = 0;
            foreach (var line in DayReview.Lines(day, before, _ui.DateName))
            {
                // The first line repeats the result that stands above in large.
                if (said++ == 0 || said > Most + 1) continue;
                _notes.Say(line.Bad ? NoteKind.Warning : NoteKind.Info, line.Text);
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
                _goalText.text = reached ? b.GoalMetOnDay == day.Day ? T("Goal reached: a good week! The mountain is yours.") : T("Goal reached on {0}. Play on as long as you like.", _ui.DateName(b.GoalMetOnDay))
                    : !goal.EnoughDays ? T("A good week: day {0} of {1}", goal.Days, goal.Settings.Days) : T("A good week: {0} of 4 parts done", met);
                _goalMeter.Set(reached ? 1.0 : !goal.EnoughDays ? goal.Days / (double)goal.Settings.Days : met / 4.0, reached ? Palette.Green.Main : Palette.Gold.Main);
            }
        }

        static string Than(int more) => more == 0 ? T("as many as the day before") : more > 0 ? T("{0} more than the day before", Kit.Number(more)) : T("{0} fewer than the day before", Kit.Number(-more));

        public override void Refresh()
        {
            bool over = _ui.Business.SeasonEnded != null;
            string next = _ui.DateName(_ui.Business.Day);
            _next.Say(over ? T("How the winter went") : WindWords.WaitsForMorning(_ui) ? T("On to the morning") : WindWords.Shut(_ui) != null ? T("Closed too: {0}", next) : T("Open {0}", next));
            _next.Blocked = over ? null : StatusPanel.OpenBlocker(_ui);
        }
    }
}
