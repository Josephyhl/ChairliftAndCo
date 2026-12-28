using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Draws facility footprints on the ground (Step 7.1): the placed ones and the one under the pointer. Each shows its
    /// outline draped on the terrain in its kind's color, the entrance as a bold bar with an arrow pointing out, and the
    /// approach as a thinner outline in front of it. The footprint under the pointer is faint, red when it would leave the
    /// map, and draws its way to the base as a thin line. Code-built line renderers, no colliders.
    /// </summary>
    public sealed class FacilityFootprintView
    {
        public const float OutlineLiftMeters = 0.5f;
        public const float PreviewAlpha = 0.6f;

        /// <summary>Points along the way to the base are at most this far apart.</summary>
        public const double AccessStepMeters = 4.0;

        public static readonly Color LodgeColor = new Color(0.86f, 0.46f, 0.16f, 1f);
        public static readonly Color TicketColor = new Color(0.96f, 0.78f, 0.12f, 1f);
        public static readonly Color RentalColor = new Color(0.52f, 0.36f, 0.90f, 1f);
        public static readonly Color RestaurantColor = new Color(0.90f, 0.40f, 0.68f, 1f); // pink, clear of the error red
        public static readonly Color ParkingColor = new Color(0.36f, 0.48f, 0.62f, 1f);
        public static readonly Color EntranceColor = new Color(0.97f, 0.97f, 0.97f, 1f);
        public static readonly Color AccessColor = new Color(0.10f, 0.78f, 0.88f, 1f);
        public static readonly Color ErrorColor = new Color(0.95f, 0.22f, 0.18f, 1f);

        /// <summary>Walking paths (Step 7.3): packed, slightly brown snow.</summary>
        public static readonly Color PathColor = new Color(0.74f, 0.66f, 0.56f, 1f);

        public const double PathStepMeters = 3.0;

        public static Color KindColor(FacilityKind kind) => kind switch
        {
            FacilityKind.Lodge => LodgeColor,
            FacilityKind.TicketOffice => TicketColor,
            FacilityKind.RentalShop => RentalColor,
            FacilityKind.Restaurant => RestaurantColor,
            _ => ParkingColor,
        };

        static readonly int ColorId = Shader.PropertyToID("_Color");

        sealed class FootprintVisual
        {
            public GameObject Root;
            public LineRenderer Outline;
            public LineRenderer Approach;
            public LineRenderer Entrance;
            public LineRenderer Arrow;
        }

        readonly Material _material;
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
        readonly List<Vector3> _buffer = new List<Vector3>();
        readonly FootprintVisual _candidate;
        readonly LineRenderer _access;
        readonly List<FootprintVisual> _placed = new List<FootprintVisual>();
        readonly List<LineRenderer> _paths = new List<LineRenderer>();
        GameObject _pathRoot;

        public FacilityFootprintView(Transform parent, Material material)
        {
            _material = material;
            Root = new GameObject("Facility footprints") { hideFlags = HideFlags.DontSave };
            Root.transform.SetParent(parent, false);
            _candidate = CreateFootprint("Candidate");
            _access = CreateLine(Root.transform, "Way to the base");
            _candidate.Root.SetActive(false);
            _access.gameObject.SetActive(false);
        }

        public GameObject Root { get; }

        public LineRenderer CandidateOutline => _candidate.Outline;
        public LineRenderer CandidateApproach => _candidate.Approach;
        public LineRenderer CandidateEntrance => _candidate.Entrance;
        public LineRenderer CandidateArrow => _candidate.Arrow;
        public bool CandidateShown => _candidate.Root.activeSelf;

        /// <summary>The line from the candidate's approach to the base; inactive when there is no candidate or no base.</summary>
        public LineRenderer AccessLine => _access;

        /// <summary>The candidate outline's color as last drawn.</summary>
        public Color CandidateColor { get; private set; }

        /// <summary>How many placed footprints are drawn.</summary>
        public int PlacedShown
        {
            get
            {
                int n = 0;
                foreach (var v in _placed)
                    if (v.Root.activeSelf)
                        n++;
                return n;
            }
        }

        public LineRenderer PlacedOutline(int i) => _placed[i].Outline;

        /// <summary>How many walking paths are drawn.</summary>
        public int PathsShown
        {
            get
            {
                int n = 0;
                foreach (var p in _paths) if (p.gameObject.activeSelf) n++;
                return n;
            }
        }

        public LineRenderer PathLine(int i) => _paths[i];
        public LineRenderer PlacedEntrance(int i) => _placed[i].Entrance;

        /// <summary>Draws the candidate footprint (null hides it), red when <paramref name="valid"/> is false, and its way to the base.</summary>
        public void ShowCandidate(FacilityFootprint? footprint, bool valid, FacilityAccessReport access, TerrainQuery query, Camera camera)
        {
            bool show = footprint.HasValue && query != null && camera != null && _material != null;
            if (_candidate.Root.activeSelf != show) _candidate.Root.SetActive(show);
            bool way = show && valid && access != null && access.HasTarget;
            if (_access.gameObject.activeSelf != way) _access.gameObject.SetActive(way);
            if (!show) return;

            var f = footprint.Value;
            var frame = query.Field.Frame;
            float width = Width(camera, Ground(frame, query, f.Center));
            var color = valid ? KindColor(f.Kind) : ErrorColor;
            color.a = PreviewAlpha;
            CandidateColor = color;
            Draw(_candidate, f, color, frame, query, width);
            if (!way) return;

            _buffer.Clear();
            var a = f.ApproachPoint;
            var b = access.Target.Value;
            double len = System.Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));
            int steps = Mathf.Clamp(Mathf.CeilToInt((float)(len / AccessStepMeters)), 1, 512);
            for (int k = 0; k <= steps; k++)
                _buffer.Add(Ground(frame, query, new MapPoint(a.East + (b.East - a.East) * k / steps, a.North + (b.North - a.North) * k / steps)) + Vector3.up * (OutlineLiftMeters + 0.5f));
            _access.loop = false;
            _access.positionCount = _buffer.Count;
            _access.SetPositions(_buffer.ToArray());
            _access.widthMultiplier = width * 0.6f;
            var accessColor = access.FacesTarget ? AccessColor : new Color(1f, 0.72f, 0.05f, 1f);
            accessColor.a = PreviewAlpha;
            Tint(_access, accessColor);
        }

        /// <summary>Draws every placed footprint (one visual each, reused).</summary>
        public void ShowPlaced(IReadOnlyList<FacilitySite> sites, TerrainQuery query, Camera camera)
        {
            int count = sites != null && query != null && camera != null && _material != null ? sites.Count : 0;
            while (_placed.Count < count) _placed.Add(CreateFootprint("Placed " + _placed.Count));
            for (int i = 0; i < _placed.Count; i++)
            {
                bool show = i < count;
                if (_placed[i].Root.activeSelf != show) _placed[i].Root.SetActive(show);
                if (!show) continue;
                var f = sites[i].Footprint;
                var frame = query.Field.Frame;
                _placed[i].Root.name = sites[i].Name;
                Draw(_placed[i], f, KindColor(f.Kind), frame, query, Width(camera, Ground(frame, query, f.Center)));
            }
        }

        /// <summary>Draws the walking paths of the built facilities (Step 7.3), draped on the snow.</summary>
        public void ShowPaths(IReadOnlyList<FacilityPath> paths, TerrainQuery query, Camera camera)
        {
            int count = paths != null && query != null && camera != null && _material != null ? paths.Count : 0;
            if (_pathRoot == null && count > 0)
            {
                _pathRoot = new GameObject("Walking paths") { hideFlags = HideFlags.DontSave };
                _pathRoot.transform.SetParent(Root.transform, false);
            }

            while (_paths.Count < count) _paths.Add(CreateLine(_pathRoot.transform, "Path " + _paths.Count));
            for (int i = 0; i < _paths.Count; i++)
            {
                bool show = i < count;
                var line = _paths[i];
                if (line.gameObject.activeSelf != show) line.gameObject.SetActive(show);
                if (!show) continue;
                var p = paths[i];
                var frame = query.Field.Frame;
                _buffer.Clear();
                var a = p.From;
                var b = p.To;
                int steps = Mathf.Clamp(Mathf.CeilToInt((float)(p.LengthMeters / PathStepMeters)), 1, 256);
                for (int k = 0; k <= steps; k++)
                    _buffer.Add(Ground(frame, query, new MapPoint(a.East + (b.East - a.East) * k / steps, a.North + (b.North - a.North) * k / steps)) + Vector3.up * (OutlineLiftMeters * 0.6f));
                line.name = "Path to " + p.ToName;
                line.loop = false;
                line.positionCount = _buffer.Count;
                line.SetPositions(_buffer.ToArray());
                line.widthMultiplier = Mathf.Max(2.0f, Width(camera, Ground(frame, query, a)) * 1.5f);
                Tint(line, PathColor);
            }
        }

        void Draw(FootprintVisual v, FacilityFootprint f, Color color, MapFrame frame, TerrainQuery query, float width)
        {
            Outline(v.Outline, f.Body, color, frame, query, width);
            var thin = color;
            thin.a *= 0.75f;
            Outline(v.Approach, f.Approach, thin, frame, query, width * 0.5f);

            var lift = Vector3.up * (OutlineLiftMeters + 0.1f);
            var left = Ground(frame, query, f.EntranceEnd(-1)) + lift;
            var right = Ground(frame, query, f.EntranceEnd(1)) + lift;
            var entranceColor = EntranceColor;
            entranceColor.a = color.a;
            v.Entrance.positionCount = 2;
            v.Entrance.SetPosition(0, left);
            v.Entrance.SetPosition(1, right);
            v.Entrance.widthMultiplier = width * 2.2f;
            Tint(v.Entrance, entranceColor);

            // Arrow: from the entrance out across the approach.
            var door = Ground(frame, query, f.Entrance) + lift;
            var tip = Ground(frame, query, f.ApproachPoint) + lift;
            var dir = tip - door;
            float reach = dir.magnitude;
            var unit = reach > 1e-4f ? dir / reach : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, unit) * (float)(f.Spec.EntranceWidthMeters * 0.35);
            var back = tip - unit * Mathf.Min(reach * 0.45f, (float)f.Spec.EntranceWidthMeters * 0.6f);
            v.Arrow.positionCount = 5;
            v.Arrow.SetPositions(new[] { door, tip, back + side, tip, back - side });
            v.Arrow.widthMultiplier = width;
            Tint(v.Arrow, entranceColor);
        }

        void Outline(LineRenderer line, OrientedRect rect, Color color, MapFrame frame, TerrainQuery query, float width)
        {
            // Draped on the ground: each edge sampled every 2 m.
            _buffer.Clear();
            for (int e = 0; e < 4; e++)
            {
                var p = rect.Corner(e);
                var q = rect.Corner((e + 1) % 4);
                double len = System.Math.Sqrt((q.East - p.East) * (q.East - p.East) + (q.North - p.North) * (q.North - p.North));
                int steps = Mathf.Max(1, Mathf.CeilToInt((float)(len / 2.0)));
                for (int k = 0; k < steps; k++)
                    _buffer.Add(Ground(frame, query, new MapPoint(p.East + (q.East - p.East) * k / steps, p.North + (q.North - p.North) * k / steps)) + Vector3.up * OutlineLiftMeters);
            }

            line.loop = true;
            line.positionCount = _buffer.Count;
            line.SetPositions(_buffer.ToArray());
            line.widthMultiplier = width;
            Tint(line, color);
        }

        static float Width(Camera camera, Vector3 at) => Mathf.Clamp(Vector3.Distance(camera.transform.position, at) * 0.004f, 0.5f, 16f);

        static MapPoint Clamp(MapFrame frame, MapPoint p) =>
            new MapPoint(System.Math.Max(0.0, System.Math.Min(frame.SizeMeters, p.East)), System.Math.Max(0.0, System.Math.Min(frame.SizeMeters, p.North)));

        static Vector3 Ground(MapFrame frame, TerrainQuery query, MapPoint p)
        {
            var c = Clamp(frame, p);
            var w = frame.MapToWorld(c, query.HeightAt(c));
            return new Vector3((float)w.X, (float)w.Y, (float)w.Z);
        }

        void Tint(Renderer renderer, Color color)
        {
            _properties.SetColor(ColorId, color);
            renderer.SetPropertyBlock(_properties);
        }

        FootprintVisual CreateFootprint(string name)
        {
            var root = new GameObject(name) { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(Root.transform, false);
            return new FootprintVisual
            {
                Root = root,
                Outline = CreateLine(root.transform, "Outline"),
                Approach = CreateLine(root.transform, "Approach"),
                Entrance = CreateLine(root.transform, "Entrance"),
                Arrow = CreateLine(root.transform, "Way in"),
            };
        }

        LineRenderer CreateLine(Transform parent, string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = _material;
            line.alignment = LineAlignment.View;
            line.numCornerVertices = 2;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            return line;
        }

        public void Destroy()
        {
            if (Root == null) return;
            if (Application.isPlaying) Object.Destroy(Root);
            else Object.DestroyImmediate(Root);
        }
    }
}
