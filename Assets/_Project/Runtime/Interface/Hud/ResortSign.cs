using System;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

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
            string resort = ui.Campaign?.Current?.ResortName;
            var name = Kit.Text(string.IsNullOrWhiteSpace(resort) ? T("Chairlift & Co.") : resort, "sign__name").At(left: 0f, right: 0f, top: Rope).Tall(Board);
            var stars = Kit.Box("row center").At(left: Inset, right: Inset, top: Rope + Board + Between).Tall(Small);
            for (int i = 0; i < _stars.Length; i++) stars.Add(_stars[i] = new Icon("star", 26f).Margin(left: 3f, right: 3f));
            if (name.text.Length > 15) name.Class(name.text.Length > 24 ? "sign__name--longest" : "sign__name--long");
            this.With(name, stars);
            ui.Tips.On(stars, () => (T("Resort rating"), T("Reputation {0:0} of 100. Happy guests tell their friends.", _ui.Business.Reputation.Score)));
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
            foreach (float x in new[] { 44f, w - 44f })
            {
                Timber.Rope(p, x, -4f, Rope + 8f, true);
                Timber.Rope(p, x, Rope + Board - 6f, Rope + Board + Between + 8f);
            }

            Timber.Plank(p, new Rect(Inset, Rope + Board + Between, w - 2f * Inset, Small), 9f, 3, 1);
            Timber.Plank(p, new Rect(0f, Rope, w, Board), 12f, 9, 2);
            Paint.SnowCap(p, 8f, w - 8f, Rope + 1f, 14, 1.05f);
            Paint.SnowCap(p, Inset + 6f, w - Inset - 6f, Rope + Board + Between + 1f, 5, 0.62f);
        }
    }
}
