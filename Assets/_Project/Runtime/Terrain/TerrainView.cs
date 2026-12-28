using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Spatial;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Terrain
{
    /// <summary>Which mountain a <see cref="TerrainView"/> shows.</summary>
    public enum TerrainPreset
    {
        /// <summary>The procedural mountain for the view's seed.</summary>
        Seeded = 0,

        /// <summary>The hand-modeled demo mountain (<see cref="DemoMountain"/>).</summary>
        DemoResort = 1,
    }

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

        [Tooltip("Seeded: the procedural mountain for the seed above. Demo resort: the hand-modeled demo mountain " +
                 "(a small New England ski hill, see DemoMountain); the seed is then ignored.")]
        [SerializeField] TerrainPreset preset = TerrainPreset.Seeded;

        [Header("Slope overlay")]
        [Tooltip("Vertex-color material shown while the slope overlay is on.")]
        [SerializeField] Material overlayMaterial;

        [Tooltip("Horizontal window (meters) over which the overlay and inspection measure slope.")]
        [SerializeField, Min(1f)] float slopeWindowMeters = 8f;

        [Header("Rock")]
        [Tooltip("Slope (degrees, same window as the overlay) at which snow gives way to exposed rock.")]
        [SerializeField, Range(0f, 90f)] float rockThresholdDegrees = (float)RockSettings.DefaultThresholdDegrees;

        [Tooltip("Width (degrees) of the soft band around the rock threshold.")]
        [SerializeField, Range(0f, 30f)] float rockBlendDegrees = (float)RockSettings.DefaultBlendDegrees;

        readonly List<GameObject> _chunkObjects = new List<GameObject>();
        readonly List<Mesh> _meshes = new List<Mesh>();

        static readonly int HeightsId = Shader.PropertyToID("_TerrainHeights");
        static readonly int ChunkGridId = Shader.PropertyToID("_ChunkGrid");
        static readonly int ReliefId = Shader.PropertyToID("_TerrainRelief");
        static readonly int ReliefInfoId = Shader.PropertyToID("_TerrainReliefInfo");
        static readonly int GroomedId = Shader.PropertyToID("_GroomedSnow");
        static readonly int GroomedInfoId = Shader.PropertyToID("_GroomedInfo");

        readonly TerrainRelief _relief = new TerrainRelief();
        bool _watchingCameras;

        /// <summary>
        /// The groomed parts of the snow: trails and packed areas the construction tools add. The snow material
        /// paints them into the terrain itself (<see cref="PaintsGroomedSnow"/>). Null before the first build; a new
        /// build starts empty.
        /// </summary>
        public GroomedSurface Groomed { get; private set; }

        /// <summary>Whether the terrain material can show <see cref="Groomed"/>; otherwise trails draw their own surface.</summary>
        public bool PaintsGroomedSnow => material != null && material.HasProperty(GroomedInfoId);

        /// <summary>The baked cosmetic relief; its texture is null without a GPU or with another material.</summary>
        public TerrainRelief Relief => _relief;

        /// <summary>
        /// Per-sample terrain data for the shaders, one texel per sample (row 0 = south): R = elevation
        /// (facet planes, Step 2.1), G = rock weight (Step 2.2).
        /// </summary>
        public Texture2D HeightTexture { get; private set; }

        /// <summary>Rock weight of every sample under the current threshold; null before the first build.</summary>
        public RockCover Rock { get; private set; }

        public RockSettings RockSettings => new RockSettings(rockThresholdDegrees, rockBlendDegrees);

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
        /// <summary>Seed of the shown mountain: the inspector seed, or <see cref="DemoMountain.Seed"/> for the demo map.</summary>
        public int Seed => preset == TerrainPreset.DemoResort ? DemoMountain.Seed : seed;

        /// <summary>Which mountain <see cref="Generate"/> builds. Change it before the first build (or call Generate again).</summary>
        public TerrainPreset Preset
        {
            get => preset;
            set => preset = value;
        }
        public HeightField HeightField { get; private set; }

        /// <summary>Height, slope and aspect queries on the displayed terrain; null before the first build.</summary>
        public TerrainQuery Query { get; private set; }

        /// <summary>The shared terrain picker for the displayed terrain (D30); null before the first build.</summary>
        public TerrainPicker Picker { get; private set; }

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

        // Lets the threshold be tuned in the inspector while the terrain is shown.
        void OnValidate()
        {
            if (HeightTexture != null && Rock != null &&
                (Rock.Settings.ThresholdDegrees != rockThresholdDegrees || Rock.Settings.BlendDegrees != rockBlendDegrees))
            {
                SetRockThreshold(rockThresholdDegrees, rockBlendDegrees);
            }
        }

        /// <summary>Generates the mountain for <see cref="Preset"/> (the seeded one for <see cref="Seed"/> on the default map, or the demo map) and displays it.</summary>
        public GeneratedMountain Generate()
        {
            var mountain = preset == TerrainPreset.DemoResort
                ? DemoMountain.Generate()
                : MountainGenerator.Generate(MapFrame.Default, new MountainSettings { Seed = seed });
            BuildChunks(mountain.Field);
            Mountain = mountain;
            if (mountain.BaseSite != null)
            {
                // The base area is packed snow: people walk, queue and unload there all day.
                var pad = mountain.BaseSite.Pad;
                Groomed.SetArea("base area", pad.Center, 1.0, 0.0, pad.WidthEast, pad.DepthNorth, 20.0);
                var lower = mountain.BaseSite.LowerGround;
                Groomed.SetArea("lower base area", lower.Center, 1.0, 0.0, lower.WidthEast, lower.DepthNorth, 20.0);
            }
            Built?.Invoke(this);
            return mountain;
        }

        /// <summary>Raised after every build, once <see cref="Query"/>, <see cref="SlopeMap"/> and <see cref="Mountain"/> are set.</summary>
        public event System.Action<TerrainView> Built;

        /// <summary>Replaces any existing chunks with meshes for <paramref name="field"/>.</summary>
        public void Build(HeightField field)
        {
            BuildChunks(field);
            Built?.Invoke(this);
        }

        void BuildChunks(HeightField field)
        {
            Clear();
            Mountain = null;
            HeightField = field;
            Query = new TerrainQuery(field);
            Picker = new TerrainPicker(Query, slopeWindowMeters);
            SlopeMap = SlopeOverlayMap.Compute(Query, slopeWindowMeters);
            Layout = new TerrainChunkLayout(field.Frame, chunkIntervals);
            Rock = RockCover.Compute(SlopeMap, RockSettings);
            HeightTexture = CreateHeightTexture(field, Rock);
            Groomed = new GroomedSurface(field.Frame.SizeMeters);
            _relief.Bake(material, HeightTexture, (float)field.Frame.SampleSpacingMeters, field.Frame.SamplesPerSide - 1);
            var properties = new MaterialPropertyBlock();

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
                var meshRenderer = go.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = CurrentMaterial;
                properties.SetTexture(HeightsId, HeightTexture);
                properties.SetVector(ChunkGridId, new Vector4(chunk.FirstColumn, chunk.FirstRow,
                    (float)field.Frame.SampleSpacingMeters, field.Frame.SamplesPerSide - 1));
                if (_relief.Texture != null)
                {
                    properties.SetTexture(ReliefId, _relief.Texture);
                    properties.SetVector(ReliefInfoId, new Vector4(1f, (float)field.Frame.SizeMeters, 0f, 0f));
                }

                meshRenderer.SetPropertyBlock(properties);
                _chunkObjects.Add(go);
            }

            if (!_watchingCameras && PaintsGroomedSnow)
            {
                RenderPipelineManager.beginContextRendering += OnBeginRendering;
                _watchingCameras = true;
            }
        }

        // Before any camera draws: paint what the tools changed since the last frame.
        void OnBeginRendering(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (this != null) RefreshSurface();
        }

        /// <summary>Shows pending changes of <see cref="Groomed"/> now (otherwise done before the next camera renders).</summary>
        public void RefreshSurface()
        {
            _relief.Restore();
            if (Groomed == null || !PaintsGroomedSnow || !Groomed.Refresh()) return;
            var map = Groomed.Map;
            var info = new Vector4(1f, (float)map.MetersPerTexel, map.Size - 1, 0f);
            var properties = new MaterialPropertyBlock();
            foreach (var go in _chunkObjects)
            {
                var meshRenderer = go.GetComponent<MeshRenderer>();
                meshRenderer.GetPropertyBlock(properties);
                properties.SetTexture(GroomedId, Groomed.Texture);
                properties.SetVector(GroomedInfoId, info);
                meshRenderer.SetPropertyBlock(properties);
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

        /// <summary>
        /// Changes where rock shows and updates the displayed terrain at once (no mesh rebuild). The
        /// coverage is <see cref="RockCover.Coverage"/>: the share of samples at least this steep.
        /// </summary>
        public void SetRockThreshold(double thresholdDegrees, double? blendDegrees = null)
        {
            var settings = new RockSettings(thresholdDegrees, blendDegrees ?? rockBlendDegrees);
            rockThresholdDegrees = (float)settings.ThresholdDegrees;
            rockBlendDegrees = (float)settings.BlendDegrees;
            if (HeightField == null || HeightTexture == null) return;

            Rock = RockCover.Compute(SlopeMap, settings);
            FillTerrainTexture(HeightTexture, HeightField, Rock);
        }

        static Texture2D CreateHeightTexture(HeightField field, RockCover rock)
        {
            int n = field.Frame.SamplesPerSide;
            var texture = new Texture2D(n, n, TextureFormat.RGFloat, mipChain: false, linear: true)
            {
                name = "Terrain Heights and Rock",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            FillTerrainTexture(texture, field, rock);
            return texture;
        }

        static void FillTerrainTexture(Texture2D texture, HeightField field, RockCover rock)
        {
            var texels = new float[2 * field.SampleCount];
            for (int i = 0; i < field.SampleCount; i++)
            {
                texels[2 * i] = field.GetAtIndex(i);
                texels[2 * i + 1] = rock.WeightAtIndex(i);
            }

            texture.SetPixelData(texels, 0);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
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
            if (_watchingCameras) RenderPipelineManager.beginContextRendering -= OnBeginRendering;
            _watchingCameras = false;
            Groomed?.Destroy();
            Groomed = null;
            _relief.Destroy();
            DestroyOwned(HeightTexture);
            HeightTexture = null;
            Rock = null;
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
