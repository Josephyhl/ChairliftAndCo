using System;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The card at the right edge that tells about one thing: what is being built, or what was clicked.</summary>
    public class SideCard : VisualElement
    {
        const float HeadHeight = 76f;

        readonly Plate _plate;
        readonly Badge _badge;
        readonly Label _title, _sub;

        public SideCard(Tone tone, Action close)
        {
            this.Class("side pop");
            pickingMode = PickingMode.Ignore; // it is as tall as the room it has; only the plate in it can be clicked
            _plate = new Plate(PlateLook.Snow, 22f, true, 44).Header(tone, HeadHeight).Class("side__plate").Solid();
            _badge = new Badge("info", tone, 50f, 15f, light: true);
            _title = Kit.Text("", "side__title");
            _sub = Kit.Text("", "side__sub");
            Tools = Kit.Row();
            var head = Kit.Box("side__head", Lead = Kit.Box(null, _badge), Kit.Column(_title, _sub).Class("side__names"), Tools);
            if (close != null) head.Add(new PuffButton(Palette.Red, close, 12f, 4f).Size(38f, 40f).Holding(new Icon("cross", 23f)));
            Scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }.Class("side__scroll");
            Body = Kit.Box("side__body");
            Scroll.Add(Body);
            Footer = Kit.Box("side__footer");
            _plate.With(head, Scroll, Footer);
            Add(_plate);
            this.Show(false);
        }

        /// <summary>Where the badge is.</summary>
        protected VisualElement Lead { get; }

        /// <summary>Puts something else in the badge's place, such as a portrait.</summary>
        protected void LeadWith(VisualElement element)
        {
            Lead.Clear();
            Lead.Add(element);
        }

        /// <summary>Small buttons in the header.</summary>
        protected VisualElement Tools { get; }

        protected ScrollView Scroll { get; }
        protected VisualElement Body { get; }
        protected VisualElement Footer { get; }

        public bool IsOpen { get; private set; }

        /// <summary>Whether a position on the interface is on the card.</summary>
        protected bool Holds(Vector2 at) => _plate.worldBound.Contains(at);

        protected void Name(string icon, Tone tone, string title, string sub)
        {
            _badge.Show(icon, tone);
            _plate.Header(tone, HeadHeight);
            _title.text = title;
            _sub.text = sub;
            _sub.Show(!string.IsNullOrEmpty(sub));
        }

        public void Open(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;
            this.Sound(open ? Cue.Open : Cue.Close);
            this.Show(open);
            if (open)
            {
                Scroll.scrollOffset = Vector2.zero;
                schedule.Execute(() => AddToClassList("pop--in"));
            }
            else RemoveFromClassList("pop--in");
        }

        /// <summary>A small heading inside the card.</summary>
        protected static Label Heading(string text) => Kit.Text(text, "caps side__heading");
    }
}
