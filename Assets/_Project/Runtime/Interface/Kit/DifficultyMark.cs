using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>A trail's rating as on the signs along it: green circle, blue square, black diamond, two diamonds.</summary>
    public sealed class DifficultyMark : VisualElement
    {
        DifficultyLevel? _level;

        public DifficultyMark(float size, DifficultyLevel? level = null)
        {
            pickingMode = PickingMode.Ignore;
            this.Size(size, size);
            _level = level;
            generateVisualContent += Draw;
        }

        public DifficultyMark Set(DifficultyLevel? level)
        {
            if (_level == level) return this;
            _level = level;
            MarkDirtyRepaint();
            return this;
        }

        public static Color ColorOf(DifficultyLevel level) => level == DifficultyLevel.Green ? Palette.Hex(0x2FB36B) : level == DifficultyLevel.Blue ? Palette.Hex(0x2B86EA) : Palette.Hex(0x1C2430);

        public static string NameOf(DifficultyLevel level) => level == DifficultyLevel.Green ? T("Green · easy") : level == DifficultyLevel.Blue ? T("Blue · medium") : level == DifficultyLevel.Black ? T("Black · hard") : T("Double black · experts");

        void Draw(MeshGenerationContext c)
        {
            float s = Mathf.Min(layout.width, layout.height) / 40f;
            if (s <= 0f) return;
            var p = c.painter2D;
            Vector2 At(float x, float y) => new Vector2(x, y) * s;
            if (_level == null)
            {
                p.strokeColor = Palette.FaintInk;
                p.lineWidth = 3f * s;
                p.BeginPath();
                p.Arc(At(20f, 20f), 15f * s, 0f, 360f);
                p.ClosePath();
                p.Stroke();
                return;
            }

            var color = ColorOf(_level.Value);
            var light = Color.Lerp(color, Color.white, 0.24f);
            switch (_level.Value)
            {
                case DifficultyLevel.Green:
                    Paint.Disc(p, At(20f, 20f), 19f * s, Color.white);
                    p.fillGradient = FillGradient.MakeLinearGradient(light, color, At(0f, 4f), At(0f, 36f));
                    p.BeginPath();
                    p.Arc(At(20f, 20f), 16.4f * s, 0f, 360f);
                    p.ClosePath();
                    p.Fill();
                    break;
                case DifficultyLevel.Blue:
                    Paint.Fill(p, new Rect(2.4f * s, 2.4f * s, 35.2f * s, 35.2f * s), 6f * s, Color.white);
                    Paint.Fill(p, new Rect(5f * s, 5f * s, 30f * s, 30f * s), 4f * s, light, color);
                    break;
                case DifficultyLevel.Black:
                    Diamond(p, At(20f, 20f), 19.6f * s, Color.white);
                    Diamond(p, At(20f, 20f), 16f * s, color);
                    Paint.Polygon(p, new Color(1f, 1f, 1f, 0.14f), At(20f, 4f), At(36f, 20f), At(4f, 20f));
                    break;
                default:
                    foreach (float x in new[] { 11.4f, 28.6f })
                    {
                        Diamond(p, At(x, 20f), 14.6f * s, Color.white);
                        Diamond(p, At(x, 20f), 11.6f * s, color);
                    }

                    break;
            }
        }

        static void Diamond(Painter2D p, Vector2 at, float r, Color color) =>
            Paint.Polygon(p, color, at + new Vector2(0f, -r), at + new Vector2(r, 0f), at + new Vector2(0f, r), at + new Vector2(-r, 0f));
    }
}
