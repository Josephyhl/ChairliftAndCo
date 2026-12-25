using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Spatial;
using UnityEngine;

namespace ChairliftCo.Runtime.Terrain
{
    /// <summary>
    /// Displays a <see cref="HeightField"/> as chunked meshes under this object. Chunks are built at
    /// runtime and never saved into the scene.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Terrain View")]
    public sealed class TerrainView : MonoBehaviour
    {
        [SerializeField] Material material;

        [Tooltip("Sample intervals per chunk side. 50 gives 10 x 10 chunks on the default 2 km map.")]
        [SerializeField, Range(1, TerrainChunkLayout.MaxChunkIntervals)]
        int chunkIntervals = TerrainChunkLayout.DefaultChunkIntervals;

        [Tooltip("Development fixture: elevation of the flat terrain shown until Step 1.3 generates the mountain.")]
        [SerializeField] float flatFixtureElevation = (float)MapFrame.DefaultMinElevationMeters;

        readonly List<GameObject> _chunkObjects = new List<GameObject>();
        readonly List<Mesh> _meshes = new List<Mesh>();

        public Material Material => material;
        public HeightField HeightField { get; private set; }
        public TerrainChunkLayout Layout { get; private set; }
        public IReadOnlyList<GameObject> ChunkObjects => _chunkObjects;

        void Start()
        {
            if (HeightField == null)
            {
                Build(HeightField.Flat(MapFrame.Default, flatFixtureElevation));
            }
        }

        void OnDestroy() => Clear();

        /// <summary>Replaces any existing chunks with meshes for <paramref name="field"/>.</summary>
        public void Build(HeightField field)
        {
            Clear();
            HeightField = field;
            Layout = new TerrainChunkLayout(field.Frame, chunkIntervals);

            foreach (var chunk in Layout.Chunks)
            {
                var data = ChunkMeshBuilder.Build(field, chunk);
                var mesh = TerrainMeshFactory.CreateMesh(data);
                _meshes.Add(mesh);

                var go = new GameObject($"Chunk {chunk.ChunkX},{chunk.ChunkZ}")
                {
                    hideFlags = HideFlags.DontSave,
                };
                go.transform.SetParent(transform, false);
                go.transform.localPosition = data.Origin.ToVector3();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
                _chunkObjects.Add(go);
            }
        }

        public void Clear()
        {
            foreach (var go in _chunkObjects)
            {
                DestroyObject(go);
            }

            foreach (var mesh in _meshes)
            {
                DestroyObject(mesh);
            }

            _chunkObjects.Clear();
            _meshes.Clear();
        }

        static void DestroyObject(Object target)
        {
            if (target == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(target);
            }
            else
            {
                DestroyImmediate(target);
            }
        }
    }
}
