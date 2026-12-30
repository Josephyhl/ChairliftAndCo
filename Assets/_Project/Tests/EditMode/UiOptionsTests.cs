using ChairliftCo.Core.Languages;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The interface (D96) follows the window's size, and neither the window nor the player can make it unreadably small.</summary>
    public class UiOptionsTests
    {
        /// <summary>Pixels a length of the 1920 × 1080 layout gets.</summary>
        static float Drawn(int size, float width, float height) => UiOptions.Factor(size, width, height) * Mathf.Min(width / UiOptions.DrawnWidth, height / UiOptions.DrawnHeight);

        [Test]
        public void Size_FollowsTheWindow_StaysReadable_AndNeverOutgrowsIt()
        {
            Assert.AreEqual(1f, Drawn(100, 1920f, 1080f), 1e-5f);
            Assert.AreEqual(2f, Drawn(100, 3840f, 2160f), 1e-5f);
            Assert.AreEqual(1.2f, Drawn(120, 1920f, 1080f), 1e-5f);
            Assert.AreEqual(1f, Drawn(100, 3440f, 1080f), 1e-5f, "a wide screen shows more of the mountain, not larger buttons");
            foreach (int size in new[] { UiOptions.Smallest, 100, UiOptions.Largest })
            {
                foreach (var (width, height) in new[] { (900f, 510f), (1024f, 768f), (1280f, 720f), (1920f, 1080f) })
                    Assert.GreaterOrEqual(Drawn(size, width, height), UiOptions.LeastScale - 1e-5f, $"{size} % at {width} × {height}");
                foreach (var (width, height) in new[] { (320f, 200f), (640f, 480f), (900f, 510f), (1920f, 1080f), (5120f, 1440f) })
                    Assert.That(UiOptions.Factor(size, width, height), Is.InRange(size / 100f - 1e-5f, UiOptions.Largest / 100f + 1e-5f), $"room for the panels: {size} % at {width} × {height}");
            }

            Assert.AreEqual(1f, UiOptions.Factor(100, 0f, 0f), "no window yet");
        }

        [Test]
        public void Sizes_ComeInTens_WithinTheirLimits()
        {
            Assert.AreEqual((UiOptions.Smallest, UiOptions.Largest, 100, 110), (UiOptions.Clamp(3), UiOptions.Clamp(999), UiOptions.Clamp(104), UiOptions.Clamp(106)));
        }

        /// <summary>The language is the computer's own until the player chooses one, and that one is there at the next start (D128).</summary>
        [Test]
        public void TheLanguage_IsTheComputersOwn_UntilOneIsChosen_AndThatOneIsKept()
        {
            var pinned = UiOptions.Pinned;
            string kept = PlayerPrefs.HasKey(UiOptions.LanguageKey) ? PlayerPrefs.GetString(UiOptions.LanguageKey) : null;
            try
            {
                UiOptions.Pinned = null;
                PlayerPrefs.DeleteKey(UiOptions.LanguageKey);
                bool chinese = Application.systemLanguage is SystemLanguage.Chinese or SystemLanguage.ChineseSimplified or SystemLanguage.ChineseTraditional;
                Assert.AreEqual(chinese ? Language.SimplifiedChinese : Language.English, new UiOptions(null, null).Language);
                Assert.IsFalse(PlayerPrefs.HasKey(UiOptions.LanguageKey), "nothing is chosen for the player");
                foreach (var (language, name, sign) in UiOptions.Languages)
                {
                    new UiOptions(null, null).Language = language;
                    Assert.AreEqual((language, sign), (Speech.Spoken, PlayerPrefs.GetString(UiOptions.LanguageKey)), name);
                    Speech.Speak(language == Language.English ? Language.SimplifiedChinese : Language.English);
                    Assert.AreEqual(language, new UiOptions(null, null).Language, "the next start in " + name);
                    Assert.AreEqual(language, Speech.Spoken);
                }

                PlayerPrefs.SetString(UiOptions.LanguageKey, "tlh");
                Assert.AreEqual(chinese ? Language.SimplifiedChinese : Language.English, new UiOptions(null, null).Language, "one the game does not have");
            }
            finally
            {
                if (kept == null) PlayerPrefs.DeleteKey(UiOptions.LanguageKey);
                else PlayerPrefs.SetString(UiOptions.LanguageKey, kept);
                UiOptions.Pinned = pinned;
                Speech.Speak(pinned ?? Language.English);
            }
        }
    }
}
