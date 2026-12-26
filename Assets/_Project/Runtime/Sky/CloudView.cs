using System.Collections.Generic;
using ChairliftCo.Core.Sky;
using UnityEngine;

namespace ChairliftCo.Runtime.Sky
{
    /// <summary>
    /// Fair-weather clouds drifting slowly round the map (cosmetic). Clouds are runtime objects under this
    /// transform, never saved into the scene, and cast no shadows. Positions are relative to the world
    /// origin, which is the map center. Weather-dependent clouds (overcast, rain, snow) come with the
    /// weather system.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Cloud View")]
    public sealed class CloudView : MonoBehaviour
    {
        [Tooltip("Material for every cloud (ChairliftCo/Faceted Vertex Color with a light shade color).")]
        [SerializeField] Material material;

        [SerializeField] int seed = 20261225;

        readonly List<GameObject> _cloudObjects = new List<GameObject>();
        readonly List<Mesh> _variantMeshes = new List<Mesh>();

        public Material Material => material;
        public int Seed => seed;
        public CloudSettings Settings { get; } = new CloudSettings();

        /// <summary>Clouds of the last build; null before <see cref="Build"/>.</summary>
        public IReadOnlyList<PlacedCloud> Clouds { get; private set; }

        public IReadOnlyList<GameObject> CloudObjects => _cloudObjects;
        public IReadOnlyList<Mesh> VariantMeshes => _variantMeshes;

        void OnEnable() => Build();
        void OnDisable() => Clear();

        void Update()
        {
            if (Clouds != null) Place(Time.timeSinceLevelLoad);
        }

        /// <summary>Creates the clouds at their time-zero positions, replacing any shown.</summary>
        public void Build()
        {
            Clear();
            Clouds = CloudLayout.Generate(seed, Settings);
            if (material == null) return;

            foreach (var variation in CloudGenerator.StandardVariations())
            {
                var mesh = CreateMesh(variation);
                mesh.hideFlags = HideFlags.DontSave;
                _variantMeshes.Add(mesh);
            }

            foreach (var cloud in Clouds)
            {
                var go = new GameObject("Cloud") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                go.transform.localScale = Vector3.one * (float)cloud.Scale;
                go.transform.localRotation = Quaternion.Euler(0f, (float)cloud.YawDegrees, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = _variantMeshes[cloud.Variant];
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                _cloudObjects.Add(go);
            }

            Place(0.0);
        }

        /// <summary>Moves every cloud to where it has drifted after <paramref name="seconds"/>.</summary>
        public void Place(double seconds)
        {
            for (int i = 0; i < _cloudObjects.Count; i++)
            {
                var cloud = Clouds[i];
                var (east, north) = cloud.OffsetAt(seconds, Settings.DriftMetersPerSecond);
                _cloudObjects[i].transform.localPosition = new Vector3((float)east, (float)cloud.AltitudeMeters, (float)north);
            }
        }

        public void Clear()
        {
            foreach (var go in _cloudObjects) DestroyOwned(go);
            foreach (var mesh in _variantMeshes) DestroyOwned(mesh);
            _cloudObjects.Clear();
            _variantMeshes.Clear();
            Clouds = null;
        }

        public static Mesh CreateMesh(CloudMesh data)
        {
            int count = data.VertexCount;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            var colors = new Color[count];
            for (int v = 0; v < count; v++)
            {
                int k = 3 * v;
                vertices[v] = new Vector3(data.Positions[k], data.Positions[k + 1], data.Positions[k + 2]);
                normals[v] = new Vector3(data.Normals[k], data.Normals[k + 1], data.Normals[k + 2]);
                colors[v] = new Color(data.Colors[k], data.Colors[k + 1], data.Colors[k + 2], 1f);
            }

            var mesh = new Mesh { name = $"Cloud {data.Variant}" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetTriangles(data.Triangles, 0, calculateBounds: true);
            return mesh;
        }

        static void DestroyOwned(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
