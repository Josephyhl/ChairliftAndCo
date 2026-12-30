using ChairliftCo.Core.Saves;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>A small plate that says the game is being saved, and for a moment that it is. Whoever does not look for it need not notice.</summary>
    public sealed class SaveSign : Plate
    {
        const long StaysMilliseconds = 1600;

        readonly Icon _icon;
        readonly Label _text;
        SaveTask _task;

        public SaveSign() : base(PlateLook.Night, 15f, false, 5)
        {
            pickingMode = PickingMode.Ignore;
            this.Class("savesign pop");
            this.With(_icon = new Icon("save", 21f), _text = Kit.Text("", "night small"));
            this.Show(false);
        }

        /// <summary>Follows a save to its end. One that failed is for a louder voice.</summary>
        public void Follow(SaveTask task)
        {
            _task = task;
            Say("save", SaveWords.Doing(SaveTaskKind.Save));
            this.Show(true);
            schedule.Execute(() => EnableInClassList("pop--in", _task != null));
            task.Finished += t =>
            {
                if (_task != t) return; // another one has begun
                if (!t.Succeeded)
                {
                    Hide();
                    return;
                }

                Say("check", T("Saved"));
                schedule.Execute(() =>
                {
                    if (_task == t) Hide();
                }).StartingIn(StaysMilliseconds);
            };
        }

        void Say(string icon, string text)
        {
            _icon.Show(icon);
            _text.text = text;
        }

        void Hide()
        {
            _task = null;
            RemoveFromClassList("pop--in");
            schedule.Execute(() => this.Show(_task != null)).StartingIn(200);
        }
    }
}
