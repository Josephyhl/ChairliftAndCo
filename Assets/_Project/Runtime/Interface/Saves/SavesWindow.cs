using System;
using System.Collections.Generic;
using System.IO;
using ChairliftCo.Core.Saves;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// Every saved game (12B.5), in the title and in the game: by company at the left, all about the chosen one at the right. It works with
    /// <see cref="SaveSummary"/> alone; a game is read only when it is loaded, which is the business of whoever opened this window.
    /// </summary>
    public sealed class SavesWindow : Window
    {
        const int Shelf = 0;

        readonly UiContext _ui;
        readonly SaveShelf _shelf;
        readonly SavePictures _pictures;
        readonly PuffButton _main;
        readonly Label _state;
        readonly Action<SaveSummary> _load;
        readonly IVisualElementScheduledItem _reading;

        /// <param name="load">Loads a save; asks first if something would be lost.</param>
        public SavesWindow(UiContext ui, Action<SaveSummary> load, Action close) : this(ui, new SaveShelf(ui), new SavePictures(ui.Campaign), load, close)
        {
        }

        SavesWindow(UiContext ui, SaveShelf shelf, SavePictures pictures, Action<SaveSummary> load, Action close) : this(ui, shelf, pictures, new FilesPage(ui, shelf), load, close)
        {
        }

        SavesWindow(UiContext ui, SaveShelf shelf, SavePictures pictures, FilesPage files, Action<SaveSummary> load, Action close)
            : base("history", "Load Game", Palette.Blue, 1180f, 780f, close, ("Your saves", new ShelfPage(ui, shelf, pictures, load)), ("From a file", files))
        {
            _ui = ui;
            _shelf = shelf;
            _pictures = pictures;
            _load = load;
            _main = Kit.Push(Palette.Green, "play", "Load this game", Act, 54f).Class("menu__foot");
            ui.Tips.On(_main, () => (null, _main.Blocked));
            _state = Kit.Text("", "soft wrap menu__summary");
            Body.Add(Kit.Row(Kit.Push(Palette.Snow, "left", "Back", close, 54f).Class("menu__foot"), _state, _main).Class("menu__footrow"));
            shelf.Changed += Refresh;
            files.Done = () => Turn(Shelf);
            _reading = schedule.Execute(_pictures.Step).Every(0);
            _reading.Pause();
        }

        /// <summary>Opens it with a save chosen.</summary>
        public void Choose(string id) => _shelf.Choose(id);

        public override void Open()
        {
            if (IsOpen) return;
            _ui.Campaign.SavesChanged += _shelf.Settle;
            _reading.Resume();
            _shelf.Settle();
            base.Open();
        }

        public override void Close()
        {
            if (!IsOpen) return;
            _ui.Campaign.SavesChanged -= _shelf.Settle;
            _reading.Pause();
            base.Close();
            _pictures.Dispose();
        }

        void Act()
        {
            var save = _shelf.Chosen;
            if (save == null) return;
            if (save.Condition == SaveCondition.Recoverable) _shelf.Recover();
            else if (save.Condition == SaveCondition.Good) _load(save);
        }

        public override void Refresh()
        {
            if (!IsOpen) return;
            base.Refresh();
            var save = _shelf.Chosen;
            bool recover = save?.Condition == SaveCondition.Recoverable;
            _main.Show(Current == Shelf);
            _main.Say(recover ? "Recover the backup" : "Load this game");
            _main.Tone = recover ? Palette.Amber : Palette.Green;
            _main.Blocked = _shelf.Doing != null ? _shelf.Doing : save == null ? "Choose a save first." : save.Condition == SaveCondition.Damaged || save.Condition == SaveCondition.Newer ? SaveWords.Trouble(save) : null;
            int all = _ui.Campaign.Saves.Count;
            _state.text = _shelf.Doing ?? (_ui.Campaign.ReadingSaves ? "Reading your saves…" : all == 0 ? "" : Kit.Count(all, "save"));
        }

        /// <summary>The list and the chosen save.</summary>
        sealed class ShelfPage : Page
        {
            readonly SaveShelf _shelf;
            readonly SavePictures _pictures;
            readonly Action<SaveSummary> _load;
            readonly ScrollView _list;
            readonly List<SaveRow> _rows = new List<SaveRow>();
            readonly EmptyNote _empty;
            readonly VisualElement _both;
            readonly SaveCard _card;
            readonly Pills _kinds, _orders;
            IReadOnlyList<SaveSummary> _shown;
            (SaveKind?, SaveOrder) _shownAs;

            public ShelfPage(UiContext ui, SaveShelf shelf, SavePictures pictures, Action<SaveSummary> load) : base(ui)
            {
                _shelf = shelf;
                _pictures = pictures;
                _load = load;
                _kinds = new Pills(i => shelf.Kind = i == 0 ? (SaveKind?)null : (SaveKind)(i - 1), "All", "Manual", "Automatic", "Season end").Set(0);
                _orders = new Pills(i => shelf.Order = (SaveOrder)i, "Latest", "Name", "Progress").Set(0);
                _list = List();
                _list.verticalScroller.valueChanged += v => ShowPictures();
                _list.contentViewport.RegisterCallback<GeometryChangedEvent>(e => ShowPictures());
                _empty = new EmptyNote("history", Palette.Blue, "");
                _card = new SaveCard(ui, shelf, pictures);
                _both = Kit.Row(_list.Class("save__list"), _card).Class("stretch").Grow();
                _both.style.flexBasis = 0f;
                this.With(Kit.Row(_kinds, Kit.Spring(), Kit.Text("Sort by", "soft small").Margin(right: 10f), _orders).Margin(bottom: 14f), _both, _empty);
            }

            public override void Refresh()
            {
                _kinds.Set(_shelf.Kind == null ? 0 : (int)_shelf.Kind + 1);
                var saves = Ui.Campaign.Saves;
                if (!Same(saves) || _shownAs != (_shelf.Kind, _shelf.Order)) Fill(saves);
                bool any = _rows.Count > 0, reading = Ui.Campaign.ReadingSaves;
                _both.Show(any);
                _empty.Show(!any);
                if (!any)
                {
                    if (reading) _empty.Say("Reading your saves…", "This takes a moment.");
                    else if (saves.Count == 0) _empty.Say("No saves yet", "A game is saved by itself every morning and evening, and whenever you want in the menu of the game.");
                    else _empty.Say("None of this kind", "There are other saves under “All”.");
                }

                foreach (var row in _rows) row.On = row.Save.Id == _shelf.Chosen?.Id;
                _card.Show(_shelf.Chosen);
            }

            /// <summary>The list is a new one only when something changed; it is made again then and not a few times a second.</summary>
            bool Same(IReadOnlyList<SaveSummary> saves)
            {
                if (_shown == null || _shown.Count != saves.Count) return false;
                for (int i = 0; i < saves.Count; i++)
                    if (!ReferenceEquals(saves[i], _shown[i]) || saves[i].Name != _names[i] || saves[i].Condition != _conditions[i])
                        return false;
                return true;
            }

            readonly List<string> _names = new List<string>();
            readonly List<SaveCondition> _conditions = new List<SaveCondition>();

            void Fill(IReadOnlyList<SaveSummary> saves)
            {
                _shown = saves;
                _shownAs = (_shelf.Kind, _shelf.Order);
                _names.Clear();
                _conditions.Clear();
                foreach (var save in saves)
                {
                    _names.Add(save.Name);
                    _conditions.Add(save.Condition);
                }

                _list.Clear();
                _rows.Clear();
                foreach (var (company, list) in _shelf.Listed())
                {
                    _list.Add(Kit.Row(Heading(company).Class("save__company")));
                    foreach (var save in list)
                    {
                        var row = new SaveRow(save, () => _shelf.Choose(save.Id), () =>
                        {
                            if (save.Condition == SaveCondition.Good && _shelf.Doing == null) _load(save);
                        });
                        _rows.Add(row);
                        _list.Add(row);
                    }
                }

                _list.schedule.Execute(ShowPictures);
            }

            /// <summary>Only what can be seen is read.</summary>
            void ShowPictures()
            {
                var seen = _list.contentViewport.worldBound;
                foreach (var row in _rows)
                    if (row.worldBound.Overlaps(seen)) _pictures.Show(row.Picture, row.Save);
            }
        }

        /// <summary>Games that came from another computer.</summary>
        sealed class FilesPage : Page
        {
            const float LookAgainSeconds = 2f;

            readonly SaveShelf _shelf;
            readonly ScrollView _list;
            readonly EmptyNote _empty;
            string _shown;
            float _looked = float.NegativeInfinity;

            public FilesPage(UiContext ui, SaveShelf shelf) : base(ui)
            {
                _shelf = shelf;
                _list = List();
                _empty = new EmptyNote("door", Palette.Blue, "No game files here", "Put a .chairlift file into this folder and it shows up. An exported save lands here too.");
                this.With(new Plate(PlateLook.Ice, 15f).Class("row save__folder").With(new Icon("info", 28f, Palette.Blue.Main),
                    Kit.Column(Kit.Text("A game from another computer comes as a .chairlift file. It becomes a save of its own and replaces nothing.", "wrap"), Kit.Text(ui.Campaign.SharedFolder, "soft small wrap")).Grow().Margin(left: 14f, right: 14f),
                    Kit.Push(Palette.Snow, null, "Open the folder", OpenFolder)), _list, _empty);
            }

            public Action Done { get; set; }

            void OpenFolder()
            {
                string folder = Ui.Campaign.SharedFolder;
                try
                {
                    Directory.CreateDirectory(folder);
                    Application.OpenURL(new Uri(folder).AbsoluteUri);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    Ui.Say("The folder could not be opened.", ToastKind.Bad);
                }
            }

            public override void Opened() => _looked = float.NegativeInfinity;

            public override void Refresh()
            {
                if (Time.unscaledTime - _looked < LookAgainSeconds) return;
                _looked = Time.unscaledTime;
                var files = Ui.Campaign.FilesToImport();
                string names = string.Join("\n", files);
                if (names == _shown) return;
                _shown = names;
                _list.Clear();
                foreach (string file in files)
                    _list.Add(new ListRow(() => _shelf.Import(file, Done), new Badge("door", Palette.Blue, 42f, 13f).Class("save__file"), Kit.Column(Kit.Text(Path.GetFileNameWithoutExtension(file), "bold save__name"), Kit.Text(About(file), "soft small")).Class("save__what"),
                        Kit.Text("Import", "bold").Ink(Palette.Blue.Dark), new Icon("right", 24f, Palette.Blue.Dark)));
                _list.Show(files.Count > 0);
                _empty.Show(files.Count == 0);
            }

            static string About(string path)
            {
                var file = new FileInfo(path);
                return file.Exists ? "From " + SaveWords.When(file.LastWriteTimeUtc) + " · " + Kit.Of("{0:0.0} MB", file.Length / 1e6) : "";
            }
        }
    }
}
