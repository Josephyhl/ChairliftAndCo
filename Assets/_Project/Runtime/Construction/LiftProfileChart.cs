using ChairliftCo.Core.Lifts;
using UnityEngine;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Draws a lift's ground profile into a small texture for the panel (Step 4.2): the ground as a filled
    /// silhouette, the straight line in the status color, the required clearance as a faint band below it,
    /// and red columns where the clearance is short. Lower terminal on the left. Placeholder look.
    /// </summary>
    public static class LiftProfileChart
    {
        static readonly Color Background = new Color(0.08f, 0.09f, 0.11f, 0.85f);
        static readonly Color GroundColor = new Color(0.86f, 0.88f, 0.92f, 1f);
        static readonly Color RequiredColor = new Color(1f, 1f, 1f, 0.18f);
        static readonly Color ShortColor = new Color(0.95f, 0.22f, 0.18f, 0.55f);

        /// <summary>Fills <paramref name="texture"/> (any size) with the profile; <paramref name="lineColor"/> is the line's status color.</summary>
        public static void Draw(Texture2D texture, LiftProfile profile, Color lineColor)
        {
            int w = texture.width, h = texture.height;
            var pixels = new Color[w * h];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Background;
            if (profile != null && profile.Samples.Count >= 2)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (var s in profile.Samples)
                {
                    lo = System.Math.Min(lo, System.Math.Min(s.GroundMeters, s.LineMeters - s.RequiredMeters));
                    hi = System.Math.Max(hi, System.Math.Max(s.GroundMeters, s.LineMeters));
                }

                double pad = System.Math.Max(4.0, (hi - lo) * 0.08);
                lo -= pad;
                hi += pad;
                int Y(double m) => Mathf.Clamp((int)((m - lo) / (hi - lo) * (h - 1)), 0, h - 1);
                int sample = 0;
                for (int x = 0; x < w; x++)
                {
                    double d = profile.LengthMeters * x / (w - 1);
                    while (sample < profile.Samples.Count - 2 && profile.Samples[sample + 1].DistanceMeters < d) sample++;
                    var a = profile.Samples[sample];
                    var b = profile.Samples[sample + 1];
                    double t = b.DistanceMeters > a.DistanceMeters ? (d - a.DistanceMeters) / (b.DistanceMeters - a.DistanceMeters) : 0.0;
                    double ground = a.GroundMeters + (b.GroundMeters - a.GroundMeters) * t;
                    double line = a.LineMeters + (b.LineMeters - a.LineMeters) * t;
                    double required = a.RequiredMeters + (b.RequiredMeters - a.RequiredMeters) * t;
                    bool isShort = a.IsShort || b.IsShort;
                    if (isShort)
                        for (int y = 0; y < h; y++) pixels[y * w + x] = ShortColor;
                    for (int y = Y(line - required); y <= Y(line); y++) pixels[y * w + x] = Blend(pixels[y * w + x], RequiredColor);
                    for (int y = 0; y <= Y(ground); y++) pixels[y * w + x] = GroundColor;
                    int ly = Y(line);
                    for (int y = Mathf.Max(0, ly - 1); y <= Mathf.Min(h - 1, ly + 1); y++) pixels[y * w + x] = lineColor;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false);
        }

        static Color Blend(Color under, Color over) => Color.Lerp(under, new Color(over.r, over.g, over.b, 1f), over.a);
    }
}
