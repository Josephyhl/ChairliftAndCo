using ChairliftCo.Core.Snow;
using UnityEngine;

namespace ChairliftCo.Runtime.Winter
{
    public enum WinterEquipment
    {
        SnowGun1,
        SnowGun2,
        SnowGun3,
        GroomerUsed,
        GroomerStandard,
        GroomerAdvanced,
        ReservoirSmall,
        ReservoirMedium,
        ReservoirLarge,
    }

    /// <summary>
    /// One piece of snow equipment standing by itself (M10 art): what the prefabs in Prefabs/Winter hold, for shop windows, placement
    /// previews and pictures. On the mountain <see cref="WinterStage"/> draws the equipment of the contract without them. Its meshes are
    /// made when it wakes, so prefabs stay small and always match the code. +Z is forward: where a gun throws, a groomer drives, and
    /// the pump house stands.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Winter/Equipment Model")]
    public sealed class EquipmentModel : MonoBehaviour
    {
        [SerializeField] WinterEquipment kind;

        [Tooltip("ChairliftCo/Faceted Vertex Color.")]
        [SerializeField] Material material;

        [Tooltip("Reservoirs only: ChairliftCo/Winter/Reservoir Water.")]
        [SerializeField] Material water;

        [Tooltip("Reservoirs only: how full it is shown.")]
        [SerializeField, Range(0f, 1f)] float level = 0.8f;

        [Tooltip("Snow guns only: under a tarpaulin.")]
        [SerializeField] bool outOfUse;

        ReservoirMeshes.Built _reservoir;

        public WinterEquipment Kind => kind;

        /// <summary>Radius of ground it takes, meters.</summary>
        public float FootprintRadius => kind >= WinterEquipment.ReservoirSmall ? ReservoirMeshes.Of((ReservoirSize)(kind - WinterEquipment.ReservoirSmall)).SiteRadius
            : kind >= WinterEquipment.GroomerUsed ? 0.5f * EquipmentMeshes.Cat((GroomerKind)(kind - WinterEquipment.GroomerUsed)).Length + 1.8f : 1.6f;

        /// <summary>Sets a new object up; prefabs come with these filled in.</summary>
        public void Set(WinterEquipment equipment, Material surface, Material waterSurface, bool tarpaulin = false)
        {
            kind = equipment;
            material = surface;
            water = waterSurface;
            outOfUse = tarpaulin;
            if (isActiveAndEnabled) Rebuild();
        }

        void OnEnable() => Rebuild();
        void OnDisable() => Clear();

        void Rebuild()
        {
            Clear();
            if (kind >= WinterEquipment.ReservoirSmall)
            {
                _reservoir = ReservoirMeshes.Build((ReservoirSize)(kind - WinterEquipment.ReservoirSmall), (x, z) => 0f);
                var (surface, _) = ReservoirFleet.AddParts(transform, _reservoir, material, water);
                float wide = _reservoir.WaterScale(level);
                surface.transform.localPosition = new Vector3(0f, _reservoir.WaterY(level), 0f);
                surface.transform.localScale = new Vector3(wide, 1f, wide);
                return;
            }

            if (kind >= WinterEquipment.GroomerUsed)
            {
                GroomerFleet.AddParts(transform, (GroomerKind)(kind - WinterEquipment.GroomerUsed), material);
                return;
            }

            int tier = 1 + (int)kind;
            var shape = EquipmentMeshes.Gun(tier);
            Part(EquipmentMeshes.GunBody(tier), Vector3.zero, Quaternion.identity);
            if (outOfUse) Part(EquipmentMeshes.GunCover(tier), Vector3.zero, Quaternion.identity);
            else Part(EquipmentMeshes.GunFan(tier), shape.Head, shape.Aim);
        }

        void Part(Mesh mesh, Vector3 at, Quaternion turn)
        {
            var go = new GameObject(mesh.name) { hideFlags = HideFlags.DontSave, layer = gameObject.layer };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = EquipmentMeshes.GunScale * at;
            go.transform.localRotation = turn;
            go.transform.localScale = Vector3.one * EquipmentMeshes.GunScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        void Clear()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
                if ((transform.GetChild(i).gameObject.hideFlags & HideFlags.DontSave) != 0) SnowCoverView.Discard(transform.GetChild(i).gameObject);
            if (_reservoir == null) return;
            SnowCoverView.Discard(_reservoir.Ground);
            SnowCoverView.Discard(_reservoir.Water);
            _reservoir = null;
        }
    }
}
