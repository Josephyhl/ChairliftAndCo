using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Saves;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    public enum SaveOrder
    {
        Recent,
        Name,
        Progress,
    }

    /// <summary>
    /// What the save browser is looking at, and what can be done with it: which saves, in which order, the chosen one, and the one thing that is
    /// being done. It asks before anything is lost and tells how everything ended.
    /// </summary>
    public sealed class SaveShelf
    {
        readonly UiContext _ui;
        SaveTask _task;
        SaveKind? _kind;
        SaveOrder _order;
        string _chosen;

        public SaveShelf(UiContext ui) => _ui = ui;

        /// <summary>The list, the choice or what is under way is different now.</summary>
        public event Action Changed;

        ICampaign Campaign => _ui.Campaign;

        /// <summary>Only saves of this kind; null for all.</summary>
        public SaveKind? Kind
        {
            get => _kind;
            set
            {
                _kind = value;
                Settle();
            }
        }

        /// <summary>Only the saves of this company; nothing for all.</summary>
        public Func<string> OnlyOf { get; set; }

        public SaveOrder Order
        {
            get => _order;
            set
            {
                _order = value;
                Changed?.Invoke();
            }
        }

        /// <summary>The save the buttons are about, or null.</summary>
        public SaveSummary Chosen { get; private set; }

        /// <summary>What is being done now ("Deleting…"), or null.</summary>
        public string Doing => _task is { IsDone: false } ? SaveWords.Doing(_task.Kind) : null;

        public void Choose(string id)
        {
            if (_chosen == id && Chosen != null) return;
            _chosen = id;
            Settle();
        }

        /// <summary>Looks at the saves again; the choice stays as long as it is there, then goes to the one that took its place. The first choice is one that can be loaded.</summary>
        public void Settle()
        {
            var list = Listed().SelectMany(g => g.Saves).ToList();
            int before = Chosen != null ? _places.IndexOf(Chosen.Id) : -1;
            Chosen = list.Find(s => s.Id == _chosen) ?? (list.Count == 0 ? null : before >= 0 ? list[Math.Min(before, list.Count - 1)] : list.Find(s => s.Condition == SaveCondition.Good) ?? list[0]);
            _chosen = Chosen?.Id;
            _places = list.Select(s => s.Id).ToList();
            Changed?.Invoke();
        }

        List<string> _places = new List<string>();

        /// <summary>The saves to show, by company. The companies stand in the order of the first of their saves, what cannot be read at all at the end.</summary>
        public List<(string Company, List<SaveSummary> Saves)> Listed()
        {
            string company = OnlyOf?.Invoke();
            var saves = Campaign.Saves.Where(s => (_kind == null || s.Kind == _kind) && (company == null || s.CompanyId == company));
            var names = StringComparer.CurrentCultureIgnoreCase;
            saves = _order == SaveOrder.Name ? saves.OrderBy(s => SaveWords.Company(s), names).ThenBy(s => s.Name, names)
                : _order == SaveOrder.Progress ? saves.OrderByDescending(s => s.Day).ThenByDescending(s => s.GameTime)
                : saves.OrderByDescending(s => s.SavedAtUtc);
            return saves.GroupBy(s => s.CompanyId ?? "").OrderBy(g => string.IsNullOrWhiteSpace(g.First().CompanyName)).Select(g => (SaveWords.Company(g.First()), g.ToList())).ToList();
        }

        public void Rename()
        {
            var save = Chosen;
            _ui.Ask(new Question
            {
                Icon = "pencil", Tone = Palette.Blue, Title = T("Rename this save"), Write = SaveWords.NameOf(save), Yes = T("Rename"), No = T("Cancel"),
                Wrong = name => NewCompany.ProblemWithName(name, "save"), DoWith = name =>
                {
                    if (name != SaveWords.NameOf(save)) Follow(Campaign.Rename(save.Id, name));
                },
            });
        }

        public void Delete()
        {
            var save = Chosen;
            _ui.Ask(new Question
            {
                Icon = "trash", Title = T("Delete “{0}”?", SaveWords.NameOf(save)),
                Text = T("{0}, saved {1}. A deleted save cannot be brought back.", SaveWords.Company(save), SaveWords.When(save.SavedAtUtc)),
                Yes = T("Delete it"), Do = () => Follow(Campaign.Delete(save.Id)),
            });
        }

        public void Export() => Follow(Campaign.Export(Chosen.Id));
        public void Recover() => Follow(Campaign.Recover(Chosen.Id));

        /// <summary>Brings a file in and chooses what came of it.</summary>
        public void Import(string path, Action done = null)
        {
            if (Doing != null) return; // a double click
            Follow(Campaign.Import(path), t =>
            {
                _kind = null;
                Choose(t.Save.Id);
                done?.Invoke();
            });
        }

        /// <summary>Waits for a task, says how it ended, and goes on with <paramref name="then"/> when it ended well.</summary>
        void Follow(SaveTask task, Action<SaveTask> then = null)
        {
            _task = task;
            task.Finished += t =>
            {
                _ui.Say(SaveWords.Done(t), t.Succeeded ? ToastKind.Good : ToastKind.Bad);
                if (t.Succeeded) then?.Invoke(t);
                Settle();
            };
            if (!task.IsDone) Changed?.Invoke();
        }
    }
}
