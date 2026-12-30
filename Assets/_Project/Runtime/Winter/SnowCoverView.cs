using System;
using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>What the terrain shows about its snow in color.</summary>
    public enum SnowMapView
    {
        None,

        /// <summary>The condition of every segment (<see cref="SnowStyle.ColorOf"/>).</summary>
        Condition,

        /// <summary>How deep the snow is, on the trails and on the mountain (<see cref="SnowStyle.DepthColor"/>).</summary>
        Depth,

        /// <summary>Colors the caller gives with <see cref="SnowCoverView.SetColor"/>: snowmaking, grooming, anything by segment.</summary>
        Custom,
    }

    /// <summary>
    /// Shows the snow of <see cref="IMountainConditions"/> on the mountain and its trails (M10 art, 10.1, 10.2 and 10.9). The terrain
    /// shader (WinterGround.hlsl) paints it from a coarse grid of natural snow and a table of three texels a segment; terrain, meshes
    /// and materials are never touched. It looks at the snow again only when its version changes, a few rows of the grid a frame, and
    /// lets the picture follow within <see cref="settleSeconds"/>. The simulation reads nothing here.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Chairlift & Co./Winter/Snow Cover View")]
    public sealed class SnowCoverView : MonoBehaviour
    {
        [SerializeField] TerrainView terrain;

        [Tooltip("ChairliftCo/Winter/Grooming Trace: marks where groomers have just been.")]
        [SerializeField] Material traceMaterial;

        [Tooltip("How long a change of the snow takes to show, seconds.")]
        [SerializeField, Range(0f, 10f)] float settleSeconds = 2f;

        const int Rows = 4, TraceSize = 2048, Cells = 96, CellRowsPerFrame = 12;

        static readonly int SnowId = Shader.PropertyToID("_WinterSnow"), TableId = Shader.PropertyToID("_WinterTable"), DepthId = Shader.PropertyToID("_WinterDepth"),
            TrailsId = Shader.PropertyToID("_WinterTrails"), SegmentsId = Shader.PropertyToID("_WinterSegments"), TraceId = Shader.PropertyToID("_WinterTrace"),
            RampId = Shader.PropertyToID("_WinterRamp"), DepthTopId = Shader.PropertyToID("_WinterDepthTop"), MarkId = Shader.PropertyToID("_Mark");

        /// <summary>Numbers a texture shows: what they should be, what they are and their half-precision copy.</summary>
        sealed class Shown
        {
            public float[] Wanted, Now;
            public ushort[] Texels;
            public Texture2D Texture;
            public bool Moving;

            public void Resize(string name, int width, int height, int channels, TextureFormat format)
            {
                if (Texture != null && Texture.width == width && Texture.height == height) return;
                Discard(Texture);
                Texture = NewTexture(name, width, height, format, FilterMode.Bilinear);
                Wanted = new float[channels * width * height];
                Now = new float[Wanted.Length];
                Texels = new ushort[Wanted.Length];
            }

            public void Follow(float share)
            {
                if (!Moving || Texture == null) return;
                Moving = false;
                for (int i = 0; i < Wanted.Length; i++)
                {
                    float gap = Wanted[i] - Now[i];
                    if (share >= 1f || Mathf.Abs(gap) < 0.004f) Now[i] = Wanted[i];
                    else
                    {
                        Now[i] += gap * share;
                        Moving = true;
                    }

                    Texels[i] = Mathf.FloatToHalf(Now[i]);
                }

                Texture.SetPixelData(Texels, 0);
                Texture.Apply(false, false);
            }
        }

        readonly Shown _natural = new Shown(), _table = new Shown();
        readonly List<TrailLine> _lines = new List<TrailLine>();
        readonly List<SnowSegmentView[]> _snow = new List<SnowSegmentView[]>();
        readonly Dictionary<(int, int), Color> _custom = new Dictionary<(int, int), Color>();
        IMountainConditions _conditions;
        TrailSnowMap _map;
        Texture2D _trails, _ramp;
        int _version, _trailCount, _row = Cells;
        bool _seen;
        SnowMapView _view;

        // Fresh corduroy behind the groomers.
        RenderTexture _trace;
        CommandBuffer _commands;
        Mesh _swath;
        readonly List<Vector3> _swathPoints = new List<Vector3>();
        readonly List<int> _swathTriangles = new List<int>();
        readonly MapPoint[] _step = new MapPoint[2];
        bool _hasTrace;

        public TerrainView Terrain { get => terrain; set => terrain = value; }
        public Material TraceMaterial { get => traceMaterial; set => traceMaterial = value; }
        public float SettleSeconds { get => settleSeconds; set => settleSeconds = Mathf.Max(0f, value); }

        /// <summary>The trails shown, in the order of the table.</summary>
        public IReadOnlyList<TrailLine> Trails => _lines;

        /// <summary>The snow of a shown trail as it was last looked at.</summary>
        public IReadOnlyList<SnowSegmentView> SnowOf(int index) => _snow[index];

        /// <summary>How much of a segment is under moguls as it is drawn, 0–1; the segments at the ends go on.</summary>
        public float MogulsOf(int index, int segment)
        {
            var snow = _snow[index][Mathf.Clamp(segment, 0, _snow[index].Length - 1)];
            float grown = snow.Condition == SnowCondition.Moguls ? Mathf.Max(0.6f, (float)snow.Moguls) : snow.Condition == SnowCondition.ThinCover ? 0f : 0.6f * (float)snow.Moguls;
            return snow.Condition == SnowCondition.Groomed ? 0f : (1f - Fresh(snow)) * grown;
        }

        /// <summary>The shown trail that has a spot of the map (−1: none), and its share of the map's texels around it.</summary>
        public int TrailAt(MapPoint point, out float share)
        {
            share = 0f;
            return _map == null ? -1 : _map.TrailAt(point, out share);
        }

        // Work of this night shows before the condition changes, and once it is done the condition alone tells; a groomer cannot mend thin cover.
        static float Fresh(in SnowSegmentView snow) => snow.Condition == SnowCondition.Groomed ? 1f : snow.GroomedTonight >= 1.0 ? 0f
            : Mathf.SmoothStep(0f, snow.Condition == SnowCondition.ThinCover ? 0.2f : 1f, 2f * (float)snow.GroomedTonight - 1f);

        /// <summary>Raised after the trails or their snow were looked at again.</summary>
        public event Action Changed;

        double MapMeters => terrain != null && terrain.HeightField != null ? terrain.HeightField.Frame.SizeMeters : MapFrame.Default.SizeMeters;

        // ---- What is shown ----

        /// <summary>Shows the snow of these conditions; cheap when nothing changed since the last call, so call it every frame.</summary>
        public void Show(IMountainConditions conditions, TrailNetwork trails)
        {
            bool same = _seen && conditions == _conditions;
            if (!same || _version != conditions.SnowVersion || _trailCount != trails.Count)
            {
                _conditions = conditions;
                _version = conditions.SnowVersion;
                _trailCount = trails.Count;
                LookAtTrails(trails);
                _row = 0;
                if (!_seen) Settle();
                _seen = true;
                Changed?.Invoke();
            }

            LookAtMountain(CellRowsPerFrame);
        }

        void LookAtTrails(TrailNetwork trails)
        {
            var lines = new List<TrailLine>();
            bool moved = false;
            int most = 1;
            foreach (var trail in trails.Trails)
            {
                var segments = _conditions.SegmentsOf(trail.Id);
                if (segments.Count == 0) continue;
                // Kept as a copy: the list belongs to the simulation.
                int i = lines.Count;
                if (i == _snow.Count) _snow.Add(null);
                if (_snow[i] == null || _snow[i].Length != segments.Count) _snow[i] = new SnowSegmentView[segments.Count];
                for (int s = 0; s < segments.Count; s++) _snow[i][s] = segments[s];
                bool known = i < _lines.Count && _lines[i].Centerline == trail.Centerline && _lines[i].Segments == segments.Count;
                lines.Add(known ? _lines[i] : new TrailLine(trail, segments));
                moved |= !known;
                most = Mathf.Max(most, segments.Count);
            }

            if (moved || lines.Count != _lines.Count)
            {
                _lines.Clear();
                _lines.AddRange(lines);
                if (_map == null || _map.MapSizeMeters != MapMeters) _map = new TrailSnowMap(MapMeters);
                _map.Paint(_lines);
                if (_trails == null) _trails = NewTexture("Trail Segments", _map.Size, _map.Size, TextureFormat.RGBA64, FilterMode.Point);
                _trails.SetPixelData(_map.Texels, 0);
                _trails.Apply(false, false);
                _table.Resize("Segment Snow", Mathf.NextPowerOfTwo(most + 1), Mathf.Max(1, _lines.Count) * Rows, 4, TextureFormat.RGBAHalf);
                WriteTable();
                _table.Follow(1f); // rows changed places: nothing to blend from
                Bind();
            }
            else WriteTable();
        }

        /// <summary>Reads a few rows of the natural snow; the whole mountain takes several frames.</summary>
        void LookAtMountain(int rows)
        {
            if (_row >= Cells) return;
            bool first = _natural.Texture == null;
            _natural.Resize("Natural Snow", Cells, Cells, 2, TextureFormat.RGHalf);
            double size = MapMeters / Cells;
            for (int end = Mathf.Min(Cells, _row + rows); _row < end; _row++)
            for (int x = 0; x < Cells; x++)
            {
                var point = new MapPoint((x + 0.5) * size, (_row + 0.5) * size);
                int i = 2 * (_row * Cells + x);
                _natural.Wanted[i] = (float)_conditions.NaturalDepthCm(point);
                _natural.Wanted[i + 1] = (float)_conditions.NaturalCover(point);
            }

            _natural.Moving = true;
            if (first) Bind();
        }

        /// <summary>Shows everything as it is now, without the gentle change (after loading a game, or for a picture).</summary>
        public void Settle()
        {
            if (_conditions == null) return;
            LookAtMountain(Cells);
            Advance(float.PositiveInfinity);
            Bind();
        }

        void Update() => Advance(Time.unscaledDeltaTime);

        /// <summary>Lets the picture follow the snow.</summary>
        public void Advance(float seconds)
        {
            float share = settleSeconds <= 0f || float.IsInfinity(seconds) ? 1f : 1f - Mathf.Exp(-3f * seconds / settleSeconds);
            _natural.Follow(share);
            _table.Follow(share);
        }

        // ---- Map views ----

        /// <summary>Colors the snow by condition, depth or what <see cref="SetColor"/> gave; None shows it as it is.</summary>
        public SnowMapView View
        {
            get => _view;
            set
            {
                if (_view == value) return;
                _view = value;
                WriteTable();
                _table.Follow(1f);
                Bind();
            }
        }

        /// <summary>The color of a segment in <see cref="SnowMapView.Custom"/>; its alpha is how strongly it covers the snow (0 leaves it).</summary>
        public void SetColor(int trailId, int segment, Color color)
        {
            _custom[(trailId, segment)] = color;
            if (_view == SnowMapView.Custom) WriteTable();
        }

        Color ViewColor(in SnowSegmentView snow)
        {
            Color color;
            switch (_view)
            {
                case SnowMapView.Condition: color = SnowStyle.ColorOf(snow.Condition); break;
                case SnowMapView.Depth: color = SnowStyle.DepthColor((float)snow.DepthCm); break;
                case SnowMapView.Custom: _custom.TryGetValue((snow.TrailId, snow.Index), out color); break;
                default: return Color.clear;
            }

            float strength = _view == SnowMapView.Custom ? color.a : 0.86f;
            color = color.linear;
            color.a = strength;
            return color;
        }

        // Four texels a segment: (depth, meters, groomed, hardpack), (icy, slush, thin cover, moguls), color of the map view, (half the trail's width).
        void WriteTable()
        {
            if (_table.Texture == null) return;
            int columns = _table.Texture.width;
            for (int slot = 0; slot < _lines.Count; slot++)
            for (int s = 0; s < columns; s++)
            {
                var snow = _snow[slot][Mathf.Min(s, _snow[slot].Length - 1)]; // the last one goes on, so the end blends with nothing
                int a = 4 * (Rows * slot * columns + s), b = a + 4 * columns, c = b + 4 * columns, d = c + 4 * columns;
                float fresh = Fresh(snow), moguls = MogulsOf(slot, s), rest = 1f - fresh - moguls;
                float Of(SnowCondition condition) => snow.Condition == condition ? rest : 0f;
                var t = _table.Wanted;
                t[a] = (float)snow.DepthCm;
                t[a + 1] = (float)_lines[slot].SegmentMeters;
                t[a + 2] = fresh;
                t[a + 3] = Of(SnowCondition.Hardpack);
                t[b] = Of(SnowCondition.Icy);
                t[b + 1] = Of(SnowCondition.Slush);
                t[b + 2] = Of(SnowCondition.ThinCover);
                t[b + 3] = moguls;
                var color = ViewColor(snow);
                for (int k = 0; k < 4; k++) t[c + k] = color[k];
                t[d] = (float)_lines[slot].WidthMeters / 2f;
            }

            _table.Moving = true;
        }

        // ---- Grooming ----

        /// <summary>
        /// Lays fresh corduroy where a groomer drove, from one place of its route to another. The trace stays until
        /// <see cref="ClearTrace()"/>; by then the segments themselves are groomed.
        /// </summary>
        public void Trace(IReadOnlyList<MapPoint> route, double fromMeters, double toMeters, double widthMeters)
        {
            if (route == null || route.Count < 2 || !(toMeters > fromMeters) || traceMaterial == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            _swathPoints.Clear();
            _swathTriangles.Clear();
            double start = 0.0, scale = 2.0 / MapMeters, half = widthMeters / 2.0;
            for (int i = 0; i + 1 < route.Count && start < toMeters; i++)
            {
                double length = TrailLine.Distance(route[i], route[i + 1]), end = start + length;
                if (length > 0.0 && end > fromMeters) Swath(route[i], route[i + 1], length, Math.Max(0.0, fromMeters - start), Math.Min(length, toMeters - start), half, scale);
                start = end;
            }

            if (_swathPoints.Count == 0) return;
            if (_trace == null)
            {
                _trace = new RenderTexture(TraceSize, TraceSize, GraphicsFormat.R8_UNorm, GraphicsFormat.None)
                {
                    name = "Grooming Trace", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                };
                _trace.Create();
                ClearTrace();
            }

            if (_swath == null) _swath = new Mesh { name = "Swath", hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            _swath.Clear();
            _swath.SetVertices(_swathPoints);
            _swath.SetTriangles(_swathTriangles, 0, false);
            _commands.Clear();
            _commands.SetRenderTarget(_trace);
            _commands.SetGlobalFloat(MarkId, 1f);
            _commands.DrawMesh(_swath, Matrix4x4.identity, traceMaterial, 0, 0);
            Graphics.ExecuteCommandBuffer(_commands);
            if (_hasTrace) return;
            _hasTrace = true;
            Bind();
        }

        /// <summary>The same for a straight step between two places, as a groomer makes in a frame.</summary>
        public void Trace(MapPoint from, MapPoint to, double widthMeters)
        {
            _step[0] = from;
            _step[1] = to;
            Trace(_step, 0.0, TrailLine.Distance(from, to), widthMeters);
        }

        // One straight piece, reaching a little into its neighbors so bends show no gaps.
        void Swath(MapPoint a, MapPoint b, double length, double from, double to, double half, double scale)
        {
            double ue = (b.East - a.East) / length, un = (b.North - a.North) / length;
            from -= 0.3 * half;
            to += 0.3 * half;
            int v = _swathPoints.Count;
            for (int k = 0; k < 4; k++)
            {
                double along = k < 2 ? from : to, side = k == 0 || k == 3 ? -half : half;
                _swathPoints.Add(new Vector3((float)((a.East + ue * along + un * side) * scale - 1.0), (float)((a.North + un * along - ue * side) * scale - 1.0), 0f));
            }

            for (int k = 1; k < 3; k++)
            {
                _swathTriangles.Add(v);
                _swathTriangles.Add(v + k);
                _swathTriangles.Add(v + k + 1);
            }
        }

        /// <summary>Forgets the trace: a new day.</summary>
        public void ClearTrace()
        {
            if (_trace == null) return;
            _commands ??= new CommandBuffer { name = "Grooming Trace" };
            _commands.Clear();
            _commands.SetRenderTarget(_trace);
            _commands.ClearRenderTarget(false, true, Color.clear);
            Graphics.ExecuteCommandBuffer(_commands);
            _hasTrace = false;
            Bind();
        }

        // ---- To the shaders ----

        void OnEnable() => Bind();

        void Bind()
        {
            if (!isActiveAndEnabled) return;
            bool trails = _lines.Count > 0 && _table.Texture != null, natural = _natural.Texture != null, depth = _view == SnowMapView.Depth && natural;
            Shader.SetGlobalVector(SnowId, new Vector4(natural ? 1f : 0f, (float)MapMeters, trails ? 1f : 0f, _map != null ? _map.Size : 1f));
            Shader.SetGlobalVector(TableId, new Vector4(trails ? _table.Texture.width : 1f, trails ? _table.Texture.height : 1f, depth ? 0.72f : 0f, _hasTrace ? 1f : 0f));
            if (natural) Shader.SetGlobalTexture(DepthId, _natural.Texture);
            if (_trace != null) Shader.SetGlobalTexture(TraceId, _trace);
            if (trails)
            {
                Shader.SetGlobalTexture(TrailsId, _trails);
                Shader.SetGlobalTexture(SegmentsId, _table.Texture);
            }

            if (!depth) return;
            if (_ramp == null) _ramp = SnowStyle.CreateDepthRamp();
            Shader.SetGlobalTexture(RampId, _ramp);
            Shader.SetGlobalVector(DepthTopId, new Vector4(SnowStyle.DeepCm, 0f, 0f, 0f));
        }

        // The shaders go back to the clear winter day they draw without a winter.
        void OnDisable()
        {
            Shader.SetGlobalVector(SnowId, Vector4.zero);
            Shader.SetGlobalVector(TableId, Vector4.zero);
        }

        void OnDestroy()
        {
            Discard(_natural.Texture);
            Discard(_table.Texture);
            Discard(_trails);
            Discard(_ramp);
            Discard(_swath);
            if (_trace != null) _trace.Release();
            Discard(_trace);
            _commands?.Release();
        }

        static Texture2D NewTexture(string name, int width, int height, TextureFormat format, FilterMode filter) =>
            new Texture2D(width, height, format, mipChain: false, linear: true) { name = name, filterMode = filter, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };

        internal static void Discard(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }
    }
}
