using System;
using System.Collections.Generic;
using System.Text;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Snow;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Everything about money: how the days went, the prices, the accounts down to every single posting, and the bank.</summary>
    public sealed class MoneyWindow : Window
    {
        public const int Overview = 0, Prices = 1, Accounts = 2, Bank = 3;

        readonly AccountsPage _accounts;

        public MoneyWindow(UiContext ui, Action close) : this(ui, close, new AccountsPage(ui))
        {
        }

        MoneyWindow(UiContext ui, Action close, AccountsPage accounts) : base("money", T("Money"), Palette.Gold, 1080f, 700f, close,
            (T("Overview"), new OverviewPage(ui, accounts)), (T("Prices"), new PricesPage(ui)), (T("Accounts"), accounts), (T("Bank"), new BankPage(ui)))
        {
            _accounts = accounts;
            accounts.Turn = () => Turn(Accounts);
        }

        /// <summary>Opens the accounts of one day.</summary>
        public void ShowDay(int day)
        {
            _accounts.Choose(day);
            Turn(Accounts);
        }

        /// <summary>Opens the accounts of the winter so far (or just over).</summary>
        public void ShowSeason()
        {
            _accounts.ChooseSeason();
            Turn(Accounts);
        }
    }

    /// <summary>The figures that matter most and how the days went, as a chart or a table; a day opens its accounts.</summary>
    public sealed class OverviewPage : Page
    {
        readonly struct Measure
        {
            public Measure(string name, string about, bool columns, Func<BusinessDay, double> of, Func<double, string> say)
            {
                Name = name;
                About = about;
                Columns = columns;
                Of = of;
                Say = say;
            }

            public readonly string Name, About;
            public readonly bool Columns;
            public readonly Func<BusinessDay, double> Of;
            public readonly Func<double, string> Say;
        }

        static string Dollars(double dollars) => Kit.Brief((long)Math.Round(dollars * 100.0));

        static Measure[] Measures => new[]
        {
            new Measure(T("Profit"), T("What each day earned, less what running the resort cost"), true, d => d.Report.OperatingProfitCents / 100.0, Dollars),
            new Measure(T("Income"), T("What each day earned from tickets, passes, meals, gear and parking"), true, d => d.Report.RevenueCents / 100.0, Dollars),
            new Measure(T("Cash"), T("Cash at the end of each day"), false, d => d.Report.ClosingCashCents / 100.0, Dollars),
            new Measure(T("Guests"), T("Guests who came in each day"), true, d => d.Visitors.Admitted, Kit.Number),
            new Measure(T("Mood"), T("How happy the guests went home, of 100"), false, d => d.Visitors.AverageSatisfaction, Kit.Number),
        };

        readonly AccountsPage _accounts;
        readonly Tile _cash, _today, _worth, _debt;
        readonly Pills _measure, _form;
        readonly Label _about;
        readonly DayChart _chart;
        readonly VisualElement _chartCard, _table;
        readonly ScrollView _rows = List();
        readonly EmptyNote _empty;
        readonly List<(int, double)> _points = new List<(int, double)>();
        int _shown = -1;

        public OverviewPage(UiContext ui, AccountsPage accounts) : base(ui)
        {
            _accounts = accounts;
            _cash = new Tile("wallet", Palette.Gold, T("Cash"));
            _today = new Tile("trend-up", Palette.Green, T("Today so far"));
            _worth = new Tile("building", Palette.Coral, T("What you built is worth"));
            _debt = new Tile("bank", Palette.Blue, T("Owed to the bank"));
            ui.Tips.On(_worth, T("Worth"), T("What it cost to build, less the wear of every day since. The bank lends more on it."));
            _measure = new Pills(i => Draw(), Names()).Set(0);
            _form = new Pills(i => Draw(), T("Chart"), T("Table")).Set(0);
            _about = Kit.Text("", "soft");
            _chart = new DayChart(Tell, (day, roomy) => roomy ? ui.Business.Calendar.Describe(day) : Dates.Day(ui.Business.Calendar.DateOf(day)), Go).Grow();
            _chartCard = new Plate(PlateLook.Card, 16f).Class("chartcard").With(_about, _chart).Grow();
            var head = Kit.Row().Class("table__head").Margin(left: 14f, bottom: 2f);
            for (int i = 0; i < Heads.Length; i++) head.Add(Kit.Text(Heads[i], i == 0 ? "soft small" : "soft small right").Wide(HeadWidths[i]));
            _table = new Plate(PlateLook.Card, 16f).Class("table").With(head, _rows).Grow();
            _empty = new EmptyNote("chart", Palette.Gold, T("The first day has not ended yet"), T("Every evening the day's figures are added here."));
            this.With(Kit.Row(_cash.Grow(), Kit.Gap(12f), _today.Grow(), Kit.Gap(12f), _worth.Grow(), Kit.Gap(12f), _debt.Grow()).Margin(bottom: 16f),
                Kit.Row(_measure, Kit.Spring(), _form).Margin(bottom: 10f), _chartCard, _table, _empty);
        }

        static string[] Heads => new[] { T("Day"), T("Guests"), T("Mood"), T("Income"), T("Costs"), T("Profit"), T("Invested"), T("Cash"), "" };
        static readonly float[] HeadWidths = { 140f, 78f, 70f, 118f, 118f, 118f, 118f, 138f, 60f };

        static string[] Names()
        {
            var names = new string[Measures.Length];
            for (int i = 0; i < names.Length; i++) names[i] = Measures[i].Name;
            return names;
        }

        void Go(int day)
        {
            _accounts.Choose(day);
            _accounts.Turn();
        }

        BusinessDay Find(int day)
        {
            foreach (var d in Ui.Business.Days) if (d.Day == day) return d;
            return null;
        }

        (string, string) Tell(int day)
        {
            var d = Find(day);
            if (d == null) return (Ui.DateName(day), "");
            string guests = Kit.Number(d.Visitors.Admitted);
            if (!double.IsNaN(d.Visitors.AverageSatisfaction)) guests = T("{0}, mood {1}", guests, Kit.Number(d.Visitors.AverageSatisfaction));
            return (Ui.DateName(day), T("Profit  {0}\nIncome  {1}\nCosts  {2}\nCash  {3}\nGuests  {4}\nClick for the accounts", Kit.Change(d.Report.OperatingProfitCents), Kit.Dollars(d.Report.RevenueCents), Kit.Dollars(d.Report.ExpenseCents), Kit.Dollars(d.Report.ClosingCashCents), guests));
        }

        public override void Refresh()
        {
            var funds = Ui.Funds;
            var today = Ui.Business.Report(ReportPeriod.Today);
            var last = Ui.Business.LastDay;
            _cash.Set(Kit.Dollars(funds.BalanceCents), funds.Unlimited ? T("sandbox: no limit") : null, funds.BalanceCents < 0 && !funds.Unlimited ? Palette.Bad : (Color?)null);
            bool planning = Ui.Planning && last != null;
            long result = planning ? last.Report.OperatingProfitCents : today?.OperatingProfitCents ?? 0;
            _today.Named(planning ? T("Profit of {0}", Ui.DateName(last.Day)) : T("Profit today, so far")).Badged(result < 0 ? "trend-down" : "trend-up", result < 0 ? Palette.Red : Palette.Green);
            _today.Set(Kit.Change(result), null, result < 0 ? Palette.Bad : result > 0 ? Palette.Good : (Color?)null);
            _worth.Set(Kit.Dollars(funds.Ledger.AssetsCents));
            _debt.Set(Kit.Dollars(funds.Ledger.DebtCents), funds.Ledger.DebtCents > 0 ? T("{0} interest a day", Money.Format(Ui.Business.Bank.InterestCents)) : null);
            Draw();
        }

        void Draw()
        {
            var days = Ui.Business.Days;
            bool any = days.Count > 0, table = _form.Current == 1;
            _empty.Show(!any);
            _chartCard.Show(any && !table);
            _table.Show(any && table);
            _measure.Show(any && !table);
            _form.Show(any);
            if (!any) return;
            if (table)
            {
                Table(days);
                return;
            }

            var m = Measures[Math.Max(0, _measure.Current)];
            _about.text = days.Count > DayChart.MostDays ? T("{0}, the last {1} days.", m.About, DayChart.MostDays) : T("{0}.", m.About);
            _points.Clear();
            foreach (var day in days) _points.Add((day.Day, m.Of(day)));
            bool profit = _measure.Current == 0;
            _chart.Set(_points, m.Columns, m.Say, profit ? Palette.Green.Dark : Palette.Blue.Dark, Palette.Red.Main);
        }

        void Table(IReadOnlyList<BusinessDay> days)
        {
            if (_shown == days.Count) return;
            _shown = days.Count;
            _rows.Clear();
            for (int i = days.Count - 1; i >= 0; i--)
            {
                var d = days[i];
                var r = d.Report;
                string[] cells = { Ui.DateName(d.Day), Kit.Number(d.Visitors.Admitted), double.IsNaN(d.Visitors.AverageSatisfaction) ? "–" : Kit.Number(d.Visitors.AverageSatisfaction), Kit.Dollars(r.RevenueCents), Kit.Dollars(r.ExpenseCents), Kit.Change(r.OperatingProfitCents), r.CapitalCents == 0 ? "–" : Kit.Dollars(r.CapitalCents), Kit.Dollars(r.ClosingCashCents) };
                var row = new ListRow(() => Go(d.Day)).Class("listrow--plain");
                for (int c = 0; c < cells.Length; c++)
                {
                    var cell = Kit.Text(cells[c], c == 0 ? "bold" : c == 5 ? "bold right" : "right").Wide(HeadWidths[c]);
                    if (c == 5) cell.style.color = r.OperatingProfitCents < 0 ? Palette.Bad : Palette.Good;
                    row.hierarchy.Add(cell);
                }

                row.hierarchy.Add(Kit.Spring());
                row.hierarchy.Add(new Icon("right", 22f, Palette.FaintInk).Margin(right: 6f));
                _rows.Add(row);
            }
        }
    }

    /// <summary>The five prices with their steppers, and the guests and money they are expected to bring.</summary>
    public sealed class PricesPage : Page
    {
        readonly List<PriceCard> _cards = new List<PriceCard>();
        readonly Label _when, _guests, _holders, _income;
        readonly Line _draw, _priced, _put, _date, _weather;
        readonly Label _offer, _pay;
        readonly Tile _sales, _owed;
        readonly Notes _notes = new Notes();

        public PricesPage(UiContext ui) : base(ui)
        {
            var b = ui.Business;
            _when = Kit.Text("", "soft wrap").Margin(bottom: 12f);
            var left = Kit.Column(_when).Wide(566f);
            void Card(string icon, string name, string about, long step, Func<PriceList, long> of, Func<long, long> set)
            {
                var card = new PriceCard(ui, icon, name, about, step, of, set, Refresh);
                _cards.Add(card);
                left.Add(card);
            }

            Card("ticket", T("Day ticket"), T("One guest, one day on every lift."), 5, p => p.TicketDollars, d => b.SetTicketPrice(d));
            Card("pass", T("Season pass"), T("Paid once, then free admission until the season ends."), 25, p => p.PassDollars, d => b.SetPassPrice(d));
            Card("meal", T("Meal"), T("The same at every restaurant."), 1, p => p.MealDollars, d => b.SetMealPrice(d));
            Card("rental", T("Rental gear"), T("Skis or a board with boots, for a day."), 5, p => p.RentalDollars, d => b.SetRentalPrice(d));
            Card("parking", T("Parking"), T("For every car. Nobody likes to pay for it."), 1, p => p.ParkingDollars, d => b.SetParkingFee(d));

            _guests = Kit.Text("", "forecast__guests");
            _holders = Kit.Text("", "soft wrap");
            _offer = Kit.Text("", "wrap soft small").Margin(top: 2f);
            _draw = new Line(T("On an ordinary day"));
            _priced = new Line(T("Prices"));
            _put = new Line(T("Reputation"));
            _date = new Line("");
            _weather = new Line("");
            _income = Kit.Text("", "bold");
            _pay = Kit.Text("", "wrap soft small").Margin(top: 6f);
            var forecast = new Plate(PlateLook.Card, 18f).Class("forecast").With(
                Kit.Row(new Badge("guests", Palette.Green, 58f, 18f), Kit.Column(_guests, _holders).Grow().Margin(left: 15f)),
                Kit.Box("table__divider").Margin(top: 14f, bottom: 10f), _draw, _offer, _priced.Margin(top: 8f), _put, _date, _weather,
                Kit.Row(Kit.Text(T("Tickets will bring"), "bold"), Kit.Spring(), _income).Class("line--total line"), _pay);
            _sales = new Tile("pass", Palette.Blue, T("Season passes"));
            _owed = new Tile("clock", Palette.Slate, T("Still to be earned"));
            ui.Tips.On(_owed, T("Passes still to be earned"), T("Paid already, and earned a part each day until the season ends."));
            ui.Tips.On(_draw, T("What draws guests"), T("Lifts they can use, what those carry, the runs and how many difficulties there are. More under Winter, Market."));
            ui.Tips.On(_priced, T("Prices"), T("The dearer it is against what guests are used to, the fewer come. Cheaper brings more."));
            ui.Tips.On(_put, T("Reputation"), T("What people say about the resort after every day."));
            ui.Tips.On(_date, T("The day"), T("Weekends and holidays are busy, the middle of the week is quiet. The calendar under Winter shows every day."));
            var right = Kit.Column(Heading(T("WHAT TO EXPECT")), forecast, Kit.Row(_sales.Grow(), Kit.Gap(12f), _owed.Grow()).Margin(top: 14f), _notes.Margin(top: 14f)).Grow().Margin(left: 26f);
            var row = Kit.Row(left, right).Grow();
            row.style.alignItems = Align.FlexStart;
            Add(row);
        }

        public override void Refresh()
        {
            var b = Ui.Business;
            bool planning = Ui.Planning;
            _when.text = planning ? T("These prices are posted when you open on {0}. The mark on each bar is what guests are used to.", Ui.DateName(b.Day)) : T("Today's prices stay as they are. What you set here counts from tomorrow. The mark on each bar is what guests are used to.");
            foreach (var card in _cards) card.Refresh();
            var f = b.Forecast();
            var p = b.PassForecast();
            _guests.text = T("About {0}", Kit.Count((long)Math.Round(f.Total), "guest"));
            _holders.text = f.Offer.Skiable ? planning ? T("on {0}, with what is open now", Ui.DateName(b.Day)) : T("tomorrow, with what is open now") : T("Nobody comes before there is something to ski.");
            _draw.Set(Kit.Number(f.Baseline));
            _offer.text = T("{0} of them with a pass. {1}, {2} of {3}", Kit.Number(f.PassBaseline), Kit.Count(f.Offer.Lifts, "lift"), Kit.Count(f.Offer.Runs, "run"), Kit.Count(f.Offer.Difficulties, "difficulty", "difficulties"));
            _priced.Set(MarketPage.Signed(f.ByPrices), MarketPage.Tint(f.ByPrices));
            _put.Set(MarketPage.Signed(f.ByReputation), MarketPage.Tint(f.ByReputation));
            _date.Set(MarketPage.DayLine(b.BusyDay(b.PlannedDay)), MarketPage.Signed(f.ByCalendar), MarketPage.Tint(f.ByCalendar));
            _weather.Set(WindWords.DayLine(b, b.PlannedDay), MarketPage.Signed(f.ByWeather), MarketPage.Tint(f.ByWeather));
            _income.text = T("about {0}", Kit.Dollars((long)Math.Round(f.Expected) * Money.Cents(b.Prices.TicketDollars)));
            _pay.text = T("from day tickets if everybody gets in; passholders have paid already.");
            _sales.Set(Kit.Number(p.Holders), T("about {0} more a day", Kit.Number(p.Sales)));
            long owed = Ui.Funds.Ledger.DeferredPassCents;
            _owed.Set(Kit.Dollars(owed), T("day {0} of {1}", p.DayOfSeason, p.SeasonDays));
            _notes.Begin();
            if (b.Prices.MealDollars <= b.Economy.IngredientDollars) _notes.Say(NoteKind.Warning, T("A meal costs {0} to make: at this price you give it away.", Funds.Format(b.Economy.IngredientDollars)));
            if (!double.IsInfinity(p.DaysToPayBack) && b.Prices.PassDollars > 0) _notes.Say(NoteKind.Info, T("A season pass pays off for a guest after {0} days of skiing.", Kit.Of("{0:0.#}", p.DaysToPayBack)));
            var last = b.LastDay?.Visitors;
            if (last != null && last.MealsTooDear > 0) _notes.Say(NoteKind.Warning, T("{0} found the meals too dear on the last day.", Kit.Count(last.MealsTooDear, "guest")));
            _notes.End();
        }

        /// <summary>One price: what it is, how it compares with what guests are used to, and − and + to change it.</summary>
        sealed class PriceCard : Plate
        {
            readonly UiContext _ui;
            readonly Func<PriceList, long> _of;
            readonly Stepper _stepper;
            readonly PriceScale _scale = new PriceScale();
            readonly Label _judged;

            public PriceCard(UiContext ui, string icon, string name, string about, long step, Func<PriceList, long> of, Func<long, long> set, Action changed) : base(PlateLook.Card, 16f)
            {
                _ui = ui;
                _of = of;
                this.Class("row price").pickingMode = PickingMode.Ignore;
                _stepper = new Stepper(d =>
                {
                    set(_of(ui.Business.Prices) + d * step);
                    changed();
                }, 86f, 42f);
                _judged = Kit.Text("", "soft small");
                this.With(ui.Tips.On(new Badge(icon, Palette.Gold, 50f, 15f), name, about), Kit.Column(Kit.Row(Kit.Text(name, "bold list__name"), Kit.Spring(), _judged), _scale.Margin(top: 8f)).Grow().Margin(left: 15f, right: 22f), _stepper);
            }

            public void Refresh()
            {
                var b = _ui.Business;
                long price = _of(b.Prices), usual = _of(b.Economy.ReferencePrices), most = _of(b.Economy.HighestPrices);
                _stepper.Set(price == 0 ? T("Free") : Funds.Format(price));
                _stepper.Less.Blocked = price <= 0 ? T("Free is as cheap as it gets.") : null;
                _stepper.More.Blocked = price >= most ? T("No guest would ever pay more.") : null;
                double high = usual > 0 ? usual * 2.4 : most * 0.6;
                _scale.Set(price / high, usual > 0 ? usual / high : 0.0);
                double ratio = usual > 0 ? price / (double)usual : price == 0 ? 1.0 : 1.0 + price / 10.0;
                string judged = price == 0 ? usual == 0 ? T("free, as usual") : T("free!") : ratio < 0.75 ? T("a bargain") : ratio < 0.95 ? T("cheap") : ratio <= 1.06 ? T("the usual price") : ratio <= 1.35 ? T("dear") : ratio <= 1.8 ? T("very dear") : T("outrageous");
                var posted = b.Posted;
                if (!_ui.Planning && posted != null && _of(posted) != price) judged = T("{0} · today {1}", judged, _of(posted) == 0 ? T("free") : Funds.Format(_of(posted)));
                _judged.text = judged;
            }
        }

        /// <summary>A bar from cheap to dear with the price on it and a mark at what guests are used to.</summary>
        sealed class PriceScale : VisualElement
        {
            double _at = -1.0, _usual;

            public PriceScale()
            {
                pickingMode = PickingMode.Ignore;
                this.Tall(18f);
                generateVisualContent += Draw;
            }

            public void Set(double at, double usual)
            {
                at = Math.Clamp(at, 0.0, 1.0);
                if (Math.Abs(at - _at) < 1e-4 && Math.Abs(usual - _usual) < 1e-4) return;
                _at = at;
                _usual = usual;
                MarkDirtyRepaint();
            }

            void Draw(MeshGenerationContext c)
            {
                float w = layout.width, h = layout.height;
                if (w < 30f) return;
                var p = c.painter2D;
                var bar = new Rect(8f, h * 0.5f - 4f, w - 16f, 8f);
                Paint.Fill(p, new Rect(0f, bar.y, w, 8f), 4f, Palette.Hex(0xCBDBEB));
                float x = bar.x + bar.width * (float)_at, usual = bar.x + bar.width * (float)_usual;
                var color = _at > _usual * 1.35 + 0.02 ? Palette.Red.Main : _at > _usual * 1.06 + 0.005 ? Palette.Amber.Main : Palette.Green.Main;
                if (x > 4f) Paint.Fill(p, new Rect(0f, bar.y, x, 8f), 4f, color);
                Paint.Line(p, new Vector2(usual, 0f), new Vector2(usual, h), 3f, Palette.Ink, LineCap.Round);
                Paint.Disc(p, new Vector2(x, h * 0.5f + 1f), 9f, new Color(0.05f, 0.15f, 0.3f, 0.25f));
                Paint.Disc(p, new Vector2(x, h * 0.5f), 8.5f, Color.white);
                Paint.Disc(p, new Vector2(x, h * 0.5f), 5.5f, color);
            }
        }
    }

    /// <summary>
    /// The accounts of a day or a longer stretch: what came in and what it cost, what each part of the resort made of it, and every
    /// posting behind a figure (Step 11.3: from the day's total down to the single event).
    /// </summary>
    public sealed class AccountsPage : Page
    {
        static string[] Names => new[] { T("Today"), T("Last day"), T("7 days"), T("Month"), T("Season"), T("All") };

        readonly Pills _period;
        readonly Label _title, _profit, _verdict;
        readonly VisualElement _statement = Kit.Column(), _parts = Kit.Column(), _side, _postings;
        readonly ScrollView _left = List(), _right = List();
        readonly Label _postingsTitle, _postingsSum;
        readonly ListView _entries;
        readonly List<LedgerEntry> _found = new List<LedgerEntry>();
        readonly EmptyNote _empty;
        readonly VisualElement _page;

        /// <summary>Writes the figures of a report into the rows that stand there.</summary>
        readonly List<Action<FinancialReport>> _figures = new List<Action<FinancialReport>>();

        string _rows;
        int _day, _entriesRead = -1, _daysRead = -1;
        LedgerCategory? _category;
        LedgerSource? _source;

        public AccountsPage(UiContext ui) : base(ui)
        {
            _period = new Pills(i =>
            {
                _day = 0;
                Close();
                Read(true);
            }, Names).Set(0);
            _title = Kit.Text("", "bold");
            _profit = Kit.Text("", "accounts__profit");
            _verdict = Kit.Text("", "soft wrap");
            _left.Add(_statement.Margin(right: 20f));
            _right.Add(_parts.Margin(right: 16f));
            _side = Kit.Column(_right.Grow()).Grow();
            _postingsTitle = Kit.Text("", "bold list__name");
            _postingsSum = Kit.Text("", "bold list__name");
            _entries = new ListView(_found, 46f, () => new EntryRow(ui), (e, i) => ((EntryRow)e).Set(_found[i]))
            {
                selectionType = SelectionType.None, virtualizationMethod = CollectionVirtualizationMethod.FixedHeight, showBorder = false, focusable = false,
            }.Class("list");
            _postings = Kit.Column(Kit.Row(new PuffButton(Palette.Snow, Close, 12f, 4f).Size(42f, 42f).Margin(right: 12f).Holding(new Icon("left", 24f, Palette.Ink)), _postingsTitle, Kit.Spring(), _postingsSum.Margin(right: 14f)).Margin(bottom: 8f), _entries.Grow()).Grow();
            var statement = Kit.Column(_left.Grow()).Wide(500f);
            _page = Kit.Row(statement, new Plate(PlateLook.Card, 18f).Class("accounts__side").With(_side, _postings).Grow().Margin(left: 24f)).Grow();
            _page.style.alignItems = Align.Stretch;
            _empty = new EmptyNote("book", Palette.Gold, T("No day is finished yet"), T("Today's figures are under “Today”."));
            this.With(Kit.Row(_period, Kit.Spring(), Kit.Column(_title, _verdict).Class("right"), _profit.Margin(left: 16f)).Margin(bottom: 12f), _page, _empty);
            _postings.Show(false);
        }

        /// <summary>Brings this page to the front of its window.</summary>
        public Action Turn;

        /// <summary>Shows one finished day.</summary>
        public void Choose(int day)
        {
            bool last = Ui.Business.LastDay != null && Ui.Business.LastDay.Day == day;
            _day = last ? 0 : day; // "Last day" is another one tomorrow
            _period.Set(last ? 1 : -1);
            Close();
            Read(true);
        }

        /// <summary>Shows the winter of the last finished day.</summary>
        public void ChooseSeason()
        {
            _day = 0;
            _period.Set((int)ReportPeriod.Season);
            Close();
            Read(true);
        }

        public override void Opened() => Read(true);

        public override void Refresh() => Read(false);

        FinancialReport Report() => _day > 0 ? FinancialReport.Of(Ui.Funds.Ledger, _day, _day) : Ui.Business.Report((ReportPeriod)Math.Max(0, _period.Current));

        void Read(bool anew)
        {
            int entries = Ui.Funds.Ledger.Entries.Count, days = Ui.Business.Days.Count;
            if (!anew && entries == _entriesRead && days == _daysRead) return;
            _entriesRead = entries;
            _daysRead = days;
            var report = Report();
            _page.Show(report != null);
            _empty.Show(report == null);
            _profit.Show(report != null);
            _title.Show(report != null);
            _verdict.Show(report != null);
            if (report == null) return;
            long profit = report.OperatingProfitCents;
            _title.text = report.FromDay != report.ToDay ? Ui.DateRange(report.FromDay, report.ToDay) : report.FromDay == Ui.Business.Day ? T("{0}, so far", Ui.DateName(report.FromDay)) : Ui.DateName(report.FromDay);
            _verdict.text = profit < 0 ? T("Loss") : T("Profit");
            _profit.text = Kit.Dollars(Math.Abs(profit));
            _profit.style.color = profit < 0 ? Palette.Bad : Palette.Good;
            // A running day books several times a second. A row replaced under the pointer can be neither clicked nor asked about, so
            // rows are only made anew when there are others.
            string rows = Rows(report);
            if (anew || rows != _rows)
            {
                _rows = rows;
                _figures.Clear();
                Vector2 left = _left.scrollOffset, right = _right.scrollOffset;
                Statement(report);
                Parts(report);
                _left.scrollOffset = left;
                _right.scrollOffset = right;
            }

            foreach (var write in _figures) write(report);
            if (_category.HasValue || _source.HasValue) Postings(report);
        }

        /// <summary>Which rows a report needs.</summary>
        static string Rows(FinancialReport r)
        {
            var s = new StringBuilder();
            for (int i = 0; i < LedgerCategories.Count; i++) if (r.Of((LedgerCategory)i) != 0) s.Append(i).Append(' ');
            foreach (var part in r.Segments) if (Did(part)) s.Append('|').Append(part.Name);
            foreach (var row in r.CashRows()) s.Append('|').Append(row.Label);
            return s.ToString();
        }

        static bool Did(SegmentResult part) => part.RevenueCents != 0 || part.ExpenseCents != 0;

        void Statement(FinancialReport r)
        {
            _statement.Clear();
            void Block(LedgerSection section, string title, Func<FinancialReport, long> total, Color color)
            {
                var sum = Kit.Text("", "bold list__name").Margin(right: 33f);
                _figures.Add(now => sum.text = Kit.Dollars(total(now)));
                _statement.Add(Kit.Row(Kit.Text(title, "bold list__name"), Kit.Spring(), sum).Margin(top: _statement.childCount > 0 ? 14f : 0f, bottom: 4f));
                var rows = new List<(LedgerCategory Category, long Cents)>();
                for (int i = 0; i < LedgerCategories.Count; i++)
                {
                    var c = (LedgerCategory)i;
                    if (LedgerCategories.Section(c) == section && r.Of(c) != 0) rows.Add((c, r.Of(c)));
                }

                rows.Sort((a, b) => b.Cents != a.Cents ? b.Cents.CompareTo(a.Cents) : a.Category.CompareTo(b.Category));
                foreach (var (category, _) in rows)
                {
                    var amount = Kit.Text("", "bold");
                    var share = new Meter(6f).Margin(top: 4f);
                    var line = new ListRow(() => Show(category), new Icon(IconOf(category), 24f, Palette.SoftInk).Margin(right: 12f), Kit.Column(Kit.Row(Kit.Text(NameOf(category)), Kit.Spring(), amount), share).Grow(), new Icon("right", 18f, Palette.FaintInk).Margin(left: 9f)).Class("listrow--account");
                    line.EnableInClassList("listrow--on", _category == category);
                    _statement.Add(line);
                    _figures.Add(now =>
                    {
                        amount.text = Kit.Dollars(now.Of(category));
                        share.Set(now.Of(category) / (double)Math.Max(1L, total(now)), color);
                    });
                }

                if (rows.Count == 0) _statement.Add(Kit.Text(T("Nothing yet."), "soft"));
            }

            Line Result(string name, Func<FinancialReport, long> of)
            {
                var line = new Line("", "", "line--total").Margin(right: 33f);
                _statement.Add(line);
                _figures.Add(now => line.Set(name ?? (of(now) < 0 ? T("Loss") : T("Profit")), Kit.Dollars(of(now)), of(now) < 0 ? Palette.Bad : Palette.Good));
                return line;
            }

            Block(LedgerSection.Revenue, T("What came in"), now => now.RevenueCents, Palette.Blue.Dark);
            Block(LedgerSection.OperatingExpense, T("What it cost"), now => now.ExpenseCents, Palette.Amber.Dark);
            Result(null, now => now.OperatingProfitCents).Margin(top: 12f, right: 33f);
            if (r.InterestCents == 0) return;
            var interest = new Line(T("Loan interest")).Margin(right: 33f);
            _statement.Add(interest);
            _figures.Add(now => interest.Set(Kit.Dollars(-now.InterestCents)));
            Result(T("Left after interest"), now => now.NetResultCents);
        }

        void Parts(FinancialReport r)
        {
            _parts.Clear();
            _parts.Add(Heading(T("WHAT EACH PART MADE OF IT")));
            long most = 1;
            var made = new List<SegmentResult>();
            _figures.Add(now =>
            {
                made.Clear();
                most = 1;
                foreach (var part in now.Segments)
                {
                    if (Did(part)) made.Add(part);
                    most = Math.Max(most, Math.Abs(part.ResultCents));
                }
            });
            int count = 0;
            foreach (var part in r.Segments)
            {
                if (!Did(part)) continue;
                int at = count++;
                string name = part.Name == FinancialReport.SkiingName ? T("Skiing|the books") : part.Name == FinancialReport.OverheadName ? T("The resort itself") : Named(part.Name);
                bool skiing = part.Name == FinancialReport.SkiingName;
                var facility = part.Facility;
                var bar = new SwayBar(16f).Grow();
                var amount = Kit.Text("", "bold right").Wide(98f);
                var row = new ListRow(facility.HasValue ? () => Show(facility.Value) : (Action)null, Kit.Text(name, "bold").Wide(150f), bar, amount, facility.HasValue ? new Icon("right", 18f, Palette.FaintInk).Margin(left: 8f) : Kit.Gap(26f)).Class("listrow--account");
                if (!facility.HasValue) row.pickingMode = PickingMode.Position;
                Ui.Tips.On(row, () =>
                {
                    string about = T("Earned {0}, cost {1}.", Kit.Dollars(made[at].RevenueCents), Kit.Dollars(made[at].ExpenseCents));
                    if (skiing) about = T("Tickets and passes, less lifts and trails.") + "\n" + about;
                    if (made[at].TicketCents > 0) about += "\n" + T("It also sold {0} of day tickets, which count as skiing.", Kit.Dollars(made[at].TicketCents));
                    return (name, about);
                });
                _parts.Add(row);
                _figures.Add(now =>
                {
                    long result = made[at].ResultCents;
                    bar.Set(result / (double)most);
                    amount.text = Kit.Change(result);
                    amount.style.color = result < 0 ? Palette.Bad : Palette.Good;
                });
            }

            _parts.Add(Heading(T("FROM PROFIT TO CASH")).Margin(top: 18f, bottom: 4f));
            var cash = r.CashRows();
            _figures.Add(now => cash = now.CashRows());
            for (int i = 0; i < cash.Count; i++)
            {
                if (cash[i].Kind == ReportRowKind.Heading) continue;
                int at = i;
                bool total = cash[i].Kind == ReportRowKind.Total, profit = cash[i].Label == "Operating profit";
                var line = new Line(T(cash[i].Label), "", total ? "line--total" : null);
                _parts.Add(line);
                _figures.Add(now => line.Set(profit ? Kit.Dollars(cash[at].Cents) : Kit.Change(cash[at].Cents), total ? cash[at].Cents < 0 ? Palette.Bad : Palette.Good : (Color?)null));
            }

            Line before = new Line(T("Cash before")).Margin(top: 8f), after = new Line(T("Cash after"));
            _parts.With(before, after);
            _figures.Add(now =>
            {
                before.Set(Kit.Dollars(now.OpeningCashCents));
                after.Set(Kit.Dollars(now.ClosingCashCents));
            });
        }

        void Show(LedgerCategory category)
        {
            _category = _category == category ? null : category;
            _source = null;
            Read(true);
            if (!_category.HasValue) Close();
        }

        void Show(LedgerSource source)
        {
            _source = source;
            _category = null;
            Read(true);
        }

        void Close()
        {
            _category = null;
            _source = null;
            _postings.Show(false);
            _side.Show(true);
            foreach (var row in _statement.Children()) row.RemoveFromClassList("listrow--on");
        }

        /// <summary>Every posting of the chosen category or building in the period, the latest first.</summary>
        void Postings(FinancialReport r)
        {
            _found.Clear();
            long sum = 0;
            var entries = Ui.Funds.Ledger.Entries;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                if (e.Day > r.ToDay) continue;
                if (e.Day < r.FromDay) break;
                if (_category.HasValue ? e.Category != _category.Value : !e.Source.Equals(_source.Value) || LedgerCategories.ProfitSign(e.Category) == 0) continue;
                _found.Add(e);
                sum += _category.HasValue ? e.Cents : e.ProfitCents;
            }

            _postingsTitle.text = (_category.HasValue ? NameOf(_category.Value) : Named(_source.Value.Name)) + " · " + Kit.Count(_found.Count, "entry", "entries");
            _postingsSum.text = _category.HasValue ? Kit.Dollars(sum) : Kit.Change(sum);
            _entries.RefreshItems();
            _postings.Show(true);
            _side.Show(false);
        }

        public static string NameOf(LedgerCategory c) => c switch
        {
            LedgerCategory.PassRevenue => T("Season passes, today's part"),
            LedgerCategory.Food => T("Meals"),
            LedgerCategory.Rentals => T("Rental gear"),
            LedgerCategory.FacilityOperations => T("Running the buildings, wages included"),
            LedgerCategory.Overhead => T("Insurance, office, access road"),
            LedgerCategory.Depreciation => T("Wear of what you built"),
            LedgerCategory.LiftEnergy => T("Lift power"),
            LedgerCategory.LiftMaintenance => T("Lift upkeep"),
            LedgerCategory.TrailMaintenance => T("Trail upkeep"),
            _ => T(LedgerCategories.Name(c)),
        };

        static string IconOf(LedgerCategory c) => c switch
        {
            LedgerCategory.Tickets => "ticket",
            LedgerCategory.PassRevenue => "pass",
            LedgerCategory.PassSales => "pass",
            LedgerCategory.Food => "meal",
            LedgerCategory.Ingredients => "meal",
            LedgerCategory.FoodWaste => "trash",
            LedgerCategory.FoodPurchase => "meal",
            LedgerCategory.Rentals => "rental",
            LedgerCategory.RentalMaintenance => "wrench",
            LedgerCategory.Parking => "parking",
            LedgerCategory.FacilityOperations => "building",
            LedgerCategory.LiftEnergy => "power",
            LedgerCategory.LiftMaintenance => "lift",
            LedgerCategory.Grooming => "snowcat",
            LedgerCategory.Snowmaking => "snowgun",
            LedgerCategory.TrailMaintenance => "trail",
            LedgerCategory.Overhead => "resort",
            LedgerCategory.Depreciation => "history",
            _ => "money",
        };

        sealed class EntryRow : VisualElement
        {
            readonly UiContext _ui;
            readonly Label _time, _what, _who, _amount;

            public EntryRow(UiContext ui)
            {
                _ui = ui;
                pickingMode = PickingMode.Ignore;
                this.Class("row entry");
                _time = Kit.Text("", "soft small").Wide(104f);
                _what = Kit.Text("", "small entry__what");
                _who = Kit.Text("", "soft entry__who");
                _amount = Kit.Text("", "bold right").Wide(84f);
                this.With(_time, Kit.Column(_what, _who).Class("entry__words"), _amount);
            }

            public void Set(LedgerEntry e)
            {
                _time.text = T("{0}, {1}|a date, a time", _ui.DateName(e.Day), _ui.Traffic.Day.TimeOfDay(e.Seconds));
                // "Ticket: Base Lodge" over "Base Lodge" would say it twice.
                string what = e.Description, who = e.Source.Name;
                if (who.Length > 0 && what.EndsWith(": " + who, StringComparison.Ordinal)) what = what.Substring(0, what.Length - who.Length - 2);
                _what.text = Words.Sentence(Retell(what));
                _who.text = e.Source.Kind == LedgerSourceKind.Trail && who != Snowmaking.GivenUp ? who : Retell(who);
                _who.Show(e.Source.Name.Length > 0 && e.Source.Kind != LedgerSourceKind.Resort);
                long cents = e.ProfitCents != 0 ? e.ProfitCents : e.CashCents;
                _amount.text = (cents < 0 ? "−" : "+") + Money.Format(Math.Abs(cents));
                _amount.style.color = cents < 0 ? Palette.Bad : Palette.Good;
            }
        }
    }

    /// <summary>Borrowing and paying back, and what it costs.</summary>
    public sealed class BankPage : Page
    {
        const long Step = 5_000;

        readonly Label _debt, _limit, _interest, _amount;
        readonly Meter _used = new Meter(18f);
        readonly PuffButton _borrow, _repay;
        readonly Stepper _stepper;
        readonly Notes _notes = new Notes();
        readonly Line _free, _daily, _rate, _over;
        long _dollars = 10_000;

        public BankPage(UiContext ui) : base(ui)
        {
            _debt = Kit.Text("", "accounts__profit");
            _limit = Kit.Text("", "soft");
            _interest = Kit.Text("", "soft wrap");
            _amount = Kit.Text(T("How much?"), "bold");
            _stepper = new Stepper(d =>
            {
                _dollars = Math.Clamp(_dollars + d * Step, Step, 500_000);
                Refresh();
            }, 130f, 46f);
            _borrow = Kit.Push(Palette.Green, "bank", "", () =>
            {
                long drawn = Ui.Business.Bank.Borrow(_dollars);
                this.Sound(Cue.Money);
                Ui.Say(T("{0} borrowed.", Funds.Format(drawn)), ToastKind.Good);
                Refresh();
            }, 54f);
            _repay = Kit.Push(Palette.Blue, "check", "", () =>
            {
                long repaid = Ui.Business.Bank.Repay(_dollars);
                this.Sound(Cue.Money);
                Ui.Say(T("{0} paid back.", Funds.Format(repaid)), ToastKind.Good);
                Refresh();
            }, 54f);
            var left = new Plate(PlateLook.Card, 18f).Class("bank__card").With(
                Kit.Row(new Badge("bank", Palette.Gold, 66f, 20f), Kit.Column(Kit.Text(T("You owe the bank"), "soft"), _debt).Margin(left: 18f)),
                _used.Margin(top: 22f), Kit.Row(_limit).Margin(top: 7f),
                Kit.Box("table__divider").Margin(top: 20f, bottom: 18f),
                Kit.Row(_amount, Kit.Spring(), _stepper),
                Kit.Row(_borrow.Grow(), Kit.Gap(14f), _repay.Grow()).Margin(top: 20f), _notes.Margin(top: 18f)).Wide(560f);
            _free = new Line(T("You can still borrow"));
            _daily = new Line(T("Interest a day"));
            _rate = new Line(T("Rate a day"));
            _over = new Line(T("Rate for cash below zero"));
            var right = Kit.Column(Heading(T("HOW IT WORKS")),
                Kit.Text(T("A loan is not income: it buys you time. You pay it back when you like, and until then its interest comes off the result every evening."), "wrap"),
                Kit.Box("table__divider").Margin(top: 16f, bottom: 12f), _free, _daily, _rate, _over,
                Kit.Box("table__divider").Margin(top: 12f, bottom: 16f), _interest).Grow().Margin(left: 30f);
            var row = Kit.Row(left, right);
            row.style.alignItems = Align.FlexStart;
            Add(row);
        }

        public override void Refresh()
        {
            var b = Ui.Business;
            var bank = b.Bank;
            var s = b.Economy.Financing;
            long debt = bank.DebtDollars, limit = bank.LimitDollars, free = bank.AvailableDollars;
            _debt.text = Funds.Format(debt);
            _debt.style.color = debt > 0 ? Palette.Ink : Palette.Good;
            double used = debt / (double)Math.Max(1L, limit);
            _used.Set(used, used > 0.85 ? Palette.Red.Main : used > 0.6 ? Palette.Amber.Main : Palette.Blue.Main);
            _limit.text = T("{0} of the {1} it lends you", Kit.Percent(used), Funds.Format(limit));
            _stepper.Set(Funds.Format(_dollars));
            _stepper.Less.Blocked = _dollars <= Step ? T("The bank does not bother with less.") : null;
            long draw = Math.Min(_dollars, free), pay = Math.Min(Math.Min(_dollars, debt), Ui.Funds.Unlimited ? long.MaxValue : Math.Max(0L, Ui.Funds.Balance));
            _borrow.Say(T("Borrow {0}", Funds.Format(Math.Max(draw, 0L))));
            _borrow.Blocked = b.Bankrupt ? T("The resort is bankrupt.") : free <= 0 ? T("The bank lends you nothing more. Build something it can lend on.") : null;
            _repay.Say(T("Pay back {0}", Funds.Format(Math.Max(pay, 0L))));
            _repay.Blocked = debt <= 0 ? T("You owe nothing.") : pay <= 0 ? T("There is no cash to pay with.") : null;
            _free.Set(Funds.Format(free));
            _daily.Set(Money.Format(bank.InterestCents));
            _rate.Set(T("{0:0.##} %", s.DailyInterest * 100.0));
            _over.Set(T("{0:0.##} %", s.OverdraftInterest * 100.0));
            _interest.text = T("The more your lifts, trails and buildings are worth, the more the bank lends.");
            _notes.Begin();
            string warning = b.CashWarning();
            if (warning != null) _notes.Say(Ui.Funds.BalanceCents < 0 ? NoteKind.Error : NoteKind.Warning, warning);
            else if (debt == 0) _notes.Say(NoteKind.Good, T("No debts. Sleep well."));
            _notes.End();
        }
    }
}
