using System;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The card about something the player picked in the world or in a list.</summary>
    public abstract class InspectorCard : SideCard
    {
        protected InspectorCard(UiContext ui, Tone tone) : base(tone, () => ui.Selection.Clear())
        {
            Ui = ui;
            Tools.Add(ui.Tips.On(Small("eye", () => ui.Visit(Subject)), T("Show me"), T("Takes the camera there.")));
        }

        protected UiContext Ui { get; }

        /// <summary>What it is about; null when it has nothing to show.</summary>
        protected abstract object Subject { get; }

        /// <summary>Takes up the selection if it is of this card's kind; says whether it did.</summary>
        public abstract bool Take(Selection selection);

        /// <summary>Brings the figures up to date.</summary>
        public abstract void Refresh();

        protected static PuffButton Small(string icon, Action click) => new PuffButton(Palette.Snow, click, 12f, 4f).Size(38f, 40f).Margin(right: 7f).Holding(new Icon(icon, 23f, Palette.Ink));

        /// <summary>A line with words on the left and a switch on the right.</summary>
        protected static VisualElement SwitchRow(Label words, Switch knob) => new Plate(PlateLook.Ice, 13f).Class("row switchrow").With(words, Kit.Spring(), knob);
    }
}
