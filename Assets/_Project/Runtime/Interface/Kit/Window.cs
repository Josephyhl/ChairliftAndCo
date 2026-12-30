using System;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>One side of a window, behind its own tab.</summary>
    public abstract class Page : VisualElement
    {
        protected Page(UiContext ui)
        {
            Ui = ui;
            pickingMode = PickingMode.Ignore;
            this.Class("page");
        }

        protected UiContext Ui { get; }

        /// <summary>Called when the page comes up, before its first <see cref="Refresh"/>.</summary>
        public virtual void Opened()
        {
        }

        /// <summary>Brings the figures up to date; called a few times a second while it shows.</summary>
        public abstract void Refresh();

        /// <summary>A small heading.</summary>
        protected static Label Heading(string text) => Kit.Text(text, "caps page__heading");

        /// <summary>A list that scrolls when it is longer than its place.</summary>
        protected static ScrollView List() => new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden }.Class("list");
    }

    /// <summary>A window over the mountain: a snow plate with a colored header it can be dragged by, tabs and a close button.</summary>
    public class Window : VisualElement
    {
        public const float HeaderHeight = 68f;

        /// <summary>Windows stand this far left of the middle, so the widest leave a gap to the card at the right edge.</summary>
        const float LeftOfMiddle = 14f;

        /// <summary>What stays between the edge of the screen and a window that had to go aside.</summary>
        const float EdgeGap = 8f;

        readonly Plate _plate;
        readonly Label _title;
        readonly Page[] _pages;
        readonly float _width;
        float _clearLeft;
        Vector2 _grab, _at, _size;
        bool _dragging, _moved;

        public Window(string icon, string title, Tone tone, float width, float height, Action close, params (string Name, Page Page)[] pages)
        {
            this.Class("window pop");
            style.width = _width = width;
            if (height > 0f) style.height = height;
            style.marginLeft = -0.5f * width - LeftOfMiddle;
            _plate = new Plate(PlateLook.Snow, 22f, true, title.Length * 7 + 3).Header(tone, HeaderHeight).Class("window__plate").Solid();
            _title = Kit.Text(title, "window__title");
            var header = Kit.Box("window__header", new Icon(icon, 44f, tone.On), _title);
            header.pickingMode = PickingMode.Position;
            _pages = new Page[pages.Length];
            Body = Kit.Box("window__body");
            if (pages.Length > 0)
            {
                var names = new string[pages.Length];
                for (int i = 0; i < pages.Length; i++)
                {
                    names[i] = pages[i].Name;
                    _pages[i] = pages[i].Page;
                    Body.Add(_pages[i]);
                    _pages[i].Show(false);
                }

                Tabs = new TabStrip(Turn, names);
                if (pages.Length > 1) header.Add(Tabs);
            }

            header.Add(Kit.Spring());
            header.Add(new PuffButton(Palette.Red, close, 12f, 4f).Size(42f, 44f).Holding(new Icon("cross", 26f)));
            _plate.With(header, Body);
            Add(_plate);
            this.Show(false);
            header.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || e.target is Button) return;
                _dragging = true;
                _grab = (Vector2)e.position - worldBound.position;
                _size = layout.size;
                header.CapturePointer(e.pointerId);
            });
            header.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_dragging) MoveTo(parent.WorldToLocal((Vector2)e.position - _grab));
            });
            header.RegisterCallback<PointerUpEvent>(e =>
            {
                _dragging = false;
                header.ReleasePointer(e.pointerId);
            });
            header.RegisterCallback<PointerCaptureOutEvent>(e => _dragging = false);
            // Where it was dragged to may lie outside once the screen or the size of the interface has changed.
            RegisterCallback<AttachToPanelEvent>(e => parent?.RegisterCallback<GeometryChangedEvent>(p =>
            {
                if (!_moved) Place();
                else if (IsOpen) MoveTo(_at);
            }));
        }

        protected TabStrip Tabs { get; }
        protected VisualElement Body { get; }

        public string Title { get => _title.text; protected set => _title.text = value; }

        public bool IsOpen { get; private set; }

        /// <summary>Whether the player holds a window by its header.</summary>
        public static bool IsHeld(IPanel panel) => panel?.GetCapturingElement(PointerId.mousePointerId) is VisualElement held && held.ClassListContains("window__header");

        /// <summary>The page that shows, or −1 in a window without any.</summary>
        public int Current => Tabs?.Current ?? -1;

        /// <summary>What a page is opened with, or null.</summary>
        public VisualElement TabOf(int page) => Tabs?.Tab(page);

        /// <summary>How much of the screen's left side it leaves in sight, as far as it still fits beside it. Where the player has dragged it to counts more.</summary>
        public float ClearLeft
        {
            set
            {
                _clearLeft = value;
                if (!_moved) Place();
            }
        }

        /// <summary>Turns to a page; the window has to be opened too.</summary>
        public void Turn(int index)
        {
            if (Tabs == null) return;
            if (Tabs.Current != index)
            {
                Tabs.Open(index);
                return;
            }

            for (int i = 0; i < _pages.Length; i++) _pages[i].Show(i == index);
            _pages[index].Opened();
            _pages[index].Refresh();
        }

        /// <summary>Brings the figures up to date; called a few times a second while open.</summary>
        public virtual void Refresh()
        {
            if (Current >= 0) _pages[Current].Refresh();
        }

        public virtual void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            this.Sound(Cue.Open);
            this.Show(true);
            if (_moved && parent != null) // back where it was dragged to, but whole: a strip at the edge would look as if nothing had opened
                MoveTo(new Vector2(Mathf.Clamp(_at.x, 0f, Mathf.Max(0f, parent.layout.width - _size.x)), Mathf.Clamp(_at.y, 0f, Mathf.Max(0f, parent.layout.height - _size.y))));
            if (Tabs != null) Turn(Math.Max(0, Tabs.Current));
            Refresh();
            schedule.Execute(() => AddToClassList("pop--in"));
        }

        public virtual void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            this.Sound(Cue.Close);
            RemoveFromClassList("pop--in");
            this.Show(false);
        }

        /// <summary>In the middle, or as far to the right as <see cref="ClearLeft"/> asks for.</summary>
        void Place()
        {
            float screen = parent?.layout.width ?? 0f, left = 0.5f * (screen - _width) - LeftOfMiddle;
            if (screen > 0f) style.marginLeft = Mathf.Max(left, Mathf.Min(_clearLeft, screen - _width - EdgeGap)) - 0.5f * screen;
        }

        /// <summary>Puts it somewhere else, as far as enough of its header stays on the screen to take hold of.</summary>
        void MoveTo(Vector2 at)
        {
            if (parent == null) return;
            _moved = true;
            _at = new Vector2(Mathf.Clamp(at.x, 120f - _size.x, parent.layout.width - 120f), Mathf.Clamp(at.y, 0f, parent.layout.height - HeaderHeight));
            style.left = _at.x;
            style.top = _at.y;
            style.marginLeft = 0f;
        }
    }
}
