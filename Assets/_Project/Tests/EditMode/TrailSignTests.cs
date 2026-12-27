using System.Linq;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Construction;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>Step 3.9: trail signs as named panels — geometry, lettering and what actually renders.</summary>
    public class TrailSignTests
    {
        const int Width = 480, Height = 270;
        GameObject _root;
        TrailSigns _signs;
        bool _async;

        [SetUp]
        public void SetUp()
        {
            _async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            _root = new GameObject("Signs (test)");
            _signs = new TrailSigns();
            Assume.That(_signs.Material, Is.Not.Null, "panel shader");
            Assume.That(_signs.TextMaterial, Is.Not.Null, "text shader");
            Assume.That(_signs.Font, Is.Not.Null, "an OS font");
        }

        [TearDown]
        public void TearDown()
        {
            _signs.Destroy();
            Object.DestroyImmediate(_root);
            ShaderUtil.allowAsyncCompilation = _async;
        }

        [Test]
        public void Panel_GrowsWithTheName_AndKeepsTheBadge()
        {
            var a = _signs.Create(_root.transform, "a");
            var b = _signs.Create(_root.transform, "b");
            _signs.Place(a, DifficultyLevel.Blue, "Fox", Vector3.zero, 0f);
            _signs.Place(b, DifficultyLevel.Blue, "Fox Run Traverse", Vector3.zero, 0f);
            Assert.Greater(_signs.WidthOf(b), _signs.WidthOf(a) + 5f);
            float badge = TrailSigns.PanelHeightMeters - 2 * TrailSigns.PaddingMeters;
            float expected = 3 * TrailSigns.PaddingMeters + badge + _signs.MeasureText("Fox Run Traverse");
            Assert.AreEqual(expected, _signs.WidthOf(b), 1e-4f);
            var bounds = b.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.AreEqual(_signs.WidthOf(b), bounds.size.x, 0.01f);
            Assert.AreEqual(TrailSigns.PostHeightMeters + TrailSigns.PanelHeightMeters, bounds.max.y, 0.01f);
            Assert.AreEqual(0f, bounds.min.y, 0.01f, "posts stand on the ground");
            Assert.AreEqual("Fox Run Traverse", _signs.LabelOf(b));

            _signs.Place(a, DifficultyLevel.Green, "", Vector3.zero, 0f);
            Assert.AreEqual(TrailSigns.PanelHeightMeters, _signs.WidthOf(a), 1e-4f, "no name: a square badge panel");
        }

        [Test]
        public void Lettering_ReadsLeftToRight_OnBothFaces()
        {
            var sign = _signs.Create(_root.transform, "s");
            _signs.Place(sign, DifficultyLevel.Black, "AB", Vector3.zero, 0f);
            var mesh = _signs.TextMeshOf(sign);
            Assert.IsNotNull(mesh);
            var v = mesh.vertices;
            var t = mesh.triangles;
            Assert.AreEqual(16, v.Length, "two glyph quads per face");
            // Front (+Z): the viewer's right is −X, so 'A' (first quad) is at larger X than 'B'.
            Assert.Greater(v[0].z, 0f);
            Assert.Greater(v[0].x, v[4].x);
            // Back (−Z): the viewer's right is +X.
            Assert.Less(v[8].z, 0f);
            Assert.Less(v[8].x, v[12].x);
            for (int i = 0; i < t.Length; i += 3)
            {
                var n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                Assert.Greater(n.z * Mathf.Sign(v[t[i]].z), 0f, "each glyph faces outward");
            }

            float top = TrailSigns.PostHeightMeters + TrailSigns.PanelHeightMeters, bottom = TrailSigns.PostHeightMeters;
            Assert.IsTrue(v.All(p => p.y > bottom && p.y < top), "letters sit on the panel");
            Assert.IsTrue(v.All(p => Mathf.Abs(p.x) < _signs.WidthOf(sign) / 2f), "and within its width");
        }

        [Test]
        public void Release_DestroysTheSignAndItsMeshes()
        {
            var sign = _signs.Create(_root.transform, "s");
            _signs.Place(sign, DifficultyLevel.Green, "Fox", Vector3.zero, 0f);
            var panel = sign.GetComponent<MeshFilter>().sharedMesh;
            var text = _signs.TextMeshOf(sign);
            _signs.Release(sign);
            Assert.IsTrue(sign == null);
            Assert.IsTrue(panel == null);
            Assert.IsTrue(text == null);
            Assert.IsNull(_signs.LabelOf(sign));
        }

        [TestCase(DifficultyLevel.Green, 0f)]
        [TestCase(DifficultyLevel.Blue, 180f)]
        [TestCase(DifficultyLevel.DoubleBlack, 0f)]
        public void Renders_ColoredPanel_WhiteBadge_AndWhiteName_FromBothSides(DifficultyLevel level, float viewFrom)
        {
            var sign = _signs.Create(_root.transform, "s");
            _signs.Place(sign, level, "WWWWWW", Vector3.zero, 0f);
            float width = _signs.WidthOf(sign);
            var cameraObject = new GameObject("Camera (sign test)");
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(1f, 0f, 1f); // magenta: matches no sign color
            camera.nearClipPlane = 0.3f;
            var target = new RenderTexture(Width, Height, 24);
            camera.targetTexture = target;
            var center = new Vector3(0f, TrailSigns.PostHeightMeters + TrailSigns.PanelHeightMeters / 2f, 0f);
            // Front faces +Z: look from +Z toward −Z (viewFrom 0), or from −Z (viewFrom 180).
            var rotation = Quaternion.Euler(0f, 180f + viewFrom, 0f);
            float distance = width * 1.2f / (2f * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2f) * camera.aspect);
            camera.transform.SetPositionAndRotation(center - rotation * Vector3.forward * distance, rotation);
            camera.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            var pixels = texture.GetPixels32();
            Object.DestroyImmediate(texture);
            camera.targetTexture = null;
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(cameraObject);

            // Name: white pixels right of the badge (on the viewer's right side of the panel).
            int white = 0, whiteLeft = 0, panel = 0;
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var c = pixels[y * Width + x];
                bool isWhite = c.r > 200 && c.g > 200 && c.b > 200;
                if (isWhite)
                {
                    if (x > Width / 2) white++;
                    else whiteLeft++;
                }

                bool magenta = c.r > 200 && c.b > 200 && c.g < 60;
                if (!magenta && !isWhite) panel++;
            }

            TestContext.WriteLine($"{level} from {viewFrom}°: white right {white}, white left {whiteLeft}, other {panel}");
            Assert.Greater(white, 400, "the name renders in white on the right half");
            Assert.Greater(whiteLeft, 200, "the white badge renders on the left");
            Assert.Greater(panel, 4000, "the colored panel renders");
        }
    }
}
