using System;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What a new owner sees first, and later under "How to play": what the mountain has, and three steps to make it a resort.</summary>
    public sealed class WelcomeWindow : Window
    {
        readonly UiContext _ui;
        readonly Action _close, _guide;

        /// <param name="guide">Begins the first steps, for those who want company.</param>
        public WelcomeWindow(UiContext ui, Action close, Action guide) : base("resort", T("Welcome to your mountain"), Palette.Teal, 760f, 0f, close)
        {
            _ui = ui;
            _close = close;
            _guide = guide;
        }

        /// <summary>Writes the steps for the mountain as it is: without a lift the first one comes first.</summary>
        public void Tell()
        {
            bool bare = _ui.Lifts.Lifts.Count == 0;
            Body.Clear();
            Body.Add(Kit.Text(bare ? T("It has a lodge, a parking lot and the best snow for miles. What it does not have is a single lift. That is your job.")
                : T("It has a lodge, a parking lot, a lift and the best snow for miles. Now it needs guests, and somebody to look after them: you."), "wrap welcome__text"));
            if (bare)
                Body.With(
                    Step(1, "lift", Palette.Amber, T("Build a lift"), T("Click where guests get on, near the lodge, then where they get off, higher up.")),
                    Step(2, "trail", Palette.Blue, T("Draw a trail"), T("From the top of the lift back to its bottom, point by point. Gentle slopes for beginners, please.")),
                    Step(3, "sun", Palette.Green, T("Open the resort"), T("Guests come, ski, get hungry and tell their friends. In the evening you see what the day brought.")));
            else if (_ui.Business.Preparing)
                Body.With(
                    Step(1, "snowgun", Palette.Ice, T("Get ready for the winter"), T("It is November and hardly any snow lies yet. Turn the snow guns on in the Snow panel: they are off until you do, and work when it freezes.")),
                    Step(2, "sun", Palette.Green, T("Open for the season"), T("As soon as a trail has snow enough. You choose the day: until then nobody comes, and a day costs less.")),
                    Step(3, "wrench", Palette.Amber, T("Build what is missing"), T("Click a guest, a lift, a trail or a building to see how it is doing. Lifts, trails and buildings are at the bottom left.")));
            else
                Body.With(
                    Step(1, "sun", Palette.Green, T("Open the resort"), T("The large green button lets the guests in. In the evening you see what the day brought.")),
                    Step(2, "guests", Palette.Teal, T("See what they need"), T("Click a guest, a lift, a trail or a building to see how it is doing. What needs you comes up at the left.")),
                    Step(3, "wrench", Palette.Amber, T("Build what is missing"), T("Lifts, trails and buildings are at the bottom left. Pause whenever you want to plan in peace.")));
            Body.Add(Kit.Text(Goal(), "soft wrap").Margin(top: 6f));
            var alone = Kit.Push(bare ? Palette.Green : Palette.Snow, bare ? "check" : null, bare ? T("Let's build a lift") : T("I know my way"), () =>
            {
                _close();
                if (bare) _ui.Open(MainPanel.Lifts);
            }, 58f);
            var shown = Kit.Push(Palette.Green, "goal", T("Show me around"), () =>
            {
                _close();
                _guide();
            }, 58f);
            (alone.name, shown.name) = ("welcome-alone", "welcome-guide");
            Body.Add(Kit.Row(Kit.Spring(), alone, bare ? null : shown.Margin(left: 12f)).Margin(top: 16f)); // the first steps are about a resort that has a lift
        }

        static VisualElement Step(int n, string icon, Tone tone, string title, string text) => new Plate(PlateLook.Card, 16f).Class("row welcome__step").With(
            new Badge(icon, tone, 62f, 18f), Kit.Column(Kit.Text(T("{0}. {1}", n, title), "bold list__name"), Kit.Text(text, "soft wrap")).Grow().Margin(left: 18f));

        string Goal()
        {
            if (!_ui.Business.GoalCounts) return "";
            var goal = _ui.Business.Economy.Goal;
            return T("Your first goal: a good week. {0} days, a profit, {1} of your own and happy guests.", goal.Days, Core.Economy.Funds.Format(goal.CashDollars));
        }
    }
}
