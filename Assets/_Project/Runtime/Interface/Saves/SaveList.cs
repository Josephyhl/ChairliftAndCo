using System;
using System.Collections.Generic;
using ChairliftCo.Core.Saves;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Saves under each other, by company where there is more than one kind of list to keep apart. Pictures are read only for the rows that can be seen.</summary>
    public sealed class SaveList : ScrollView
    {
        readonly SavePictures _pictures;
        readonly List<SaveRow> _rows = new List<SaveRow>();
        string _marked;
        SaveRow _sought;

        public SaveList(SavePictures pictures) : base(ScrollViewMode.Vertical)
        {
            _pictures = pictures;
            horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            this.Class("list save__list");
            verticalScroller.valueChanged += v => ShowPictures();
            contentViewport.RegisterCallback<GeometryChangedEvent>(e => ShowPictures());
            contentContainer.RegisterCallback<GeometryChangedEvent>(e => ShowPictures());
        }

        public int Count => _rows.Count;

        /// <param name="named">With the company over its saves.</param>
        public void Fill(List<(string Company, List<SaveSummary> Saves)> groups, bool named, Action<SaveSummary> choose, Action<SaveSummary> twice = null)
        {
            Clear();
            _rows.Clear();
            foreach (var (company, saves) in groups)
            {
                if (named) Add(Kit.Text(company, "caps page__heading save__company"));
                foreach (var save in saves)
                {
                    var row = new SaveRow(save, () => choose(save), twice == null ? (Action)null : () => twice(save));
                    row.RegisterCallback<GeometryChangedEvent>(e => // as soon as it has its place
                    {
                        ShowPicture(row);
                        if (row == _sought) schedule.Execute(Reach); // the scrollbar knows the new length by then
                    });
                    _rows.Add(row);
                    Add(row);
                }
            }
        }

        /// <summary>Marks the chosen one, and brings it into view when it is another than before.</summary>
        public void Mark(string id)
        {
            foreach (var row in _rows) row.On = row.Save.Id == id;
            if (_marked == id) return;
            _marked = id;
            _sought = _rows.Find(r => r.Save.Id == id);
            if (_sought != null && _sought.layout.height > 0f) Reach();
        }

        void Reach()
        {
            if (_sought != null && _rows.Contains(_sought)) ScrollTo(_sought);
            _sought = null;
        }

        /// <summary>Asks for the pictures of the rows that can be seen.</summary>
        public void ShowPictures()
        {
            foreach (var row in _rows) ShowPicture(row);
        }

        void ShowPicture(SaveRow row)
        {
            if (row.worldBound.Overlaps(contentViewport.worldBound)) _pictures.Show(row.Picture, row.Save);
        }
    }
}
