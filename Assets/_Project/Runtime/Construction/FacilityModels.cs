using System.Collections.Generic;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Runtime.Terrain;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Shows a building on every placed facility footprint, and the one under the pointer while placing (D75, owner A12).
    /// Buildings of a kind share their meshes (<see cref="FacilityMeshes"/>); where the ground is uneven, a parking lot and
    /// what stands around a building get a copy of their own laid on it. A placed facility packs the snow around it and clears the trees it stands on; both come back when it is
    /// removed. Only for show: no colliders, and nothing here is read by placement checks or the simulation.
    /// </summary>
    public sealed class FacilityModels
    {
        /// <summary>Below this share of the screen's height the small things of a building are left out.</summary>
        public const float DetailScreenShare = 0.055f;

        /// <summary>How far a building may stand sunk into rising ground behind it before it is lifted onto a higher foot.</summary>
        public const double SunkMeters = 0.6;

        const double PackedMarginMeters = 5.0, PackedCornerMeters = 8.0, ClearMarginMeters = 2.5;

        /// <summary>Colors a building under the pointer is multiplied with: a touch brighter, or red where it cannot stand.</summary>
        static readonly Color PreviewTint = new Color(1.12f, 1.14f, 1.18f, 1f), ErrorTint = new Color(2.1f, 0.42f, 0.36f, 1f);

        static readonly int TintId = Shader.PropertyToID("_Tint");

        sealed class Building
        {
            public int Id;
            public FacilityKind Kind;
            public GameObject Root;
            public Transform Cars;
            public Transform Smoke;
            public Renderer Yard;
            public readonly List<Renderer> Renderers = new List<Renderer>();
            /// <summary>Copies of shared meshes laid on this building's ground, by the mesh they were made from.</summary>
            public readonly Dictionary<Mesh, Mesh> Own = new Dictionary<Mesh, Mesh>();
            public FacilityFootprint Footprint;
        }

        readonly Transform _parent;
        readonly Material _material;
        readonly TerrainView _terrain;
        readonly ForestView _forest;
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();
        readonly Dictionary<FacilityKind, FacilityMeshes.Parts> _meshes = new Dictionary<FacilityKind, FacilityMeshes.Parts>();
        /// <summary>The points of meshes that are laid on the ground, as built, and room to move them in.</summary>
        readonly Dictionary<Mesh, (Vector3[] rest, Vector3[] moved)> _points = new Dictionary<Mesh, (Vector3[], Vector3[])>();
        readonly Dictionary<int, Mesh> _cars = new Dictionary<int, Mesh>();
        readonly List<Building> _placed = new List<Building>();
        Mesh _puff;
        Building _candidate;
        Color _candidateTint;

        public FacilityModels(Transform parent, Material material, TerrainView terrain, ForestView forest)
        {
            _material = material;
            _terrain = terrain;
            _forest = forest;
            Root = new GameObject("Facilities") { hideFlags = HideFlags.DontSave };
            Root.transform.SetParent(parent, false);
            _parent = Root.transform;
        }

        public GameObject Root { get; }

        /// <summary>Buildings standing for placed footprints.</summary>
        public int PlacedCount => _placed.Count;

        /// <summary>The object of a placed facility's building; null if it has none.</summary>
        public GameObject BuildingOf(FacilitySite site)
        {
            foreach (var b in _placed)
                if (site != null && b.Id == site.Id)
                    return b.Root;
            return null;
        }

        /// <summary>The building under the pointer; null while there is none.</summary>
        public GameObject Candidate => _candidate != null && _candidate.Root.activeSelf ? _candidate.Root : null;

        /// <summary>The name under which a facility packs its snow and clears its trees.</summary>
        public static string ZoneName(FacilitySite site) => "facility " + site.Id;

        /// <summary>
        /// The height a building stands at: the ground at its entrance, raised if the ground under it rises behind the
        /// entrance by more than <see cref="SunkMeters"/>.
        /// </summary>
        public static double LevelOf(FacilityFootprint footprint, TerrainQuery query)
        {
            double highest = double.MinValue;
            for (int i = 0; i <= 4; i++)
            for (int k = 0; k <= 4; k++)
                highest = System.Math.Max(highest, Height(query, footprint.Body.At((i / 4.0 - 0.5) * footprint.Spec.DepthMeters, (k / 4.0 - 0.5) * footprint.Spec.WidthMeters)));
            return System.Math.Max(Height(query, footprint.Entrance), highest - SunkMeters);
        }

        /// <summary>Builds what was placed since the last call and takes away what was removed.</summary>
        public void ShowPlaced(IReadOnlyList<FacilitySite> sites, TerrainQuery query)
        {
            for (int i = _placed.Count - 1; i >= 0; i--)
            {
                bool stands = false;
                foreach (var s in sites) stands |= s.Id == _placed[i].Id;
                if (stands) continue;
                string zone = "facility " + _placed[i].Id;
                _terrain.Groomed?.Remove(zone);
                if (_forest != null) _forest.RemoveClearing(zone);
                Release(_placed[i]);
                _placed.RemoveAt(i);
            }

            foreach (var site in sites)
            {
                if (BuildingOf(site) != null) continue;
                var building = Create(site.Kind, site.Name);
                building.Id = site.Id;
                Stand(building, site.Footprint, query);
                _placed.Add(building);
                Prepare(site);
            }
        }

        /// <summary>Shows a building at the pointer (null hides it), red where it cannot be placed.</summary>
        public void ShowCandidate(FacilityFootprint? footprint, bool valid, TerrainQuery query)
        {
            if (!footprint.HasValue || query == null)
            {
                if (_candidate != null) _candidate.Root.SetActive(false);
                return;
            }

            var f = footprint.Value;
            if (_candidate == null || _candidate.Kind != f.Kind)
            {
                Release(_candidate);
                _candidate = Create(f.Kind, "Under the pointer");
                _candidateTint = default;
            }

            bool shown = _candidate.Root.activeSelf && Same(_candidate.Footprint, f);
            _candidate.Root.SetActive(true);
            if (!shown) Stand(_candidate, f, query);
            var tint = valid ? PreviewTint : ErrorTint;
            if (tint == _candidateTint) return;
            _candidateTint = tint;
            _properties.SetColor(TintId, tint);
            foreach (var r in _candidate.Renderers) r.SetPropertyBlock(_properties);
        }

        /// <summary>Moves the smoke over the chimneys of placed buildings; the time only sets where each puff is.</summary>
        public void Animate(double seconds)
        {
            foreach (var b in _placed)
            {
                if (b.Smoke == null) continue;
                // Puffs rise and grow, lean with a light wind from the west, and thin out at the top.
                var wind = Quaternion.Inverse(b.Root.transform.rotation) * new Vector3(1f, 0f, 0.35f).normalized;
                for (int i = 0; i < b.Smoke.childCount; i++)
                {
                    double turn = seconds / PuffSeconds + (double)i / b.Smoke.childCount;
                    float age = (float)(turn - System.Math.Floor(turn));
                    int which = (int)(System.Math.Floor(turn) % 1000.0) * 31 + i;
                    var puff = b.Smoke.GetChild(i);
                    float sway = 0.35f * age * BuildingKit.Wave(which * 0.7f, 5);
                    puff.localPosition = Vector3.up * (6.4f * age) + wind * (4.2f * age * age + 0.5f * age) + Vector3.Cross(Vector3.up, wind) * sway;
                    puff.localScale = Vector3.one * ((0.50f + 1.55f * Mathf.Sqrt(age)) * (0.8f + 0.4f * BuildingKit.Hash(which, 6)) * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.55f, 1f, age)) * Mathf.Clamp01(age * 12f));
                    puff.localRotation = Quaternion.Euler(0f, 360f * BuildingKit.Hash(which, 7), 40f * age);
                }
            }
        }

        const double PuffSeconds = 8.0;
        const int Puffs = 10;

        public void Destroy()
        {
            Release(_candidate);
            _candidate = null;
            foreach (var b in _placed)
            {
                if (_terrain != null) _terrain.Groomed?.Remove("facility " + b.Id);
                Release(b);
            }

            _placed.Clear();
            foreach (var pair in _meshes.Values)
            {
                Release(pair.Solid);
                Release(pair.Detail);
                Release(pair.Yard);
            }

            _meshes.Clear();
            _points.Clear();
            Release(_puff);
            _puff = null;
            foreach (var car in _cars.Values) Release(car);
            _cars.Clear();
            Release(Root);
        }

        // ---- Buildings ----

        Building Create(FacilityKind kind, string name)
        {
            if (!_meshes.TryGetValue(kind, out var pair)) _meshes[kind] = pair = FacilityMeshes.Create(kind);
            var b = new Building { Kind = kind, Root = new GameObject(name) { hideFlags = HideFlags.DontSave } };
            b.Root.transform.SetParent(_parent, false);
            var solid = Part(b, b.Root.transform, "Building", pair.Solid);
            var detail = Part(b, b.Root.transform, "Details", pair.Detail);
            var near = new List<Renderer> { solid, detail };
            if (pair.Yard != null) near.Add(b.Yard = Part(b, b.Root.transform, "Surroundings", pair.Yard));
            if (kind == FacilityKind.ParkingLot)
            {
                b.Cars = new GameObject("Cars") { hideFlags = HideFlags.DontSave }.transform;
                b.Cars.SetParent(b.Root.transform, false);
                foreach (var (stall, car) in ParkedCars())
                {
                    if (!_cars.TryGetValue(car, out var mesh)) _cars[car] = mesh = FacilityMeshes.CreateCar(car);
                    var part = Part(b, b.Cars, "Car", mesh);
                    part.transform.localPosition = new Vector3(stall.X, 0f, stall.Z);
                    part.transform.localRotation = Quaternion.Euler(0f, stall.Yaw, 0f);
                }

                return b; // cars and the lot itself read from afar: everything stays
            }

            if (pair.Smoke.HasValue)
            {
                b.Smoke = new GameObject("Smoke") { hideFlags = HideFlags.DontSave }.transform;
                b.Smoke.SetParent(b.Root.transform, false);
                b.Smoke.localPosition = pair.Smoke.Value;
                if (_puff == null) _puff = FacilityMeshes.CreatePuff();
                for (int i = 0; i < Puffs; i++)
                {
                    var puff = Part(b, b.Smoke, "Puff", _puff);
                    puff.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    puff.transform.localScale = Vector3.zero;
                    near.Add(puff);
                }
            }

            var group = b.Root.AddComponent<LODGroup>();
            group.SetLODs(new[] { new LOD(DetailScreenShare, near.ToArray()), new LOD(0.0005f, new Renderer[] { solid }) });
            group.RecalculateBounds();
            return b;
        }

        /// <summary>
        /// Cars standing in the lot until parking is simulated (Step 7.7): about a quarter of the places, fuller toward the
        /// gate and in loose groups, always the same ones.
        /// </summary>
        static IEnumerable<(FacilityMeshes.Stall stall, int car)> ParkedCars()
        {
            var stalls = FacilityMeshes.Stalls();
            for (int i = 0; i < stalls.Count; i++)
            {
                float x = stalls[i].X, z = stalls[i].Z;
                float share = 0.33f + 0.0042f * z - 0.0022f * Mathf.Abs(x) + 0.26f * BuildingKit.Wave(x * 0.19f, z * 0.11f, 76);
                if (BuildingKit.Hash(i, 77) > share) continue;
                yield return (stalls[i], (int)(BuildingKit.Hash(i, 78) * BuildingProps.CarKinds));
            }
        }

        Renderer Part(Building b, Transform parent, string name, Mesh mesh)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            b.Renderers.Add(renderer);
            return renderer;
        }

        /// <summary>Puts a building on the ground where its footprint is.</summary>
        void Stand(Building b, FacilityFootprint f, TerrainQuery query)
        {
            b.Footprint = f;
            double level = b.Kind == FacilityKind.ParkingLot ? Height(query, f.Center) : LevelOf(f, query);
            var at = query.Field.Frame.MapToWorld(f.Center, level);
            b.Root.transform.SetPositionAndRotation(new Vector3((float)at.X, (float)at.Y, (float)at.Z), Quaternion.Euler(0f, (float)f.FacingDegrees, 0f));
            var pair = _meshes[b.Kind];
            if (b.Kind == FacilityKind.ParkingLot)
            {
                var relief = new Relief(f, query, level, 2f);
                Lay(b, b.Renderers[0], pair.Solid, null, relief);
                Lay(b, b.Renderers[1], pair.Detail, null, relief);
                foreach (Transform car in b.Cars)
                {
                    Vector3 p = car.localPosition;
                    var ahead = Quaternion.Euler(0f, car.localEulerAngles.y, 0f) * Vector3.forward;
                    var slope = new Vector3(ahead.x * 3f, relief.At(p.x + ahead.x * 1.5f, p.z + ahead.z * 1.5f) - relief.At(p.x - ahead.x * 1.5f, p.z - ahead.z * 1.5f), ahead.z * 3f);
                    car.localPosition = new Vector3(p.x, relief.At(p.x, p.z) + 0.09f, p.z);
                    car.localRotation = Quaternion.LookRotation(slope, Vector3.up);
                }
            }
            else if (b.Yard != null) Lay(b, b.Yard, pair.Yard, pair.YardFeet, new Relief(f, query, level, 4f));
        }

        /// <summary>The ground under a building and close around it, measured from the height the building stands at.</summary>
        sealed class Relief
        {
            const float Cell = 2f;
            readonly float _halfX, _halfZ;
            readonly int _nx, _nz;
            readonly float[] _heights;

            public Relief(FacilityFootprint f, TerrainQuery query, double level, float margin)
            {
                _halfX = (float)f.Spec.WidthMeters / 2f + margin;
                _halfZ = (float)f.Spec.DepthMeters / 2f + margin;
                _nx = Mathf.CeilToInt(2f * _halfX / Cell);
                _nz = Mathf.CeilToInt(2f * _halfZ / Cell);
                _heights = new float[(_nx + 1) * (_nz + 1)];
                for (int i = 0; i <= _nx; i++)
                for (int k = 0; k <= _nz; k++)
                {
                    float h = _heights[i * (_nz + 1) + k] = (float)(Height(query, f.Body.At(-_halfZ + k * Cell, -_halfX + i * Cell)) - level);
                    Lowest = Mathf.Min(Lowest, h);
                    Highest = Mathf.Max(Highest, h);
                }
            }

            public float Lowest { get; } = float.MaxValue;
            public float Highest { get; } = float.MinValue;

            /// <summary>Whether it is as good as level at the building's own height.</summary>
            public bool IsLevel => Highest < 0.02f && Lowest > -0.02f;

            public float At(float x, float z)
            {
                float u = Mathf.Clamp((x + _halfX) / Cell, 0f, _nx - 0.001f), v = Mathf.Clamp((z + _halfZ) / Cell, 0f, _nz - 0.001f);
                int i = (int)u, k = (int)v, at = i * (_nz + 1) + k;
                u -= i;
                v -= k;
                float near = _heights[at] + (_heights[at + _nz + 1] - _heights[at]) * u, far = _heights[at + 1] + (_heights[at + _nz + 2] - _heights[at + 1]) * u;
                return near + (far - near) * v;
            }
        }

        /// <summary>
        /// Lays a part on the ground: every point goes up or down with the snow at its own place, or at
        /// <paramref name="feet"/> for things that keep their shape. On level ground the shared mesh serves.
        /// </summary>
        void Lay(Building b, Renderer renderer, Mesh shared, Vector2[] feet, Relief relief)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (relief.IsLevel)
            {
                filter.sharedMesh = shared;
                return;
            }

            if (!_points.TryGetValue(shared, out var points))
            {
                var rest = shared.vertices;
                _points[shared] = points = (rest, new Vector3[rest.Length]);
            }

            if (!b.Own.TryGetValue(shared, out var own))
            {
                b.Own[shared] = own = Object.Instantiate(shared);
                own.name = shared.name;
                own.hideFlags = HideFlags.DontSave;
                own.MarkDynamic();
            }

            // A lot has a quarter of a million points and moves with the pointer: worked on in pieces side by side.
            const int piece = 16_384;
            System.Threading.Tasks.Parallel.For(0, (points.rest.Length + piece - 1) / piece, n =>
            {
                for (int i = n * piece, end = System.Math.Min(points.rest.Length, i + piece); i < end; i++)
                {
                    var p = points.rest[i];
                    p.y += feet == null ? relief.At(p.x, p.z) : relief.At(feet[i].x, feet[i].y);
                    points.moved[i] = p;
                }
            });
            own.SetVertices(points.moved, 0, points.moved.Length, UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds | UnityEngine.Rendering.MeshUpdateFlags.DontValidateIndices);
            var bounds = shared.bounds;
            bounds.SetMinMax(bounds.min + Vector3.up * relief.Lowest, bounds.max + Vector3.up * relief.Highest);
            own.bounds = bounds;
            filter.sharedMesh = own;
        }

        /// <summary>Packs the snow around a placed facility and clears the trees it stands on.</summary>
        void Prepare(FacilitySite site)
        {
            var f = site.Footprint;
            double deep = f.Spec.DepthMeters, wide = f.Spec.WidthMeters, reach = f.Spec.ApproachMeters;
            // The packed area runs from behind the building to the end of its approach.
            _terrain.Groomed?.SetArea(ZoneName(site), f.Body.At(reach / 2.0, 0.0), f.FacingEast, f.FacingNorth,
                deep + reach + 2.0 * PackedMarginMeters, wide + 2.0 * PackedMarginMeters, PackedCornerMeters);
            if (_forest == null) return;
            foreach (var zone in _forest.Clearings)
                if (zone.Name == ZoneName(site)) return; // cleared before; the building was only shown again

            // A corridor along the longer side whose round ends still cover the corners.
            bool across = wide >= deep;
            double half = (across ? deep : wide) / 2.0 + ClearMarginMeters, along = (across ? wide : deep) / 2.0;
            double corner = (across ? deep : wide) / 2.0;
            double end = System.Math.Max(0.1, along - System.Math.Sqrt(half * half - corner * corner) + 1.0);
            _forest.ClearTrees(across
                ? ExclusionZone.Corridor(ZoneName(site), ExclusionKind.Clearing, f.Body.At(0.0, -end), f.Body.At(0.0, end), 2.0 * half, 0.0)
                : ExclusionZone.Corridor(ZoneName(site), ExclusionKind.Clearing, f.Body.At(-end, 0.0), f.Body.At(end, 0.0), 2.0 * half, 0.0));
            _forest.ClearTrees(ExclusionZone.Corridor(ZoneName(site), ExclusionKind.Clearing, f.Entrance, f.ApproachPoint, f.Spec.EntranceWidthMeters + 2.0 * FacilityFootprint.ApproachSideMeters, 0.0));
        }

        static bool Same(FacilityFootprint a, FacilityFootprint b) => a.Spec == b.Spec && a.Center.Equals(b.Center) && a.FacingDegrees == b.FacingDegrees;

        static double Height(TerrainQuery query, MapPoint p)
        {
            double size = query.Field.Frame.SizeMeters;
            return query.HeightAt(new MapPoint(System.Math.Max(0.0, System.Math.Min(size, p.East)), System.Math.Max(0.0, System.Math.Min(size, p.North))));
        }

        static void Release(Building b)
        {
            if (b == null) return;
            foreach (var mesh in b.Own.Values) Release(mesh);
            Release(b.Root);
        }

        static void Release(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
