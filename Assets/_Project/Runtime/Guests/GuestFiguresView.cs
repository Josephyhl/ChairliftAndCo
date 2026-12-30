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

        /// <summary>Looked at from so far off that the simpler figure does (Step 13.4).</summary>
        public bool FromAfar;

        public GuestPose(Vector3 position, float headingDegrees, float pitchDegrees = 0f, float leanDegrees = 0f)
        {
            Position = position;
            HeadingDegrees = headingDegrees;
            PitchDegrees = pitchDegrees;
            LeanDegrees = leanDegrees;
            FromAfar = false;
        }

        /// <summary>The figure's rotation: heading, then pitch along the slope, then the lean about the line of travel.</summary>
        public Quaternion Rotation => Quaternion.Euler(0f, HeadingDegrees, 0f) * Quaternion.Euler(PitchDegrees, 0f, 0f) * Quaternion.Euler(0f, 0f, -LeanDegrees);
    }

    /// <summary>
    /// Draws guests as miniature skiers and snowboarders (Step 5.2). Each frame: <see cref="BeginFrame"/>, <see cref="Show"/> for every visible
    /// guest, <see cref="EndFrame"/> hides the rest. One shared mesh per equipment and jacket (2 × 8). The object of a guest who is no longer
    /// shown goes to the next one who is (Step 13.2), so there are only as many of them as guests on the snow from one frame to the next, however
    /// many come in a season. Movement (5.3+) supplies poses.
    /// </summary>
    public sealed class GuestFiguresView
    {
        sealed class FigureObject
        {
            public GameObject Object;
            public Transform Place;
            public MeshFilter Shape;
            public int GuestId;
            public bool FromAfar;
            public long Frame; // shown last in
        }

        readonly Dictionary<int, FigureObject> _figures = new Dictionary<int, FigureObject>(); // by the guest that has it
        readonly List<FigureObject> _inUse = new List<FigureObject>();
        readonly Stack<FigureObject> _free = new Stack<FigureObject>();
        readonly Dictionary<(GuestEquipment, int), Mesh> _meshes = new Dictionary<(GuestEquipment, int), Mesh>();
        readonly Dictionary<(GuestEquipment, int), Mesh> _distantMeshes = new Dictionary<(GuestEquipment, int), Mesh>();
        readonly Material _material;
        long _frame;

        public GuestFiguresView(Material material, Transform parent = null)
        {
            _material = material;
            Root = new GameObject("Guests") { hideFlags = HideFlags.DontSave };
            if (parent != null) Root.transform.SetParent(parent, false);
        }

        public GameObject Root { get; private set; }

        /// <summary>Figures drawn this frame.</summary>
        public int ShownCount { get; private set; }

        /// <summary>Figure objects there are, shown or waiting for a guest.</summary>
        public int ObjectCount => _inUse.Count + _free.Count;

        /// <summary>Distinct figure meshes built so far (at most 2 × <see cref="GuestFigureFactory.Jackets"/>).</summary>
        public int MeshCount => _meshes.Count;

        public void BeginFrame()
        {
            _frame++;
            ShownCount = 0;
        }

        /// <summary>Draws <paramref name="guest"/> at <paramref name="pose"/> this frame.</summary>
        public void Show(Guest guest, GuestPose pose)
        {
            if (!_figures.TryGetValue(guest.Id, out var figure))
            {
                figure = _free.Count > 0 ? _free.Pop() : Make();
                figure.GuestId = guest.Id;
                figure.FromAfar = !pose.FromAfar;
                _figures[guest.Id] = figure;
                _inUse.Add(figure);
            }

            if (figure.FromAfar != pose.FromAfar)
            {
                figure.FromAfar = pose.FromAfar;
                figure.Shape.sharedMesh = MeshFor(guest, pose.FromAfar);
            }

            figure.Place.SetPositionAndRotation(pose.Position, pose.Rotation);
            if (!figure.Object.activeSelf) figure.Object.SetActive(true);
            if (figure.Frame != _frame) ShownCount++;
            figure.Frame = _frame;
        }

        FigureObject Make()
        {
            var go = new GameObject("Guest") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(Root.transform, false);
            var shape = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return new FigureObject { Object = go, Place = go.transform, Shape = shape };
        }

        /// <summary>Hides every figure not shown since <see cref="BeginFrame"/>, free for whoever comes next.</summary>
        public void EndFrame()
        {
            int kept = 0;
            for (int i = 0; i < _inUse.Count; i++)
            {
                var figure = _inUse[i];
                if (figure.Frame == _frame)
                {
                    _inUse[kept++] = figure;
                    continue;
                }

                figure.Object.SetActive(false);
                _figures.Remove(figure.GuestId);
                _free.Push(figure);
            }

            _inUse.RemoveRange(kept, _inUse.Count - kept);
        }

        /// <summary>The figure object of a guest that is shown, or null.</summary>
        public GameObject Figure(int id) => _figures.TryGetValue(id, out var figure) ? figure.Object : null;

        public Mesh MeshFor(Guest guest, bool fromAfar = false)
        {
            int jacket = ((guest.Jacket % GuestFigureFactory.Jackets.Length) + GuestFigureFactory.Jackets.Length) % GuestFigureFactory.Jackets.Length;
            var key = (guest.Equipment, jacket);
            var meshes = fromAfar ? _distantMeshes : _meshes;
            if (!meshes.TryGetValue(key, out var mesh) || mesh == null)
                meshes[key] = mesh = fromAfar ? GuestFigureFactory.CreateDistant(guest.Equipment, jacket) : GuestFigureFactory.Create(guest.Equipment, jacket);
            return mesh;
        }

        public void Destroy()
        {
            if (Root != null) Object.DestroyImmediate(Root);
            Root = null;
            foreach (var mesh in _meshes.Values)
                if (mesh != null) Object.DestroyImmediate(mesh);
            foreach (var mesh in _distantMeshes.Values)
                if (mesh != null) Object.DestroyImmediate(mesh);
            _meshes.Clear();
            _distantMeshes.Clear();
            _figures.Clear();
            _inUse.Clear();
            _free.Clear();
            ShownCount = 0;
        }
    }
}
