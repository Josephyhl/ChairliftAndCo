using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// M2 gate: "The base, ridge and forest corridors remain distinguishable without overlays." Renders the
    /// home view of the default seed with the real materials, sky, sun and haze (slope overlay off) and
    /// measures, on the image, that the base pad is open snow among trees, that the starter lift line reads
    /// as a cleared corridor through forest, and that every ridge shows a lit and a shaded side.
    /// Tree pixels = pixels that change when the forest is removed and are dark (not just tree shadow).
    /// </summary>
    public class M2GateTests
    {
        const int Width = 1600, Height = 900;

        GameObject _terrainObject, _cameraObject, _lightObject;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_terrainObject);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_lightObject);
            ShaderUtil.allowAsyncCompilation = _async;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void HomeView_BaseRidgesAndForestCorridorsAreDistinguishableWithoutOverlays()
        {
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null), "rendering checks need a graphics device");

            // The bootstrap scene's look, built here so the check does not depend on the saved scene.
            SceneLook.ApplyEnvironment(BootstrapSceneSetup.EnsureSkyMaterial());
            _lightObject = new GameObject("Sun");
            var sun = _lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            SceneLook.ApplySun(sun);

            _terrainObject = new GameObject("Terrain");
            var terrain = _terrainObject.AddComponent<TerrainView>();
            var serializedTerrain = new SerializedObject(terrain);
            serializedTerrain.FindProperty("material").objectReferenceValue = BootstrapSceneSetup.EnsureTerrainMaterial();
            serializedTerrain.FindProperty("overlayMaterial").objectReferenceValue = BootstrapSceneSetup.EnsureOverlayMaterial();
            serializedTerrain.ApplyModifiedPropertiesWithoutUndo();
            var forest = _terrainObject.AddComponent<ForestView>();
            var serializedForest = new SerializedObject(forest);
            serializedForest.FindProperty("material").objectReferenceValue = BootstrapSceneSetup.EnsureConiferMaterial();
            serializedForest.ApplyModifiedPropertiesWithoutUndo();
            forest.Terrain = terrain;
            var mountain = terrain.Generate();
            Assert.IsFalse(terrain.SlopeOverlayVisible, "no overlay");
            Assert.That(forest.Trees.Count, Is.GreaterThan(5000));

            // Home view (OrbitCameraController): focus map (1,000, 900) m, yaw 0, pitch 40°, 2,000 m.
            _cameraObject = new GameObject("Camera");
            var camera = _cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 50f;
            camera.nearClipPlane = 0.5f;
            camera.farClipPlane = SceneLook.CameraFarClipMeters;
            camera.clearFlags = CameraClearFlags.Skybox;
            var query = terrain.Query;
            var frame = mountain.Field.Frame;
            Vector3 World(MapPoint p) => frame.MapToWorld(p, query.HeightAt(p)).ToVector3();
            var rotation = Quaternion.Euler(40f, 0f, 0f);
            camera.transform.SetPositionAndRotation(World(new MapPoint(1000, 900)) - rotation * Vector3.forward * 2000f, rotation);
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            camera.targetTexture = target;

            try
            {
                var sites = forest.StarterSites;
                var withForest = Render(camera, target);
                forest.Clear();
                var bare = Render(camera, target);

                bool IsTree(int x, int y)
                {
                    int i = y * Width + x;
                    var a = withForest[i];
                    var b = bare[i];
                    int diff = Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                    return diff > 30 && Luminance(a) < 0.45f;
                }

                bool TryPixel(MapPoint p, out int x, out int y)
                {
                    var s = camera.WorldToScreenPoint(World(p));
                    x = (int)s.x;
                    y = (int)s.y;
                    return s.z > 0 && x >= 0 && y >= 0 && x < Width && y < Height;
                }

                double TreeShare(IEnumerable<MapPoint> points)
                {
                    int all = 0, trees = 0;
                    foreach (var p in points)
                    {
                        if (!TryPixel(p, out int x, out int y)) continue;
                        all++;
                        if (IsTree(x, y)) trees++;
                    }

                    Assert.That(all, Is.GreaterThan(30), "the region is in view");
                    return (double)trees / all;
                }

                // Base: the pad is open snow; the land around it is wooded.
                var pad = mountain.BaseSite.Pad;
                var mask = sites.ToMask();
                double padShare = TreeShare(Grid(pad, 2.0));
                double aroundShare = TreeShare(Grid(pad.Inflate(150), 3.0).Where(p =>
                    pad.DistanceTo(p) > 40 && !mask.TryFindZone(p, out _) && mask.Zones.All(z => z.DistanceTo(p) > 25)));
                TestContext.WriteLine($"Base pad: tree pixels {padShare:P1} on the pad, {aroundShare:P1} around it");
                Assert.That(padShare, Is.LessThan(0.02), "no trees on the base pad");
                Assert.That(aroundShare, Is.GreaterThan(Math.Max(0.08, 5 * padShare)), "the pad stands out as a clearing");

                // Forest corridor: the starter lift line is cleared; forest stands either side.
                var bottom = sites.LiftBottom;
                var top = sites.LiftTop;
                var inside = new List<MapPoint>();
                var beside = new List<MapPoint>();
                for (double north = pad.MaxNorth + 30; north < top.North - 20; north += 2)
                {
                    for (double east = -6; east <= 6; east += 2) inside.Add(new MapPoint(bottom.East + east, north));
                    for (double east = 35; east <= 75; east += 4)
                    {
                        beside.Add(new MapPoint(bottom.East + east, north));
                        beside.Add(new MapPoint(bottom.East - east, north));
                    }
                }

                double insideShare = TreeShare(inside);
                double besideShare = TreeShare(beside);
                TestContext.WriteLine($"Lift line: tree pixels {insideShare:P1} inside the corridor, {besideShare:P1} 35–75 m beside it");
                Assert.That(insideShare, Is.LessThan(0.03), "the corridor is cleared");
                Assert.That(besideShare, Is.GreaterThan(Math.Max(0.06, 4 * insideShare)), "forest on either side makes the corridor visible");

                // Ridges: each crest separates a lit side from a shaded side (snow or rock, trees excluded).
                Assert.That(mountain.RidgeEnds.Count, Is.InRange(2, 3));
                for (int r = 0; r < mountain.RidgeEnds.Count; r++)
                {
                    var end = mountain.RidgeEnds[r];
                    var differences = new List<double>();
                    for (double t = 0.35; t <= 0.75; t += 0.05)
                    {
                        var along = new MapPoint(mountain.Summit.East + t * (end.East - mountain.Summit.East), mountain.Summit.North + t * (end.North - mountain.Summit.North));
                        // Crest: the highest point across the ridge within 150 m (across = east–west).
                        var crest = along;
                        for (double offset = -150; offset <= 150; offset += 4)
                        {
                            var p = new MapPoint(along.East + offset, along.North);
                            if (query.HeightAt(p) > query.HeightAt(crest)) crest = p;
                        }

                        double west = SideLuminance(new MapPoint(crest.East - 45, crest.North));
                        double east = SideLuminance(new MapPoint(crest.East + 45, crest.North));
                        if (!double.IsNaN(west) && !double.IsNaN(east)) differences.Add(Math.Abs(east - west));
                    }

                    Assert.That(differences.Count, Is.GreaterThanOrEqualTo(4), $"ridge {r} is in view");
                    double median = differences.OrderBy(d => d).ElementAt(differences.Count / 2);
                    TestContext.WriteLine($"Ridge {r} (to {end}): median brightness step across the crest {median:0.000} over {differences.Count} sections");
                    Assert.That(median, Is.GreaterThan(0.04), $"ridge {r}: its two sides are lit differently");
                }

                double SideLuminance(MapPoint p)
                {
                    if (!TryPixel(p, out int cx, out int cy)) return double.NaN;
                    double sum = 0;
                    int count = 0;
                    for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (x < 0 || y < 0 || x >= Width || y >= Height || IsTree(x, y)) continue;
                        sum += Luminance(withForest[y * Width + x]);
                        count++;
                    }

                    return count >= 10 ? sum / count : double.NaN;
                }
            }
            finally
            {
                camera.targetTexture = null;
                Object.DestroyImmediate(target);
            }
        }

        static IEnumerable<MapPoint> Grid(MapRect rect, double step)
        {
            for (double n = rect.MinNorth + step / 2; n < rect.MaxNorth; n += step)
            for (double e = rect.MinEast + step / 2; e < rect.MaxEast; e += step)
                yield return new MapPoint(e, n);
        }

        static float Luminance(Color32 c) => (0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b) / 255f;

        static Color32[] Render(Camera camera, RenderTexture target)
        {
            var previous = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                Object.DestroyImmediate(image);
                return pixels;
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }
    }
}
