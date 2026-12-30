using System;
using System.Linq;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Guests;
using ChairliftCo.Runtime.Inspection;
using ChairliftCo.Runtime.Interface;
using ChairliftCo.Runtime.Setup;
using ChairliftCo.Runtime.Showcase;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Viewing;
using ChairliftCo.Runtime.Winter;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace ChairliftCo.Editor.Title
{
    /// <summary>
    /// Makes the title's scene (12B.1, 12B.2) out of the demo resort's: the same mountain, lifts, buildings and winter, without a business, guests,
    /// the game's interface, the player's camera and everything for development. Repeatable; what is there already is kept.
    /// </summary>
    public static class TitleSceneSetup
    {
        public const string ScenePath = "Assets/_Project/Scenes/Title.unity", TitleId = "title.screen", TitleName = "Title";

        /// <summary>Entry point for <c>-executeMethod ChairliftCo.Editor.Title.TitleSceneSetup.CreateOrUpdate</c>.</summary>
        [MenuItem("Chairlift & Co./Setup/Create or Update Title Scene", priority = 13)]
        public static void CreateOrUpdate()
        {
            BootstrapSceneSetup.CreateOrUpdate(ScenePath, ResortLayout.Demo);
            foreach (var ui in Object.FindObjectsByType<ResortUi>(FindObjectsInactive.Include)) Object.DestroyImmediate(ui.gameObject);
            Remove<BusinessPanel>();
            Remove<TerrainPickingMode>();
            Remove<TerrainInspectionPanel>();
            Remove<OrbitCameraController>();
            Remove<ResortBusiness>();
            Remove<GuestTraffic>();
            Remove<ResortGuests>();

            var terrain = Object.FindAnyObjectByType<TerrainView>();
            var view = Object.FindAnyObjectByType<Camera>();
            var title = Object.FindObjectsByType<BootstrapMarker>(FindObjectsInactive.Include).FirstOrDefault(m => m.Id == TitleId)?.gameObject;
            if (title == null)
            {
                title = new GameObject(TitleName);
                title.AddComponent<BootstrapMarker>().Assign(TitleId);
            }

            var document = Ensure<UIDocument>(title);
            if (document.panelSettings == null) document.panelSettings = BootstrapSceneSetup.EnsureInterfacePanel();
            var showcase = Ensure<MountainShowcase>(title);
            showcase.Link(terrain, terrain.GetComponent<LiftPlacementTool>(), terrain.GetComponent<TrailDrawingTool>(), terrain.GetComponent<FacilityPlacementTool>(), terrain.GetComponent<DemoResortBuilder>(),
                Object.FindAnyObjectByType<WinterStage>(), Object.FindAnyObjectByType<SimulationClockDriver>(), view, BootstrapSceneSetup.EnsureConiferMaterial());
            Ensure<Campaign>(title); // companies are started and loaded from here
            Ensure<TitleScreen>(title).Showcase = showcase;
            title.GetComponent<TitleScreen>().Sound = Object.FindAnyObjectByType<GameSound>();
            foreach (var component in new Object[] { document, showcase, title.GetComponent<TitleScreen>(), terrain.GetComponent<DemoResortBuilder>() }) EditorUtility.SetDirty(component);

            var scene = title.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new InvalidOperationException("Could not save " + ScenePath);
            InTheGame();
            Debug.Log("[Title setup] saved " + ScenePath);
        }

        /// <summary>The title is what the game starts with.</summary>
        static void InTheGame()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            if (EditorBuildSettings.scenes.Length == scenes.Count && EditorBuildSettings.scenes[0].path == ScenePath) return;
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        static T Ensure<T>(GameObject on) where T : Component => on.TryGetComponent<T>(out var there) ? there : on.AddComponent<T>();

        static void Remove<T>() where T : Component
        {
            foreach (var component in Object.FindObjectsByType<T>(FindObjectsInactive.Include)) Object.DestroyImmediate(component);
        }
    }
}
