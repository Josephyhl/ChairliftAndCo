using ChairliftCo.Core.Viewing;
using ChairliftCo.Runtime.Spatial;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Temporary hover and selection markers (Step 3.1): a ring lying on the picked triangle, plus a
    /// vertical pin for the selection. Sized by camera distance so they read at every zoom. They have no
    /// colliders and picking never uses physics, so they cannot intercept a pick.
    /// </summary>
    public sealed class PickMarkers
    {
        public const string ShaderName = "ChairliftCo/Pick Marker";

        /// <summary>Ring radius as a fraction of the camera's distance to the marker.</summary>
        public const float RadiusPerMeterOfDistance = 0.012f;
        public const float MinRadiusMeters = 1.5f;

        public static readonly Color HoverOpenColor = new Color(1f, 1f, 1f, 0.95f);
        public static readonly Color HoverProtectedColor = new Color(0.95f, 0.36f, 0.30f, 0.95f);
        public static readonly Color SelectedColor = new Color(1f, 0.62f, 0.10f, 1f);

        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly Mesh _ring;
        readonly Mesh _pin;
        readonly Material _material;
        readonly bool _ownsMaterial;
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();

        public PickMarkers(Transform parent, Material material)
        {
            _ownsMaterial = material == null;
            if (_ownsMaterial)
            {
                var shader = Shader.Find(ShaderName);
                _material = shader != null ? new Material(shader) { name = "PickMarker (runtime)", hideFlags = HideFlags.DontSave } : null;
            }
            else
            {
                _material = material;
            }

            _ring = CreateRing(0.78f, 1f, 48);
            _pin = CreatePin(0.06f, 1.6f, 8);
            Root = new GameObject("Pick markers") { hideFlags = HideFlags.DontSave };
            Root.transform.SetParent(parent, false);
            Hover = CreatePart("Hover marker", _ring, Root.transform);
            Selected = CreatePart("Selected marker", _ring, Root.transform);
            SelectedPin = CreatePart("Selected pin", _pin, Selected.transform);
            Hover.SetActive(false);
            Selected.SetActive(false);
        }

        public GameObject Root { get; }
        public GameObject Hover { get; }
        public GameObject Selected { get; }
        public GameObject SelectedPin { get; }
        public Material Material => _material;

        /// <summary>Places (or hides) both markers for the given picks as seen from <paramref name="camera"/>.</summary>
        public void Update(Camera camera, in TerrainPick hover, in TerrainPick selection, bool visible)
        {
            Place(Hover, camera, hover, visible, hover.IsOnProtectedLand ? HoverProtectedColor : HoverOpenColor, 1f);
            Place(Selected, camera, selection, visible, SelectedColor, 1.25f);
            if (Selected.activeSelf)
            {
                // The pin stands upright whatever the slope.
                SelectedPin.transform.rotation = Quaternion.identity;
                SetColor(SelectedPin, SelectedColor);
            }
        }

        public void Destroy()
        {
            DestroyObject(Root);
            DestroyObject(_ring);
            DestroyObject(_pin);
            if (_ownsMaterial) DestroyObject(_material);
        }

        void Place(GameObject marker, Camera camera, in TerrainPick pick, bool visible, Color color, float sizeScale)
        {
            bool show = visible && pick.IsValid && camera != null && _material != null;
            if (marker.activeSelf != show) marker.SetActive(show);
            if (!show) return;

            var position = pick.World.ToVector3();
            float distance = Vector3.Distance(camera.transform.position, position);
            float radius = Mathf.Max(MinRadiusMeters, distance * RadiusPerMeterOfDistance) * sizeScale;
            var normal = pick.Normal.ToVector3();
            var t = marker.transform;
            t.SetPositionAndRotation(position + normal * (radius * 0.05f), Quaternion.FromToRotation(Vector3.up, normal));
            t.localScale = new Vector3(radius, radius, radius);
            SetColor(marker, color);
        }

        void SetColor(GameObject part, Color color)
        {
            var meshRenderer = part.GetComponent<MeshRenderer>();
            _properties.SetColor(ColorId, color);
            meshRenderer.SetPropertyBlock(_properties);
        }

        GameObject CreatePart(string name, Mesh mesh, Transform parent)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = go.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        /// <summary>Flat annulus in the XZ plane, outer radius 1.</summary>
        public static Mesh CreateRing(float innerRadius, float outerRadius, int segments)
        {
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                vertices[2 * i] = dir * innerRadius;
                vertices[2 * i + 1] = dir * outerRadius;
                int n = (i + 1) % segments;
                int k = i * 6;
                triangles[k] = 2 * i; triangles[k + 1] = 2 * n; triangles[k + 2] = 2 * i + 1;
                triangles[k + 3] = 2 * i + 1; triangles[k + 4] = 2 * n; triangles[k + 5] = 2 * n + 1;
            }

            var mesh = new Mesh { name = "Pick ring", hideFlags = HideFlags.DontSave, vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Upright prism from the ground to <paramref name="height"/>, with a cap.</summary>
        public static Mesh CreatePin(float radius, float height, int sides)
        {
            var vertices = new Vector3[sides * 2 + 1];
            var triangles = new int[sides * 9];
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                var dir = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                vertices[2 * i] = dir;
                vertices[2 * i + 1] = dir + Vector3.up * height;
                int n = (i + 1) % sides;
                int k = i * 9;
                triangles[k] = 2 * i; triangles[k + 1] = 2 * i + 1; triangles[k + 2] = 2 * n;
                triangles[k + 3] = 2 * n; triangles[k + 4] = 2 * i + 1; triangles[k + 5] = 2 * n + 1;
                triangles[k + 6] = 2 * i + 1; triangles[k + 7] = sides * 2; triangles[k + 8] = 2 * n + 1;
            }

            vertices[sides * 2] = Vector3.up * height;
            var mesh = new Mesh { name = "Pick pin", hideFlags = HideFlags.DontSave, vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        static void DestroyObject(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
