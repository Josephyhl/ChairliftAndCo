using System.Collections;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.TestTools;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>
    /// Step 2.7 acceptance: compare draw calls before and after batching, counted by Unity's render
    /// statistics over real frames of the home view (whole mountain, default seed, sun shadows).
    /// </summary>
    public class ForestBatchingPlayModeTests
    {
        GameObject _terrainObject, _cameraObject, _lightObject;
        Material _material;
        RenderTexture _target;

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_terrainObject);
            Object.Destroy(_cameraObject);
            Object.Destroy(_lightObject);
            Object.Destroy(_material);
            if (_target != null) _target.Release();
            Object.Destroy(_target);
        }

        [UnityTest]
        public IEnumerator Batching_CutsDrawCallsInTheHomeView()
        {
            Assume.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null), "needs a graphics device");

            _lightObject = new GameObject("Sun (play test)");
            var light = _lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            _lightObject.transform.rotation = Quaternion.Euler(45f, -35f, 0f);

            _terrainObject = new GameObject("Terrain (play test)");
            var terrain = _terrainObject.AddComponent<TerrainView>();
            _material = new Material(Shader.Find(ConiferMeshFactory.ShaderName)) { enableInstancing = true };
            var forest = _terrainObject.AddComponent<ForestView>();
            SetMaterial(forest, _material);
            forest.RenderMode = ForestRenderMode.PerTreeObjects;
            forest.Terrain = terrain;
            yield return null; // terrain generates on Start, the forest follows

            Assert.IsNotNull(forest.Trees, "the forest was built");
            _target = new RenderTexture(1280, 720, 24);
            _cameraObject = new GameObject("Camera (play test)");
            var camera = _cameraObject.AddComponent<Camera>();
            camera.farClipPlane = 8000f;
            camera.targetTexture = _target;
            var focus = new Vector3(0f, (float)terrain.Query.HeightAt(new MapPoint(1000, 900)), -100f);
            var rotation = Quaternion.Euler(40f, 0f, 0f);
            _cameraObject.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * 2000f, rotation);

            var before = new Counts();
            yield return Measure(before);
            Assert.AreEqual(forest.Trees.Count, forest.TreeObjects.Count);

            forest.RenderMode = ForestRenderMode.Instanced;
            forest.Rebuild();
            Assert.AreEqual(ForestRenderMode.Instanced, forest.ActiveRenderMode);
            var after = new Counts();
            yield return Measure(after);

            TestContext.WriteLine($"Home view, {forest.Trees.Count} trees: per-tree objects {before}; instanced ({forest.InstancedDraws.Count} draws submitted) {after}");
            Assume.That(before.DrawCalls, Is.GreaterThan(0), "render statistics are not available in this editor");
            Assert.That(after.DrawCalls, Is.LessThan(before.DrawCalls / 10), "batching cuts draw calls at least tenfold");
            Assert.That(after.InstancedDrawCalls, Is.GreaterThan(0), "trees go through instanced draws");
            Assert.AreEqual(0, forest.TreeObjects.Count, "no per-tree objects when instanced");
        }

        sealed class Counts
        {
            public long DrawCalls, InstancedDrawCalls, SrpBatcherDrawCalls, SetPass, Triangles, ShadowCasters;
            public override string ToString() =>
                $"draw calls {DrawCalls} (instanced {InstancedDrawCalls}, SRP batcher {SrpBatcherDrawCalls}), set-pass calls {SetPass}, shadow casters {ShadowCasters}, triangles {Triangles}";
        }

        /// <summary>Unity 6 splits draw calls by kind; their sum is the frame's draw calls.</summary>
        static readonly string[] DrawCallCounters =
        {
            "Standard Draw Calls Count", "Standard Indirect Draw Calls Count", "Standard Instanced Draw Calls Count",
            "SRP Batcher Draw Calls Count", "BRG Draw Calls Count", "BRG Indirect Draw Calls Count",
            "Null Geometry Draw Calls Count", "Null Geometry Indirect Draw Calls Count",
        };

        static IEnumerator Measure(Counts counts)
        {
            var draws = new List<ProfilerRecorder>();
            foreach (var name in DrawCallCounters) draws.Add(ProfilerRecorder.StartNew(ProfilerCategory.Render, name));
            var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            for (int i = 0; i < 4; i++) yield return null;
            foreach (var r in draws) counts.DrawCalls += r.LastValue;
            counts.InstancedDrawCalls = draws[2].LastValue;
            counts.SrpBatcherDrawCalls = draws[3].LastValue;
            counts.SetPass = setPass.LastValue;
            counts.Triangles = triangles.LastValue;
            counts.ShadowCasters = casters.LastValue;
            foreach (var r in draws) r.Dispose();
            setPass.Dispose();
            triangles.Dispose();
            casters.Dispose();
        }

        static void SetMaterial(ForestView forest, Material material)
        {
            var field = typeof(ForestView).GetField("material", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            field.SetValue(forest, material);
        }
    }
}
