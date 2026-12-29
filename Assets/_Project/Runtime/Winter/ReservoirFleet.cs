using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// A reservoir to show. The shared contract does not know reservoirs yet (docs/M10_ART.md asks for them); until it does, whoever
    /// owns them hands these to <see cref="WinterStage.Reservoirs"/>.
    /// </summary>
    public readonly struct ReservoirSite
    {
        public ReservoirSite(int id, ReservoirSize size, MapPoint position, double facingDegrees, double level)
        {
            Id = id;
            Size = size;
            Position = position;
            FacingDegrees = facingDegrees;
            Level = level;
        }

        public int Id { get; }
        public ReservoirSize Size { get; }
        public MapPoint Position { get; }

        /// <summary>Which side the pump house stands on: 0 = north, clockwise. Uphill or level looks best.</summary>
        public double FacingDegrees { get; }

        /// <summary>How full it is, 0–1.</summary>
        public double Level { get; }
    }

    /// <summary>The reservoirs on the map (M10 art, 10.5): their banks are built once for the ground they stand on, the water follows the level.</summary>
    public sealed class ReservoirFleet
    {
        static readonly int FrozenId = Shader.PropertyToID("_Frozen");

        sealed class Standing
        {
            public ReservoirSite Site;
            public GameObject Root;
            public Transform Water;
            public MeshRenderer Surface;
            public ReservoirMeshes.Built Built;
            public float Level = -1f;
        }

        readonly Dictionary<int, Standing> _standing = new Dictionary<int, Standing>();
        readonly List<int> _gone = new List<int>();
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
        float _frozen = -1f;

        public int Count => _standing.Count;

        /// <param name="frozen">How far ice has grown from the shore, 0–1.</param>
        public void Show(IReadOnlyList<ReservoirSite> sites, TerrainView terrain, Material ground, Material water, ResortLamps lamps, float lit, float frozen, float seconds)
        {
            _gone.Clear();
            _gone.AddRange(_standing.Keys);
            bool ice = Mathf.Abs(frozen - _frozen) > 0.01f;
            if (ice) _frozen = frozen;
            for (int i = 0; sites != null && i < sites.Count; i++)
            {
                var site = sites[i];
                _gone.Remove(site.Id);
                _standing.TryGetValue(site.Id, out var at);
                if (at == null || at.Site.Size != site.Size || !at.Site.Position.Equals(site.Position) || at.Site.FacingDegrees != site.FacingDegrees)
                {
                    if (at != null) Remove(site.Id);
                    _standing[site.Id] = at = Build(site, terrain, ground, water);
                }

                float level = Mathf.Clamp01((float)site.Level);
                if (at.Level != level)
                {
                    at.Level = at.Level < 0f || float.IsInfinity(seconds) ? level : Mathf.MoveTowards(at.Level, level, 0.25f * seconds);
                    at.Water.localPosition = new Vector3(0f, at.Built.WaterY(at.Level), 0f);
                    float wide = at.Built.WaterScale(at.Level);
                    at.Water.localScale = new Vector3(wide, 1f, wide);
                }

                if (ice || !at.Surface.HasPropertyBlock())
                {
                    _properties.SetFloat(FrozenId, _frozen);
                    at.Surface.SetPropertyBlock(_properties);
                }

                lamps?.Add(at.Root.transform.TransformPoint(at.Built.Lamp + new Vector3(0f, 0.4f, 1.0f)), ResortLamps.Warm, 13f, 0.9f * lit);
            }

            foreach (int id in _gone) Remove(id);
        }

        static Standing Build(ReservoirSite site, TerrainView terrain, Material ground, Material water)
        {
            var turn = Quaternion.Euler(0f, (float)site.FacingDegrees, 0f);
            double middle = terrain.Query.HeightAt(site.Position);
            float Height(float x, float z)
            {
                var p = turn * new Vector3(x, 0f, z);
                return (float)(terrain.Query.HeightAt(new MapPoint(site.Position.East + p.x, site.Position.North + p.z)) - middle);
            }

            var root = new GameObject("Reservoir (" + site.Size + ")") { hideFlags = HideFlags.DontSave, layer = terrain.gameObject.layer };
            root.transform.SetParent(terrain.transform, false);
            root.transform.localPosition = terrain.HeightField.Frame.MapToWorld(site.Position, middle).ToVector3();
            root.transform.localRotation = turn;
            var built = ReservoirMeshes.Build(site.Size, Height, site.Id);
            var (surface, _) = AddParts(root.transform, built, ground, water);
            return new Standing { Site = site, Root = root, Built = built, Water = surface.transform, Surface = surface };
        }

        /// <summary>Water and bank under <paramref name="root"/>.</summary>
        public static (MeshRenderer Water, MeshRenderer Ground) AddParts(Transform root, ReservoirMeshes.Built built, Material ground, Material water)
        {
            MeshRenderer Part(string name, Mesh mesh, Material material)
            {
                var go = new GameObject(name) { hideFlags = HideFlags.DontSave, layer = root.gameObject.layer };
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                return renderer;
            }

            var bank = Part("Bank", built.Ground, ground);
            var surface = Part("Water", built.Water, water);
            surface.shadowCastingMode = ShadowCastingMode.Off;
            return (surface, bank);
        }

        void Remove(int id)
        {
            var at = _standing[id];
            SnowCoverView.Discard(at.Root);
            SnowCoverView.Discard(at.Built.Ground);
            SnowCoverView.Discard(at.Built.Water);
            _standing.Remove(id);
        }

        public void Clear()
        {
            _gone.Clear();
            _gone.AddRange(_standing.Keys);
            foreach (int id in _gone) Remove(id);
        }
    }
}
