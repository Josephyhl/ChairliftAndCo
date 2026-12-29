using System.Linq;
using ChairliftCo.Editor.Release;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>What players get is the starter resort without the tools for development (D108).</summary>
    public class ReleaseSceneTests
    {
        [Test]
        public void ARelease_HasTheResort_WithoutTheToolsForDevelopment()
        {
            var scene = EditorSceneManager.OpenPreviewScene(BootstrapSceneSetup.StarterScenePath);
            try
            {
                int Count<T>() where T : Component => scene.GetRootGameObjects().Sum(r => r.GetComponentsInChildren<T>(true).Length);
                Assert.AreEqual((1, 1, 1), (Count<BusinessPanel>(), Count<TerrainInspectionPanel>(), Count<TerrainPickingMode>()), "the editor has them");
                int components = Count<Component>();

                ReleaseScene.RemoveDeveloperTools(scene);
                Assert.AreEqual((0, 0, 0), (Count<BusinessPanel>(), Count<TerrainInspectionPanel>(), Count<TerrainPickingMode>()));
                Assert.AreEqual(components - 3, Count<Component>(), "nothing else is gone");
                Assert.AreEqual((1, 1, 1, 1), (Count<ResortUi>(), Count<LiftPlacementTool>(), Count<TrailDrawingTool>(), Count<FacilityPlacementTool>()));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
