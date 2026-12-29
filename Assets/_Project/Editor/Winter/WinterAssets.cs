using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Editor.Setup;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Demo;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Sky;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using ChairliftCo.Runtime.Winter;
using ChairliftCo.Runtime.Winter.Preview;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace ChairliftCo.Editor.Winter
{
    /// <summary>
    /// Makes the assets of the M10 art again: materials, the stage and equipment prefabs, and the isolated preview scene. Safe to run
    /// any number of times; existing materials keep what was tuned in them. The game's own scenes are never opened for writing.
    /// </summary>
    public static class WinterAssets
    {
        public const string Materials = "Assets/_Project/Materials/Winter/", Prefabs = "Assets/_Project/Prefabs/Winter/", StagePrefab = Prefabs + "WinterStage.prefab", PreviewScene = "Assets/_Project/Scenes/M10ArtPreview.unity";

        [MenuItem("Chairlift & Co./Winter Art/Create or Update Assets", priority = 40)]
        public static void CreateOrUpdate()
        {
            var made = new List<string>();
            var trace = Material("GroomingTrace", "ChairliftCo/Winter/Grooming Trace", made);
            var water = Material("ReservoirWater", "ChairliftCo/Winter/Reservoir Water", made);
            var mist = Material("SnowMist", "ChairliftCo/Winter/Snow Mist", made);
            var fall = Material("Precipitation", "ChairliftCo/Winter/Precipitation", made);
            var surface = BootstrapSceneSetup.EnsureConiferMaterial();

            Prefab(StagePrefab, made, go =>
            {
                var cover = go.AddComponent<SnowCoverView>();
                cover.TraceMaterial = trace;
                go.AddComponent<MogulField>().Cover = cover;
                Assign(go.AddComponent<WinterStage>(), ("equipment", surface), ("water", water), ("mist", mist), ("precipitation", fall));
            });
            foreach (WinterEquipment kind in Enum.GetValues(typeof(WinterEquipment)))
                Prefab(Prefabs + kind + ".prefab", made, go => go.AddComponent<EquipmentModel>().Set(kind, surface, water));
            AssetDatabase.SaveAssets();
            Debug.Log("[Winter art] " + (made.Count == 0 ? "everything was there" : "made " + string.Join(", ", made)));
        }

        /// <summary>The demo resort with the stage and the scenario player in it, without the game's interface.</summary>
        [MenuItem("Chairlift & Co./Winter Art/Create or Update Preview Scene", priority = 41)]
        public static void CreateOrUpdatePreviewScene()
        {
            CreateOrUpdate();
            BootstrapSceneSetup.CreateOrUpdate(PreviewScene, ResortLayout.Demo);
            foreach (var document in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include)) document.gameObject.SetActive(false);
            var business = Object.FindAnyObjectByType<ResortBusiness>();
            if (business != null) Assign(business, ("openAtStart", false));
            var stage = Object.FindAnyObjectByType<WinterStage>();
            if (stage == null) stage = ((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(StagePrefab))).GetComponent<WinterStage>();
            var terrain = Object.FindAnyObjectByType<TerrainView>();
            var trails = Object.FindAnyObjectByType<TrailDrawingTool>();
            stage.Link(terrain, trails, Object.FindAnyObjectByType<LiftPlacementTool>(), Object.FindAnyObjectByType<FacilityPlacementTool>(), Object.FindAnyObjectByType<CloudView>(),
                Object.FindObjectsByType<Light>().First(l => l.type == LightType.Directional), UnityEngine.Camera.main);
            var player = stage.GetComponent<WinterPreviewer>();
            if (player == null) player = stage.gameObject.AddComponent<WinterPreviewer>();
            player.Link(stage, terrain, trails, Object.FindAnyObjectByType<DemoResortBuilder>());
            EditorUtility.SetDirty(stage);
            EditorUtility.SetDirty(player);
            var scene = stage.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, PreviewScene)) throw new InvalidOperationException("Could not save " + PreviewScene);
            Debug.Log("[Winter art] saved " + PreviewScene);
        }

        static Material Material(string name, string shaderName, List<string> made)
        {
            string path = Materials + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"Shader '{shaderName}' not found.");
            Folder(Materials);
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
            made.Add(path);
            return material;
        }

        static void Prefab(string path, List<string> made, Action<GameObject> fill)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            Folder(Prefabs);
            var go = new GameObject(System.IO.Path.GetFileNameWithoutExtension(path));
            try
            {
                go.SetActive(false); // nothing wakes up while it is being filled in
                fill(go);
                go.SetActive(true);
                foreach (Transform child in go.transform.Cast<Transform>().ToList()) Object.DestroyImmediate(child.gameObject); // made again when it wakes
                PrefabUtility.SaveAsPrefabAsset(go, path);
                made.Add(path);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        static void Assign(Object target, params (string Field, object Value)[] values)
        {
            var serialized = new SerializedObject(target);
            foreach (var (field, value) in values)
            {
                var property = serialized.FindProperty(field) ?? throw new InvalidOperationException($"{target.GetType().Name} has no '{field}'.");
                if (value is bool on) property.boolValue = on;
                else property.objectReferenceValue = (Object)value;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Folder(string path)
        {
            string at = "Assets";
            foreach (string part in path.TrimEnd('/').Split('/').Skip(1))
            {
                if (!AssetDatabase.IsValidFolder(at + "/" + part)) AssetDatabase.CreateFolder(at, part);
                at += "/" + part;
            }
        }
    }
}
