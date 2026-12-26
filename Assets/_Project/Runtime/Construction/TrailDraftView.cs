using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Temporary preview of a <see cref="TrailDraft"/> (Step 3.2): straight segments between control points,
    /// laid on the terrain every few meters, and a ring at each control point (start green, the point under
    /// the pointer or being dragged orange). Smoothing (3.3) and the width ribbon (3.5) replace the line later.
    /// No colliders; it never intercepts picking.
    /// </summary>
    public sealed class TrailDraftView
    {
        /// <summary>Spacing of the preview line's terrain samples, meters (one terrain sample).</summary>
        public const double SampleSpacingMeters = 4.0;

        /// <summary>Height of the preview line above the surface, meters.</summary>
        public const float LiftMeters = 0.4f;

        public static readonly Color LineColor = new Color(0.12f, 0.50f, 0.95f, 0.95f);
        public static readonly Color PointColor = new Color(0.12f, 0.50f, 0.95f, 1f);
        public static readonly Color StartColor = new Color(0.25f, 0.75f, 0.35f, 1f);
        public static readonly Color ActiveColor = new Color(1f, 0.62f, 0.10f, 1f);

        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly Material _material;
        readonly Mesh _ring;
        readonly LineRenderer _line;
        readonly List<GameObject> _pointObjects = new List<GameObject>();
        readonly List<Vector3> _pointPositions = new List<Vector3>();
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
        Vector3[] _linePositions = new Vector3[64];
        int _builtVersion = -1;
        TrailDraft _builtDraft;

        public TrailDraftView(Transform parent, Material material)
        {
            _material = material;
            _ring = PickMarkers.CreateRing(0.55f, 1f, 32);
            Root = new GameObject("Trail draft preview") { hideFlags = HideFlags.DontSave };
            Root.transform.SetParent(parent, false);

            var lineObject = new GameObject("Centerline") { hideFlags = HideFlags.DontSave };
            lineObject.transform.SetParent(Root.transform, false);
            _line = lineObject.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.sharedMaterial = material;
            _line.alignment = LineAlignment.View;
            _line.numCornerVertices = 2;
            _line.numCapVertices = 2;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.positionCount = 0;
            _properties.SetColor(ColorId, LineColor);
            _line.SetPropertyBlock(_properties);
        }

        public GameObject Root { get; }
        public LineRenderer Line => _line;

        /// <summary>Control point rings currently shown (index = control point).</summary>
        public IReadOnlyList<GameObject> PointObjects => _pointObjects;

        /// <summary>World positions of the control points as last built.</summary>
        public IReadOnlyList<Vector3> PointPositions => _pointPositions;

        /// <summary>Rebuilds the line and rings if the draft changed, then sizes and colors them for the camera.</summary>
        public void Update(TrailDraft draft, TerrainQuery query, Camera camera, int activePoint, bool visible)
        {
            bool show = visible && draft != null && query != null && camera != null && _material != null && !draft.IsEmpty;
            if (Root.activeSelf != show) Root.SetActive(show);
            if (!show) return;

            if (!ReferenceEquals(draft, _builtDraft) || draft.Version != _builtVersion) Rebuild(draft, query);

            float nearest = float.MaxValue;
            var cameraPosition = camera.transform.position;
            for (int i = 0; i < _pointPositions.Count; i++) nearest = Mathf.Min(nearest, Vector3.Distance(cameraPosition, _pointPositions[i]));
            _line.widthMultiplier = Mathf.Clamp(nearest * 0.004f, 0.5f, 16f);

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

        void Rebuild(TrailDraft draft, TerrainQuery query)
        {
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

            int count = 0;
            if (points.Count > 0) Append(ref count, Surface(frame, query, points[0]));
            for (int i = 1; i < points.Count; i++)
            {
                var a = points[i - 1];
                var b = points[i];
                double de = b.East - a.East, dn = b.North - a.North;
                int steps = System.Math.Max(1, (int)System.Math.Ceiling(System.Math.Sqrt(de * de + dn * dn) / SampleSpacingMeters));
                for (int s = 1; s <= steps; s++)
                {
                    double f = (double)s / steps;
                    Append(ref count, Surface(frame, query, new MapPoint(a.East + de * f, a.North + dn * f)));
                }
            }

            _line.positionCount = count;
            _line.SetPositions(_linePositions);
        }

        void Append(ref int count, Vector3 position)
        {
            if (count == _linePositions.Length) System.Array.Resize(ref _linePositions, _linePositions.Length * 2);
            _linePositions[count++] = position;
        }

        static Vector3 Surface(MapFrame frame, TerrainQuery query, MapPoint point)
        {
            var world = frame.MapToWorld(point, query.HeightAt(point));
            return new Vector3((float)world.X, (float)world.Y + LiftMeters, (float)world.Z);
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
            Destroy(Root);
            Destroy(_ring);
        }

        static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
