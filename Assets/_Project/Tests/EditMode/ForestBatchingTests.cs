using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Vegetation;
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
    /// <summary>Step 2.7: trees grouped into instanced draws that show exactly what per-tree objects showed.</summary>
    public class ForestBatchingTests
    {
        static IReadOnlyList<PlacedTree> _defaultForest;

        static IReadOnlyList<PlacedTree> DefaultForest
        {
            get
            {
                if (_defaultForest != null) return _defaultForest;
                var mountain = MountainGenerator.Generate(MapFrame.Default, new MountainSettings());
                return _defaultForest = ForestLayout.Generate(new TerrainQuery(mountain.Field), mountain.Seed, null, StarterSites.Plan(mountain).ToMask());
            }
        }

        // Grouping

        [Test]
        public void Group_PutsEveryTreeInExactlyOneCompactSingleVariantDraw()
        {
            var trees = DefaultForest;
            var batches = ForestBatching.Group(trees);

            var seen = new int[trees.Count];
            foreach (var b in batches)
            {
                Assert.That(b.Trees.Count, Is.InRange(1, ForestBatching.MaxInstancesPerDraw));
                foreach (int i in b.Trees)
                {
                    seen[i]++;
                    Assert.AreEqual(b.Variant, trees[i].Variant, "one mesh per draw");
                    Assert.AreEqual(b.CellColumn, (int)Math.Floor(trees[i].Position.East / ForestBatching.DefaultCellMeters));
                    Assert.AreEqual(b.CellRow, (int)Math.Floor(trees[i].Position.North / ForestBatching.DefaultCellMeters));
                }

                CollectionAssert.IsOrdered(b.Trees, "placement order inside a draw");
            }

            Assert.IsTrue(seen.All(n => n == 1), "each tree drawn once");
            Assert.That(batches.Count, Is.LessThanOrEqualTo(16 * ConiferGenerator.StandardVariationCount * 2), "at most a few draws per variant and cell");
            TestContext.WriteLine($"{trees.Count} trees in {batches.Count} instanced draws");
        }

        [Test]
        public void Group_SplitsAtTheInstanceLimitAndIsReproducible()
        {
            var trees = Enumerable.Range(0, 2500).Select(i => new PlacedTree(new MapPoint(10 + i % 50, 10 + i / 50), 450, 1, 0, 1)).ToList();
            var batches = ForestBatching.Group(trees);
            CollectionAssert.AreEqual(new[] { 1023, 1023, 454 }, batches.Select(b => b.Trees.Count));

            var again = ForestBatching.Group(DefaultForest);
            var first = ForestBatching.Group(DefaultForest);
            Assert.AreEqual(first.Count, again.Count);
            for (int i = 0; i < first.Count; i++) CollectionAssert.AreEqual(first[i].Trees, again[i].Trees);

            Assert.Throws<ArgumentOutOfRangeException>(() => ForestBatching.Group(trees, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => ForestBatching.Group(trees, 500, 0));
        }

        // Forest view

        GameObject _go, _camera, _light;
        Material _material;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_camera);
            Object.DestroyImmediate(_light);
            Object.DestroyImmediate(_material);
            ShaderUtil.allowAsyncCompilation = _async;
        }

        ForestView MakeForest(bool instancing)
        {
            _go = new GameObject("ForestBatchingTest");
            var terrain = _go.AddComponent<TerrainView>();
            _material = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = instancing };
            var forest = _go.AddComponent<ForestView>();
            var serialized = new SerializedObject(forest);
            serialized.FindProperty("material").objectReferenceValue = _material;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            forest.Terrain = terrain;
            return forest;
        }

        [Test]
        public void Instanced_DrawsHoldEveryTreeAtItsPlaceWithoutSceneObjects()
        {
            var forest = MakeForest(instancing: true);
            Assume.That(SystemInfo.supportsInstancing, "needs GPU instancing");
            _go.GetComponent<TerrainView>().Generate();

            Assert.AreEqual(ForestRenderMode.Instanced, forest.ActiveRenderMode);
            Assert.AreEqual(0, forest.TreeObjects.Count);
            Assert.IsNull(_go.transform.Find("Forest"), "no forest container");
            Assert.AreEqual(forest.Trees.Count, forest.InstancedDraws.Sum(d => d.Matrices.Length));
            Assert.That(forest.InstancedDraws.Count, Is.LessThan(forest.Trees.Count / 50));

            var frame = MapFrame.Default;
            var batches = ForestBatching.Group(forest.Trees, ForestBatching.CellMetersFor(frame.SizeMeters));
            Assert.AreEqual(batches.Count, forest.InstancedDraws.Count);
            for (int b = 0; b < batches.Count; b++)
            {
                var draw = forest.InstancedDraws[b];
                Assert.AreEqual(batches[b].Variant, draw.Variant);
                for (int i = 0; i < draw.Matrices.Length; i += 37)
                {
                    var tree = forest.Trees[batches[b].Trees[i]];
                    var expected = frame.MapToWorld(tree.Position, tree.ElevationMeters).ToVector3();
                    var position = draw.Matrices[i].GetColumn(3);
                    Assert.AreEqual(expected.x, position.x, 1e-3f);
                    Assert.AreEqual(expected.y, position.y, 1e-3f);
                    Assert.AreEqual(expected.z, position.z, 1e-3f);
                    Assert.AreEqual((float)tree.Scale, draw.Matrices[i].lossyScale.y, 1e-4f);
                    Assert.IsTrue(draw.Bounds.Contains(position), "draw bounds cover their trees");
                }
            }
        }

        [Test]
        public void WithoutInstancing_FallsBackToPerTreeObjects()
        {
            var forest = MakeForest(instancing: false);
            _go.GetComponent<TerrainView>().Build(HeightField.Flat(MapFrame.Default, 450f));
            Assert.AreEqual(ForestRenderMode.PerTreeObjects, forest.ActiveRenderMode);
            Assert.AreEqual(forest.Trees.Count, forest.TreeObjects.Count);
            Assert.AreEqual(0, forest.InstancedDraws.Count);
        }

        [Test]
        public void Instanced_RendersTheSameImageAsPerTreeObjects()
        {
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null), "rendering checks need a graphics device");
            Assume.That(SystemInfo.supportsInstancing, "needs GPU instancing");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;

            var forest = MakeForest(instancing: true);
            var terrain = _go.GetComponent<TerrainView>();
            _light = new GameObject("Sun");
            var light = _light.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            _light.transform.rotation = Quaternion.Euler(35f, -35f, 0f);
            _camera = new GameObject("Camera");
            var camera = _camera.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowMSAA = false;
            camera.transform.SetPositionAndRotation(new Vector3(0f, 500f, -120f), Quaternion.Euler(25f, 0f, 0f));

            terrain.Build(HeightField.Flat(MapFrame.Default, 450f));
            forest.RenderMode = ForestRenderMode.PerTreeObjects;
            forest.Rebuild();
            var objects = Render(camera);
            forest.RenderMode = ForestRenderMode.Instanced;
            forest.DetailMetersPerPixel = 0f; // every tree in full
            forest.Rebuild();
            Assert.AreEqual(ForestRenderMode.Instanced, forest.ActiveRenderMode);
            var instanced = Render(camera);

            int treePixels = objects.Count(c => c.r + c.g + c.b > 0 && c.r + c.g + c.b < 450);
            Assert.That(treePixels, Is.GreaterThan(2000), "the view shows plenty of trees");
            int differing = objects.Zip(instanced, (a, b) => Math.Max(Math.Abs(a.r - b.r), Math.Max(Math.Abs(a.g - b.g), Math.Abs(a.b - b.b)))).Count(d => d > 3);
            Assert.That(differing, Is.LessThan(objects.Length / 1000), "same trees and shadows either way");
        }

        [Test]
        public void CellMeters_KeepsTheDrawsOfALargerMapWithinBounds()
        {
            Assert.AreEqual(250.0, ForestBatching.CellMetersFor(1000.0));
            Assert.AreEqual(250.0, ForestBatching.CellMetersFor(2000.0));
            Assert.AreEqual(250.0, ForestBatching.CellMetersFor(4000.0));
            Assert.AreEqual(500.0, ForestBatching.CellMetersFor(8000.0));
        }

        [Test]
        public void FromAfar_TheSimplerTreesKeepTheForestAsDarkAndTheShadowsWhereTheyWere()
        {
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null), "rendering checks need a graphics device");
            Assume.That(SystemInfo.supportsInstancing, "needs GPU instancing");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;
            var forest = MakeForest(instancing: true);
            var terrain = _go.GetComponent<TerrainView>();
            _light = new GameObject("Sun");
            var light = _light.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            _light.transform.rotation = Quaternion.Euler(35f, -35f, 0f);
            _camera = new GameObject("Camera");
            var camera = _camera.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowMSAA = false;
            camera.farClipPlane = 4000f;
            camera.transform.SetPositionAndRotation(new Vector3(0f, 1300f, -900f), Quaternion.Euler(45f, 0f, 0f));
            terrain.Build(HeightField.Flat(MapFrame.Default, 450f));
            float usual = forest.DetailMetersPerPixel;
            Assert.Greater(usual, 0f);
            forest.DetailMetersPerPixel = 0f;
            var full = Render(camera);
            forest.DetailMetersPerPixel = usual;
            var simple = Render(camera);

            double Bright(Color32[] all) => all.Average(c => (c.r + c.g + c.b) / 3.0);
            Assert.AreEqual(Bright(full), Bright(simple), 4.0, "the wood does not change its shade where the two meet");
            double off = full.Zip(simple, (a, b) => (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b)) / 3.0).Average();
            Assert.That(off, Is.InRange(0.01, 12.0), "simpler trees, in the same places");
            TestContext.WriteLine($"brightness {Bright(full):0.0} and {Bright(simple):0.0}, a pixel differs by {off:0.0}");
        }

        static Color32[] Render(Camera camera)
        {
            const int width = 320, height = 180;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                Object.DestroyImmediate(image);
                return pixels;
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                Object.DestroyImmediate(target);
            }
        }
    }
}
