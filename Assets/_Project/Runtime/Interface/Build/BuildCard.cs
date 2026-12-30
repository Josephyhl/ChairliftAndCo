using System;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>A choice in the build panel: a picture, a name, what it does and what it costs.</summary>
    public sealed class BuildCard : Button
    {
        readonly VisualElement _picture;
        readonly Label _price, _name;
        readonly VisualElement _tag;
        readonly Tone _tone;
        bool _selected;

        public BuildCard(Tone tone, string name, VisualElement details, Action choose)
        {
            _tone = tone;
            focusable = false;
            ClearClassList();
            this.Class("card");
            _picture = Kit.Box("card__picture");
            _price = Kit.Text("", "card__price");
            _tag = Kit.Box("card__tag", _price);
            _picture.Add(_tag);
            _name = Kit.Text(name, "card__name");
            hierarchy.Add(_picture);
            hierarchy.Add(_name);
            if (details != null) hierarchy.Add(details);
            generateVisualContent += Draw;
            clicked += () =>
            {
                this.Sound(Cue.Choose);
                choose();
            };
            Price(null, true);
        }

        /// <summary>Where the picture is; anything can be drawn on it.</summary>
        public VisualElement Picture => _picture;

        public void Show(Texture2D picture)
        {
            if (picture != null && _picture.style.backgroundImage.value.texture != picture) _picture.style.backgroundImage = new StyleBackground(picture);
        }

        /// <summary>The price on the picture, red when the cash does not cover it; none when null.</summary>
        public void Price(string text, bool affordable)
        {
            _tag.Show(!string.IsNullOrEmpty(text));
            _price.text = text ?? "";
            _price.style.color = affordable ? Color.white : Palette.BadOnNight;
        }

        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                EnableInClassList("card--on", value);
                MarkDirtyRepaint();
            }
        }

        void Draw(MeshGenerationContext c)
        {
            var p = c.painter2D;
            var r = new Rect(0f, 0f, layout.width, layout.height);
            Paint.Shadow(p, r, 14f, 5f, 3f, 0.22f);
            Paint.Fill(p, new Rect(r.x, r.y + 3f, r.width, r.height), 14f, _selected ? _tone.Lip : Palette.Hex(0xB9CDE2));
            Paint.Fill(p, r, 14f, Color.white, Palette.Hex(0xF1F7FD));
            if (_selected) Paint.Ring(p, r, 14f, 4f, _tone.Main);
        }
    }
}
