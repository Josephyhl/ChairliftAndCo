using System;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The pointer's pictures (A14): one for each <see cref="PointerLook"/> in a row, drawn larger than any screen needs and made
    /// smaller here for the one at hand. Drawn by <c>tools/pointer/draw.sh</c>.
    /// </summary>
    public sealed class PointerArt
    {
        /// <summary>Side of a picture in points, the measure of the desktop: on a Retina screen there are two pixels to one.</summary>
        public const int Points = 40;

        /// <summary>The place in each picture that points, from its top left corner in points.</summary>
        static readonly Vector2[] HotSpots = { new Vector2(5f, 5f), new Vector2(15f, 5f), new Vector2(20f, 19f), new Vector2(20f, 20f), new Vector2(20f, 20f) };

        readonly Color32[] _strip;
        readonly int _side;

        /// <param name="strip">As many squares in a row as there are looks; it has to be readable.</param>
        public PointerArt(Texture2D strip)
        {
            if (strip == null) throw new ArgumentNullException(nameof(strip));
            if (strip.width != strip.height * Looks) throw new ArgumentException($"The pointer's strip has to hold {Looks} squares, not {strip.width} by {strip.height} pixels.", nameof(strip));
            _side = strip.height;
            _strip = strip.GetPixels32();
        }

        public static int Looks => HotSpots.Length;

        public static Vector2 HotSpot(PointerLook look) => HotSpots[(int)look];

        /// <summary>One picture, <paramref name="side"/> pixels wide and high, the bottom row first as textures have it. The caller destroys it.</summary>
        public Texture2D Picture(PointerLook look, int side)
        {
            var picture = new Texture2D(side, side, TextureFormat.RGBA32, false) { name = "Pointer " + look, hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            picture.SetPixels32(Pixels(look, side));
            picture.Apply(false);
            return picture;
        }

        /// <summary>Every pixel is the average of all that it covers in the large picture, so thin lines get paler but never vanish.</summary>
        public Color32[] Pixels(PointerLook look, int side)
        {
            if (side < 1 || side > _side) throw new ArgumentOutOfRangeException(nameof(side), side, $"1 to {_side} pixels");
            var pixels = new Color32[side * side];
            double share = _side / (double)side;
            int left = (int)look * _side, width = _side * Looks;
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                double x0 = x * share, x1 = x0 + share, y0 = y * share, y1 = y0 + share, r = 0, g = 0, b = 0, a = 0;
                for (int v = (int)y0; v < _side && v < y1 - 1e-9; v++)
                {
                    double high = Math.Min(y1, v + 1) - Math.Max(y0, v);
                    for (int u = (int)x0; u < _side && u < x1 - 1e-9; u++)
                    {
                        var c = _strip[v * width + left + u];
                        double part = c.a * high * (Math.Min(x1, u + 1) - Math.Max(x0, u)); // what cannot be seen has no say in the color
                        r += c.r * part;
                        g += c.g * part;
                        b += c.b * part;
                        a += part;
                    }
                }

                if (a > 0.0) pixels[y * side + x] = new Color32(Round(r / a), Round(g / a), Round(b / a), Round(a / (share * share)));
            }

            return pixels;
        }

        static byte Round(double value) => (byte)Math.Min(255, (int)(value + 0.5));
    }
}
