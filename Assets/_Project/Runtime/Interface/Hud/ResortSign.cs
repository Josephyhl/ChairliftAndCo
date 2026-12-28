using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The resort's timber sign, hanging at the top left with snow on it: its name and its stars.</summary>
    public sealed class ResortSign : VisualElement
    {
        const float Rope = 26f, Board = 66f, Small = 40f, Between = 12f, Inset = 30f;

        readonly UiContext _ui;
        readonly Icon[] _stars = new Icon[5];
        int _shown = -1;

        public ResortSign(UiContext ui)
        {
            _ui = ui;
            this.Class("sign");
            generateVisualContent += Draw;
            var name = Kit.Text("Chairlift & Co.", "sign__name").At(left: 0f, right: 0f, top: Rope).Tall(Board);
            var stars = Kit.Box("row center").At(left: Inset, right: Inset, top: Rope + Board + Between).Tall(Small);
            for (int i = 0; i < _stars.Length; i++) stars.Add(_stars[i] = new Icon("star", 26f).Margin(left: 3f, right: 3f));
            this.With(name, stars);
            ui.Tips.On(stars, () => ("Resort rating", Kit.Of("Reputation {0:0} of 100. Happy guests tell their friends.", _ui.Business.Reputation.Score)));
        }

        public void Refresh()
        {
            int stars = Mathf.Clamp(Mathf.RoundToInt((float)_ui.Business.Reputation.Score / 20f), 0, 5);
            if (stars == _shown) return;
            _shown = stars;
            for (int i = 0; i < _stars.Length; i++) _stars[i].Tint(i < stars ? Palette.Hex(0xFFD35C) : new Color(0.16f, 0.08f, 0.03f, 0.45f));
        }

        void Draw(MeshGenerationContext c)
        {
            float w = layout.width;
            var p = c.painter2D;
            var rope = Palette.Hex(0xE9D3A8);
            foreach (float x in new[] { 44f, w - 44f })
            {
                Paint.Line(p, new Vector2(x + 1.5f, -4f), new Vector2(x + 1.5f, Rope + 8f), 6f, new Color(0.05f, 0.08f, 0.16f, 0.3f));
                Paint.Line(p, new Vector2(x, -4f), new Vector2(x, Rope + 8f), 5f, Palette.Hex(0x8E6A3C));
                Paint.Line(p, new Vector2(x - 0.8f, -4f), new Vector2(x - 0.8f, Rope + 8f), 2.6f, rope);
                Paint.Line(p, new Vector2(x, Rope + Board - 6f), new Vector2(x, Rope + Board + Between + 8f), 5f, Palette.Hex(0x8E6A3C));
                Paint.Line(p, new Vector2(x - 0.8f, Rope + Board - 6f), new Vector2(x - 0.8f, Rope + Board + Between + 8f), 2.6f, rope);
            }

            Plank(p, new Rect(Inset, Rope + Board + Between, w - 2f * Inset, Small), 9f, 3, 1);
            Plank(p, new Rect(0f, Rope, w, Board), 12f, 9, 2);
            Paint.SnowCap(p, 8f, w - 8f, Rope + 1f, 14, 1.05f);
            Paint.SnowCap(p, Inset + 6f, w - Inset - 6f, Rope + Board + Between + 1f, 5, 0.62f);
        }

        /// <summary>Boards side by side with a darker edge, grain and nails.</summary>
        static void Plank(Painter2D p, Rect r, float radius, int seed, int boards)
        {
            Paint.Shadow(p, r, radius, 10f, 5f, 0.4f);
            Paint.Fill(p, new Rect(r.x, r.y + 4f, r.width, r.height), radius, Palette.Timber.Lip);
            Paint.Fill(p, r, radius, Palette.Timber.Light, Palette.Timber.Dark);
            for (int b = 0; b < boards; b++)
            {
                float top = r.y + r.height * b / boards, height = r.height / boards;
                if (b > 0)
                {
                    Paint.Line(p, new Vector2(r.xMin + 3f, top), new Vector2(r.xMax - 3f, top), 2.5f, Palette.Timber.Lip.Fade(0.8f), LineCap.Butt);
                    Paint.Line(p, new Vector2(r.xMin + 3f, top + 2f), new Vector2(r.xMax - 3f, top + 2f), 1.4f, new Color(1f, 0.9f, 0.7f, 0.35f), LineCap.Butt);
                }

                for (int g = 0; g < 7; g++)
                {
                    float x = r.x + 14f + (r.width - 90f) * Paint.Noise(seed, b, g, 1), y = top + 6f + (height - 12f) * Paint.Noise(seed, b, g, 2), length = 26f + 60f * Paint.Noise(seed, b, g, 3);
                    Paint.Line(p, new Vector2(x, y), new Vector2(Mathf.Min(r.xMax - 10f, x + length), y), 1.6f, Palette.Timber.Lip.Fade(0.26f));
                }

                foreach (float x in new[] { r.xMin + 13f, r.xMax - 13f })
                {
                    Paint.Disc(p, new Vector2(x, top + height * 0.5f + 1f), 3.6f, new Color(0f, 0f, 0f, 0.35f));
                    Paint.Disc(p, new Vector2(x, top + height * 0.5f), 3.2f, Palette.Hex(0xC9D3DE));
                    Paint.Disc(p, new Vector2(x - 0.8f, top + height * 0.5f - 0.8f), 1.2f, Color.white);
                }
            }

            Paint.Ring(p, r, radius, 2f, new Color(1f, 0.86f, 0.62f, 0.4f));
        }
    }
}
