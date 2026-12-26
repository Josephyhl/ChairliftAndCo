using System.Collections.Generic;
using ChairliftCo.Core.Trails;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Unity mesh of a <see cref="TrailRibbon"/> (Step 3.5): one renderer, world-space vertices, 32-bit
    /// indices when needed. Receives shadows, casts none (it lies on the terrain); no collider, so it never
    /// intercepts picking. Buffers are reused between applies.
    /// </summary>
    public sealed class TrailRibbonMesh
    {
        static readonly int TintId = Shader.PropertyToID("_Tint");

        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<Vector2> _uv0 = new List<Vector2>();
        readonly List<Vector2> _uv1 = new List<Vector2>();
        readonly List<int> _indices = new List<int>();
        readonly MaterialPropertyBlock _properties = new MaterialPropertyBlock();

        public TrailRibbonMesh(Transform parent, Material material)
        {
            Mesh = new Mesh { name = "Trail ribbon", hideFlags = HideFlags.DontSave };
            Mesh.MarkDynamic();
            GameObject = new GameObject("Trail ribbon") { hideFlags = HideFlags.DontSave };
            GameObject.transform.SetParent(parent, false);
            GameObject.AddComponent<MeshFilter>().sharedMesh = Mesh;
            Renderer = GameObject.AddComponent<MeshRenderer>();
            Renderer.sharedMaterial = material;
            Renderer.shadowCastingMode = ShadowCastingMode.Off;
            Renderer.receiveShadows = true;
        }

        public GameObject GameObject { get; }
        public Mesh Mesh { get; }
        public MeshRenderer Renderer { get; }

        public void SetTint(Color tint)
        {
            _properties.SetColor(TintId, tint);
            Renderer.SetPropertyBlock(_properties);
        }

        public void Apply(TrailRibbon ribbon, double widthMeters)
        {
            _vertices.Clear();
            _normals.Clear();
            _uv0.Clear();
            _uv1.Clear();
            _indices.Clear();
            var positions = ribbon.Positions;
            for (int i = 0; i < positions.Count; i++)
            {
                var p = positions[i];
                var n = ribbon.Normals[i];
                _vertices.Add(new Vector3((float)p.X, (float)p.Y, (float)p.Z));
                _normals.Add(new Vector3((float)n.X, (float)n.Y, (float)n.Z));
                float u = (float)ribbon.U[i];
                _uv0.Add(new Vector2(u, (float)ribbon.V[i]));
                _uv1.Add(new Vector2(u * (float)widthMeters, (float)widthMeters));
            }

            var triangles = ribbon.Triangles;
            for (int i = 0; i < triangles.Count; i++) _indices.Add(triangles[i]);

            Mesh.Clear();
            Mesh.indexFormat = _vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            Mesh.SetVertices(_vertices);
            Mesh.SetNormals(_normals);
            Mesh.SetUVs(0, _uv0);
            Mesh.SetUVs(1, _uv1);
            Mesh.SetTriangles(_indices, 0, true);
        }

        public void Destroy()
        {
            Destroy(GameObject);
            Destroy(Mesh);
        }

        static void Destroy(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
