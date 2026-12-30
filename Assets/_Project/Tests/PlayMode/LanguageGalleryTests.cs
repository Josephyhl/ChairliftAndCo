#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using ChairliftCo.Core.Languages;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>
    /// Pictures of every window, page and card in a language, for people to look at: run by name. CHAIRLIFT_GALLERY is the folder to write to
    /// (Logs/LanguageGallery without it), CHAIRLIFT_SHOTS a regular expression for the names of the pictures wanted.
    /// </summary>
    public sealed class LanguageGalleryTests
    {
        LanguageTour _tour;
        string _prefix;

        [TearDown]
        public void English() => LanguageTour.End();

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(300_000)]
        public IEnumerator Title([Values] Language language) => In(language).Title();

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(600_000)]
        public IEnumerator Game([Values] Language language) => In(language).Game(6);

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(600_000)]
        public IEnumerator Large([Values] Language language) => In(language).Large();

        LanguageTour In(Language language)
        {
            _prefix = language == Language.English ? "en-" : "zh-";
            string shots = Environment.GetEnvironmentVariable("CHAIRLIFT_SHOTS");
            return _tour = new LanguageTour(language, Shot, name => string.IsNullOrEmpty(shots) || Regex.IsMatch(name, shots));
        }

        IEnumerator Shot(string name)
        {
            yield return LanguageTour.For(0.55f);
            string folder = Environment.GetEnvironmentVariable("CHAIRLIFT_GALLERY") ?? "Logs/LanguageGallery";
            Directory.CreateDirectory(folder);
            var screen = _tour.Screen;
            var was = RenderTexture.active;
            RenderTexture.active = screen;
            var picture = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0);
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(folder, _prefix + name + ".jpg"), picture.EncodeToJPG(88));
            Object.Destroy(picture);
        }
    }
}
#endif
