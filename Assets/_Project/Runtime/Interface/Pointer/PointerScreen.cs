using System;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>Puts the pointer's pictures on the screen; there is one way for each kind of system.</summary>
    public interface IPointerScreen : IDisposable
    {
        /// <param name="inside">The pointer is over the game and the game is in front; elsewhere it belongs to others.</param>
        void Show(PointerLook look, bool inside);
    }

    public static class PointerScreen
    {
        public static IPointerScreen For(PointerArt art)
        {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            if (MacPointer.TryCreate(art, out var mac)) return mac;
#endif
            return new UnityPointer(art);
        }
    }

    /// <summary>The engine's way: the system's own pointer with a picture of ours, as large as the screen's resolution asks for.</summary>
    public sealed class UnityPointer : IPointerScreen
    {
        readonly Texture2D[] _pictures = new Texture2D[PointerArt.Looks];
        readonly float _pixels; // to a point
        PointerLook? _shown;

        public UnityPointer(PointerArt art)
        {
            // A Mac takes a pixel of the picture for a point whatever the screen; Windows takes it for a pixel and has 96 to the inch at normal size.
            bool mac = Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.OSXPlayer;
            _pixels = mac || !(Screen.dpi > 0f) ? 1f : Mathf.Clamp(Screen.dpi / 96f, 1f, 3f);
            int side = Mathf.RoundToInt(PointerArt.Points * _pixels);
            for (int i = 0; i < _pictures.Length; i++) _pictures[i] = art.Picture((PointerLook)i, side);
        }

        public void Show(PointerLook look, bool inside)
        {
            if (_shown == look) return;
            _shown = look;
            Cursor.SetCursor(_pictures[(int)look], PointerArt.HotSpot(look) * _pixels, CursorMode.Auto);
        }

        public void Dispose()
        {
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            foreach (var picture in _pictures)
                if (Application.isPlaying) UnityEngine.Object.Destroy(picture);
                else UnityEngine.Object.DestroyImmediate(picture);
        }
    }
}
