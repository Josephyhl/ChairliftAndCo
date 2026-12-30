using System;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Saves the running game (12B.6): under a new name, or in place of one of the player's own saves of this company.</summary>
    public sealed class SaveGameWindow : Window
    {
        readonly UiContext _ui;
        readonly SaveShelf _shelf;
        readonly SavePictures _pictures;
        readonly GamePicture _camera;
        readonly Action _close;
        readonly TextField _name;
        readonly Label _wrong, _replaces, _last;
        readonly SaveList _list;
        readonly ListRow _new;
        readonly SaveCard _card;
        readonly PuffButton _save;
        readonly IVisualElementScheduledItem _reading;
        Texture2D _now;
        SaveTask _task;
        bool _asNew = true;

        public SaveGameWindow(UiContext ui, GamePicture camera, Action close) : base("save", T("Save Game"), Palette.Blue, 1180f, 780f, close)
        {
            _ui = ui;
            _camera = camera;
            _close = close;
            _shelf = new SaveShelf(ui) { Kind = SaveKind.Manual, OnlyOf = () => ui.Campaign.Current?.CompanyId };
            _pictures = new SavePictures(ui.Campaign);
            _name = new TextField { maxLength = 2 * NewCompany.LongestName, tripleClickSelectsLine = true }.Class("field menu__name");
            Typing.Watch(_name, Save);
            _name.RegisterValueChangedCallback(e => Refresh());
            _wrong = Kit.Text("", "soft small save__wrong");
            _new = new ListRow(() => Choose(null), new Badge("plus", Palette.Green, 48f, 15f), Kit.Column(Kit.Text(T("New save"), "bold save__name"), Kit.Text(T("The ones you have stay as they are."), "soft small")).Class("save__what").Margin(left: 16f)).Class("save__row");
            _replaces = Kit.Text(T("OR IN PLACE OF ONE YOU HAVE"), "caps page__heading").Margin(top: 12f);
            _list = new SaveList(_pictures);
            _card = new SaveCard(ui, null, _pictures);
            var left = Kit.Column(Kit.Text(T("NAME"), "caps page__heading"), _name, _wrong, _new, _replaces, _list).Grow().Margin(right: 18f);
            left.style.flexBasis = 0f;
            var both = Kit.Row(left, _card).Class("stretch").Grow();
            both.style.flexBasis = 0f;
            _last = Kit.Text("", "soft wrap menu__summary");
            _save = Kit.Push(Palette.Green, "save", T("Save"), Save, 54f).Class("menu__foot");
            ui.Tips.On(_save, () => (null, null)); // only why it cannot be used
            Body.With(both, Kit.Row(Kit.Push(Palette.Snow, "left", T("Back"), close, 54f).Class("menu__foot"), _last, _save).Class("menu__footrow"));
            _shelf.Changed += Fill;
            _reading = schedule.Execute(_pictures.Step).Every(0);
            _reading.Pause();
        }

        public override void Open()
        {
            if (IsOpen) return;
            _ui.Campaign.SavesChanged += _shelf.Settle;
            _reading.Resume();
            _asNew = true;
            _now = _camera.Take();
            _name.SetValueWithoutNotify(SaveWords.GameDate(_ui.Campaign.Current));
            _shelf.Settle();
            base.Open();
            _name.schedule.Execute(() =>
            {
                _name.Focus();
                _name.SelectAll();
            });
        }

        public override void Close()
        {
            if (!IsOpen) return;
            _ui.Campaign.SavesChanged -= _shelf.Settle;
            _reading.Pause();
            base.Close();
            _pictures.Dispose();
            if (_now != null) UnityEngine.Object.Destroy(_now);
            _now = null;
        }

        /// <summary>Which save is made: a new one with null.</summary>
        void Choose(SaveSummary save)
        {
            _asNew = save == null;
            if (save != null) _shelf.Choose(save.Id);
            Refresh();
        }

        void Fill()
        {
            _list.Fill(_shelf.Listed(), false, Choose);
            _replaces.Show(_list.Count > 0);
            _asNew |= _list.Count == 0;
            Refresh();
        }

        public override void Refresh()
        {
            if (!IsOpen || _ui.Campaign.Current is not SaveSummary now) return;
            var old = _asNew ? null : _shelf.Chosen;
            string name = _name.value.Trim();
            _new.EnableInClassList("listrow--on", old == null);
            _list.Mark(old?.Id);
            _name.SetEnabled(old == null);
            string wrong = old == null ? NewCompany.ProblemWithName(name, "save") : null;
            _wrong.text = old != null ? T("It keeps the name it has: {0}", SaveWords.NameOf(old)) : wrong ?? " ";
            if (old != null) _card.Show(old);
            else _card.Show(now, name.Length > 0 ? name : T("New save"), _now);
            _save.Say(old != null ? T("Replace it") : T("Save"));
            _save.Tone = old != null ? Palette.Amber : Palette.Green;
            _save.Blocked = _task is { IsDone: false } ? SaveWords.Doing(SaveTaskKind.Save) : wrong;
            _last.text = _task is { IsDone: false } ? SaveWords.Doing(SaveTaskKind.Save) : SaveWords.Last(Departure.LastOf(_ui.Campaign));
        }

        void Save()
        {
            if (_save.Blocked != null || !IsOpen) return;
            if (_asNew)
            {
                Follow(_ui.Campaign.Save(_name.value.Trim()));
                return;
            }

            var old = _shelf.Chosen;
            _ui.Ask(new Question
            {
                Icon = "save", Title = T("Replace “{0}”?", SaveWords.NameOf(old)), Text = T("It holds {0}, saved {1}. The game as it is now takes its place.", SaveWords.GameDate(old), SaveWords.Ago(old.SavedAtUtc, DateTime.UtcNow)),
                Yes = T("Replace it"), Do = () => Follow(_ui.Campaign.Overwrite(old.Id)),
            });
        }

        /// <summary>Stays until the save is known to be there; what came of it is said by whoever hears of every save.</summary>
        void Follow(SaveTask task)
        {
            _task = task;
            Refresh();
            task.Finished += t =>
            {
                if (t.Succeeded) this.Sound(Cue.Save);
                _ui.Say(SaveWords.Done(t), t.Succeeded ? ToastKind.Good : ToastKind.Bad);
                if (t.Succeeded && IsOpen) _close();
                else Refresh();
            };
        }
    }
}
