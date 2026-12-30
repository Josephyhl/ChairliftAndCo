using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Vegetation
{
    /// <summary>How the forest is drawn.</summary>
    public enum ForestRenderMode
    {
        /// <summary>GPU instancing: one draw per variant and cell, culled by the camera (Step 2.7), far cells with simpler trees (Step 13.4).</summary>
        Instanced,

        /// <summary>One scene object per tree (Step 2.4's way; kept to compare and as a fallback).</summary>
        PerTreeObjects,
    }

    /// <summary>
    /// Shows the trees <see cref="ForestLayout"/> places on the terrain, rebuilding whenever the terrain is
    /// built. Trees are runtime objects under a "Forest" child and are never saved into the scene.
    /// Starter sites (base pad, starter lift line and top station) are kept free when the terrain comes from
    /// the mountain generator, and <see cref="AddClearing"/> cuts further clearings.
    /// Trees are drawn with GPU instancing from <see cref="ForestBatching"/> batches, submitted for each
    /// camera as it starts rendering (so play mode, the scene view and manual renders all see them, with
    /// shadows); without instancing support, or with <see cref="ForestRenderMode.PerTreeObjects"/>, each tree
    /// is a runtime object under a "Forest" child instead. Nothing is saved into the scene.
    /// <see cref="ClearTrees"/> (Step 3.6) removes the trees a hard-edged clearing covers without placing
    /// the forest again, and <see cref="HighlightTrees"/> marks trees a preview would clear.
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

        [Tooltip("Instanced: few draws, culled per cell. Per-tree objects: one renderer per tree (for comparison).")]
        [SerializeField] ForestRenderMode renderMode = ForestRenderMode.Instanced;

        readonly List<GameObject> _treeObjects = new List<GameObject>();
        readonly List<Mesh> _variantMeshes = new List<Mesh>();
        readonly List<Mesh> _distantMeshes = new List<Mesh>();
        readonly List<ExclusionZone> _clearings = new List<ExclusionZone>();
        readonly List<InstancedDraw> _draws = new List<InstancedDraw>();
        bool _drawing;

        /// <summary>Tint of trees marked for clearing (multiplies the vertex colors; above 1 brightens).</summary>
        public static readonly Color HighlightTint = new Color(3.0f, 1.15f, 0.35f, 1f);
        static readonly int TintId = Shader.PropertyToID("_Tint");

        // Highlight: per tree, its draw and slot (instanced) so its matrix can be swapped for a zero one.
        int[] _drawOf;
        int[] _slotOf;
        readonly List<int> _highlighted = new List<int>();
        readonly List<Matrix4x4> _savedMatrices = new List<Matrix4x4>();
        readonly List<HighlightDraw> _highlightDraws = new List<HighlightDraw>();
        int _highlightDrawCount;
        Material _highlightMaterial;
        readonly List<int> _cleared = new List<int>();

        sealed class HighlightDraw
        {
            public int Variant;
            public readonly Matrix4x4[] Matrices = new Matrix4x4[ForestBatching.MaxInstancesPerDraw];
            public int Count;
            public Bounds Bounds;
        }

        /// <summary>One instanced draw: world matrices of up to 1,023 trees of one variant, and their bounds.</summary>
        public sealed class InstancedDraw
        {
            public InstancedDraw(int variant, Matrix4x4[] matrices, Bounds bounds)
            {
                Variant = variant;
                Matrices = matrices;
                Bounds = bounds;
            }

            public int Variant { get; }
            public Matrix4x4[] Matrices { get; }
            public Bounds Bounds { get; }
        }
        GameObject _container;
        TerrainView _subscribed;
        readonly RockScatter _rocks = new RockScatter();
        readonly TerrainSkirt _skirt = new TerrainSkirt();

        /// <summary>Rock outcrops between the trees (art pass 2), and the cut edge of the map; drawn with the same material, cosmetic only.</summary>
        public RockScatter Rocks => _rocks;
        public TerrainSkirt Skirt => _skirt;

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

        /// <summary>Requested drawing mode; see <see cref="ActiveRenderMode"/> for what the last build used.</summary>
        public ForestRenderMode RenderMode
        {
            get => renderMode;
            set => renderMode = value;
        }

        /// <summary>How the last build draws its trees (instancing falls back to objects when unsupported).</summary>
        public ForestRenderMode ActiveRenderMode { get; private set; }

        /// <summary>Instanced draws of the last build, submitted to every camera (before its culling); empty in object mode.</summary>
        public IReadOnlyList<InstancedDraw> InstancedDraws => _draws;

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

        /// <summary>The same variations for afar, with a tenth of the triangles (Step 13.4).</summary>
        public IReadOnlyList<Mesh> DistantMeshes => _distantMeshes;

        /// <summary>
        /// Trees are drawn in full up to where a pixel covers this many meters, and as <see cref="DistantMeshes"/> beyond. Zero draws all of them
        /// in full, with full shadows.
        /// </summary>
        public float DetailMetersPerPixel { get; set; } = 0.75f;

        /// <summary>However fine or coarse the screen is, the change lies between these distances.</summary>
        const float LeastDetailMeters = 500f, MostDetailMeters = 1200f;

        /// <summary>Within this distance a tree's shadow is its own; beyond, that of the simpler tree.</summary>
        const float DetailedShadowMeters = 200f;

        /// <summary>How far down the light the shadow of a tree outside the view may still fall into it.</summary>
        const float ShadowReachMeters = 400f;

        readonly Plane[] _view = new Plane[6];

        void OnEnable() => Subscribe();

        void OnDisable()
        {
            if (_subscribed != null) _subscribed.Built -= OnTerrainBuilt;
            _subscribed = null;
        }

        void OnDestroy()
        {
            Clear();
            DestroyOwned(_highlightMaterial);
            _highlightMaterial = null;
        }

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

        /// <summary>The ground a saved game has cleared, in place of what is there (Step 12.3); the trees around it grow from their seed.</summary>
        public void Restore(IEnumerable<ExclusionZone> clearings)
        {
            _clearings.Clear();
            _clearings.AddRange(clearings);
            if (Trees != null) Rebuild();
        }

        /// <summary>
        /// Cuts a hard-edged clearing (no feather) by removing exactly the trees it covers — the forest
        /// <see cref="Rebuild"/> would place with the clearing — without placing the others again. The clearing
        /// is kept, so later rebuilds reproduce it. A feathered zone falls back to <see cref="AddClearing"/>.
        /// Returns how many trees were removed.
        /// </summary>
        public int ClearTrees(ExclusionZone zone)
        {
            if (zone.FeatherMeters != 0.0 || Trees == null)
            {
                int before = Trees != null ? Trees.Count : 0;
                AddClearing(zone);
                return Trees != null ? System.Math.Max(0, before - Trees.Count) : 0;
            }

            ClearHighlight();
            ForestClearing.FindCleared(Trees, zone, Settings.ExclusionClearanceMeters, _cleared);
            _clearings.Add(zone);
            Exclusions.Add(zone);
            _rocks.Remove(zone);
            if (_cleared.Count == 0) return 0;

            var kept = new List<PlacedTree>(Trees.Count - _cleared.Count);
            for (int i = 0, c = 0; i < Trees.Count; i++)
            {
                if (c < _cleared.Count && _cleared[c] == i) { c++; continue; }
                kept.Add(Trees[i]);
            }

            if (ActiveRenderMode == ForestRenderMode.PerTreeObjects)
            {
                for (int c = _cleared.Count - 1; c >= 0; c--)
                {
                    int index = _cleared[c];
                    if (index >= _treeObjects.Count) continue;
                    DestroyOwned(_treeObjects[index]);
                    _treeObjects.RemoveAt(index);
                }
            }

            Trees = kept;
            Checksum = ForestLayout.ComputeChecksum(Trees);
            if (ActiveRenderMode == ForestRenderMode.Instanced && _variantMeshes.Count > 0)
            {
                _draws.Clear();
                BuildInstancedDraws();
            }

            return _cleared.Count;
        }

        /// <summary>Trees currently marked by <see cref="HighlightTrees"/> (indices into <see cref="Trees"/>).</summary>
        public IReadOnlyList<int> HighlightedTrees => _highlighted;

        /// <summary>
        /// Draws these trees (indices into <see cref="Trees"/>) tinted with <see cref="HighlightTint"/> instead
        /// of normally, replacing the previous marking. Allocates nothing once its buffers have grown.
        /// </summary>
        public void HighlightTrees(IReadOnlyList<int> indices)
        {
            ClearHighlight();
            if (indices == null || indices.Count == 0 || Trees == null || material == null) return;
            if (_highlightMaterial == null)
            {
                _highlightMaterial = new Material(material) { name = material.name + " (clearing highlight)", hideFlags = HideFlags.DontSave };
                _highlightMaterial.SetColor(TintId, HighlightTint);
            }

            for (int k = 0; k < indices.Count; k++)
            {
                int index = indices[k];
                if (index < 0 || index >= Trees.Count) continue;
                _highlighted.Add(index);
                if (ActiveRenderMode == ForestRenderMode.PerTreeObjects)
                {
                    if (index < _treeObjects.Count) _treeObjects[index].GetComponent<MeshRenderer>().sharedMaterial = _highlightMaterial;
                    continue;
                }

                if (_drawOf == null) continue;
                var draw = _draws[_drawOf[index]];
                int slot = _slotOf[index];
                var matrix = draw.Matrices[slot];
                _savedMatrices.Add(matrix);
                draw.Matrices[slot] = Matrix4x4.zero; // degenerate: draws nothing
                AddHighlightInstance(draw.Variant, matrix);
            }
        }

        /// <summary>Removes the clearing highlight; every tree draws normally again.</summary>
        public void ClearHighlight()
        {
            if (ActiveRenderMode == ForestRenderMode.PerTreeObjects)
            {
                foreach (int index in _highlighted)
                    if (index < _treeObjects.Count && _treeObjects[index] != null) _treeObjects[index].GetComponent<MeshRenderer>().sharedMaterial = material;
            }
            else if (_drawOf != null)
            {
                for (int k = 0; k < _savedMatrices.Count; k++)
                {
                    int index = _highlighted[k];
                    _draws[_drawOf[index]].Matrices[_slotOf[index]] = _savedMatrices[k];
                }
            }

            _highlighted.Clear();
            _savedMatrices.Clear();
            _highlightDrawCount = 0;
        }

        void AddHighlightInstance(int variant, Matrix4x4 matrix)
        {
            HighlightDraw target = null;
            for (int d = 0; d < _highlightDrawCount; d++)
            {
                var draw = _highlightDraws[d];
                if (draw.Variant == variant && draw.Count < draw.Matrices.Length) { target = draw; break; }
            }

            if (target == null)
            {
                if (_highlightDrawCount == _highlightDraws.Count) _highlightDraws.Add(new HighlightDraw());
                target = _highlightDraws[_highlightDrawCount++];
                target.Variant = variant;
                target.Count = 0;
            }

            var mesh = _variantMeshes[variant];
            float reach = mesh.bounds.extents.magnitude * 2f;
            var center = matrix.MultiplyPoint3x4(mesh.bounds.center);
            var bounds = new Bounds(center, new Vector3(reach, reach, reach) * matrix.lossyScale.x);
            if (target.Count == 0) target.Bounds = bounds;
            else target.Bounds.Encapsulate(bounds);
            target.Matrices[target.Count++] = matrix;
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
                var distant = ConiferMeshFactory.CreateMesh(ConiferGenerator.GenerateDistant(variation.Variant));
                distant.name += " from afar";
                distant.hideFlags = HideFlags.DontSave;
                _distantMeshes.Add(distant);
            }

            bool canInstance = SystemInfo.supportsInstancing && material.enableInstancing;
            ActiveRenderMode = renderMode == ForestRenderMode.Instanced && canInstance ? ForestRenderMode.Instanced : ForestRenderMode.PerTreeObjects;
            if (ActiveRenderMode == ForestRenderMode.Instanced) BuildInstancedDraws();
            else BuildTreeObjects();
            if (!canInstance) return;
            _rocks.Build(terrain.Query, terrain.Seed, Exclusions, Trees, terrain.transform.localToWorldMatrix);
            _skirt.Build(terrain.HeightField, terrain.Query);
            StartDrawing();
        }

        void StartDrawing()
        {
            if (!_drawing) RenderPipelineManager.beginCameraRendering += DrawForCamera;
            _drawing = true;
        }

        void BuildInstancedDraws()
        {
            var frame = terrain.HeightField.Frame;
            var toWorld = terrain.transform.localToWorldMatrix;
            _drawOf = new int[Trees.Count];
            _slotOf = new int[Trees.Count];
            foreach (var batch in ForestBatching.Group(Trees, ForestBatching.CellMetersFor(terrain.HeightField.Frame.SizeMeters)))
            {
                var mesh = _variantMeshes[batch.Variant];
                var meshBounds = mesh.bounds;
                float reach = meshBounds.extents.magnitude;
                var matrices = new Matrix4x4[batch.Trees.Count];
                var bounds = new Bounds();
                for (int i = 0; i < matrices.Length; i++)
                {
                    _drawOf[batch.Trees[i]] = _draws.Count;
                    _slotOf[batch.Trees[i]] = i;
                    var tree = Trees[batch.Trees[i]];
                    var local = Matrix4x4.TRS(frame.MapToWorld(tree.Position, tree.ElevationMeters).ToVector3(),
                        Quaternion.Euler(0f, (float)tree.YawDegrees, 0f), Vector3.one * (float)tree.Scale);
                    matrices[i] = toWorld * local;
                    var treeBounds = new Bounds(matrices[i].MultiplyPoint3x4(meshBounds.center), Vector3.one * (2f * reach * (float)tree.Scale));
                    if (i == 0) bounds = treeBounds;
                    else bounds.Encapsulate(treeBounds);
                }

                _draws.Add(new InstancedDraw(batch.Variant, matrices, bounds));
            }

            StartDrawing();
        }

        void DrawForCamera(ScriptableRenderContext context, Camera camera)
        {
            if (this == null || material == null || camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection) return;
            float detail = DetailMeters(camera);
            var sun = RenderSettings.sun;
            var eye = camera.transform.position;
            GeometryUtility.CalculateFrustumPlanes(camera, _view);
            foreach (var draw in _draws)
            {
                bool seen = GeometryUtility.TestPlanesAABB(_view, draw.Bounds);
                if (!seen && sun != null)
                {
                    // Out of sight: only its shadow can matter. The matrices of a skipped cell are never handed over.
                    var shaded = draw.Bounds;
                    shaded.Encapsulate(new Bounds(draw.Bounds.center + ShadowReachMeters * sun.transform.forward, draw.Bounds.size));
                    if (!GeometryUtility.TestPlanesAABB(_view, shaded)) continue;
                }

                float away = Mathf.Sqrt(draw.Bounds.SqrDistance(eye));
                Mesh full = _variantMeshes[draw.Variant], distant = _distantMeshes[draw.Variant];
                if (away < Mathf.Min(detail, DetailedShadowMeters) || float.IsPositiveInfinity(detail)) Submit(camera, draw, full, ShadowCastingMode.On);
                else if (away >= detail) Submit(camera, draw, distant, ShadowCastingMode.On);
                else
                {
                    if (seen) Submit(camera, draw, full, ShadowCastingMode.Off);
                    Submit(camera, draw, distant, ShadowCastingMode.ShadowsOnly);
                }
            }

            _rocks.Draw(camera, material, gameObject.layer);
            if (terrain != null) _skirt.Draw(camera, material, gameObject.layer, terrain.transform.localToWorldMatrix);

            if (_highlightMaterial == null) return;
            for (int d = 0; d < _highlightDrawCount; d++)
            {
                var draw = _highlightDraws[d];
                var parameters = new RenderParams(_highlightMaterial)
                {
                    camera = camera,
                    layer = gameObject.layer,
                    worldBounds = draw.Bounds,
                    shadowCastingMode = ShadowCastingMode.On,
                    receiveShadows = true,
                };
                Graphics.RenderMeshInstanced(parameters, _variantMeshes[draw.Variant], 0, draw.Matrices, draw.Count);
            }
        }

        void Submit(Camera camera, InstancedDraw draw, Mesh mesh, ShadowCastingMode shadows)
        {
            var parameters = new RenderParams(material)
            {
                camera = camera,
                layer = gameObject.layer,
                worldBounds = draw.Bounds,
                shadowCastingMode = shadows,
                receiveShadows = true,
            };
            Graphics.RenderMeshInstanced(parameters, mesh, 0, draw.Matrices);
        }

        /// <summary>From how far off this camera sees the simpler trees; infinite when it is to see none.</summary>
        float DetailMeters(Camera camera)
        {
            if (DetailMetersPerPixel <= 0f || camera.orthographic) return float.PositiveInfinity;
            float meters = DetailMetersPerPixel * Mathf.Max(1, camera.pixelHeight) / (2f * Mathf.Tan(0.5f * camera.fieldOfView * Mathf.Deg2Rad));
            return Mathf.Clamp(meters, LeastDetailMeters, MostDetailMeters);
        }

        void BuildTreeObjects()
        {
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
            _highlighted.Clear();
            _savedMatrices.Clear();
            _highlightDrawCount = 0;
            _drawOf = null;
            _slotOf = null;
            if (_drawing) RenderPipelineManager.beginCameraRendering -= DrawForCamera;
            _drawing = false;
            _draws.Clear();
            _rocks.Clear();
            _skirt.Clear();
            foreach (var go in _treeObjects) DestroyOwned(go);
            foreach (var mesh in _variantMeshes) DestroyOwned(mesh);
            foreach (var mesh in _distantMeshes) DestroyOwned(mesh);
            DestroyOwned(_container);
            _treeObjects.Clear();
            _variantMeshes.Clear();
            _distantMeshes.Clear();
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
