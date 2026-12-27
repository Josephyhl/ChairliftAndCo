using System.Collections.Generic;
using UnityEngine;

namespace ChairliftCo.Runtime.Construction
{
    /// <summary>
    /// Letters for sign faces (Step 3.9; shared with the lift wait boards since Step 6.5b): glyph quads from a dynamic
    /// OS font's atlas, in bold, on both faces of a panel that lies in the local XY plane with its front facing +Z.
    /// On each face "u" runs to the viewer's right (x = −side·u), so both faces read left to right.
    /// </summary>
    public static class SignLettering
    {
        /// <summary>Atlas size of a glyph, pixels per em.</summary>
        public const int FontPixels = 64;

        /// <summary>Width of <paramref name="text"/> in meters at <paramref name="letterSizeMeters"/> per em (an estimate without a font).</summary>
        public static float Measure(Font font, string text, float letterSizeMeters)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            if (font == null) return text.Length * 0.6f * letterSizeMeters;
            float scale = letterSizeMeters / FontPixels;
            font.RequestCharactersInTexture(text, FontPixels, FontStyle.Bold);
            float pen = 0f;
            foreach (char c in text)
                pen += font.GetCharacterInfo(c, out var info, FontPixels, FontStyle.Bold) ? info.advance : 0.5f * FontPixels;
            return pen * scale;
        }

        /// <summary>Height of a capital letter in meters at <paramref name="letterSizeMeters"/> per em.</summary>
        public static float CapHeight(Font font, float letterSizeMeters)
        {
            float scale = letterSizeMeters / FontPixels;
            if (font == null) return 0.72f * letterSizeMeters;
            font.RequestCharactersInTexture("H", FontPixels, FontStyle.Bold);
            return (font.GetCharacterInfo('H', out var h, FontPixels, FontStyle.Bold) ? h.maxY : 0.72f * FontPixels) * scale;
        }

        /// <summary>
        /// Appends <paramref name="text"/> on both faces: starting <paramref name="startU"/> meters right of the panel's
        /// center as seen on each face, on <paramref name="baseline"/>, <paramref name="z"/> in front of each face.
        /// </summary>
        public static void Append(Font font, string text, float startU, float baseline, float letterSizeMeters, float z, Color color,
            List<Vector3> vertices, List<Vector2> uvs, List<Color> colors, List<int> triangles)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            font.RequestCharactersInTexture(text, FontPixels, FontStyle.Bold);
            float scale = letterSizeMeters / FontPixels;
            foreach (float side in new[] { 1f, -1f })
            {
                var normal = new Vector3(0f, 0f, side);
                float pen = 0f;
                foreach (char c in text)
                {
                    if (!font.GetCharacterInfo(c, out var g, FontPixels, FontStyle.Bold))
                    {
                        pen += 0.5f * FontPixels;
                        continue;
                    }

                    if (g.maxX > g.minX && g.maxY > g.minY)
                    {
                        float u0 = startU + (pen + g.minX) * scale, u1 = startU + (pen + g.maxX) * scale;
                        float y0 = baseline + g.minY * scale, y1 = baseline + g.maxY * scale;
                        int i = vertices.Count;
                        vertices.Add(new Vector3(-side * u0, y0, side * z));
                        vertices.Add(new Vector3(-side * u1, y0, side * z));
                        vertices.Add(new Vector3(-side * u1, y1, side * z));
                        vertices.Add(new Vector3(-side * u0, y1, side * z));
                        uvs.Add(g.uvBottomLeft);
                        uvs.Add(g.uvBottomRight);
                        uvs.Add(g.uvTopRight);
                        uvs.Add(g.uvTopLeft);
                        for (int k = 0; k < 4; k++) colors.Add(color);
                        // Wind each quad to face +side·Z (Unity front faces: cross(b−a, c−a) toward the viewer).
                        bool asIs = Vector3.Dot(Vector3.Cross(vertices[i + 1] - vertices[i], vertices[i + 2] - vertices[i]), normal) > 0f;
                        if (asIs) triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                        else triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                    }

                    pen += g.advance;
                }
            }
        }
    }
}
