using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ChairliftCo.Core.Languages;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The interface's lettering: a friendly rounded sans in a demi-bold for reading and a heavy cut for titles and numbers, made
    /// at start from fonts installed on the player's computer, so the game ships none. Set on the root; bold text gets the heavy cut.
    /// Chinese signs come from the computer's own Chinese fonts behind them, in a lighter and a heavier cut too (D128). Unity says once of
    /// each that it cannot load its face: it looks before it is told the file. It can.
    /// Made once and kept while the game runs: the text engine remembers materials by the name of their font, so a font made anew
    /// after starting over would be drawn with the material of the one that is gone.
    /// </summary>
    public static class UiFonts
    {
        static readonly (string Family, string Style)[] Reading = { ("Avenir Next", "Demi Bold"), ("Segoe UI", "Semibold"), ("Nunito", "SemiBold"), ("Noto Sans", "SemiBold"), ("Arial", "Regular"), ("Liberation Sans", "Regular") };
        static readonly (string Family, string Style)[] Heavy = { ("Avenir Next", "Heavy"), ("Segoe UI", "Black"), ("Nunito", "ExtraBold"), ("Noto Sans", "Black"), ("Arial", "Bold"), ("Liberation Sans", "Bold") };

        /// <summary>
        /// Chinese fonts by file, since many are only found that way: of macOS, of Windows and of Linux. For reading one of the weight of the letters and
        /// digits that stand between the signs.
        /// </summary>
        static readonly (string File, string Family, string Style)[] ChineseReading =
        {
            ("STHeiti Medium.ttc", "Heiti SC", "Medium"), ("Hiragino Sans GB.ttc", "Hiragino Sans GB", "W3"),
            ("msyh.ttc", "Microsoft YaHei", "Regular"), ("msyh.ttf", "Microsoft YaHei", "Regular"), ("Deng.ttf", "DengXian", "Regular"), ("simhei.ttf", "SimHei", "Regular"),
            ("NotoSansCJK-Medium.ttc", "Noto Sans CJK SC", "Medium"), ("NotoSansCJK-Regular.ttc", "Noto Sans CJK SC", "Regular"), ("wqy-microhei.ttc", "WenQuanYi Micro Hei", "Regular"),
        };

        static readonly (string File, string Family, string Style)[] ChineseHeavy =
        {
            ("Hiragino Sans GB.ttc", "Hiragino Sans GB", "W6"), ("STHeiti Medium.ttc", "Heiti SC", "Medium"),
            ("msyhbd.ttc", "Microsoft YaHei", "Bold"), ("msyhbd.ttf", "Microsoft YaHei", "Bold"), ("Dengb.ttf", "DengXian", "Bold"), ("simhei.ttf", "SimHei", "Regular"),
            ("NotoSansCJK-Bold.ttc", "Noto Sans CJK SC", "Bold"), ("wqy-microhei.ttc", "WenQuanYi Micro Hei", "Regular"),
        };

        /// <summary>A Chinese sign is drawn from one of this size, with a tenth of it as air around for its soft edge: small enough for a thousand on one or two sheets, large enough for a line of text and for a heading.</summary>
        const int ReadingSize = 48, HeavySize = 60, Sheet = 2048;

        /// <summary>No file of fonts has more cuts in it.</summary>
        const int MostFaces = 40;

        /// <summary>What bold text asks for, 700, in the engine's table of weights.</summary>
        const int Bold = 7;

        /// <summary>The Chinese signs that bold text has in the heavy cut.</summary>
        static readonly HashSet<char> s_learnt = new HashSet<char>();

        static FontAsset s_reading, s_heavy, s_heavyChinese;

        /// <summary>The font for reading and, behind it, the Chinese one; null before the first interface is up or where the computer has none.</summary>
        public static FontAsset ForReading => s_reading;
        public static FontAsset ForChinese { get; private set; }

        /// <summary>Whether bold text has this Chinese sign in the heavy cut.</summary>
        public static bool Knows(char sign) => s_learnt.Contains(sign);

        /// <param name="root">Of an interface that is on a panel already.</param>
        public static void ApplyTo(VisualElement root)
        {
            if (s_reading == null) Make();
            root.EnableInClassList("ui--chinese", Speech.IsChinese);
            if (s_reading == null) return;
            root.style.unityFontDefinition = new FontDefinition { fontAsset = s_reading };
            Learn(root, Speech.IsChinese ? LanguageSettings.Signs + Chinese.Signs() : LanguageSettings.Signs);
        }

        static void Make()
        {
            s_reading = First(Reading);
            s_heavy = First(Heavy);
            if (s_reading == null) return;
            if (s_heavy != null) s_reading.fontWeightTable[Bold].regularTypeface = s_heavy;
            string[] files;
            try
            {
                files = Font.GetPathsToOSFonts();
            }
            catch (Exception)
            {
                return; // the text engine still asks the computer itself for signs it does not know
            }

            Behind(s_reading, ForChinese = First(ChineseReading, files, ReadingSize));
            if (s_heavy == null) return;
            Behind(s_heavy, s_heavyChinese = First(ChineseHeavy, files, HeavySize));
            if (s_heavyChinese != null) s_heavyChinese.fontWeightTable[Bold].regularTypeface = s_heavyChinese;
        }

        /// <summary>
        /// Puts a Chinese font behind another, which then has its signs too. It gets the other's room above and below the line, so that a line is as high
        /// and stands where it does whether there are signs, letters or both in it.
        /// </summary>
        static void Behind(FontAsset font, FontAsset chinese)
        {
            if (chinese == null) return;
            FaceInfo from = font.faceInfo, to = chinese.faceInfo;
            float scale = to.pointSize * to.scale / (from.pointSize * from.scale);
            to.ascentLine = from.ascentLine * scale;
            to.descentLine = from.descentLine * scale;
            to.lineHeight = from.lineHeight * scale;
            chinese.faceInfo = to;
            (font.fallbackFontAssetTable ??= new List<FontAsset>()).Insert(0, chinese);
        }

        /// <summary>
        /// Gives bold text the heavy cut of the Chinese signs in these words. One that was not learnt is taken from the font for reading and thickened,
        /// which is not as clear; the game's own texts are learnt at once, and what a player types as it is typed.
        /// <para>
        /// The text engine finds the heavy cut of a sign through the font for reading only once the heavy font itself was asked for it. That is done here,
        /// with words that nobody sees.
        /// </para>
        /// </summary>
        public static void Learn(VisualElement on, string words)
        {
            if (s_heavyChinese == null || string.IsNullOrEmpty(words) || on.panel == null) return;
            var fresh = new StringBuilder();
            foreach (char c in words)
                if (c > '\u2E7F' && s_learnt.Add(c)) fresh.Append(c);
            if (fresh.Length == 0) return;
            string signs = fresh.ToString();
            // All at once is much faster than one by one, and no window waits for them when it is first opened.
            s_heavyChinese.TryAddCharacters(signs);
            ForChinese?.TryAddCharacters(signs);
            var unseen = new Label { style = { unityFontDefinition = new FontDefinition { fontAsset = s_heavy }, unityFontStyleAndWeight = FontStyle.Bold, fontSize = 12f, position = Position.Absolute, visibility = Visibility.Hidden } };
            on.Add(unseen);
            unseen.MeasureTextSize(signs, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
            unseen.RemoveFromHierarchy();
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

        static FontAsset First((string File, string Family, string Style)[] choices, string[] files, int size)
        {
            foreach (var (file, family, style) in choices)
            {
                foreach (string path in files)
                {
                    if (!string.Equals(Path.GetFileName(path), file, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        int face = FaceOf(path, family, style, size);
                        var asset = face < 0 ? null : FontAsset.CreateFontAsset(path, face, size, size / 10, GlyphRenderMode.SDFAA, Sheet, Sheet);
                        if (asset == null) continue;
                        asset.name = family + " " + style + " " + size;
                        return asset;
                    }
                    catch (Exception)
                    {
                        // It cannot be read: the next one is tried.
                    }
                }
            }

            return null;
        }

        /// <summary>Which of the cuts in a file it is, or −1.</summary>
        static int FaceOf(string path, string family, string style, int size)
        {
            for (int face = 0; face < MostFaces && FontEngine.LoadFontFace(path, size, face) == FontEngineError.Success; face++)
            {
                var info = FontEngine.GetFaceInfo();
                if (info.familyName == family && info.styleName == style) return face;
            }

            return -1;
        }
    }
}
