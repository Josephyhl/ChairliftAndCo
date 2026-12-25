using ChairliftCo.Core.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Terrain
{
    /// <summary>Converts Core <see cref="ChunkMeshData"/> into a Unity <see cref="Mesh"/>.</summary>
    public static class TerrainMeshFactory
    {
        /// <param name="colors">Optional per-vertex colors (same order as the chunk's vertices).</param>
        public static Mesh CreateMesh(ChunkMeshData data, Color32[] colors = null)
        {
            int count = data.VertexCount;
            var vertices = new Vector3[count];
            var normals = new Vector3[count];
            for (int v = 0; v < count; v++)
            {
                int k = v * 3;
                vertices[v] = new Vector3(data.Positions[k], data.Positions[k + 1], data.Positions[k + 2]);
                normals[v] = new Vector3(data.Normals[k], data.Normals[k + 1], data.Normals[k + 2]);
            }

            var mesh = new Mesh
            {
                name = $"Terrain {data.Chunk}",
                indexFormat = count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            if (colors != null)
            {
                if (colors.Length != count) throw new System.ArgumentException("One color per vertex is required.", nameof(colors));
                mesh.SetColors(colors);
            }

            mesh.SetTriangles(data.Triangles, 0, calculateBounds: true);
            return mesh;
        }
    }
}
