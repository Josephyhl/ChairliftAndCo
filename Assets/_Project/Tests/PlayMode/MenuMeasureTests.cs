#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using ChairliftCo.Core.Saves;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>What the menus cost (12B.11): starting, a frame, memory, opening windows, pictures, and what is left when they are gone. Run by name, with nothing else running.</summary>
    partial class MenuGalleryTests
    {
        const float Seconds = 5f;

        [UnityTest, Explicit("Measurements: run by name."), Timeout(180_000)]
        public IEnumerator Measure()
        {
            yield return Tidy(); // still in the test runner's own scene, which has to stay until another one is loaded
            long before = Memory();
            int things = Resources.FindObjectsOfTypeAll<Object>().Length;
            PlayerPrefs.SetInt("title.moving", 1);
            yield return OpenTitle(1920, 1080, WithPictures());
            Log("title", $"memory {Mb(Memory() - before)} more than an empty scene");
            yield return Frames("title, mountain moving");
            _title.Context.Options.MovingBackground = false;
            yield return Wait(0.5f);
            yield return Frames("title, mountain still");
            foreach (int window in new[] { 0, 1, 2 })
            {
                _title.Show(window);
                yield return Wait(1f);
                yield return Frames("title with window " + _title.Open.Title);
                _title.Show(-1);
            }

            // Opening and closing again and again must not pile anything up.
            yield return null;
            long open = Memory();
            int elements = Root.Query<VisualElement>().Build().Count();
            var watch = new Stopwatch();
            for (int i = 0; i < 30; i++)
            {
                watch.Start();
                _title.Show(i % 3);
                watch.Stop();
                yield return null;
                yield return null;
            }

            _title.Show(-1);
            yield return null;
            Log("30 openings", $"{watch.Elapsed.TotalMilliseconds / 30.0:0.00} ms each, {Mb(Memory() - open)} more memory, {Root.Query<VisualElement>().Build().Count() - elements} more elements");

            // A picture of a save.
            var camera = new GamePicture(_title.Showcase.View);
            watch.Restart();
            byte[] made = camera.AsJpeg();
            Log("picture of the game", $"{watch.Elapsed.TotalMilliseconds:0.0} ms to take, {made.Length / 1024} KB");
            watch.Restart();
            var picture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            picture.LoadImage(made, true);
            Log("picture of a save", $"{watch.Elapsed.TotalMilliseconds:0.0} ms to read");
            Object.Destroy(picture);
            PlayerPrefs.DeleteKey("title.moving");

            // What a first visit leaves behind is Unity's own (shaders, the render pipeline's textures); what a second one adds would be ours.
            long left = 0;
            int leftThings = 0;
            for (int visit = 1; visit <= 3; visit++)
            {
                if (visit > 1) yield return OpenTitle(1920, 1080);
                yield return Empty();
                yield return Tidy();
                Log("left after visit " + visit, $"{Mb(Memory() - (visit == 1 ? before : left))} and {Resources.FindObjectsOfTypeAll<Object>().Length - (visit == 1 ? things : leftThings)} objects more than before it, {Resources.FindObjectsOfTypeAll<PanelSettings>().Count(p => p.name.EndsWith("(Clone)"))} panels");
                left = Memory();
                leftThings = Resources.FindObjectsOfTypeAll<Object>().Length;
            }
        }

        /// <summary>A scene with nothing in it, everything unused thrown away.</summary>
        static IEnumerator Empty()
        {
            var old = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("Empty " + Time.frameCount));
            yield return SceneManager.UnloadSceneAsync(old);
            yield return Tidy();
        }

        static IEnumerator Tidy()
        {
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            yield return null;
        }

        static IEnumerator Frames(string what)
        {
            using var garbage = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 4096);
            using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 4096);
            float until = Time.realtimeSinceStartup + Seconds;
            int frames = 0;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                frames++;
            }

            double Median(ProfilerRecorder r)
            {
                var values = r.ToArray().Select(s => (double)s.Value).OrderBy(v => v).ToArray();
                return values.Length == 0 ? double.NaN : values[values.Length / 2];
            }

            double Worst(ProfilerRecorder r)
            {
                var values = r.ToArray().Select(s => (double)s.Value).OrderBy(v => v).ToArray();
                return values.Length == 0 ? double.NaN : values[(int)(0.99 * (values.Length - 1))];
            }

            Log(what, $"{Seconds / frames * 1000f:0.0} ms a frame ({frames / Seconds:0} a second), main thread {Median(main) / 1e6:0.0} ms (99 % under {Worst(main) / 1e6:0.0}), {Median(garbage) / 1024:0.0} KB garbage a frame");
        }

        static long Memory() => Profiler.GetTotalAllocatedMemoryLong() + Profiler.GetAllocatedMemoryForGraphicsDriver();
        static string Mb(long bytes) => $"{bytes / 1048576.0:0.0} MB";
        static void Log(string what, string figures) => Debug.Log("[Menus] " + what + ": " + figures);
    }
}
#endif
