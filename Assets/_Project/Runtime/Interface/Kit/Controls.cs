using System;
using System.Collections.Generic;
using ChairliftCo.Runtime.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>A number with − and + buttons that repeat while held.</summary>
    public sealed class Stepper : VisualElement
    {
        readonly Label _value;
        readonly PuffButton _less, _more;

        public Stepper(Action<int> step, float valueWidth = 84f, float size = 38f)
        {
            pickingMode = PickingMode.Ignore;
            this.Class("row");
            _less = Knob("minus", -1, step, size);
            _more = Knob("plus", 1, step, size);
            _value = Kit.Text("", "stepper__value").Wide(valueWidth);
            this.With(_less, _value, _more);
        }

        public PuffButton Less => _less;
        public PuffButton More => _more;

        public Stepper Set(string text)
        {
            _value.text = text;
            return this;
        }

        static PuffButton Knob(string icon, int direction, Action<int> step, float size)
        {
            // Held down it goes on by itself after a moment, faster the longer it is held.
            int held = 0;
            IVisualElementScheduledItem repeat = null;
            PuffButton knob = null;
            void Go(int times)
            {
                knob.Sound(direction > 0 ? Cue.StepUp : Cue.StepDown);
                for (int i = 0; i < times; i++) step(direction);
            }

            knob = new PuffButton(Palette.Blue, () => { if (held == 0) Go(1); }, 11f, 4f) { Voice = null }.Size(size, size + 2f).Holding(new Icon(icon, size * 0.56f));
            knob.RegisterCallback<PointerDownEvent>(e =>
            {
                held = 0;
                repeat?.Pause();
                repeat = knob.schedule.Execute(() =>
                {
                    if (knob.Blocked != null) return;
                    Go(++held > 24 ? 5 : held > 10 ? 2 : 1);
                }).StartingIn(420).Every(90);
            }, TrickleDown.TrickleDown);
            void Stop() { repeat?.Pause(); repeat = null; }
            knob.RegisterCallback<PointerUpEvent>(e => Stop(), TrickleDown.TrickleDown);
            knob.RegisterCallback<PointerLeaveEvent>(e => Stop());
            knob.RegisterCallback<PointerCaptureOutEvent>(e => Stop());
            return knob;
        }
    }

    /// <summary>A row of tabs of which one is open.</summary>
    public sealed class TabStrip : VisualElement
    {
        readonly List<Button> _tabs = new List<Button>();
        readonly Action<int> _open;

        public TabStrip(Action<int> open, params string[] names)
        {
            _open = open;
            this.Class("tabs");
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                var tab = new Button(() =>
                {
                    this.Sound(Cue.Choose);
                    Open(index);
                }) { text = names[i], focusable = false };
                tab.ClearClassList();
                tab.Class("tab");
                _tabs.Add(tab);
                Add(tab);
            }
        }

        public int Current { get; private set; } = -1;

        public Button Tab(int index) => _tabs[index];

        public void Open(int index)
        {
            if (index == Current) return;
            Current = index;
            for (int i = 0; i < _tabs.Count; i++) _tabs[i].EnableInClassList("tab--on", i == index);
            _open(index);
        }
    }

    /// <summary>A small rounded switch.</summary>
    public sealed class Switch : Button
    {
        readonly Action<bool> _changed;
        readonly VisualElement _knob;
        bool _on;

        public Switch(Action<bool> changed)
        {
            _changed = changed;
            focusable = false;
            ClearClassList();
            this.Class("switch");
            _knob = Kit.Box("switch__knob");
            hierarchy.Add(_knob);
            clicked += () =>
            {
                Set(!_on);
                this.Sound(_on ? Cue.SwitchOn : Cue.SwitchOff);
                _changed(_on);
            };
        }

        public Switch Set(bool on)
        {
            _on = on;
            EnableInClassList("switch--on", on);
            return this;
        }
    }
}
