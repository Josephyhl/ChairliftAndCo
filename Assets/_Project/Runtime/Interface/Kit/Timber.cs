using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What the resort's signs are made of: weathered boards on ropes.</summary>
    public static class Timber
    {
        /// <summary>Boards side by side with a darker edge, grain and nails.</summary>
        public static void Plank(Painter2D p, Rect r, float radius, int seed, int boards)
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

        /// <summary>A rope that hangs straight down.</summary>
        public static void Rope(Painter2D p, float x, float from, float to, bool shadow = false)
        {
            if (shadow) Paint.Line(p, new Vector2(x + 1.5f, from), new Vector2(x + 1.5f, to), 6f, new Color(0.05f, 0.08f, 0.16f, 0.3f));
            Paint.Line(p, new Vector2(x, from), new Vector2(x, to), 5f, Palette.Hex(0x8E6A3C));
            Paint.Line(p, new Vector2(x - 0.8f, from), new Vector2(x - 0.8f, to), 2.6f, Palette.Hex(0xE9D3A8));
        }
    }
}
