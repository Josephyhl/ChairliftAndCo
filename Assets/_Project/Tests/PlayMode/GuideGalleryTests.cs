#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Simulation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>
    /// Pictures of the first session with the guide (Step 14.7), for people to look at: run by name. CHAIRLIFT_GALLERY is the folder to write to,
    /// Logs/GuideGallery without it.
    /// </summary>
    public sealed class GuideGalleryTests
    {
        const string GamePath = "Assets/_Project/Scenes/StarterResort.unity";
        ResortUi _ui;
        RenderTexture _screen;
        int _before;

        [TearDown]
        public void SizeAsItWas()
        {
            if (_ui != null && _ui.Context != null && _before > 0) _ui.Context.Options.Size = _before;
        }

        VisualElement Root => _ui.GetComponent<UIDocument>().rootVisualElement;

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(300_000)]
        public IEnumerator Steps([Values("1080p", "720p", "4x3", "large")] string size)
        {
            var (width, height) = size == "720p" ? (1280, 720) : size == "4x3" ? (1440, 1080) : (1920, 1080);
            void Loaded(Scene scene, LoadSceneMode mode)
            {
                var b = Object.FindAnyObjectByType<ResortBusiness>();
                b.Preseason = true;
                b.FixedWeather = day => new DayWeather(-9, -4, snowCm: day >= 3 && day < 9 ? 14 : 0);
            }

            PlayerPrefs.SetInt("ui.welcomed", 1);
            SceneManager.sceneLoaded += Loaded;
            SceneManager.LoadScene(GamePath);
            yield return null;
            SceneManager.sceneLoaded -= Loaded;
            _ui = Object.FindAnyObjectByType<ResortUi>();
            while (_ui.Context == null) yield return null;
            Draw(width, height);
            _before = _ui.Context.Options.Size;
            _ui.Context.Options.Size = size == "large" ? 130 : 100; // of the interface, in percent
            var business = _ui.Context.Business;
            yield return Wait(4f); // the curtain rises
            _ui.ShowWelcome();
            yield return Shot(size, "0-welcome");
            Press("welcome-guide");
            yield return Shot(size, "1-look");
            _ui.CameraController.Apply(new Core.Viewing.CameraInput { PanRightMeters = 120.0, ZoomFactor = 0.8 });
            yield return Shot(size, "2-lift");
            Press("guide-show");
            yield return Wait(0.8f); // the card notices it on its next look
            Assert.IsTrue(FirstSteps.IsPlace(_ui.Guide.Steps.Current), _ui.Guide.Steps.Current.ToString());
            for (int step = 3; FirstSteps.IsInWindow(_ui.Guide.Steps.Current); step++)
            {
                yield return Shot(size, step + "a-" + _ui.Guide.Steps.Current);
                if (_ui.Guide.Steps.Current == FirstStep.TurnOnTheSnowGuns)
                {
                    foreach (var trail in business.Operations.Snow.Trails) trail.Care.Target = Core.Snow.SnowTarget.Standard;
                    yield return Wait(0.8f);
                    continue;
                }

                Press("guide-show");
                yield return Shot(size, step + "b-" + _ui.Guide.Steps.Current);
                Press("guide-read");
                yield return null;
            }

            yield return Shot(size, "12-wait");
            for (int i = 0; i < 20 && _ui.Guide.Steps.Current == FirstStep.WaitForSnow; i++)
            {
                business.WaitADay();
                yield return Wait(0.4f);
            }

            yield return Shot(size, "13-open");
            Assert.IsTrue(business.OpenSeason());
            yield return Shot(size, "14-pace");
            Press((Button)Root.Q<Beacon>().Target);
            while (business.Phase == DayPhase.Open && !business.Guests.Roster.Guests.Any(g => g.State == GuestState.Skiing)) business.Traffic.AdvanceTicks(100);
            yield return Shot(size, "15-guest");
            Press("guide-show");
            yield return Shot(size, "16-evening-with-the-guest-card");
            _ui.Context.Selection.Clear();
            yield return Shot(size, "16-evening");
            business.RunDay();
            yield return Shot(size, "16-report");
            Press(Root.Query<Button>().Build().Where(b => Showing(b) && b.Query<Label>().Build().Any(l => l.text == "Plan first")).First());
            yield return Shot(size, "17-better");
            _ui.Open(MainPanel.Buildings);
            yield return Shot(size, "17-better-with-the-buildings");
            _ui.Open(MainPanel.Buildings);
            for (int i = 0; i < 10 && _ui.Guide.IsOpen; i++)
            {
                Press("guide-pass");
                yield return null;
            }

            yield return Shot(size, "18-done");
        }

        static bool Showing(VisualElement e)
        {
            for (var at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None) return false;
            return true;
        }

        void Press(string name) => Press(Root.Q<Button>(name));

        static void Press(Button button)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        void Draw(int width, int height)
        {
            _screen = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _screen.Create();
            _ui.Context.View.targetTexture = _screen;
            var settings = _ui.GetComponent<UIDocument>().panelSettings;
            settings.targetTexture = _screen;
            settings.clearColor = false;
        }

        IEnumerator Shot(string size, string name)
        {
            yield return Wait(0.8f);
            string folder = Environment.GetEnvironmentVariable("CHAIRLIFT_GALLERY") ?? "Logs/GuideGallery";
            Directory.CreateDirectory(folder);
            var was = RenderTexture.active;
            RenderTexture.active = _screen;
            var picture = new Texture2D(_screen.width, _screen.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, _screen.width, _screen.height), 0, 0);
            RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(folder, size + "-" + name + ".jpg"), picture.EncodeToJPG(88));
            Object.Destroy(picture);
        }

        static IEnumerator Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
            yield return null; // not WaitForEndOfFrame: in batch mode it never comes
        }
    }
}
#endif
