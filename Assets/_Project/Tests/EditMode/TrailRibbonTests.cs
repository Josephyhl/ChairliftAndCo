using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.5: the trail surface draped on the terrain — no gaps, no terrain showing through.</summary>
    public class TrailRibbonTests
    {
        static readonly MapFrame Frame = MapFrame.Default;
        static TerrainQuery _query;

        /// <summary>The real starter mountain: steep, with creases and spurs.</summary>
        static TerrainQuery Query => _query ??= new TerrainQuery(MountainGenerator.Generate(Frame, new MountainSettings()).Field);

        /// <summary>Switchbacks down the steep upper face.</summary>
        internal static readonly MapPoint[] Zigzag =
        {
            new MapPoint(965, 1745), new MapPoint(995, 1650), new MapPoint(955, 1555),
            new MapPoint(1010, 1465), new MapPoint(985, 1370), new MapPoint(1030, 1280),
        };

        /// <summary>A U-turn between legs 30 m apart.</summary>
        static readonly MapPoint[] Hook30 =
        {
            new MapPoint(1000, 1200), new MapPoint(1000, 1000), new MapPoint(1030, 1000), new MapPoint(1030, 1200),
        };

        static TrailRibbon Build(IReadOnlyList<MapPoint> points, double width, out TrailPath path, out TrailCorridor corridor)
        {
            path = new TrailPath();
            path.Rebuild(points, Frame);
            corridor = new TrailCorridor();
            corridor.Rebuild(path, width, Frame);
            var ribbon = new TrailRibbon();
            ribbon.Rebuild(path, corridor, Query);
            return ribbon;
        }

        [Test]
        public void Strip_HasNoGaps_EveryInnerEdgeJoinsTwoTriangles()
        {
            foreach (double width in new[] { 8.0, 24.0, 60.0 })
            {
                var ribbon = Build(Zigzag, width, out var path, out _);
                int sections = path.Points.Count, cross = ribbon.CrossCount, across = cross - 1;
                Assert.AreEqual(sections, ribbon.SectionCount);
                Assert.AreEqual(sections * cross, ribbon.Positions.Count);
                Assert.AreEqual(6 * (sections - 1) * across, ribbon.Triangles.Count);

                var edges = new Dictionary<long, int>();
                var tri = ribbon.Triangles;
                for (int t = 0; t < tri.Count; t += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = tri[t + k], b = tri[t + (k + 1) % 3];
                        long key = (long)Math.Min(a, b) * 1_000_000 + Math.Max(a, b);
                        edges[key] = edges.TryGetValue(key, out int n) ? n + 1 : 1;
                    }

                int boundary = 0;
                foreach (var count in edges.Values)
                {
                    Assert.LessOrEqual(count, 2, "an edge shared by more than two triangles");
                    if (count == 1) boundary++;
                }

                // Only the outline is open: both long edges and both ends.
                Assert.AreEqual(2 * (sections - 1) + 2 * across, boundary, $"width {width}: open edges inside the strip");
            }
        }

        [Test]
        public void Triangles_FaceUp_AndNoneIsDegenerate()
        {
            var ribbon = Build(Zigzag, 40, out _, out _);
            var p = ribbon.Positions;
            var tri = ribbon.Triangles;
            for (int t = 0; t < tri.Count; t += 3)
            {
                var a = p[tri[t]];
                var b = p[tri[t + 1]];
                var c = p[tri[t + 2]];
                // y of (b − a) × (c − a), as Vector3.Cross: positive = Unity front face seen from above.
                double y = (b.Z - a.Z) * (c.X - a.X) - (b.X - a.X) * (c.Z - a.Z);
                Assert.Greater(y, 0.1, $"triangle {t / 3} faces down or is degenerate");
            }
        }

        [Test]
        public void Sections_SpanTheCorridor_WithVerticesAtMost2mApart()
        {
            foreach (double width in new[] { 8.0, 9.0, 24.0, 60.0 })
            {
                var ribbon = Build(Zigzag, width, out var path, out var corridor);
                Assert.LessOrEqual(width / (ribbon.CrossCount - 1), 2.0 + 1e-9, $"width {width}");
                int cross = ribbon.CrossCount;
                for (int s = 0; s < ribbon.SectionCount; s += 7)
                {
                    var left = Frame.WorldToMap(ToWorld(ribbon.Positions[s * cross]));
                    var right = Frame.WorldToMap(ToWorld(ribbon.Positions[s * cross + cross - 1]));
                    Assert.AreEqual(corridor.Left[s].East, left.East, 1e-6);
                    Assert.AreEqual(corridor.Left[s].North, left.North, 1e-6);
                    Assert.AreEqual(corridor.Right[s].East, right.East, 1e-6);
                    Assert.AreEqual(corridor.Right[s].North, right.North, 1e-6);
                    Assert.AreEqual(0.0, ribbon.U[s * cross]);
                    Assert.AreEqual(1.0, ribbon.U[s * cross + cross - 1]);
                    Assert.AreEqual(path.Distances[s], ribbon.V[s * cross + cross / 2], 1e-9);
                }

                // Along the trail, sections are one path sample (≤ 2 m) apart.
                for (int s = 1; s < path.Points.Count; s++) Assert.LessOrEqual(path.Distances[s] - path.Distances[s - 1], 2.0 + 1e-6);
            }
        }

        [Test]
        public void SteepBends_TerrainNeverShowsThrough_AndTheSurfaceHugsIt()
        {
            var cases = new (string name, MapPoint[] points, double width)[]
            {
                ("zigzag 8", Zigzag, 8), ("zigzag 24", Zigzag, 24), ("zigzag 60", Zigzag, 60),
                ("hook 24", Hook30, 24), ("hook 40 (too tight)", Hook30, 40),
            };
            double lift = new TrailRibbonSettings().BaseLiftMeters;
            foreach (var (name, points, width) in cases)
            {
                var ribbon = Build(points, width, out _, out _);
                var p = ribbon.Positions;
                for (int i = 0; i < p.Count; i++)
                {
                    double ground = Query.HeightAt(Frame.WorldToMap(ToWorld(p[i])));
                    Assert.GreaterOrEqual(p[i].Y - ground, lift - 1e-6, $"{name}: vertex {i} below the lift");
                }

                // Dense samples inside every triangle (finer than the drape check uses).
                double lowest = double.MaxValue, highest = 0;
                var tri = ribbon.Triangles;
                const int n = 10;
                for (int t = 0; t < tri.Count; t += 3)
                {
                    var a = p[tri[t]];
                    var b = p[tri[t + 1]];
                    var c = p[tri[t + 2]];
                    for (int x = 0; x <= n; x++)
                    for (int y = 0; y <= n - x; y++)
                    {
                        double wb = (double)x / n, wc = (double)y / n, wa = 1 - wb - wc;
                        var map = Frame.WorldToMap(new WorldPosition(a.X * wa + b.X * wb + c.X * wc, 0, a.Z * wa + b.Z * wb + c.Z * wc));
                        double above = a.Y * wa + b.Y * wb + c.Y * wc - Query.HeightAt(map);
                        lowest = Math.Min(lowest, above);
                        highest = Math.Max(highest, above);
                    }
                }

                TestContext.WriteLine($"{name}: clearance {lowest:0.000}–{highest:0.000} m, largest drape raise {ribbon.MaxDrapeRaiseMeters:0.000} m");
                Assert.Greater(lowest, 0.015, $"{name}: terrain comes within 1.5 cm of (or through) the surface");
                Assert.Less(highest, 0.75, $"{name}: the surface floats visibly above the terrain");
            }
        }

        [Test]
        public void Rebuild_ReusesBuffers_AndHandlesShortOrChangedTrails()
        {
            var ribbon = Build(Zigzag, 24, out var path, out var corridor);
            int count = ribbon.Positions.Count;
            ribbon.Rebuild(path, corridor, Query);
            Assert.AreEqual(count, ribbon.Positions.Count, "a rebuild replaces, never appends");

            corridor.Rebuild(path, 40, Frame);
            ribbon.Rebuild(path, corridor, Query);
            Assert.AreEqual(21, ribbon.CrossCount, "follows the new width");

            var single = new TrailPath();
            single.Rebuild(new[] { Zigzag[0] }, Frame);
            corridor.Rebuild(single, 24, Frame);
            ribbon.Rebuild(single, corridor, Query);
            Assert.AreEqual(0, ribbon.Positions.Count);
            Assert.AreEqual(0, ribbon.Triangles.Count);

            Assert.Throws<ArgumentNullException>(() => ribbon.Rebuild(null, corridor, Query));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrailRibbon(new TrailRibbonSettings { CrossSpacingMeters = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TrailRibbon(new TrailRibbonSettings { BaseLiftMeters = -1 }));
        }

        static WorldPosition ToWorld(Vector3d v) => new WorldPosition(v.X, v.Y, v.Z);
    }

    /// <summary>
    /// Step 3.5 acceptance: rendered with a vivid tint, every pixel inside the projected ribbon (away from
    /// its outline) shows the ribbon, not terrain — no gaps and no depth fighting — near, mid and far.
    /// </summary>
    public class TrailRibbonRenderTests
    {
        const int Width = 1600, Height = 900; // the game's capture size, so a far trail still spans pixels

        GameObject _terrainObject;
        GameObject _cameraObject;
        TerrainView _view;
        Camera _camera;
        RenderTexture _target;
        Material _material;
        TrailRibbonMesh _mesh;
        TrailRibbon _ribbon;

        [SetUp]
        public void SetUp()
        {
            _terrainObject = new GameObject("Terrain (ribbon render test)");
            _view = _terrainObject.AddComponent<TerrainView>();
            _view.Generate();
            _cameraObject = new GameObject("Camera (ribbon render test)");
            _camera = _cameraObject.AddComponent<Camera>();
            _camera.nearClipPlane = 0.5f;
            _camera.farClipPlane = SceneLook.CameraFarClipMeters;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _target = new RenderTexture(Width, Height, 24);
            _camera.targetTexture = _target;

            var path = new TrailPath();
            path.Rebuild(TrailRibbonTests.Zigzag, _view.Query.Field.Frame);
            var corridor = new TrailCorridor();
            corridor.Rebuild(path, 24, _view.Query.Field.Frame);
            _ribbon = new TrailRibbon();
            _ribbon.Rebuild(path, corridor, _view.Query);

            var shader = Shader.Find(TrailDraftView.RibbonShaderName);
            Assert.IsNotNull(shader, "ribbon shader");
            _material = new Material(shader);
            _mesh = new TrailRibbonMesh(_terrainObject.transform, _material);
            _mesh.Apply(_ribbon, corridor.WidthMeters);
            _mesh.SetTint(Color.red);
        }

        [TearDown]
        public void TearDown()
        {
            _mesh.Destroy();
            Object.DestroyImmediate(_material);
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_cameraObject);
            Object.DestroyImmediate(_terrainObject);
        }

        [TestCase(60.0, 30.0, 60.0)]
        [TestCase(300.0, 200.0, 55.0)]
        [TestCase(1500.0, 120.0, 50.0)]
        public void Ribbon_CoversItsWholeProjection_WithNoTerrainShowingThrough(double distance, double yaw, double pitch)
        {
            // Look at the sharpest switchback (around the third control point).
            var frame = _view.Query.Field.Frame;
            var focusMap = TrailRibbonTests.Zigzag[2];
            var focusWorld = frame.MapToWorld(focusMap, _view.Query.HeightAt(focusMap));
            var focus = new Vector3((float)focusWorld.X, (float)focusWorld.Y, (float)focusWorld.Z);
            var rotation = Quaternion.Euler((float)pitch, (float)yaw, 0f);
            _camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * (float)distance, rotation);
            _camera.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = _target;
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            var pixels = texture.GetPixels32();
            Object.DestroyImmediate(texture);

            // Coverage mask: pixel centers inside any projected triangle.
            var mask = new bool[Width * Height];
            var tri = _ribbon.Triangles;
            var p = _ribbon.Positions;
            var screen = new Vector3[3];
            for (int t = 0; t < tri.Count; t += 3)
            {
                bool behind = false;
                for (int k = 0; k < 3; k++)
                {
                    var v = p[tri[t + k]];
                    screen[k] = _camera.WorldToScreenPoint(new Vector3((float)v.X, (float)v.Y, (float)v.Z));
                    behind |= screen[k].z <= _camera.nearClipPlane;
                }

                if (!behind) Rasterize(mask, screen[0], screen[1], screen[2]);
            }

            // Keep pixels at least 2 px inside the outline, so edge antialiasing and rounding do not count.
            int inside = 0, ribbon = 0;
            for (int y = 2; y < Height - 2; y++)
            for (int x = 2; x < Width - 2; x++)
            {
                if (!Interior(mask, x, y)) continue;
                inside++;
                var c = pixels[y * Width + x];
                if (c.r > 20 && c.r > 2.5f * c.g && c.r > 2.5f * c.b) ribbon++;
            }

            double coverage = inside > 0 ? (double)ribbon / inside : 0.0;
            TestContext.WriteLine($"{distance:0} m: {ribbon}/{inside} interior pixels show the ribbon ({100 * coverage:0.00} %)");
            Assert.Greater(inside, 200, "the ribbon should be on screen");
            Assert.GreaterOrEqual(coverage, 0.995, "terrain shows through the ribbon");
        }

        [TestCase(60.0, 30.0, 60.0)]
        [TestCase(1500.0, 120.0, 50.0)]
        public void RibbonEdge_IsDarkerThanItsMiddle_SoTheRunHasAClearOutline(double distance, double yaw, double pitch)
        {
            // Owner A6: the groomed run must separate clearly from the snow around it, near and far.
            var frame = _view.Query.Field.Frame;
            var focusMap = TrailRibbonTests.Zigzag[1];
            var focusWorld = frame.MapToWorld(focusMap, _view.Query.HeightAt(focusMap));
            var focus = new Vector3((float)focusWorld.X, (float)focusWorld.Y, (float)focusWorld.Z);
            var rotation = Quaternion.Euler((float)pitch, (float)yaw, 0f);
            _camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * (float)distance, rotation);
            _camera.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = _target;
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            var pixels = texture.GetPixels32();
            Object.DestroyImmediate(texture);

            // Ribbon pixels are red (tinted); edge pixels touch a non-ribbon pixel, core pixels have none within 4 px.
            bool IsRibbon(int x, int y)
            {
                var c = pixels[y * Width + x];
                return c.r > 20 && c.r > 2.5f * c.g && c.r > 2.5f * c.b;
            }

            double edgeSum = 0, coreSum = 0;
            int edge = 0, core = 0;
            for (int y = 5; y < Height - 5; y++)
            for (int x = 5; x < Width - 5; x++)
            {
                if (!IsRibbon(x, y)) continue;
                bool touches = !IsRibbon(x - 1, y) || !IsRibbon(x + 1, y) || !IsRibbon(x, y - 1) || !IsRibbon(x, y + 1);
                if (touches) { edgeSum += pixels[y * Width + x].r; edge++; continue; }
                bool deep = true;
                for (int d = -4; d <= 4 && deep; d++)
                    deep = IsRibbon(x + d, y) && IsRibbon(x, y + d);
                if (deep) { coreSum += pixels[y * Width + x].r; core++; }
            }

            double edgeMean = edge > 0 ? edgeSum / edge : 0, coreMean = core > 0 ? coreSum / core : 0;
            TestContext.WriteLine($"{distance:0} m: edge {edge} px mean {edgeMean:0.0}, core {core} px mean {coreMean:0.0}");
            Assert.Greater(edge, 100);
            Assert.Greater(core, 100);
            Assert.Less(edgeMean, 0.9 * coreMean, "a darker outline along the run");
        }

        static bool Interior(bool[] mask, int x, int y)
        {
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
                if (!mask[(y + dy) * Width + x + dx]) return false;
            return true;
        }

        static void Rasterize(bool[] mask, Vector3 a, Vector3 b, Vector3 c)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
            int maxX = Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
            int maxY = Mathf.Min(Height - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                var q = new Vector2(x + 0.5f, y + 0.5f);
                float d1 = Edge(a, b, q), d2 = Edge(b, c, q), d3 = Edge(c, a, q);
                const float e = 1e-3f;
                if ((d1 >= -e && d2 >= -e && d3 >= -e) || (d1 <= e && d2 <= e && d3 <= e)) mask[y * Width + x] = true;
            }
        }

        static float Edge(Vector3 a, Vector3 b, Vector2 q) => (b.x - a.x) * (q.y - a.y) - (b.y - a.y) * (q.x - a.x);
    }
}
