using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Terrain
{
    /// <summary>
    /// The mountain's baked cosmetic relief (art pass 2): gullies down the fall line, wind drifts and hollows between
    /// the terrain samples, drawn once per terrain build by the snow shader's bake pass into a mip-mapped texture the snow
    /// shader lights. It changes only the look; heights, slopes and picking never read it.
    /// </summary>
    public sealed class TerrainRelief
    {
        public const string BakePassName = "ReliefBake";

        /// <summary>Texels per side: about 1 m per texel on the 2 km map.</summary>
        public const int DefaultSize = 2048;

        static readonly int HeightsId = Shader.PropertyToID("_TerrainHeights");
        static readonly int BakeGridId = Shader.PropertyToID("_BakeGrid");

        Material _material;
        Texture _heights;
        Vector4 _grid;
        int _pass;

        /// <summary>RG = relief slope, B = hollow to crest, A = relief height; null when it could not be baked (no GPU, or a material without the pass).</summary>
        public RenderTexture Texture { get; private set; }

        /// <summary>Bakes the relief for a height texture (R = elevation, one texel per sample).</summary>
        public bool Bake(Material terrainMaterial, Texture heights, float spacingMeters, int lastSample)
        {
            Destroy();
            if (terrainMaterial == null || heights == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return false;
            _pass = terrainMaterial.FindPass(BakePassName);
            if (_pass < 0) return false;
            _material = new Material(terrainMaterial) { hideFlags = HideFlags.HideAndDontSave };
            _heights = heights;
            _grid = new Vector4(spacingMeters, lastSample, spacingMeters * lastSample, 0f);
            Texture = new RenderTexture(DefaultSize, DefaultSize, GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.None)
            {
                name = "Terrain Relief",
                useMipMap = true,
                autoGenerateMips = false,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            Draw();
            return true;
        }

        /// <summary>Bakes again if the GPU dropped the texture's contents (a lost device).</summary>
        public void Restore()
        {
            if (Texture != null && !Texture.IsCreated() && _heights != null) Draw();
        }

        void Draw()
        {
            Texture.Create();
            _material.SetTexture(HeightsId, _heights);
            _material.SetVector(BakeGridId, _grid);
            var previous = RenderTexture.active;
            Graphics.SetRenderTarget(Texture, 0);
            _material.SetPass(_pass);
            Graphics.DrawProceduralNow(MeshTopology.Triangles, 3);
            RenderTexture.active = previous;
            Texture.GenerateMips();
        }

        public void Destroy()
        {
            if (Texture != null)
            {
                Texture.Release();
                DestroyOwned(Texture);
            }

            DestroyOwned(_material);
            Texture = null;
            _material = null;
            _heights = null;
        }

        static void DestroyOwned(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Object.Destroy(target);
            else Object.DestroyImmediate(target);
        }
    }
}
