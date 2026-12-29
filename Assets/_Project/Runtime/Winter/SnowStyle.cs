using ChairliftCo.Core.Snow;
using UnityEngine;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// Colors and icons of the snow map views (M10 art, 10.9), for whoever draws them: the terrain through <see cref="SnowCoverView"/>
    /// and the interface. Every condition has an icon of its own (Interface/SnowIcons), so that color is never the only sign.
    /// </summary>
    public static class SnowStyle
    {
        public const int Conditions = 7;

        static readonly Color32[] Colors =
        {
            new Color32(0x9B, 0x5D, 0xE5, 255), // powder: purple
            new Color32(0x35, 0xB3, 0x5F, 255), // groomed: green
            new Color32(0x8C, 0x96, 0xA3, 255), // hardpack: gray
            new Color32(0x2F, 0x8F, 0xF0, 255), // icy: blue
            new Color32(0xF5, 0xC8, 0x2E, 255), // slush: yellow
            new Color32(0xE5, 0x48, 0x4D, 255), // thin cover: red
            new Color32(0xF5, 0x8A, 0x2B, 255), // moguls: orange
        };

        static readonly string[] Icons = { "snow-powder", "snow-groomed", "snow-hardpack", "snow-icy", "snow-slush", "snow-thin", "snow-moguls" };
        static readonly string[] Names = { "Powder", "Groomed", "Hardpack", "Icy", "Slush", "Thin Cover", "Moguls" };

        /// <summary>Color of a condition in map views and legends (sRGB).</summary>
        public static Color ColorOf(SnowCondition condition) => Colors[(int)condition];

        /// <summary>Color of an icon or a word on <see cref="ColorOf"/>: white, or dark on the light colors.</summary>
        public static Color InkOf(SnowCondition condition)
        {
            switch (condition)
            {
                case SnowCondition.Groomed:
                case SnowCondition.Hardpack:
                case SnowCondition.Slush:
                case SnowCondition.Moguls: return new Color32(27, 36, 48, 255);
                default: return Color.white;
            }
        }

        /// <summary>Name of the condition's icon: a class <c>icon--name</c> of SnowIcons.uss and the file of that name in Interface/SnowIcons.</summary>
        public static string IconOf(SnowCondition condition) => Icons[(int)condition];

        public static string NameOf(SnowCondition condition) => Names[(int)condition];

        /// <summary>Depth at the deep end of <see cref="DepthColor"/>, cm; anything deeper has the same color.</summary>
        public const float DeepCm = 100f;

        /// <summary>
        /// The depth scale, one hue family from bare ground to deep snow and lighter all the way to the middle and darker again to
        /// the deep end, clearly apart from the seven condition colors.
        /// </summary>
        static readonly (float Cm, Color32 Color)[] Depths =
        {
            (0f, new Color32(0x7A, 0x5A, 0x3C, 255)),
            (10f, new Color32(0xD9, 0xB3, 0x8C, 255)),
            (20f, new Color32(0xF3, 0xEC, 0xDC, 255)),
            (35f, new Color32(0xBF, 0xE6, 0xEA, 255)),
            (55f, new Color32(0x62, 0xB8, 0xD4, 255)),
            (80f, new Color32(0x2B, 0x74, 0xB0, 255)),
            (100f, new Color32(0x1B, 0x3C, 0x7A, 255)),
        };

        /// <summary>Color of a snow depth (sRGB), continuous.</summary>
        public static Color DepthColor(float cm)
        {
            for (int i = 1; i < Depths.Length; i++)
                if (cm <= Depths[i].Cm)
                    return Color.Lerp(Depths[i - 1].Color, Depths[i].Color, Mathf.InverseLerp(Depths[i - 1].Cm, Depths[i].Cm, cm));
            return Depths[Depths.Length - 1].Color;
        }

        /// <summary>The depth scale as a strip of <paramref name="width"/> pixels, for a legend or a shader. The caller destroys it.</summary>
        public static Texture2D CreateDepthRamp(int width = 128)
        {
            var ramp = new Texture2D(width, 1, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = "Snow Depth Ramp", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            for (int x = 0; x < width; x++) ramp.SetPixel(x, 0, DepthColor(DeepCm * x / (width - 1)));
            ramp.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return ramp;
        }
    }
}
