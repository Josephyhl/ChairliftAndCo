using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>One color of the interface as a toy button needs it: lit from above, with a darker lip below.</summary>
    public sealed class Tone
    {
        public readonly Color Light, Main, Dark, Lip;

        /// <summary>Text and icons on it.</summary>
        public readonly Color On;

        public Tone(int light, int main, int dark, int lip, int on = 0xFFFFFF)
        {
            Light = Palette.Hex(light);
            Main = Palette.Hex(main);
            Dark = Palette.Hex(dark);
            Lip = Palette.Hex(lip);
            On = Palette.Hex(on);
        }
    }

    /// <summary>
    /// The interface's colors (D96): snow-white panels, deep-blue night plates and one bright color for each part of the game,
    /// taken from the world they stand for — lift machinery amber, piste-marker blue, chalet coral, spruce green.
    /// </summary>
    public static class Palette
    {
        public static readonly Color Ink = Hex(0x1B2E4B), SoftInk = Hex(0x526A8A), FaintInk = Hex(0x8CA2BD);
        public static readonly Color SnowTop = Hex(0xFBFDFF), SnowBottom = Hex(0xE6F0FA), SnowLine = Hex(0xCFE0F0), IceCard = Hex(0xE3EEF9), White = Color.white;
        public static readonly Color NightTop = Hex(0x274673), NightBottom = Hex(0x172B4C), NightLine = Hex(0x3F659B), NightWell = Hex(0x0F1F3A), NightText = Hex(0xA9C1DE);

        /// <summary>For words and figures on light panels: deep enough to be read when they are small (about 4.5 to 1). An icon that warns is <see cref="Amber"/>.</summary>
        public static readonly Color Good = Hex(0x15803F), Warn = Hex(0xAD5C00), Bad = Hex(0xC62C33);

        /// <summary>The same on night plates.</summary>
        public static readonly Color GoodOnNight = Hex(0x6FE3A1), WarnOnNight = Hex(0xFFC45C), BadOnNight = Hex(0xFF8F8F);

        public static readonly Tone Amber = new Tone(0xFFC04A, 0xFF9F1C, 0xF28705, 0xB35A00);
        public static readonly Tone Blue = new Tone(0x69BCFF, 0x2F9BFF, 0x1C7FE6, 0x0E4C9C);
        public static readonly Tone Ice = new Tone(0x93DAFB, 0x53BDEE, 0x2F9FD6, 0x12638F);
        public static readonly Tone Coral = new Tone(0xFF9580, 0xFF6B57, 0xEB4F3A, 0xA3301F);
        public static readonly Tone Green = new Tone(0x6FDD9C, 0x3FC380, 0x2AA864, 0x14693B);
        public static readonly Tone Teal = new Tone(0x5BDCD3, 0x22B8B0, 0x149C94, 0x0B605B);
        public static readonly Tone Gold = new Tone(0xFFDB70, 0xFFC23C, 0xF3A712, 0xA96900);
        public static readonly Tone Purple = new Tone(0xB29AFF, 0x8E6BFF, 0x7450EC, 0x452AA0);
        public static readonly Tone Slate = new Tone(0xA3B4CA, 0x7C8FA8, 0x667992, 0x3B4A5E);
        public static readonly Tone Red = new Tone(0xFF8388, 0xE5484D, 0xCF353B, 0x861A20);
        public static readonly Tone Snow = new Tone(0xFFFFFF, 0xF3F8FD, 0xE2ECF7, 0xA6BBD3, 0x1B2E4B);
        public static readonly Tone Night = new Tone(0x3E6396, 0x2B4C7C, 0x223F6A, 0x0C1930);
        public static readonly Tone Timber = new Tone(0xD29A5C, 0xB67A40, 0x9A6231, 0x5C3617);

        public static Color Hex(int rgb, float alpha = 1f) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);

        public static Color Fade(this Color c, float alpha) => new Color(c.r, c.g, c.b, alpha);

        /// <summary>Red through amber to green for a share of 0–1, as text on a light panel.</summary>
        public static Color Mood(float share) => share < 0.4f ? Bad : share < 0.62f ? Warn : Good;

        /// <summary>The same as text on a night plate.</summary>
        public static Color MoodOnNight(float share) => share < 0.4f ? BadOnNight : share < 0.62f ? WarnOnNight : GoodOnNight;
    }
}
