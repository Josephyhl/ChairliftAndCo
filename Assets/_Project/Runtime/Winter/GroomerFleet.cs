using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Spatial;
using ChairliftCo.Runtime.Terrain;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>
    /// The snowcats at work (M10 art, 10.4), a pooled object each. Where they are and what they do comes from
    /// <see cref="GroomerView"/>; here they only turn like something heavy, lie on the slope, roll their tracks, lower blade and
    /// tiller to work, light their way and leave spray and fresh corduroy behind.
    /// </summary>
    public sealed class GroomerFleet
    {
        /// <summary>A jump farther than this is no drive: a new night, or a game just loaded.</summary>
        const float Jump = 80f;

        sealed class Rig
        {
            public GameObject Root;
            public Transform Blade, Tiller, Upper, Lower;
            public GroomerKind Kind;
            public Vector3 At, Up;
            public MapPoint Behind;
            public float Heading, Down, Rolled;
            public bool Fresh;
        }

        readonly Dictionary<int, Rig> _rigs = new Dictionary<int, Rig>();
        readonly List<int> _gone = new List<int>();
        readonly HashSet<int> _seen = new HashSet<int>();

        /// <summary>Snowcats shown.</summary>
        public int Count => _rigs.Count;

        public void Show(IReadOnlyList<GroomerView> groomers, TerrainView terrain, Material material, SnowCoverView cover, SnowMist mist, ResortLamps lamps, float lit, float seconds)
        {
            _seen.Clear();
            for (int i = 0; i < groomers.Count; i++)
            {
                var view = groomers[i];
                _seen.Add(view.Id);
                if (!_rigs.TryGetValue(view.Id, out var rig) || rig.Kind != view.Kind)
                {
                    if (rig != null) SnowCoverView.Discard(rig.Root);
                    _rigs[view.Id] = rig = NewRig(view.Kind, material, terrain.transform);
                }

                Drive(rig, view, terrain, cover, mist, lamps, lit, seconds);
            }

            _gone.Clear();
            foreach (int id in _rigs.Keys)
                if (!_seen.Contains(id)) _gone.Add(id);
            foreach (int id in _gone)
            {
                SnowCoverView.Discard(_rigs[id].Root);
                _rigs.Remove(id);
            }
        }

        static void Drive(Rig rig, GroomerView view, TerrainView terrain, SnowCoverView cover, SnowMist mist, ResortLamps lamps, float lit, float seconds)
        {
            var shape = EquipmentMeshes.Cat(view.Kind);
            var frame = terrain.HeightField.Frame;
            var ground = frame.MapToWorld(view.Position, terrain.Query.HeightAt(view.Position)).ToVector3();
            var step = new Vector3(ground.x - rig.At.x, 0f, ground.z - rig.At.z);
            float moved = step.magnitude, heading = (float)view.HeadingDegrees;
            bool jumped = rig.Fresh || moved > Jump, working = view.Activity == GroomerActivity.Grooming;

            // It comes round over a few meters of its way, not on the spot.
            rig.Heading = jumped ? heading : Mathf.LerpAngle(rig.Heading, heading, 1f - Mathf.Exp(-moved / 2.5f));
            var forward = Quaternion.Euler(0f, rig.Heading, 0f) * Vector3.forward;
            var right = new Vector3(forward.z, 0f, -forward.x);

            // It rests on its two tracks: the slope from front to back and from side to side.
            float Height(float ahead, float aside)
            {
                var p = new MapPoint(view.Position.East + forward.x * ahead + right.x * aside, view.Position.North + forward.z * ahead + right.z * aside);
                return (float)terrain.Query.HeightAt(p);
            }

            float half = 0.40f * shape.Length, wide = 0.40f * shape.Width, fl = Height(half, -wide), fr = Height(half, wide), bl = Height(-half, -wide), br = Height(-half, wide);
            var up = Vector3.Cross(forward * (2f * half) + Vector3.up * (0.5f * (fl + fr - bl - br)), right * (2f * wide) + Vector3.up * (0.5f * (fr + br - fl - bl))).normalized;
            float settle = jumped ? 1f : 1f - Mathf.Exp(-6f * seconds);
            rig.Up = jumped ? up : Vector3.Slerp(rig.Up, up, settle);
            ground.y = frame.MapToWorld(view.Position, 0.25f * (fl + fr + bl + br)).ToVector3().y;
            rig.At = ground;
            rig.Fresh = false;
            var turn = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, rig.Up), rig.Up);
            rig.Root.transform.localPosition = ground;
            rig.Root.transform.localRotation = turn;

            // Blade and tiller go down to work and up to drive; parked, they lie on the snow.
            rig.Down = Mathf.Lerp(rig.Down, view.Activity == GroomerActivity.Driving ? 0f : 1f, jumped ? 1f : 1f - Mathf.Exp(-2.5f * seconds));
            rig.Blade.localRotation = Quaternion.Euler(-16f * (1f - rig.Down), 0f, 0f);
            rig.Tiller.localRotation = Quaternion.Euler(24f * (1f - rig.Down), 0f, 0f);
            if (!jumped) rig.Rolled = Mathf.Repeat(rig.Rolled + moved, EquipmentMeshes.CleatSpacing);
            rig.Lower.localPosition = new Vector3(0f, 0f, -rig.Rolled);
            rig.Upper.localPosition = new Vector3(0f, 0f, rig.Rolled - EquipmentMeshes.CleatSpacing);

            float back = 0.5f * shape.Length + 1.3f;
            var behind = new MapPoint(view.Position.East - forward.x * back, view.Position.North - forward.z * back);
            if (working && !jumped && cover != null && TrailLine.Distance(rig.Behind, behind) > 0.8)
            {
                cover.Trace(rig.Behind, behind, shape.Tiller);
                rig.Behind = behind;
            }
            else if (!working || jumped) rig.Behind = behind;

            var world = terrain.transform.localToWorldMatrix * Matrix4x4.TRS(ground, turn, Vector3.one);
            if (working && moved > 0.001f)
                for (int side = -1; side <= 1; side += 2)
                    mist.Add(world.MultiplyPoint3x4(new Vector3(side * 0.28f * shape.Tiller, 0.35f, -back)), world.MultiplyVector(new Vector3(side * 0.25f, 0.42f, -1f)).normalized, 0.50f, 3.6f + 0.5f * (int)view.Kind, 1.7f, 0.9f, 1.5f);
            if (lit <= 0.02f || view.Activity == GroomerActivity.Parked) return;
            var beam = world.MultiplyVector(new Vector3(0f, -0.13f, 1f));
            lamps.AddBeam(world.MultiplyPoint3x4(new Vector3(0f, shape.Height, 0.3f * shape.Length)), beam, ResortLamps.Head, 34f + 6f * (int)view.Kind, 78f, 1.35f * lit);
            lamps.AddBeam(world.MultiplyPoint3x4(new Vector3(0f, shape.Height, -0.2f * shape.Length)), world.MultiplyVector(new Vector3(0f, -0.55f, -1f)), ResortLamps.Head, 14f, 95f, 0.65f * lit);
        }

        /// <summary>A snowcat of its parts, for the fleet and for prefabs.</summary>
        static Rig NewRig(GroomerKind kind, Material material, Transform parent)
        {
            var rig = new Rig { Root = new GameObject("Groomer (" + kind + ")") { hideFlags = HideFlags.DontSave }, Kind = kind, Fresh = true, Down = 1f };
            rig.Root.transform.SetParent(parent, false);
            var parts = AddParts(rig.Root.transform, kind, material);
            (rig.Blade, rig.Tiller, rig.Upper, rig.Lower) = (parts[1], parts[2], parts[3], parts[4]);
            return rig;
        }

        /// <summary>Body, blade, tiller, upper and lower cleats under <paramref name="root"/>.</summary>
        public static Transform[] AddParts(Transform root, GroomerKind kind, Material material)
        {
            Transform Part(string name, Mesh mesh, Vector3 at)
            {
                var go = new GameObject(name) { hideFlags = HideFlags.DontSave, layer = root.gameObject.layer };
                go.transform.SetParent(root, false);
                go.transform.localPosition = at;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                return go.transform;
            }

            return new[]
            {
                Part("Body", EquipmentMeshes.CatBody(kind), Vector3.zero), Part("Blade", EquipmentMeshes.CatBlade(kind), EquipmentMeshes.BladeHinge(kind)), Part("Tiller", EquipmentMeshes.CatTiller(kind), EquipmentMeshes.TillerHinge(kind)),
                Part("Upper Cleats", EquipmentMeshes.CatCleats(kind, true), Vector3.zero), Part("Lower Cleats", EquipmentMeshes.CatCleats(kind, false), Vector3.zero),
            };
        }

        public void Clear()
        {
            foreach (var rig in _rigs.Values) SnowCoverView.Discard(rig.Root);
            _rigs.Clear();
        }
    }
}
