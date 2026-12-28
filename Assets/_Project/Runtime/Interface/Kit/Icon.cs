using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>One of the interface's white icons (Interface/Icons), in any color and size. Names are those of the files.</summary>
    public sealed class Icon : VisualElement
    {
        string _name;

        public Icon(string name, float size, Color? tint = null)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("icon");
            this.Size(size, size);
            Show(name);
            Tint(tint ?? Color.white);
        }

        public string Name => _name;

        public Icon Show(string name)
        {
            if (_name == name) return this;
            if (_name != null) RemoveFromClassList("icon--" + _name);
            _name = name;
            AddToClassList("icon--" + name);
            return this;
        }

        public Icon Tint(Color color)
        {
            style.unityBackgroundImageTintColor = color;
            return this;
        }
    }

    /// <summary>An icon on a round or square badge of one tone.</summary>
    public sealed class Badge : VisualElement
    {
        readonly Icon _icon;
        readonly float _radius;
        readonly bool _light;
        Tone _tone;

        /// <param name="light">A white badge with the icon in the tone's color, for colored grounds.</param>
        public Badge(string icon, Tone tone, float size = 40f, float radius = 12f, bool light = false)
        {
            pickingMode = PickingMode.Ignore;
            _tone = tone;
            _radius = radius;
            _light = light;
            AddToClassList("center");
            this.Size(size, size);
            Add(_icon = new Icon(icon, size * (light ? 0.76f : 0.66f), light ? tone.Dark : tone.On));
            generateVisualContent += c =>
            {
                var all = new Rect(0f, 0f, layout.width, layout.height);
                if (_light) Paint.Fill(c.painter2D, new Rect(all.x, all.y + 2.5f, all.width, all.height), _radius, _tone.Lip.Fade(0.45f));
                Paint.Fill(c.painter2D, all, _radius, _light ? Color.white : _tone.Light, _light ? Palette.Hex(0xEAF2FB) : _tone.Dark);
            };
        }

        public Badge Show(string icon, Tone tone)
        {
            _icon.Show(icon).Tint(_light ? tone.Dark : tone.On);
            if (_tone == tone) return this;
            _tone = tone;
            MarkDirtyRepaint();
            return this;
        }
    }
}
