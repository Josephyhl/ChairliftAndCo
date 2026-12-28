using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    public enum PlateLook
    {
        /// <summary>Snow-white: windows, cards and everything read at length.</summary>
        Snow,

        /// <summary>Deep blue: what stays on screen over the bright mountain.</summary>
        Night,

        /// <summary>A quiet pale-blue field inside a snow plate.</summary>
        Ice,

        /// <summary>A dark field inside a night plate.</summary>
        Well,

        /// <summary>A plain white card inside a snow plate.</summary>
        Card,
    }

    /// <summary>A panel of the interface: a faceted plate with a soft shadow and, where it lies outdoors, snow on its top edge.</summary>
    public class Plate : VisualElement
    {
        PlateLook _look;
        float _radius;
        bool _snow;
        int _seed;
        Tone _header;
        float _headerHeight;

        public Plate(PlateLook look, float radius = 18f, bool snow = false, int seed = 1)
        {
            _look = look;
            _radius = radius;
            _snow = snow;
            _seed = seed;
            generateVisualContent += Draw;
        }

        public PlateLook Look
        {
            get => _look;
            set { if (_look != value) { _look = value; MarkDirtyRepaint(); } }
        }

        /// <summary>A colored band at the top, as a window or card header.</summary>
        public Plate Header(Tone tone, float height)
        {
            if (_header == tone && _headerHeight == height) return this;
            _header = tone;
            _headerHeight = height;
            MarkDirtyRepaint();
            return this;
        }

        void Draw(MeshGenerationContext c)
        {
            var r = new Rect(0f, 0f, layout.width, layout.height);
            if (r.width < 2f || r.height < 2f) return;
            var p = c.painter2D;
            float radius = Mathf.Min(_radius, Mathf.Min(r.width, r.height) * 0.5f);
            switch (_look)
            {
                case PlateLook.Snow:
                    Paint.Shadow(p, r, radius, Mathf.Clamp(r.height * 0.12f, 9f, 18f), 5f, 0.36f);
                    Paint.Fill(p, r, radius, Palette.SnowTop, Palette.SnowBottom);
                    Paint.Facets(c, r, radius, 118f, _seed, 0.12f);
                    if (_header != null) Head(c, p, r, radius);
                    Paint.Ring(p, r, radius, 2f, new Color(1f, 1f, 1f, 0.95f));
                    break;
                case PlateLook.Night:
                    Paint.Shadow(p, r, radius, Mathf.Clamp(r.height * 0.12f, 8f, 16f), 5f, 0.42f);
                    Paint.Fill(p, r, radius, Palette.NightTop, Palette.NightBottom);
                    Paint.Facets(c, r, radius, 96f, _seed, 0.1f, night: true);
                    if (_header != null) Head(c, p, r, radius);
                    Paint.Ring(p, r, radius, 2f, Palette.NightLine);
                    break;
                case PlateLook.Ice:
                    Paint.Fill(p, r, radius, Palette.IceCard);
                    break;
                case PlateLook.Card:
                    Paint.Fill(p, new Rect(r.x, r.y + 2f, r.width, r.height), radius, new Color(0.35f, 0.52f, 0.72f, 0.28f));
                    Paint.Fill(p, r, radius, Color.white);
                    break;
                case PlateLook.Well:
                    Paint.Fill(p, r, radius, Palette.NightWell);
                    Paint.Line(p, new Vector2(r.xMin + radius, r.yMax - 0.75f), new Vector2(r.xMax - radius, r.yMax - 0.75f), 1.5f, new Color(0.45f, 0.65f, 1f, 0.16f), LineCap.Butt);
                    break;
            }

            if (_snow) Paint.SnowCap(p, r.xMin + radius * 0.35f, r.xMax - radius * 0.35f, r.yMin + 1f, _seed);
        }

        void Head(MeshGenerationContext c, Painter2D p, Rect r, float radius)
        {
            var head = new Rect(r.x, r.y, r.width, _headerHeight);
            p.fillGradient = FillGradient.MakeLinearGradient(_header.Main, _header.Dark, new Vector2(0f, head.yMin), new Vector2(0f, head.yMax));
            Paint.Round(p, head, radius, radius, 0f, 0f);
            p.Fill();
            Paint.Facets(c, head, radius, 0f, 74f, _seed + 7, 0.3f);
            Paint.Line(p, new Vector2(head.xMin + 1f, head.yMax), new Vector2(head.xMax - 1f, head.yMax), 3f, _header.Lip.Fade(0.55f), LineCap.Butt);
        }
    }
}
