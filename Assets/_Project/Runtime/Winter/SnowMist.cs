using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// The mist of snow guns and the spray behind groomers (M10 art, 10.3 and 10.4): all of it in one draw, puffs computed in the
    /// shader from a short list of sources. No particle systems, nothing simulated or allocated per frame. Thin enough to see
    /// guests through it.
    /// </summary>
    public sealed class SnowMist
    {
        /// <summary>MIST_SOURCES and MIST_PUFFS in SnowMist.shader.</summary>
        public const int Sources = 128, Puffs = 36;

        static readonly int PlaceId = Shader.PropertyToID("_MistPlace"), AimId = Shader.PropertyToID("_MistAim"), FormId = Shader.PropertyToID("_MistForm"), WindId = Shader.PropertyToID("_MistWind");

        readonly Vector4[] _place = new Vector4[Sources], _aim = new Vector4[Sources], _form = new Vector4[Sources];
        MaterialPropertyBlock _properties;
        Bounds _bounds;

        /// <summary>Sources asked for since the last draw.</summary>
        public int Count { get; private set; }

        /// <summary>What was drawn last.</summary>
        public int Drawn { get; private set; }

        /// <param name="direction">Where it is thrown, unit length.</param>
        /// <param name="strength">0–1: how thick.</param>
        /// <param name="reach">How far it flies, meters.</param>
        /// <param name="puff">Size of a puff at the end of its way.</param>
        /// <param name="fall">How far it sinks on its way.</param>
        /// <param name="life">Seconds a puff lives.</param>
        public void Add(Vector3 at, Vector3 direction, float strength, float reach, float puff, float fall, float life)
        {
            if (Count >= Sources || strength <= 0.01f) return;
            _place[Count] = new Vector4(at.x, at.y, at.z, Mathf.Clamp01(strength));
            _aim[Count] = new Vector4(direction.x, direction.y, direction.z, reach);
            _form[Count] = new Vector4(puff, fall, life, 0.61803f * (at.x + 1.7f * at.z) % 1f);
            var around = new Bounds(at, Vector3.one * (2f * reach + 20f));
            if (Count == 0) _bounds = around;
            else _bounds.Encapsulate(around);
            Count++;
        }

        public void Forget() => Count = 0;

        /// <summary>Draws the sources for one camera; <paramref name="wind"/> in meters a second.</summary>
        public void Draw(Material material, Camera camera, Vector3 wind, float seconds)
        {
            Drawn = Count;
            if (Count == 0 || material == null) return;
            _properties ??= new MaterialPropertyBlock();
            _properties.SetVectorArray(PlaceId, _place);
            _properties.SetVectorArray(AimId, _aim);
            _properties.SetVectorArray(FormId, _form);
            _properties.SetVector(WindId, new Vector4(wind.x, wind.y, wind.z, seconds));
            var parameters = new RenderParams(material) { camera = camera, worldBounds = _bounds, matProps = _properties, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, 6 * Puffs * Count);
        }
    }
}
