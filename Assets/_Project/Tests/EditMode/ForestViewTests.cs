using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Unity side of Steps 2.4–2.5: the forest shown matches the layout, keeps starter sites and clearings free and follows terrain rebuilds.</summary>
    public class ForestViewTests
    {
        GameObject _go;
        Material _material;
        TerrainView _terrain;
        ForestView _forest;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("ForestViewTest");
            _terrain = _go.AddComponent<TerrainView>();
            _material = new Material(Shader.Find(ConiferMeshFactory.ShaderName));
            _forest = _go.AddComponent<ForestView>();
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = _material;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _forest.Terrain = _terrain;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_material);
        }

        [Test]
        public void TerrainGenerate_BuildsTheSameForestAsTheLayout()
        {
            var mountain = _terrain.Generate();

            var expected = ForestLayout.Generate(new TerrainQuery(mountain.Field), mountain.Seed, null, StarterSites.Plan(mountain).ToMask());
            Assert.AreEqual(ForestLayout.ComputeChecksum(expected), _forest.Checksum);
            Assert.AreEqual(expected.Count, _forest.TreeObjects.Count);
            Assert.AreEqual(ConiferGenerator.StandardVariationCount, _forest.VariantMeshes.Count);

            var frame = mountain.Field.Frame;
            for (int i = 0; i < expected.Count; i += 97)
            {
                var tree = expected[i];
                var go = _forest.TreeObjects[i];
                var world = frame.MapToWorld(tree.Position, tree.ElevationMeters);
                Assert.AreEqual((float)world.X, go.transform.localPosition.x, 1e-3f);
                Assert.AreEqual((float)world.Y, go.transform.localPosition.y, 1e-3f);
                Assert.AreEqual((float)world.Z, go.transform.localPosition.z, 1e-3f);
                Assert.AreEqual((float)tree.Scale, go.transform.localScale.y, 1e-6f);
                Assert.AreSame(_forest.VariantMeshes[tree.Variant], go.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreSame(_material, go.GetComponent<MeshRenderer>().sharedMaterial);
                Assert.AreEqual(HideFlags.DontSave, go.hideFlags);
            }
        }

        [Test]
        public void TerrainRebuild_ReplacesTheForestWithoutLeftovers()
        {
            var field = HeightField.Flat(MapFrame.Default, 450f);
            _terrain.Build(field);
            int first = _forest.TreeObjects.Count;
            Assert.That(first, Is.GreaterThan(1000), "flat low ground grows a forest");

            _terrain.Build(field);
            Assert.AreEqual(first, _forest.TreeObjects.Count, "same terrain, same trees");
            int forestContainers = Enumerable.Range(0, _go.transform.childCount).Count(i => _go.transform.GetChild(i).name == "Forest");
            Assert.AreEqual(1, forestContainers, "the old forest is gone");

            _terrain.Build(HeightField.Flat(MapFrame.Default, 900f));
            Assert.AreEqual(0, _forest.TreeObjects.Count, "nothing grows above the treeline");

            _forest.Clear();
            Assert.IsNull(_forest.Trees);
            Assert.AreEqual(0UL, _forest.Checksum);
        }

        [Test]
        public void WithoutMaterial_TreesArePlacedButNotShown()
        {
            var serialized = new SerializedObject(_forest);
            serialized.FindProperty("material").objectReferenceValue = null;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            _terrain.Build(HeightField.Flat(MapFrame.Default, 450f));
            Assert.That(_forest.Trees.Count, Is.GreaterThan(0));
            Assert.AreEqual(0, _forest.TreeObjects.Count);
        }

        [Test]
        public void GeneratedMountain_KeepsStarterSitesFree()
        {
            var mountain = _terrain.Generate();

            Assert.IsNotNull(_forest.StarterSites);
            Assert.AreEqual(mountain.BaseSite.LowerStation.Center, _forest.StarterSites.LiftBottom);
            Assert.AreEqual(4, _forest.Exclusions.Zones.Count, "base pad, the level ground below it, lift line, top station");
            var frame = mountain.Field.Frame;
            foreach (var go in _forest.TreeObjects)
            {
                var p = go.transform.localPosition;
                var point = frame.WorldToMap(new WorldPosition(p.x, p.y, p.z));
                Assert.IsFalse(_forest.Exclusions.TryFindZone(point, out var zone), $"tree in {zone.Name}");
            }
        }

        [Test]
        public void StarterSitesOff_ShowsTheUnmaskedForest()
        {
            _forest.ProtectStarterSites = false;
            var mountain = _terrain.Generate();
            Assert.IsNull(_forest.StarterSites);
            Assert.AreEqual(0, _forest.Exclusions.Zones.Count);
            Assert.AreEqual(ForestLayout.ComputeChecksum(ForestLayout.Generate(new TerrainQuery(mountain.Field), mountain.Seed)), _forest.Checksum);
        }

        [Test]
        public void PlainHeightField_HasNoStarterSites()
        {
            _terrain.Build(HeightField.Flat(MapFrame.Default, 450f));
            Assert.IsNull(_forest.StarterSites);
            Assert.AreEqual(0, _forest.Exclusions.Zones.Count);
        }

        [Test]
        public void AddClearing_RemovesTreesInsideAndSurvivesRebuilds()
        {
            _terrain.Build(HeightField.Flat(MapFrame.Default, 450f));
            ulong original = _forest.Checksum;
            int count = _forest.TreeObjects.Count;

            var clearing = ExclusionZone.Rect("Meadow", ExclusionKind.Clearing, new MapRect(900, 900, 1000, 1000), 0);
            _forest.AddClearing(clearing);
            double clearance = _forest.Settings.ExclusionClearanceMeters;
            Assert.IsTrue(_forest.Trees.All(t => clearing.DistanceTo(t.Position) > clearance));
            Assert.That(count - _forest.TreeObjects.Count, Is.InRange(70, 130), "about one tree per 10 m cell in a 108 m square");
            Assert.AreEqual(_forest.Trees.Count, _forest.TreeObjects.Count);
            CollectionAssert.AreEqual(new[] { clearing }, _forest.Clearings);

            ulong cleared = _forest.Checksum;
            _terrain.Build(HeightField.Flat(MapFrame.Default, 450f));
            Assert.AreEqual(cleared, _forest.Checksum, "the clearing stays after a terrain rebuild");

            Assert.AreEqual(1, _forest.RemoveClearing("Meadow"));
            Assert.AreEqual(original, _forest.Checksum, "removing it brings the same trees back");
            Assert.AreEqual(count, _forest.TreeObjects.Count);
        }
    }
}
