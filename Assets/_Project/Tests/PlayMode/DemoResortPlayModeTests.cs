using System.Collections;
using ChairliftCo.Core.Demo;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Terrain;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace ChairliftCo.Tests.PlayMode
{
    public class DemoResortPlayModeTests
    {
        [UnityTest]
        public IEnumerator DemoResort_BuildsItselfOnceTheDemoMapIsShown()
        {
            var terrainObject = new GameObject("Terrain (demo resort, test)");
            var cameraObject = new GameObject("Camera (demo resort, test)");
            var view = terrainObject.AddComponent<TerrainView>();
            view.Preset = TerrainPreset.DemoResort;
            var camera = cameraObject.AddComponent<Camera>();
            var trails = terrainObject.AddComponent<TrailDrawingTool>();
            trails.Terrain = view;
            trails.ViewCamera = camera;
            var lifts = terrainObject.AddComponent<LiftPlacementTool>();
            lifts.Terrain = view;
            lifts.ViewCamera = camera;
            lifts.TrailTool = trails;
            var builder = terrainObject.AddComponent<DemoResortBuilder>();
            builder.Terrain = view;
            builder.LiftTool = lifts;
            builder.TrailTool = trails;

            try
            {
                for (int frame = 0; frame < 10 && builder.LastReport == null; frame++) yield return null;

                Assert.IsNotNull(builder.LastReport, "The builder should build once the terrain shows the demo map.");
                Assert.IsTrue(builder.LastReport.Complete, builder.LastReport.ToString());
                Assert.AreEqual(DemoResortPlan.Lifts.Count, lifts.Lifts.Count);
                Assert.AreEqual(DemoResortPlan.Trails.Count, trails.BuiltTrails.Count);

                var report = builder.LastReport;
                yield return null;
                Assert.AreSame(report, builder.LastReport, "The builder builds once, not every frame.");
            }
            finally
            {
                lifts.DestroyVisuals();
                trails.DestroyVisuals();
                Object.Destroy(cameraObject);
                Object.Destroy(terrainObject);
            }

            yield return null;
        }
    }
}
