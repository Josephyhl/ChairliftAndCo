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

        [Tooltip("Terrain seed. The same seed and generator version always produce the same mountain.")]
        [SerializeField] int seed = MountainSettings.DefaultSeed;

        [Header("Slope overlay")]
        [Tooltip("Vertex-color material shown while the slope overlay is on.")]
        [SerializeField] Material overlayMaterial;

        [Tooltip("Horizontal window (meters) over which the overlay and inspection measure slope.")]
        [SerializeField, Min(1f)] float slopeWindowMeters = 8f;

        readonly List<GameObject> _chunkObjects = new List<GameObject>();
        readonly List<Mesh> _meshes = new List<Mesh>();

        public Material Material => material;
        public Material OverlayMaterial => overlayMaterial;
        public double SlopeWindowMeters => slopeWindowMeters;

        /// <summary>Slope of every sample as drawn by the overlay; null before the first build.</summary>
        public SlopeOverlayMap SlopeMap { get; private set; }

        public bool SlopeOverlayVisible { get; private set; }

        /// <summary>Overlay color of each slope band (index = <see cref="SlopeBand"/>).</summary>
        public static readonly Color32[] BandColors =
        {
            new Color32(76, 175, 80, 255),   // gentle: green
            new Color32(33, 120, 230, 255),  // moderate: blue
            new Color32(45, 45, 52, 255),    // steep: black
            new Color32(230, 81, 40, 255),   // extreme: orange-red, set apart from black
        };
        public int Seed => seed;
        public HeightField HeightField { get; private set; }

        /// <summary>Height, slope and aspect queries on the displayed terrain; null before the first build.</summary>
        public TerrainQuery Query { get; private set; }

        /// <summary>The generated mountain shown on Start, or null if <see cref="Build"/> was given a field directly.</summary>
        public GeneratedMountain Mountain { get; private set; }
        public TerrainChunkLayout Layout { get; private set; }
        public IReadOnlyList<GameObject> ChunkObjects => _chunkObjects;

        void Start()
        {
            if (HeightField == null)
            {
                Generate();
            }
        }

        void OnDestroy() => Clear();

        /// <summary>Generates the mountain for <see cref="Seed"/> on the default map and displays it.</summary>
        public GeneratedMountain Generate()
        {
            var mountain = MountainGenerator.Generate(MapFrame.Default, new MountainSettings { Seed = seed });
            Build(mountain.Field);
            Mountain = mountain;
            return mountain;
        }

        /// <summary>Replaces any existing chunks with meshes for <paramref name="field"/>.</summary>
        public void Build(HeightField field)
        {
            Clear();
            Mountain = null;
            HeightField = field;
            Query = new TerrainQuery(field);
            SlopeMap = SlopeOverlayMap.Compute(Query, slopeWindowMeters);
            Layout = new TerrainChunkLayout(field.Frame, chunkIntervals);

            foreach (var chunk in Layout.Chunks)
            {
                var data = ChunkMeshBuilder.Build(field, chunk);
                var mesh = TerrainMeshFactory.CreateMesh(data, VertexColors(chunk));
                _meshes.Add(mesh);

                var go = new GameObject($"Chunk {chunk.ChunkX},{chunk.ChunkZ}")
                {
                    hideFlags = HideFlags.DontSave,
                };
                go.transform.SetParent(transform, false);
                go.transform.localPosition = data.Origin.ToVector3();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = CurrentMaterial;
                _chunkObjects.Add(go);
            }
        }

        /// <summary>Shows or hides the slope overlay. Without an overlay material it stays hidden.</summary>
        public void SetSlopeOverlayVisible(bool visible)
        {
            SlopeOverlayVisible = visible && overlayMaterial != null;
            var current = CurrentMaterial;
            foreach (var go in _chunkObjects)
            {
                go.GetComponent<MeshRenderer>().sharedMaterial = current;
            }
        }

        Material CurrentMaterial => SlopeOverlayVisible ? overlayMaterial : material;

        /// <summary>Band color of each vertex, in the chunk's vertex order (row by row from its south-west sample).</summary>
        Color32[] VertexColors(TerrainChunk chunk)
        {
            var colors = new Color32[chunk.VertexCount];
            int v = 0;
            for (int row = chunk.FirstRow; row <= chunk.LastRow; row++)
            for (int column = chunk.FirstColumn; column <= chunk.LastColumn; column++)
            {
                colors[v++] = BandColors[(int)SlopeMap.BandAt(new GridCoord(column, row))];
            }

            return colors;
        }

        public void Clear()
        {
            foreach (var go in _chunkObjects)
            {
                DestroyOwned(go);
            }

            foreach (var mesh in _meshes)
            {
                DestroyOwned(mesh);
            }

            _chunkObjects.Clear();
            _meshes.Clear();
        }

        static void DestroyOwned(Object target)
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
