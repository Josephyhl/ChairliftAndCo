using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Runtime.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ChairliftCo.Runtime.Inspection
{
    /// <summary>
    /// The management panel (Step 8.3; the full dashboard comes with 8.9): the day and its cash in a bar that is always shown,
    /// and with [M] the prices, the visitors they bring and how the last day went. [N] opens the day. Simple and functional
    /// (D29).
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

        GUIStyle _style;
        Vector2 _scroll;

        public ResortBusiness Business { get => business; set => business = value; }
        public bool ShowPanel { get => showPanel; set => showPanel = value; }

        /// <summary>The bar at the top right (pixels, origin top-left).</summary>
        public static Rect BarArea(float screenWidth) => new Rect(screenWidth - Width - Margin, Margin, Width, BarHeight);

        /// <summary>The panel under the bar, down to the bottom of the screen.</summary>
        public static Rect Area(float screenWidth, float screenHeight) =>
            new Rect(screenWidth - Width - Margin, Margin + BarHeight + 6f, Width, Mathf.Max(120f, screenHeight - BarHeight - 2f * Margin - 6f));

        /// <summary>Whether a point (pixels, origin top-left) is over the bar or the panel, so a click there is not one on the terrain.</summary>
        public bool Covers(Vector2 point, float screenWidth, float screenHeight) =>
            isActiveAndEnabled && business != null && (BarArea(screenWidth).Contains(point) || showPanel && Area(screenWidth, screenHeight).Contains(point));

        void Update()
        {
            var keyboard = UiFocus.IsTyping ? null : Keyboard.current;
            if (keyboard == null || business == null) return;
            if (keyboard.mKey.wasPressedThisFrame) showPanel = !showPanel;
            if (keyboard.nKey.wasPressedThisFrame) business.OpenDay();
        }

        /// <summary>"Day 3 · open 11:42 · 64 guests here" or "Day 4 · planning · time stands still".</summary>
        public string DayLine()
        {
            string day = "Day " + business.Day.ToString(CultureInfo.InvariantCulture);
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
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label(business.Phase == DayPhase.Open ? "Prices for tomorrow (today's are posted)" : "Prices for today", _style);
            PriceRow("Day ticket", business.Prices.TicketDollars, business.Posted?.TicketDollars, TicketStep, business.SetTicketPrice);
            PriceRow("Season pass", business.Prices.PassDollars, business.Posted?.PassDollars, PassStep, business.SetPassPrice);
            PriceRow("Meal", business.Prices.MealDollars, business.Posted?.MealDollars, MealStep, business.SetMealPrice);
            PriceRow("Rental set", business.Prices.RentalDollars, business.Posted?.RentalDollars, RentalStep, business.SetRentalPrice);
            PriceRow("Parking", business.Prices.ParkingDollars, business.Posted?.ParkingDollars, ParkingStep, business.SetParkingFee);
            foreach (string line in DemandLines()) GUILayout.Label(line, _style);
            Restaurants();
            foreach (string line in ServiceLines()) GUILayout.Label(line, _style);
            Facilities();
            foreach (string line in UpkeepLines()) GUILayout.Label(line, _style);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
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

                GUILayout.EndHorizontal();
                if (quote != null) GUILayout.Label("          " + quote.Describe(), _style);
            }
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
