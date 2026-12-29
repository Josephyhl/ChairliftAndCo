using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace ChairliftCo.Core.Saves
{
    /// <summary>The bytes are not what a save can hold.</summary>
    public sealed class SaveFormatException : Exception
    {
        public SaveFormatException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Writes plain data and reads it back, the same on every platform and to the last bit (M12.2). Plain data are the public fields of
    /// [Serializable] classes and structs: numbers, bool, text, dates, enums, and arrays and nestings of them. The bytes begin with the names and kinds of
    /// all fields, so a later version of the game reads an earlier one's: a field that is new keeps its default, one that is gone is passed over.
    /// They never name a type: what is made is what the reader asks for, and nothing else. A text that comes again is written once.
    /// </summary>
    public static class StateFormat
    {
        /// <summary>No more elements than this in all arrays of texts, classes and structs together, whatever the bytes say. Arrays of numbers are as long as their bytes.</summary>
        public const int MostElements = 20_000_000;

        const int LongestText = 1 << 16, MostFields = 512, MostLayouts = 1024, Deepest = 32;

        enum Kind : byte
        {
            Bool,
            Byte,
            Int,
            Long,
            ULong,
            Float,
            Double,
            Text,
            Date,
            Array,
            Class,
            Struct,
            Maybe,
        }

        /// <summary>What a field holds; <see cref="Of"/> for arrays and nullable values, <see cref="Layout"/> for classes and structs.</summary>
        sealed class Shape
        {
            public Kind Kind;
            public Shape Of;
            public Layout Layout;
            public Type Type; // null in what was read from bytes
        }

        sealed class Layout
        {
            public string[] Names;
            public Shape[] Shapes;
            public FieldInfo[] Fields; // of the type; null in what was read from bytes
        }

        static readonly Dictionary<Type, Shape> Known = new Dictionary<Type, Shape>();

        static Shape ShapeOf(Type type)
        {
            lock (Known)
            {
                if (Known.TryGetValue(type, out var known)) return known;
                var shape = new Shape { Type = type };
                if (type == typeof(bool)) shape.Kind = Kind.Bool;
                else if (type == typeof(byte)) shape.Kind = Kind.Byte;
                else if (type == typeof(int) || type.IsEnum && Enum.GetUnderlyingType(type) == typeof(int)) shape.Kind = Kind.Int;
                else if (type == typeof(long)) shape.Kind = Kind.Long;
                else if (type == typeof(ulong)) shape.Kind = Kind.ULong;
                else if (type == typeof(float)) shape.Kind = Kind.Float;
                else if (type == typeof(double)) shape.Kind = Kind.Double;
                else if (type == typeof(string)) shape.Kind = Kind.Text;
                else if (type == typeof(DateTime)) shape.Kind = Kind.Date;
                else if (type.IsArray && type.GetArrayRank() == 1)
                {
                    shape.Kind = Kind.Array;
                    shape.Of = ShapeOf(type.GetElementType());
                }
                else if (Nullable.GetUnderlyingType(type) is Type inner)
                {
                    shape.Kind = Kind.Maybe;
                    shape.Of = ShapeOf(inner);
                }
                else if (IsTuple(type) || type.IsSerializable && !type.IsAbstract && !type.IsPrimitive && !type.IsGenericType && type.Namespace != null && !type.Namespace.StartsWith("System", StringComparison.Ordinal))
                {
                    shape.Kind = type.IsValueType ? Kind.Struct : Kind.Class;
                    Known[type] = shape; // before its fields, which may hold it again
                    var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => !f.IsNotSerialized).OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
                    if (fields.Length == 0) throw new NotSupportedException(type + " has nothing to save: it needs public fields.");
                    shape.Layout = new Layout { Fields = fields, Names = fields.Select(f => f.Name).ToArray() };
                    shape.Layout.Shapes = fields.Select(f => ShapeOf(f.FieldType)).ToArray();
                }
                else throw new NotSupportedException(type + " is not plain data.");

                Known[type] = shape;
                return shape;
            }
        }

        /// <summary>(int, double, …): a row of a table that needs no type of its own.</summary>
        static bool IsTuple(Type type) => type.IsGenericType && type.IsValueType && type.FullName.StartsWith("System.ValueTuple`", StringComparison.Ordinal);

        public static byte[] Write<T>(T state) where T : class
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, new UTF8Encoding(false))) // half a letter becomes a sign for one: no name may keep a game from being saved
            {
                var root = ShapeOf(typeof(T));
                Describe(writer, root, new Dictionary<Layout, int>());
                Put(writer, root, state, new Dictionary<string, int>());
            }

            return stream.ToArray();
        }

        /// <summary>Whether these bytes have just the fields the type has today. Others are read as well, but would be written in other bytes.</summary>
        public static bool IsCurrent<T>(byte[] bytes) where T : class
        {
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, new UTF8Encoding(false))) Describe(writer, ShapeOf(typeof(T)), new Dictionary<Layout, int>());
            byte[] fields = stream.ToArray();
            return bytes.Length > fields.Length && bytes.AsSpan(0, fields.Length).SequenceEqual(fields);
        }

        static void Describe(BinaryWriter to, Shape shape, Dictionary<Layout, int> told)
        {
            to.Write((byte)shape.Kind);
            if (shape.Of != null) Describe(to, shape.Of, told);
            if (shape.Layout == null) return;
            bool known = told.TryGetValue(shape.Layout, out int index);
            to.Write(known ? index : told.Count);
            if (known) return;
            told.Add(shape.Layout, told.Count);
            to.Write(shape.Layout.Names.Length);
            for (int i = 0; i < shape.Layout.Names.Length; i++)
            {
                to.Write(shape.Layout.Names[i]);
                Describe(to, shape.Layout.Shapes[i], told);
            }
        }

        static void Put(BinaryWriter to, Shape shape, object value, Dictionary<string, int> texts)
        {
            switch (shape.Kind)
            {
                case Kind.Bool: to.Write((bool)value); break;
                case Kind.Byte: to.Write((byte)value); break;
                case Kind.Int: to.Write((int)value); break;
                case Kind.Long: to.Write((long)value); break;
                case Kind.ULong: to.Write((ulong)value); break;
                case Kind.Float: to.Write((float)value); break;
                case Kind.Double: to.Write((double)value); break;
                case Kind.Text:
                    PutText(to, (string)value, texts);
                    break;
                case Kind.Date: to.Write(((DateTime)value).ToBinary()); break;
                case Kind.Maybe:
                    to.Write(value != null);
                    if (value != null) Put(to, shape.Of, value, texts);
                    break;
                case Kind.Array: PutArray(to, shape.Of, (Array)value, texts); break;
                default:
                    if (shape.Kind == Kind.Class) to.Write(value != null);
                    if (value == null) break;
                    var layout = shape.Layout;
                    for (int i = 0; i < layout.Fields.Length; i++) Put(to, layout.Shapes[i], layout.Fields[i].GetValue(value), texts);
                    break;
            }
        }

        const int NoText = 0, NewText = 1, KnownText = 2;

        static void PutText(BinaryWriter to, string text, Dictionary<string, int> texts)
        {
            if (text == null) to.Write(NoText);
            else if (texts.TryGetValue(text, out int known)) to.Write(KnownText + known);
            else
            {
                texts.Add(text, texts.Count);
                to.Write(NewText);
                to.Write(text.Length > LongestText / 4 ? text.Substring(0, LongestText / 4) : text);
            }
        }

        static void PutArray(BinaryWriter to, Shape of, Array array, Dictionary<string, int> texts)
        {
            to.Write(array?.Length ?? -1);
            if (array == null || array.Length == 0) return;
            switch (array)
            {
                case byte[] a: to.Write(a); break;
                case int[] a: to.Write(MemoryMarshal.AsBytes(a.AsSpan())); break;
                case long[] a: to.Write(MemoryMarshal.AsBytes(a.AsSpan())); break;
                case float[] a: to.Write(MemoryMarshal.AsBytes(a.AsSpan())); break;
                case double[] a: to.Write(MemoryMarshal.AsBytes(a.AsSpan())); break;
                default:
                    for (int i = 0; i < array.Length; i++) Put(to, of, array.GetValue(i), texts);
                    break;
            }
        }

        /// <summary>Reads what <see cref="Write{T}"/> wrote; <see cref="SaveFormatException"/> for anything else, however it is broken.</summary>
        public static T Read<T>(byte[] bytes) where T : class
        {
            var from = new Source(bytes);
            var layouts = new List<Layout>();
            var root = ReadShape(from, layouts, 0);
            var state = Take(from, root, ShapeOf(typeof(T)), 0) as T;
            if (state == null) throw new SaveFormatException("There is nothing in it.");
            if (from.Left != 0) throw new SaveFormatException("There is more in it than there should be.");
            return state;
        }

        static Shape ReadShape(Source from, List<Layout> layouts, int depth)
        {
            if (depth > Deepest) throw new SaveFormatException("It is nested too deeply.");
            var shape = new Shape { Kind = (Kind)from.Byte() };
            if (shape.Kind > Kind.Maybe) throw new SaveFormatException("It has a kind of data that does not exist.");
            if (shape.Kind == Kind.Array || shape.Kind == Kind.Maybe) shape.Of = ReadShape(from, layouts, depth + 1);
            if (shape.Kind != Kind.Class && shape.Kind != Kind.Struct) return shape;
            int index = from.Int();
            if (index < 0 || index > layouts.Count || layouts.Count >= MostLayouts) throw new SaveFormatException("It refers to a layout that does not exist.");
            if (index < layouts.Count)
            {
                shape.Layout = layouts[index];
                return shape;
            }

            int count = from.Int();
            if (count < 1 || count > MostFields) throw new SaveFormatException("It has a layout without fields, or with too many.");
            var layout = shape.Layout = new Layout { Names = new string[count], Shapes = new Shape[count] };
            layouts.Add(layout);
            for (int i = 0; i < count; i++)
            {
                layout.Names[i] = from.Text();
                layout.Shapes[i] = ReadShape(from, layouts, depth + 1);
            }

            return shape;
        }

        /// <param name="into">What to make of it; null to pass over it.</param>
        static object Take(Source from, Shape shape, Shape into, int depth)
        {
            if (depth > Deepest) throw new SaveFormatException("It is nested too deeply.");
            switch (shape.Kind)
            {
                case Kind.Bool: return Fit(from.Bool(), shape, into);
                case Kind.Byte: return Fit(from.Byte(), shape, into);
                case Kind.Int: return Fit(from.Int(), shape, into);
                case Kind.Long: return Fit(from.Long(), shape, into);
                case Kind.ULong: return Fit((ulong)from.Long(), shape, into);
                case Kind.Float: return Fit(BitConverter.Int32BitsToSingle(from.Int()), shape, into);
                case Kind.Double: return Fit(BitConverter.Int64BitsToDouble(from.Long()), shape, into);
                case Kind.Text: return Fit(TakeText(from), shape, into);
                case Kind.Date:
                    long binary = from.Long();
                    try
                    {
                        return Fit(DateTime.FromBinary(binary), shape, into);
                    }
                    catch (ArgumentException)
                    {
                        throw new SaveFormatException("It has a date that does not exist.");
                    }
                case Kind.Maybe:
                    if (into != null && into.Kind != Kind.Maybe) throw Changed(shape, into);
                    return from.Bool() ? Take(from, shape.Of, into?.Of, depth + 1) : null;
                case Kind.Array: return TakeArray(from, shape, into, depth);
                default:
                    if (into != null && into.Kind != shape.Kind) throw Changed(shape, into);
                    if (shape.Kind == Kind.Class && !from.Bool()) return null;
                    var made = into != null ? Activator.CreateInstance(into.Type) : null;
                    var layout = shape.Layout;
                    int[] places = into != null ? Match(layout, into.Layout) : null;
                    for (int i = 0; i < layout.Shapes.Length; i++)
                    {
                        int at = places != null ? places[i] : -1;
                        object value = Take(from, layout.Shapes[i], at >= 0 ? into.Layout.Shapes[at] : null, depth + 1);
                        if (at >= 0) into.Layout.Fields[at].SetValue(made, value);
                    }

                    return made;
            }
        }

        static string TakeText(Source from)
        {
            int which = from.Int();
            if (which == NoText) return null;
            if (which == NewText)
            {
                from.Texts.Add(from.Text());
                return from.Texts[from.Texts.Count - 1];
            }

            if (which < 0 || which - KnownText >= from.Texts.Count) throw new SaveFormatException("It refers to a text that does not exist.");
            return from.Texts[which - KnownText];
        }

        [ThreadStatic] static Dictionary<(Layout, Layout), int[]> _matches;

        /// <summary>Where the fields of the bytes go in the type; −1 for those it does not have any more.</summary>
        static int[] Match(Layout read, Layout into)
        {
            _matches ??= new Dictionary<(Layout, Layout), int[]>();
            if (_matches.TryGetValue((read, into), out int[] places)) return places;
            if (_matches.Count > 4 * MostLayouts) _matches.Clear();
            places = new int[read.Names.Length];
            for (int i = 0; i < places.Length; i++) places[i] = Array.IndexOf(into.Names, read.Names[i]);
            return _matches[(read, into)] = places;
        }

        static object Fit(object value, Shape shape, Shape into)
        {
            if (into == null) return null;
            if (into.Kind == shape.Kind)
            {
                if (!into.Type.IsEnum) return value;
                object named = Enum.ToObject(into.Type, value);
                if (!Enum.IsDefined(into.Type, named)) throw new SaveFormatException(into.Type.Name + " " + value + " does not exist.");
                return named;
            }

            if (shape.Kind == Kind.Int && into.Kind == Kind.Long) return (long)(int)value;
            if (shape.Kind == Kind.Int && into.Kind == Kind.Double) return (double)(int)value;
            if (shape.Kind == Kind.Float && into.Kind == Kind.Double) return (double)(float)value;
            throw Changed(shape, into);
        }

        static SaveFormatException Changed(Shape shape, Shape into) => new SaveFormatException("It has " + shape.Kind + " where " + into.Kind + " belongs.");

        static object TakeArray(Source from, Shape shape, Shape into, int depth)
        {
            if (into != null && into.Kind != Kind.Array) throw Changed(shape, into);
            int count = from.Int();
            if (count == -1) return null;
            if (into != null && into.Of.Kind == shape.Of.Kind && !into.Of.Type.IsEnum)
                switch (shape.Of.Kind)
                {
                    case Kind.Byte: return from.Block<byte>(count, 1);
                    case Kind.Int: return from.Block<int>(count, 4);
                    case Kind.Long: return from.Block<long>(count, 8);
                    case Kind.Float: return from.Block<float>(count, 4);
                    case Kind.Double: return from.Block<double>(count, 8);
                }

            from.Count(count);
            var array = into != null ? Array.CreateInstance(into.Of.Type, count) : null;
            for (int i = 0; i < count; i++)
            {
                object value = Take(from, shape.Of, into?.Of, depth + 1);
                array?.SetValue(value, i);
            }

            return array;
        }

        /// <summary>Bytes that are read to their end and never beyond.</summary>
        sealed class Source
        {
            static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
            readonly byte[] _bytes;
            int _at, _elements;

            public Source(byte[] bytes) => _bytes = bytes ?? throw new ArgumentNullException(nameof(bytes));
            public int Left => _bytes.Length - _at;

            /// <summary>In the order they came.</summary>
            public List<string> Texts { get; } = new List<string>();

            int Next(int count)
            {
                if (count < 0 || count > Left) throw new SaveFormatException("It ends too early.");
                int at = _at;
                _at += count;
                return at;
            }

            /// <summary>Every element takes a byte at least, so no short file can ask for a long array.</summary>
            public void Count(int count)
            {
                if (count < 0 || count > Left || (_elements += count) > MostElements || _elements < 0) throw new SaveFormatException("It has an array that is too long.");
            }

            public byte Byte() => _bytes[Next(1)];

            public bool Bool()
            {
                byte b = Byte();
                return b <= 1 ? b == 1 : throw new SaveFormatException("It has a yes or no that is neither.");
            }

            public int Int() => System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(Next(4), 4));
            public long Long() => System.Buffers.Binary.BinaryPrimitives.ReadInt64LittleEndian(_bytes.AsSpan(Next(8), 8));

            /// <summary>As BinaryWriter writes it: the length in groups of seven bits, then UTF-8.</summary>
            public string Text()
            {
                int length = 0;
                for (int shift = 0; ; shift += 7)
                {
                    if (shift > 21) throw new SaveFormatException("It has a text that is too long.");
                    byte b = Byte();
                    length |= (b & 127) << shift;
                    if (b < 128) break;
                }

                if (length > LongestText) throw new SaveFormatException("It has a text that is too long.");
                try
                {
                    return Utf8.GetString(_bytes, Next(length), length);
                }
                catch (ArgumentException)
                {
                    throw new SaveFormatException("It has a text that cannot be read.");
                }
            }

            public T[] Block<T>(int count, int size) where T : struct
            {
                if (count < 0 || count > Left / size) throw new SaveFormatException("It ends too early.");
                var array = new T[count];
                _bytes.AsSpan(Next(count * size), count * size).CopyTo(MemoryMarshal.AsBytes(array.AsSpan())); // little-endian, like everything Unity runs on
                return array;
            }
        }
    }
}
