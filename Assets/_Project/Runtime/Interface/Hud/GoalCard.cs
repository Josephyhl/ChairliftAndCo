using System;
using ChairliftCo.Core.Economy;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The first objective at the top right: its four parts, each with how far it has come. Folds to its title.</summary>
    public sealed class GoalCard : VisualElement
    {
        readonly UiContext _ui;
        readonly Plate _plate;
        readonly Label _title;
        readonly VisualElement _body;
        readonly Part _days, _profit, _cash, _mood;
        readonly Label _note;
        readonly Icon _fold;
        bool _folded;

        public GoalCard(UiContext ui)
        {
            _ui = ui;
            this.Class("goal-place");
            _plate = new Plate(PlateLook.Snow, 20f, true, 33).Header(Palette.Gold, 54f).Class("goal").Solid();
            Add(_plate);
            _title = Kit.Text("", "goal__title");
            _fold = new Icon("up", 24f);
            var head = Kit.Box("goal__head", new Icon("trophy", 34f), _title, Kit.Spring(), _fold).Solid();
            head.OnClick(e => Fold(!_folded));
            _days = new Part("calendar");
            _profit = new Part("trend-up");
            _cash = new Part("money");
            _mood = new Part("goal");
            _note = Kit.Text("", "wrap soft goal__note");
            _body = Kit.Box("goal__body", _days, _profit, _cash, _mood, _note);
            _plate.With(head, _body);
            ui.Tips.On(_days, T("Days"), T("Finished days counted; the latest seven matter."));
            ui.Tips.On(_profit, T("Profit"), T("What skiing, meals and rentals earned in those days, less the running costs."));
            ui.Tips.On(_cash, T("Your own cash"), T("Cash less what you owe the bank."));
            ui.Tips.On(_mood, T("Happy guests"), T("How satisfied the guests of those days went home, of 100."));
        }

        public void Fold(bool folded)
        {
            _folded = folded;
            _body.Show(!folded);
            _fold.Show(folded ? "down" : "up");
            _plate.EnableInClassList("goal--folded", folded);
        }

        public bool Folded => _folded;

        public void Refresh()
        {
            var business = _ui.Business;
            bool counts = business.GoalCounts, reached = business.GoalMetOnDay > 0;
            _days.Show(counts && !reached);
            _profit.Show(counts && !reached);
            _cash.Show(counts && !reached);
            _mood.Show(counts && !reached);
            _note.Show(!counts || reached);
            if (reached)
            {
                _title.text = T("Goal reached!");
                _note.text = T("You did it on {0}. The mountain is yours: play on as long as you like.", _ui.DateName(business.GoalMetOnDay));
                return;
            }

            if (!counts)
            {
                _title.text = T("Sandbox");
                _note.text = T("Build whatever you dream of. Money is no object here, and there is nothing to win.");
                return;
            }

            _title.text = T("A good week");
            var goal = business.Goal;
            var s = goal.Settings;
            _days.Set(T("Run the resort for {0} days", s.Days), goal.Days + " / " + s.Days, goal.Days / (double)s.Days, goal.EnoughDays);
            long wanted = Money.Cents(s.ProfitDollars);
            _profit.Set(s.ProfitDollars == 0 ? T("Make a profit") : T("Earn {0}", Funds.Format(s.ProfitDollars)), goal.Days == 0 ? "—" : Kit.Change(goal.ProfitCents), goal.Days == 0 ? 0.0 : goal.ProfitMet ? 1.0 : wanted > 0 ? goal.ProfitCents / (double)wanted : 0.0, goal.ProfitMet && goal.Days > 0);
            _cash.Set(T("Own {0}", Funds.Format(s.CashDollars)), Kit.Brief(goal.OwnCashCents), goal.OwnCashCents / (double)Money.Cents(s.CashDollars), goal.CashMet);
            _mood.Set(T("Send guests home happy"), double.IsNaN(goal.Satisfaction) ? "— / " + Kit.Number(s.Satisfaction) : Kit.Number(goal.Satisfaction) + " / " + Kit.Number(s.Satisfaction), double.IsNaN(goal.Satisfaction) ? 0.0 : goal.Satisfaction / s.Satisfaction, goal.SatisfactionMet);
        }

        sealed class Part : VisualElement
        {
            readonly Badge _badge;
            readonly string _icon;
            readonly Label _what, _value;
            readonly Meter _meter;

            public Part(string icon)
            {
                _icon = icon;
                this.Class("row goal__part");
                _badge = new Badge(icon, Palette.Slate, 36f, 18f);
                _what = Kit.Text("");
                _value = Kit.Text("", "bold");
                _meter = new Meter(10f).Margin(top: 4f);
                this.With(_badge, Kit.Column(Kit.Row(_what, Kit.Spring(), _value), _meter).Grow().Margin(left: 12f));
            }

            public void Set(string what, string value, double share, bool met)
            {
                _what.text = what;
                _value.text = value;
                _value.style.color = met ? Palette.Good : Palette.Ink;
                _badge.Show(met ? "check" : _icon, met ? Palette.Green : Palette.Slate);
                _meter.Set(Math.Max(0.0, share), met ? Palette.Green.Main : Palette.Gold.Main);
            }
        }
    }
}
