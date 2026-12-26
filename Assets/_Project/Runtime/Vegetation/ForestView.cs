using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;

namespace ChairliftCo.Runtime.Vegetation
{
    /// <summary>
    /// Shows the trees <see cref="ForestLayout"/> places on the terrain, rebuilding whenever the terrain is
    /// built. Trees are runtime objects under a "Forest" child and are never saved into the scene.
    /// Starter sites (base pad, starter lift line and top station) are kept free when the terrain comes from
    /// the mountain generator, and <see cref="AddClearing"/> cuts further clearings.
    /// One object per tree for now; Step 2.7 batches them.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Forest View")]
    public sealed class ForestView : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;

        [Tooltip("Material for every tree (ChairliftCo/Faceted Vertex Color).")]
        [SerializeField] Material material;

        [Tooltip("Keep the base pad, the starter lift line and its top station free of trees.")]
        [SerializeField] bool protectStarterSites = true;

        readonly List<GameObject> _treeObjects = new List<GameObject>();
        readonly List<Mesh> _variantMeshes = new List<Mesh>();
        readonly List<ExclusionZone> _clearings = new List<ExclusionZone>();
        GameObject _container;
        TerrainView _subscribed;

        public TerrainView Terrain
        {
            get => terrain;
            set
            {
                terrain = value;
                Subscribe();
            }
        }

        public Material Material => material;

        public ForestSettings Settings { get; } = new ForestSettings();

        public StarterSiteSettings StarterSiteSettings { get; } = new StarterSiteSettings();

        public bool ProtectStarterSites
        {
            get => protectStarterSites;
            set => protectStarterSites = value;
        }

        /// <summary>Starter sites of the last build; null without a generated mountain or when not protected.</summary>
        public StarterSites StarterSites { get; private set; }

        /// <summary>Every zone kept free in the last build (starter sites, then clearings); null before the terrain exists.</summary>
        public ExclusionMask Exclusions { get; private set; }

        /// <summary>Clearings added with <see cref="AddClearing"/>; they survive terrain rebuilds.</summary>
        public IReadOnlyList<ExclusionZone> Clearings => _clearings;

        /// <summary>Trees of the last build; null before the terrain exists.</summary>
        public IReadOnlyList<PlacedTree> Trees { get; private set; }

        public ulong Checksum { get; private set; }
        public IReadOnlyList<GameObject> TreeObjects => _treeObjects;

        /// <summary>One shared mesh per standard variation (index = variant).</summary>
        public IReadOnlyList<Mesh> VariantMeshes => _variantMeshes;

        void OnEnable() => Subscribe();

        void OnDisable()
        {
            if (_subscribed != null) _subscribed.Built -= OnTerrainBuilt;
            _subscribed = null;
        }

        void OnDestroy() => Clear();

        void Subscribe()
        {
            if (_subscribed == terrain) return;
            if (_subscribed != null) _subscribed.Built -= OnTerrainBuilt;
            _subscribed = enabled && gameObject.activeInHierarchy ? terrain : null;
            if (_subscribed == null) return;
            _subscribed.Built += OnTerrainBuilt;
            if (_subscribed.Query != null) Rebuild(); // terrain was built before we subscribed
        }

        void OnTerrainBuilt(TerrainView _) => Rebuild();

        /// <summary>Cuts a clearing and rebuilds the forest (trees elsewhere stay exactly where they were).</summary>
        public void AddClearing(ExclusionZone zone)
        {
            _clearings.Add(zone);
            Rebuild();
        }

        /// <summary>Removes the clearings with this name and rebuilds; returns how many were removed.</summary>
        public int RemoveClearing(string name)
        {
            int removed = _clearings.RemoveAll(z => z.Name == name);
            if (removed > 0) Rebuild();
            return removed;
        }

        /// <summary>Places trees for the terrain's current field and seed and replaces the shown ones.</summary>
        public void Rebuild()
        {
            Clear();
            if (terrain == null || terrain.Query == null) return;

            var mountain = terrain.Mountain;
            StarterSites = protectStarterSites && mountain != null && mountain.BaseSite != null && mountain.Field == terrain.HeightField
                ? StarterSites.Plan(mountain, StarterSiteSettings)
                : null;
            Exclusions = StarterSites != null ? StarterSites.ToMask() : new ExclusionMask();
            foreach (var zone in _clearings) Exclusions.Add(zone);

            Trees = ForestLayout.Generate(terrain.Query, terrain.Seed, Settings, Exclusions);
            Checksum = ForestLayout.ComputeChecksum(Trees);
            if (material == null) return;

            foreach (var variation in ConiferGenerator.StandardVariations())
            {
                var mesh = ConiferMeshFactory.CreateMesh(variation);
                mesh.hideFlags = HideFlags.DontSave;
                _variantMeshes.Add(mesh);
            }

            _container = new GameObject("Forest") { hideFlags = HideFlags.DontSave };
            _container.transform.SetParent(terrain.transform, false);
            var frame = terrain.HeightField.Frame;
            foreach (var tree in Trees)
            {
                var go = new GameObject("Tree") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(_container.transform, false);
                go.transform.localPosition = frame.MapToWorld(tree.Position, tree.ElevationMeters).ToVector3();
                go.transform.localRotation = Quaternion.Euler(0f, (float)tree.YawDegrees, 0f);
                go.transform.localScale = Vector3.one * (float)tree.Scale;
                go.AddComponent<MeshFilter>().sharedMesh = _variantMeshes[tree.Variant];
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
                _treeObjects.Add(go);
            }
        }

        public void Clear()
        {
            foreach (var go in _treeObjects) DestroyOwned(go);
            foreach (var mesh in _variantMeshes) DestroyOwned(mesh);
            DestroyOwned(_container);
            _treeObjects.Clear();
            _variantMeshes.Clear();
            _container = null;
            Trees = null;
            Checksum = 0;
            StarterSites = null;
            Exclusions = null;
        }

        static void DestroyOwned(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
