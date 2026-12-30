using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Setup;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Sky;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using ChairliftCo.Runtime.Viewing;
using ChairliftCo.Runtime.Winter;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace ChairliftCo.Editor.Setup
{
    /// <summary>What a bootstrap setup run created, repaired or warned about.</summary>
    public sealed class BootstrapSetupResult
    {
        public string ScenePath;
        public bool SceneCreated;
        public bool Saved;
        public readonly List<string> Created = new List<string>();
        public readonly List<string> Repaired = new List<string>();
        public readonly List<string> Warnings = new List<string>();

        public bool Changed => SceneCreated || Created.Count > 0 || Repaired.Count > 0;

        public override string ToString()
        {
            var text = new StringBuilder();
            text.Append("[Bootstrap setup] ").Append(ScenePath)
                .Append(SceneCreated ? " (new scene)" : " (existing scene)")
                .Append(Saved ? ", saved" : ", already up to date");
            if (Created.Count > 0) text.Append(". Created: ").Append(string.Join(", ", Created));
            if (Repaired.Count > 0) text.Append(". Repaired: ").Append(string.Join(", ", Repaired));
            if (Warnings.Count > 0) text.Append(". Warnings: ").Append(string.Join(" | ", Warnings));
            return text.Append('.').ToString();
        }
    }

    /// <summary>
    /// Creates or updates the bootstrap scene. Idempotent: setup-owned objects are found by
    /// <see cref="BootstrapMarker"/> id, missing pieces are added, existing ones and any
    /// unrelated content are left as they are, and the scene is saved only if something changed.
    /// </summary>
    public static class BootstrapSceneSetup
    {
        public const string MenuPath = "Chairlift & Co./Setup/Create or Update Bootstrap Scene";
        public const string DefaultScenePath = "Assets/_Project/Scenes/Bootstrap.unity";

        /// <summary>The demo scene: the bootstrap scene on the demo map, with the demo resort built on Play.</summary>
        public const string DemoMenuPath = "Chairlift & Co./Setup/Create or Update Demo Resort Scene";
        public const string StarterMenuPath = "Chairlift & Co./Setup/Create or Update Starter Resort Scene";
        public const string DemoScenePath = "Assets/_Project/Scenes/DemoResort.unity";

        /// <summary>The scene a new game starts in (Step 8.2): the inherited resort and $50,000.</summary>
        public const string StarterScenePath = "Assets/_Project/Scenes/StarterResort.unity";

        public const string CameraId = "bootstrap.main-camera";
        public const string LightId = "bootstrap.directional-light";
        public const string SimulationRootId = "bootstrap.simulation-root";
        public const string TerrainId = "bootstrap.terrain";
        public const string SkyId = "bootstrap.sky";
        public const string InterfaceId = "bootstrap.interface";
        public const string WinterId = "bootstrap.winter";
        public const string SoundId = "bootstrap.sound";

        public const string CameraName = "Main Camera";
        public const string LightName = "Directional Light";
        public const string SimulationRootName = "SimulationRoot";
        public const string TerrainName = "Terrain";
        public const string SkyName = "Sky";
        public const string InterfaceName = "Interface";
        public const string WinterName = "Winter";
        public const string SoundName = "Sound";

        /// <summary>Faceted snow material for terrain chunks. Created if missing, never overwritten.</summary>
        public const string TerrainMaterialPath = "Assets/_Project/Materials/TerrainSnow.mat";

        public const string TerrainShaderName = "ChairliftCo/Terrain Snow";

        /// <summary>Vertex-color slope overlay material. Created if missing, never overwritten.</summary>
        public const string OverlayMaterialPath = "Assets/_Project/Materials/TerrainSlopeOverlay.mat";

        public const string OverlayShaderName = "ChairliftCo/Terrain Slope Overlay";

        /// <summary>Shared tree material (Step 2.4). Created if missing, never overwritten.</summary>
        public const string ConiferMaterialPath = "Assets/_Project/Materials/Conifer.mat";

        /// <summary>Skybox material, created from <see cref="SkyShaderName"/> if missing.</summary>
        public const string SkyMaterialPath = "Assets/_Project/Materials/Sky.mat";

        public const string SkyShaderName = "ChairliftCo/Sky Gradient";

        /// <summary>Cloud material (faceted vertex color with a light shade), created if missing.</summary>
        public const string CloudMaterialPath = "Assets/_Project/Materials/Cloud.mat";

        /// <summary>Temporary construction-input marker material (Step 3.1), created if missing.</summary>
        public const string PickMarkerMaterialPath = "Assets/_Project/Materials/PickMarker.mat";

        /// <summary>Groomed trail surface material (Step 3.5), created if missing.</summary>
        public const string TrailRibbonMaterialPath = "Assets/_Project/Materials/TrailRibbon.mat";
        public const string SignTextMaterialPath = "Assets/_Project/Materials/SignText.mat";

        /// <summary>How the player's interface is put on the screen (M11): its theme and the size it is drawn for. Created if missing, never overwritten.</summary>
        public const string InterfacePanelPath = "Assets/_Project/Interface/ResortPanel.asset";

        /// <summary>Everything the winter looks like (M10 art); made by <see cref="ChairliftCo.Editor.Winter.WinterAssets"/>.</summary>
        public const string WinterStagePath = "Assets/_Project/Prefabs/Winter/WinterStage.prefab";

        public const string InterfaceThemePath = "Assets/_Project/Interface/Resort.tss";

        [MenuItem(MenuPath, priority = 0)]
        static void CreateOrUpdateFromMenu()
        {
            // Lets the user save or explicitly discard changes; Cancel keeps everything untouched.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.Log("[Bootstrap setup] Cancelled. Open scenes were left unchanged.");
                return;
            }

            LogResult(CreateOrUpdate(DefaultScenePath));
        }

        [MenuItem(DemoMenuPath, priority = 1)]
        static void CreateOrUpdateDemoFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.Log("[Bootstrap setup] Cancelled. Open scenes were left unchanged.");
                return;
            }

            LogResult(CreateOrUpdate(DemoScenePath, ResortLayout.Demo));
        }

        [MenuItem(StarterMenuPath, priority = 2)]
        static void CreateOrUpdateStarterFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.Log("[Bootstrap setup] Cancelled. Open scenes were left unchanged.");
                return;
            }

            LogResult(CreateOrUpdate(StarterScenePath, ResortLayout.Starter));
        }

        /// <summary>Entry point for <c>-executeMethod ChairliftCo.Editor.Setup.BootstrapSceneSetup.CreateOrUpdateDefaultScene</c>.</summary>
        public static void CreateOrUpdateDefaultScene() => LogResult(CreateOrUpdate(DefaultScenePath));

        /// <summary>Entry point for <c>-executeMethod ChairliftCo.Editor.Setup.BootstrapSceneSetup.CreateOrUpdateDemoScene</c>.</summary>
        public static void CreateOrUpdateDemoScene() => LogResult(CreateOrUpdate(DemoScenePath, ResortLayout.Demo));

        /// <summary>The starting resort of a new game (Step 8.2).</summary>
        public static void CreateOrUpdateStarterScene() => LogResult(CreateOrUpdate(StarterScenePath, ResortLayout.Starter));

        /// <summary>The bootstrap scene, the demo scene, then the starting resort (tools/verify.sh setup).</summary>
        public static void CreateOrUpdateProjectScenes()
        {
            CreateOrUpdateDefaultScene();
            CreateOrUpdateDemoScene();
            CreateOrUpdateStarterScene();
            Title.TitleSceneSetup.CreateOrUpdate(); // made out of the demo resort (M12)
        }

        /// <summary>
        /// Opens (or creates) the scene at <paramref name="scenePath"/>, ensures the setup-owned
        /// objects exist and saves it if anything changed. The scene stays open afterwards.
        /// </summary>
        /// <exception cref="InvalidOperationException">An open scene has unsaved changes.</exception>
        public static BootstrapSetupResult CreateOrUpdate(string scenePath) => CreateOrUpdate(scenePath, null);

        /// <summary>
        /// As <see cref="CreateOrUpdate(string)"/>; with a <paramref name="layout"/> the terrain shows the demo map and a
        /// <see cref="DemoResortBuilder"/> builds that resort when Play starts.
        /// </summary>
        public static BootstrapSetupResult CreateOrUpdate(string scenePath, ResortLayout? layout)
        {
            ValidateScenePath(scenePath);
            ThrowIfAnyOpenSceneIsDirty();

            var result = new BootstrapSetupResult { ScenePath = scenePath };
            Scene scene;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) != null)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            }
            else
            {
                EnsureFolder(scenePath.Substring(0, scenePath.LastIndexOf('/')));
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                result.SceneCreated = true;
            }

            SceneManager.SetActiveScene(scene);
            EnsureCamera(scene, result);
            EnsureLight(scene, result);
            EnsureSky(scene, result);
            EnsureSimulationRoot(scene, result);
            EnsureTerrain(scene, result);
            EnsureCameraControls(scene, result);
            EnsureInspection(scene, result);
            EnsureForest(scene, result);
            EnsurePickingMode(scene, result);
            EnsureTrailTool(scene, result);
            EnsureLiftTool(scene, result);
            EnsureFacilityTool(scene, result);
            EnsureGuestLinks(scene, result);
            EnsureInterface(scene, result);
            EnsureWinter(scene, result);
            EnsureSound(scene, result);
            if (layout.HasValue) EnsureDemoResort(scene, layout.Value, result);
            EnsureDays(scene, layout == ResortLayout.Starter, result);
            CheckAudioListeners(scene, result);

            if (result.Changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, scenePath))
                {
                    throw new InvalidOperationException($"Could not save bootstrap scene to '{scenePath}'.");
                }

                result.Saved = true;
            }

            return result;
        }

        static void EnsureCamera(Scene scene, BootstrapSetupResult result)
        {
            var go = EnsureObject(scene, CameraId, CameraName, result, out bool createdObject);
            if (createdObject)
            {
                go.tag = "MainCamera";
                // Elevated, angled overview of a future ~2 km mountain.
                go.transform.SetPositionAndRotation(new Vector3(0f, 450f, -650f), Quaternion.Euler(35f, 0f, 0f));
            }

            var camera = EnsureComponent<Camera>(go, createdObject, result, out bool addedCamera);
            if (addedCamera)
            {
                camera.orthographic = false;
                camera.fieldOfView = 50f;
                camera.nearClipPlane = 0.5f;
                camera.farClipPlane = SceneLook.CameraFarClipMeters;
                camera.clearFlags = CameraClearFlags.Skybox;
            }

            EnsureComponent<AudioListener>(go, createdObject, result, out _);
            EnsureComponent<UniversalAdditionalCameraData>(go, createdObject, result, out _);
        }

        static void EnsureLight(Scene scene, BootstrapSetupResult result)
        {
            var go = EnsureObject(scene, LightId, LightName, result, out bool createdObject);
            if (createdObject)
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(50f, -30f, 0f));
            }

            var light = EnsureComponent<Light>(go, createdObject, result, out bool addedLight);
            if (addedLight)
            {
                light.type = LightType.Directional;
                // Only alongside a change that is saved anyway, so a rerun never leaves the scene dirty.
                SceneLook.ApplySun(light);
            }

            EnsureComponent<UniversalAdditionalLightData>(go, createdObject, result, out _);
        }

        /// <summary>
        /// Gives the scene the clear-day look once (gradient sky, sun, ambient, faint haze) and adds the
        /// cloud view. The look is applied only while the scene's skybox is not the gradient sky, so later
        /// edits in the scene survive reruns.
        /// </summary>
        static void EnsureSky(Scene scene, BootstrapSetupResult result)
        {
            var sky = EnsureSkyMaterial(result);
            if (RenderSettings.skybox != sky)
            {
                SceneLook.ApplyEnvironment(sky);
                var light = FindInScene<BootstrapMarker>(scene).FirstOrDefault(m => m.Id == LightId)?.GetComponent<Light>();
                if (light != null) SceneLook.ApplySun(light);
                if (!result.SceneCreated) result.Repaired.Add("Scene: applied the clear-day sky, sun and haze");
            }
            else
            {
                var light = FindInScene<BootstrapMarker>(scene).FirstOrDefault(m => m.Id == LightId)?.GetComponent<Light>();
                if (light != null && SceneLook.HasPreviousDefaultSun(light))
                {
                    light.transform.rotation = Quaternion.Euler(SceneLook.SunEuler);
                    result.Repaired.Add("Scene: moved the sun to the current default angle");
                }
            }

            var camera = FindInScene<BootstrapMarker>(scene).FirstOrDefault(m => m.Id == CameraId)?.GetComponent<Camera>();
            if (camera != null && camera.farClipPlane < SceneLook.CameraFarClipMeters)
            {
                camera.farClipPlane = SceneLook.CameraFarClipMeters;
                result.Repaired.Add($"{camera.name}: far clip raised to {SceneLook.CameraFarClipMeters:0} m for the clouds");
            }

            var go = EnsureObject(scene, SkyId, SkyName, result, out bool createdObject);
            var clouds = EnsureComponent<CloudView>(go, createdObject, result, out _);
            if (clouds.Material == null)
            {
                var serialized = new SerializedObject(clouds);
                serialized.FindProperty("material").objectReferenceValue = EnsureCloudMaterial(result);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!createdObject) result.Repaired.Add($"{go.name}: assigned cloud material");
            }
        }

        /// <summary>Loads the gradient sky material, creating it if it does not exist.</summary>
        public static Material EnsureSkyMaterial(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(SkyMaterialPath);
            if (existing != null) return existing;
            var shader = Shader.Find(SkyShaderName);
            if (shader == null) throw new InvalidOperationException($"Shader '{SkyShaderName}' not found; cannot create the sky material.");
            var material = new Material(shader) { name = "Sky" };
            EnsureFolder(SkyMaterialPath.Substring(0, SkyMaterialPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(material, SkyMaterialPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(SkyMaterialPath);
            return material;
        }

        /// <summary>Loads the cloud material, creating it if it does not exist.</summary>
        public static Material EnsureCloudMaterial(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(CloudMaterialPath);
            if (existing != null) return existing;
            var shader = Shader.Find(ConiferMeshFactory.ShaderName);
            if (shader == null) throw new InvalidOperationException($"Shader '{ConiferMeshFactory.ShaderName}' not found; cannot create the cloud material.");
            var material = new Material(shader) { name = "Cloud", enableInstancing = true };
            material.SetColor("_ShadeColor", SceneLook.CloudShadeColor);
            EnsureFolder(CloudMaterialPath.Substring(0, CloudMaterialPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(material, CloudMaterialPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(CloudMaterialPath);
            return material;
        }

        static void EnsureSimulationRoot(Scene scene, BootstrapSetupResult result)
        {
            var go = EnsureObject(scene, SimulationRootId, SimulationRootName, result, out bool createdObject);
            EnsureComponent<SimulationClockDriver>(go, createdObject, result, out _);
            EnsureComponent<ResortFunds>(go, createdObject, result, out _);
            EnsureComponent<ResortGuests>(go, createdObject, result, out _);
            EnsureComponent<GuestTraffic>(go, createdObject, result, out _);
            EnsureComponent<ResortBusiness>(go, createdObject, result, out _);
        }

        /// <summary>Links the guest roster to the terrain (its seed) and the panel to the roster (Step 5.1).</summary>
        static void EnsureGuestLinks(Scene scene, BootstrapSetupResult result)
        {
            var simulationRoot = EnsureObject(scene, SimulationRootId, SimulationRootName, result, out _);
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            var guests = simulationRoot.GetComponent<ResortGuests>();
            if (guests == null) return;
            var serialized = new SerializedObject(guests);
            bool linked = LinkIfEmpty(serialized, "terrain", terrainObject.GetComponent<TerrainView>());
            if (linked) serialized.ApplyModifiedPropertiesWithoutUndo();
            var panel = terrainObject.GetComponent<TerrainInspectionPanel>();
            bool panelLinked = false;
            if (panel != null)
            {
                var panelSerialized = new SerializedObject(panel);
                panelLinked = LinkIfEmpty(panelSerialized, "guests", guests);
                if (panelLinked) panelSerialized.ApplyModifiedPropertiesWithoutUndo();
            }

            // Guest traffic (Step 5.3): clock, roster, trails, lifts (5.7), terrain heights and the figure material.
            bool trafficLinked = false;
            var traffic = simulationRoot.GetComponent<GuestTraffic>();
            if (traffic != null)
            {
                var trafficSerialized = new SerializedObject(traffic);
                trafficLinked |= LinkIfEmpty(trafficSerialized, "clock", simulationRoot.GetComponent<SimulationClockDriver>());
                trafficLinked |= LinkIfEmpty(trafficSerialized, "guests", guests);
                trafficLinked |= LinkIfEmpty(trafficSerialized, "trailTool", terrainObject.GetComponent<TrailDrawingTool>());
                trafficLinked |= LinkIfEmpty(trafficSerialized, "liftTool", terrainObject.GetComponent<LiftPlacementTool>());
                trafficLinked |= LinkIfEmpty(trafficSerialized, "facilityTool", terrainObject.GetComponent<FacilityPlacementTool>()); // Step 7.4: restaurants serve
                trafficLinked |= LinkIfEmpty(trafficSerialized, "terrain", terrainObject.GetComponent<TerrainView>());
                if (trafficSerialized.FindProperty("material").objectReferenceValue == null)
                    trafficLinked |= LinkIfEmpty(trafficSerialized, "material", EnsureConiferMaterial(result));
                if (trafficLinked) trafficSerialized.ApplyModifiedPropertiesWithoutUndo();
                if (panel != null)
                {
                    var panelSerialized = new SerializedObject(panel);
                    if (LinkIfEmpty(panelSerialized, "traffic", traffic))
                    {
                        panelSerialized.ApplyModifiedPropertiesWithoutUndo();
                        trafficLinked = true;
                    }
                }
            }

            // The business (Step 8.3): the day cycle on SimulationRoot and its panel beside the inspection panel.
            bool businessLinked = false;
            var business = simulationRoot.GetComponent<ResortBusiness>();
            if (business != null && traffic != null)
            {
                var businessSerialized = new SerializedObject(business);
                businessLinked |= LinkIfEmpty(businessSerialized, "clock", simulationRoot.GetComponent<SimulationClockDriver>());
                businessLinked |= LinkIfEmpty(businessSerialized, "guests", guests);
                businessLinked |= LinkIfEmpty(businessSerialized, "traffic", traffic);
                if (businessLinked) businessSerialized.ApplyModifiedPropertiesWithoutUndo();
                var books = EnsureComponent<BusinessPanel>(terrainObject, result.Created.Contains(TerrainName), result, out _);
                var booksSerialized = new SerializedObject(books);
                if (LinkIfEmpty(booksSerialized, "business", business))
                {
                    booksSerialized.ApplyModifiedPropertiesWithoutUndo();
                    businessLinked = true;
                }

                if (panel != null)
                {
                    var panelSerialized = new SerializedObject(panel);
                    if (LinkIfEmpty(panelSerialized, "business", books))
                    {
                        panelSerialized.ApplyModifiedPropertiesWithoutUndo();
                        businessLinked = true;
                    }
                }
            }

            bool fresh = result.Created.Contains(TerrainName) || result.Created.Contains(SimulationRootName);
            if (businessLinked && !fresh) result.Repaired.Add($"{simulationRoot.name}: linked resort business");
            if ((linked || panelLinked) && !fresh) result.Repaired.Add($"{simulationRoot.name}: linked guest roster");
            if (trafficLinked && !fresh) result.Repaired.Add($"{simulationRoot.name}: linked guest traffic");
        }

        static void EnsureTerrain(Scene scene, BootstrapSetupResult result)
        {
            var go = EnsureObject(scene, TerrainId, TerrainName, result, out bool createdObject);
            var view = EnsureComponent<TerrainView>(go, createdObject, result, out _);

            if (view.Material == null)
            {
                var serialized = new SerializedObject(view);
                serialized.FindProperty("material").objectReferenceValue = EnsureTerrainMaterial(result);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!createdObject)
                {
                    result.Repaired.Add($"{go.name}: assigned terrain material");
                }
            }

            if (view.OverlayMaterial == null)
            {
                var serialized = new SerializedObject(view);
                serialized.FindProperty("overlayMaterial").objectReferenceValue = EnsureOverlayMaterial(result);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!createdObject)
                {
                    result.Repaired.Add($"{go.name}: assigned slope overlay material");
                }
            }
        }

        /// <summary>Adds the orbit camera controller to the main camera and points it at the terrain.</summary>
        static void EnsureCameraControls(Scene scene, BootstrapSetupResult result)
        {
            var cameraObject = EnsureObject(scene, CameraId, CameraName, result, out _);
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            bool cameraIsNew = result.Created.Contains(CameraName);
            var controller = EnsureComponent<OrbitCameraController>(cameraObject, cameraIsNew, result, out bool added);

            var serialized = new SerializedObject(controller);
            var terrainProperty = serialized.FindProperty("terrain");
            if (terrainProperty.objectReferenceValue == null)
            {
                terrainProperty.objectReferenceValue = terrainObject.GetComponent<TerrainView>();
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!added && !cameraIsNew)
                {
                    result.Repaired.Add($"{cameraObject.name}: assigned terrain to camera controls");
                }
            }
        }

        /// <summary>Adds the inspection panel to the terrain object and links it to the terrain and camera.</summary>
        static void EnsureInspection(Scene scene, BootstrapSetupResult result)
        {
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            var cameraObject = EnsureObject(scene, CameraId, CameraName, result, out _);
            bool terrainIsNew = result.Created.Contains(TerrainName);
            var panel = EnsureComponent<TerrainInspectionPanel>(terrainObject, terrainIsNew, result, out bool added);

            var serialized = new SerializedObject(panel);
            bool linked = false;
            var terrainProperty = serialized.FindProperty("terrain");
            if (terrainProperty.objectReferenceValue == null)
            {
                terrainProperty.objectReferenceValue = terrainObject.GetComponent<TerrainView>();
                linked = true;
            }

            var cameraProperty = serialized.FindProperty("viewCamera");
            if (cameraProperty.objectReferenceValue == null)
            {
                cameraProperty.objectReferenceValue = cameraObject.GetComponent<Camera>();
                linked = true;
            }

            if (linked)
            {
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!added && !terrainIsNew)
                {
                    result.Repaired.Add($"{terrainObject.name}: linked inspection panel");
                }
            }
        }

        /// <summary>Adds the forest view to the terrain object and links it to the terrain and the conifer material.</summary>
        static void EnsureForest(Scene scene, BootstrapSetupResult result)
        {
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            bool terrainIsNew = result.Created.Contains(TerrainName);
            var forest = EnsureComponent<ForestView>(terrainObject, terrainIsNew, result, out bool added);

            var serialized = new SerializedObject(forest);
            bool linked = false;
            var terrainProperty = serialized.FindProperty("terrain");
            if (terrainProperty.objectReferenceValue == null)
            {
                terrainProperty.objectReferenceValue = terrainObject.GetComponent<TerrainView>();
                linked = true;
            }

            var materialProperty = serialized.FindProperty("material");
            if (materialProperty.objectReferenceValue == null)
            {
                materialProperty.objectReferenceValue = EnsureConiferMaterial(result);
                linked = true;
            }

            if (linked)
            {
                serialized.ApplyModifiedPropertiesWithoutUndo();
                if (!added && !terrainIsNew)
                {
                    result.Repaired.Add($"{terrainObject.name}: linked forest view");
                }
            }
        }

        /// <summary>
        /// Adds the construction input test mode (Step 3.1) to the terrain object and links it to the
        /// terrain, camera, inspection panel and marker material; links the panel back to it.
        /// </summary>
        static void EnsurePickingMode(Scene scene, BootstrapSetupResult result)
        {
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            var cameraObject = EnsureObject(scene, CameraId, CameraName, result, out _);
            bool terrainIsNew = result.Created.Contains(TerrainName);
            var mode = EnsureComponent<TerrainPickingMode>(terrainObject, terrainIsNew, result, out bool added);

            var serialized = new SerializedObject(mode);
            bool linked = false;
            linked |= LinkIfEmpty(serialized, "terrain", terrainObject.GetComponent<TerrainView>());
            linked |= LinkIfEmpty(serialized, "viewCamera", cameraObject.GetComponent<Camera>());
            linked |= LinkIfEmpty(serialized, "panel", terrainObject.GetComponent<TerrainInspectionPanel>());
            if (serialized.FindProperty("markerMaterial").objectReferenceValue == null)
                linked |= LinkIfEmpty(serialized, "markerMaterial", EnsurePickMarkerMaterial(result));
            if (linked) serialized.ApplyModifiedPropertiesWithoutUndo();

            var panel = terrainObject.GetComponent<TerrainInspectionPanel>();
            bool panelLinked = false;
            if (panel != null)
            {
                var panelSerialized = new SerializedObject(panel);
                panelLinked = LinkIfEmpty(panelSerialized, "picking", mode);
                if (panelLinked) panelSerialized.ApplyModifiedPropertiesWithoutUndo();
            }

            if ((linked || panelLinked) && !added && !terrainIsNew)
            {
                result.Repaired.Add($"{terrainObject.name}: linked terrain picking mode");
            }
        }

        /// <summary>
        /// Adds the trail drawing tool (Step 3.2) to the terrain object and links it to the terrain, camera,
        /// camera controls, inspection panel, picking mode and marker material; links the panel back to it.
        /// </summary>
        static void EnsureTrailTool(Scene scene, BootstrapSetupResult result)
        {
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            var cameraObject = EnsureObject(scene, CameraId, CameraName, result, out _);
            bool terrainIsNew = result.Created.Contains(TerrainName);
            var tool = EnsureComponent<TrailDrawingTool>(terrainObject, terrainIsNew, result, out bool added);

            var serialized = new SerializedObject(tool);
            bool linked = false;
            linked |= LinkIfEmpty(serialized, "terrain", terrainObject.GetComponent<TerrainView>());
            linked |= LinkIfEmpty(serialized, "viewCamera", cameraObject.GetComponent<Camera>());
            linked |= LinkIfEmpty(serialized, "cameraController", cameraObject.GetComponent<OrbitCameraController>());
            linked |= LinkIfEmpty(serialized, "panel", terrainObject.GetComponent<TerrainInspectionPanel>());
            linked |= LinkIfEmpty(serialized, "picking", terrainObject.GetComponent<TerrainPickingMode>());
            if (serialized.FindProperty("markerMaterial").objectReferenceValue == null)
                linked |= LinkIfEmpty(serialized, "markerMaterial", EnsurePickMarkerMaterial(result));
            if (serialized.FindProperty("ribbonMaterial").objectReferenceValue == null)
                linked |= LinkIfEmpty(serialized, "ribbonMaterial", EnsureTrailRibbonMaterial(result));
            if (serialized.FindProperty("signTextMaterial").objectReferenceValue == null)
                linked |= LinkIfEmpty(serialized, "signTextMaterial", EnsureSignTextMaterial(result));
            var simulationRoot = EnsureObject(scene, SimulationRootId, SimulationRootName, result, out _);
            linked |= LinkIfEmpty(serialized, "funds", simulationRoot.GetComponent<ResortFunds>());
            if (linked) serialized.ApplyModifiedPropertiesWithoutUndo();

            var panel = terrainObject.GetComponent<TerrainInspectionPanel>();
            bool panelLinked = false;
            if (panel != null)
            {
                var panelSerialized = new SerializedObject(panel);
                panelLinked = LinkIfEmpty(panelSerialized, "trailTool", tool);
                if (panelLinked) panelSerialized.ApplyModifiedPropertiesWithoutUndo();
            }

            if ((linked || panelLinked) && !added && !terrainIsNew)
            {
                result.Repaired.Add($"{terrainObject.name}: linked trail drawing tool");
            }
        }

        /// <summary>
        /// Adds the lift placement tool (Step 4.1) to the terrain object and links it to the terrain, camera,
        /// camera controls, inspection panel, picking mode, trail tool and marker material; links the panel back.
        /// </summary>
        static void EnsureLiftTool(Scene scene, BootstrapSetupResult result)
        {
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            var cameraObject = EnsureObject(scene, CameraId, CameraName, result, out _);
            bool terrainIsNew = result.Created.Contains(TerrainName);
            var tool = EnsureComponent<LiftPlacementTool>(terrainObject, terrainIsNew, result, out bool added);

            var serialized = new SerializedObject(tool);
            bool linked = false;
            linked |= LinkIfEmpty(serialized, "terrain", terrainObject.GetComponent<TerrainView>());
            linked |= LinkIfEmpty(serialized, "viewCamera", cameraObject.GetComponent<Camera>());
            linked |= LinkIfEmpty(serialized, "cameraController", cameraObject.GetComponent<OrbitCameraController>());
            linked |= LinkIfEmpty(serialized, "panel", terrainObject.GetComponent<TerrainInspectionPanel>());
            linked |= LinkIfEmpty(serialized, "picking", terrainObject.GetComponent<TerrainPickingMode>());
            linked |= LinkIfEmpty(serialized, "trailTool", terrainObject.GetComponent<TrailDrawingTool>());
            if (serialized.FindProperty("markerMaterial").objectReferenceValue == null)
                linked |= LinkIfEmpty(serialized, "markerMaterial", EnsurePickMarkerMaterial(result));
            if (serialized.FindProperty("chairMaterial").objectReferenceValue == null)
                linked |= LinkIfEmpty(serialized, "chairMaterial", EnsureConiferMaterial(result));
            var simulationRoot = EnsureObject(scene, SimulationRootId, SimulationRootName, result, out _);
            linked |= LinkIfEmpty(serialized, "clock", simulationRoot.GetComponent<SimulationClockDriver>());
            linked |= LinkIfEmpty(serialized, "funds", simulationRoot.GetComponent<ResortFunds>());
            if (linked) serialized.ApplyModifiedPropertiesWithoutUndo();

            var panel = terrainObject.GetComponent<TerrainInspectionPanel>();
            bool panelLinked = false;
            if (panel != null)
            {
                var panelSerialized = new SerializedObject(panel);
                panelLinked = LinkIfEmpty(panelSerialized, "liftTool", tool);
                if (panelLinked) panelSerialized.ApplyModifiedPropertiesWithoutUndo();
            }

            if ((linked || panelLinked) && !added && !terrainIsNew)
            {
                result.Repaired.Add($"{terrainObject.name}: linked lift placement tool");
            }
        }

        /// <summary>
        /// Adds the facility placement tool (Step 7.1) to the terrain object and links it to the terrain, camera, inspection
        /// panel, picking mode, marker material and (Step 7.3) the resort's funds; links the panel back.
        /// </summary>
        static void EnsureFacilityTool(Scene scene, BootstrapSetupResult result)
        {
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            var cameraObject = EnsureObject(scene, CameraId, CameraName, result, out _);
            bool terrainIsNew = result.Created.Contains(TerrainName);
            var tool = EnsureComponent<FacilityPlacementTool>(terrainObject, terrainIsNew, result, out bool added);

            var serialized = new SerializedObject(tool);
            bool linked = false;
            linked |= LinkIfEmpty(serialized, "terrain", terrainObject.GetComponent<TerrainView>());
            linked |= LinkIfEmpty(serialized, "viewCamera", cameraObject.GetComponent<Camera>());
            linked |= LinkIfEmpty(serialized, "panel", terrainObject.GetComponent<TerrainInspectionPanel>());
            linked |= LinkIfEmpty(serialized, "picking", terrainObject.GetComponent<TerrainPickingMode>());
            if (serialized.FindProperty("markerMaterial").objectReferenceValue == null)
                linked |= LinkIfEmpty(serialized, "markerMaterial", EnsurePickMarkerMaterial(result));
            var simulationRoot = EnsureObject(scene, SimulationRootId, SimulationRootName, result, out _);
            linked |= LinkIfEmpty(serialized, "funds", simulationRoot.GetComponent<ResortFunds>()); // Step 7.3: building spends the resort's cash
            if (linked) serialized.ApplyModifiedPropertiesWithoutUndo();

            var panel = terrainObject.GetComponent<TerrainInspectionPanel>();
            bool panelLinked = false;
            if (panel != null)
            {
                var panelSerialized = new SerializedObject(panel);
                panelLinked = LinkIfEmpty(panelSerialized, "facilityTool", tool);
                if (panelLinked) panelSerialized.ApplyModifiedPropertiesWithoutUndo();
            }

            if ((linked || panelLinked) && !added && !terrainIsNew)
            {
                result.Repaired.Add($"{terrainObject.name}: linked facility placement tool");
            }
        }

        /// <summary>
        /// The player's interface (M11, D96): its document with the theme, linked to the business, the guest traffic, the camera
        /// and the readouts for development, which it puts away until the menu asks for them.
        /// </summary>
        static void EnsureInterface(Scene scene, BootstrapSetupResult result)
        {
            var go = EnsureObject(scene, InterfaceId, InterfaceName, result, out bool created);
            var document = EnsureComponent<UIDocument>(go, created, result, out bool documentAdded);
            var ui = EnsureComponent<ResortUi>(go, created, result, out bool added);
            bool linked = false;
            if (document.panelSettings == null)
            {
                document.panelSettings = EnsureInterfacePanel(result);
                linked = true;
            }

            var simulationRoot = EnsureObject(scene, SimulationRootId, SimulationRootName, result, out _);
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            var cameraObject = EnsureObject(scene, CameraId, CameraName, result, out _);
            var serialized = new SerializedObject(ui);
            linked |= LinkIfEmpty(serialized, "business", simulationRoot.GetComponent<ResortBusiness>());
            linked |= LinkIfEmpty(serialized, "traffic", simulationRoot.GetComponent<GuestTraffic>());
            linked |= LinkIfEmpty(serialized, "cameraController", cameraObject.GetComponent<OrbitCameraController>());
            linked |= LinkIfEmpty(serialized, "inspectionPanel", terrainObject.GetComponent<TerrainInspectionPanel>());
            linked |= LinkIfEmpty(serialized, "businessPanel", terrainObject.GetComponent<BusinessPanel>());
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (linked && !added && !documentAdded && !created) result.Repaired.Add($"{go.name}: linked the interface");
        }

        /// <summary>The winter's stage (M10): snow, equipment, light and weather, all read from the business's mountain.</summary>
        static void EnsureWinter(Scene scene, BootstrapSetupResult result)
        {
            var stage = FindInScene<WinterStage>(scene).FirstOrDefault();
            bool isNew = stage == null;
            if (isNew)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WinterStagePath);
                if (prefab == null)
                {
                    result.Warnings.Add("The winter's prefab is missing; make it with Chairlift & Co. > Winter Art > Create or Update Assets");
                    return;
                }

                stage = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<WinterStage>();
                stage.name = WinterName;
                stage.gameObject.AddComponent<BootstrapMarker>().Assign(WinterId);
                result.Created.Add(WinterName);
            }

            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            var serialized = new SerializedObject(stage);
            bool linked = false;
            linked |= LinkIfEmpty(serialized, "business", EnsureObject(scene, SimulationRootId, SimulationRootName, result, out _).GetComponent<ResortBusiness>());
            linked |= LinkIfEmpty(serialized, "terrain", terrainObject.GetComponent<TerrainView>());
            linked |= LinkIfEmpty(serialized, "trails", terrainObject.GetComponent<TrailDrawingTool>());
            linked |= LinkIfEmpty(serialized, "lifts", terrainObject.GetComponent<LiftPlacementTool>());
            linked |= LinkIfEmpty(serialized, "facilities", terrainObject.GetComponent<FacilityPlacementTool>());
            linked |= LinkIfEmpty(serialized, "clouds", EnsureObject(scene, SkyId, SkyName, result, out _).GetComponent<CloudView>());
            linked |= LinkIfEmpty(serialized, "sun", EnsureObject(scene, LightId, LightName, result, out _).GetComponent<Light>());
            linked |= LinkIfEmpty(serialized, "viewCamera", EnsureObject(scene, CameraId, CameraName, result, out _).GetComponent<Camera>());
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (linked && !isNew) result.Repaired.Add($"{stage.name}: linked to the resort");
        }

        /// <summary>Sets the terrain to the demo map and adds the demo resort builder, linked to the terrain and both tools.</summary>
        static void EnsureDemoResort(Scene scene, ResortLayout layout, BootstrapSetupResult result)
        {
            var terrainObject = EnsureObject(scene, TerrainId, TerrainName, result, out _);
            bool terrainIsNew = result.Created.Contains(TerrainName);
            var view = terrainObject.GetComponent<TerrainView>();
            if (view.Preset != TerrainPreset.DemoResort)
            {
                var serializedView = new SerializedObject(view);
                serializedView.FindProperty("preset").enumValueIndex = (int)TerrainPreset.DemoResort;
                serializedView.ApplyModifiedPropertiesWithoutUndo();
                if (!terrainIsNew) result.Repaired.Add($"{terrainObject.name}: shows the demo map");
            }

            var builder = EnsureComponent<DemoResortBuilder>(terrainObject, terrainIsNew, result, out bool added);
            var serialized = new SerializedObject(builder);
            bool linked = false;
            linked |= LinkIfEmpty(serialized, "terrain", view);
            linked |= LinkIfEmpty(serialized, "lifts", terrainObject.GetComponent<LiftPlacementTool>());
            linked |= LinkIfEmpty(serialized, "trails", terrainObject.GetComponent<TrailDrawingTool>());
            var which = serialized.FindProperty("layout");
            if (which.enumValueIndex != (int)layout)
            {
                which.enumValueIndex = (int)layout;
                linked = true;
            }

            if (linked) serialized.ApplyModifiedPropertiesWithoutUndo();
            if (linked && !added && !terrainIsNew) result.Repaired.Add($"{terrainObject.name}: linked demo resort builder");
        }

        /// <summary>
        /// A new game begins with getting ready for the winter and waits for the player (Steps 8.3, 10.13). The other scenes are for building and looking:
        /// they always have snow, and open as soon as there is something to ski.
        /// </summary>
        static void EnsureDays(Scene scene, bool game, BootstrapSetupResult result)
        {
            var business = EnsureObject(scene, SimulationRootId, SimulationRootName, result, out bool isNew).GetComponent<ResortBusiness>();
            if (game) EnsureComponent<Campaign>(business.gameObject, isNew, result, out _); // companies are started, saved and loaded here (M12)
            if (business.OpenAtStart != game && business.Preseason == game && business.SimulateSnow == game) return;
            var serialized = new SerializedObject(business);
            serialized.FindProperty("openAtStart").boolValue = !game;
            serialized.FindProperty("preseason").boolValue = game;
            serialized.FindProperty("simulateSnow").boolValue = game;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (!isNew) result.Repaired.Add($"{business.name}: {(game ? "waits for the player to open the winter" : "opens by itself, always with snow")}");
        }

        /// <summary>The music and the sounds (14.6), on an object of their own that the interface plays them on.</summary>
        static void EnsureSound(Scene scene, BootstrapSetupResult result)
        {
            var go = EnsureObject(scene, SoundId, SoundName, result, out bool created);
            var sound = EnsureComponent<GameSound>(go, created, result, out bool added);
            var itself = new SerializedObject(sound);
            bool linked = LinkIfEmpty(itself, "bank", SoundSetup.EnsureBank(result));
            itself.ApplyModifiedPropertiesWithoutUndo();
            var ui = new SerializedObject(EnsureObject(scene, InterfaceId, InterfaceName, result, out _).GetComponent<ResortUi>());
            linked |= LinkIfEmpty(ui, "sound", sound);
            ui.ApplyModifiedPropertiesWithoutUndo();
            if (linked && !added && !created) result.Repaired.Add($"{go.name}: linked the sound");
        }

        static bool LinkIfEmpty(SerializedObject serialized, string property, UnityEngine.Object value)
        {
            var p = serialized.FindProperty(property);
            if (p.objectReferenceValue != null || value == null) return false;
            p.objectReferenceValue = value;
            return true;
        }

        /// <summary>Loads the interface's panel settings, creating them with the interface's theme if they do not exist.</summary>
        public static PanelSettings EnsureInterfacePanel(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<PanelSettings>(InterfacePanelPath);
            if (existing != null)
            {
                return existing;
            }

            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(InterfaceThemePath);
            if (theme == null)
            {
                throw new InvalidOperationException($"Theme '{InterfaceThemePath}' not found; cannot create the interface's panel settings.");
            }

            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = theme;
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(UiOptions.DrawnWidth, UiOptions.DrawnHeight);
            settings.screenMatchMode = PanelScreenMatchMode.Expand;
            EnsureFolder(InterfacePanelPath.Substring(0, InterfacePanelPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(settings, InterfacePanelPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(InterfacePanelPath);
            return settings;
        }

        /// <summary>Loads the pick marker material, creating it from the marker shader if it does not exist.</summary>
        public static Material EnsurePickMarkerMaterial(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(PickMarkerMaterialPath);
            if (existing != null)
            {
                return existing;
            }

            var shader = Shader.Find(PickMarkers.ShaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"Shader '{PickMarkers.ShaderName}' not found; cannot create the pick marker material.");
            }

            var material = new Material(shader) { name = "PickMarker" };
            EnsureFolder(PickMarkerMaterialPath.Substring(0, PickMarkerMaterialPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(material, PickMarkerMaterialPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(PickMarkerMaterialPath);
            return material;
        }

        /// <summary>Loads the trail surface material, creating it from the ribbon shader if it does not exist.</summary>
        public static Material EnsureTrailRibbonMaterial(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(TrailRibbonMaterialPath);
            if (existing != null)
            {
                return existing;
            }

            var shader = Shader.Find(TrailDraftView.RibbonShaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"Shader '{TrailDraftView.RibbonShaderName}' not found; cannot create the trail ribbon material.");
            }

            var material = new Material(shader) { name = "TrailRibbon" };
            EnsureFolder(TrailRibbonMaterialPath.Substring(0, TrailRibbonMaterialPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(material, TrailRibbonMaterialPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(TrailRibbonMaterialPath);
            return material;
        }

        /// <summary>Loads the sign lettering material, creating it from the sign text shader if it does not exist.</summary>
        public static Material EnsureSignTextMaterial(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(SignTextMaterialPath);
            if (existing != null)
            {
                return existing;
            }

            var shader = Shader.Find(TrailSigns.TextShaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"Shader '{TrailSigns.TextShaderName}' not found; cannot create the sign text material.");
            }

            var material = new Material(shader) { name = "SignText" };
            EnsureFolder(SignTextMaterialPath.Substring(0, SignTextMaterialPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(material, SignTextMaterialPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(SignTextMaterialPath);
            return material;
        }

        /// <summary>Loads the shared conifer material, creating it (GPU instancing on) if it does not exist.</summary>
        public static Material EnsureConiferMaterial(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(ConiferMaterialPath);
            if (existing != null)
            {
                return existing;
            }

            var shader = Shader.Find(ConiferMeshFactory.ShaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"Shader '{ConiferMeshFactory.ShaderName}' not found; cannot create the conifer material.");
            }

            var material = new Material(shader) { name = "Conifer", enableInstancing = true };
            EnsureFolder(ConiferMaterialPath.Substring(0, ConiferMaterialPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(material, ConiferMaterialPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(ConiferMaterialPath);
            return material;
        }

        /// <summary>Loads the slope overlay material, creating it from the overlay shader if it does not exist.</summary>
        public static Material EnsureOverlayMaterial(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(OverlayMaterialPath);
            if (existing != null)
            {
                return existing;
            }

            var shader = Shader.Find(OverlayShaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"Shader '{OverlayShaderName}' not found; cannot create the overlay material.");
            }

            var material = new Material(shader) { name = "TerrainSlopeOverlay" };
            EnsureFolder(OverlayMaterialPath.Substring(0, OverlayMaterialPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(material, OverlayMaterialPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(OverlayMaterialPath);
            return material;
        }

        /// <summary>Loads the snow terrain material, creating it from the snow shader if it does not exist.</summary>
        public static Material EnsureTerrainMaterial(BootstrapSetupResult result = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterialPath);
            if (existing != null)
            {
                return existing;
            }

            var shader = Shader.Find(TerrainShaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"Shader '{TerrainShaderName}' not found; cannot create the terrain material.");
            }

            var material = new Material(shader) { name = "TerrainSnow" };
            EnsureFolder(TerrainMaterialPath.Substring(0, TerrainMaterialPath.LastIndexOf('/')));
            AssetDatabase.CreateAsset(material, TerrainMaterialPath);
            AssetDatabase.SaveAssets();
            result?.Created.Add(TerrainMaterialPath);
            return material;
        }

        static void CheckAudioListeners(Scene scene, BootstrapSetupResult result)
        {
            var active = FindInScene<AudioListener>(scene)
                .Where(l => l.enabled && l.gameObject.activeInHierarchy)
                .ToList();
            if (active.Count != 1)
            {
                result.Warnings.Add($"Scene has {active.Count} active AudioListeners (expected 1): " +
                                    string.Join(", ", active.Select(l => l.gameObject.name)));
            }
        }

        static GameObject EnsureObject(Scene scene, string id, string defaultName, BootstrapSetupResult result, out bool created)
        {
            var markers = FindInScene<BootstrapMarker>(scene).Where(m => m.Id == id).ToList();
            if (markers.Count > 1)
            {
                result.Warnings.Add($"{markers.Count} objects carry setup id '{id}'; using '{markers[0].name}'. Remove the duplicates.");
            }

            if (markers.Count > 0)
            {
                created = false;
                return markers[0].gameObject;
            }

            var go = new GameObject(defaultName);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<BootstrapMarker>().Assign(id);
            result.Created.Add(defaultName);
            created = true;
            return go;
        }

        static T EnsureComponent<T>(GameObject go, bool objectIsNew, BootstrapSetupResult result, out bool added)
            where T : Component
        {
            if (go.TryGetComponent(out T existing))
            {
                added = false;
                return existing;
            }

            var component = go.AddComponent<T>();
            if (!objectIsNew)
            {
                result.Repaired.Add($"{go.name}: added {typeof(T).Name}");
            }

            added = true;
            return component;
        }

        static IEnumerable<T> FindInScene<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));

        static void ThrowIfAnyOpenSceneIsDirty()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var open = SceneManager.GetSceneAt(i);
                if (open.isDirty)
                {
                    string name = string.IsNullOrEmpty(open.path) ? "Untitled" : open.path;
                    throw new InvalidOperationException(
                        $"Scene '{name}' has unsaved changes. Save or discard them before running bootstrap setup.");
                }
            }
        }

        static void ValidateScenePath(string scenePath)
        {
            if (string.IsNullOrEmpty(scenePath) ||
                !scenePath.StartsWith("Assets/", StringComparison.Ordinal) ||
                !scenePath.EndsWith(".unity", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Scene path must be under Assets/ and end in .unity: '{scenePath}'.", nameof(scenePath));
            }
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            int slash = folder.LastIndexOf('/');
            string parent = folder.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folder.Substring(slash + 1));
        }

        static void LogResult(BootstrapSetupResult result)
        {
            if (result.Warnings.Count > 0)
            {
                Debug.LogWarning(result.ToString());
            }
            else
            {
                Debug.Log(result.ToString());
            }
        }
    }
}
