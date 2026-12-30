using System;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Something to ask before it is done, because it cannot be taken back, or because a word of the player's is needed for it.</summary>
    public sealed class Question
    {
        public string Icon, Title, Text, Yes;
        public string No = T("Keep it");
        public Tone Tone = Palette.Red;
        public Action Do;

        /// <summary>A third answer, for what is neither yes nor no, and what it does.</summary>
        public string Other;

        public Tone OtherTone = Palette.Red;
        public Action DoOther;

        /// <summary>Not null: the player writes something, beginning with this. It is given to <see cref="DoWith"/> instead of <see cref="Do"/>.</summary>
        public string Write;

        /// <summary>What is wrong with the words, or null.</summary>
        public Func<string, string> Wrong;

        public Action<string> DoWith;
    }

    /// <summary>Asks a <see cref="Question"/> in the middle of the screen; nothing else can be clicked until it is answered.</summary>
    public sealed class QuestionBox : VisualElement
    {
        readonly Plate _plate;
        readonly Badge _badge;
        readonly Label _title, _text, _wrong;
        readonly TextField _words;
        readonly VisualElement _buttons;
        PuffButton _yes;
        Question _question;
        int _askedAt;

        public QuestionBox()
        {
            this.Class("veil center");
            pickingMode = PickingMode.Position;
            _badge = new Badge("info", Palette.Red, 72f, 36f);
            _title = Kit.Text("", "wrap middle question__title");
            _text = Kit.Text("", "wrap middle soft question__text");
            _words = Typing.Watch(new TextField { maxLength = 80, tripleClickSelectsLine = true }.Class("field menu__name question__words"), Yes, Close);
            _words.RegisterValueChangedCallback(e => Check());
            _wrong = Kit.Text("", "middle small soft question__wrong");
            _buttons = Kit.Row().Class("center").Margin(top: 22f);
            _plate = new Plate(PlateLook.Snow, 24f, true, 17).Class("question pop").Solid();
            Add(_plate.With(_badge, _title, _text, _words, _wrong, _buttons));
            this.Show(false);
        }

        public bool IsOpen => _question != null;

        public void Ask(Question question)
        {
            _question = question;
            _askedAt = Time.frameCount;
            this.Sound(Cue.Question);
            panel?.focusController?.focusedElement?.Blur(); // Enter answers now, and does not press again what is behind this
            _badge.Show(question.Icon ?? "info", question.Tone);
            _title.text = question.Title;
            _text.text = question.Text ?? "";
            _text.Show(!string.IsNullOrEmpty(question.Text));
            _buttons.Clear();
            _buttons.Add(Kit.Push(Palette.Snow, null, question.No, Close, 50f).Class("question__button"));
            if (question.Other != null) _buttons.With(Kit.Gap(12f), Kit.Push(question.OtherTone, null, question.Other, () => Answer(question.DoOther), 50f).Class("question__button"));
            _yes = Kit.Push(question.Tone, null, question.Yes, Yes, 50f).Class("question__button");
            _buttons.With(Kit.Gap(12f), _yes);
            _plate.EnableInClassList("question--wide", question.Other != null);
            bool writes = question.Write != null;
            _words.Show(writes);
            _wrong.Show(writes);
            if (writes)
            {
                _words.SetValueWithoutNotify(question.Write);
                Check();
                _words.schedule.Execute(() =>
                {
                    _words.Focus();
                    _words.SelectAll();
                });
            }

            this.Show(true);
            BringToFront();
            _plate.RemoveFromClassList("pop--in");
            schedule.Execute(() => _plate.AddToClassList("pop--in"));
        }

        /// <summary>Enter without a button chosen: the answer that does something, unless it takes something away.</summary>
        public void Enter()
        {
            if (_question != null && _question.Write == null && _question.Tone != Palette.Red && Time.frameCount > _askedAt) Yes(); // not with the key press that asked it
        }

        void Yes()
        {
            var question = _question;
            if (question == null || _yes.Blocked != null) return;
            string words = _words.value.Trim();
            Answer(question.Write != null ? () => question.DoWith(words) : question.Do);
        }

        void Answer(Action act)
        {
            Close();
            act();
        }

        void Check()
        {
            string wrong = _question?.Wrong?.Invoke(_words.value.Trim());
            _yes.Blocked = wrong;
            _wrong.text = wrong ?? " ";
        }

        public void Close()
        {
            if (IsOpen) this.Sound(Cue.Close);
            _question = null;
            _plate.RemoveFromClassList("pop--in");
            this.Show(false);
        }
    }
}
