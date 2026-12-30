using System;
using System.IO;
using System.Linq;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Setup;
using ChairliftCo.Runtime.Sky;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Viewing;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// Runs the bootstrap setup against throwaway scenes under a temporary folder,
    /// never against <see cref="BootstrapSceneSetup.DefaultScenePath"/>.
    /// </summary>
    public class BootstrapSceneSetupTests
    {
        const string TempRoot = "Assets/__ChairliftCoTestTemp";
        string _scenePath;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            _scenePath = $"{TempRoot}/{Guid.NewGuid():N}/Bootstrap.unity";
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(TempRoot);
        }

        static Scene Active => SceneManager.GetActiveScene();

        static T[] All<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();

        static GameObject Managed(Scene scene, string id) =>
            All<BootstrapMarker>(scene).Single(m => m.Id == id).gameObject;

        static void SaveActive() => Assert.IsTrue(EditorSceneManager.SaveScene(Active));

        [Test]
        public void FirstRun_CreatesAndSavesBootstrapScene()
        {
            var result = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsTrue(result.SceneCreated);
            Assert.IsTrue(result.Saved);
            CollectionAssert.IsEmpty(result.Warnings);
            Assert.IsTrue(File.Exists(_scenePath));
            Assert.AreEqual(_scenePath, Active.path);
            CollectionAssert.AreEquivalent(
                new[] { BootstrapSceneSetup.CameraName, BootstrapSceneSetup.LightName, BootstrapSceneSetup.SimulationRootName, BootstrapSceneSetup.TerrainName, BootstrapSceneSetup.SkyName, BootstrapSceneSetup.InterfaceName, BootstrapSceneSetup.WinterName, BootstrapSceneSetup.SoundName },
                Active.GetRootGameObjects().Select(g => g.name));
        }

        [Test]
        public void DemoScene_ShowsTheDemoMap_WithTheBuilderLinked_AndASecondRunChangesNothing()
        {
            var result = BootstrapSceneSetup.CreateOrUpdate(_scenePath, ResortLayout.Demo);
            Assert.IsTrue(result.SceneCreated);
            CollectionAssert.IsEmpty(result.Warnings);
            var terrain = Managed(Active, BootstrapSceneSetup.TerrainId);
            var view = terrain.GetComponent<TerrainView>();
            Assert.AreEqual(TerrainPreset.DemoResort, view.Preset);
            var builder = terrain.GetComponent<DemoResortBuilder>();
            Assert.IsNotNull(builder);
            Assert.AreSame(view, builder.Terrain);
            Assert.AreSame(terrain.GetComponent<LiftPlacementTool>(), builder.LiftTool);
            Assert.AreSame(terrain.GetComponent<TrailDrawingTool>(), builder.TrailTool);
            Assert.IsTrue(builder.BuildOnStart);

            byte[] before = File.ReadAllBytes(_scenePath);
            var second = BootstrapSceneSetup.CreateOrUpdate(_scenePath, ResortLayout.Demo);
            Assert.IsFalse(second.Changed);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(_scenePath), "Scene file was rewritten.");

            // The plain setup leaves the bootstrap scene on the seeded map without a builder.
            var plainPath = _scenePath.Replace("Bootstrap.unity", "Plain.unity");
            BootstrapSceneSetup.CreateOrUpdate(plainPath);
            var plainTerrain = Managed(Active, BootstrapSceneSetup.TerrainId);
            Assert.AreEqual(TerrainPreset.Seeded, plainTerrain.GetComponent<TerrainView>().Preset);
            Assert.IsNull(plainTerrain.GetComponent<DemoResortBuilder>());
            var plain = Managed(Active, BootstrapSceneSetup.SimulationRootId).GetComponent<ChairliftCo.Runtime.Simulation.ResortBusiness>();
            Assert.AreEqual((true, false, false), (plain.OpenAtStart, plain.Preseason, plain.SimulateSnow), "a place to build and look around");

            // Step 8.2: the starting resort of a new game, with the design's cash.
            BootstrapSceneSetup.CreateOrUpdate(_scenePath.Replace("Bootstrap.unity", "Starter.unity"), ResortLayout.Starter);
            var starterTerrain = Managed(Active, BootstrapSceneSetup.TerrainId);
            Assert.AreEqual(TerrainPreset.DemoResort, starterTerrain.GetComponent<TerrainView>().Preset);
            Assert.AreEqual(ResortLayout.Starter, starterTerrain.GetComponent<DemoResortBuilder>().Layout);
            var cash = Managed(Active, BootstrapSceneSetup.SimulationRootId).GetComponent<ChairliftCo.Runtime.Simulation.ResortFunds>();
            Assert.AreEqual((50_000L, false), (cash.StartingCash, cash.Sandbox));

            // Step 8.3: the business runs its days; a new game waits for the player, the demo opens by itself.
            var business = cash.GetComponent<ChairliftCo.Runtime.Simulation.ResortBusiness>();
            Assert.AreEqual((false, true, true), (business.OpenAtStart, business.Preseason, business.SimulateSnow));
            Assert.AreSame(cash.GetComponent<ChairliftCo.Runtime.Guests.GuestTraffic>(), business.Traffic);
            Assert.AreSame(cash.GetComponent<ChairliftCo.Runtime.Simulation.SimulationClockDriver>(), business.Clock);
            Assert.AreSame(business, starterTerrain.GetComponent<ChairliftCo.Runtime.Inspection.BusinessPanel>().Business);

            // M10: the winter is drawn from the business's mountain.
            var stage = new SerializedObject(Managed(Active, BootstrapSceneSetup.WinterId).GetComponent<ChairliftCo.Runtime.Winter.WinterStage>());
            Assert.AreSame(business, stage.FindProperty("business").objectReferenceValue);
            foreach (string link in new[] { "terrain", "trails", "lifts", "facilities", "clouds", "sun", "viewCamera", "equipment", "water", "mist", "precipitation" })
                Assert.IsNotNull(stage.FindProperty(link).objectReferenceValue, link);
        }

        [Test]
        public void SecondRun_ChangesNothing()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            byte[] before = File.ReadAllBytes(_scenePath);

            var second = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsFalse(second.SceneCreated);
            Assert.IsFalse(second.Changed);
            Assert.IsFalse(second.Saved);
            CollectionAssert.IsEmpty(second.Warnings);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(_scenePath), "Scene file was rewritten.");
            Assert.AreEqual(8, Active.rootCount);
            Assert.AreEqual(8, All<BootstrapMarker>(Active).Length);
        }

        [Test]
        public void RunTwice_HasExactlyOneManagedCamera()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            var cameras = All<Camera>(Active);
            Assert.AreEqual(1, cameras.Length);
            var camera = cameras[0];
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.CameraId), camera.gameObject);
            Assert.IsFalse(camera.orthographic);
            Assert.AreEqual("MainCamera", camera.tag);
            Assert.Less(camera.nearClipPlane, camera.farClipPlane);
            Assert.Greater(camera.transform.position.y, 0f, "Camera should look down from above.");
            Assert.Greater(camera.transform.forward.y, -1f);
            Assert.Less(camera.transform.forward.y, 0f, "Camera should be angled downward.");
        }

        [Test]
        public void RunTwice_HasExactlyOneManagedDirectionalLight()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            var lights = All<Light>(Active);
            Assert.AreEqual(1, lights.Length);
            Assert.AreEqual(LightType.Directional, lights[0].type);
            Assert.AreEqual(LightShadows.Soft, lights[0].shadows);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.LightId), lights[0].gameObject);
        }

        [Test]
        public void RunTwice_HasExactlyOneSimulationRoot()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            var roots = All<BootstrapMarker>(Active).Where(m => m.Id == BootstrapSceneSetup.SimulationRootId).ToArray();
            Assert.AreEqual(1, roots.Length);
            Assert.AreEqual(BootstrapSceneSetup.SimulationRootName, roots[0].name);
        }

        [Test]
        public void RunTwice_HasExactlyOneClockDriverOnSimulationRoot()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            var drivers = All<SimulationClockDriver>(Active);
            Assert.AreEqual(1, drivers.Length);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.SimulationRootId), drivers[0].gameObject);
        }

        [Test]
        public void CleanScene_HasExactlyOneActiveAudioListener()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            var second = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            var active = All<AudioListener>(Active).Where(l => l.enabled && l.gameObject.activeInHierarchy).ToArray();
            Assert.AreEqual(1, active.Length);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.CameraId), active[0].gameObject);
            CollectionAssert.IsEmpty(second.Warnings);
        }

        [Test]
        public void Rerun_RestoresAMissingSound_AndLinksItToTheInterface()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            Object.DestroyImmediate(Managed(Active, BootstrapSceneSetup.SoundId));
            SaveActive();

            CollectionAssert.AreEqual(new[] { BootstrapSceneSetup.SoundName }, BootstrapSceneSetup.CreateOrUpdate(_scenePath).Created);
            var sound = All<ChairliftCo.Runtime.Audio.GameSound>(Active).Single();
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.SoundId), sound.gameObject);
            Assert.AreSame(sound, All<ChairliftCo.Runtime.Interface.ResortUi>(Active).Single().Sound);
            Assert.AreEqual(SoundSetup.BankPath, AssetDatabase.GetAssetPath(sound.Bank));
        }

        [Test]
        public void Rerun_PreservesUnrelatedObjectsAndRenamedManagedObjects()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            new GameObject("UserObject");
            new GameObject("UserChild").transform.SetParent(Managed(Active, BootstrapSceneSetup.SimulationRootId).transform);
            Managed(Active, BootstrapSceneSetup.CameraId).name = "Renamed Camera";
            SaveActive();

            var result = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsFalse(result.Changed);
            Assert.IsNotNull(GameObject.Find("UserObject"));
            Assert.IsNotNull(GameObject.Find("SimulationRoot/UserChild"));
            Assert.IsNotNull(GameObject.Find("Renamed Camera"));
            Assert.IsNull(GameObject.Find(BootstrapSceneSetup.CameraName), "A renamed managed camera must not be recreated.");
            Assert.AreEqual(1, All<Camera>(Active).Length);
            Assert.AreEqual(9, Active.rootCount);
        }

        [Test]
        public void Rerun_RestoresMissingComponentWithoutDuplicatingObjects()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            Object.DestroyImmediate(All<SimulationClockDriver>(Active).Single());
            SaveActive();

            var result = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsTrue(result.Saved);
            CollectionAssert.IsEmpty(result.Created);
            // The restored driver, and the lift tool, guest traffic and business day relinked to it (all run on that clock).
            Assert.AreEqual(4, result.Repaired.Count, string.Join("; ", result.Repaired));
            Assert.IsTrue(result.Repaired.Any(r => r.Contains("linked lift placement tool")), string.Join("; ", result.Repaired));
            Assert.IsTrue(result.Repaired.Any(r => r.Contains("linked guest traffic")), string.Join("; ", result.Repaired));
            Assert.IsTrue(result.Repaired.Any(r => r.Contains("linked resort business")), string.Join("; ", result.Repaired));
            Assert.AreEqual(1, All<SimulationClockDriver>(Active).Length);
            Assert.AreSame(All<SimulationClockDriver>(Active).Single(), All<LiftPlacementTool>(Active).Single().Clock);
            Assert.AreSame(All<SimulationClockDriver>(Active).Single(), All<ChairliftCo.Runtime.Guests.GuestTraffic>(Active).Single().Clock);
            Assert.AreEqual(8, Active.rootCount);
        }

        [Test]
        public void RunTwice_HasOneTerrainViewWithMaterial()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            var views = All<TerrainView>(Active);
            Assert.AreEqual(1, views.Length);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.TerrainId), views[0].gameObject);
            Assert.IsNotNull(views[0].Material);
            Assert.AreEqual(BootstrapSceneSetup.TerrainMaterialPath, AssetDatabase.GetAssetPath(views[0].Material));
            Assert.AreEqual(BootstrapSceneSetup.TerrainShaderName, views[0].Material.shader.name);
            Assert.AreEqual(0, views[0].transform.childCount, "Chunks are built at runtime, not saved in the scene.");
        }

        [Test]
        public void RunTwice_CameraHasControlsPointingAtTheTerrain()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            var second = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsFalse(second.Changed, "a rerun changes nothing");
            var controllers = All<OrbitCameraController>(Active);
            Assert.AreEqual(1, controllers.Length);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.CameraId), controllers[0].gameObject);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.TerrainId).GetComponent<TerrainView>(), controllers[0].Terrain);
        }

        [Test]
        public void Rerun_ReconnectsCameraControlsToTheTerrain()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            All<OrbitCameraController>(Active).Single().Terrain = null;
            EditorSceneManager.MarkSceneDirty(Active);
            SaveActive();

            var result = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.AreEqual(1, result.Repaired.Count, string.Join("; ", result.Repaired));
            Assert.IsNotNull(All<OrbitCameraController>(Active).Single().Terrain);
        }

        [Test]
        public void RunTwice_TerrainHasOneForestViewLinkedToTerrainAndConiferMaterial()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            var second = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsFalse(second.Changed, "a rerun changes nothing");
            var forests = All<ChairliftCo.Runtime.Vegetation.ForestView>(Active);
            Assert.AreEqual(1, forests.Length);
            var terrain = Managed(Active, BootstrapSceneSetup.TerrainId);
            Assert.AreSame(terrain, forests[0].gameObject);
            Assert.AreSame(terrain.GetComponent<TerrainView>(), forests[0].Terrain);
            Assert.AreEqual(BootstrapSceneSetup.ConiferMaterialPath, AssetDatabase.GetAssetPath(forests[0].Material));
            Assert.AreEqual(ChairliftCo.Runtime.Vegetation.ConiferMeshFactory.ShaderName, forests[0].Material.shader.name);
            Assert.IsTrue(forests[0].Material.enableInstancing);
            Assert.AreEqual(0, terrain.transform.childCount, "trees are built at runtime, not saved in the scene");
        }

        [Test]
        public void RunTwice_TerrainHasOverlayMaterialAndLinkedInspectionPanel()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            var second = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsFalse(second.Changed);
            var view = All<TerrainView>(Active).Single();
            Assert.AreEqual(BootstrapSceneSetup.OverlayMaterialPath, AssetDatabase.GetAssetPath(view.OverlayMaterial));
            Assert.AreEqual(BootstrapSceneSetup.OverlayShaderName, view.OverlayMaterial.shader.name);

            var panels = All<TerrainInspectionPanel>(Active);
            Assert.AreEqual(1, panels.Length);
            Assert.AreSame(view, panels[0].Terrain);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.CameraId).GetComponent<Camera>(), panels[0].ViewCamera);

            // Step 5.1: the guest roster on SimulationRoot takes the terrain's seed and the panel shows it.
            var guests = All<ChairliftCo.Runtime.Simulation.ResortGuests>(Active).Single();
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.SimulationRootId), guests.gameObject);
            Assert.AreSame(view, guests.Terrain);
            Assert.AreSame(guests, panels[0].Guests);

            // Step 5.3: guest traffic on SimulationRoot drives guests down the built trails.
            var traffic = All<ChairliftCo.Runtime.Guests.GuestTraffic>(Active).Single();
            Assert.AreSame(guests.gameObject, traffic.gameObject);
            Assert.AreSame(guests, traffic.Guests);
            Assert.AreSame(view, traffic.Terrain);
            Assert.AreSame(All<TrailDrawingTool>(Active).Single(), traffic.TrailTool);
            Assert.AreSame(All<LiftPlacementTool>(Active).Single(), traffic.LiftTool, "Step 5.7: guests queue for and ride the built lifts");
            Assert.AreSame(All<FacilityPlacementTool>(Active).Single(), traffic.FacilityTool, "Step 7.4: hungry guests eat at the built restaurants");
            Assert.AreSame(guests.GetComponent<ChairliftCo.Runtime.Simulation.SimulationClockDriver>(), traffic.Clock);
            Assert.AreEqual(BootstrapSceneSetup.ConiferMaterialPath, AssetDatabase.GetAssetPath(traffic.Material));
            Assert.AreSame(traffic, panels[0].Traffic);
        }

        [Test]
        public void RunTwice_HasOneInterfaceLinkedToTheSimulationTheCameraAndItsPanel()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            var ui = All<ResortUi>(Active).Single();
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.InterfaceId), ui.gameObject);
            var simulation = Managed(Active, BootstrapSceneSetup.SimulationRootId);
            var terrain = Managed(Active, BootstrapSceneSetup.TerrainId);
            Assert.AreSame(simulation.GetComponent<ResortBusiness>(), ui.Business);
            Assert.AreSame(simulation.GetComponent<GuestTraffic>(), ui.Traffic);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.CameraId).GetComponent<OrbitCameraController>(), ui.CameraController);
            Assert.AreSame(terrain.GetComponent<TerrainInspectionPanel>(), ui.InspectionPanel);
            Assert.AreSame(terrain.GetComponent<BusinessPanel>(), ui.BusinessPanel);

            // Drawn for 1920 x 1080 and scaled to the screen, in the game's own style.
            var panel = ui.GetComponent<UIDocument>().panelSettings;
            Assert.AreEqual(BootstrapSceneSetup.InterfacePanelPath, AssetDatabase.GetAssetPath(panel));
            Assert.AreEqual((PanelScaleMode.ScaleWithScreenSize, new Vector2Int(UiOptions.DrawnWidth, UiOptions.DrawnHeight)), (panel.scaleMode, panel.referenceResolution));
            Assert.AreEqual(BootstrapSceneSetup.InterfaceThemePath, AssetDatabase.GetAssetPath(panel.themeStyleSheet));
        }

        [Test]
        public void RunTwice_FacilityToolIsLinkedToTerrainCameraPanelAndMarkerMaterial()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            var second = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsFalse(second.Changed);
            var tool = All<FacilityPlacementTool>(Active).Single();
            var view = All<TerrainView>(Active).Single();
            Assert.AreSame(view.gameObject, tool.gameObject, "Step 7.1: the facility tool sits beside the trail and lift tools");
            Assert.AreSame(view, tool.Terrain);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.CameraId).GetComponent<Camera>(), tool.ViewCamera);
            var panel = All<TerrainInspectionPanel>(Active).Single();
            Assert.AreSame(panel, tool.Panel);
            Assert.AreSame(panel.GetComponent<TerrainPickingMode>(), tool.Picking);
            Assert.AreSame(tool, panel.FacilityTool);
            Assert.AreEqual(BootstrapSceneSetup.PickMarkerMaterialPath, AssetDatabase.GetAssetPath(tool.MarkerMaterial));
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.SimulationRootId).GetComponent<ChairliftCo.Runtime.Simulation.ResortFunds>(), tool.FundsSource,
                "Step 7.3: building spends the resort's cash");
        }

        [Test]
        public void RunTwice_TrailToolHasMarkerAndRibbonMaterials()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            var second = BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsFalse(second.Changed);
            var tool = All<ChairliftCo.Runtime.Construction.TrailDrawingTool>(Active).Single();
            Assert.AreEqual(BootstrapSceneSetup.PickMarkerMaterialPath, AssetDatabase.GetAssetPath(tool.MarkerMaterial));
            Assert.AreEqual(BootstrapSceneSetup.TrailRibbonMaterialPath, AssetDatabase.GetAssetPath(tool.RibbonMaterial));
            Assert.AreEqual(ChairliftCo.Runtime.Construction.TrailDraftView.RibbonShaderName, tool.RibbonMaterial.shader.name);
        }

        [Test]
        public void FirstRun_GivesTheClearDayLookAndCloudsWithLightHaze()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);

            Assert.IsNotNull(RenderSettings.skybox);
            Assert.AreEqual(BootstrapSceneSetup.SkyMaterialPath, AssetDatabase.GetAssetPath(RenderSettings.skybox));
            Assert.AreEqual(BootstrapSceneSetup.SkyShaderName, RenderSettings.skybox.shader.name);
            Assert.IsTrue(RenderSettings.fog);
            Assert.AreEqual(FogMode.Linear, RenderSettings.fogMode);
            Assert.That(RenderSettings.fogStartDistance, Is.GreaterThanOrEqualTo(2000f), "no haze over the map from the home view");
            Assert.AreEqual(UnityEngine.Rendering.AmbientMode.Trilight, RenderSettings.ambientMode);

            var light = Managed(Active, BootstrapSceneSetup.LightId).GetComponent<Light>();
            Assert.AreSame(light, RenderSettings.sun);
            Assert.AreEqual(SceneLook.SunIntensity, light.intensity);
            Assert.That(light.color.r, Is.GreaterThan(light.color.b), "warm sun");
            Assert.AreEqual(LightShadows.Soft, light.shadows);

            var camera = Managed(Active, BootstrapSceneSetup.CameraId).GetComponent<Camera>();
            Assert.AreEqual(SceneLook.CameraFarClipMeters, camera.farClipPlane);

            var clouds = All<CloudView>(Active);
            Assert.AreEqual(1, clouds.Length);
            Assert.AreSame(Managed(Active, BootstrapSceneSetup.SkyId), clouds[0].gameObject);
            Assert.AreEqual(BootstrapSceneSetup.CloudMaterialPath, AssetDatabase.GetAssetPath(clouds[0].Material));
            Assert.AreEqual(0, clouds[0].transform.childCount, "clouds are built at runtime, not saved in the scene");
        }

        [Test]
        public void Rerun_KeepsLightingEditsOnceTheSkyIsApplied()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            var light = Managed(Active, BootstrapSceneSetup.LightId).GetComponent<Light>();
            light.intensity = 0.5f;
            RenderSettings.fogEndDistance = 7000f;
            SaveActive();

            var result = BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            Assert.IsFalse(result.Changed, string.Join("; ", result.Repaired));
            Assert.AreEqual(0.5f, Managed(Active, BootstrapSceneSetup.LightId).GetComponent<Light>().intensity);
            Assert.AreEqual(7000f, RenderSettings.fogEndDistance);
        }

        [Test]
        public void Rerun_MovesASunLeftAtAnOldDefault_ButKeepsAHandSetSun()
        {
            BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            var light = Managed(Active, BootstrapSceneSetup.LightId).GetComponent<Light>();
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.Euler(SceneLook.SunEuler), light.transform.rotation), 0.01f, "new scenes get the current sun");

            // A scene saved with the earlier default (45°, −35°) gets the low, side-lit sun of the art pass.
            light.transform.rotation = Quaternion.Euler(SceneLook.PreviousSunEulers[0]);
            SaveActive();
            var upgraded = BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            Assert.IsTrue(upgraded.Changed);
            CollectionAssert.Contains(upgraded.Repaired, "Scene: moved the sun to the current default angle");
            light = Managed(Active, BootstrapSceneSetup.LightId).GetComponent<Light>();
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.Euler(SceneLook.SunEuler), light.transform.rotation), 0.01f);
            Assert.That(SceneLook.SunEuler.x, Is.LessThan(40f), "low sun: relief on the snow reads in the home view");

            // A sun aimed by hand is left alone.
            var handSet = Quaternion.Euler(60f, 10f, 0f);
            light.transform.rotation = handSet;
            SaveActive();
            var rerun = BootstrapSceneSetup.CreateOrUpdate(_scenePath);
            Assert.IsFalse(rerun.Changed, string.Join("; ", rerun.Repaired));
            Assert.AreEqual(0f, Quaternion.Angle(handSet, Managed(Active, BootstrapSceneSetup.LightId).GetComponent<Light>().transform.rotation), 0.01f);
        }

        [Test]
        public void UnsavedChanges_AreNeverDiscarded()
        {
            var unsaved = new GameObject("Unsaved Work");
            EditorSceneManager.MarkSceneDirty(Active);

            Assert.Throws<InvalidOperationException>(() => BootstrapSceneSetup.CreateOrUpdate(_scenePath));

            Assert.IsTrue(unsaved != null, "The unsaved object must still exist.");
            Assert.IsTrue(Active.isDirty);
            Assert.IsFalse(File.Exists(_scenePath));
        }
    }
}
