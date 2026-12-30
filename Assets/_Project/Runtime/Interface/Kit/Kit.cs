using System;
using System.Globalization;
using ChairliftCo.Core.Economy;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Short ways to put the interface's elements together in code.</summary>
    public static class Kit
    {
        public static Label Text(string text, string classes = null)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore, enableRichText = false };
            return label.Class("text").Class(classes);
        }

        public static VisualElement Box(string classes = null, params VisualElement[] children) => new VisualElement { pickingMode = PickingMode.Ignore }.Class(classes).With(children);

        public static VisualElement Row(params VisualElement[] children) => Box("row", children);

        public static VisualElement Column(params VisualElement[] children) => Box("column", children);

        /// <summary>Takes the room that is left.</summary>
        public static VisualElement Spring()
        {
            var e = Box();
            e.style.flexGrow = 1f;
            return e;
        }

        public static VisualElement Gap(float size)
        {
            var e = Box();
            e.style.width = size;
            e.style.height = size;
            e.style.flexShrink = 0f;
            return e;
        }

        public static T Class<T>(this T e, string classes) where T : VisualElement
        {
            if (string.IsNullOrEmpty(classes)) return e;
            foreach (string name in classes.Split(' ')) if (name.Length > 0) e.AddToClassList(name);
            return e;
        }

        public static T With<T>(this T e, params VisualElement[] children) where T : VisualElement
        {
            foreach (var child in children) if (child != null) e.Add(child);
            return e;
        }

        public static T Size<T>(this T e, float width, float height) where T : VisualElement
        {
            e.style.width = width;
            e.style.height = height;
            e.style.flexShrink = 0f;
            return e;
        }

        public static T Wide<T>(this T e, float width) where T : VisualElement
        {
            e.style.width = width;
            e.style.flexShrink = 0f;
            return e;
        }

        public static T Tall<T>(this T e, float height) where T : VisualElement
        {
            e.style.height = height;
            e.style.flexShrink = 0f;
            return e;
        }

        public static T Grow<T>(this T e, float share = 1f) where T : VisualElement
        {
            e.style.flexGrow = share;
            e.style.flexBasis = 0f;
            return e;
        }

        public static T Margin<T>(this T e, float top = 0f, float right = 0f, float bottom = 0f, float left = 0f) where T : VisualElement
        {
            e.style.marginTop = top;
            e.style.marginRight = right;
            e.style.marginBottom = bottom;
            e.style.marginLeft = left;
            return e;
        }

        public static T Pad<T>(this T e, float vertical, float horizontal) where T : VisualElement
        {
            e.style.paddingTop = vertical;
            e.style.paddingBottom = vertical;
            e.style.paddingLeft = horizontal;
            e.style.paddingRight = horizontal;
            return e;
        }

        public static T At<T>(this T e, float? left = null, float? top = null, float? right = null, float? bottom = null) where T : VisualElement
        {
            e.style.position = Position.Absolute;
            if (left.HasValue) e.style.left = left.Value;
            if (top.HasValue) e.style.top = top.Value;
            if (right.HasValue) e.style.right = right.Value;
            if (bottom.HasValue) e.style.bottom = bottom.Value;
            return e;
        }

        /// <summary>A button with words on it, as wide as they need.</summary>
        public static PuffButton Push(Tone tone, string icon, string text, Action click, float height = 44f)
        {
            var button = new PuffButton(tone, click, 13f, 4f).Class("push").Tall(height);
            if (icon != null) button.Holding(new Icon(icon, height * 0.56f, tone.On).Margin(right: 7f));
            var label = Text(text, tone.On == Color.white ? "puff__text" : "puff__text puff__text--dark");
            button.Holding(label);
            button.userData = label;
            return button;
        }

        /// <summary>Changes the words of a button made by <see cref="Push"/>.</summary>
        public static PuffButton Say(this PuffButton button, string text)
        {
            if (button.userData is Label label) label.text = text;
            return button;
        }

        public static T Ink<T>(this T e, Color color) where T : VisualElement
        {
            e.style.color = color;
            return e;
        }

        public static void Show(this VisualElement e, bool show)
        {
            var display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != display) e.style.display = display;
        }

        public static bool Shown(this VisualElement e) => e.style.display != DisplayStyle.None;

        /// <summary>Asks for a sound, see <see cref="CueEvent"/>. What is on no screen is silent.</summary>
        /// <param name="step">Which note of a row it is; 0 for the cue as it is.</param>
        public static void Sound(this VisualElement e, Cue cue, int step = 0)
        {
            var root = e.panel?.visualTree;
            if (root == null) return;
            using var asked = CueEvent.GetPooled(cue, step);
            asked.target = root;
            root.SendEvent(asked);
        }

        /// <summary>Does something when it is clicked, and shows that it does: the pointer is a hand there.</summary>
        public static T OnClick<T>(this T e, EventCallback<ClickEvent> click) where T : VisualElement
        {
            e.RegisterCallback<ClickEvent>(c =>
            {
                e.Sound(Cue.Click);
                click(c);
            });
            return e.Class(GamePointer.Clickable);
        }

        /// <summary>Stops the pointer going through to the mountain.</summary>
        public static T Solid<T>(this T e) where T : VisualElement
        {
            e.pickingMode = PickingMode.Position;
            return e;
        }

        /// <summary>Whole dollars: "$12,340", "−$560".</summary>
        public static string Dollars(long cents)
        {
            long dollars = (long)Math.Round(cents / 100.0, MidpointRounding.AwayFromZero);
            return (dollars < 0 ? "−$" : "$") + Math.Abs(dollars).ToString("N0", CultureInfo.InvariantCulture);
        }

        /// <summary>With a sign in front: "+$560", "−$560", "$0".</summary>
        public static string Change(long cents)
        {
            string text = Dollars(cents);
            return cents >= 50 ? "+" + text : text;
        }

        /// <summary>Short enough for an axis or a pill: "$950", "$12.4k", "$1.35M"; in Chinese "$1.24万", "$135万".</summary>
        public static string Brief(long cents)
        {
            double dollars = cents / 100.0, size = Math.Abs(dollars);
            string sign = dollars <= -0.5 ? "−$" : "$";
            if (size < 9999.5) return sign + size.ToString("N0", CultureInfo.InvariantCulture);
            if (IsChinese) return sign + InTenThousands(size);
            if (size < 999500.0) return sign + (size / 1000.0).ToString(size < 99950.0 ? "0.#" : "0", CultureInfo.InvariantCulture) + "k";
            return sign + (size / 1000000.0).ToString("0.##", CultureInfo.InvariantCulture) + "M";
        }

        /// <summary>Large sums are counted in ten thousands and hundred millions in Chinese.</summary>
        static string InTenThousands(double size)
        {
            double wan = size / 10000.0;
            if (wan < 9999.5) return wan.ToString(wan < 9.995 ? "0.##" : wan < 99.95 ? "0.#" : "N0", CultureInfo.InvariantCulture) + "万";
            return (wan / 10000.0).ToString("0.##", CultureInfo.InvariantCulture) + "亿";
        }

        public static string Number(double value) => value.ToString("N0", CultureInfo.InvariantCulture);

        public static string Percent(double share) => (100.0 * share).ToString("0", CultureInfo.InvariantCulture) + "%";

        public static string Of(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);

        /// <summary>"1 guest", "3 guests".</summary>
        public static string Count(long n, string one, string many = null) => Counted(n, Number(n), one, many);

        /// <summary>A length of time as people say it: "no wait", "40 s", "3 min", "1 h 20 min".</summary>
        public static string Span(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "—";
            if (seconds < 5.0) return T("{0} s", 0);
            if (seconds < 90.0) return T("{0} s", Number(Math.Round(seconds / 5.0) * 5.0));
            long minutes = (long)Math.Round(seconds / 60.0);
            return minutes < 60 ? T("{0} min", minutes) : T("{0} h {1} min", minutes / 60, minutes % 60);
        }

        /// <summary>"06:40", from hours since midnight.</summary>
        public static string TimeOfDay(double hour)
        {
            int minutes = (int)Math.Floor(hour * 60.0 + 1e-6) % (24 * 60);
            return (minutes / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>How long a line takes, in words.</summary>
        public static string Wait(double seconds) => seconds < 5.0 ? T("no wait") : T("about {0}", Span(seconds));

        public static string Meters(double m) => m >= 1000.0 ? T("{0:0.00} km", m / 1000.0) : T("{0} m", Number(m));
    }
}
