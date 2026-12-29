using System;
using System.Linq;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Saves;
using NUnit.Framework;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The bytes of a save (M12.2): exact, the same everywhere, readable by later versions, and safe to read from strangers.</summary>
    public sealed class StateFormatTests
    {
        public enum Color
        {
            Red,
            Green = 5,
        }

        [Serializable]
        public struct Point
        {
            public double X, Y;
        }

        [Serializable]
        public sealed class Leaf
        {
            public string Name;
            public Leaf[] Leaves;
        }

        [Serializable]
        public sealed class Everything
        {
            public bool Yes;
            public byte Small;
            public int Number;
            public long Cents;
            public ulong Seed;
            public float Rough;
            public double Exact;
            public string Text, Nothing;
            public DateTime When;
            public Color Color;
            public double? Maybe, Never;
            public int[] Numbers;
            public double[] Figures;
            public byte[] Bytes;
            public string[] Names;
            public Color[] Colors;
            public Point Point;
            public Point[] Points;
            public Leaf Tree, NoTree;
            [NonSerialized] public int Forgotten;
        }

        static Everything Sample() => new Everything
        {
            Yes = true, Small = 200, Number = -7, Cents = long.MinValue, Seed = ulong.MaxValue, Rough = 0.1f, Exact = 0.1 + 0.2, Text = "Küche − $5 ✓", When = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc),
            Color = Color.Green, Maybe = double.Epsilon, Numbers = new[] { 1, -1, int.MaxValue }, Figures = new[] { double.NaN, double.NegativeInfinity, -0.0, 1.0 / 3.0 }, Bytes = new byte[] { 0, 255 },
            Names = new[] { "a", null, "" }, Colors = new[] { Color.Green, Color.Red }, Point = new Point { X = 1.5, Y = -2.25 }, Points = new[] { new Point { X = 3 }, new Point { Y = 4 } },
            Tree = new Leaf { Name = "root", Leaves = new[] { new Leaf { Name = "left" }, null } }, Forgotten = 9,
        };

        [Test]
        public void EverythingComesBackToTheLastBit()
        {
            var a = Sample();
            var b = StateFormat.Read<Everything>(StateFormat.Write(a));
            Assert.AreEqual((a.Yes, a.Small, a.Number, a.Cents, a.Seed), (b.Yes, b.Small, b.Number, b.Cents, b.Seed));
            Assert.AreEqual((a.Rough, a.Exact, a.Text, a.When, a.When.Kind, a.Color), (b.Rough, b.Exact, b.Text, b.When, b.When.Kind, b.Color));
            Assert.AreEqual((a.Maybe, a.Never, b.Nothing), (b.Maybe, b.Never, (string)null));
            CollectionAssert.AreEqual(a.Numbers, b.Numbers);
            CollectionAssert.AreEqual(a.Figures.Select(BitConverter.DoubleToInt64Bits), b.Figures.Select(BitConverter.DoubleToInt64Bits));
            CollectionAssert.AreEqual(a.Bytes, b.Bytes);
            CollectionAssert.AreEqual(a.Names, b.Names);
            CollectionAssert.AreEqual(a.Colors, b.Colors);
            Assert.AreEqual((a.Point.X, a.Point.Y, a.Points[1].Y), (b.Point.X, b.Point.Y, b.Points[1].Y));
            Assert.AreEqual("left", b.Tree.Leaves[0].Name);
            Assert.IsNull(b.Tree.Leaves[1]);
            Assert.IsNull(b.NoTree);
            Assert.AreEqual(0, b.Forgotten);
            CollectionAssert.AreEqual(StateFormat.Write(a), StateFormat.Write(b), "the same state is the same bytes");
        }

        [Serializable]
        public sealed class Earlier
        {
            public int Cash;
            public string Gone;
            public Leaf[] AlsoGone;
            public string Name;
        }

        [Serializable]
        public sealed class Later
        {
            public string Name;
            public long Cash;
            public double New = 7.5;
        }

        [Test]
        public void ALaterVersionReadsAnEarlierOne()
        {
            var later = StateFormat.Read<Later>(StateFormat.Write(new Earlier { Cash = 40, Gone = "x", AlsoGone = new[] { new Leaf { Name = "y" } }, Name = "Birch Hill" }));
            Assert.AreEqual(("Birch Hill", 40L, 7.5), (later.Name, later.Cash, later.New));
        }

        [Serializable]
        public sealed class NotAnArray
        {
            public int Numbers;
        }

        [Serializable]
        public sealed class OtherColor
        {
            public int Color;
        }

        /// <summary>A name cut in the middle of an emoji costs that sign, not the whole save.</summary>
        [Test]
        public void HalfALetter_KeepsNothingFromBeingWritten()
        {
            byte[] bytes = StateFormat.Write(new Earlier { Name = "Fox Run \uD83E", Gone = "\uDD8A" });
            var read = StateFormat.Read<Earlier>(bytes);
            Assert.AreEqual(("Fox Run \uFFFD", "\uFFFD"), (read.Name, read.Gone));
            CollectionAssert.AreEqual(bytes, StateFormat.Write(read));
        }

        [Test]
        public void WhatDoesNotFitIsRefused()
        {
            byte[] bytes = StateFormat.Write(Sample());
            Assert.Throws<SaveFormatException>(() => StateFormat.Read<NotAnArray>(bytes));
            Assert.Throws<SaveFormatException>(() => StateFormat.Read<Everything>(StateFormat.Write(new OtherColor { Color = 3 })), "no such color");
            Assert.Throws<SaveFormatException>(() => StateFormat.Read<Everything>(bytes.Concat(new byte[] { 0 }).ToArray()));
            Assert.Throws<NotSupportedException>(() => StateFormat.Write(new object()));
            Assert.Throws<NotSupportedException>(() => StateFormat.Write(new Exception()));
        }

        [Test]
        public void BrokenBytesNeverDoMoreThanFail()
        {
            byte[] bytes = StateFormat.Write(Sample());
            for (int length = 0; length < bytes.Length; length++) Assert.Throws<SaveFormatException>(() => StateFormat.Read<Everything>(bytes.Take(length).ToArray()));
            var random = DeterministicRandom.ForStream(1, 1);
            int refused = 0;
            for (int i = 0; i < 20_000; i++)
            {
                byte[] broken = (byte[])bytes.Clone();
                for (int k = 0; k <= i % 4; k++) broken[(int)(random.NextDouble() * broken.Length)] = (byte)(random.NextDouble() * 256.0);
                try
                {
                    StateFormat.Read<Everything>(broken);
                }
                catch (SaveFormatException)
                {
                    refused++;
                }
            }

            Assert.Greater(refused, 5_000);
        }
    }
}
