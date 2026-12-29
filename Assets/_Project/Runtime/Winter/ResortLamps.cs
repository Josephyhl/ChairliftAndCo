using System.Collections.Generic;
using UnityEngine;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// The resort's light at night (M10 art, 10.7). Windows, lanterns and signs glow by themselves in the shader; this gives the few
    /// pools of light around them and the headlights of groomers, as plain numbers every surface shader adds up: no light objects, no
    /// shadows. Anyone may ask for any number each frame; the <see cref="Most"/> that matter most to the camera are drawn.
    /// </summary>
    public sealed class ResortLamps
    {
        /// <summary>WINTER_LAMPS in Winter.hlsl.</summary>
        public const int Most = 24;

        /// <summary>WINTER_LAMP_CELLS: the lit part of the world is cut into so many cells each way, and each knows the lamps that reach it.</summary>
        public const int Cells = 64;

        static readonly int CountId = Shader.PropertyToID("_LampCount"), PlaceId = Shader.PropertyToID("_LampPlace"), LightId = Shader.PropertyToID("_LampLight"), AimId = Shader.PropertyToID("_LampAim"),
            CellsId = Shader.PropertyToID("_LampCells"), GridId = Shader.PropertyToID("_LampGrid");

        struct Lamp
        {
            public Vector4 Place, Light, Aim;
            public float Worth;
        }

        readonly List<Lamp> _lamps = new List<Lamp>();
        readonly System.Comparison<Lamp> _byWorth = (a, b) => b.Worth.CompareTo(a.Worth);
        readonly Vector4[] _place = new Vector4[Most], _light = new Vector4[Most], _aim = new Vector4[Most];
        readonly float[] _reached = new float[Cells * Cells]; // a whole number of 24 bits, which a float holds exactly
        Texture2D _cells;

        /// <summary>Lamps drawn since the last <see cref="Commit"/>.</summary>
        public int Count { get; private set; }

        public static readonly Color Warm = new Color(1.00f, 0.58f, 0.24f), Head = new Color(1.00f, 0.90f, 0.70f);

        /// <summary>A lamp shining all round, in world space.</summary>
        public void Add(Vector3 at, Color color, float reach, float strength = 1f) => Add(at, color, reach, strength, Vector3.down, -2f, -2f);

        /// <summary>A lamp shining in a cone about <paramref name="direction"/>.</summary>
        public void AddBeam(Vector3 at, Vector3 direction, Color color, float reach, float degrees, float strength = 1f) =>
            Add(at, color, reach, strength, direction.normalized, Mathf.Cos(0.5f * degrees * Mathf.Deg2Rad), Mathf.Cos(0.2f * degrees * Mathf.Deg2Rad));

        void Add(Vector3 at, Color color, float reach, float strength, Vector3 aim, float edge, float middle)
        {
            if (strength <= 0.01f) return;
            _lamps.Add(new Lamp
            {
                Place = new Vector4(at.x, at.y, at.z, reach),
                Light = new Vector4(color.r * strength, color.g * strength, color.b * strength, edge),
                Aim = new Vector4(aim.x, aim.y, aim.z, middle),
            });
        }

        /// <summary>Sends the most useful lamps to the shaders and starts the next frame.</summary>
        public void Commit(Camera camera)
        {
            if (_lamps.Count > Most && camera != null)
            {
                var eye = camera.transform.position;
                var forward = camera.transform.forward;
                for (int i = 0; i < _lamps.Count; i++)
                {
                    var lamp = _lamps[i];
                    var to = (Vector3)lamp.Place - eye;
                    float away = to.magnitude, ahead = away < 40f ? 1f : Mathf.Max(0.05f, Vector3.Dot(to, forward) / away);
                    lamp.Worth = lamp.Place.w * ahead * ahead / Mathf.Max(20f, away);
                    _lamps[i] = lamp;
                }

                _lamps.Sort(_byWorth);
            }

            Count = Mathf.Min(Most, _lamps.Count);
            for (int i = 0; i < Count; i++)
            {
                _place[i] = _lamps[i].Place;
                _light[i] = _lamps[i].Light;
                _aim[i] = _lamps[i].Aim;
            }

            _lamps.Clear();
            Shader.SetGlobalFloat(CountId, Count);
            if (Count == 0) return;
            Shader.SetGlobalVectorArray(PlaceId, _place);
            Shader.SetGlobalVectorArray(LightId, _light);
            Shader.SetGlobalVectorArray(AimId, _aim);

            if (_cells == null) _cells = new Texture2D(Cells, Cells, TextureFormat.RFloat, false, true) { name = "Lamp cells", filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave };
            Shader.SetGlobalVector(GridId, Reach(_place, Count, _reached));
            _cells.SetPixelData(_reached, 0);
            _cells.Apply(false);
            Shader.SetGlobalTexture(CellsId, _cells);
        }

        /// <summary>Marks in every cell the lamps that may reach it. Returns the west and south edge of the grid and its cells per meter.</summary>
        /// <param name="places">Position and reach of each lamp.</param>
        public static Vector4 Reach(IReadOnlyList<Vector4> places, int count, float[] reached)
        {
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = -low;
            for (int i = 0; i < count; i++)
            {
                var (at, reach) = (new Vector2(places[i].x, places[i].z), Vector2.one * (places[i].w + 1f));
                low = Vector2.Min(low, at - reach);
                high = Vector2.Max(high, at + reach);
            }

            float perMeter = Cells / Mathf.Max(high.x - low.x, high.y - low.y);
            System.Array.Clear(reached, 0, reached.Length);
            for (int i = 0; i < count; i++)
            {
                int Cell(float along) => Mathf.Clamp((int)(along * perMeter), 0, Cells - 1);
                float x = places[i].x - low.x, z = places[i].z - low.y, reach = places[i].w + 0.5f;
                for (int row = Cell(z - reach); row <= Cell(z + reach); row++)
                    for (int column = Cell(x - reach); column <= Cell(x + reach); column++) reached[row * Cells + column] += 1 << i;
            }

            return new Vector4(low.x, low.y, perMeter, 0f);
        }

        public void Off()
        {
            _lamps.Clear();
            Count = 0;
            Shader.SetGlobalFloat(CountId, 0f);
            SnowCoverView.Discard(_cells);
            _cells = null;
        }
    }
}
