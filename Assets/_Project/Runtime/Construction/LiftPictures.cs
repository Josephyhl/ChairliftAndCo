using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Vegetation;
using ChairliftCo.Runtime.Vegetation;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// The profile picture of each lift model (D73, owner A11): one of its chairs or cabins on its way out of the station,
    /// photographed from up the line. Nothing is painted or stored: a small lift is built on a snow slope of its own high
    /// above the map, with the very models the player's lift will have, rendered once and taken down again. So the pictures
    /// always show what gets built. The slope is turned to suit the sun of the scene.
    /// </summary>
    public sealed class LiftPictures : IDisposable
    {
        public const int Width = 480;
        public const int Height = 300;

        /// <summary>A layer only the picture's camera looks at, so nothing of the resort gets in and none of this shows there.</summary>
        const int Layer = 31;

        const double SlopeSize = 280.0;
        const double Elevation = 4000.0;

        static readonly Color Snow = new Color(0.80f, 0.86f, 0.95f, 1f);

        readonly Dictionary<LiftPreset, Texture2D> _pictures = new Dictionary<LiftPreset, Texture2D>();

        /// <summary>The picture of a lift model, or null until <see cref="Take"/> has taken it.</summary>
        public Texture2D Find(LiftPreset preset) => _pictures.TryGetValue(preset, out var picture) ? picture : null;

        /// <summary>
        /// Takes the first picture still missing and returns true, or false when all are there. One a call, so that opening
        /// the picker costs a little in several frames instead of a lot in one. Not to be called while a camera renders.
        /// </summary>
        public bool TakeNext(Material material)
        {
            foreach (var preset in LiftPreset.All)
            {
                if (Find(preset) != null) continue;
                Take(preset, material);
                return true;
            }

            return false;
        }

        public Texture2D Take(LiftPreset preset, Material material)
        {
            if (Find(preset) is var done && done != null) return done;
            if (material == null) return null;
            var stage = new Stage(preset, material);
            try
            {
                return _pictures[preset] = stage.Photograph();
            }
            finally
            {
                stage.Dispose();
            }
        }

        public void Dispose()
        {
            foreach (var picture in _pictures.Values) Release(picture);
            _pictures.Clear();
        }

        static void Release(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary>The little slope with its lift, trees and camera.</summary>
        sealed class Stage : IDisposable
        {
            readonly GameObject _root;
            readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
            readonly Material _material;
            readonly MapFrame _frame = new MapFrame(SlopeSize, 4.0, Elevation - 200.0, Elevation + 400.0);
            readonly TerrainQuery _query;
            readonly LiftProposalView _view;
            readonly Transform _hero;
            readonly float _uphill;

            // Directions of the line: up it and to its right.
            readonly double _ue, _un;

            public Stage(LiftPreset preset, Material material)
            {
                _material = material;
                _root = new GameObject("Lift picture") { hideFlags = HideFlags.HideAndDontSave };

                // The sun comes in over the camera's right shoulder.
                var sun = RenderSettings.sun != null ? RenderSettings.sun.transform.forward : new Vector3(-0.5f, -0.7f, 0.5f);
                float toSun = Mathf.Atan2(-sun.x, -sun.z) * Mathf.Rad2Deg;
                _uphill = toSun - 92f;
                _ue = Math.Sin(_uphill * Math.PI / 180.0);
                _un = Math.Cos(_uphill * Math.PI / 180.0);

                var field = new HeightField(_frame, 0f);
                int n = _frame.SamplesPerSide;
                for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                    field[new GridCoord(col, row)] = (float)SlopeAt(col * _frame.SampleSpacingMeters, row * _frame.SampleSpacingMeters);
                _query = new TerrainQuery(field);

                var report = LiftPlacementCheck.Check(OnLine(0.0, 0.0), OnLine(150.0, 0.0), _query);
                if (report.Cable == null) throw new InvalidOperationException("The picture's lift has no cable.");
                var chairs = LiftChairSet.Place(report.Cable, preset);
                var capacity = LiftCapacity.For(chairs, report.LowerStation, report.UpperStation);
                var zone = ExclusionZone.Corridor("lift picture", ExclusionKind.Clearing, report.Lower.Value.Center, report.Upper.Value.Center, 16, 0);
                var lift = new BuiltLift(1, "Lift picture", report, chairs, capacity, LiftCost.Quote(report, chairs, 0).Value, zone, 0);
                _view = new LiftProposalView(_root.transform, material, lift, _query);

                // Run the rope until a chair hangs a good way out of the station.
                double wanted = _view.Model.StationMeters + 12.0, travel = 0.0;
                var pace = LiftDisplayPace.For(capacity, _view.Model.StationMeters);
                while (travel < 80.0 && (pace == null ? travel : pace.Drawn(travel)) < wanted) travel += 0.05;
                _view.ShowChairsAtTravel(chairs, material, _frame, travel, null);
                _hero = _view.Chair(0).transform;

                Ground();
                Trees();
                foreach (var t in _root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            }

            /// <summary>Meters up the line from the lower terminal and to its right, on the map.</summary>
            MapPoint OnLine(double up, double right)
            {
                double c = SlopeSize / 2.0;
                return new MapPoint(c + _ue * (up - 62.0) + _un * right, c + _un * (up - 62.0) - _ue * right);
            }

            /// <summary>Level about the station, then a slope that steepens, with soft swells away from the line.</summary>
            double SlopeAt(double east, double north)
            {
                double c = SlopeSize / 2.0, e = east - c, w = north - c;
                double up = e * _ue + w * _un + 62.0, right = e * _un - w * _ue;
                double climb = Math.Max(0.0, up - 9.0);
                double aside = Math.Max(0.0, Math.Abs(right) - 9.0);
                return Elevation + climb * climb / (climb + 26.0) * 0.36 + Math.Min(aside * aside / 130.0, 14.0) + 0.5 * Math.Sin(aside * 0.16 + up * 0.05) * Math.Min(1.0, aside / 12.0);
            }

            void Ground()
            {
                const double step = 2.0;
                int n = (int)(SlopeSize / step) + 1;
                var vertices = new Vector3[n * n];
                var normals = new Vector3[n * n];
                var colors = new Color[n * n];
                for (int row = 0; row < n; row++)
                for (int col = 0; col < n; col++)
                {
                    double e = Math.Min(col * step, SlopeSize), w = Math.Min(row * step, SlopeSize);
                    var p = _frame.MapToWorld(new MapPoint(e, w), _query.HeightAt(new MapPoint(e, w)));
                    int i = row * n + col;
                    vertices[i] = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
                    normals[i] = new Vector3((float)(SlopeAt(e - 1, w) - SlopeAt(e + 1, w)), 2f, (float)(SlopeAt(e, w - 1) - SlopeAt(e, w + 1))).normalized;
                    colors[i] = Snow;
                }

                var triangles = new List<int>();
                for (int row = 0; row + 1 < n; row++)
                for (int col = 0; col + 1 < n; col++)
                {
                    int i = row * n + col;
                    triangles.AddRange(new[] { i, i + n, i + 1, i + 1, i + n, i + n + 1 });
                }

                var mesh = new Mesh { name = "Picture snow", hideFlags = HideFlags.DontSave };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0, calculateBounds: true);
                _made.Add(mesh);
                Add("Snow", mesh);
            }

            void Trees()
            {
                var random = new System.Random(7); // the picture's own trees; nothing of the simulation
                var meshes = new List<Mesh>();
                foreach (var data in ConiferGenerator.StandardVariations())
                {
                    var mesh = ConiferMeshFactory.CreateMesh(data);
                    mesh.hideFlags = HideFlags.DontSave;
                    meshes.Add(mesh);
                    _made.Add(mesh);
                }

                // A loose wood behind the station and along both sides of the line, thinner toward it.
                for (int i = 0; i < 230; i++)
                {
                    double up = -58.0 + 150.0 * random.NextDouble(), right = -95.0 + 190.0 * random.NextDouble();
                    float size = 0.75f + 0.45f * (float)random.NextDouble(), turn = 360f * (float)random.NextDouble();
                    int kind = random.Next(meshes.Count);
                    if (Math.Abs(right) < (up < -14.0 ? 0.0 : up < 14.0 ? 15.0 : 11.0)) continue;
                    if (right > 0.0 && up > 6.0) continue; // where the camera stands
                    var p = OnLine(up, right);
                    if (!_frame.Contains(p)) continue;
                    var world = _frame.MapToWorld(p, _query.HeightAt(p) - 0.2);
                    var tree = Add("Tree", meshes[kind]).transform;
                    tree.SetPositionAndRotation(new Vector3((float)world.X, (float)world.Y, (float)world.Z), Quaternion.Euler(0f, turn, 0f));
                    tree.localScale = Vector3.one * size;
                }
            }

            GameObject Add(string name, Mesh mesh)
            {
                var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
                go.transform.SetParent(_root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                return go;
            }

            public Texture2D Photograph()
            {
                var holder = new GameObject("Camera") { hideFlags = HideFlags.HideAndDontSave };
                holder.transform.SetParent(_root.transform, false);
                var camera = holder.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << Layer;
                camera.fieldOfView = 27f;
                camera.nearClipPlane = 0.5f;
                camera.farClipPlane = 600f;
                camera.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.62f, 0.76f, 0.92f);

                // From up the line and outside it, looking back down at the chair, its station behind.
                var rotation = Quaternion.Euler(5f, _uphill + 180f + 47f, 0f);
                var focus = _hero.position + new Vector3(0f, -1.75f, 0f) + rotation * new Vector3(-0.75f, 0.1f, 0f);
                camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * 11.2f, rotation);

                // Twice the size, then halved: smooth edges whatever the quality settings.
                var large = RenderTexture.GetTemporary(new RenderTextureDescriptor(2 * Width, 2 * Height, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 });
                var small = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 0) { sRGB = true });
                var previous = RenderTexture.active;
                try
                {
                    large.filterMode = FilterMode.Bilinear;
                    camera.targetTexture = large;
                    camera.Render();
                    camera.targetTexture = null;
                    Graphics.Blit(large, small);
                    RenderTexture.active = small;
                    var picture = new Texture2D(Width, Height, TextureFormat.RGB24, false) { name = "Lift picture", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                    picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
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
                _view?.Destroy();
                foreach (var o in _made) Release(o);
                _made.Clear();
                // At once, so that no camera of the game ever sees it.
                UnityEngine.Object.DestroyImmediate(_root);
            }
        }
    }
}
