using System.Collections;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ChairliftCo.Tests.PlayMode
{
    public class TerrainViewPlayModeTests
    {
        [UnityTest]
        public IEnumerator TerrainView_GeneratesSeededMountainOnStart()
        {
            var go = new GameObject("Terrain (test)");
            var view = go.AddComponent<TerrainView>();

            yield return null; // Start runs before the next frame

            Assert.IsNotNull(view.Mountain, "Start should generate the seeded mountain.");
            Assert.AreSame(view.Mountain.Field, view.HeightField);
            Assert.AreEqual(100, view.ChunkObjects.Count);
            Assert.AreEqual(MountainSettings.DefaultSeed, view.Mountain.Seed);

            var expected = MountainGenerator.Generate(MapFrame.Default, new MountainSettings { Seed = view.Seed });
            Assert.AreEqual(expected.Field.ComputeChecksum(), view.HeightField.ComputeChecksum(),
                "Play Mode generation should match a direct generator run with the same seed.");

            Object.Destroy(go);
            yield return null;
        }
    }
}
