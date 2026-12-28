using System;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The interface's lettering: a friendly rounded sans in a demi-bold for reading and a heavy cut for titles and numbers, made
    /// at start from fonts installed on the player's computer, so the game ships none. Set on the root; bold text gets the heavy cut.
    /// Made once and kept while the game runs: the text engine remembers materials by the name of their font, so a font made anew
    /// after starting over would be drawn with the material of the one that is gone.
    /// </summary>
    public static class UiFonts
    {
        static readonly (string Family, string Style)[] Reading = { ("Avenir Next", "Demi Bold"), ("Segoe UI", "Semibold"), ("Nunito", "SemiBold"), ("Noto Sans", "SemiBold"), ("Arial", "Regular"), ("Liberation Sans", "Regular") };
        static readonly (string Family, string Style)[] Heavy = { ("Avenir Next", "Heavy"), ("Segoe UI", "Black"), ("Nunito", "ExtraBold"), ("Noto Sans", "Black"), ("Arial", "Bold"), ("Liberation Sans", "Bold") };

        static FontAsset s_reading, s_heavy;

        public static void ApplyTo(VisualElement root)
        {
            if (s_reading == null) s_reading = First(Reading);
            if (s_heavy == null) s_heavy = First(Heavy);
            if (s_reading == null) return;
            if (s_heavy != null && s_reading.fontWeightTable != null && s_reading.fontWeightTable.Length > 7)
                s_reading.fontWeightTable[7].regularTypeface = s_heavy; // 700: what bold text asks for
            root.style.unityFontDefinition = new FontDefinition { fontAsset = s_reading };
        }

        static FontAsset First((string Family, string Style)[] choices)
        {
            foreach (var (family, style) in choices)
            {
                try
                {
                    var asset = FontAsset.CreateFontAsset(family, style, 90);
                    if (asset == null) continue;
                    asset.name = family + " " + style;
                    return asset;
                }
                catch (Exception)
                {
                    // Not installed here: the next one is tried.
                }
            }

            return null;
        }
    }
}
