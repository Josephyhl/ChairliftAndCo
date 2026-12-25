using System.Collections;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Viewing;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ChairliftCo.Tests.PlayMode
{
    public class OrbitCameraPlayModeTests
    {
        [UnityTest]
        public IEnumerator Camera_StartsAtTheHomeViewAboveTheGeneratedTerrain()
        {
            // Camera created first, so Start order alone would not guarantee the terrain exists.
            var cameraObject = new GameObject("Camera (play test)");
            cameraObject.AddComponent<Camera>();
            var controller = cameraObject.AddComponent<OrbitCameraController>();
            var terrainObject = new GameObject("Terrain (play test)");
            var view = terrainObject.AddComponent<TerrainView>();
            controller.Terrain = view;

            yield return null;
            yield return null;

            Assert.IsNotNull(controller.Rig, "the rig starts once the terrain is built");
            var position = cameraObject.transform.position;
            Assert.AreEqual((float)controller.Rig.Position.Y, position.y, 1e-2f);
            Assert.Greater(position.y, controller.GroundHeight(position.x, position.z) + 6.0, "camera above the ground");
            Assert.Less(cameraObject.transform.forward.y, 0f, "looking down");

            Object.Destroy(cameraObject);
            Object.Destroy(terrainObject);
            yield return null;
        }
    }
}
