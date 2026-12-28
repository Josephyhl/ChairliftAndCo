using System.Collections.Generic;
using System.Globalization;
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
            foreach (string line in DemandLines()) GUILayout.Label(line, _style);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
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
