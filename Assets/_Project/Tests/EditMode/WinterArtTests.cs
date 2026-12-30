using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Sky;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Winter;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The M10 art on its own (docs/M10_ART.md): what it reads of the shared contract and when, the map the snow is painted from,
    /// the light of the hours, and the shapes of the equipment. How it looks is for the pictures of tools/winter_art.sh.
    /// </summary>
    public sealed class WinterArtTests
    {
        /// <summary>A mountain that counts how often it is asked.</summary>
        sealed class Mountain : IMountainConditions
        {
            public readonly Dictionary<int, SnowSegmentView[]> Segments = new Dictionary<int, SnowSegmentView[]>();
            public int SegmentsAsked, DepthsAsked;
            public double Depth = 60.0, Rain, Snow;
            public int SnowVersion { get; set; } = 1;

            public IReadOnlyList<SnowSegmentView> SegmentsOf(int trailId)
            {
                SegmentsAsked++;
                return Segments.TryGetValue(trailId, out var s) ? s : Array.Empty<SnowSegmentView>();
            }

            public double NaturalDepthCm(MapPoint point)
            {
                DepthsAsked++;
                return Depth;
            }

            public double NaturalCover(MapPoint point) => Math.Min(1.0, Depth / 10.0);
            public DateTime Date { get; set; } = new DateTime(2026, 12, 21);
            public double HourOfDay { get; set; } = 12.0;
            public Daylight Daylight => Daylight.On(Date);
            public DayWeather Weather { get; set; } = new DayWeather(-10, -3, cloud: 0.1);
            public double TemperatureAt(double elevationMeters) => -6.0;
            public double SnowfallCmPerHour(double elevationMeters) => Snow;
            public double RainMmPerHour(double elevationMeters) => Rain;
            public IReadOnlyList<SnowmakerView> Snowmakers => Array.Empty<SnowmakerView>();
            public IReadOnlyList<GroomerView> Groomers => Array.Empty<GroomerView>();
            public IReadOnlyList<ReservoirView> Reservoirs => Array.Empty<ReservoirView>();
        }

        [SetUp]
        public void SetUp() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        static BuiltTrail Trail(int id, double width, params MapPoint[] line) =>
            new BuiltTrail(id, line, line, width, ExclusionZone.Path(BuiltTrail.ClearingName(id), ExclusionKind.Clearing, line, width, 0), 0, name: "Run " + id);

        static SnowSegmentView[] Segments(int trail, double length, params SnowCondition[] conditions) =>
            conditions.Select((c, i) => new SnowSegmentView(trail, i, length * i / conditions.Length, length * (i + 1) / conditions.Length, c, 40.0, 10.0, c == SnowCondition.Moguls ? 1.0 : 0.0, 0.0, false)).ToArray();

        // ---- Colors and icons ----

        [Test]
        public void EveryCondition_HasItsOwnColorAndAnIconToTellItApartWithoutColor()
        {
            string sheet = File.ReadAllText("Assets/_Project/Interface/SnowIcons.uss");
            var seen = new HashSet<string>();
            foreach (SnowCondition condition in Enum.GetValues(typeof(SnowCondition)))
            {
                string icon = SnowStyle.IconOf(condition), hex = "#" + ColorUtility.ToHtmlStringRGB(SnowStyle.ColorOf(condition));
                Assert.IsTrue(seen.Add(icon) && seen.Add(hex), $"{condition}: its own icon and color");
                StringAssert.Contains($".icon--{icon} {{ background-image: url(\"SnowIcons/{icon}.svg\"); }}", sheet);
                StringAssert.Contains($".snow-chip--{icon.Substring("snow-".Length)} {{ background-color: {hex};", sheet, "the interface shows the color of the map");
                Assert.IsNotNull(AssetDatabase.LoadMainAssetAtPath($"Assets/_Project/Interface/SnowIcons/{icon}.svg"), icon);
                Assert.GreaterOrEqual(Contrast(SnowStyle.InkOf(condition), SnowStyle.ColorOf(condition)), 3f, $"{condition}: icon on its color");
            }

            Assert.AreEqual(SnowStyle.Conditions, Enum.GetValues(typeof(SnowCondition)).Length);
        }

        static float Contrast(Color a, Color b)
        {
            float Light(Color c) => 0.2126f * c.linear.r + 0.7152f * c.linear.g + 0.0722f * c.linear.b + 0.05f;
            return Mathf.Max(Light(a), Light(b)) / Mathf.Min(Light(a), Light(b));
        }

        [Test]
        public void DepthScale_RunsWithoutStepsAndStopsAtItsEnds()
        {
            Assert.AreEqual(SnowStyle.DepthColor(0f), SnowStyle.DepthColor(-5f));
            Assert.AreEqual(SnowStyle.DepthColor(SnowStyle.DeepCm), SnowStyle.DepthColor(400f));
            for (float cm = 0f; cm < SnowStyle.DeepCm; cm += 0.5f)
            {
                Color a = SnowStyle.DepthColor(cm), b = SnowStyle.DepthColor(cm + 0.5f);
                Assert.Less(Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b), 0.06f, $"at {cm} cm");
            }
        }

        // ---- The map of the segments ----

        [Test]
        public void TrailMap_KnowsTrailSegmentAndPlaceAcross_AndAJoiningTrailGivesWay()
        {
            var main = new TrailLine(Trail(1, 30, new MapPoint(500, 1500), new MapPoint(500, 500)), Segments(1, 1000, SnowCondition.Powder, SnowCondition.Icy, SnowCondition.Slush, SnowCondition.Moguls));
            var side = new TrailLine(Trail(2, 24, new MapPoint(900, 1000), new MapPoint(500, 1000)), Segments(2, 400, SnowCondition.Groomed, SnowCondition.Groomed));
            var map = new TrailSnowMap(2000.0);
            map.Paint(new[] { side, main });

            Assert.AreEqual(1, map.TrailAt(new MapPoint(500, 700), out float share));
            Assert.AreEqual(1f, share, 1e-5f);
            Assert.AreEqual(0, map.TrailAt(new MapPoint(750, 1003), out _));
            Assert.AreEqual(-1, map.TrailAt(new MapPoint(1500, 300), out _), "off the trails");
            foreach (double north in new[] { 980.0, 1000.0, 1020.0 })
                foreach (double east in new[] { 490.0, 500.0, 510.0 }) Assert.AreEqual(1, map.TrailAt(new MapPoint(east, north), out _), $"the main run keeps its snow where the other joins ({east}, {north})");

            Assert.AreEqual(2.5, main.Coordinate(625), 1e-9);
            Assert.AreEqual(625, main.Along(2.5), 1e-9);
            Assert.AreEqual(6.0, main.Nearest(new MapPoint(494, 875), out double along, out double across), 1e-9);
            Assert.AreEqual(625, along, 1e-9);
            Assert.AreEqual(6.0, across, 1e-9, "west is to the right going south");
            int texel = TrailSnowMap.Channels * ((int)(875 / map.MetersPerTexel) * map.Size + (int)(494 / map.MetersPerTexel));
            Assert.AreEqual(2.5, map.Texels[texel + 1] / 65535.0 * 256.0, 0.02);
            Assert.AreEqual(6.0, (map.Texels[texel + 2] / 65535.0 - 0.5) * 128.0, 2.0, "within a texel");
        }

        [Test]
        public void TrailMap_RunsOnEvenlyToTheEnds_WhateverCornersTheLineHasThere()
        {
            var points = new[] { new MapPoint(500, 1000), new MapPoint(500, 992), new MapPoint(501, 984), new MapPoint(503, 700), new MapPoint(505, 688), new MapPoint(505, 680) };
            double length = 0.0;
            for (int i = 1; i < points.Length; i++) length += Math.Sqrt(Math.Pow(points[i].East - points[i - 1].East, 2) + Math.Pow(points[i].North - points[i - 1].North, 2));
            var trail = new TrailLine(Trail(1, 30, points), Segments(1, length, SnowCondition.Moguls, SnowCondition.Moguls));
            var map = new TrailSnowMap(2000.0);
            map.Paint(new[] { trail });
            for (double north = 682.0; north < 998.0; north += 3.0)
            for (double east = 492.0; east <= 512.0; east += 5.0)
            {
                int x = (int)(east / map.MetersPerTexel), y = (int)(north / map.MetersPerTexel), texel = TrailSnowMap.Channels * (y * map.Size + x);
                trail.Nearest(new MapPoint((x + 0.5) * map.MetersPerTexel, (y + 0.5) * map.MetersPerTexel), out double along, out double across);
                Assert.AreEqual(trail.Coordinate(along), map.Texels[texel + 1] / 65535.0 * 256.0, 0.01, $"along at ({east}, {north})");
                Assert.AreEqual(across, (map.Texels[texel + 2] / 65535.0 - 0.5) * 128.0, 0.01, $"across at ({east}, {north})");
                Assert.AreEqual(Math.Min(64.0, Math.Min(along, length - along)), map.Texels[texel + 3] / 65535.0 * 64.0, 0.01, $"to the end at ({east}, {north})");
            }
        }

        [TestCase(7f)]
        [TestCase(20f)]
        public void Moguls_AreSoftMoundsInLooseGroups_AndMostOfTheRunStaysSmooth(float half)
        {
            float high = 0f, steepest = 0f;
            int count = 0, raised = 0;
            for (float along = 100f; along <= 1100f; along += 0.5f)
            for (float across = -half; across <= half; across += 0.5f, count++)
            {
                float height = MogulField.HeightOf(across, along, half);
                Assert.GreaterOrEqual(height, 0f);
                high = Mathf.Max(high, height);
                steepest = Mathf.Max(steepest, Mathf.Abs(MogulField.HeightOf(across, along + 0.05f, half) - height) / 0.05f);
                if (height > 0.05f) raised++;
            }

            Assert.That(high, Is.InRange(0.35f, 0.75f));
            Assert.That(raised / (float)count, Is.InRange(0.15f, 0.45f), "mounds here and there, never wall to wall");
            Assert.Less(steepest, 0.8f, "soft: no creases and no walls");
        }

        // ---- What it reads, and when ----

        [Test]
        public void SnowCover_AsksForTheSnowOnlyWhenItsVersionChanged_AndLeavesNothingBehind()
        {
            var network = new TrailNetwork();
            network.Add(Trail(network.TakeId(), 30, new MapPoint(600, 1500), new MapPoint(600, 500)));
            var mountain = new Mountain();
            var list = Segments(1, 1000, SnowCondition.Powder, SnowCondition.Moguls);
            mountain.Segments[1] = list;
            var cover = new GameObject("Cover").AddComponent<SnowCoverView>();
            cover.Show(mountain, network);
            for (int i = 0; i < 20; i++) cover.Show(mountain, network);
            int asked = mountain.SegmentsAsked, depths = mountain.DepthsAsked;
            for (int i = 0; i < 20; i++) cover.Show(mountain, network);
            Assert.AreEqual(asked, mountain.SegmentsAsked, "same version: nothing asked");
            Assert.AreEqual(depths, mountain.DepthsAsked);
            Assert.AreEqual(1f, cover.MogulsOf(0, 1), 1e-5f);
            Assert.AreEqual(0f, cover.MogulsOf(0, 0), 1e-5f);

            // The list is the simulation's to change; what is shown is a copy.
            list[1] = Segments(1, 1000, SnowCondition.Powder, SnowCondition.Icy)[1];
            cover.Show(mountain, network);
            Assert.AreEqual(SnowCondition.Moguls, cover.SnowOf(0)[1].Condition);
            int changes = 0;
            cover.Changed += () => changes++;
            mountain.SnowVersion++;
            cover.Show(mountain, network);
            Assert.AreEqual(SnowCondition.Icy, cover.SnowOf(0)[1].Condition);
            Assert.AreEqual(1, changes);
            Assert.AreEqual(1f, Shader.GetGlobalVector("_WinterSnow").x);

            cover.enabled = false;
            typeof(SnowCoverView).GetMethod("OnDisable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(cover, null); // edit mode calls none by itself
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_WinterSnow"), "without a winter the shaders draw what they drew before M10");
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_WinterTable"));
        }

        [Test]
        public void FallingSnowAndRain_GrowWithTheWeatherOfTheContract()
        {
            Assert.AreEqual(0f, WinterStage.SnowStrength(0f));
            Assert.AreEqual(0f, WinterStage.RainStrength(-1f));
            float light = WinterStage.SnowStrength(3f / 24f), moderate = WinterStage.SnowStrength(8f / 24f), heavy = WinterStage.SnowStrength(15f / 24f), storm = WinterStage.SnowStrength(40f / 24f);
            Assert.IsTrue(light > 0.1f && moderate > light + 0.1f && heavy > moderate + 0.1f && storm > heavy + 0.1f && storm <= 1f, $"{light} {moderate} {heavy} {storm}");
            Assert.Greater(WinterStage.RainStrength(15f / 24f), WinterStage.RainStrength(4f / 24f) + 0.2f);
        }

        // ---- The light ----

        static Light Sun()
        {
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.97f, 0.92f);
            light.intensity = 1.05f;
            light.shadowStrength = 0.8f;
            light.transform.rotation = Quaternion.Euler(38f, 200f, 0f);
            return light;
        }

        // Brightness of level snow in the sun and in the shade.
        static (float Lit, float Shade) Snow(Light light)
        {
            Vector4 sky = Shader.GetGlobalVector("_WinterSky");
            var blue = new Color(0.56f, 0.66f, 0.88f).linear;
            float Bright(float r, float g, float b) => 0.2126f * r + 0.7152f * g + 0.0722f * b;
            var sun = light.color.linear * light.intensity;
            float shade = Bright(blue.r * sky.x, blue.g * sky.y, blue.b * sky.z);
            return (Mathf.Max(shade, Bright(sun.r, sun.g, sun.b)), shade);
        }

        [TestCase(0.1)]
        [TestCase(0.95)]
        public void EveryHourOfTheWinter_IsBrightEnoughToBuildInAndNeverBurnsOut(double cloud)
        {
            var light = Sun();
            var sky = new SkyCycle();
            foreach (var date in new[] { new DateTime(2026, 11, 1), new DateTime(2026, 12, 21), new DateTime(2027, 4, 15) })
            {
                Vector3 before = default;
                float lit = 0f;
                for (double hour = 0.0; hour < 24.0; hour += 0.02)
                {
                    sky.Show(light, new Mountain { Date = date, HourOfDay = hour, Weather = new DayWeather(-10, -3, cloud: cloud) }, 0f, 0f, float.PositiveInfinity, 0f);
                    var snow = Snow(light);
                    string at = $"{date:MMM d} {hour:0.00} h, cloud {cloud}";
                    Assert.Less(snow.Lit, 1.08f, "not burnt out: " + at);
                    Assert.Greater(snow.Shade, 0.07f, "never black: " + at);
                    Assert.LessOrEqual(light.transform.forward.y, -0.1f, "light comes from above: " + at);
                    if (hour > 0.0)
                    {
                        Assert.Less(Mathf.Abs(snow.Lit - lit), 0.05f, "no jump: " + at);
                        // Sun and moon change places only while neither shines.
                        if (Vector3.Angle(before, light.transform.forward) > 8f) Assert.Less(light.intensity, 0.08f, at);
                    }

                    (before, lit) = (light.transform.forward, snow.Lit);
                }
            }
        }

        [Test]
        public void Lamps_AreOnAtNightAndOutByDay_AndTheSceneGetsItsOwnLightBack()
        {
            var light = Sun();
            RenderSettings.fogColor = new Color(0.7f, 0.8f, 0.9f);
            RenderSettings.fogStartDistance = 900f;
            var turn = light.transform.rotation;
            var sky = new SkyCycle();
            var mountain = new Mountain { HourOfDay = 12.0 };
            sky.Show(light, mountain, 0f, 0f, float.PositiveInfinity, 0f);
            Assert.AreEqual(0f, sky.Lamps, 1e-3f);
            Assert.AreEqual(1f, sky.Day, 1e-3f);
            mountain.HourOfDay = 21.0;
            sky.Show(light, mountain, 0f, 0f, float.PositiveInfinity, 0f);
            Assert.AreEqual(1f, sky.Lamps, 1e-3f);
            Assert.AreEqual(0f, sky.Day, 1e-3f);

            // In April the sun is still up at half past six, in December the lamps are lit.
            sky.Show(light, new Mountain { HourOfDay = 17.5, Date = new DateTime(2027, 4, 15) }, 0f, 0f, float.PositiveInfinity, 0f);
            Assert.Less(sky.Lamps, 0.05f);
            sky.Show(light, new Mountain { HourOfDay = 17.5 }, 0f, 0f, float.PositiveInfinity, 0f);
            Assert.Greater(sky.Lamps, 0.95f);

            sky.Release();
            Assert.AreEqual(1.05f, light.intensity, 1e-5f);
            Assert.Less(Quaternion.Angle(turn, light.transform.rotation), 0.01f);
            Assert.AreEqual(900f, RenderSettings.fogStartDistance, 1e-3f);
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_WinterSky"));
        }

        [Test]
        public void Lamps_AreKnownToEveryCellTheyReach()
        {
            var random = new System.Random(7);
            float Any(float most) => (float)random.NextDouble() * most;
            var places = Enumerable.Range(0, ResortLamps.Most).Select(i => new Vector4(Any(2000f) - 1000f, Any(500f), Any(1500f) - 1000f, 5f + Any(60f))).ToArray();
            var reached = new float[ResortLamps.Cells * ResortLamps.Cells];
            var grid = ResortLamps.Reach(places, places.Length, reached);
            for (int i = 0; i < places.Length; i++)
                for (int k = 0; k < 200; k++)
                {
                    // Any spot in reach, looked up the way LampLight in Winter.hlsl does.
                    float angle = Any(6.2831853f), away = places[i].w * Mathf.Sqrt(Any(1f));
                    float east = (places[i].x + away * Mathf.Cos(angle) - grid.x) * grid.z, north = (places[i].z + away * Mathf.Sin(angle) - grid.y) * grid.z;
                    Assert.That(east, Is.InRange(0f, ResortLamps.Cells - 0.001f));
                    Assert.That(north, Is.InRange(0f, ResortLamps.Cells - 0.001f));
                    Assert.AreNotEqual(0u, (uint)reached[(int)north * ResortLamps.Cells + (int)east] & (1u << i), $"lamp {i} at {away:0.0} m");
                }

            Assert.Less(reached.Count(c => c > 0f), reached.Length / 4, "most of the mountain needs no lamp");
        }

        [Test]
        public void Lamps_BeyondTheMostAreLeftOutFarthestFirst()
        {
            var camera = new GameObject("Eye").AddComponent<Camera>();
            var lamps = new ResortLamps();
            for (int i = 0; i < 3 * ResortLamps.Most; i++) lamps.Add(new Vector3(0f, 0f, 30f + 20f * i), ResortLamps.Warm, 15f);
            lamps.Commit(camera);
            Assert.AreEqual(ResortLamps.Most, lamps.Count);
            Assert.AreEqual(ResortLamps.Most, Shader.GetGlobalFloat("_LampCount"));
            Assert.AreEqual(30f + 20f * (ResortLamps.Most - 1), Shader.GetGlobalVectorArray("_LampPlace").Take(ResortLamps.Most).Max(p => p.z), 1e-3f);
            lamps.Off();
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_LampCount"));
        }

        // ---- Shapes ----

        [Test]
        public void Equipment_StandsOnTheGround_GrowsByLevel_AndStaysLight()
        {
            float before = 0f;
            for (int level = 1; level <= 3; level++)
            {
                Mesh body = EquipmentMeshes.GunBody(level), far = EquipmentMeshes.GunFar(level);
                Assert.That(body.bounds.min.y, Is.InRange(-0.6f, 0.1f), $"gun {level}");
                Assert.Greater(body.bounds.max.y, before + 0.3f, $"gun {level} is taller than the one before");
                before = body.bounds.max.y;
                Assert.Less(Triangles(body), 4500, $"gun {level}");
                Assert.Less(Triangles(far), 150, $"gun {level} from afar");
            }

            before = 0f;
            foreach (GroomerKind kind in Enum.GetValues(typeof(GroomerKind)))
            {
                var body = EquipmentMeshes.CatBody(kind);
                Assert.Greater(body.bounds.size.z, before, $"{kind} is longer than the one before");
                before = body.bounds.size.z;
                Assert.Less(Triangles(body), 6000, kind.ToString());
            }
        }

        static int Triangles(Mesh mesh) => (int)mesh.GetIndexCount(0) / 3;

        [Test]
        public void Reservoir_HoldsItsWaterAboveTheGround_AndKeepsToItsSite([Values] ChairliftCo.Runtime.Winter.ReservoirSize size, [Values(0f, 0.08f, ReservoirMeshes.SteepestGrade)] float grade)
        {
            float Ground(float x, float z) => grade * x + 0.25f * Mathf.Sin(0.11f * x + 0.07f * z);
            var shape = ReservoirMeshes.Of(size);
            var built = ReservoirMeshes.Build(size, Ground, salt: 4);
            for (float a = 0f; a < 6.28f; a += 0.1f)
                for (float r = 0f; r <= shape.CrestRadius; r += 2f)
                    Assert.Greater(built.FloorY + shape.Depth + 0.01f, Ground(Mathf.Sin(a) * r, Mathf.Cos(a) * r), "the mountain never stands out of the water");
            Assert.Greater(built.FullY, built.FloorY + 1f);
            Assert.Less(built.WaterScale(0f), built.WaterScale(1f));
            foreach (var p in built.Ground.vertices)
            {
                Assert.LessOrEqual(new Vector2(p.x, p.z).magnitude, shape.SiteRadius, $"{size} at {grade:P0}: inside its site");
                Assert.Greater(p.y, Ground(p.x, p.z) - 2.5f);
            }

            Object.DestroyImmediate(built.Ground);
            Object.DestroyImmediate(built.Water);
        }

        [Test]
        public void SnowOnThings_IsMarkedForTheThaw_AndNothingElse()
        {
            var m = new PropMeshBuilder { SnowMark = PropMeshBuilder.SnowOnGround };
            m.Box(Vector3.zero, Vector3.one, new Color(0.86f, 0.90f, 0.97f));
            var mesh = m.ToMesh("snow");
            Assert.IsTrue(mesh.uv2.All(uv => uv.y == PropMeshBuilder.SnowOnGround));
            var plain = new PropMeshBuilder();
            plain.Box(Vector3.zero, Vector3.one, new Color(0.5f, 0.2f, 0.1f));
            var other = plain.ToMesh("wood");
            Assert.IsTrue(other.uv2.Length == 0 || other.uv2.All(uv => uv.y >= 0f));
        }

        [Test]
        public void Prefabs_AreThereAndComplete()
        {
            var stage = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Winter/WinterStage.prefab");
            Assert.IsNotNull(stage);
            Assert.IsNotNull(stage.GetComponent<WinterStage>());
            Assert.IsNotNull(stage.GetComponent<MogulField>());
            foreach (string name in new[] { "SnowGun1", "SnowGun2", "SnowGun3", "GroomerUsed", "GroomerStandard", "GroomerAdvanced", "ReservoirSmall", "ReservoirMedium", "ReservoirLarge" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Winter/{name}.prefab");
                Assert.IsNotNull(prefab, name);
                var made = Object.Instantiate(prefab);
                made.GetComponent<EquipmentModel>().SendMessage("OnEnable");
                var parts = made.GetComponentsInChildren<MeshRenderer>();
                Assert.IsNotEmpty(parts, name);
                Assert.IsTrue(parts.All(p => p.sharedMaterial != null), name);
                Assert.Greater(made.GetComponent<EquipmentModel>().FootprintRadius, 1f);
                Object.DestroyImmediate(made);
            }

            foreach (string name in new[] { "TerrainSnow", "FacetedVertexColor", "SkyGradient", "TrailRibbon", "SignText", "GroomingTrace", "ReservoirWater", "SnowMist", "Precipitation" })
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>($"Assets/_Project/Shaders/{name}.shader");
                Assert.IsFalse(ShaderUtil.ShaderHasError(shader), name + " compiles");
            }
        }
    }
}
