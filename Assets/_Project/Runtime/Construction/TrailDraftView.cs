using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Preview of a <see cref="TrailDraft"/>: the groomed trail surface draped on the terrain (Step 3.5,
    /// cool-tinted while it is a draft), both edges of its corridor (3.4) and a faint centerline (the
    /// smoothed path, 3.3) just above it; red over the stretches where the corridor intersects itself; amber
    /// along the centerline where it climbs for a sustained stretch (3.7); the centerline in the difficulty
    /// color and the trail sign at the top (3.8; a named panel since 3.9); a
    /// ring at each control point (start green, the point under the pointer or being dragged orange). No
    /// colliders; it never intercepts picking.
    /// </summary>
    public sealed class TrailDraftView
    {
        /// <summary>Height of the preview lines above the surface, meters.</summary>
        public const float LiftMeters = 0.4f;

        public static readonly Color EdgeColor = new Color(0.12f, 0.50f, 0.95f, 0.95f);
        public static readonly Color CenterColor = new Color(0.12f, 0.50f, 0.95f, 0.45f);

        /// <summary>Tint of the trail surface while it is a draft (cool, so it reads as not yet built).</summary>
        public static readonly Color DraftTint = new Color(0.86f, 0.92f, 1f, 1f);

        public const string RibbonShaderName = "ChairliftCo/Trail Ribbon";
        public static readonly Color ProblemColor = new Color(0.95f, 0.22f, 0.18f, 1f);
        public static readonly Color UphillColor = new Color(1f, 0.72f, 0.05f, 1f);
        public static readonly Color PointColor = new Color(0.12f, 0.50f, 0.95f, 1f);
        public static readonly Color StartColor = new Color(0.25f, 0.75f, 0.35f, 1f);
        public static readonly Color ActiveColor = new Color(1f, 0.62f, 0.10f, 1f);

        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly Material _material;
        readonly TrailSigns _signs;
        GameObject _sign;
        DifficultyLevel _signLevel;
        Vector3 _signPosition;
        float _signYaw;
        DifficultyLevel? _centerLevel;
        readonly Material _ribbonMaterial;
        readonly bool _ownsRibbonMaterial;
        TrailRibbonMesh _ribbon;
        readonly Mesh _ring;
        readonly LineRenderer _center;
        readonly LineRenderer _left;
        readonly LineRenderer _right;
        readonly List<LineRenderer> _problemLines = new List<LineRenderer>();
        readonly List<LineRenderer> _uphillLines = new List<LineRenderer>();
        int _activeUphillLines;
        readonly List<GameObject> _pointObjects = new List<GameObject>();
        readonly List<Vector3> _pointPositions = new List<Vector3>();
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
        Vector3[] _buffer = new Vector3[64];
        int _activeProblemLines;
        int _builtVersion = -1;
        TrailDraft _builtDraft;

        public TrailDraftView(Transform parent, Material material, Material ribbonMaterial = null, Material signTextMaterial = null)
        {
            _material = material;
            _signs = new TrailSigns(null, signTextMaterial);
            _ribbonMaterial = ribbonMaterial;
            if (_ribbonMaterial == null)
            {
                var shader = Shader.Find(RibbonShaderName);
                if (shader != null)
                {
                    _ribbonMaterial = new Material(shader) { name = "Trail Ribbon (runtime)", hideFlags = HideFlags.DontSave };
                    _ownsRibbonMaterial = true;
                }
            }

            _ring = PickMarkers.CreateRing(0.55f, 1f, 32);
            Root = new GameObject("Trail draft preview") { hideFlags = HideFlags.DontSave };
            Root.transform.SetParent(parent, false);
            _center = CreateLine("Centerline", CenterColor);
            _left = CreateLine("Left edge", EdgeColor);
            _right = CreateLine("Right edge", EdgeColor);
        }

        public GameObject Root { get; }

        /// <summary>The difficulty sign at the draft's top; null until a two-point draft is rated.</summary>
        public GameObject Sign => _sign;

        /// <summary>Sign maker of the draft's sign (to read what it shows).</summary>
        public TrailSigns Signs => _signs;

        /// <summary>Name shown on the draft's sign (the name the trail will get).</summary>
        public string SignLabel { get; set; } = "";

        /// <summary>Level the sign and centerline show; null without a rating.</summary>
        public DifficultyLevel? ShownLevel => _centerLevel;

        /// <summary>Material of the trail surface (the given one, or one made from the shader); may be null.</summary>
        public Material RibbonMaterial => _ribbonMaterial;

        /// <summary>The draped trail surface; null until the first draft is shown, or without a material.</summary>
        public TrailRibbonMesh Ribbon => _ribbon;

        /// <summary>The centerline (the smoothed path).</summary>
        public LineRenderer Line => _center;
        public LineRenderer LeftEdge => _left;
        public LineRenderer RightEdge => _right;

        /// <summary>Red lines over self-intersecting stretches (two per range: left and right edge).</summary>
        public int ActiveProblemLines => _activeProblemLines;
        public LineRenderer ProblemLine(int index) => _problemLines[index];

        /// <summary>Amber centerline stretches where the trail climbs (one per uphill stretch).</summary>
        public int ActiveUphillLines => _activeUphillLines;
        public LineRenderer UphillLine(int index) => _uphillLines[index];

        /// <summary>Control point rings currently shown (index = control point).</summary>
        public IReadOnlyList<GameObject> PointObjects => _pointObjects;

        /// <summary>World positions of the control points as last built.</summary>
        public IReadOnlyList<Vector3> PointPositions => _pointPositions;

        /// <summary>Rebuilds the lines and rings if the draft changed, then sizes and colors them for the camera.</summary>
        public void Update(TrailDraft draft, TrailPath path, TrailCorridor corridor, TrailRibbon ribbon, TrailMetrics metrics, DifficultyRating? rating, TerrainQuery query, Camera camera, int activePoint, bool visible)
        {
            bool show = visible && draft != null && path != null && corridor != null && query != null && camera != null && _material != null && !draft.IsEmpty;
            if (Root.activeSelf != show) Root.SetActive(show);
            if (!show) return;

            if (!ReferenceEquals(draft, _builtDraft) || draft.Version != _builtVersion) Rebuild(draft, path, corridor, ribbon, metrics, rating, query);
            if (_sign != null && _sign.activeSelf && _signs.LabelOf(_sign) != (SignLabel ?? "")) _signs.Place(_sign, _signLevel, SignLabel, _signPosition, _signYaw);

            float nearest = float.MaxValue;
            var cameraPosition = camera.transform.position;
            for (int i = 0; i < _pointPositions.Count; i++) nearest = Mathf.Min(nearest, Vector3.Distance(cameraPosition, _pointPositions[i]));
            float width = Mathf.Clamp(nearest * 0.004f, 0.5f, 16f);
            _left.widthMultiplier = width;
            _right.widthMultiplier = width;
            _center.widthMultiplier = width * 0.4f;
            for (int i = 0; i < _activeProblemLines; i++) _problemLines[i].widthMultiplier = width * 1.6f;
            for (int i = 0; i < _activeUphillLines; i++) _uphillLines[i].widthMultiplier = width * 1.4f;

            for (int i = 0; i < _pointPositions.Count; i++)
            {
                var position = _pointPositions[i];
                float radius = Mathf.Max(PickMarkers.MinRadiusMeters, Vector3.Distance(cameraPosition, position) * PickMarkers.RadiusPerMeterOfDistance) * 0.8f;
                var t = _pointObjects[i].transform;
                t.position = position;
                t.localScale = new Vector3(radius, radius, radius);
                var color = i == activePoint ? ActiveColor : i == 0 ? StartColor : PointColor;
                _properties.SetColor(ColorId, color);
                _pointObjects[i].GetComponent<MeshRenderer>().SetPropertyBlock(_properties);
            }
        }

        void Rebuild(TrailDraft draft, TrailPath path, TrailCorridor corridor, TrailRibbon ribbon, TrailMetrics metrics, DifficultyRating? rating, TerrainQuery query)
        {
            // Difficulty: centerline color and the sign at the top.
            DifficultyLevel? level = rating.HasValue ? rating.Value.Level : (DifficultyLevel?)null;
            if (level != _centerLevel)
            {
                var color = level.HasValue ? TrailSigns.ColorOf(level.Value) : CenterColor;
                if (level == DifficultyLevel.Black || level == DifficultyLevel.DoubleBlack) color = new Color(0.08f, 0.08f, 0.10f);
                color.a = level.HasValue ? 0.9f : CenterColor.a;
                _properties.SetColor(ColorId, color);
                _center.SetPropertyBlock(_properties);
                _centerLevel = level;
            }

            if (level.HasValue && TrailSigns.TryPlacement(path, corridor, query, out var signPosition, out float signYaw) && _signs.Material != null)
            {
                if (_sign == null) _sign = _signs.Create(Root.transform, "Trail sign");
                if (!_sign.activeSelf) _sign.SetActive(true);
                _signLevel = level.Value;
                _signPosition = signPosition;
                _signYaw = signYaw;
                _signs.Place(_sign, level.Value, SignLabel, signPosition, signYaw);
            }
            else if (_sign != null && _sign.activeSelf)
            {
                _sign.SetActive(false);
            }

            if (ribbon != null && _ribbonMaterial != null)
            {
                if (_ribbon == null)
                {
                    _ribbon = new TrailRibbonMesh(Root.transform, _ribbonMaterial);
                    _ribbon.SetTint(DraftTint);
                }

                _ribbon.Apply(ribbon, corridor.WidthMeters);
            }

            _builtDraft = draft;
            _builtVersion = draft.Version;
            var points = draft.Points;
            var frame = query.Field.Frame;

            _pointPositions.Clear();
            for (int i = 0; i < points.Count; i++) _pointPositions.Add(Surface(frame, query, points[i]));
            while (_pointObjects.Count < points.Count) _pointObjects.Add(CreatePoint(_pointObjects.Count));
            for (int i = 0; i < _pointObjects.Count; i++)
            {
                bool active = i < points.Count;
                if (_pointObjects[i].activeSelf != active) _pointObjects[i].SetActive(active);
            }

            SetLine(_center, path.Points, 0, path.Points.Count - 1, frame, query);
            SetLine(_left, corridor.Left, 0, corridor.Left.Count - 1, frame, query);
            SetLine(_right, corridor.Right, 0, corridor.Right.Count - 1, frame, query);

            // Red over each problem range, one sample wider on each side so short ranges stay visible.
            int needed = 2 * corridor.ProblemRangeCount;
            while (_problemLines.Count < needed) _problemLines.Add(CreateLine($"Problem {_problemLines.Count}", ProblemColor));
            int last = corridor.Left.Count - 1;
            for (int r = 0; r < corridor.ProblemRangeCount; r++)
            {
                int from = Mathf.Max(0, corridor.ProblemRangeStart(r) - 1);
                int to = Mathf.Min(last, corridor.ProblemRangeEnd(r) + 1);
                SetLine(_problemLines[2 * r], corridor.Left, from, to, frame, query, 0.15f);
                SetLine(_problemLines[2 * r + 1], corridor.Right, from, to, frame, query, 0.15f);
            }

            for (int i = 0; i < _problemLines.Count; i++)
            {
                bool active = i < needed;
                if (_problemLines[i].gameObject.activeSelf != active) _problemLines[i].gameObject.SetActive(active);
            }

            _activeProblemLines = needed;

            int uphill = metrics != null && metrics.IsValid ? metrics.UphillStretchCount : 0;
            while (_uphillLines.Count < uphill) _uphillLines.Add(CreateLine($"Uphill {_uphillLines.Count}", UphillColor));
            for (int u = 0; u < uphill; u++)
                SetLine(_uphillLines[u], path.Points, metrics.UphillStretchStart(u), metrics.UphillStretchEnd(u), frame, query, 0.1f);
            for (int i = 0; i < _uphillLines.Count; i++)
            {
                bool active = i < uphill;
                if (_uphillLines[i].gameObject.activeSelf != active) _uphillLines[i].gameObject.SetActive(active);
            }

            _activeUphillLines = uphill;
        }

        void SetLine(LineRenderer line, IReadOnlyList<MapPoint> points, int from, int to, MapFrame frame, TerrainQuery query, float extraLift = 0f)
        {
            int count = Mathf.Max(0, to - from + 1);
            if (_buffer.Length < count) System.Array.Resize(ref _buffer, Mathf.NextPowerOfTwo(count));
            for (int i = 0; i < count; i++)
            {
                var p = Surface(frame, query, points[from + i]);
                p.y += extraLift;
                _buffer[i] = p;
            }

            line.positionCount = count;
            line.SetPositions(_buffer);
        }

        static Vector3 Surface(MapFrame frame, TerrainQuery query, MapPoint point)
        {
            var world = frame.MapToWorld(point, query.HeightAt(point));
            return new Vector3((float)world.X, (float)world.Y + LiftMeters, (float)world.Z);
        }

        LineRenderer CreateLine(string name, Color color)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(Root.transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = _material;
            line.alignment = LineAlignment.View;
            line.numCornerVertices = 2;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            _properties.SetColor(ColorId, color);
            line.SetPropertyBlock(_properties);
            return line;
        }

        GameObject CreatePoint(int index)
        {
            var go = new GameObject($"Control point {index}") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(Root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _ring;
            var meshRenderer = go.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            return go;
        }

        public void Destroy()
        {
            _ribbon?.Destroy();
            _ribbon = null;
            _signs.Destroy();
            Destroy(Root);
            Destroy(_ring);
            if (_ownsRibbonMaterial) Destroy(_ribbonMaterial);
        }

        static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
