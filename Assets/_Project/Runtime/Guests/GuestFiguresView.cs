using System.Collections.Generic;
using ChairliftCo.Core.Guests;
using UnityEngine;

namespace ChairliftCo.Runtime.Guests
{
    /// <summary>Where and how a guest figure is drawn in one frame (world space).</summary>
    public struct GuestPose
    {
        /// <summary>The point on the snow under the guest's feet.</summary>
        public Vector3 Position;

        /// <summary>Direction of travel, degrees clockwise from north (+Z) seen from above.</summary>
        public float HeadingDegrees;

        /// <summary>Slope along the direction of travel, degrees; positive nose down (going downhill).</summary>
        public float PitchDegrees;

        /// <summary>Lean into the turn, degrees; positive to the right (see <see cref="GuestLean"/>).</summary>
        public float LeanDegrees;

        public GuestPose(Vector3 position, float headingDegrees, float pitchDegrees = 0f, float leanDegrees = 0f)
        {
            Position = position;
            HeadingDegrees = headingDegrees;
            PitchDegrees = pitchDegrees;
            LeanDegrees = leanDegrees;
        }

        /// <summary>The figure's rotation: heading, then pitch along the slope, then the lean about the line of travel.</summary>
        public Quaternion Rotation => Quaternion.Euler(0f, HeadingDegrees, 0f) * Quaternion.Euler(PitchDegrees, 0f, 0f) * Quaternion.Euler(0f, 0f, -LeanDegrees);
    }

    /// <summary>
    /// Draws guests as miniature skiers and snowboarders (Step 5.2). Each frame: <see cref="BeginFrame"/>,
    /// <see cref="Show"/> for every visible guest, <see cref="EndFrame"/> hides the rest. One object per
    /// guest id, reused; one shared mesh per equipment and jacket (2 × 8). Movement (5.3+) supplies poses.
    /// </summary>
    public sealed class GuestFiguresView
    {
        readonly Dictionary<int, GameObject> _figures = new Dictionary<int, GameObject>();
        readonly Dictionary<(GuestEquipment, int), Mesh> _meshes = new Dictionary<(GuestEquipment, int), Mesh>();
        readonly HashSet<int> _shown = new HashSet<int>();
        readonly Material _material;

        public GuestFiguresView(Material material, Transform parent = null)
        {
            _material = material;
            Root = new GameObject("Guests") { hideFlags = HideFlags.DontSave };
            if (parent != null) Root.transform.SetParent(parent, false);
        }

        public GameObject Root { get; private set; }

        /// <summary>Figures drawn this frame.</summary>
        public int ShownCount => _shown.Count;

        /// <summary>Distinct figure meshes built so far (at most 2 × <see cref="GuestFigureFactory.Jackets"/>).</summary>
        public int MeshCount => _meshes.Count;

        public void BeginFrame() => _shown.Clear();

        /// <summary>Draws <paramref name="guest"/> at <paramref name="pose"/> this frame.</summary>
        public void Show(Guest guest, GuestPose pose)
        {
            if (!_figures.TryGetValue(guest.Id, out var go) || go == null)
            {
                go = new GameObject("Guest " + guest.Id) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(Root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = MeshFor(guest);
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                _figures[guest.Id] = go;
            }

            go.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
            if (!go.activeSelf) go.SetActive(true);
            _shown.Add(guest.Id);
        }

        /// <summary>Hides every figure not shown since <see cref="BeginFrame"/>.</summary>
        public void EndFrame()
        {
            foreach (var pair in _figures)
                if (pair.Value != null && !_shown.Contains(pair.Key) && pair.Value.activeSelf) pair.Value.SetActive(false);
        }

        /// <summary>The figure object for a guest id, or null if it was never shown.</summary>
        public GameObject Figure(int id) => _figures.TryGetValue(id, out var go) ? go : null;

        public Mesh MeshFor(Guest guest)
        {
            int jacket = ((guest.Jacket % GuestFigureFactory.Jackets.Length) + GuestFigureFactory.Jackets.Length) % GuestFigureFactory.Jackets.Length;
            var key = (guest.Equipment, jacket);
            if (!_meshes.TryGetValue(key, out var mesh) || mesh == null) _meshes[key] = mesh = GuestFigureFactory.Create(guest.Equipment, jacket);
            return mesh;
        }

        public void Destroy()
        {
            if (Root != null) Object.DestroyImmediate(Root);
            Root = null;
            foreach (var mesh in _meshes.Values)
                if (mesh != null) Object.DestroyImmediate(mesh);
            _meshes.Clear();
            _figures.Clear();
            _shown.Clear();
        }
    }
}
