#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Winter;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>The settings (12B.8): each of them does what it says, in the title and in the game, and the project's own settings stay what they are.</summary>
    public partial class ResortUiPlayModeTests
    {
        static readonly string[] Kept = { "graphics.quality", "graphics.shadows", "graphics.weather", "graphics.limit", "graphics.sync", "camera.speed", "camera.zoom", "camera.zoomTurned", "camera.tiltTurned", "ui.size", "ui.reducedMotion", "title.moving", "sound.all", "sound.music", "sound.effects" };

        VisualElement OptionOf(string name) => Up<Plate>(Root.Query<Label>().Build().First(l => Showing(l) && l.text == name));
        T Control<T>(string option) where T : VisualElement => OptionOf(option).Q<T>();
        void Choose(string option, string pill) => Click(OptionOf(option).Query<Button>(className: "pill").Build().First(b => b.text == pill));

        [UnityTest]
        public IEnumerator Settings_DoWhatTheySay_AndLeaveTheProjectAsItWas()
        {
            var before = Kept.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            foreach (string key in Kept) PlayerPrefs.DeleteKey(key);
            string language = PlayerPrefs.GetString(UiOptions.LanguageKey, null);
            PlayerPrefs.SetString(UiOptions.LanguageKey, "zh-Hans");
            var shipped = (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
            var (sync, distance, scale) = (QualitySettings.vSyncCount, shipped.shadowDistance, shipped.renderScale);
            try
            {
                yield return LoadWithSaves();
                Assert.AreSame(shipped, QualitySettings.renderPipeline, "nothing is touched while all is as usual");
                _ui.Open(MainPanel.Settings);
                yield return Refreshed();
                Click(Control<Switch>("Automatic saves"));
                Assert.IsFalse(_campaign.Autosave);
                Assert.IsNotNull(Control<Stepper>("Minutes between them").More.Blocked);
                Click(Control<Switch>("Automatic saves"));
                Click(Control<Stepper>("Minutes between them").More);
                Assert.AreEqual((true, AutosaveLimits.Default + 5), (_campaign.Autosave, _campaign.AutosaveMinutes));
                Click(Control<Switch>("Reduced motion"));
                yield return null;
                yield return null;
                Assert.IsTrue(Root.ClassListContains("ui--still"));

                var settings = _ui.Menus.Windows[MainPanel.Settings];
                settings.Turn(1);
                yield return Refreshed();
                Choose("Graphics quality", "Low");
                Choose("Shadow quality", "Off");
                var own = (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
                Assert.AreNotSame(shipped, own);
                Assert.AreEqual((0f, 1), (own.shadowDistance, own.msaaSampleCount));
                Assert.Less(own.renderScale, scale);
                Choose("Shadow quality", "High");
                Assert.AreEqual(distance, own.shadowDistance);
                Click(Control<Switch>("Falling snow and rain"));
                yield return null;
                yield return null;
                Assert.IsFalse(Object.FindAnyObjectByType<WinterStage>().ShowsWeather);
                Click(Control<Switch>("VSync"));
                Choose("Frame rate limit", "30");
                Assert.AreEqual((0, 30), (QualitySettings.vSyncCount, Application.targetFrameRate));

                settings.Turn(2);
                yield return Refreshed();
                var sound = _ui.Sound;
                Click(Control<Stepper>("Volume").Less);
                Click(Control<Stepper>("Music").More);
                for (int i = 0; i < SoundOptions.UsualCues / SoundOptions.Step; i++) Click(Control<Stepper>("Sounds").Less);
                Assert.AreEqual((0.9f * (SoundOptions.UsualMusic + SoundOptions.Step) / 100f, 0f), (sound.MusicVolume, sound.CueVolume));
                Assert.AreEqual("Off", Control<Stepper>("Sounds").Q<Label>(className: "stepper__value").text);
                Assert.IsNotNull(Control<Stepper>("Sounds").Less.Blocked);

                settings.Turn(3);
                yield return Refreshed();
                Click(Control<Stepper>("Zoom").More);
                Click(Control<Stepper>("Moving, turning and tilting").Less);
                Click(Control<Switch>("Invert tilt"));
                var camera = _ui.CameraController;
                Assert.AreEqual((1.2f, 0.8f, true, false), (camera.ZoomSpeed, camera.Speed, camera.TiltTurned, camera.ZoomTurned));

                Click(Push("Reset all"));
                Assert.AreEqual((1f, 1f, false, true, 100), (camera.ZoomSpeed, camera.Speed, camera.TiltTurned, _ui.Context.Options.Graphics.Weather, _ui.Context.Options.Size));
                Assert.AreEqual((scale, distance), (own.renderScale, own.shadowDistance));
                Assert.AreEqual("zh-Hans", PlayerPrefs.GetString(UiOptions.LanguageKey), "whoever resets the settings still reads the same language");
                Assert.AreEqual((SoundOptions.UsualMusic / 100f, SoundOptions.UsualCues / 100f), (sound.MusicVolume, sound.CueVolume));
                yield return Leave();
                Assert.AreSame(shipped, QualitySettings.renderPipeline);
                Assert.AreEqual((sync, distance, scale), (QualitySettings.vSyncCount, shipped.shadowDistance, shipped.renderScale));
            }
            finally
            {
                foreach (var pair in before)
                    if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value);
                    else PlayerPrefs.DeleteKey(pair.Key);
                if (string.IsNullOrEmpty(language)) PlayerPrefs.DeleteKey(UiOptions.LanguageKey);
                else PlayerPrefs.SetString(UiOptions.LanguageKey, language);
                GraphicsOptions.Restore();
            }
        }

        [Test]
        public void TheNextResolution_IsTheNearestOneInEitherDirection()
        {
            var sizes = new[] { new Vector2Int(1280, 720), new Vector2Int(1440, 900), new Vector2Int(1920, 1080), new Vector2Int(1920, 1200) };
            Assert.AreEqual(sizes[2], GraphicsOptions.Next(sizes, new Vector2Int(1536, 864), 1));
            Assert.AreEqual(sizes[1], GraphicsOptions.Next(sizes, new Vector2Int(1536, 864), -1));
            Assert.AreEqual(sizes[3], GraphicsOptions.Next(sizes, sizes[2], 1));
            Assert.IsNull(GraphicsOptions.Next(sizes, sizes[3], 1));
            Assert.IsNull(GraphicsOptions.Next(sizes, sizes[0], -1));
        }
    }
}
#endif
