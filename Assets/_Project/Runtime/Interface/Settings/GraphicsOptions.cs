using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// How the player wants the picture made (12B.8): sharpness, shadows, weather, and how often. High is the game as it is shipped; what is lower
    /// is set on a copy of its render settings, never on the asset. Kept for this computer, not for a company.
    /// </summary>
    public sealed class GraphicsOptions
    {
        public static string[] Qualities => new[] { T("Low"), T("Medium"), T("High") };

        public static string[] ShadowQualities => new[] { T("Off"), T("Low"), T("Medium"), T("High") };

        /// <summary>Pictures a second; 0 for as many as there can be.</summary>
        public static readonly int[] Limits = { 30, 60, 120, 0 };

        const string QualityKey = "graphics.quality", ShadowsKey = "graphics.shadows", WeatherKey = "graphics.weather", LimitKey = "graphics.limit", SyncKey = "graphics.sync";
        const int High = 2, HighShadows = 3;

        /// <summary>The asset the game is shipped with and the player's copy of it; both outlive a scene.</summary>
        static UniversalRenderPipelineAsset s_shipped, s_own;

        static int s_shippedSync = -1;

        public int Quality { get => Get(QualityKey, High, High); set => Set(QualityKey, value); }
        public int Shadows { get => Get(ShadowsKey, HighShadows, HighShadows); set => Set(ShadowsKey, value); }

        /// <summary>Falling snow and rain are drawn. The weather itself is the simulation's and stays what it is.</summary>
        public bool Weather { get => Get(WeatherKey, 1, 1) != 0; set => Set(WeatherKey, value ? 1 : 0); }

        /// <summary>Which of <see cref="Limits"/>; it counts only without <see cref="Sync"/>.</summary>
        public int Limit { get => Get(LimitKey, 1, Limits.Length - 1); set => Set(LimitKey, value); }

        /// <summary>One picture for every one the screen shows.</summary>
        public bool Sync { get => Get(SyncKey, 1, 1) != 0; set => Set(SyncKey, value ? 1 : 0); }

        static int Get(string key, int usual, int most) => Mathf.Clamp(PlayerPrefs.GetInt(key, usual), 0, most);

        void Set(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            Apply();
        }

        /// <summary>Makes it so. In the editor nothing changes until a player's choice differs from the usual, because these are the project's own settings there.</summary>
        public void Apply()
        {
            if (Quality != High || Shadows != HighShadows || s_own != null) Render();
            if (Application.isEditor && !PlayerPrefs.HasKey(SyncKey) && !PlayerPrefs.HasKey(LimitKey)) return;
            if (s_shippedSync < 0) s_shippedSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = Sync ? 1 : 0;
            Application.targetFrameRate = Sync || Limits[Limit] == 0 ? -1 : Limits[Limit];
        }

        void Render()
        {
            if (s_own == null)
            {
                s_shipped = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
                if (s_shipped == null) return;
                s_own = Object.Instantiate(s_shipped);
                s_own.name = s_shipped.name + " (the player's)";
                s_own.hideFlags = HideFlags.HideAndDontSave;
                QualitySettings.renderPipeline = s_own;
            }

            int quality = Quality, shadows = Shadows;
            s_own.renderScale = quality == 0 ? 0.75f * s_shipped.renderScale : s_shipped.renderScale;
            s_own.msaaSampleCount = quality == 0 ? 1 : quality == 1 ? Mathf.Min(2, s_shipped.msaaSampleCount) : s_shipped.msaaSampleCount;
            s_own.shadowDistance = shadows == 0 ? 0f : s_shipped.shadowDistance;
            s_own.mainLightShadowmapResolution = shadows == HighShadows ? s_shipped.mainLightShadowmapResolution : shadows == 2 ? 2048 : 1024;
            s_own.shadowCascadeCount = shadows >= 2 ? s_shipped.shadowCascadeCount : 2;
        }

        /// <summary>Gives the project back its own settings; only the editor needs it, where they would stay changed after playing.</summary>
        public static void Restore()
        {
            if (s_own != null)
            {
                if (QualitySettings.renderPipeline == s_own) QualitySettings.renderPipeline = s_shipped;
                Object.DestroyImmediate(s_own);
                s_own = s_shipped = null;
            }

            if (s_shippedSync < 0) return;
            QualitySettings.vSyncCount = s_shippedSync;
            Application.targetFrameRate = -1;
            s_shippedSync = -1;
        }

        // ---- The screen ----

        /// <summary>Sizes the screen can show, the smallest first, each once.</summary>
        public static List<Vector2Int> Sizes()
        {
            var sizes = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var size = new Vector2Int(r.width, r.height);
                if (size.x >= 1024 && size.y >= 640 && !sizes.Contains(size)) sizes.Add(size);
            }

            sizes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            return sizes;
        }

        /// <summary>The next size up or down from the one there is; null at the end.</summary>
        public static Vector2Int? Next(IReadOnlyList<Vector2Int> sizes, Vector2Int now, int step)
        {
            if (step > 0)
            {
                foreach (var size in sizes)
                    if (size.x > now.x || size.x == now.x && size.y > now.y) return size;
                return null;
            }

            for (int i = sizes.Count - 1; i >= 0; i--)
                if (sizes[i].x < now.x || sizes[i].x == now.x && sizes[i].y < now.y) return sizes[i];
            return null;
        }
    }
}
