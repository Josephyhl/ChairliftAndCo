using System.Collections;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ChairliftCo.Tests.PlayMode
{
    public class TerrainViewPlayModeTests
    {
        [UnityTest]
        public IEnumerator TerrainView_BuildsFlatFixtureChunksOnStart()
        {
            var go = new GameObject("Terrain (test)");
            var view = go.AddComponent<TerrainView>();

            yield return null; // Start runs before the next frame

            Assert.IsNotNull(view.HeightField, "Start should build the flat development fixture.");
            Assert.AreEqual(100, view.ChunkObjects.Count);
            Assert.AreEqual(400f, view.HeightField.GetAtIndex(0));

            Object.Destroy(go);
            yield return null;
        }
    }
}
