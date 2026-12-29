using System;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// A picture of the mountain as the player looks at it (12B.7), for a save: the game's own camera, drawn once more into 16:9. The interface, the
    /// pointer and the readouts are not part of what a camera sees, so they are not in it.
    /// </summary>
    public sealed class GamePicture
    {
        public const int Width = 640, Height = 360;
        const int Quality = 82, MostBytes = 512 * 1024;

        readonly Camera _camera;

        public GamePicture(Camera camera) => _camera = camera;

        /// <summary>As a file, for <c>ICampaign.TakePicture</c>.</summary>
        public byte[] AsJpeg()
        {
            var picture = Take();
            if (picture == null) return null;
            byte[] bytes = picture.EncodeToJPG(Quality);
            UnityEngine.Object.Destroy(picture);
            return bytes.Length <= MostBytes ? bytes : null;
        }

        /// <summary>To look at; the caller destroys it.</summary>
        public Texture2D Take()
        {
            if (_camera == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            var large = RenderTexture.GetTemporary(new RenderTextureDescriptor(2 * Width, 2 * Height, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 });
            var small = RenderTexture.GetTemporary(new RenderTextureDescriptor(Width, Height, RenderTextureFormat.ARGB32, 0) { sRGB = true });
            RenderTexture active = RenderTexture.active, target = _camera.targetTexture;
            try
            {
                large.filterMode = FilterMode.Bilinear;
                _camera.targetTexture = large; // the angle from top to bottom stays, so what was in the middle still is
                _camera.Render();
                Graphics.Blit(large, small);
                RenderTexture.active = small;
                var picture = new Texture2D(Width, Height, TextureFormat.RGB24, false) { name = "Picture of the game", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                picture.Apply(false, false);
                return picture;
            }
            finally
            {
                _camera.targetTexture = target;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(large);
                RenderTexture.ReleaseTemporary(small);
            }
        }
    }
}
