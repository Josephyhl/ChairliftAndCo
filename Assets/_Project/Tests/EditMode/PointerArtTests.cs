using System;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>The pictures of the game's pointer (A14): whole, sharp at every size, and pointing where a click goes.</summary>
    public class PointerArtTests
    {
        const string Path = "Assets/_Project/Interface/Pointer/pointers.png";

        static readonly PointerLook[] Looks = (PointerLook[])Enum.GetValues(typeof(PointerLook));

        static PointerArt Art() => new PointerArt(AssetDatabase.LoadAssetAtPath<Texture2D>(Path));

        static float Alpha(Color32[] pixels, int side, float x, float fromTop) => pixels[Mathf.Clamp(side - 1 - (int)fromTop, 0, side - 1) * side + Mathf.Clamp((int)x, 0, side - 1)].a / 255f;

        [Test]
        public void TheStrip_CanBeRead_AndIsNotCompressed()
        {
            var strip = AssetDatabase.LoadAssetAtPath<Texture2D>(Path);
            Assert.IsNotNull(strip);
            Assert.AreEqual((800, 160), (strip.width, strip.height), "five pictures of 40 points, four pixels to a point");
            Assert.IsTrue(strip.isReadable, "it is cut up while the game runs");
            Assert.AreEqual((TextureFormat.RGBA32, 1), (strip.format, strip.mipmapCount));
            Assert.AreEqual(Looks.Length, PointerArt.Looks, "a picture for every look");
        }

        [Test]
        public void EveryPicture_IsWhole_AndPointsWithSomethingOfItself()
        {
            var art = Art();
            foreach (var look in Looks)
            foreach (int side in new[] { 40, 60, 80, 160 })
            {
                var pixels = art.Pixels(look, side);
                float k = side / (float)PointerArt.Points;
                for (int i = 0; i < side; i++)
                    Assert.Zero(pixels[i].a + pixels[(side - 1) * side + i].a + pixels[i * side].a + pixels[i * side + side - 1].a, $"{look} at {side} is cut off at its edge");
                var spot = PointerArt.HotSpot(look) * k;
                Assert.Greater(Alpha(pixels, side, spot.x, spot.y), 0.5f, $"{look} at {side} points with thin air");
            }
        }

        [Test]
        public void TheArrow_PointsWithItsTip_AndTheHandWithItsFinger()
        {
            const int side = 160;
            var arrow = Art().Pixels(PointerLook.Arrow, side);
            var tip = PointerArt.HotSpot(PointerLook.Arrow) * 4f;
            for (float away = 8f; away < tip.x; away += 1f) Assert.Less(Alpha(arrow, side, tip.x - away, tip.y - away), 0.5f, "nothing of the arrow lies beyond its tip");
            Assert.Greater(Alpha(arrow, side, tip.x + 20f, tip.y + 30f), 0.99f);

            var hand = Art().Pixels(PointerLook.Hand, side);
            var finger = PointerArt.HotSpot(PointerLook.Hand) * 4f;
            for (float y = 0f; y < finger.y - 8f; y += 1f) Assert.Less(Alpha(hand, side, finger.x, y), 0.5f, "the finger ends just above the place it points at");
        }

        [Test]
        public void SmallerPictures_LookLikeTheLargeOne()
        {
            var art = Art();
            foreach (var look in Looks)
            {
                var (light, x, y) = Weight(art.Pixels(look, 160), 160);
                foreach (int side in new[] { 40, 53, 60, 80, 120 })
                {
                    var (lightSmall, xSmall, ySmall) = Weight(art.Pixels(look, side), side);
                    Assert.AreEqual(light, lightSmall, 0.002, $"{look} at {side} is as bright");
                    Assert.AreEqual(x, xSmall, 0.002, $"{look} at {side} is not shifted");
                    Assert.AreEqual(y, ySmall, 0.002, $"{look} at {side} is not shifted");
                }
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => art.Pixels(PointerLook.Arrow, 161));
        }

        /// <summary>Mean light on black, and where it lies, all as shares of the picture.</summary>
        static (double Light, double X, double Y) Weight(Color32[] pixels, int side)
        {
            double sum = 0, x = 0, y = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                double light = (c.r + c.g + c.b) / 765.0 * (c.a / 255.0);
                sum += light;
                x += light * ((i % side + 0.5) / side);
                y += light * ((i / side + 0.5) / side);
            }

            return (sum / pixels.Length, x / sum, y / sum);
        }

        [Test]
        public void AStrip_OfTheWrongShape_IsRefused()
        {
            var odd = new Texture2D(40, 40);
            Assert.Throws<ArgumentException>(() => new PointerArt(odd));
            Assert.Throws<ArgumentNullException>(() => new PointerArt(null));
            UnityEngine.Object.DestroyImmediate(odd);
        }
    }
}
