#if CHAIRLIFT_BENCHMARK
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Simulation;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using ChairliftCo.Runtime.Viewing;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ChairliftCo.Runtime.Benchmark
{
    /// <summary>
    /// Measures the built game (Step 13.1). Only in players built by <c>tools/benchmark.sh</c>, never in a release. The command line says what:
    /// <c>-crowd 100,500</c> guests at noon in the demo resort, <c>-maps 2000,4000</c> bare mountains of that many meters a side,
    /// <c>-days 7</c> whole days one after the other (Step 13.8), with <c>-visitors 300</c> each. Every line of the result starts with a kind and is separated by "|".
    /// </summary>
    public sealed class PerformanceRun : MonoBehaviour
    {
        const string DemoScene = "Assets/_Project/Scenes/DemoResort.unity", MountainScene = "Assets/_Project/Scenes/Bootstrap.unity";
        const int WarmFrames = 20, Frames = 150;

        readonly List<string> _lines = new List<string>();
        string _output;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            var go = new GameObject("Performance run");
            DontDestroyOnLoad(go);
            go.AddComponent<PerformanceRun>();
        }

        static string Argument(string name)
        {
            var all = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(all, name);
            return at >= 0 && at + 1 < all.Length ? all[at + 1] : null;
        }

        static int[] Numbers(string name) => (Argument(name) ?? "").Split(',').Where(s => s.Length > 0).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();

        static string N(double v, string format = "0.0") => v.ToString(format, CultureInfo.InvariantCulture);

        void Say(params string[] cells)
        {
            string line = string.Join("|", cells);
            _lines.Add(line);
            Debug.Log(line);
            File.WriteAllLines(_output, _lines);
        }

        IEnumerator Start()
        {
            _output = Argument("-results") ?? Path.Combine(Application.temporaryCachePath, "benchmark.txt");
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Say("MACHINE", SystemInfo.processorType, SystemInfo.processorCount + " cores", SystemInfo.systemMemorySize + " MB", SystemInfo.graphicsDeviceName, SystemInfo.operatingSystem,
                Screen.width + "x" + Screen.height, Application.unityVersion, Application.version, Debug.isDebugBuild ? "development player" : "release player");
            Say("FRAME", "what", "view", "present", "drawn", "median ms", "95% ms", "99% ms", "longest ms", "main thread ms", "of it waiting for the screen", "render thread ms", "graphics card ms", "garbage KB/frame", "triangles", "speed reached", "fixed sum ms", "engine clock against real time", "in front");
            Say("TICK", "guests", "present", "ms per simulated minute", "us per tick", "draw ms", "garbage KB per simulated minute");
            foreach (int crowd in Numbers("-crowd")) yield return Guarded(Crowd(crowd), "crowd " + crowd);
            foreach (int size in Numbers("-maps")) yield return Guarded(Map(size), "map " + size);
            foreach (int days in Numbers("-days")) yield return Guarded(Soak(days), "days " + days);
            if (Argument("-pictures") is string folder) yield return Guarded(Pictures(folder), "pictures");
            if (Argument("-zoom") is string zoom) yield return Guarded(Zoom(zoom), "zoom");
            Say("DONE");
            Application.Quit(0);
        }

        /// <summary>A part that fails is told and does not take the others with it.</summary>
        IEnumerator Guarded(IEnumerator part, string name)
        {
            while (true)
            {
                object next;
                try
                {
                    if (!part.MoveNext()) yield break;
                    next = part.Current;
                }
                catch (Exception e)
                {
                    Say("FAILED", name, e.GetType().Name + ": " + e.Message, (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim());
                    yield break;
                }

                if (next is IEnumerator inner) yield return Guarded(inner, name);
                else yield return next;
            }
        }

        // The demo resort with a crowd

        static IEnumerator Open(string scene)
        {
            void Loaded(Scene s, LoadSceneMode mode)
            {
                var b = Object.FindAnyObjectByType<ResortBusiness>();
                if (b != null) b.OpenAtStart = false; // it opens when the crowd is ready
            }

            SceneManager.sceneLoaded += Loaded;
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            SceneManager.sceneLoaded -= Loaded;
            for (int i = 0; i < 5; i++) yield return null;
        }

        /// <summary>The demo resort at its opening, with room and money for everybody and as well known as so many visitors a day take.</summary>
        static ResortBusiness Ready(int crowd)
        {
            var b = Object.FindAnyObjectByType<ResortBusiness>();
            if (b == null) throw new InvalidOperationException("The scene has no business.");
            b.Traffic.FacilityTool.Funds.Unlimited = true;
            b.FixedWeather = _ => new DayWeather(-9, -4, snowCm: 14);
            for (int day = 0; day < 40 && b.Preparing && !b.CanOpenSeason; day++) b.WaitADay();
            if (b.Operations != null)
            {
                foreach (var trail in b.Operations.Snow.Trails)
                    for (int i = 0; i < trail.Segments.Count; i++) trail.Put(i, new SnowPack { NaturalCm = 100.0 });
                b.Operations.Assess();
            }

            var facilities = b.Traffic.FacilityTool;
            b.Economy.Facilities[(int)FacilityKind.ParkingLot].Levels[1].Adds = new FacilityCapacity(parkingSpaces: 6_000);
            b.Economy.Facilities[(int)FacilityKind.Lodge].Levels[1].Adds = new FacilityCapacity(seats: 1_600, kitchenStations: 120, ticketServers: 160, rentalCounters: 160, rentalSets: 6_000);
            b.Economy.Region.Market.DailyCap = Math.Max(b.Economy.Region.Market.DailyCap, 2 * crowd);
            foreach (var kind in new[] { FacilityKind.ParkingLot, FacilityKind.Lodge })
            {
                var site = facilities.Plan.Sites.First(s => s.Kind == kind);
                if (!facilities.TryUpgrade(site)) throw new InvalidOperationException(facilities.LastMessage);
            }

            b.SetTicketPrice(20);
            Draw(b, crowd);
            return b;
        }

        static void Draw(ResortBusiness b, int crowd)
        {
            double low = 0.0, high = crowd * 6.0;
            for (int i = 0; i < 30; i++)
            {
                double middle = (low + high) / 2.0;
                b.Awareness.Restore(middle, 0.0);
                if (b.Forecast().Total < crowd) low = middle;
                else high = middle;
            }
        }

        static void OpenResort(ResortBusiness b)
        {
            if (!(b.Preparing ? b.OpenSeason() : b.OpenDay())) throw new InvalidOperationException("The resort cannot open: " + b.Phase + ", preparing " + b.Preparing + ", " + (b.Traffic.FacilityTool.FoodBlocker ?? b.CashWarning() ?? "no reason given"));
        }

        IEnumerator Crowd(int crowd)
        {
            yield return Open(DemoScene);
            var b = Ready(crowd);
            OpenResort(b);
            while (b.Traffic.ServiceSeconds < 3.0 * 3600.0)
            {
                b.Traffic.AdvanceTicks(300);
                yield return null;
            }

            int present = b.Guests.Roster.Present;
            b.Clock.SetSpeed(1.0);
            for (int i = 0; i < 10; i++) yield return null;
            for (float until = Time.realtimeSinceStartup + Numbers("-rest").FirstOrDefault(); Time.realtimeSinceStartup < until;) yield return null;

            // What the simulation and the drawing of the guests cost by themselves.
            var ticks = new List<double>();
            var draws = new List<double>();
            long before = GC.GetTotalMemory(false);
            long collected = GC.CollectionCount(0);
            TickLaps.Clear();
            for (int i = 0; i < 5; i++)
            {
                var watch = Stopwatch.StartNew();
                b.Traffic.AdvanceTicks(600);
                ticks.Add(watch.Elapsed.TotalMilliseconds);
            }

            double garbage = GC.CollectionCount(0) == collected ? (GC.GetTotalMemory(false) - before) / 1024.0 / 5.0 : double.NaN;
            for (int i = 0; i < 30; i++)
            {
                var watch = Stopwatch.StartNew();
                b.Traffic.DrawFrame(i / 30.0);
                draws.Add(watch.Elapsed.TotalMilliseconds);
            }

            Say("TICK", N(crowd, "0"), N(present, "0"), N(At(ticks, 0.5), "0.00"), N(At(ticks, 0.5) * 1000.0 / 600.0), N(At(draws, 0.5), "0.00"), N(garbage));
            Say(new[] { "PARTS", N(crowd, "0") }.Concat(Enumerable.Range(0, TickLaps.Names.Length).Select(i => TickLaps.Names[i] + " " + N(TickLaps.Milliseconds(i) / 5.0, "0.00"))).ToArray());

            var camera = Object.FindAnyObjectByType<OrbitCameraController>();
            var lift = b.Traffic.LiftsInUse().OrderByDescending(l => l.Operation.Queue.Count).First();
            foreach (double speed in new[] { 1.0, 100.0, 420.0 })
            {
                b.Clock.SetSpeed(speed);
                camera.Look(camera.Rig.Home);
                yield return Measure("crowd " + crowd + " at " + N(speed, "0") + "x", "whole mountain", b.Traffic.View);
            }

            b.Clock.SetSpeed(1.0);
            camera.Look(Toward(camera, b.Traffic.Terrain, lift.Lower.Center, 90.0, 30.0));
            yield return Measure("crowd " + crowd + " at 1x", "at the busiest lift", b.Traffic.View);
            yield return Memory("crowd " + crowd);
        }

        static CameraPose Toward(OrbitCameraController camera, TerrainView terrain, MapPoint at, double distance, double pitch)
        {
            var world = terrain.HeightField.Frame.MapToWorld(at, terrain.Query.HeightAt(at));
            return new CameraPose(new Vector3d(world.X, world.Y, world.Z), 0.0, pitch, distance);
        }

        // Mountains of other sizes (Step 15.2, taken early)

        IEnumerator Map(int size)
        {
            yield return Open(MountainScene);
            var terrain = Object.FindAnyObjectByType<TerrainView>();
            var forest = Object.FindAnyObjectByType<ForestView>();
            var camera = Object.FindAnyObjectByType<OrbitCameraController>();
            // A larger map is a higher mountain: as steep as today's, no higher than the Alps from a valley floor.
            double top = 400.0 + Math.Min(2200.0, 700.0 * size / 2000.0);
            var settings = new MountainSettings { ReserveBase = false };
            settings.PeakElevationMinMeters = 400.0 + (settings.PeakElevationMinMeters - 400.0) * (top - 400.0) / 700.0;
            settings.PeakElevationMaxMeters = 400.0 + (settings.PeakElevationMaxMeters - 400.0) * (top - 400.0) / 700.0;
            var frame = new MapFrame(size, 4.0, 400.0, top);
            var watch = Stopwatch.StartNew();
            var mountain = MountainGenerator.Generate(frame, settings);
            double generate = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            terrain.Build(mountain.Field);
            double build = watch.Elapsed.TotalMilliseconds;
            for (int i = 0; i < 5; i++) yield return null;
            Say("MAP", size + " m", "samples " + frame.SampleCount, "trees " + (forest != null && forest.Trees != null ? forest.Trees.Count : 0), "generate ms " + N(generate, "0"), "terrain and forest ms " + N(build, "0"));

            camera.Terrain = terrain;
            camera.EnsureRig();
            camera.Rig.Settings.MaxDistanceMeters = Math.Max(3500.0, 1.75 * size);
            var middle = new MapPoint(size / 2.0, size * 0.45);
            var view = camera.GetComponent<Camera>();
            view.farClipPlane = Mathf.Max(view.farClipPlane, 3.5f * size);
            camera.Look(Toward(camera, terrain, middle, size, 40.0));
            yield return Measure("map " + size, "whole mountain", null);
            camera.Look(Toward(camera, terrain, middle, 700.0, 30.0));
            yield return Measure("map " + size, "from 700 m", null);
            camera.Look(Toward(camera, terrain, middle, 150.0, 20.0));
            yield return Measure("map " + size, "from 150 m", null);
            yield return Memory("map " + size);
        }

        /// <summary>The same views with every tree in full and with the simpler ones from afar (Step 13.4), and how much they differ.</summary>
        IEnumerator Pictures(string folder)
        {
            Directory.CreateDirectory(folder);
            yield return Open(DemoScene);
            var terrain = Object.FindAnyObjectByType<TerrainView>();
            var forest = Object.FindAnyObjectByType<ForestView>();
            var camera = Object.FindAnyObjectByType<OrbitCameraController>();
            float usual = forest.DetailMetersPerPixel;
            Say("PICTURE", "meters away", "mean difference of a pixel (of 255)", "brightness in full", "brightness as drawn");
            foreach (double distance in new[] { 3000.0, 2000.0, 1400.0, 1000.0, 700.0, 450.0, 200.0 })
            {
                camera.Look(Toward(camera, terrain, new MapPoint(1000, 900), distance, distance > 1500.0 ? 40.0 : 28.0));
                var both = new Color32[2][];
                for (int k = 0; k < 2; k++)
                {
                    forest.DetailMetersPerPixel = k == 0 ? 0f : usual;
                    for (int f = 0; f < 8; f++) yield return null;
                    yield return new WaitForEndOfFrame();
                    var picture = ScreenCapture.CaptureScreenshotAsTexture();
                    both[k] = picture.GetPixels32();
                    File.WriteAllBytes(Path.Combine(folder, N(distance, "0000") + (k == 0 ? " full" : " drawn") + ".png"), picture.EncodeToPNG());
                    Object.Destroy(picture);
                }

                double Bright(Color32[] all) => all.Average(c => (c.r + c.g + c.b) / 3.0);
                Say("PICTURE", N(distance, "0"), N(both[0].Zip(both[1], (p, q) => (Math.Abs(p.r - q.r) + Math.Abs(p.g - q.g) + Math.Abs(p.b - q.b)) / 3.0).Average(), "0.00"), N(Bright(both[0]), "0.00"), N(Bright(both[1]), "0.00"));
            }
        }

        /// <summary>
        /// Comes closer in steps of 2 % while the time stands still, with every tree in full and as drawn. A part that jumps when it changes to the
        /// full tree or guest makes one step differ from the last more than its neighbors do.
        /// </summary>
        IEnumerator Zoom(string folder)
        {
            Directory.CreateDirectory(folder);
            yield return Open(DemoScene);
            var b = Ready(200);
            OpenResort(b);
            while (b.Traffic.ServiceSeconds < 2.0 * 3600.0) b.Traffic.AdvanceTicks(300);
            b.Clock.Pause();
            var forest = Object.FindAnyObjectByType<ForestView>();
            var camera = Object.FindAnyObjectByType<OrbitCameraController>();
            var lift = b.Traffic.LiftsInUse().OrderByDescending(l => l.Operation.Queue.Count).First();
            float usual = forest.DetailMetersPerPixel;
            Say("ZOOM", "trees", "steps", "usual change of a pixel (of 255)", "largest change", "largest against the steps beside it", "at meters");
            for (int k = 0; k < 2; k++)
            {
                forest.DetailMetersPerPixel = k == 0 ? 0f : usual;
                var changes = new List<double>();
                var at = new List<double>();
                Color32[] last = null;
                int n = 0;
                for (double distance = 1300.0; distance > 180.0; distance *= 0.98, n++)
                {
                    camera.Look(Toward(camera, b.Traffic.Terrain, lift.Lower.Center, distance, 30.0));
                    for (int f = 0; f < 3; f++) yield return null;
                    yield return new WaitForEndOfFrame();
                    var picture = ScreenCapture.CaptureScreenshotAsTexture();
                    var now = picture.GetPixels32();
                    if (k == 1 && n % 8 == 0) File.WriteAllBytes(Path.Combine(folder, N(distance, "0000") + ".png"), picture.EncodeToPNG());
                    Object.Destroy(picture);
                    if (last != null)
                    {
                        double sum = 0.0;
                        for (int i = 0; i < now.Length; i++) sum += Math.Abs(now[i].r - last[i].r) + Math.Abs(now[i].g - last[i].g) + Math.Abs(now[i].b - last[i].b);
                        changes.Add(sum / 3.0 / now.Length);
                        at.Add(distance);
                    }

                    last = now;
                }

                double jump = 0.0, where = 0.0;
                for (int i = 1; i + 1 < changes.Count; i++)
                {
                    double against = changes[i] / Math.Max(0.01, 0.5 * (changes[i - 1] + changes[i + 1]));
                    if (against > jump) (jump, where) = (against, at[i]);
                }

                Say("ZOOM", k == 0 ? "in full" : "as drawn", N(changes.Count, "0"), N(At(changes, 0.5), "0.00"), N(changes.Max(), "0.00"), N(jump, "0.00"), N(where, "0"));
            }
        }

        // Days one after the other (Step 13.8)

        IEnumerator Soak(int days)
        {
            Say("DAY", "day", "visitors", "admitted", "recovered", "still here", "cash cents", "ledger adds up", "managed MB", "all memory MB", "figures", "ms");
            yield return Open(DemoScene);
            int crowd = Numbers("-visitors").FirstOrDefault();
            crowd = crowd > 0 ? crowd : 300;
            var b = Ready(crowd);
            for (int i = 0; i < days && b.SeasonEnded == null; i++)
            {
                var watch = Stopwatch.StartNew();
                OpenResort(b);
                b.Clock.FlatOut = false;
                while (b.Phase == DayPhase.Open)
                {
                    b.Traffic.AdvanceTicks(600);
                    b.CloseDay();
                    yield return null;
                }

                double ms = watch.Elapsed.TotalMilliseconds;
                foreach (var why in b.Traffic.Departures.Where(d => d.Kind == Core.Guests.DepartureKind.Recovered).GroupBy(d => d.Where + ": " + d.Reason).OrderByDescending(g => g.Count()).Take(4))
                    Say("BROUGHT DOWN", N(why.Count(), "0"), why.Key, "between " + N(why.Min(d => d.Seconds) / 3600.0, "0.00") + " and " + N(why.Max(d => d.Seconds) / 3600.0, "0.00") + " h");
                var day = b.LastDay;
                b.SkipToMorning();
                Draw(b, crowd); // as many every day, so that what grows is not the crowd
                for (int f = 0; f < 5; f++) yield return null;
                GC.Collect();
                var ledger = b.Funds.Ledger;
                Say("DAY", N(day.Day, "0"), N(day.Visitors.Visitors, "0"), N(day.Visitors.Admitted, "0"), N(day.Visitors.Recovered, "0"), N(b.Guests.Roster.Present, "0"), N(b.Funds.BalanceCents, "0"),
                    ledger.OpeningCents + ledger.Entries.Sum(e => e.CashCents) == ledger.CashCents ? "yes" : "NO", N(GC.GetTotalMemory(true) / 1048576.0), N(Profiler.GetTotalAllocatedMemoryLong() / 1048576.0),
                    N(b.Traffic.View != null ? b.Traffic.View.ObjectCount : 0, "0"), N(ms, "0"));
            }
        }

        // Measuring

        static double At(List<double> all, double share) => all.OrderBy(x => x).ElementAt(Math.Min(all.Count - 1, (int)(share * all.Count)));

        IEnumerator Measure(string what, string view, Guests.GuestFiguresView figures)
        {
            using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            for (int i = 0; i < WarmFrames; i++) yield return null;
            var times = new List<double>();
            List<double> main = new List<double>(), waits = new List<double>(), render = new List<double>(), card = new List<double>();
            var timing = new FrameTiming[1];
            double bytes = 0.0;
            var sums = new List<double>();
            var clock = Object.FindAnyObjectByType<SimulationClockDriver>();
            double simulated = clock != null ? clock.Clock.ElapsedSeconds : 0.0, began = Time.realtimeSinceStartupAsDouble;
            long held = GC.GetTotalMemory(false);
            double engine = Time.unscaledTimeAsDouble;
            int front = 0;
            var frame = Stopwatch.StartNew();
            for (int i = 0; i < Frames; i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
                times.Add(frame.Elapsed.TotalMilliseconds); // not Time.unscaledDeltaTime: Unity evens that out to the screen's pace
                frame.Restart();
                if (Application.isFocused) front++;
                if (i % 10 == 0) sums.Add(FixedSum());
                long now = GC.GetTotalMemory(false);
                bytes += Math.Max(0L, now - held);
                held = now;
                if (FrameTimingManager.GetLatestTimings(1, timing) == 0) continue;
                main.Add(timing[0].cpuMainThreadFrameTime);
                waits.Add(timing[0].cpuMainThreadPresentWaitTime);
                render.Add(timing[0].cpuRenderThreadFrameTime);
                if (timing[0].gpuFrameTime > 0.0) card.Add(timing[0].gpuFrameTime);
            }

            sums.Sort();
            double reached = clock != null ? (clock.Clock.ElapsedSeconds - simulated) / (Time.realtimeSinceStartupAsDouble - began) : 0.0;
            string Middle(List<double> all) => all.Count == 0 ? "?" : N(At(all, 0.5), "0.00");

            var guests = Object.FindAnyObjectByType<ResortGuests>();
            Say("FRAME", what, view, N(guests != null ? guests.Roster.Present : 0, "0"), N(figures != null ? figures.ShownCount : 0, "0"), N(At(times, 0.5), "0.00"), N(At(times, 0.95), "0.00"), N(At(times, 0.99), "0.00"), N(times.Max(), "0.00"),
                Middle(main), Middle(waits), Middle(render), Middle(card), N(bytes / Frames / 1024.0), triangles.Valid ? N(triangles.LastValue, "0") : "?", N(reached), N(sums[sums.Count / 2], "0.000"),
                N((Time.unscaledTimeAsDouble - engine) / (Time.realtimeSinceStartupAsDouble - began), "0.00"), front == Frames ? "yes" : front == 0 ? "no" : "at times");
        }

        /// <summary>
        /// How long the same small sum takes. It must be the same in every line: where it takes longer the computer was saving power or busy
        /// with something else, and the line's other figures say nothing about the game.
        /// </summary>
        double FixedSum()
        {
            var watch = Stopwatch.StartNew();
            double x = 0.5;
            for (int i = 0; i < 40_000; i++) x = 3.7 * x * (1.0 - x);
            double ms = watch.Elapsed.TotalMilliseconds;
            _kept += x; // so that it is not left out
            return ms;
        }

        double _kept;

        IEnumerator Memory(string what)
        {
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            Say("MEMORY", what, "managed MB " + N(GC.GetTotalMemory(true) / 1048576.0), "engine MB " + N(Profiler.GetTotalAllocatedMemoryLong() / 1048576.0), "graphics MB " + N(Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576.0));
        }
    }
}
#endif
