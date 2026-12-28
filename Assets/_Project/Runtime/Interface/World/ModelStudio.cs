using System;
using System.Collections.Generic;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// A small patch of snow of its own, high above the map, to photograph the game's models on (D96; the same idea as the lift
    /// pictures, D73): the camera sees nothing but this layer, and the whole set is gone when the picture is taken.
    /// </summary>
    public sealed class ModelStudio : IDisposable
    {
        const int Layer = 31;

        static readonly Color Snow = new Color(0.80f, 0.86f, 0.95f, 1f);

        readonly GameObject _root;
        readonly Material _material;
        readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();

        /// <param name="toSunDegrees">Where the sun stands as seen from the model, clockwise from its front.</param>
        public ModelStudio(Material material, float toSunDegrees)
        {
            _material = material;
            _root = new GameObject("Model studio") { hideFlags = HideFlags.HideAndDontSave };
            var sun = RenderSettings.sun != null ? RenderSettings.sun.transform.forward : new Vector3(-0.5f, -0.7f, 0.5f);
            _root.transform.SetPositionAndRotation(new Vector3(0f, 4000f, 0f), Quaternion.Euler(0f, Mathf.Atan2(-sun.x, -sun.z) * Mathf.Rad2Deg - toSunDegrees, 0f));
        }

        public Transform Root => _root.transform;

        /// <summary>Puts a mesh up; <paramref name="own"/>: it goes with the studio.</summary>
        public GameObject Add(Mesh mesh, Vector3 position, Quaternion rotation, float scale = 1f, bool own = true)
        {
            if (mesh == null) return null;
            if (own && !_made.Contains(mesh)) _made.Add(mesh);
            var go = new GameObject("Part") { hideFlags = HideFlags.HideAndDontSave, layer = Layer };
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        /// <summary>Snow all around, level within <paramref name="flat"/> meters and swelling into low hills farther out.</summary>
        public void Ground(float size, float flat, float hills)
        {
            const int n = 61;
            var vertices = new Vector3[n * n];
            var colors = new Color[n * n];
            float Height(float x, float z)
            {
                float away = Mathf.Max(0f, Mathf.Sqrt(x * x + z * z) - flat), t = Mathf.Clamp01(away / Mathf.Max(1f, size * 0.5f - flat));
                return hills * t * t * (1.1f + 0.5f * Mathf.Sin(x * 6.3f / size + 1f) + 0.35f * Mathf.Cos(z * 9.1f / size));
            }

            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = (i / (n - 1f) - 0.5f) * size, z = (j / (n - 1f) - 0.5f) * size;
                vertices[j * n + i] = new Vector3(x, Height(x, z), z);
                colors[j * n + i] = Snow;
            }

            var triangles = new List<int>();
            for (int j = 0; j + 1 < n; j++)
            for (int i = 0; i + 1 < n; i++)
            {
                int a = j * n + i;
                triangles.AddRange(new[] { a, a + n, a + 1, a + 1, a + n, a + n + 1 });
            }

            var mesh = new Mesh { name = "Studio snow", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Add(mesh, Vector3.zero, Quaternion.identity);
            _height = Height;
        }

        Func<float, float, float> _height = (x, z) => 0f;

        /// <summary>A loose wood, leaving out where <paramref name="free"/> says so (meters right of and in front of the model).</summary>
        public void Trees(int count, float reach, float scale, Func<float, float, bool> free, int seed = 7)
        {
            var random = new System.Random(seed); // the picture's own trees; nothing of the simulation
            var meshes = new List<Mesh>();
            foreach (var data in ConiferGenerator.StandardVariations())
            {
                var mesh = ConiferMeshFactory.CreateMesh(data);
                mesh.hideFlags = HideFlags.DontSave;
                meshes.Add(mesh);
                _made.Add(mesh);
            }

            for (int i = 0; i < count; i++)
            {
                float x = ((float)random.NextDouble() - 0.5f) * 2f * reach, z = ((float)random.NextDouble() - 0.5f) * 2f * reach;
                float size = scale * (0.75f + 0.45f * (float)random.NextDouble()), turn = 360f * (float)random.NextDouble();
                int kind = random.Next(meshes.Count);
                if (!free(x, z)) Add(meshes[kind], new Vector3(x, _height(x, z) - 0.2f * size, z), Quaternion.Euler(0f, turn, 0f), size);
            }
        }

        /// <summary>Photographs <paramref name="focus"/> (model space) from a direction: degrees clockwise from its front, and down.</summary>
        public Texture2D Photograph(Vector3 focus, float aroundDegrees, float downDegrees, float distance, float fieldOfView, int width, int height, string name)
        {
            var holder = new GameObject("Camera") { hideFlags = HideFlags.HideAndDontSave };
            holder.transform.SetParent(_root.transform, false);
            var camera = holder.AddComponent<Camera>();
            camera.enabled = false;
            camera.cullingMask = 1 << Layer;
            camera.fieldOfView = fieldOfView;
            camera.nearClipPlane = Mathf.Min(0.5f, distance * 0.1f);
            camera.farClipPlane = 900f;
            camera.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.62f, 0.76f, 0.92f);
            var rotation = Quaternion.Euler(downDegrees, aroundDegrees + 180f, 0f);
            holder.transform.localPosition = focus - rotation * Vector3.forward * distance;
            holder.transform.localRotation = rotation;

            // Twice the size, then halved: smooth edges whatever the quality settings.
            var large = RenderTexture.GetTemporary(new RenderTextureDescriptor(2 * width, 2 * height, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
            var small = RenderTexture.GetTemporary(new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 0) { sRGB = true });
            var previous = RenderTexture.active;
            try
            {
                large.filterMode = FilterMode.Bilinear;
                camera.targetTexture = large;
                camera.Render();
                camera.targetTexture = null;
                Graphics.Blit(large, small);
                RenderTexture.active = small;
                var picture = new Texture2D(width, height, TextureFormat.RGB24, false) { name = name, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                picture.Apply(false, false);
                return picture;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(large);
                RenderTexture.ReleaseTemporary(small);
            }
        }

        public void Dispose()
        {
            // At once, so that no camera of the game ever sees it.
            UnityEngine.Object.DestroyImmediate(_root);
            foreach (var o in _made) UnityEngine.Object.DestroyImmediate(o);
            _made.Clear();
        }
    }
}
