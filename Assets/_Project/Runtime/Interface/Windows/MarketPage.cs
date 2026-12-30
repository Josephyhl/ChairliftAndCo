using System;
using System.Collections.Generic;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Runtime.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The market and the demand (Step 9.4): on the left how many people want to come, from what the region could give down to one
    /// day; on the right who really came, who got in, and why the others did not.
    /// </summary>
    public sealed class MarketPage : Page
    {
        const int MostReasons = 5;

        readonly DemandStep _region, _ordinary, _expected;
        readonly Line _prices, _reputation, _calendar, _weather, _swing;
        readonly Label _when, _came, _in, _split, _winter, _noneLost;
        readonly SplitBar _bar = new SplitBar(16f, Palette.Green.Main, Palette.Red.Main);
        readonly VisualElement _facts, _reasons = Kit.Column();
        readonly EmptyNote _nobody;
        readonly List<ReasonRow> _rows = new List<ReasonRow>();

        public MarketPage(UiContext ui) : base(ui)
        {
            _region = new DemandStep(T("The region at its best"), Palette.Slate.Main);
            _ordinary = new DemandStep(T("Want to come on an ordinary day"), Palette.Blue.Main);
            _expected = new DemandStep("", Palette.Teal.Main);
            _prices = new Line(T("Your prices"));
            _reputation = new Line(T("Your reputation"));
            _calendar = new Line("");
            _weather = new Line("");
            _swing = new Line(T("A day is never quite as expected"));
            ui.Tips.On(_region, () => (T("What the region could give"), T("The best resort there could be here would have about this many guests on an ordinary day. No day ever brings more than {0}.", Kit.Number(Ui.Business.Economy.Region.Market.DailyCap))));
            ui.Tips.On(_ordinary, T("An ordinary day"), T("How many people like the resort well enough to come: at the usual prices, with a fair reputation. Passholders are among them. Lifts, runs and more to choose from bring more, each step a little less than the one before."));
            ui.Tips.On(_expected, T("Expected"), T("The same people once prices, reputation and the day itself have had their say."));
            var wants = new Plate(PlateLook.Card, 18f).Class("forecast").With(_region, _ordinary.Margin(top: 16f), Kit.Box("table__divider").Margin(top: 18f, bottom: 10f), _prices, _reputation, _calendar, _weather, _swing, _expected.Margin(top: 14f));

            _when = Heading("");
            _in = Kit.Text("", "forecast__guests");
            _came = Kit.Text("", "soft");
            _split = Kit.Text("", "soft small");
            _noneLost = Kit.Text(T("Everyone who came could be let in."), "soft wrap");
            _winter = Kit.Text("", "soft small wrap");
            _facts = Kit.Column(Kit.Row(new Badge("guests", Palette.Green, 58f, 18f), Kit.Column(_in, _came).Grow().Margin(left: 15f)), _bar.Margin(top: 14f, bottom: 6f), _split,
                Kit.Box("table__divider").Margin(top: 14f, bottom: 10f), _reasons, _noneLost, _winter.Margin(top: 12f));
            _nobody = new EmptyNote("guests", Palette.Green, T("Nobody has come yet"), T("After the first day you see here who got in, and why others did not."));
            var came = new Plate(PlateLook.Card, 18f).Class("forecast").With(_facts, _nobody).Grow();
            for (int i = 0; i < MostReasons; i++)
            {
                var row = new ReasonRow(ui);
                _rows.Add(row);
                _reasons.Add(row);
            }

            var sides = Kit.Row(Kit.Column(Heading(T("WHO WANTS TO COME")), wants, Kit.Text(T("Wanting to come is not getting in: that is up to your parking, tickets and rental gear."), "soft small wrap").Margin(top: 12f)).Wide(492f), Kit.Column(_when, came).Grow().Margin(left: 26f)).Grow();
            sides.style.alignItems = Align.FlexStart;
            Add(sides);
        }

        public override void Refresh()
        {
            var b = Ui.Business;
            var market = b.Economy.Region.Market;
            bool planning = Ui.Planning;
            var f = planning || b.TodaysForecast == null ? b.Forecast() : b.TodaysForecast;
            _region.Set(T("{0} a day", Kit.Number(market.MatureDemand)), T(b.Economy.Region.Name), 1.0);
            string share = T("{0} of that, {1} of them with a season pass", Kit.Percent(market.Penetration(f.Baseline)), Kit.Number(f.PassBaseline));
            if (b.Appeal.Target > 1.02 * b.Awareness.Demand) share = T("{0}; {1} once word has got around", share, Kit.Number(b.Appeal.Target));
            _ordinary.Set(T("{0} a day", Kit.Number(f.Baseline)), share, market.Penetration(f.Baseline));
            _prices.Set(Signed(f.ByPrices), Tint(f.ByPrices));
            _reputation.Set(Signed(f.ByReputation), Tint(f.ByReputation));
            _calendar.Set(DayLine(b.BusyDay(b.Day)), Signed(f.ByCalendar), Tint(f.ByCalendar));
            _weather.Set(WindWords.DayLine(b, b.Day), Signed(f.ByWeather), Tint(f.ByWeather));
            _swing.Set("±" + Kit.Percent(b.Economy.Demand.DailyVariation), Palette.SoftInk);
            _expected.Named(T("Expected on {0}", Ui.DateName(b.Day)));
            _expected.Set(Kit.Number(f.Total), T("{0} day guests and {1} passholders", Kit.Number(f.Expected), Kit.Number(f.PassVisits)), f.Total / market.MatureDemand);

            // Who came: the day that runs, or the last one.
            var last = b.LastDay;
            bool any = !planning || last != null;
            _facts.Show(any);
            _nobody.Show(!any);
            _when.text = !any ? T("WHO CAME") : planning ? T("WHO CAME ON {0}", Ui.DateName(last.Day).ToUpperInvariant()) : T("WHO CAME TODAY, SO FAR");
            if (!any) return;
            var v = planning ? last.Visitors : Ui.Traffic.Visitors();
            int waiting = planning ? 0 : Ui.Traffic.Account().Expected;
            int here = planning ? v.Admitted : Ui.Traffic.TicketWindows.Records.Count; // a ticket sold or a pass scanned
            int came = v.Visitors - waiting;
            _in.text = T("{0} got in", Kit.Count(here, "guest"));
            _came.text = waiting > 0 ? T("of {0} who came, {1} still on their way", Kit.Number(came), Kit.Number(waiting)) : T("of {0} who came", Kit.Number(came));
            _bar.Set(here, v.LostTotal);
            _split.text = v.LostTotal == 0 ? "" : T("{0} did not get in ({1})", Kit.Count(v.LostTotal, "guest"), Kit.Percent(v.LostTotal / (double)Math.Max(1, came)));
            int n = 0;
            foreach (var pair in v.Lost)
                if (n < _rows.Count) _rows[n++].Set(pair.Key, pair.Value, v.LostTotal);
            for (int i = n; i < _rows.Count; i++) _rows[i].Show(false);
            _noneLost.Show(n == 0);
            var winter = b.SummaryOf(b.SeasonEnded?.Season ?? b.Season);
            _winter.text = winter == null || winter.Lost == 0 ? "" : T("This winter {0} guests got in and {1} did not.", Kit.Number(winter.Guests), Kit.Number(winter.Lost));
        }

        /// <summary>"Saturday, ×1.80": what the date does to the day.</summary>
        internal static string DayLine(CalendarDay day) => T("{0}, ×{1:0.00}", T(day.Name), day.Factor);

        internal static string Signed(double n) => Math.Abs(n) < 0.5 ? "±0" : (n > 0.0 ? "+" : "−") + Kit.Number(Math.Abs(n));

        internal static Color? Tint(double n) => n <= -0.5 ? Palette.Bad : n >= 0.5 ? Palette.Good : (Color?)null;

        /// <summary>Why some did not get in, how many, and what would help; a click opens it.</summary>
        sealed class ReasonRow : VisualElement
        {
            readonly Icon _icon = new Icon("info", 26f, Palette.SoftInk);
            readonly Label _name = Kit.Text("", "bold"), _advice = Kit.Text("", "soft small wrap"), _count = Kit.Text("", "bold");
            readonly Meter _meter = new Meter(6f);
            LostReason _reason;

            public ReasonRow(UiContext ui)
            {
                Add(new ListRow(() =>
                {
                    if (_reason.Target == MainPanel.Money) ui.OpenAt(MainPanel.Money, MoneyWindow.Prices);
                    else if (_reason.Target != MainPanel.None) ui.Open(_reason.Target);
                }, _icon, Kit.Column(Kit.Row(_name, Kit.Spring(), _count), _meter.Margin(top: 3f, bottom: 3f), _advice).Grow().Margin(left: 12f)));
            }

            public void Set(string reason, int count, int all)
            {
                _reason = LostReason.Of(reason);
                _icon.Show(_reason.Icon);
                _name.text = _reason.Name;
                _advice.text = _reason.Advice;
                _count.text = Kit.Number(count);
                _meter.Set(count / (double)Math.Max(1, all), Palette.Red.Main);
                this.Show(true);
            }
        }
    }

    /// <summary>A reason why somebody did not get in, in the player's words, with what would help and where that is.</summary>
    public readonly struct LostReason
    {
        LostReason(string icon, string name, string advice, MainPanel target)
        {
            Icon = icon;
            Name = name;
            Advice = advice;
            Target = target;
        }

        public string Icon { get; }
        public string Name { get; }
        public string Advice { get; }

        /// <summary>The panel in which something can be done about it.</summary>
        public MainPanel Target { get; }

        /// <summary>Reads a cause of <see cref="VisitorStats.Lost"/>.</summary>
        public static LostReason Of(string cause) => cause switch
        {
            "every parking lot was full" => new LostReason("parking", T("No parking space left"), T("Another lot or a larger one."), MainPanel.Buildings),
            "no parking lot" => new LostReason("parking", T("Nowhere to park"), T("Build a parking lot."), MainPanel.Buildings),
            "no rental sets left" => new LostReason("rental", T("No rental gear left"), T("A rental shop or a larger lodge has more sets."), MainPanel.Buildings),
            "no rental desk" => new LostReason("rental", T("Nowhere to rent gear"), T("Build a rental shop."), MainPanel.Buildings),
            "gave up waiting for rental gear" => new LostReason("wait", T("Gave up in the rental line"), T("More rental counters: a rental shop or a larger one."), MainPanel.Buildings),
            "gave up waiting for a ticket" => new LostReason("ticket", T("Gave up in the ticket line"), T("A ticket office has faster machines."), MainPanel.Buildings),
            "no ticket window" => new LostReason("ticket", T("Nowhere to buy a ticket"), T("Build a lodge or a ticket office."), MainPanel.Buildings),
            "nothing to ski" => new LostReason("trail", T("Nothing they could ski"), T("Easier runs, and lifts that are open."), MainPanel.Trails),
            "every lift was on wind hold" => new LostReason("wind", T("Every lift was on wind hold"), T("Lifts that stand more wind keep running."), MainPanel.Lifts),
            "every trail was closed" => new LostReason("snow", T("Every trail was closed"), T("Make snow, or wait until some falls."), MainPanel.Snow),
            "came after the last admission" => new LostReason("clock", T("Came too late"), T("Nobody new is let in during the last hour."), MainPanel.None),
            "the day was over" => new LostReason("clock", T("Still in line at closing"), T("Shorter lines for tickets and gear."), MainPanel.Buildings),
            _ when cause.StartsWith("cannot afford", StringComparison.Ordinal) => new LostReason("money", T("Too dear for them"), T("Lower the ticket or the rental price."), MainPanel.Money),
            _ => new LostReason("info", Words.Sentence(Retell(cause)), "", MainPanel.None),
        };
    }
}
