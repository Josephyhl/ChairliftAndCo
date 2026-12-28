using System;
using System.Collections.Generic;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// Why people come (Step 9.6): what the resort is worth to the region and how far that has got around, what each part of it adds,
    /// what changed lately, and what would bring more.
    /// </summary>
    public sealed class AppealPage : Page
    {
        const int MostAdvice = 4, MostChanges = 4, DaysBack = 7;

        readonly DemandStep _worth, _known;
        readonly FactorRow[] _factors = new FactorRow[ResortAppeal.Factors];
        readonly AdviceRow[] _advice = new AdviceRow[MostAdvice];
        readonly Line[] _changes = new Line[MostChanges];
        readonly Label _since, _nothing;
        readonly Notes _notes = new Notes();

        public AppealPage(UiContext ui) : base(ui)
        {
            _worth = new DemandStep("What the resort is worth", Palette.Blue.Main);
            _known = new DemandStep("Who comes for it by now", Palette.Teal.Main);
            ui.Tips.On(_worth, "What the resort is worth", "How many guests an ordinary day would have if everybody in the region knew what there is here, against the best resort there could be.");
            ui.Tips.On(_known, () => ("Word gets around", "Every evening the guests of an ordinary day come " + Kit.Percent(Ui.Business.Economy.Region.Appeal.AwarenessShare) + " closer to what the resort is worth, after building as after tearing down. Prices, the date and closed lifts count at once."));
            var card = new Plate(PlateLook.Card, 18f).Class("forecast").With(_worth, _known.Margin(top: 14f));
            var factors = new Plate(PlateLook.Card, 16f).Class("appeal__factors");
            for (int i = 0; i < _factors.Length; i++)
            {
                if (i == ResortAppeal.MountainFactors) factors.Add(Kit.Box("table__divider"));
                var factor = (AppealFactor)i;
                _factors[i] = ui.Tips.On(new FactorRow(Words.Appeal(factor), Words.IconOf(factor), i < ResortAppeal.MountainFactors ? Palette.Blue.Main : Palette.Green.Main), Words.Appeal(factor), Words.About(factor));
                factors.Add(_factors[i]);
            }

            var left = Kit.Column(card, Heading("WHAT DRAWS THEM, IN GUESTS A DAY").Margin(top: 14f), factors).Wide(560f);

            var advice = Kit.Column();
            for (int i = 0; i < _advice.Length; i++) advice.Add(_advice[i] = new AdviceRow(ui));
            var changes = new Plate(PlateLook.Card, 16f).Class("appeal__changes");
            for (int i = 0; i < _changes.Length; i++) changes.Add(_changes[i] = new Line(""));
            _nothing = Kit.Text("The resort is as it was.", "soft");
            changes.Add(_nothing);
            _since = Heading("");
            var right = Kit.Column(Heading("WHAT WOULD BRING MORE"), advice, _since.Margin(top: 14f), changes, _notes.Margin(top: 12f)).Grow().Margin(left: 22f);
            var sides = Kit.Row(left, right).Grow();
            sides.style.alignItems = Align.FlexStart;
            Add(sides);
        }

        public override void Refresh()
        {
            var b = Ui.Business;
            var region = b.Economy.Region;
            var market = region.Market;
            var now = b.Appeal;
            var known = b.Awareness;
            _worth.Set(Kit.Number(now.Target) + " a day", Kit.Percent(market.Penetration(now.Target)) + " of the " + Kit.Number(market.MatureDemand) + " there are at best", market.Penetration(now.Target));
            double tomorrow = known.Next(now.Target) - known.Demand, share = known.Of(now.Target);
            _known.Set(Kit.Number(known.Demand) + " a day", Math.Abs(tomorrow) < 0.5 ? "Everybody knows what there is." : tomorrow > 0.0 ? Kit.Percent(share) + " of what it is worth; " + MarketPage.Signed(tomorrow) + " by tomorrow, as word gets around"
                : "More than it is worth by now; " + MarketPage.Signed(tomorrow) + " by tomorrow, as word gets around", market.Penetration(known.Demand));

            double most = 1.0;
            foreach (var part in now.Parts) most = Math.Max(most, part.Guests);
            for (int i = 0; i < _factors.Length; i++) _factors[i].Set(AmountOf(now[(AppealFactor)i]), now[(AppealFactor)i].Guests, most);

            var advice = AppealAdvice.For(now, region.Appeal, market);
            for (int i = 0; i < _advice.Length; i++) _advice[i].Set(i < advice.Count ? advice[i] : (AppealAdvice?)null);

            int from = Math.Max(0, b.Day - 1 - DaysBack);
            _since.text = from == 0 ? "WHAT CHANGED SINCE YOU TOOK OVER" : "WHAT CHANGED IN THE LAST " + DaysBack + " DAYS";
            var changes = now.ChangesSince(b.AppealAfter(from));
            for (int i = 0; i < _changes.Length; i++)
            {
                _changes[i].Show(i < changes.Count);
                if (i >= changes.Count) continue;
                double by = changes[i].Guests;
                if (i == _changes.Length - 1 && changes.Count > _changes.Length)
                {
                    by = 0.0;
                    for (int k = i; k < changes.Count; k++) by += changes[k].Guests;
                    _changes[i].Set("Everything else", MarketPage.Signed(by), MarketPage.Tint(by));
                }
                else _changes[i].Set(Words.Change(changes[i].Factor, by > 0.0), MarketPage.Signed(by), MarketPage.Tint(by));
            }

            _nothing.Show(changes.Count == 0);
            _notes.Begin();
            if (b.OpenShare < 0.995) _notes.Say(NoteKind.Warning, "Some of it is closed: only " + Kit.Percent(b.OpenShare) + " of them come until it opens again.");
            _notes.Say(NoteKind.Info, "What guests say counts on top of this: reputation " + Kit.Number(b.Reputation.Score) + ", " + Kit.Of("×{0:0.00}", DemandModel.ReputationFactor(b.Reputation.Score, b.Economy.Demand)) + " for day guests.");
            _notes.End();
        }

        static string AmountOf(AppealPart part) => part.Factor switch
        {
            AppealFactor.Terrain => Kit.Of("{0:0.0} ha", part.Amount),
            AppealFactor.RunLength => Kit.Of("{0:0.0} km", part.Amount),
            AppealFactor.Vertical => Kit.Number(part.Amount) + " m",
            AppealFactor.Variety => Kit.Of("{0:0.#} of 4", part.Amount),
            AppealFactor.LiftCapacity => Kit.Number(part.Amount) + " an hour",
            AppealFactor.LiftNetwork => Kit.Of("{0:0.#}", part.Amount),
            _ => part.Amount >= 0.995 ? "enough" : "for " + Kit.Percent(part.Amount),
        };

        /// <summary>One reason to come: how much of it there is and the guests it brings.</summary>
        sealed class FactorRow : VisualElement
        {
            readonly Label _amount = Kit.Text("", "soft small right"), _guests = Kit.Text("", "bold right");
            readonly Meter _meter = new Meter(9f);
            readonly Color _color;

            public FactorRow(string name, string icon, Color color)
            {
                _color = color;
                this.Class("row appeal__factor").With(new Icon(icon, 21f, Palette.SoftInk), Kit.Text(name).Wide(178f).Margin(left: 10f), _amount.Wide(92f), _meter.Grow().Margin(left: 14f, right: 4f), _guests.Wide(52f));
            }

            public void Set(string amount, double guests, double most)
            {
                _amount.text = amount;
                _guests.text = Kit.Number(guests);
                _meter.Set(guests / most, _color);
            }
        }

        /// <summary>Something to do about it, and the guests that would bring; a click opens the panel where it is done.</summary>
        sealed class AdviceRow : VisualElement
        {
            readonly Icon _icon = new Icon("plus", 26f, Palette.SoftInk);
            readonly Label _what = Kit.Text("", "bold"), _how = Kit.Text("", "soft small wrap"), _guests = Kit.Text("", "bold").Ink(Palette.Good);
            AppealStep _step;

            public AdviceRow(UiContext ui)
            {
                Add(new ListRow(() => ui.Open(_step == AppealStep.Run || _step == AppealStep.NewDifficulty ? MainPanel.Trails : _step == AppealStep.Lift || _step == AppealStep.StrongerLift ? MainPanel.Lifts : MainPanel.Buildings),
                    _icon, Kit.Column(_what, _how).Grow().Margin(left: 12f), _guests.Margin(left: 8f, right: 8f)).Class("calendar__holiday"));
            }

            public void Set(AppealAdvice? advice)
            {
                this.Show(advice.HasValue);
                if (!advice.HasValue) return;
                var a = advice.Value;
                _step = a.Step;
                var (icon, what, how) = a.Step switch
                {
                    AppealStep.Run => ("trail", "Another run", Kit.Number(AppealAdvice.RunMeters) + " m on ground of its own, say."),
                    AppealStep.NewDifficulty => ("steep", "A first " + (a.Level == DifficultyLevel.DoubleBlack ? "double black" : a.Level.ToString().ToLowerInvariant()) + " run", a.Level == DifficultyLevel.Green ? "Nothing for beginners yet." : "Nothing for better skiers yet."),
                    AppealStep.Lift => ("lift", "Another lift", "With a run that no other lift leads to."),
                    AppealStep.StrongerLift => ("riders", "A stronger lift", "The runs have room for more riders."),
                    AppealStep.Tickets => ("ticket", Kit.Count((long)a.Amount, "more ticket window", "more ticket windows"), "A ticket office, or a larger lodge."),
                    AppealStep.Food => ("meal", Kit.Count((long)a.Amount, "more seat", "more seats"), "A restaurant, or a larger lodge."),
                    AppealStep.Rental => ("rental", Kit.Count((long)a.Amount, "more rental set", "more rental sets"), "A rental shop, or a larger lodge."),
                    _ => ("parking", Kit.Count((long)a.Amount, "more parking space", "more parking spaces"), "Another lot, or a larger one."),
                };
                _icon.Show(icon);
                _what.text = what;
                _how.text = how;
                _guests.text = "+" + Kit.Number(a.Guests) + " a day";
            }
        }
    }

    /// <summary>One stage of the demand: a name, how many, and a bar against what the region could give.</summary>
    sealed class DemandStep : VisualElement
    {
        readonly Label _name, _value, _about;
        readonly Meter _meter = new Meter(14f);
        readonly Color _color;

        public DemandStep(string name, Color color)
        {
            _color = color;
            _name = Kit.Text(name, "bold");
            _value = Kit.Text("", "bold big market__value");
            _about = Kit.Text("", "soft small wrap");
            this.With(Kit.Row(_name, Kit.Spring(), _value), _meter.Margin(top: 4f, bottom: 4f), _about);
        }

        public void Named(string name) => _name.text = name;

        public void Set(string value, string about, double share)
        {
            _value.text = value;
            _about.text = about;
            _meter.Set(share, _color);
        }
    }
}
