using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>One figure with its name and icon.</summary>
    public sealed class Fact : VisualElement
    {
        readonly Icon _icon;
        readonly Label _name, _value;

        public Fact(string icon, string name)
        {
            pickingMode = PickingMode.Ignore;
            this.Class("fact");
            _icon = new Icon(icon, 26f, Palette.SoftInk);
            _name = Kit.Text(name, "fact__name");
            _value = Kit.Text("—", "fact__value");
            this.With(_icon, Kit.Column(_name, _value).Margin(left: 9f));
        }

        public Fact Set(string value, Color? color = null)
        {
            _value.text = value;
            _value.style.color = color ?? Palette.Ink;
            return this;
        }

        public Fact Named(string name, string icon = null)
        {
            _name.text = name;
            if (icon != null) _icon.Show(icon);
            return this;
        }
    }

    /// <summary>A line with a name on the left and an amount on the right.</summary>
    public sealed class Line : VisualElement
    {
        readonly Label _name, _value;

        public Line(string name, string value = "", string classes = null)
        {
            pickingMode = PickingMode.Ignore;
            this.Class("line").Class(classes);
            _name = Kit.Text(name, "line__name");
            _value = Kit.Text(value, "line__value");
            this.With(_name, Kit.Spring(), _value);
        }

        public Line Set(string value, Color? color = null)
        {
            _value.text = value;
            _value.style.color = color ?? Palette.Ink;
            return this;
        }

        public Line Set(string name, string value, Color? color = null)
        {
            _name.text = name;
            return Set(value, color);
        }
    }

    public enum NoteKind
    {
        Error,
        Warning,
        Info,
        Good,
    }

    /// <summary>A list of short remarks, each with its sign; reuses its rows.</summary>
    public sealed class Notes : VisualElement
    {
        readonly List<(VisualElement Row, Icon Icon, Label Text)> _rows = new List<(VisualElement, Icon, Label)>();
        int _used;

        public Notes()
        {
            pickingMode = PickingMode.Ignore;
            this.Class("notes");
        }

        public Notes Begin()
        {
            _used = 0;
            return this;
        }

        public Notes Say(NoteKind kind, string text)
        {
            if (string.IsNullOrEmpty(text)) return this;
            if (_used == _rows.Count)
            {
                var icon = new Icon("info", 20f);
                var label = Kit.Text("", "wrap note__text");
                var row = Kit.Box("note", icon, label);
                Add(row);
                _rows.Add((row, icon, label));
            }

            var at = _rows[_used++];
            at.Text.text = Words.Sentence(text);
            at.Icon.Show(kind == NoteKind.Error ? "cross" : kind == NoteKind.Warning ? "warning" : kind == NoteKind.Good ? "check" : "info");
            at.Icon.Tint(kind == NoteKind.Error ? Palette.Bad : kind == NoteKind.Warning ? Palette.Amber.Dark : kind == NoteKind.Good ? Palette.Good : Palette.Blue.Main);
            at.Row.Show(true);
            return this;
        }

        public void End()
        {
            for (int i = _used; i < _rows.Count; i++) _rows[i].Row.Show(false);
            this.Show(_used > 0);
        }
    }
}
