using System;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The interface's button: a thick toy button that lifts under the pointer and sinks when pressed. A button that cannot be used
    /// now stays there, pale, and says why when pointed at or clicked.
    /// </summary>
    public sealed class PuffButton : Button, IIdleButton
    {
        readonly VisualElement _face, _shine;
        readonly float _radius, _lip;
        readonly Action _click;
        Tone _tone;
        bool _selected;
        string _blocked;

        public PuffButton(Tone tone, Action click, float radius = 14f, float lip = 5f)
        {
            _tone = tone;
            _radius = radius;
            _lip = lip;
            _click = click;
            focusable = false;
            ClearClassList();
            AddToClassList("puff");
            _face = new VisualElement { pickingMode = PickingMode.Ignore }.Class("puff__face");
            _face.style.marginBottom = lip;
            _shine = new VisualElement { pickingMode = PickingMode.Ignore }.Class("puff__shine");
            hierarchy.Add(_face);
            generateVisualContent += DrawLip;
            _face.generateVisualContent += DrawFace;
            _shine.generateVisualContent += c => Paint.Fill(c.painter2D, new Rect(0f, 0f, _shine.layout.width, _shine.layout.height), _radius, new Color(1f, 1f, 1f, 0.2f)); // one color: gradients are drawn without their transparency
            _face.Add(_shine);
            hierarchy.Add(new VisualElement { pickingMode = PickingMode.Ignore }.Class("puff__ring")); // of the keyboard, see KeyWalk
            clicked += Press;
        }

        /// <summary>Where the icon and text go; they move with the button's face.</summary>
        public VisualElement Face => _face;

        /// <summary>What it sounds like; null when that is for what it does to say.</summary>
        public Cue? Voice { get; set; } = Cue.Click;

        /// <summary>Raised when the player clicks while <see cref="Blocked"/> says why it cannot be used.</summary>
        public event Action<PuffButton> Refused;

        public Tone Tone
        {
            get => _tone;
            set { if (_tone != value) { _tone = value; Redraw(); } }
        }

        /// <summary>Its panel or choice is the one showing.</summary>
        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                EnableInClassList("puff--on", value);
                Redraw();
            }
        }

        /// <summary>Why it cannot be used now; null when it can.</summary>
        public string Blocked
        {
            get => _blocked;
            set
            {
                if (_blocked == value) return;
                bool was = _blocked != null;
                _blocked = value;
                if (was == (value != null)) return;
                EnableInClassList("puff--off", value != null);
                Redraw();
            }
        }

        bool IIdleButton.Idle => _blocked != null;

        public PuffButton Holding(params VisualElement[] children)
        {
            foreach (var child in children) _face.Add(child);
            return this;
        }

        void Press()
        {
            if (_blocked != null)
            {
                this.Sound(Cue.Denied);
                Refused?.Invoke(this);
                return;
            }

            if (Voice.HasValue) this.Sound(Voice.Value);
            _click?.Invoke();
        }

        void Redraw()
        {
            MarkDirtyRepaint();
            _face.MarkDirtyRepaint();
        }

        Color Shade(Color c) => _blocked == null ? c : Color.Lerp(Palette.Hex(0xB9C7D8), c, 0.22f);

        void DrawLip(MeshGenerationContext c)
        {
            var r = new Rect(0f, 0f, layout.width, layout.height);
            if (r.width < 4f || r.height < 4f) return;
            var p = c.painter2D;
            Paint.Shadow(p, new Rect(r.x + 1f, r.y + _lip, r.width - 2f, r.height - _lip), _radius, 5f, 2.5f, _blocked == null ? 0.34f : 0.16f);
            Paint.Fill(p, new Rect(r.x, r.y + _lip, r.width, r.height - _lip), _radius, Shade(_tone.Lip));
        }

        void DrawFace(MeshGenerationContext c)
        {
            var r = new Rect(0f, 0f, _face.layout.width, _face.layout.height);
            if (r.width < 4f || r.height < 4f) return;
            var p = c.painter2D;
            Paint.Fill(p, r, _radius, Shade(_tone.Light), Shade(_tone.Dark));
            Paint.Fill(p, new Rect(r.x + 1.5f, r.y + 2.5f, r.width - 3f, r.height - 4f), _radius - 1.5f, Shade(Color.Lerp(_tone.Light, _tone.Main, 0.55f)), Shade(Color.Lerp(_tone.Main, _tone.Dark, 0.55f)));
            Paint.Facets(c, new Rect(r.x + 1.5f, r.y + 1.5f, r.width - 3f, r.height - 3f), _radius - 1.5f, 46f, 11 + Mathf.RoundToInt(r.width), _blocked == null ? 0.17f : 0.05f);
            if (_selected) Paint.Ring(p, r, _radius, 3.5f, Color.white);
        }
    }
}
