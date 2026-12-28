using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Something to ask before it is done, because it cannot be taken back.</summary>
    public sealed class Question
    {
        public string Icon, Title, Text, Yes;
        public string No = "Keep it";
        public Tone Tone = Palette.Red;
        public Action Do;
    }

    /// <summary>Asks a <see cref="Question"/> in the middle of the screen; nothing else can be clicked until it is answered.</summary>
    public sealed class QuestionBox : VisualElement
    {
        readonly Plate _plate;
        readonly Badge _badge;
        readonly Label _title, _text;
        readonly VisualElement _buttons;
        Question _question;

        public QuestionBox()
        {
            this.Class("veil center");
            pickingMode = PickingMode.Position;
            _badge = new Badge("info", Palette.Red, 72f, 36f);
            _title = Kit.Text("", "wrap middle question__title");
            _text = Kit.Text("", "wrap middle soft question__text");
            _buttons = Kit.Row().Class("center").Margin(top: 22f);
            _plate = new Plate(PlateLook.Snow, 24f, true, 17).Class("question pop").Solid();
            Add(_plate.With(_badge, _title, _text, _buttons));
            this.Show(false);
        }

        public bool IsOpen => _question != null;

        public void Ask(Question question)
        {
            _question = question;
            _badge.Show(question.Icon ?? "info", question.Tone);
            _title.text = question.Title;
            _text.text = question.Text ?? "";
            _text.Show(!string.IsNullOrEmpty(question.Text));
            _buttons.Clear();
            _buttons.With(Kit.Push(Palette.Snow, null, question.No, Close, 50f).Class("question__button"), Kit.Gap(12f), Kit.Push(question.Tone, null, question.Yes, () =>
            {
                Close();
                question.Do();
            }, 50f).Class("question__button"));
            this.Show(true);
            BringToFront();
            _plate.RemoveFromClassList("pop--in");
            schedule.Execute(() => _plate.AddToClassList("pop--in"));
        }

        public void Close()
        {
            _question = null;
            _plate.RemoveFromClassList("pop--in");
            this.Show(false);
        }
    }
}
