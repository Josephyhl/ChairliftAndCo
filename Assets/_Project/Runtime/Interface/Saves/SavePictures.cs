using System;
using System.Collections.Generic;
using ChairliftCo.Core.Saves;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Where the picture of a save is shown: the mountain's sign until it is there, or when there is none.</summary>
    public sealed class SavePicture : VisualElement
    {
        readonly Icon _none;

        public SavePicture(float icon)
        {
            pickingMode = PickingMode.Ignore;
            this.Class("save__picture center");
            _none = new Icon("resort", icon, Palette.White);
            Add(_none);
        }

        /// <summary>The picture that belongs here; one that comes later for something else is not taken.</summary>
        public string Key { get; set; }

        public void Show(Texture2D picture)
        {
            _none.Show(picture == null);
            style.backgroundImage = picture != null ? new StyleBackground(picture) : StyleKeyword.Null;
        }
    }

    /// <summary>
    /// The pictures of the saves that are looked at (12B.7): read when they are first seen, one a frame, and the latest few dozen kept.
    /// </summary>
    public sealed class SavePictures : IDisposable
    {
        const int Most = 24;

        readonly ICampaign _campaign;
        readonly Dictionary<string, Texture2D> _kept = new Dictionary<string, Texture2D>();
        readonly List<string> _order = new List<string>(); // the last used at the end
        readonly HashSet<SavePicture> _places = new HashSet<SavePicture>(); // where one of them shows
        readonly List<(SavePicture Place, SaveSummary Save)> _wanted = new List<(SavePicture, SaveSummary)>();

        public SavePictures(ICampaign campaign) => _campaign = campaign;

        public int Kept => _kept.Count;

        /// <summary>A save that was made again has a new picture under its old id.</summary>
        static string KeyOf(SaveSummary save) => save.Id + "|" + save.SavedAtUtc.Ticks;

        public void Show(SavePicture place, SaveSummary save)
        {
            string key = save != null && save.HasPicture ? KeyOf(save) : null;
            if (place.Key == key && key != null) return;
            place.Key = key;
            if (key != null && _kept.TryGetValue(key, out var picture))
            {
                Used(key);
                _places.Add(place);
                place.Show(picture);
                return;
            }

            place.Show(null);
            if (key != null) _wanted.Add((place, save));
        }

        /// <summary>Reads the next one that is still wanted; once a frame while a list of saves shows.</summary>
        public void Step()
        {
            while (_wanted.Count > 0)
            {
                var (place, save) = _wanted[0];
                _wanted.RemoveAt(0);
                string key = KeyOf(save);
                if (place.Key != key || place.panel == null) continue;
                bool read = !_kept.TryGetValue(key, out var picture);
                if (read) picture = Read(save);
                if (picture != null)
                {
                    if (read) Keep(key, picture);
                    _places.Add(place);
                    place.Show(picture);
                }

                if (read) return;
            }
        }

        Texture2D Read(SaveSummary save)
        {
            byte[] bytes = _campaign.PictureOf(save.Id);
            if (bytes == null) return null;
            var picture = new Texture2D(2, 2, TextureFormat.RGB24, false) { name = "Picture of a save", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            if (picture.LoadImage(bytes, true)) return picture;
            UnityEngine.Object.Destroy(picture);
            return null;
        }

        void Keep(string key, Texture2D picture)
        {
            _kept[key] = picture;
            _order.Add(key);
            if (_order.Count <= Most) return;
            string oldest = _order[0];
            _order.RemoveAt(0);
            _places.RemoveWhere(place => place.Key == oldest && Emptied(place));
            UnityEngine.Object.Destroy(_kept[oldest]);
            _kept.Remove(oldest);
        }

        /// <summary>A place whose picture is given back asks for it again when it is next seen.</summary>
        static bool Emptied(SavePicture place)
        {
            place.Key = null;
            place.Show(null);
            return true;
        }

        void Used(string key)
        {
            _order.Remove(key);
            _order.Add(key);
        }

        /// <summary>Gives the memory back; what is shown is read again when it is asked for.</summary>
        public void Dispose()
        {
            foreach (var place in _places) Emptied(place);
            _places.Clear();
            foreach (var wanted in _wanted) wanted.Place.Key = null;
            foreach (var picture in _kept.Values) UnityEngine.Object.Destroy(picture);
            _kept.Clear();
            _order.Clear();
            _wanted.Clear();
        }
    }
}
