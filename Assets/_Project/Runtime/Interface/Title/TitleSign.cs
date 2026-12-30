using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>The game's name at the top left of the title: the resort's timber sign, larger, on ropes from above, with snow on it.</summary>
    public sealed class TitleSign : VisualElement
    {
        const float Rope = 40f, Board = 104f;

        public TitleSign()
        {
            pickingMode = PickingMode.Ignore;
            this.Class("title__sign");
            generateVisualContent += Draw;
            Add(Kit.Text(T("Chairlift & Co."), "sign__name title__name").At(left: 0f, right: 0f, top: Rope).Tall(Board));
        }

        void Draw(MeshGenerationContext c)
        {
            float w = layout.width;
            if (!(w > 0f)) return;
            var p = c.painter2D;
            Timber.Rope(p, 58f, -4f, Rope + 8f, true);
            Timber.Rope(p, w - 58f, -4f, Rope + 8f, true);
            Timber.Plank(p, new Rect(0f, Rope, w, Board), 15f, 9, 3);
            Paint.SnowCap(p, 10f, w - 10f, Rope + 1f, 14, 1.25f);
        }
    }
}
