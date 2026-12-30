using System;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Audio;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>A save in a list: its picture, its name, where it was in the game and when it was made.</summary>
    public sealed class SaveRow : Button
    {
        public SaveRow(SaveSummary save, Action choose, Action twice = null)
        {
            Save = save;
            focusable = false;
            ClearClassList();
            this.Class("listrow save__row");
            Picture = new SavePicture(30f).Class("save__thumb");
            string at = SaveWords.GameDate(save);
            string mark = SaveWords.Mark(save.Condition);
            var kind = Kit.Row(new Icon(SaveWords.IconOf(save.Kind), 17f, Palette.SoftInk).Margin(right: 6f), Kit.Text(SaveWords.Kind(save.Kind), "soft small"));
            hierarchy.Add(Picture);
            hierarchy.Add(Kit.Column(Kit.Text(SaveWords.NameOf(save), "bold save__name"), Kit.Text(string.IsNullOrWhiteSpace(save.ResortName) ? T("Nothing more is known of it") : save.ResortName + (at.Length > 0 ? " · " + at : ""), "soft small save__name")).Class("save__what"));
            hierarchy.Add(Kit.Column(mark != null ? new Tag(mark, save.Condition == SaveCondition.Damaged ? Palette.Red : Palette.Amber) : kind, Kit.Text(SaveWords.Ago(save.SavedAtUtc, DateTime.UtcNow), "soft small").Margin(top: 3f)).Class("save__when"));
            void Choose()
            {
                this.Sound(Cue.Choose);
                choose();
            }

            clicked += Choose;
            RegisterCallback<FocusInEvent>(e => Choose()); // the keys choose as they walk
            if (twice == null) return;
            RegisterCallback<ClickEvent>(e =>
            {
                if (e.clickCount == 2) twice();
            });
        }

        public SaveSummary Save { get; }
        public SavePicture Picture { get; }

        public bool On { set => EnableInClassList("listrow--on", value); }
    }

    /// <summary>One or two words on a colored ground.</summary>
    public sealed class Tag : VisualElement
    {
        readonly Label _text;

        public Tag(string text, Tone tone)
        {
            pickingMode = PickingMode.Ignore;
            this.Class("tag");
            _text = Kit.Text("", "bold small");
            Add(_text);
            Set(text, tone);
        }

        public Tag Set(string text, Tone tone)
        {
            _text.text = text;
            _text.style.color = tone.Lip;
            style.backgroundColor = UnityEngine.Color.Lerp(tone.Light, UnityEngine.Color.white, 0.62f);
            return this;
        }
    }
}
