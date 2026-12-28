using System;
using System.Collections.Generic;
using ChairliftCo.Core.Overview;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What needs the player's attention, as pills under the sign: a click shows the place, the cross puts it away.</summary>
    public sealed class AlertFeed : VisualElement
    {
        public const int Most = 5, MostBesidePanel = 2;

        readonly UiContext _ui;
        readonly AlertBoard _board = new AlertBoard();
        readonly List<Alert> _found = new List<Alert>();
        readonly Action<Alert> _show;
        readonly List<Pill> _pills = new List<Pill>();
        readonly Label _more;
        bool _tight;

        public AlertFeed(UiContext ui, Action<Alert> show)
        {
            _ui = ui;
            _show = show;
            this.Class("alerts");
            for (int i = 0; i < Most; i++)
            {
                var pill = new Pill(this);
                _pills.Add(pill);
                Add(pill);
            }

            _more = Kit.Text("", "alerts__more");
            Add(_more);
        }

        public AlertBoard Board => _board;

        /// <summary>Whether a panel is open below: then only the worst are shown.</summary>
        public bool Tight
        {
            get => _tight;
            set
            {
                if (_tight == value) return;
                _tight = value;
                Fill();
            }
        }

        public void Refresh()
        {
            _found.Clear();
            ResortWatch.Look(_ui, _found);
            _board.Update(_found, Time.realtimeSinceStartupAsDouble);
            Fill();
        }

        void Fill()
        {
            int room = _tight ? MostBesidePanel : _pills.Count;
            for (int i = 0; i < _pills.Count; i++) _pills[i].Set(i < room && i < _board.Shown.Count ? _board.Shown[i] : null);
            int more = _board.Shown.Count - room;
            _more.Show(more > 0);
            _more.text = "and " + more + " more";
        }

        sealed class Pill : VisualElement
        {
            readonly Plate _plate;
            readonly Badge _badge;
            readonly Label _title, _detail;
            Alert _alert;

            public Pill(AlertFeed feed)
            {
                this.Class("alert pop");
                _badge = new Badge("info", Palette.Blue, 42f, 21f);
                _title = Kit.Text("", "bold wrap alert__title");
                _detail = Kit.Text("", "wrap soft small");
                var away = new Button(() =>
                {
                    if (_alert != null && feed._board.Dismiss(_alert.Key)) feed.Fill();
                }) { focusable = false };
                away.ClearClassList();
                away.Class("alert__away").Add(new Icon("cross", 16f, Palette.FaintInk));
                _plate = new Plate(PlateLook.Snow, 16f, false, 3).Class("alert__plate").Solid();
                _plate.With(_badge, Kit.Column(_title, _detail).Class("alert__text"), away);
                Add(_plate);
                _plate.RegisterCallback<ClickEvent>(e =>
                {
                    if (_alert != null && !(e.target is VisualElement hit && (hit == away || away.Contains(hit)))) feed._show(_alert);
                });
                this.Show(false);
            }

            public void Set(Alert alert)
            {
                bool appears = alert != null && (_alert == null || _alert.Key != alert.Key);
                _alert = alert;
                this.Show(alert != null);
                if (alert == null)
                {
                    RemoveFromClassList("pop--in");
                    return;
                }

                _title.text = alert.Title;
                _detail.text = alert.Detail ?? "";
                _detail.Show(!string.IsNullOrEmpty(alert.Detail));
                _badge.Show(alert.Icon, alert.Level switch
                {
                    AlertLevel.Critical => Palette.Red,
                    AlertLevel.Warning => Palette.Amber,
                    AlertLevel.Good => Palette.Green,
                    _ => Palette.Blue,
                });
                EnableInClassList("alert--goes", alert.Target != AlertTarget.None);
                if (!appears) return;
                RemoveFromClassList("pop--in");
                schedule.Execute(() => AddToClassList("pop--in"));
            }
        }
    }
}
