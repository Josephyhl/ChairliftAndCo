#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>
    /// Pictures of the menus as they are drawn, for people to look at: run by name through tools/m12_menus.sh. CHAIRLIFT_GALLERY is the folder to
    /// write to, CHAIRLIFT_SHOTS an optional regular expression on the names of the pictures to take.
    /// </summary>
    public sealed partial class MenuGalleryTests
    {
        const string TitlePath = "Assets/_Project/Scenes/Title.unity";

        TitleScreen _title;
        RenderTexture _screen;

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(180_000)]
        public IEnumerator Gallery()
        {
            yield return OpenTitle(1920, 1080);
            for (int i = 0; i < 5; i++)
            {
                if (!Wanted("title-" + (i + 1))) continue;
                foreach (float share in new[] { 0.1f, 0.9f })
                {
                    _title.Showcase.Show(i, share);
                    yield return Wait(0.6f);
                    Shoot("title-" + (i + 1) + (share < 0.5f ? "a" : "b"));
                }
            }
        }

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(180_000)]
        public IEnumerator Windows()
        {
            PlayerPrefs.SetInt("title.moving", 0);
            yield return OpenTitle(1920, 1080);
            PlayerPrefs.DeleteKey("title.moving");
            Press("New Game");
            yield return Shot("new-game");
            Field(1).value = "雪山度假村 Été";
            yield return Shot("new-game-named");
            Press("Choose the difficulty");
            yield return Shot("difficulty");
            Press("Sandbox");
            yield return Shot("difficulty-sandbox");
        }

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(180_000)]
        public IEnumerator Saves()
        {
            PlayerPrefs.SetInt("title.moving", 0);
            yield return OpenTitle(1920, 1080, WithPictures());
            PlayerPrefs.DeleteKey("title.moving");
            Press("Load Game");
            yield return Shot("saves");
            Press("Broken");
            yield return Shot("saves-damaged");
            Press("First snow");
            yield return Shot("saves-backup");
            Press("From the future");
            yield return Shot("saves-newer");
            Press("Morning");
            Press("Delete");
            yield return Shot("saves-delete");
            Press("Keep it");
            Press("Rename");
            yield return Shot("saves-rename");
            Press("Cancel");
            Press("From a file");
            yield return Shot("saves-files");
            Press("Settings");
            yield return Shot("title-settings");
        }

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(180_000)]
        public IEnumerator Game()
        {
            var campaign = WithPictures(false);
            yield return OpenGame(1920, 1080, campaign);
            campaign.Hold = true;
            campaign.SaveAutomatically();
            yield return Shot("game-autosave");
            campaign.FinishTask();
            campaign.Hold = false;
            campaign.HasUnsavedProgress = true;
            _game.Open(MainPanel.Menu);
            yield return Shot("game-menu");
            Press("Save Game");
            yield return Wait(0.3f);
            Field(0).value = "雪季第二天 Bluebird morning";
            yield return Shot("game-save");
            Press("Before the new quad");
            yield return Shot("game-save-replace");
            Press("Back");
            Press("Load Game");
            yield return Shot("game-load");
            Press("Back");
            Press("Return to Main Menu");
            yield return Shot("game-leave");
            Press("Cancel");
            Press("Settings");
            yield return Shot("game-settings");
            Press("Graphics");
            yield return Shot("game-settings-graphics");
            Press("Sound");
            yield return Shot("game-settings-sound");
            Press("Controls");
            yield return Shot("game-settings-controls");
            Press("Keys");
            yield return Shot("game-settings-keys");
        }

        /// <summary>The very first start, without a save, and the curtain while a game is loaded.</summary>
        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(180_000)]
        public IEnumerator First()
        {
            PlayerPrefs.SetInt("title.moving", 0);
            var campaign = WithPictures();
            foreach (var save in campaign.Saves) campaign.Delete(save.Id);
            yield return OpenTitle(1920, 1080, campaign);
            yield return Shot("first-launch");
            Press("Load Game");
            yield return Shot("first-launch-load");
            yield return OpenTitle(1920, 1080, campaign = WithPictures());
            PlayerPrefs.DeleteKey("title.moving");
            campaign.Hold = true;
            Press("Continue");
            while (campaign.Loading == null) yield return null;
            campaign.Loading.Report(0.62);
            yield return Shot("loading");
        }

        static readonly (string Name, int Width, int Height)[] Screens = { ("720p", 1280, 720), ("1440x900", 1440, 900), ("1440p", 2560, 1440), ("retina", 3024, 1964), ("wide", 2560, 1080) };

        /// <summary>The largest windows on every screen the game is made for.</summary>
        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(180_000)]
        public IEnumerator Sizes()
        {
            PlayerPrefs.SetInt("title.moving", 0);
            yield return OpenTitle(Screens[0].Width, Screens[0].Height, WithPictures());
            PlayerPrefs.DeleteKey("title.moving");
            foreach (var (name, width, height) in Screens)
            {
                if (!Wanted("size-" + name)) continue;
                Draw(width, height, _title.Showcase.View, _title.GetComponent<UIDocument>());
                yield return Wait(0.5f);
                Shoot("size-" + name + "-title");
                foreach (string window in new[] { "New Game", "Load Game", "Settings" })
                {
                    _title.Show(window == "New Game" ? 0 : window == "Load Game" ? 1 : 2);
                    yield return Wait(0.5f);
                    Shoot("size-" + name + "-" + window.Split(' ')[0].ToLowerInvariant());
                }

                _title.Show(-1);
            }
        }

        IEnumerator OpenGame(int width, int height, ICampaign campaign)
        {
            void Loaded(Scene scene, LoadSceneMode mode) => Object.FindAnyObjectByType<ResortUi>().Campaign = campaign;
            PlayerPrefs.SetInt("ui.welcomed", 1);
            SceneManager.sceneLoaded += Loaded;
            SceneManager.LoadScene(GamePath);
            yield return null;
            SceneManager.sceneLoaded -= Loaded;
            _game = Object.FindAnyObjectByType<ResortUi>();
            while (_game.Context == null) yield return null;
            Draw(width, height, _game.Context.View, _game.GetComponent<UIDocument>());
            yield return Wait(1.5f);
        }

        const string GamePath = "Assets/_Project/Scenes/StarterResort.unity";
        ResortUi _game;

        /// <summary>Made-up saves with a picture each where a real one would have it.</summary>
        static SampleCampaign WithPictures(bool atTitle = true)
        {
            string folder = System.IO.Path.Combine(Application.dataPath, "_Project/Interface/Pictures");
            var pictures = new[] { "NewEngland.jpg", "LiftLine.jpg" }.Select(f => File.ReadAllBytes(System.IO.Path.Combine(folder, f))).ToArray();
            var campaign = new SampleCampaign(false);
            int next = 0;
            campaign.TakePicture = () => pictures[next++ % pictures.Length];
            campaign.Save("雪季第一天 First powder");
            campaign.Save("Before the very last storm of the winter");
            campaign.TakePicture = null;
            if (atTitle) campaign.ReturnToTitle();
            return campaign;
        }

        VisualElement Root => (_game != null ? _game.GetComponent<UIDocument>() : _title.GetComponent<UIDocument>()).rootVisualElement;

        static bool Showing(VisualElement e)
        {
            for (var at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }

        TextField Field(int index) => Root.Query<TextField>().Build().Where(Showing).ElementAt(index);

        /// <summary>Presses the button with these words.</summary>
        void Press(string words)
        {
            var button = Root.Query<Button>().Build().Where(b => Showing(b) && (b.text == words || b.Query<Label>().Build().Any(l => l.text == words))).First();
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        IEnumerator Shot(string name)
        {
            if (!Wanted(name)) yield break;
            yield return Wait(0.6f);
            Shoot(name);
        }

        /// <summary>The mountain's own pictures for the curtain and the regions, made again when it has changed. They are part of the game.</summary>
        [UnityTest, Explicit("Writes into Assets/_Project/Interface/Pictures: run by name."), Timeout(180_000)]
        public IEnumerator Pictures()
        {
            yield return OpenTitle(1920, 1080);
            _title.Showcase.Moving = false;
            _title.GetComponent<UIDocument>().rootVisualElement.style.display = DisplayStyle.None;
            foreach (var (name, shot, share, width) in new[] { ("LiftLine", 1, 0.35f, 1920), ("NewEngland", 0, 0.75f, 1280) })
            {
                Draw(width, width * 9 / 16, _title.Showcase.View, _title.GetComponent<UIDocument>());
                _title.Showcase.Show(shot, share);
                yield return Wait(1f);
                Shoot(name, "Assets/_Project/Interface/Pictures");
                string path = "Assets/_Project/Interface/Pictures/" + name + ".jpg";
                UnityEditor.AssetDatabase.ImportAsset(path);
                var importer = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(path);
                importer.mipmapEnabled = false;
                importer.npotScale = UnityEditor.TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = UnityEditor.TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
        }

        // ---- Tools ----

        static bool Wanted(string name)
        {
            string shots = Environment.GetEnvironmentVariable("CHAIRLIFT_SHOTS");
            return string.IsNullOrEmpty(shots) || Regex.IsMatch(name, shots);
        }

        IEnumerator OpenTitle(int width, int height, ICampaign campaign = null)
        {
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(TitlePath, new LoadSceneParameters(LoadSceneMode.Single));
            float from = Time.realtimeSinceStartup;
            while (!load.isDone) yield return null;
            _title = Object.FindAnyObjectByType<TitleScreen>();
            if (campaign != null)
            {
                _title.enabled = false;
                _title.Campaign = campaign;
                _title.enabled = true;
            }

            Draw(width, height, _title.Showcase.View, null);
            float longest = 0f, last = Time.realtimeSinceStartup;
            while (_title.Context == null || !_title.Showcase.Ready)
            {
                yield return null;
                longest = Mathf.Max(longest, Time.realtimeSinceStartup - last);
                last = Time.realtimeSinceStartup;
            }

            Debug.Log($"[Menus] the title stands after {Time.realtimeSinceStartup - from:0.00} s, longest frame {longest:0.00} s");
            Draw(width, height, _title.Showcase.View, _title.GetComponent<UIDocument>());
            yield return Wait(1f);
        }

        /// <summary>The camera and the interface over it draw into one picture of this size.</summary>
        void Draw(int width, int height, Camera camera, UIDocument document)
        {
            if (_screen == null || _screen.width != width || _screen.height != height)
            {
                _screen = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _screen.Create();
            }

            camera.targetTexture = _screen;
            if (document == null) return;
            document.panelSettings.targetTexture = _screen;
            document.panelSettings.clearColor = false;
        }

        static IEnumerator Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
            yield return null; // not WaitForEndOfFrame: in batch mode it never comes
        }

        void Shoot(string name, string folder = null)
        {
            folder ??= Environment.GetEnvironmentVariable("CHAIRLIFT_GALLERY") ?? "Logs/MenuGallery";
            Directory.CreateDirectory(folder);
            var was = RenderTexture.active;
            RenderTexture.active = _screen;
            var picture = new Texture2D(_screen.width, _screen.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, _screen.width, _screen.height), 0, 0);
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), picture.EncodeToJPG(90));
            Object.Destroy(picture);
        }
    }
}
#endif
