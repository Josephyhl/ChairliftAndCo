using System;
using ChairliftCo.Runtime.Construction;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>What the pointer looks like, in the order of its pictures (A14).</summary>
    public enum PointerLook
    {
        Arrow,

        /// <summary>A ski glove pointing: a click does something here.</summary>
        Hand,

        /// <summary>The glove closed: the mountain, a window or something being built is dragged along.</summary>
        Grab,

        /// <summary>The view is being turned.</summary>
        Turn,

        /// <summary>A name can be typed here.</summary>
        Text,
    }

    /// <summary>A button that at times has nothing to do; the pointer does not promise anything there.</summary>
    public interface IIdleButton
    {
        bool Idle { get; }
    }

    /// <summary>
    /// The game's own pointer (A14, D110): chooses how it looks by what a click or drag would do where it is. It only shows; what
    /// happens is up to the interface, the tools and the camera.
    /// </summary>
    public sealed class GamePointer : IDisposable
    {
        /// <summary>The class of what can be clicked without being a button; see <see cref="Kit.OnClick{T}"/>.</summary>
        public const string Clickable = "clickable";

        /// <summary>The strip of pictures; the interface's style sheet says which.</summary>
        static readonly CustomStyleProperty<Texture2D> Pictures = new CustomStyleProperty<Texture2D>("--pointer-pictures");

        readonly UiContext _ui;
        readonly VisualElement _root;
        readonly WorldPicker _picker;
        IPointerScreen _screen;

        /// <param name="picker">Null in the title, where there is nothing to click but the menu.</param>
        public GamePointer(UiContext ui, VisualElement root, WorldPicker picker)
        {
            _ui = ui;
            _root = root;
            _picker = picker;
        }

        public PointerLook Look { get; private set; }

        /// <summary>The pictures are there, so the pointer is the game's own.</summary>
        public bool HasPictures => _screen != null;

        /// <summary>Every frame, once the picker knows what the pointer is on.</summary>
        public void Step(in PointerFrame frame)
        {
            if (_screen == null && _root.customStyle.TryGetValue(Pictures, out var strip) && strip != null) _screen = PointerScreen.For(new PointerArt(strip));
            Look = LookAt(frame);
            _screen?.Show(Look, frame.HasPointer && Application.isFocused);
        }

        /// <summary>Gives the system its own pointer back.</summary>
        public void Dispose()
        {
            _screen?.Dispose();
            _screen = null;
        }

        PointerLook LookAt(in PointerFrame frame)
        {
            if (_picker == null) return !frame.HasPointer ? PointerLook.Arrow : Window.IsHeld(_root.panel) ? PointerLook.Grab : Over(_root.panel?.Pick(_ui.OnInterface(frame.Position, _root)));
            // What is held keeps the pointer's look, whatever it passes over.
            if (_ui.Controller.Turning) return PointerLook.Turn;
            if (_ui.Controller.Dragging || _ui.Lifts.IsDragging || _ui.Trails.IsDragging || Window.IsHeld(_root.panel)) return PointerLook.Grab;
            if (!frame.HasPointer) return PointerLook.Arrow;
            if (frame.OverUi) return Over(_root.panel?.Pick(_ui.OnInterface(frame.Position, _root)));
            return _picker.Hovered != null || _ui.Lifts.HoveredTerminal.HasValue || _ui.Trails.HoveredPoint >= 0 ? PointerLook.Hand : PointerLook.Arrow;
        }

        /// <summary>The look over a part of the interface: that of the nearest thing around it that takes a click or letters.</summary>
        public static PointerLook Over(VisualElement part)
        {
            for (var e = part; e != null; e = e.hierarchy.parent)
            {
                if (e is TextField) return PointerLook.Text;
                if (e is Button || e.ClassListContains(Clickable)) return e.enabledInHierarchy && !(e is IIdleButton { Idle: true }) ? PointerLook.Hand : PointerLook.Arrow;
            }

            return PointerLook.Arrow;
        }
    }
}
