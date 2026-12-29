using ChairliftCo.Core.Snow;
using UnityEngine;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// The light of the hour (M10 art, 10.6 and 10.8): the one directional light as sun or moon, skylight, sky, haze and wetness, from
    /// the date, the time and the weather of <see cref="IMountainConditions"/>. A clear day around noon is exactly the look the scene
    /// was set up with; everything else is blended away from it. The scene's own settings come back with <see cref="Release"/>.
    /// </summary>
    public sealed class SkyCycle
    {
        /// <summary>The sky with the sun at a height; colors are sRGB, as they would be picked.</summary>
        readonly struct Key
        {
            public Key(float elevation, Color sun, float strength, Color skylight, Color zenith, Color horizon, Color glow, float glowing, float stars)
            {
                Elevation = elevation;
                Sun = sun;
                Strength = strength;
                Skylight = skylight;
                Zenith = zenith;
                Horizon = horizon;
                Glow = glow;
                Glowing = glowing;
                Stars = stars;
            }

            public readonly float Elevation, Strength, Glowing, Stars;
            public readonly Color Sun, Skylight, Zenith, Horizon, Glow;

            public static Key Lerp(in Key a, in Key b, float t) => new Key(Mathf.Lerp(a.Elevation, b.Elevation, t), Color.Lerp(a.Sun, b.Sun, t), Mathf.Lerp(a.Strength, b.Strength, t),
                Color.Lerp(a.Skylight, b.Skylight, t), Color.Lerp(a.Zenith, b.Zenith, t), Color.Lerp(a.Horizon, b.Horizon, t), Color.Lerp(a.Glow, b.Glow, t), Mathf.Lerp(a.Glowing, b.Glowing, t), Mathf.Lerp(a.Stars, b.Stars, t));
        }

        // Skylight is linear and a factor on the blue shade every surface has. The sun's own light is out below −3°, where the moon takes over.
        static readonly Key[] Keys =
        {
            new Key(-14f, new Color(0.50f, 0.60f, 0.78f), 0.92f, new Color(0.215f, 0.255f, 0.345f), new Color(0.045f, 0.085f, 0.205f), new Color(0.165f, 0.235f, 0.390f), new Color(0.30f, 0.33f, 0.50f), 0f, 1f),
            new Key(-8f, new Color(0.50f, 0.60f, 0.78f), 0.35f, new Color(0.400f, 0.385f, 0.400f), new Color(0.095f, 0.165f, 0.365f), new Color(0.330f, 0.405f, 0.600f), new Color(0.72f, 0.48f, 0.50f), 0.40f, 0.45f),
            new Key(-3f, new Color(1.00f, 0.56f, 0.42f), 0f, new Color(0.600f, 0.560f, 0.530f), new Color(0.225f, 0.350f, 0.620f), new Color(0.700f, 0.640f, 0.720f), new Color(1.00f, 0.60f, 0.42f), 0.90f, 0.05f),
            new Key(1.5f, new Color(1.00f, 0.83f, 0.63f), 0.80f, new Color(0.760f, 0.725f, 0.720f), new Color(0.295f, 0.450f, 0.730f), new Color(0.900f, 0.780f, 0.740f), new Color(1.00f, 0.72f, 0.46f), 0.95f, 0f),
            new Key(7f, new Color(1.00f, 0.90f, 0.75f), 0.98f, new Color(0.880f, 0.862f, 0.880f), new Color(0.300f, 0.495f, 0.810f), new Color(0.860f, 0.850f, 0.880f), new Color(1.00f, 0.86f, 0.66f), 0.55f, 0f),
            new Key(16f, new Color(1.00f, 0.95f, 0.87f), 1.04f, new Color(0.975f, 0.972f, 0.985f), new Color(0.300f, 0.515f, 0.850f), new Color(0.790f, 0.860f, 0.950f), new Color(1.00f, 0.95f, 0.84f), 0.18f, 0f),
            new Key(24f, new Color(1.00f, 0.97f, 0.92f), 1.05f, Color.white, new Color(0.300f, 0.520f, 0.860f), new Color(0.780f, 0.860f, 0.960f), new Color(1.00f, 0.96f, 0.86f), 0f, 0f),
        };

        /// <summary>The sun's way across the sky is turned this far toward morning, so that at noon it still lights the slopes from the side.</summary>
        const float SideDegrees = 24f;

        /// <summary>The light never comes in flatter than this: a lower sun would lay the whole mountain in shadow.</summary>
        const float LowestLight = 9f;

        static readonly int SkyId = Shader.PropertyToID("_WinterSky"), LookId = Shader.PropertyToID("_WinterLook"), ZenithId = Shader.PropertyToID("_SkyZenith"), HorizonId = Shader.PropertyToID("_SkyHorizon"),
            GlowId = Shader.PropertyToID("_SkyGlow"), SunId = Shader.PropertyToID("_SkySun"), MoonId = Shader.PropertyToID("_SkyMoon");

        struct Scene
        {
            public Color Color, Fog, AmbientSky, AmbientEquator, AmbientGround;
            public float Intensity, Shadow, FogStart, FogEnd;
            public Quaternion Turn;

            public static Scene Of(Light light) => new Scene
            {
                Color = light.color, Intensity = light.intensity, Shadow = light.shadowStrength, Turn = light.transform.rotation, Fog = RenderSettings.fogColor, FogStart = RenderSettings.fogStartDistance,
                FogEnd = RenderSettings.fogEndDistance, AmbientSky = RenderSettings.ambientSkyColor, AmbientEquator = RenderSettings.ambientEquatorColor, AmbientGround = RenderSettings.ambientGroundColor,
            };

            public void Apply(Light light)
            {
                light.color = Color;
                light.intensity = Intensity;
                light.shadowStrength = Shadow;
                light.transform.rotation = Turn;
                RenderSettings.fogColor = Fog;
                RenderSettings.fogStartDistance = FogStart;
                RenderSettings.fogEndDistance = FogEnd;
                RenderSettings.ambientSkyColor = AmbientSky;
                RenderSettings.ambientEquatorColor = AmbientEquator;
                RenderSettings.ambientGroundColor = AmbientGround;
            }
        }

        Light _light;
        Scene _own, _now;
        Vector4 _sky, _look;
        float _wet, _overcast = -1f;

        /// <summary>How far the lamps are up, 0–1: with dusk, and a little in a storm.</summary>
        public float Lamps { get; private set; }

        /// <summary>0 a clear sky, 1 closed cloud.</summary>
        public float Overcast => Mathf.Max(0f, _overcast);

        /// <summary>0 night, 1 day.</summary>
        public float Day { get; private set; }

        public float Wet => _wet;
        public Color Haze => _now.Fog;

        /// <param name="snow">How hard it snows where the camera looks, 0–1.</param>
        /// <param name="rain">The same for rain.</param>
        /// <param name="seconds">Since the last call; infinite to show it at once.</param>
        public void Show(Light light, IMountainConditions conditions, float snow, float rain, float seconds, float clock)
        {
            if (light != _light)
            {
                Release();
                _light = light;
                _own = Scene.Of(light);
            }

            double hour = conditions.HourOfDay;
            float elevation = (float)conditions.Daylight.SunElevationDegrees(hour), azimuth = (float)conditions.Daylight.SunAzimuthDegrees(hour) - SideDegrees;
            var key = At(elevation);
            float share = float.IsInfinity(seconds) ? 1f : 1f - Mathf.Exp(-seconds / 2.5f), falling = Mathf.Max(snow, rain);
            float cloud = Mathf.Max(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.95f, (float)conditions.Weather.Cloud)), falling > 0.02f ? 0.55f + 0.45f * falling : 0f);
            _overcast = _overcast < 0f ? cloud : Mathf.Lerp(_overcast, cloud, share);
            _wet = Mathf.Lerp(_wet, rain > 0.02f ? Mathf.Clamp01(0.45f + rain) : 0f, float.IsInfinity(seconds) ? 1f : 1f - Mathf.Exp(-seconds / (rain > 0.02f ? 4f : 14f)));
            float storm = Mathf.InverseLerp(0.6f, 1f, falling), over = _overcast;
            Day = Mathf.InverseLerp(-7f, 6f, elevation);

            // Sun or moon: whichever is up. They change over while neither shines.
            bool night = elevation < -3f;
            var sun = Direction(azimuth, Mathf.Max(elevation * 1.2f, -20f));
            float into = (float)((hour + 12.0) % 24.0 - 6.0) / 12f; // 0 at six in the evening, 1 at six in the morning
            var moon = Direction(100f + 130f * into, 26f + 16f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(into)));
            _now = _own;
            _now.Color = Color.Lerp(key.Sun, Color.Lerp(key.Sun, new Color(0.88f, 0.92f, 0.97f), 0.7f), over);
            _now.Intensity = key.Strength * (1f - 0.40f * over) * (1f - 0.18f * storm);
            _now.Shadow = _own.Shadow * (1f - 0.72f * over);
            _now.Turn = Quaternion.LookRotation(-(night ? moon : Direction(azimuth, Mathf.Max(elevation * 1.2f, LowestLight))));

            // Clouds take the blue out of the shade and gray the sky, as bright as the hour.
            var skylight = key.Skylight * Color.Lerp(Color.white, new Color(1.02f, 0.89f, 0.76f), over) * (1f - 0.14f * storm);
            float bright = Mathf.Lerp(0.26f, 1f, Mathf.InverseLerp(-9f, 9f, elevation)) * (1f - 0.16f * storm);
            var zenith = Color.Lerp(key.Zenith, new Color(0.62f, 0.68f, 0.76f) * bright, 0.92f * over);
            var horizon = Color.Lerp(key.Horizon, new Color(0.78f, 0.82f, 0.87f) * bright, 0.90f * over);
            _sky = new Vector4(skylight.r, skylight.g, skylight.b, 1f);
            Lamps = Mathf.Max(1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, 5f, elevation)), 0.55f * storm);
            _look = new Vector4(Lamps, _wet, Mathf.Lerp(0.34f, 1f, Mathf.InverseLerp(-8f, 6f, elevation)), clock);
            Shader.SetGlobalVector(ZenithId, Linear(zenith, over));
            Shader.SetGlobalVector(HorizonId, Linear(horizon, key.Stars));
            Shader.SetGlobalVector(GlowId, Linear(key.Glow, key.Glowing * (1f - 0.85f * over)));
            Shader.SetGlobalVector(SunId, new Vector4(sun.x, sun.y, sun.z, Mathf.InverseLerp(-4f, 0f, elevation)));
            Shader.SetGlobalVector(MoonId, new Vector4(moon.x, moon.y, moon.z, Mathf.InverseLerp(-4f, -9f, elevation)));

            // Haze closes in with what falls, yet the mountain stays readable from the home view, 2 km away.
            _now.Fog = horizon;
            float closing = Mathf.Max(0.85f * snow, 0.75f * rain), hazy = 0.22f * over + (1f - 0.22f * over) * Mathf.Pow(closing, 1.25f);
            _now.FogStart = Mathf.Lerp(_own.FogStart, 260f, Mathf.Pow(hazy, 0.6f));
            _now.FogEnd = Mathf.Lerp(_own.FogEnd, 4300f, Mathf.Pow(hazy, 0.45f));
            var ambient = new Color(skylight.r, skylight.g, skylight.b);
            _now.AmbientSky = _own.AmbientSky * ambient.gamma;
            _now.AmbientEquator = _own.AmbientEquator * ambient.gamma;
            _now.AmbientGround = _own.AmbientGround * ambient.gamma;
            Apply();
        }

        /// <summary>Shows the hour again after <see cref="Plain"/>.</summary>
        public void Apply()
        {
            if (_light == null) return;
            _now.Apply(_light);
            Shader.SetGlobalVector(SkyId, _sky);
            Shader.SetGlobalVector(LookId, _look);
        }

        /// <summary>The scene's own clear day for the moment, for pictures of models taken with the same light.</summary>
        public void Plain()
        {
            if (_light == null) return;
            _own.Apply(_light);
            Shader.SetGlobalVector(SkyId, Vector4.zero);
            Shader.SetGlobalVector(LookId, Vector4.zero);
        }

        /// <summary>Gives light, haze and shaders back as they were found.</summary>
        public void Release()
        {
            Plain();
            _light = null;
            _overcast = -1f;
            _wet = 0f;
        }

        static Key At(float elevation)
        {
            if (elevation <= Keys[0].Elevation) return Keys[0];
            for (int i = 1; i < Keys.Length; i++)
                if (elevation < Keys[i].Elevation) return Key.Lerp(Keys[i - 1], Keys[i], Mathf.InverseLerp(Keys[i - 1].Elevation, Keys[i].Elevation, elevation));
            return Keys[Keys.Length - 1];
        }

        /// <summary>To a place in the sky: azimuth from north (+Z), clockwise.</summary>
        static Vector3 Direction(float azimuth, float elevation) => Quaternion.Euler(-elevation, azimuth, 0f) * Vector3.forward;

        static Vector4 Linear(Color color, float w)
        {
            color = color.linear;
            return new Vector4(color.r, color.g, color.b, w);
        }
    }
}
