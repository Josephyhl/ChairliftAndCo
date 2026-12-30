#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Winter;
using ChairliftCo.Runtime.Winter.Preview;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>
    /// The M10 art in its preview scene: one check of the whole stage, and, by name only, the pictures and measurements of
    /// tools/winter_art.sh. CHAIRLIFT_GALLERY
    /// is the folder to write to, CHAIRLIFT_SHOTS an optional regular expression on the names of the pictures to take.
    /// </summary>
    public sealed class WinterGalleryTests
    {
        const string ScenePath = "Assets/_Project/Scenes/M10ArtPreview.unity";

        WinterPreviewer _previewer;
        Camera _camera;
        readonly Dictionary<Vector2Int, RenderTexture> _targets = new Dictionary<Vector2Int, RenderTexture>();
        string _folder;

        sealed class Shot
        {
            public string Name, Scenario;
            public double? Hour;
            public Action<Camera> View;
            public Func<IEnumerator> Before;
            public SnowMapView Map;
            public bool Small;
        }

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(1_800_000)]
        public IEnumerator Gallery() => Take(ResortLayout.Demo, Shots);

        [UnityTest, Explicit("Pictures for people to look at: run by name."), Timeout(1_800_000)]
        public IEnumerator SmallResort() => Take(ResortLayout.Starter, () => new[]
        {
            new Shot { Name = "small-resort-november", Scenario = "early-november", View = Home },
            new Shot { Name = "small-resort-midwinter", Scenario = "midwinter", View = Home },
            new Shot { Name = "small-resort-night", Scenario = "midwinter", Hour = 20.0, View = c => At(c, 1000, 480, 0, 32, 520) },
        });

        IEnumerable<Shot> Shots()
        {
            var trails = _previewer.Trails.Network.Trails;
            Action<Camera> On(int trail, double share, float around, float down, float distance) => camera =>
            {
                var (at, heading) = WinterScenario.On(trails[trail], share * ChairliftCo.Core.Routing.ResortGraph.Length(trails[trail].Centerline));
                _previewer.Look(camera, at, (float)heading + around, down, distance);
            };

            yield return new Shot { Name = "season-1-early-november", Scenario = "early-november", View = Home };
            yield return new Shot { Name = "season-1-early-november-near", Scenario = "early-november", View = c => At(c, 1000, 1000, 10, 30, 520) };
            yield return new Shot { Name = "season-2-snowmaking-in-grass", Scenario = "snowmaking-in-grass", View = Home };
            yield return new Shot { Name = "season-2-snowmaking-in-grass-near", Scenario = "snowmaking-in-grass", View = On(0, 0.55, 170, 32, 420) };
            yield return new Shot { Name = "season-3-midwinter", Scenario = "midwinter", View = Home };
            yield return new Shot { Name = "season-3-midwinter-near", Scenario = "midwinter", View = c => At(c, 1000, 1000, 10, 30, 520) };
            yield return new Shot { Name = "season-4-spring", Scenario = "spring", View = Home };
            yield return new Shot { Name = "season-4-spring-near", Scenario = "spring", View = On(9, 0.7, 170, 32, 420) };
            yield return new Shot { Name = "distant-ridge", Scenario = "midwinter", View = c => At(c, 1000, 1200, -25, 14, 3300) };

            yield return new Shot { Name = "conditions-overview", Scenario = "seven-conditions", View = c => At(c, 980, 950, 0, 42, 900) };
            foreach (SnowCondition condition in Enum.GetValues(typeof(SnowCondition)))
            {
                // Main Street is the widest long run: the segment in this condition, near and very near.
                var trail = trails[9];
                int count = _previewer.Scenarios.First(s => s.Name == "seven-conditions").SegmentsOf(trail.Id).Count;
                int at = Enumerable.Range(0, count).First(i => (i / 2 + trail.Id) % 7 == (int)condition);
                double share = (at + 1.0) / count;
                yield return new Shot { Name = "condition-" + (int)condition + "-" + condition.ToString().ToLowerInvariant(), Scenario = "seven-conditions", View = On(9, share, 150, 34, 75) };
                yield return new Shot { Name = "condition-" + (int)condition + "-" + condition.ToString().ToLowerInvariant() + "-close", Scenario = "seven-conditions", View = On(9, share, 130, 20, 24), Small = true };
            }

            var bumps = Enumerable.Range(0, trails.Count).First(i => trails[i].WidthMeters < 17.0 && trails[i].Id % 2 == 0); // under moguls in midwinter
            yield return new Shot { Name = "mogul-run", Scenario = "midwinter", View = On(bumps, 0.45, 165, 34, 150) };
            yield return new Shot { Name = "mogul-run-low", Scenario = "midwinter", View = On(bumps, 0.45, 170, 16, 45) };

            yield return new Shot { Name = "map-conditions", Scenario = "seven-conditions", View = Home, Map = SnowMapView.Condition };
            yield return new Shot { Name = "map-depth", Scenario = "spring", View = Home, Map = SnowMapView.Depth };

            yield return new Shot { Name = "guns-at-dusk", Scenario = "guns-at-dusk", View = On(0, 0.5, 165, 30, 300), Before = Run };
            yield return new Shot { Name = "guns-by-day", Scenario = "guns-at-dusk", Hour = 11.0, View = On(9, 0.5, 165, 28, 190), Before = Run };
            foreach (int level in new[] { 1, 2, 3 })
                yield return new Shot { Name = "gun-level-" + level, Scenario = "guns-at-dusk", Hour = 10.5, View = c => Gun(c, level), Before = Run, Small = true };

            yield return new Shot { Name = "groomers-at-night", Scenario = "groomers-at-night", View = c => Cat(c, 0, 150, 26, 120), Before = () => Night(21.4) };
            yield return new Shot { Name = "groomers-at-night-far", Scenario = "groomers-at-night", View = c => At(c, 980, 800, 0, 40, 900), Before = () => Night(21.4) };
            yield return new Shot { Name = "groomer-advanced", Scenario = "groomers-at-night", Hour = 7.8, View = c => Cat(c, 0, 145, 20, 22), Before = () => Night(21.4, 10.5), Small = true };
            yield return new Shot { Name = "groomer-standard", Scenario = "groomers-at-night", Hour = 7.8, View = c => Cat(c, 1, 145, 20, 20), Before = () => Night(21.4, 10.5), Small = true };
            yield return new Shot { Name = "groomer-used", Scenario = "groomers-at-night", Hour = 7.8, View = c => Cat(c, 2, -40, 20, 18), Before = () => Night(21.4, 10.5), Small = true };

            yield return new Shot { Name = "reservoirs", Scenario = "midwinter", View = c => At(c, 510, 280, 15, 34, 300) };
            yield return new Shot { Name = "reservoirs-november", Scenario = "early-november", View = c => At(c, 510, 280, 15, 34, 300) };
            yield return new Shot { Name = "reservoir-close", Scenario = "early-november", View = c => At(c, 640, 250, 20, 26, 90), Small = true };

            foreach (var (name, hour) in new[] { ("1-dawn", 6.75), ("2-sunrise", 7.6), ("3-noon", 12.0), ("4-afternoon", 15.2), ("5-sunset", 16.25), ("6-twilight", 17.0), ("7-midnight", 0.0) })
            {
                yield return new Shot { Name = "day-" + name, Scenario = "midwinter", Hour = hour, View = Home };
                yield return new Shot { Name = "day-" + name + "-low", Scenario = "midwinter", Hour = hour, View = c => At(c, 1000, 800, -30, 9, 900, 60), Small = true };
            }

            yield return new Shot { Name = "night-base", Scenario = "midwinter", Hour = 20.0, View = c => At(c, 1000, 420, 0, 30, 330) };
            yield return new Shot { Name = "night-base-november", Scenario = "early-november", Hour = 20.0, View = c => At(c, 1000, 420, 0, 30, 330) };
            yield return new Shot { Name = "night-summit", Scenario = "midwinter", Hour = 20.0, View = On(9, 0.0, 180, 24, 160) };

            foreach (string weather in new[] { "snow-light", "snow-moderate", "snow-heavy", "snowstorm", "rain-light", "rain-heavy" })
            {
                yield return new Shot { Name = "weather-" + weather, Scenario = weather, View = c => At(c, 1000, 800, 0, 34, 700), Before = Run };
                yield return new Shot { Name = "weather-" + weather + "-home", Scenario = weather, View = Home, Before = Run, Small = true };
            }
        }

        // ---- Views ----

        void At(Camera camera, double east, double north, float yaw, float pitch, float distance, float up = 0f) => _previewer.Look(camera, new MapPoint(east, north), yaw, pitch, distance, up);
        void Home(Camera camera) => At(camera, 1000, 900, 0, 40, 2000);

        void Gun(Camera camera, int level)
        {
            var gun = _previewer.Current.Snowmakers.First(g => g.Level == level && g.SegmentIndex > 2);
            _previewer.Look(camera, gun.Position, (float)gun.DirectionDegrees - 125f, 14f, 9f + 5f * level, 1.2f + 0.7f * level);
        }

        void Cat(Camera camera, int index, float around, float down, float distance)
        {
            var cat = _previewer.Current.Groomers[index];
            _previewer.Look(camera, cat.Position, (float)cat.HeadingDegrees + around, down, distance, 1f);
        }

        IEnumerator Run()
        {
            for (int i = 0; i < 90; i++) _previewer.Stage.Advance(0.1f);
            yield break;
        }

        // The snowcats work from the evening to this hour, so their corduroy lies where they were; then maybe daylight to see them by.
        IEnumerator Night(double until, double? light = null)
        {
            var s = _previewer.Current;
            for (double hour = 20.02; hour < until; hour += 0.004)
            {
                s.HourOfDay = hour;
                _previewer.Stage.Advance(0.1f);
            }

            yield return null;
            if (light == null) yield break;
            // Same night's work, seen by day: the scenario's date moves the sun, not the clock.
            _dayLight = light.Value;
        }

        double? _dayLight;

        // ---- What it costs ----

        /// <summary>
        /// The demo resort at 1920×1080 with 4× MSAA from three distances: without the winter, then with it. Every number is the median of
        /// many frames drawn one at a time and waited for, so CPU and GPU never overlap; the player's frame is shorter than their sum.
        /// </summary>
        [UnityTest, Explicit("Measures for a minute: run by name."), Timeout(600_000)]
        public IEnumerator Measure()
        {
            yield return Load(ResortLayout.Demo);
            var target = new RenderTexture(new RenderTextureDescriptor(1920, 1080, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
            _targets[new Vector2Int(1920, 1080)] = target;
            var lines = new List<string> { "scenario;view;cpu ms;cpu+gpu ms;draw calls;set pass;triangles;stage ms;textures MB" };
            var views = new (string Name, Action<Camera> View)[] { ("home", Home), ("middle", c => At(c, 1000, 800, 0, 34, 700)), ("near", c => At(c, 1000, 520, 0, 24, 170)) };
            foreach (string scenario in new[] { "", "midwinter", "early-november", "guns-at-dusk", "groomers-at-night", "snowstorm", "" })
            {
                var stage = _previewer.Stage;
                stage.gameObject.SetActive(scenario.Length > 0);
                if (scenario.Length > 0)
                {
                    _previewer.Show(scenario);
                    stage.Settle();
                }

                foreach (var (name, view) in views)
                {
                    view(_camera);
                    _camera.targetTexture = target;
                    if (scenario.Length > 0) stage.Moguls.Refresh(400);
                    double advance = 0.0;
                    if (scenario.Length > 0)
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        for (int i = 0; i < 60; i++) stage.Advance(0.016f);
                        advance = clock.Elapsed.TotalMilliseconds / 60.0;
                    }

                    var draws = DrawCounters.Select(c => ProfilerRecorder.StartNew(ProfilerCategory.Render, c)).ToArray();
                    var pass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                    var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                    for (int i = 0; i < 5; i++) yield return null;
                    string counts = $"{draws.Sum(d => d.LastValue)};{pass.LastValue};{triangles.LastValue}";
                    foreach (var d in draws) d.Dispose();
                    pass.Dispose();
                    triangles.Dispose();

                    var cpu = new List<double>();
                    var all = new List<double>();
                    for (int i = -100; i < 60; i++) // a graphics card takes a second or two of work to come up to speed
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        _camera.Render();
                        double drawn = clock.Elapsed.TotalMilliseconds;
                        AsyncGPUReadback.Request(target, 0, 0, 1, 0, 1, 0, 1).WaitForCompletion();
                        if (i < 0) continue;
                        cpu.Add(drawn);
                        all.Add(clock.Elapsed.TotalMilliseconds);
                    }

                    lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0};{1};{2:0.00};{3:0.00};{4};{5:0.000};{6:0.0}", scenario.Length > 0 ? scenario : "without the winter", name,
                        Median(cpu), Median(all), counts, advance, Texture.currentTextureMemory / 1048576.0));
                }
            }

            _camera.targetTexture = null;
            string folder = Environment.GetEnvironmentVariable("CHAIRLIFT_GALLERY") ?? Path.Combine(Application.dataPath, "../Logs/WinterGallery");
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder, "measure.csv"), lines);
            Debug.Log("[Winter art]\n" + string.Join("\n", lines));
        }

        static readonly string[] DrawCounters = { "Standard Draw Calls Count", "Standard Indirect Draw Calls Count", "Standard Instanced Draw Calls Count", "SRP Batcher Draw Calls Count", "BRG Draw Calls Count" };

        static double Median(List<double> values)
        {
            values.Sort();
            return values[values.Count / 2];
        }

        // ---- What it does, on the real resort ----

        [UnityTest, Timeout(300_000)]
        public IEnumerator Stage_ShowsEveryScenario_ReadsOnly_AndGoesWithoutATrace()
        {
            yield return Load(ResortLayout.Demo);
            var stage = _previewer.Stage;
            var sun = RenderSettings.sun != null ? RenderSettings.sun : UnityEngine.Object.FindAnyObjectByType<Light>();
            stage.gameObject.SetActive(false);
            var (turn, color, strength, fog) = (sun.transform.rotation, sun.color, sun.intensity, RenderSettings.fogColor);
            double height = _previewer.Terrain.Query.HeightAt(new MapPoint(1000, 1000));
            stage.gameObject.SetActive(true);
            for (int i = 0; i < _previewer.Scenarios.Count; i++)
            {
                _previewer.Show(i);
                Home(_camera);
                stage.Settle();
                for (int k = 0; k < 10; k++) stage.Advance(0.1f);
                yield return null;
                var now = _previewer.Current;
                Assert.AreEqual(now.Snowmakers.Count, stage.Guns.Count, now.Name);
                Assert.AreEqual(now.Snowmakers.Count(g => g.IsRunning), stage.Guns.Running, now.Name + ": mist only from guns that run");
                Assert.AreEqual(now.Groomers.Count, stage.Groomers.Count, now.Name);
                Assert.LessOrEqual(stage.Lamps.Count, ResortLamps.Most);
                Assert.AreEqual(now.Name.StartsWith("snow-") || now.Name == "snowstorm", stage.Snowing > 0.05f, now.Name);
                Assert.AreEqual(now.Name.StartsWith("rain"), stage.Raining > 0.05f, now.Name);
            }

            // Moguls get real mounds near the camera, and they never reach below the ground.
            _previewer.Show("seven-conditions");
            At(_camera, 1000, 800, 0, 34, 250);
            stage.Settle();
            stage.Moguls.Refresh(200);
            Assert.Greater(stage.Moguls.SheetCount, 0);
            foreach (var sheet in _previewer.Terrain.GetComponentsInChildren<MeshFilter>().Where(f => f.name == "Moguls"))
            {
                var points = sheet.sharedMesh.vertices;
                for (int i = 0; i < points.Length; i += 37)
                {
                    var at = _previewer.Terrain.HeightField.Frame.WorldToMap((sheet.transform.localPosition + points[i]).ToWorldPosition());
                    double ground = _previewer.Terrain.Query.HeightAt(new MapPoint(Math.Max(0, Math.Min(2000, at.East)), Math.Max(0, Math.Min(2000, at.North))));
                    Assert.That(sheet.transform.localPosition.y + points[i].y - ground, Is.InRange(-0.02, 0.85), "mound over the ground");
                }
            }

            // Once everything stands, a frame asks for no memory.
            _previewer.Show("midwinter");
            stage.Settle();
            for (int i = 0; i < 20; i++) stage.Advance(0.02f);
            Assert.That(() => stage.Advance(0.02f), new NUnit.Framework.Constraints.NotConstraint(new UnityEngine.TestTools.Constraints.AllocatingGCMemoryConstraint()));

            stage.gameObject.SetActive(false);
            yield return null;
            foreach (string name in new[] { "_WinterSky", "_WinterLook", "_WinterSnow", "_WinterTable" }) Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector(name), name);
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_LampCount"));
            Assert.Less(Quaternion.Angle(turn, sun.transform.rotation), 0.01f);
            Assert.AreEqual((color, strength, fog), (sun.color, sun.intensity, RenderSettings.fogColor));
            Assert.AreEqual(height, _previewer.Terrain.Query.HeightAt(new MapPoint(1000, 1000)), "the mountain itself is never touched");
            Assert.IsEmpty(_previewer.Terrain.GetComponentsInChildren<MeshFilter>().Where(f => f.name == "Moguls"));
        }

        // ---- Taking them ----

        IEnumerator Load(ResortLayout layout)
        {
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null), "needs a graphics device");
            void Choose(Scene scene, LoadSceneMode mode)
            {
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var builder in root.GetComponentsInChildren<DemoResortBuilder>()) builder.Layout = layout;
            }

            SceneManager.sceneLoaded += Choose;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            SceneManager.sceneLoaded -= Choose;
            _previewer = UnityEngine.Object.FindAnyObjectByType<WinterPreviewer>();
            for (int i = 0; i < 60 && _previewer.Scenarios == null; i++) yield return null;
            Assert.IsNotNull(_previewer.Scenarios, "the resort was built");
            _camera = _previewer.Stage.ViewCamera;
            foreach (var behaviour in _camera.GetComponents<MonoBehaviour>())
                if (behaviour.GetType().Name.Contains("Controller")) behaviour.enabled = false; // the test holds the camera
        }

        IEnumerator Take(ResortLayout layout, Func<IEnumerable<Shot>> shots)
        {
            yield return Load(layout);
            _folder = Environment.GetEnvironmentVariable("CHAIRLIFT_GALLERY") ?? Path.Combine(Application.dataPath, "../Logs/WinterGallery");
            Directory.CreateDirectory(_folder);
            string only = Environment.GetEnvironmentVariable("CHAIRLIFT_SHOTS");
            foreach (var shot in shots())
            {
                if (!string.IsNullOrEmpty(only) && !System.Text.RegularExpressions.Regex.IsMatch(shot.Name, only)) continue;
                _dayLight = null;
                _previewer.Show(shot.Scenario);
                double before = _previewer.Current.HourOfDay;
                if (shot.Hour.HasValue) _previewer.Current.HourOfDay = shot.Hour.Value;
                _previewer.Stage.Cover.ClearTrace();
                _previewer.Stage.Cover.View = shot.Map;
                shot.View(_camera);
                _previewer.Stage.Settle();
                if (shot.Before != null) yield return shot.Before();
                shot.View(_camera);
                _previewer.Stage.Moguls.Refresh(400);
                yield return null;
                if (_dayLight.HasValue) _previewer.Stage.Sky.Show(RenderSettings.sun != null ? RenderSettings.sun : UnityEngine.Object.FindAnyObjectByType<Light>(), new Noon(_previewer.Current, _dayLight.Value), 0f, 0f, float.PositiveInfinity, 0f);
                if (_dayLight.HasValue) Shader.SetGlobalFloat("_LampCount", 0f);
                foreach (var size in shot.Small ? new[] { new Vector2Int(1280, 720) } : new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720) }) Save(shot.Name, size);
                _previewer.Current.HourOfDay = before;
            }

            _previewer.Stage.Cover.View = SnowMapView.None;
        }

        void Save(string name, Vector2Int size)
        {
            if (!_targets.TryGetValue(size, out var target)) _targets[size] = target = new RenderTexture(new RenderTextureDescriptor(size.x, size.y, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
            _camera.targetTexture = target;
            _camera.Render();
            _camera.targetTexture = null;
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var picture = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
            picture.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(_folder, $"{name}-{size.y}.png"), picture.EncodeToPNG());
            UnityEngine.Object.Destroy(picture);
        }

        /// <summary>The same mountain with the light of another hour.</summary>
        sealed class Noon : IMountainConditions
        {
            readonly IMountainConditions _of;
            public Noon(IMountainConditions of, double hour) => (_of, HourOfDay) = (of, hour);
            public double HourOfDay { get; }
            public int SnowVersion => _of.SnowVersion;
            public IReadOnlyList<SnowSegmentView> SegmentsOf(int trailId) => _of.SegmentsOf(trailId);
            public double NaturalDepthCm(MapPoint point) => _of.NaturalDepthCm(point);
            public double NaturalCover(MapPoint point) => _of.NaturalCover(point);
            public DateTime Date => _of.Date;
            public Core.Sky.Daylight Daylight => _of.Daylight;
            public Core.Weather.DayWeather Weather => _of.Weather;
            public double TemperatureAt(double elevationMeters) => _of.TemperatureAt(elevationMeters);
            public double SnowfallCmPerHour(double elevationMeters) => _of.SnowfallCmPerHour(elevationMeters);
            public double RainMmPerHour(double elevationMeters) => _of.RainMmPerHour(elevationMeters);
            public IReadOnlyList<SnowmakerView> Snowmakers => _of.Snowmakers;
            public IReadOnlyList<GroomerView> Groomers => _of.Groomers;
            public IReadOnlyList<ReservoirView> Reservoirs => _of.Reservoirs;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var target in _targets.Values) UnityEngine.Object.Destroy(target);
            _targets.Clear();
        }
    }
}
#endif
