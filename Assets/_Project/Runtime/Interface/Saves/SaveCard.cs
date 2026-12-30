using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>All that is known of one save, and what can be done with it besides loading it.</summary>
    public sealed class SaveCard : Plate
    {
        readonly SavePictures _pictures;
        readonly SaveShelf _shelf;
        readonly SavePicture _picture;
        readonly Tag _kind;
        readonly Label _name, _company, _when, _saved, _trouble;
        readonly Line _cash, _loans, _mood, _level, _winters, _played;
        readonly VisualElement _facts, _note;
        readonly PuffButton _rename, _export, _delete;

        /// <param name="shelf">Whose chosen save it shows, with the buttons for it; without one it only shows.</param>
        public SaveCard(UiContext ui, SaveShelf shelf, SavePictures pictures) : base(PlateLook.Card, 16f)
        {
            _pictures = pictures;
            _shelf = shelf;
            this.Class("save__card");
            _picture = new SavePicture(74f).Class("save__big");
            _kind = new Tag("", Palette.Blue).Class("save__kind");
            _picture.Add(_kind);
            _name = Kit.Text("", "bold save__title");
            _company = Kit.Text("", "save__name");
            _when = Kit.Text("", "soft save__name");
            _saved = Kit.Text("", "soft small save__saved");
            _facts = Kit.Row(
                Kit.Column(_cash = new Line(T("Cash")), _loans = new Line(T("Loans")), _mood = new Line(T("Guests' mood"))).Class("save__facts"),
                Kit.Column(_level = new Line(T("Difficulty")), _winters = new Line(T("Winters finished")), _played = new Line(T("Played"))).Class("save__facts save__facts--right"));
            _trouble = Kit.Text("", "wrap note__text");
            _note = Kit.Box("note save__trouble", new Icon("warning", 24f, Palette.Amber.Dark), _trouble);
            this.With(_picture, Kit.Column(_name, _company, _when, _facts, _note, _saved).Class("save__text"), Kit.Spring());
            if (shelf == null) return;
            _rename = Kit.Push(Palette.Snow, "pencil", T("Rename"), shelf.Rename).Grow();
            _export = Kit.Push(Palette.Snow, "door", T("Export"), shelf.Export).Grow();
            _delete = Kit.Push(Palette.Snow, "trash", T("Delete"), shelf.Delete).Grow();
            ui.Tips.On(_rename, T("Rename"));
            ui.Tips.On(_export, () => (T("Export"), _export.Blocked == null ? T("Writes this save to a file you can take to another computer.") : null));
            ui.Tips.On(_delete, T("Delete"));
            Add(Kit.Row(_rename, Kit.Gap(9f), _export, Kit.Gap(9f), _delete));
        }

        /// <summary>The running game, as it would be saved now.</summary>
        public void Show(SaveSummary now, string name, Texture2D picture)
        {
            Tell(now);
            _name.text = name;
            _picture.Key = null;
            _picture.Show(picture);
            _kind.Show(false);
            _saved.text = T("This is how it is now.");
        }

        public void Show(SaveSummary save)
        {
            if (save == null) return;
            _pictures.Show(_picture, save);
            _kind.Show(!string.IsNullOrWhiteSpace(save.ResortName));
            Tell(save);
        }

        void Tell(SaveSummary save)
        {
            _kind.Set(SaveWords.Kind(save.Kind), SaveWords.ToneOf(save.Kind));
            _name.text = SaveWords.NameOf(save);
            bool known = !string.IsNullOrWhiteSpace(save.ResortName);
            _company.text = known ? T("{0}, {1}|names", SaveWords.Company(save), save.ResortName) : SaveWords.Company(save);
            _when.text = known && !string.IsNullOrWhiteSpace(save.RegionName) ? T("{0}, {1} · {2}|a place in the world, a date", T(save.RegionName), T(save.WorldName), SaveWords.GameTime(save)) : "";
            _facts.Show(known && save.Condition != SaveCondition.Damaged);
            _cash.Set(SaveWords.Cash(save), save.CashCents < 0 && !save.UnlimitedCash ? Palette.Bad : Palette.Ink);
            _loans.Set(SaveWords.Loans(save));
            _mood.Set(SaveWords.Mood(save), double.IsNaN(save.Satisfaction) ? Palette.SoftInk : Palette.Mood((float)save.Satisfaction / 100f));
            _level.Set(T(DifficultyPreset.Of(save.Difficulty).Name));
            _winters.Set(Kit.Number(save.SeasonsCompleted));
            _played.Set(SaveWords.Played(save.PlaytimeSeconds));
            string trouble = SaveWords.Trouble(save);
            _note.Show(trouble != null);
            _trouble.text = trouble ?? "";
            _saved.text = string.IsNullOrEmpty(save.GameVersion) ? T("Saved {0}", SaveWords.When(save.SavedAtUtc)) : T("Saved {0} · version {1}", SaveWords.When(save.SavedAtUtc), save.GameVersion);
            if (_shelf == null) return;
            _rename.Blocked = _shelf.Doing ?? (save.Condition == SaveCondition.Good ? null : T("Only a save that can be loaded can be renamed."));
            _export.Blocked = _shelf.Doing ?? (save.Condition == SaveCondition.Good ? null : T("Only a save that can be loaded can be exported."));
            _delete.Blocked = _shelf.Doing;
        }
    }
}
