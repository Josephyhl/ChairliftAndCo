using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Runtime.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChairliftCo.Runtime.Inspection
{
    /// <summary>What the panel shows (Step 8.9).</summary>
    public enum BusinessPage
    {
        /// <summary>The prices and the visitors they bring.</summary>
        Visitors,

        /// <summary>The buildings, lifts and trails: what they offer and cost, and larger sizes.</summary>
        Buildings,

        /// <summary>The accounts of a day or a longer stretch.</summary>
        Accounts,

        /// <summary>Every finished day in one line.</summary>
        History,

        /// <summary>The objective, borrowing, and starting over (Step 8.10).</summary>
        Bank,
    }

    /// <summary>
    /// The management panel (Steps 8.3, 8.9, 8.10): the day and its cash in a bar that is always shown, and with [M] five pages:
    /// prices and visitors, buildings, accounts, history, and goal and bank. [N] opens the day. Simple and functional (D29).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Business Panel")]
    public sealed class BusinessPanel : MonoBehaviour
    {
        [SerializeField] ResortBusiness business;
        [Tooltip("Show the whole panel; the bar with the day and cash always shows.")]
        [SerializeField] bool showPanel = true;

        public const float Width = 520f, BarHeight = 58f, Margin = 12f;

        /// <summary>One press of − or + on the ticket price.</summary>
        public const long TicketStep = 5;

        /// <summary>One press of − or + on the season pass.</summary>
        public const long PassStep = 25;

        /// <summary>One press of − or + on the meal price, and on the meals a restaurant prepares.</summary>
        public const long MealStep = 1;

        public const int MealsStep = 10;

        /// <summary>One press of − or + on the rental price, and on the parking fee.</summary>
        public const long RentalStep = 5, ParkingStep = 1;

        /// <summary>One press of Borrow or Repay.</summary>
        public const long LoanStep = 5_000;

        /// <summary>Finished days the history shows, the latest first.</summary>
        public const int HistoryDays = 60;

        static readonly string[] PageNames = { "Visitors", "Buildings", "Accounts", "History", "Goal, bank" };
        static readonly string[] PeriodNames = { "Today", "Last day", "7 days", "Month", "Season", "All" };
        static readonly float[] HistoryWidths = { 34f, 50f, 72f, 72f, 72f, 72f, 84f, 30f };

        GUIStyle _style, _right;
        Vector2 _scroll;
        BusinessPage _page;
        ReportPeriod _period;
        FinancialReport _report;
        bool _sureToStartOver;
        int _reportEntries = -1, _reportDays = -1;
        ReportPeriod _reportPeriod;

        public ResortBusiness Business { get => business; set => business = value; }
        public bool ShowPanel { get => showPanel; set => showPanel = value; }
        public BusinessPage Page { get => _page; set => _page = value; }

        /// <summary>The stretch of days the accounts page shows.</summary>
        public ReportPeriod Period { get => _period; set => _period = value; }

        /// <summary>The bar at the top right (pixels, origin top-left).</summary>
        public static Rect BarArea(float screenWidth) => new Rect(screenWidth - Width - Margin, Margin, Width, BarHeight);

        /// <summary>The panel under the bar, down to the bottom of the screen.</summary>
        public static Rect Area(float screenWidth, float screenHeight) =>
            new Rect(screenWidth - Width - Margin, Margin + BarHeight + 6f, Width, Mathf.Max(120f, screenHeight - BarHeight - 2f * Margin - 6f));

        /// <summary>Whether a point (pixels, origin top-left) is over the bar or the panel, so a click there is not one on the terrain.</summary>
        public bool Covers(Vector2 point, float screenWidth, float screenHeight) =>
            isActiveAndEnabled && business != null && (BarArea(screenWidth).Contains(point) || showPanel && Area(screenWidth, screenHeight).Contains(point));

        /// <summary>The game's interface (D96) is there and uses M and N itself; the buttons of this panel still work.</summary>
        public bool LettersTaken { get; set; }

        void Update()
        {
            var keyboard = UiFocus.IsTyping || LettersTaken ? null : Keyboard.current;
            if (keyboard == null || business == null) return;
            if (keyboard.mKey.wasPressedThisFrame) showPanel = !showPanel;
            if (keyboard.nKey.wasPressedThisFrame) business.OpenDay();
        }

        /// <summary>"Day 3 · open 11:42 · 64 guests here" or "Day 4 · planning · time stands still".</summary>
        public string DayLine()
        {
            string day = "Day " + business.Day.ToString(CultureInfo.InvariantCulture);
            if (business.Bankrupt && !business.Funds.Unlimited) return day + " · bankrupt";
            if (business.Phase == DayPhase.Planning) return day + " · planning, time stands still";
            var traffic = business.Traffic;
            return string.Format(CultureInfo.InvariantCulture, "{0} · open, {1} · {2} guests here", day, traffic.Day.TimeOfDay(traffic.LiftSeconds), business.Guests.Roster.Present);
        }

        /// <summary>What the panel says about prices and visitors, line by line.</summary>
        public List<string> DemandLines()
        {
            var lines = new List<string>();
            var next = business.Forecast();
            lines.Add("Open      " + next.Offer.Describe());
            lines.Add("Visitors  " + next.Describe());
            if (next.PricedOut >= 0.5) lines.Add(string.Format(CultureInfo.InvariantCulture, "          {0:0} stay away because of the price", next.PricedOut));
            if (next.PutOff >= 0.5) lines.Add(string.Format(CultureInfo.InvariantCulture, "          {0:0} stay away because of the reputation", next.PutOff));
            lines.Add("Passes    " + business.PassForecast().Describe());
            long owed = business.Funds.Ledger.DeferredPassCents;
            if (owed > 0) lines.Add("          " + Money.Format(owed) + " paid for passes is still to be earned, a part each day of the season");
            var r = business.Reputation;
            lines.Add(string.Format(CultureInfo.InvariantCulture, "Reputation {0:0} of 100{1}", r.Score, r.LastChange != 0.0 ? string.Format(CultureInfo.InvariantCulture, " ({0}{1:0.0} last night)", r.LastChange > 0 ? "+" : "−", System.Math.Abs(r.LastChange)) : ""));
            if (business.LastDay != null) lines.Add(business.LastDay.Describe());
            return lines;
        }

        void OnGUI()
        {
            if (business == null || business.Traffic == null || business.Funds == null || business.Traffic.Terrain == null || business.Traffic.Terrain.Query == null) return;
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 13, richText = false, wordWrap = true };
            _right ??= new GUIStyle(_style) { alignment = TextAnchor.UpperRight, wordWrap = false };
            GUILayout.BeginArea(BarArea(Screen.width), GUI.skin.box);
            GUILayout.BeginHorizontal();
            GUILayout.Label(DayLine(), _style);
            GUILayout.FlexibleSpace();
            GUILayout.Label("Cash " + Money.Format(business.Funds.BalanceCents) + (business.Funds.Unlimited ? " (sandbox)" : ""), _style);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUI.enabled = business.Phase == DayPhase.Planning;
            if (GUILayout.Button("Open day " + business.Day.ToString(CultureInfo.InvariantCulture) + " [N]", GUILayout.Width(150))) business.OpenDay();
            GUI.enabled = true;
            business.AutoContinue = GUILayout.Toggle(business.AutoContinue, " next days open by themselves");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(showPanel ? "Hide [M]" : "Business [M]", GUILayout.Width(110))) showPanel = !showPanel;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            if (!showPanel) return;

            GUILayout.BeginArea(Area(Screen.width, Screen.height), GUI.skin.box);
            var page = (BusinessPage)GUILayout.Toolbar((int)_page, PageNames);
            if (page != _page)
            {
                _scroll = Vector2.zero;
                _sureToStartOver = false;
            }

            _page = page;
            if (_page == BusinessPage.Accounts) _period = (ReportPeriod)GUILayout.Toolbar((int)_period, PeriodNames);
            string warning = business.CashWarning();
            if (warning != null) GUILayout.Label("! " + warning, _style);
            _scroll = GUILayout.BeginScrollView(_scroll);
            switch (_page)
            {
                case BusinessPage.Visitors: VisitorsPage(); break;
                case BusinessPage.Buildings: BuildingsPage(); break;
                case BusinessPage.Accounts: AccountsPage(); break;
                case BusinessPage.History: HistoryPage(); break;
                default: BankPage(); break;
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void VisitorsPage()
        {
            GUILayout.Label(business.Phase == DayPhase.Open ? "Prices for tomorrow (today's are posted)" : "Prices for today", _style);
            PriceRow("Day ticket", business.Prices.TicketDollars, business.Posted?.TicketDollars, TicketStep, business.SetTicketPrice);
            PriceRow("Season pass", business.Prices.PassDollars, business.Posted?.PassDollars, PassStep, business.SetPassPrice);
            PriceRow("Meal", business.Prices.MealDollars, business.Posted?.MealDollars, MealStep, business.SetMealPrice);
            PriceRow("Rental set", business.Prices.RentalDollars, business.Posted?.RentalDollars, RentalStep, business.SetRentalPrice);
            PriceRow("Parking", business.Prices.ParkingDollars, business.Posted?.ParkingDollars, ParkingStep, business.SetParkingFee);
            foreach (string line in DemandLines()) GUILayout.Label(line, _style);
            Restaurants();
            foreach (string line in ServiceLines()) GUILayout.Label(line, _style);
        }

        void BuildingsPage()
        {
            Facilities();
            GUILayout.Space(6f);
            foreach (string line in UpkeepLines()) GUILayout.Label(line, _style);
        }

        void AccountsPage()
        {
            var report = CurrentReport();
            if (report == null)
            {
                GUILayout.Label("No day is finished yet.", _style);
                return;
            }

            foreach (var row in ReportRows(report)) Row(row);
            if (_period != ReportPeriod.LastDay) return;
            GUILayout.Space(6f);
            GUILayout.Label("Why", _style);
            foreach (string line in WhyLines()) GUILayout.Label("    " + line, _style);
        }

        void HistoryPage()
        {
            HistoryRow(HistoryHeads);
            for (int i = business.Days.Count - 1; i >= 0 && i >= business.Days.Count - HistoryDays; i--) HistoryRow(HistoryCells(business.Days[i]));
        }

        void BankPage()
        {
            foreach (string line in GoalLines()) GUILayout.Label(line, _style);
            GUILayout.Space(6f);
            var bank = business.Bank;
            GUILayout.Label("Bank: " + bank.Describe(), _style);
            GUILayout.BeginHorizontal();
            GUI.enabled = bank.AvailableDollars > 0 && !business.Bankrupt;
            if (GUILayout.Button("Borrow " + Funds.Format(System.Math.Min(LoanStep, System.Math.Max(1, bank.AvailableDollars))), GUILayout.Width(150))) bank.Borrow(LoanStep);
            GUI.enabled = bank.DebtDollars > 0 && (business.Funds.Balance > 0 || business.Funds.Unlimited);
            if (GUILayout.Button("Repay " + Funds.Format(System.Math.Min(LoanStep, System.Math.Max(1, bank.DebtDollars))), GUILayout.Width(150))) bank.Repay(LoanStep);
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Label("A loan is not income: it has to be paid back, and its interest comes off the result every day.", _style);

            GUILayout.Space(12f);
            GUILayout.BeginHorizontal();
            if (!business.Funds.Unlimited && GUILayout.Button("Go on in the sandbox", GUILayout.Width(170))) business.EnterSandbox();
            GUI.enabled = business.CanStartOver;
            if (!_sureToStartOver && GUILayout.Button("Start over", GUILayout.Width(150))) _sureToStartOver = true;
            else if (_sureToStartOver && GUILayout.Button("Really start over", GUILayout.Width(150))) business.StartOver();
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Label("The sandbox builds without limits and has no goal; starting over loses this resort.", _style);
        }

        /// <summary>The objective and its parts, or that it was reached.</summary>
        public List<string> GoalLines()
        {
            if (business.GoalMetOnDay > 0)
                return new List<string> { "Goal reached on day " + business.GoalMetOnDay.ToString(CultureInfo.InvariantCulture) + ". The resort is yours: play on as long as you like." };
            return business.GoalCounts ? business.Goal.Describe() : new List<string> { "The sandbox has no goal." };
        }

        void Row(ReportRow row)
        {
            if (row.Kind == ReportRowKind.Heading) GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label((row.Kind == ReportRowKind.Item ? "    " : "") + row.Label, _style);
            if (row.Kind != ReportRowKind.Heading) GUILayout.Label(Money.Format(row.Cents), _right, GUILayout.Width(110));
            GUILayout.EndHorizontal();
        }

        void HistoryRow(IReadOnlyList<string> cells)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < cells.Count; i++) GUILayout.Label(cells[i], _right, GUILayout.Width(HistoryWidths[i]));
            GUILayout.EndHorizontal();
        }

        /// <summary>The report of the chosen period, read again only when something was posted or a day finished.</summary>
        FinancialReport CurrentReport()
        {
            int entries = business.Funds.Ledger.Entries.Count, days = business.Days.Count;
            if (_reportEntries == entries && _reportDays == days && _reportPeriod == _period) return _report;
            (_reportEntries, _reportDays, _reportPeriod) = (entries, days, _period);
            return _report = business.Report(_period);
        }

        /// <summary>
        /// The accounts page: cash and the six figures that sum the period up, revenue and expenses by category, what each part of
        /// the resort earned, and how the profit became cash.
        /// </summary>
        public List<ReportRow> ReportRows(FinancialReport report)
        {
            var rows = new List<ReportRow>
            {
                new ReportRow(ReportRowKind.Heading, report.FromDay == report.ToDay
                    ? "Day " + report.FromDay.ToString(CultureInfo.InvariantCulture) + (report.FromDay == business.Day ? ", so far" : "")
                    : string.Format(CultureInfo.InvariantCulture, "Days {0} to {1}", report.FromDay, report.ToDay)),
                new ReportRow(ReportRowKind.Item, "Cash now", business.Funds.BalanceCents),
                new ReportRow(ReportRowKind.Item, "Revenue", report.RevenueCents),
                new ReportRow(ReportRowKind.Item, "Operating expenses", report.ExpenseCents),
                new ReportRow(ReportRowKind.Item, "Operating profit", report.OperatingProfitCents),
                new ReportRow(ReportRowKind.Item, "Invested in building", report.CapitalCents),
                new ReportRow(ReportRowKind.Item, "Net cash flow", report.NetCashCents),
            };
            rows.AddRange(report.ProfitRows());
            rows.Add(new ReportRow(ReportRowKind.Heading, "Result of each part"));
            foreach (var s in report.Segments) rows.Add(new ReportRow(ReportRowKind.Item, s.Label, s.ResultCents));
            rows.Add(new ReportRow(ReportRowKind.Total, "Operating profit", report.OperatingProfitCents));
            rows.AddRange(report.CashRows());
            return rows;
        }

        /// <summary>Why the last day went as it did.</summary>
        public List<string> WhyLines() => business.LastDay == null ? new List<string>() : DayReview.Of(business.LastDay, business.Days.Count > 1 ? business.Days[business.Days.Count - 2] : null);

        public static readonly string[] HistoryHeads = { "Day", "Guests", "Revenue", "Costs", "Profit", "Invested", "Cash", "☺" };

        /// <summary>A finished day under <see cref="HistoryHeads"/>, in whole dollars.</summary>
        public static string[] HistoryCells(BusinessDay day)
        {
            string N(double n) => n.ToString("0", CultureInfo.InvariantCulture);
            string M(long cents) => Funds.Format(Money.Dollars(cents));
            var r = day.Report;
            return new[] { N(day.Day), N(day.Visitors.Admitted), M(r.RevenueCents), M(r.ExpenseCents), M(r.OperatingProfitCents), M(r.CapitalCents), M(r.ClosingCashCents), N(day.Visitors.AverageSatisfaction) };
        }

        /// <summary>Each restaurant: the meals it prepares, with − and +, and what the day (or the last one) brought.</summary>
        void Restaurants()
        {
            var tool = business.Traffic.FacilityTool;
            if (tool == null || tool.Restaurants.All.Count == 0) return;
            GUILayout.Space(6f);
            GUILayout.Label(MealsLine(), _style);
            foreach (var r in tool.Restaurants.All)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(r.Name, _style, GUILayout.Width(130));
                if (GUILayout.Button("−", GUILayout.Width(28))) tool.AdjustMeals(r, -MealsStep);
                GUILayout.Label(r.MealsPerDay.ToString(CultureInfo.InvariantCulture) + " meals", _style, GUILayout.Width(80));
                if (GUILayout.Button("+", GUILayout.Width(28))) tool.AdjustMeals(r, MealsStep);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (r.Prepared > 0) GUILayout.Label("          " + r.DescribeResult(), _style);
            }
        }

        /// <summary>Each building with its size and daily cost, and what the next size would change, with its price on a button (Step 8.7).</summary>
        void Facilities()
        {
            var tool = business.Traffic.FacilityTool;
            if (tool == null || tool.Plan.Count == 0) return;
            GUILayout.Space(6f);
            FacilitySite sold = null;
            foreach (var site in tool.Plan.Sites)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(FacilityLine(site), _style);
                GUILayout.FlexibleSpace();
                if (!site.OpensNext || tool.Plan.ClosingBlocker(site) == null)
                    if (GUILayout.Button(site.OpensNext ? "Close" : "Open", GUILayout.Width(60)))
                        tool.SetOpen(site, !site.OpensNext);
                var quote = tool.UpgradeOf(site);
                if (quote != null)
                {
                    GUI.enabled = tool.Funds.CanAfford(quote.CostDollars);
                    if (GUILayout.Button("Enlarge " + Funds.Format(quote.CostDollars), GUILayout.Width(130))) tool.TryUpgrade(site);
                    GUI.enabled = true;
                }

                if (tool.SaleBlocker(site) == null && GUILayout.Button("Sell " + Funds.Format(tool.SaleDollars(site)), GUILayout.Width(100))) sold = site;
                GUILayout.EndHorizontal();
                if (quote != null) GUILayout.Label("          " + quote.Describe(), _style);
            }

            if (sold != null) tool.Sell(sold);
        }

        /// <summary>What lifts, trails and the resort itself cost a day besides the buildings (Step 8.8).</summary>
        public List<string> UpkeepLines()
        {
            var lines = new List<string>();
            var traffic = business.Traffic;
            if (traffic.LiftTool != null)
                foreach (var lift in traffic.LiftTool.Lifts.Lifts)
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1} a day, and {2:$0} for each hour it runs", lift.Name, Funds.Format(lift.Quote.DailyUpkeep), lift.Quote.HourlyRunning));
            if (traffic.TrailTool != null)
            {
                long upkeep = 0, grooming = 0;
                var open = traffic.OpenTrails();
                foreach (var trail in traffic.TrailTool.Network.Trails)
                {
                    upkeep += trail.Quote.DailyMaintenance;
                    if (open.Contains(trail.Id)) grooming += trail.Quote.NightlyGrooming;
                }

                lines.Add("Trails: upkeep " + Funds.Format(upkeep) + " a day, grooming " + Funds.Format(grooming) + " a night for those open");
            }

            lines.Add("Resort: " + Funds.Format(business.Economy.OverheadDollars) + " a day for administration, insurance and the access road");
            if (business.Assets.BookCents > 0) lines.Add("What you built is worth " + Money.Format(business.Assets.BookCents) + " and loses a part each day");
            return lines;
        }

        /// <summary>"Base Lodge, small: $1,700 a day, 10 staff · 1 ticket window · …".</summary>
        public string FacilityLine(FacilitySite site)
        {
            var tool = business.Traffic.FacilityTool;
            var ops = tool.TicketWindows.Operations;
            var food = tool.Restaurants.Settings;
            var day = tool.DayCostOf(site);
            if (!site.OpensNext) return site.Name + ", closed from the next opening: " + Funds.Format(day.Closed) + " a day instead of " + Funds.Format(day.Open);
            return string.Format(CultureInfo.InvariantCulture, "{0}, {1}: {2} a day, {3} staff · {4}", site.Name, tool.Funds.Settings.Of(site.Kind).At(site.Level).Name.ToLowerInvariant(),
                Funds.Format(day.Open), FacilityStaffing.Of(site, ops, food).Total, FacilityLevels.Of(site, ops, food).Describe(site.Kind));
        }

        /// <summary>Each rental desk and parking lot: how much of it was used, and what the day (or the last one) brought.</summary>
        public List<string> ServiceLines()
        {
            var lines = new List<string>();
            var tool = business.Traffic.FacilityTool;
            if (tool == null) return lines;
            foreach (var d in tool.Rentals.Desks)
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Rentals   {0}: {1} of {2} sets rented · {3} − upkeep {4}", d.Name, d.RentedToday, d.Sets, Funds.Format(d.Revenue), Funds.Format(d.UpkeepCost)));
            foreach (var l in tool.Parking.Lots)
                lines.Add(string.Format(CultureInfo.InvariantCulture, "Parking   {0}: {1} cars, {2} spaces · {3}", l.Name, l.ParkedToday, l.Spaces, l.Revenue > 0 ? Funds.Format(l.Revenue) : "no fees"));
            return lines;
        }

        /// <summary>"Food      a meal costs $7 to make" and, after a day, how many guests went without one and why.</summary>
        public string MealsLine()
        {
            string line = "Food      a meal costs " + Funds.Format(business.Economy.IngredientDollars) + " to make; what is not sold is thrown away";
            var last = business.LastDay?.Visitors;
            if (last == null) return line;
            var why = new List<string>();
            if (last.MealsTooDear > 0) why.Add(last.MealsTooDear.ToString(CultureInfo.InvariantCulture) + " found it too dear");
            if (last.MealsMissed > 0) why.Add(last.MealsMissed.ToString(CultureInfo.InvariantCulture) + " got none (sold out or too long a line)");
            if (last.MealsOverBudget > 0) why.Add(last.MealsOverBudget.ToString(CultureInfo.InvariantCulture) + " had no money left");
            return line + string.Format(CultureInfo.InvariantCulture, ". Last day {0} ate{1}", last.Meals, why.Count > 0 ? ", " + string.Join(", ", why) : "");
        }

        void PriceRow(string name, long price, long? posted, long step, System.Func<long, long> set)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, _style, GUILayout.Width(130));
            if (GUILayout.Button("−", GUILayout.Width(28))) set(price - step);
            GUILayout.Label(price == 0 ? "free" : Funds.Format(price), _style, GUILayout.Width(60));
            if (GUILayout.Button("+", GUILayout.Width(28))) set(price + step);
            if (business.Phase == DayPhase.Open && posted.HasValue && posted.Value != price) GUILayout.Label("today " + Funds.Format(posted.Value), _style);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }
    }
}
