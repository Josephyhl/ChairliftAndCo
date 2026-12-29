using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// Falling snow and rain around the camera (M10 art, 10.8): three boxes of flakes, near, middle and far, that wrap around it, all
    /// computed in the shader from the vertex number. Light snow is a few flakes, a storm fills the boxes and lays them flat. It
    /// invents no weather; how hard it falls comes from <see cref="WinterStage"/>.
    /// </summary>
    public sealed class Precipitation
    {
        static readonly int BoxId = Shader.PropertyToID("_FallBox"), VelocityId = Shader.PropertyToID("_FallVelocity"), ShapeId = Shader.PropertyToID("_FallShape");

        const int Flakes = 11000, Drops = 4800;
        static readonly float[] Boxes = { 22f, 70f, 210f };

        MaterialPropertyBlock[] _blocks; // one for every box of snow and of rain: a draw keeps its own until the frame is done
        Vector3 _driftSnow, _driftRain;

        /// <summary>Particles of the last draw.</summary>
        public int Drawn { get; private set; }

        /// <summary>Moves what falls on; the way it has come is added up, so a change of the wind never makes it jump.</summary>
        public void Advance(Vector3 wind, float seconds)
        {
            _driftSnow = Wrap(_driftSnow + SnowVelocity(wind) * seconds);
            _driftRain = Wrap(_driftRain + RainVelocity(wind) * seconds);
        }

        static Vector3 SnowVelocity(Vector3 wind) => new Vector3(0.85f * wind.x, -1.7f, 0.85f * wind.z);
        static Vector3 RainVelocity(Vector3 wind) => new Vector3(0.55f * wind.x, -15f, 0.55f * wind.z);

        // Every box is a whole share of this length, so wrapping shows nowhere.
        static Vector3 Wrap(Vector3 v) => new Vector3(Mathf.Repeat(v.x, 2310f), Mathf.Repeat(v.y, 2310f), Mathf.Repeat(v.z, 2310f));

        /// <param name="snow">0 none, 1 a storm.</param>
        /// <param name="rain">0 none, 1 a rainstorm.</param>
        public void Draw(Material material, Camera camera, float snow, float rain, Vector3 wind)
        {
            Drawn = 0;
            if (material == null) return;
            if (snow > 0.02f) Draw(material, camera, snow, false, SnowVelocity(wind), _driftSnow);
            if (rain > 0.02f) Draw(material, camera, rain, true, RainVelocity(wind), _driftRain);
        }

        void Draw(Material material, Camera camera, float strength, bool rain, Vector3 velocity, Vector3 drift)
        {
            if (_blocks == null)
            {
                _blocks = new MaterialPropertyBlock[2 * Boxes.Length];
                for (int i = 0; i < _blocks.Length; i++) _blocks[i] = new MaterialPropertyBlock();
            }

            for (int b = 0; b < Boxes.Length; b++)
            {
                int count = Mathf.RoundToInt((rain ? Drops : Flakes) * Mathf.Lerp(0.05f, 1f, Mathf.Pow(strength, 1.35f)));
                var properties = _blocks[b + (rain ? Boxes.Length : 0)];
                float box = Boxes[b], streak = rain ? 0.075f : Mathf.InverseLerp(6f, 24f, velocity.magnitude) * 0.022f;
                properties.SetVector(BoxId, new Vector4(drift.x, drift.y, drift.z, box));
                properties.SetVector(VelocityId, new Vector4(velocity.x, velocity.y, velocity.z, streak));
                float size = rain ? 0.0045f * Mathf.Pow(box / 22f, 0.75f) : 0.024f * Mathf.Pow(box / 22f, 0.72f);
                properties.SetVector(ShapeId, new Vector4(size, rain ? 1f : 0f, b, rain ? 0.34f : 0.72f));
                var parameters = new RenderParams(material)
                {
                    camera = camera, matProps = properties, worldBounds = new Bounds(camera.transform.position, Vector3.one * (2f * box)), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false,
                };
                Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, 6 * count);
                Drawn += count;
            }
        }
    }
}
