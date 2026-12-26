using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Editor.Setup
{
    /// <summary>
    /// The clear-day look of the bootstrap scene (Step 2.6, art direction D24): warm sun, gradient sky,
    /// pale trilight ambient and only a faint distance haze that hides the edge of the map. Applied by setup
    /// once, when the scene does not yet use the gradient sky; later edits in the scene are kept.
    /// </summary>
    public static class SceneLook
    {
        public static readonly Color SunColor = new Color(1f, 0.97f, 0.92f);
        public const float SunIntensity = 1.05f;

        /// <summary>45° above the horizon, from the south-east: lights the south-facing slopes seen from the home view with relief from the side.</summary>
        public static readonly Vector3 SunEuler = new Vector3(45f, -35f, 0f);

        public const float SunShadowStrength = 0.8f;

        public static readonly Color HazeColor = new Color(0.78f, 0.86f, 0.96f);

        /// <summary>Linear haze: none before 2.5 km, so the map stays clear; only the far map edge and the clouds fade a little.</summary>
        public const float HazeStartMeters = 2500f;
        public const float HazeEndMeters = 9000f;

        public static readonly Color AmbientSky = new Color(0.62f, 0.72f, 0.88f);
        public static readonly Color AmbientEquator = new Color(0.80f, 0.84f, 0.90f);
        public static readonly Color AmbientGround = new Color(0.85f, 0.87f, 0.92f);

        /// <summary>Clouds float up to 3.2 km from the map center; the camera may be 3.5 km out on the other side.</summary>
        public const float CameraFarClipMeters = 8000f;

        public static readonly Color CloudShadeColor = new Color(0.80f, 0.85f, 0.95f);

        public static void ApplyEnvironment(Material sky)
        {
            RenderSettings.skybox = sky;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = HazeColor;
            RenderSettings.fogStartDistance = HazeStartMeters;
            RenderSettings.fogEndDistance = HazeEndMeters;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSky;
            RenderSettings.ambientEquatorColor = AmbientEquator;
            RenderSettings.ambientGroundColor = AmbientGround;
        }

        public static void ApplySun(Light light)
        {
            light.color = SunColor;
            light.intensity = SunIntensity;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = SunShadowStrength;
            light.transform.rotation = Quaternion.Euler(SunEuler);
            RenderSettings.sun = light;
        }
    }
}
