using System;
using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Simulation;
using ChairliftCo.Runtime.Sky;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// Shows everything the winter does to the resort (M10 art): snow on the ground and its surfaces, snow guns, groomers, reservoirs,
    /// the light of the hour, lamps at night, and what falls from the sky. It only reads <see cref="IMountainConditions"/> (D109) and
    /// asks where things stand; nothing it does reaches the simulation, the terrain or the ledger. One object, no scene references but
    /// its own; without conditions, or disabled, the resort looks as it did before M10.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SnowCoverView))]
    [AddComponentMenu("Chairlift & Co./Winter/Winter Stage")]
    public sealed class WinterStage : MonoBehaviour
    {
        [Header("The resort")]
        [Tooltip("Where the conditions come from; leave empty and set Conditions by code to show something else.")]
        [SerializeField] ResortBusiness business;
        [SerializeField] TerrainView terrain;
        [SerializeField] TrailDrawingTool trails;
        [SerializeField] LiftPlacementTool lifts;
        [SerializeField] FacilityPlacementTool facilities;
        [SerializeField] CloudView clouds;

        [Tooltip("The scene's one directional light; it becomes sun and moon.")]
        [SerializeField] Light sun;

        [Tooltip("The player's camera; the main camera if empty.")]
        [SerializeField] Camera viewCamera;

        [Header("Materials")]
        [Tooltip("ChairliftCo/Faceted Vertex Color with GPU instancing (Conifer.mat).")]
        [SerializeField] Material equipment;
        [SerializeField] Material water;
        [SerializeField] Material mist;
        [SerializeField] Material precipitation;

        static readonly int SkyId = Shader.PropertyToID("_WinterSky"), SnowId = Shader.PropertyToID("_WinterSnow"), LampsId = Shader.PropertyToID("_LampCount"), TintId = Shader.PropertyToID("_Tint");

        /// <summary>Which way the wind blows; the contract has its strength only.</summary>
        const float WindDegrees = 68f;

        SnowCoverView _cover;
        MogulField _moguls;
        readonly SkyCycle _sky = new SkyCycle();
        readonly ResortLamps _lamps = new ResortLamps();
        readonly SnowMist _mist = new SnowMist();
        readonly Precipitation _falling = new Precipitation();
        readonly SnowGunFleet _guns = new SnowGunFleet();
        readonly GroomerFleet _groomers = new GroomerFleet();
        readonly List<(Vector3 At, float Reach)> _doors = new List<(Vector3, float)>();
        ReservoirFleet _reservoirs;
        MaterialPropertyBlock _cloudTint;
        IMountainConditions _conditions;
        Vector4 _snowWas;
        float _clock, _snowing, _raining, _lampsWas;
        int _facilityVersion = -1, _liftCount = -1, _lastHour = -1;
        Vector3 _wind;
        bool _started, _plain, _watching;

        /// <summary>What is shown. Set it to show something else than the resort's own mountain.</summary>
        public IMountainConditions Conditions
        {
            get => _conditions ?? (business != null ? business.Mountain : null);
            set
            {
                _conditions = value;
                _started = false;
            }
        }

        /// <summary>Which snow guns are out of use (tarpaulin and red lamp). In the game none is: nothing breaks in M10.</summary>
        public Func<SnowmakerView, bool> OutOfUse { get; set; }

        public SnowCoverView Cover => _cover != null ? _cover : _cover = GetComponent<SnowCoverView>();
        public MogulField Moguls => _moguls;
        public SkyCycle Sky => _sky;
        public ResortLamps Lamps => _lamps;
        public SnowMist Mist => _mist;
        public Precipitation Falling => _falling;
        public SnowGunFleet Guns => _guns;
        public GroomerFleet Groomers => _groomers;

        /// <summary>How hard it snows and rains where the camera looks, 0–1.</summary>
        public float Snowing => _snowing;

        public float Raining => _raining;

        /// <summary>Falling snow and rain are drawn; the player can do without them (12B.8).</summary>
        public bool ShowsWeather { get; set; } = true;

        public Camera ViewCamera { get => viewCamera != null ? viewCamera : Camera.main; set => viewCamera = value; }

        /// <summary>Links the stage to a resort; a scene can do the same in the inspector.</summary>
        public void Link(TerrainView ground, TrailDrawingTool trailTool, LiftPlacementTool liftTool, FacilityPlacementTool facilityTool, CloudView cloudView, Light light, Camera view, ResortBusiness resort = null)
        {
            (terrain, trails, lifts, facilities, clouds, sun, viewCamera, business) = (ground, trailTool, liftTool, facilityTool, cloudView, light, view, resort);
            _started = false;
        }

        void OnEnable()
        {
            _moguls = GetComponent<MogulField>();
            _reservoirs ??= new ReservoirFleet();
            _started = false;
            if (_watching) return;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            _watching = true;
        }

        void OnDisable()
        {
            if (_watching)
            {
                RenderPipelineManager.beginCameraRendering -= Begin;
                RenderPipelineManager.endCameraRendering -= End;
                _watching = false;
            }

            _sky.Release();
            _lamps.Off();
            _mist.Forget();
            _groomers.Clear();
            _reservoirs?.Clear();
        }

        void LateUpdate() => Advance(Time.unscaledDeltaTime);

        /// <summary>Everything as it is now, at once: after loading a game, or for a picture.</summary>
        public void Settle() => Advance(float.PositiveInfinity);

        /// <summary>One frame of everything shown; <paramref name="seconds"/> of real time since the last.</summary>
        public void Advance(float seconds)
        {
            var conditions = Conditions;
            if (conditions == null || terrain == null || terrain.Query == null || trails == null || !isActiveAndEnabled) return;
            if (!_started) seconds = float.PositiveInfinity;
            bool atOnce = float.IsInfinity(seconds);
            float step = atOnce ? 0f : seconds;
            _started = true;
            _clock += step;
            var camera = ViewCamera;

            // The snow.
            Cover.Terrain = terrain;
            if (_moguls != null) (_moguls.Cover, _moguls.ViewCamera) = (Cover, camera);
            Cover.Show(conditions, trails.Network);
            if (atOnce) Cover.Settle();
            int hour = (int)conditions.HourOfDay;
            if (hour != _lastHour && hour == 12) Cover.ClearTrace(); // the night's work is in the segments by now
            _lastHour = hour;

            // The weather where the camera looks: snow on the summit can be rain at the base.
            double height = terrain.Query.HeightAt(LookedAt(camera));
            float share = atOnce ? 1f : 1f - Mathf.Exp(-seconds / 3f);
            _snowing = Mathf.Lerp(_snowing, SnowStrength((float)conditions.SnowfallCmPerHour(height)), share);
            _raining = Mathf.Lerp(_raining, RainStrength((float)conditions.RainMmPerHour(height)), share);
            float gust = 1f + 0.35f * Mathf.Sin(0.43f * _clock) * Mathf.Sin(0.17f * _clock + 1f);
            _wind = Quaternion.Euler(0f, WindDegrees, 0f) * Vector3.forward * ((float)conditions.Weather.WindAt(conditions.HourOfDay) / 3.6f * gust);
            _falling.Advance(_wind, step);

            _sky.Show(sun, conditions, _snowing, _raining, seconds, _clock);
            float lit = _sky.Lamps;

            // What stands and drives on it.
            _mist.Forget();
            _guns.Show(conditions.Snowmakers, terrain, camera, _mist, OutOfUse, step);
            _groomers.Show(conditions.Groomers, terrain, equipment, Cover, _mist, _lamps, lit, step);
            float cold = (float)conditions.TemperatureAt(height);
            _reservoirs.Show(conditions.Reservoirs, terrain, equipment, water, _lamps, lit, Mathf.InverseLerp(-1f, -14f, cold), seconds);
            LightDoors(lit);
            _lamps.Commit(camera);
        }

        /// <summary>From centimeters an hour to how it looks: 8 cm a day is moderate, 15 heavy, 40 a snowstorm.</summary>
        public static float SnowStrength(float cmPerHour) => 1f - Mathf.Exp(-1.9f * Mathf.Max(0f, cmPerHour));

        /// <summary>From millimeters an hour: 5 mm a day is light rain, 15 a rainstorm.</summary>
        public static float RainStrength(float mmPerHour) => 1f - Mathf.Exp(-2.4f * Mathf.Max(0f, mmPerHour));

        MapPoint LookedAt(Camera camera)
        {
            var frame = terrain.HeightField.Frame;
            double middle = frame.SizeMeters / 2.0;
            if (camera == null) return new MapPoint(middle, middle);
            var eye = terrain.transform.InverseTransformPoint(camera.transform.position);
            var ahead = terrain.transform.InverseTransformDirection(camera.transform.forward);
            // Where the view meets the level of the middle of the map: near enough for the weather.
            float level = frame.MapToWorld(new MapPoint(middle, middle), terrain.Query.HeightAt(new MapPoint(middle, middle))).ToVector3().y;
            float far = ahead.y < -0.05f ? Mathf.Clamp((level - eye.y) / ahead.y, 0f, 3000f) : 400f;
            var at = frame.WorldToMap((eye + ahead * far).ToWorldPosition());
            return new MapPoint(Math.Max(1.0, Math.Min(frame.SizeMeters - 1.0, at.East)), Math.Max(1.0, Math.Min(frame.SizeMeters - 1.0, at.North)));
        }

        // ---- Lights of the resort ----

        void LightDoors(float lit)
        {
            if (lit <= 0.02f) return;
            if (facilities != null && _facilityVersion != facilities.Plan.Version || lifts != null && _liftCount != lifts.Lifts.Count) FindDoors();
            foreach (var (at, reach) in _doors) _lamps.Add(at, ResortLamps.Warm, reach, 1.15f * lit);
        }

        void FindDoors()
        {
            _doors.Clear();
            _facilityVersion = facilities != null ? facilities.Plan.Version : -1;
            _liftCount = lifts != null ? lifts.Lifts.Count : -1;
            void Door(MapPoint center, double east, double north, double out_, float up, float reach)
            {
                var at = new MapPoint(center.East + east * out_, center.North + north * out_);
                _doors.Add((terrain.transform.TransformPoint(terrain.HeightField.Frame.MapToWorld(at, terrain.Query.HeightAt(at) + up).ToVector3()), reach));
            }

            if (facilities != null)
                foreach (var site in facilities.Plan.Sites)
                {
                    var f = site.Footprint;
                    bool lot = site.Kind == FacilityKind.ParkingLot;
                    Door(f.Center, f.FacingEast, f.FacingNorth, lot ? 0.0 : 0.5 * f.Spec.DepthMeters + 2.0, lot ? 6f : 4f, lot ? 30f : 13f + 0.42f * (float)f.Spec.WidthMeters);
                }

            if (lifts == null) return;
            foreach (var lift in lifts.Lifts.Lifts)
            {
                Door(lift.Lower.Center, lift.Lower.DirectionEast, lift.Lower.DirectionNorth, 0.0, 4.5f, 17f);
                Door(lift.Upper.Center, lift.Upper.DirectionEast, lift.Upper.DirectionNorth, 0.0, 4.5f, 17f);
            }
        }

        // ---- Drawing ----

        void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (this == null || !_started || camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection) return;
            if (camera != ViewCamera && camera.cameraType == CameraType.Game && camera.targetTexture != null)
            {
                // Pictures of models for the interface are taken on their own small stage: on a clear day in winter, always.
                _plain = true;
                _snowWas = Shader.GetGlobalVector(SnowId);
                _lampsWas = Shader.GetGlobalFloat(LampsId);
                _sky.Plain();
                Shader.SetGlobalVector(SnowId, Vector4.zero);
                Shader.SetGlobalFloat(LampsId, 0f);
                return;
            }

            _guns.Draw(equipment, camera, gameObject.layer);
            _mist.Draw(mist, camera, _wind, _clock);
            if (ShowsWeather) _falling.Draw(precipitation, camera, _snowing, _raining, _wind);
            DrawClouds(camera);
        }

        void End(ScriptableRenderContext context, Camera camera)
        {
            if (!_plain) return;
            _plain = false;
            _sky.Apply();
            Shader.SetGlobalVector(SnowId, _snowWas);
            Shader.SetGlobalFloat(LampsId, _lampsWas);
        }

        /// <summary>More and darker clouds as the sky closes; they grow in beside the fair-weather ones, out of the same shapes.</summary>
        void DrawClouds(Camera camera)
        {
            float over = _sky.Overcast;
            if (clouds == null || clouds.Material == null || clouds.VariantMeshes.Count == 0 || over < 0.05f) return;
            _cloudTint ??= new MaterialPropertyBlock();
            float gray = Mathf.Lerp(0.97f, 0.76f, over);
            _cloudTint.SetColor(TintId, new Color(gray, gray * 1.01f, gray * 1.03f));
            var parameters = new RenderParams(clouds.Material) { camera = camera, layer = clouds.gameObject.layer, matProps = _cloudTint, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            const int most = 30;
            for (int i = 0; i < most; i++)
            {
                float grown = Mathf.Clamp01(over * 1.6f - 0.6f * i / most);
                if (grown <= 0.02f) continue;
                float turn = 360f * i / most + 0.12f * _clock, away = 1900f + 1500f * BuildingKit.Hash(i, 3), size = (1.7f + 1.5f * BuildingKit.Hash(i, 4)) * Mathf.SmoothStep(0f, 1f, grown);
                var at = clouds.transform.TransformPoint(Quaternion.Euler(0f, turn, 0f) * new Vector3(0f, 720f + 520f * BuildingKit.Hash(i, 5), away));
                Graphics.RenderMesh(parameters, clouds.VariantMeshes[i % clouds.VariantMeshes.Count], 0, Matrix4x4.TRS(at, Quaternion.Euler(0f, 360f * BuildingKit.Hash(i, 6), 0f), new Vector3(size, 0.8f * size, size)));
            }
        }
    }
}
