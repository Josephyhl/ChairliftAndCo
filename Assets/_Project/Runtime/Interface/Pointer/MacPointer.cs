#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The pointer as a Mac wants it: one <c>NSCursor</c> for each look that holds the same picture for plain and Retina screens and
    /// for enlarged pointers. The engine's own <see cref="Cursor.SetCursor(Texture2D, Vector2, CursorMode)"/> gives the system a
    /// single picture of one pixel to a point, which a Retina screen shows blurred; it is only there for the moments in which the
    /// engine puts back its own.
    /// </summary>
    sealed class MacPointer : IPointerScreen
    {
        const string ObjC = "/usr/lib/libobjc.dylib";

        /// <summary>Pixels to a point: plain screens, Retina screens, and Retina screens with the pointer enlarged in the settings.</summary>
        static readonly int[] Densities = { 1, 2, 4 };

        readonly IntPtr[] _cursors = new IntPtr[PointerArt.Looks];
        readonly IntPtr _class = objc_getClass("NSCursor"), _current = sel_registerName("currentCursor"), _set = sel_registerName("set");
        Texture2D _plain;

        MacPointer()
        {
        }

        public static bool TryCreate(PointerArt art, out IPointerScreen screen)
        {
            var mac = new MacPointer();
            screen = mac;
            try
            {
                for (int i = 0; i < mac._cursors.Length; i++) mac._cursors[i] = Make(art, (PointerLook)i);
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                Debug.LogWarning("The pointer falls back to the engine's: " + e.Message);
            }

            if (Array.IndexOf(mac._cursors, IntPtr.Zero) < 0)
            {
                mac._plain = art.Picture(PointerLook.Arrow, PointerArt.Points);
                Cursor.SetCursor(mac._plain, PointerArt.HotSpot(PointerLook.Arrow), CursorMode.Auto);
                return true;
            }

            mac.Release();
            screen = null;
            return false;
        }

        public void Show(PointerLook look, bool inside)
        {
            IntPtr shown = Send(_class, _current), own = _cursors[(int)look];
            if (inside)
            {
                if (shown != own) Send(own, _set);
            }
            else if (Array.IndexOf(_cursors, shown) >= 0) Send(Send(_class, sel_registerName("arrowCursor")), _set); // over another window it is not ours
        }

        public void Dispose()
        {
            Show(PointerLook.Arrow, false);
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            UnityEngine.Object.Destroy(_plain);
            Release();
        }

        void Release()
        {
            for (int i = 0; i < _cursors.Length; i++)
            {
                if (_cursors[i] != IntPtr.Zero) Send(_cursors[i], sel_registerName("release"));
                _cursors[i] = IntPtr.Zero;
            }
        }

        static IntPtr Make(PointerArt art, PointerLook look)
        {
            IntPtr alloc = sel_registerName("alloc"), release = sel_registerName("release");
            var size = new Pair { X = PointerArt.Points, Y = PointerArt.Points };
            IntPtr image = Send(Send(objc_getClass("NSImage"), alloc), sel_registerName("initWithSize:"), size);
            foreach (int density in Densities)
            {
                var picture = art.Picture(look, PointerArt.Points * density);
                byte[] png = picture.EncodeToPNG();
                UnityEngine.Object.Destroy(picture);
                IntPtr data = Send(objc_getClass("NSData"), sel_registerName("dataWithBytes:length:"), png, (UIntPtr)png.Length);
                IntPtr part = Send(Send(objc_getClass("NSBitmapImageRep"), alloc), sel_registerName("initWithData:"), data);
                if (part == IntPtr.Zero) continue;
                Send(part, sel_registerName("setSize:"), size); // as large as the others, only finer
                Send(image, sel_registerName("addRepresentation:"), part);
                Send(part, release);
            }

            var spot = PointerArt.HotSpot(look);
            IntPtr cursor = Send(Send(objc_getClass("NSCursor"), alloc), sel_registerName("initWithImage:hotSpot:"), image, new Pair { X = spot.x, Y = spot.y });
            Send(image, release);
            return cursor;
        }

        /// <summary>NSPoint and NSSize.</summary>
        [StructLayout(LayoutKind.Sequential)]
        struct Pair
        {
            public double X, Y;
        }

        [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
        [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr to, IntPtr message);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr to, IntPtr message, IntPtr a);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr to, IntPtr message, Pair a);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr to, IntPtr message, IntPtr a, Pair b);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr Send(IntPtr to, IntPtr message, byte[] a, UIntPtr b);
    }
}
#endif
