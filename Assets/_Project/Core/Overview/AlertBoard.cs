using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Overview
{
    public enum AlertLevel
    {
        Good,
        Info,
        Warning,
        Critical,
    }

    /// <summary>What an alert is about, so a click can show it.</summary>
    public enum AlertTarget
    {
        None,
        Lift,
        Trail,
        Facility,
        Guest,
        Money,
        Prices,
        BuildLift,
        BuildTrail,
        BuildBuilding,

        /// <summary>The list of all lifts.</summary>
        Lifts,

        /// <summary>The snow panel, at the page with the given number.</summary>
        Snow,

        /// <summary>The winter so far, or what its opening needs.</summary>
        Season,
    }

    /// <summary>One thing the player should know. Alerts with the same key are the same matter.</summary>
    public sealed class Alert
    {
        public Alert(string key, AlertLevel level, string icon, string title, string detail, AlertTarget target = AlertTarget.None, int targetId = 0)
        {
            Key = key ?? throw new ArgumentNullException(nameof(key));
            Level = level;
            Icon = icon;
            Title = title;
            Detail = detail;
            Target = target;
            TargetId = targetId;
        }

        public string Key { get; }
        public AlertLevel Level { get; }
        public string Icon { get; }
        public string Title { get; }
        public string Detail { get; }
        public AlertTarget Target { get; }
        public int TargetId { get; }
    }

    /// <summary>
    /// What is worth telling the player now (Step 11.8, D96): each matter once, the worst first and otherwise in the order they came
    /// up, steady while a figure wavers around its limit. One put away stays away until the matter gets worse than the player has seen
    /// it, or is over and comes up again.
    /// </summary>
    public sealed class AlertBoard
    {
        sealed class Item
        {
            public Alert Alert;
            public double LastSeen;
            public long Order;

            /// <summary>Put away at this level, last seen as bad as that at <see cref="AwaySeen"/>; null while it is shown.</summary>
            public AlertLevel? Away;

            public double AwaySeen;
        }

        readonly List<Item> _items = new List<Item>();
        readonly List<Alert> _shown = new List<Alert>();
        long _order;

        /// <summary>Seconds a matter stays on the board after it was last seen.</summary>
        public double HoldSeconds { get; set; } = 3.0;

        /// <summary>What to show, the most urgent first.</summary>
        public IReadOnlyList<Alert> Shown => _shown;

        /// <summary>Takes what is found at a time (seconds, never going back); returns whether what is shown changed.</summary>
        public bool Update(IReadOnlyList<Alert> found, double now)
        {
            foreach (var alert in found)
            {
                var item = _items.Find(i => i.Alert.Key == alert.Key);
                if (item == null) _items.Add(item = new Item { Order = _order++ });
                item.Alert = alert;
                item.LastSeen = now;
                if (alert.Level > item.Away) item.Away = null; // worse than what was put away
                else if (alert.Level == item.Away) item.AwaySeen = now;
                else if (item.Away.HasValue && now - item.AwaySeen > HoldSeconds) item.Away = alert.Level; // it has eased: getting worse again is news
            }

            _items.RemoveAll(i => now - i.LastSeen > HoldSeconds);
            return Refill();
        }

        /// <summary>Puts a matter away until it gets worse or is over.</summary>
        public bool Dismiss(string key)
        {
            var item = _items.Find(i => i.Alert.Key == key);
            if (item == null || item.Away.HasValue) return false;
            item.Away = item.Alert.Level;
            item.AwaySeen = item.LastSeen;
            return Refill();
        }

        public void Clear()
        {
            _items.Clear();
            _shown.Clear();
        }

        bool Refill()
        {
            _items.Sort((a, b) => a.Alert.Level != b.Alert.Level ? b.Alert.Level.CompareTo(a.Alert.Level) : a.Order.CompareTo(b.Order));
            int n = 0;
            bool changed = false;
            foreach (var item in _items)
            {
                if (item.Away.HasValue) continue;
                if (n == _shown.Count)
                {
                    _shown.Add(item.Alert);
                    changed = true;
                }
                else if (!ReferenceEquals(_shown[n], item.Alert))
                {
                    changed |= !Same(_shown[n], item.Alert);
                    _shown[n] = item.Alert;
                }

                n++;
            }

            if (n < _shown.Count)
            {
                _shown.RemoveRange(n, _shown.Count - n);
                changed = true;
            }

            return changed;
        }

        static bool Same(Alert a, Alert b) => a.Key == b.Key && a.Level == b.Level && a.Title == b.Title && a.Detail == b.Detail;
    }
}
