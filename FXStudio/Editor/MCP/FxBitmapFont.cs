using System;
using System.Collections.Generic;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public static class FxBitmapFont {
        private const int GlyphWidth = 5;
        private const int GlyphHeight = 7;
        private const int GlyphAdvance = 6;
        private const int LineAdvance = 9;

        private static readonly Dictionary<char, string[]> Glyphs = BuildGlyphTable();

        public static int MeasureTextWidth(string text, int scale = 2) {
            if (string.IsNullOrEmpty(text)) {
                return 0;
            }

            int safeScale = Mathf.Max(1, scale);
            int maxLineLen = 0;
            int curLen = 0;

            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '\n') {
                    if (curLen > maxLineLen) {
                        maxLineLen = curLen;
                    }

                    curLen = 0;
                } else {
                    curLen++;
                }
            }

            if (curLen > maxLineLen) {
                maxLineLen = curLen;
            }

            if (maxLineLen <= 0) {
                return 0;
            }

            return (maxLineLen * GlyphAdvance - 1) * safeScale;
        }

        public static int MeasureTextHeight(string text, int scale = 2) {
            if (string.IsNullOrEmpty(text)) {
                return 0;
            }

            int safeScale = Mathf.Max(1, scale);
            int lines = 1;
            for (int i = 0; i < text.Length; i++) {
                if (text[i] == '\n') {
                    lines++;
                }
            }

            return (lines * LineAdvance - 2) * safeScale;
        }

        public static void FillRect(
            Color32[] buffer,
            int texWidth,
            int texHeight,
            int x,
            int yTopDown,
            int rectWidth,
            int rectHeight,
            Color32 color,
            bool alphaBlend = false) {
            if (buffer == null || rectWidth <= 0 || rectHeight <= 0) {
                return;
            }

            int x0 = Mathf.Max(0, x);
            int y0 = Mathf.Max(0, yTopDown);
            int x1 = Mathf.Min(texWidth, x + rectWidth);
            int y1 = Mathf.Min(texHeight, yTopDown + rectHeight);

            for (int ty = y0; ty < y1; ty++) {
                int rowBase = (texHeight - 1 - ty) * texWidth;
                for (int tx = x0; tx < x1; tx++) {
                    int idx = rowBase + tx;
                    buffer[idx] = alphaBlend ? BlendPixel(buffer[idx], color) : color;
                }
            }
        }

        public static void DrawRectOutline(
            Color32[] buffer,
            int texWidth,
            int texHeight,
            int x,
            int yTopDown,
            int rectWidth,
            int rectHeight,
            int thickness,
            Color32 color,
            bool alphaBlend = false) {
            int t = Mathf.Max(1, thickness);
            FillRect(buffer, texWidth, texHeight, x, yTopDown, rectWidth, t, color, alphaBlend);
            FillRect(buffer, texWidth, texHeight, x, yTopDown + rectHeight - t, rectWidth, t, color, alphaBlend);
            FillRect(buffer, texWidth, texHeight, x, yTopDown, t, rectHeight, color, alphaBlend);
            FillRect(buffer, texWidth, texHeight, x + rectWidth - t, yTopDown, t, rectHeight, color, alphaBlend);
        }

        public static void DrawLine(
            Color32[] buffer,
            int texWidth,
            int texHeight,
            float x0,
            float y0TopDown,
            float x1,
            float y1TopDown,
            Color32 color,
            int thickness = 1,
            bool dashed = false,
            int dashPeriod = 8) {
            if (buffer == null) {
                return;
            }

            int ix0 = Mathf.RoundToInt(x0);
            int iy0 = Mathf.RoundToInt(y0TopDown);
            int ix1 = Mathf.RoundToInt(x1);
            int iy1 = Mathf.RoundToInt(y1TopDown);

            int dx = Mathf.Abs(ix1 - ix0);
            int dy = Mathf.Abs(iy1 - iy0);
            int sx = ix0 < ix1 ? 1 : -1;
            int sy = iy0 < iy1 ? 1 : -1;
            int err = dx - dy;
            int radius = Mathf.Max(0, (thickness - 1) / 2);
            int stepCounter = 0;

            while (true) {
                if (!dashed || ((stepCounter / Mathf.Max(2, dashPeriod / 2)) % 2 == 0)) {
                    for (int oy = -radius; oy <= radius; oy++) {
                        int py = iy0 + oy;
                        if (py < 0 || py >= texHeight) {
                            continue;
                        }

                        int rowBase = (texHeight - 1 - py) * texWidth;
                        for (int ox = -radius; ox <= radius; ox++) {
                            int px = ix0 + ox;
                            if (px >= 0 && px < texWidth) {
                                int idx = rowBase + px;
                                buffer[idx] = color.a == 255 ? color : BlendPixel(buffer[idx], color);
                            }
                        }
                    }
                }

                if (ix0 == ix1 && iy0 == iy1) {
                    break;
                }

                int e2 = err * 2;
                if (e2 > -dy) {
                    err -= dy;
                    ix0 += sx;
                }

                if (e2 < dx) {
                    err += dx;
                    iy0 += sy;
                }

                stepCounter++;
                if (stepCounter > (texWidth + texHeight) * 2) {
                    break;
                }
            }
        }

        public static void DrawTextWithBadge(
            Color32[] buffer,
            int texWidth,
            int texHeight,
            int x,
            int yTopDown,
            string text,
            Color32 textColor,
            Color32 badgeColor,
            int scale = 2,
            int padding = 4) {
            if (string.IsNullOrEmpty(text)) {
                return;
            }

            int textW = MeasureTextWidth(text, scale);
            int textH = MeasureTextHeight(text, scale);
            FillRect(
                buffer,
                texWidth,
                texHeight,
                x - padding,
                yTopDown - padding,
                textW + padding * 2,
                textH + padding * 2,
                badgeColor,
                alphaBlend: badgeColor.a < 255);
            DrawText(buffer, texWidth, texHeight, x, yTopDown, text, textColor, scale);
        }

        public static void DrawText(
            Color32[] buffer,
            int texWidth,
            int texHeight,
            int x,
            int yTopDown,
            string text,
            Color32 color,
            int scale = 2) {
            if (buffer == null || string.IsNullOrEmpty(text)) {
                return;
            }

            int safeScale = Mathf.Max(1, scale);
            int cursorX = x;
            int cursorY = yTopDown;

            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                if (c == '\n') {
                    cursorX = x;
                    cursorY += LineAdvance * safeScale;
                    continue;
                }

                string[] rows = ResolveGlyph(c);
                for (int r = 0; r < GlyphHeight; r++) {
                    string row = rows[r];
                    for (int col = 0; col < GlyphWidth; col++) {
                        if (row[col] == '#') {
                            FillRect(
                                buffer,
                                texWidth,
                                texHeight,
                                cursorX + col * safeScale,
                                cursorY + r * safeScale,
                                safeScale,
                                safeScale,
                                color,
                                alphaBlend: color.a < 255);
                        }
                    }
                }

                cursorX += GlyphAdvance * safeScale;
            }
        }

        private static Color32 BlendPixel(Color32 dst, Color32 src) {
            int a = src.a;
            if (a == 0) {
                return dst;
            }

            if (a == 255) {
                return src;
            }

            int invA = 255 - a;
            byte r = (byte)((src.r * a + dst.r * invA) / 255);
            byte g = (byte)((src.g * a + dst.g * invA) / 255);
            byte b = (byte)((src.b * a + dst.b * invA) / 255);
            return new Color32(r, g, b, 255);
        }

        private static string[] ResolveGlyph(char c) {
            if (Glyphs.TryGetValue(c, out string[] rows)) {
                return rows;
            }

            char upper = char.ToUpperInvariant(c);
            if (Glyphs.TryGetValue(upper, out rows)) {
                return rows;
            }

            return Glyphs['?'];
        }

        private static Dictionary<char, string[]> BuildGlyphTable() {
            return new Dictionary<char, string[]> {
                [' '] = new[] { ".....", ".....", ".....", ".....", ".....", ".....", "....." },
                ['!'] = new[] { "..#..", "..#..", "..#..", "..#..", "..#..", ".....", "..#.." },
                ['"'] = new[] { ".#.#.", ".#.#.", ".....", ".....", ".....", ".....", "....." },
                ['#'] = new[] { ".#.#.", "#####", ".#.#.", ".#.#.", "#####", ".#.#.", "....." },
                ['%'] = new[] { "##..#", "##.#.", "..#..", ".#...", "#.##.", "#..##", "....." },
                ['&'] = new[] { ".##..", "#..#.", ".##..", ".#...", "#.#.#", "#..#.", ".##.#" },
                ['\''] = new[] { "..#..", "..#..", ".#...", ".....", ".....", ".....", "....." },
                ['('] = new[] { "...#.", "..#..", ".#...", ".#...", ".#...", "..#..", "...#." },
                [')'] = new[] { ".#...", "..#..", "...#.", "...#.", "...#.", "..#..", ".#..." },
                ['*'] = new[] { ".....", "#.#.#", ".###.", "#####", ".###.", "#.#.#", "....." },
                ['+'] = new[] { ".....", "..#..", "..#..", "#####", "..#..", "..#..", "....." },
                [','] = new[] { ".....", ".....", ".....", ".....", "..#..", "..#..", ".#..." },
                ['-'] = new[] { ".....", ".....", ".....", "#####", ".....", ".....", "....." },
                ['.'] = new[] { ".....", ".....", ".....", ".....", ".....", "..#..", "..#.." },
                ['/'] = new[] { "....#", "...#.", "...#.", "..#..", ".#...", ".#...", "#...." },
                [':'] = new[] { ".....", "..#..", "..#..", ".....", "..#..", "..#..", "....." },
                [';'] = new[] { ".....", "..#..", "..#..", ".....", "..#..", "..#..", ".#..." },
                ['<'] = new[] { "...#.", "..#..", ".#...", "#....", ".#...", "..#..", "...#." },
                ['='] = new[] { ".....", ".....", "#####", ".....", "#####", ".....", "....." },
                ['>'] = new[] { ".#...", "..#..", "...#.", "....#", "...#.", "..#..", ".#..." },
                ['?'] = new[] { ".###.", "#...#", "...#.", "..#..", "..#..", ".....", "..#.." },
                ['@'] = new[] { ".###.", "#...#", "#.###", "#.#.#", "#.###", "#....", ".###." },
                ['['] = new[] { ".###.", ".#...", ".#...", ".#...", ".#...", ".#...", ".###." },
                [']'] = new[] { ".###.", "...#.", "...#.", "...#.", "...#.", "...#.", ".###." },
                ['_'] = new[] { ".....", ".....", ".....", ".....", ".....", ".....", "#####" },
                ['|'] = new[] { "..#..", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },

                ['0'] = new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." },
                ['1'] = new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." },
                ['2'] = new[] { ".###.", "#...#", "....#", "..##.", ".#...", "#....", "#####" },
                ['3'] = new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." },
                ['4'] = new[] { "#...#", "#...#", "#...#", "#####", "....#", "....#", "....#" },
                ['5'] = new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
                ['6'] = new[] { ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###." },
                ['7'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." },
                ['8'] = new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." },
                ['9'] = new[] { ".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.." },

                ['A'] = new[] { "..#..", ".#.#.", "#...#", "#####", "#...#", "#...#", "#...#" },
                ['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
                ['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." },
                ['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
                ['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
                ['F'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." },
                ['G'] = new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###." },
                ['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
                ['I'] = new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." },
                ['J'] = new[] { "..###", "...#.", "...#.", "...#.", "#..#.", "#..#.", ".##.." },
                ['K'] = new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" },
                ['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
                ['M'] = new[] { "#...#", "##.##", "#.#.#", "#...#", "#...#", "#...#", "#...#" },
                ['N'] = new[] { "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#" },
                ['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
                ['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
                ['Q'] = new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" },
                ['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
                ['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
                ['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
                ['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
                ['V'] = new[] { "#...#", "#...#", "#...#", "#...#", ".#.#.", ".#.#.", "..#.." },
                ['W'] = new[] { "#...#", "#...#", "#...#", "#...#", "#.#.#", "##.##", "#...#" },
                ['X'] = new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" },
                ['Y'] = new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
                ['Z'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" },

                ['a'] = new[] { ".....", ".....", ".###.", "....#", ".####", "#...#", ".####" },
                ['b'] = new[] { "#....", "#....", "####.", "#...#", "#...#", "#...#", "####." },
                ['c'] = new[] { ".....", ".....", ".###.", "#...#", "#....", "#...#", ".###." },
                ['d'] = new[] { "....#", "....#", ".####", "#...#", "#...#", "#...#", ".####" },
                ['e'] = new[] { ".....", ".....", ".###.", "#...#", "#####", "#....", ".###." },
                ['f'] = new[] { "..##.", ".#...", "####.", ".#...", ".#...", ".#...", ".#..." },
                ['g'] = new[] { ".....", ".####", "#...#", "#...#", ".####", "....#", ".###." },
                ['h'] = new[] { "#....", "#....", "####.", "#...#", "#...#", "#...#", "#...#" },
                ['i'] = new[] { "..#..", ".....", ".##..", "..#..", "..#..", "..#..", ".###." },
                ['j'] = new[] { "...#.", ".....", "...#.", "...#.", "...#.", "#..#.", ".##.." },
                ['k'] = new[] { "#....", "#....", "#..#.", "#.#..", "##...", "#.#..", "#..#." },
                ['l'] = new[] { ".##..", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." },
                ['m'] = new[] { ".....", ".....", "##.#.", "#.#.#", "#.#.#", "#...#", "#...#" },
                ['n'] = new[] { ".....", ".....", "####.", "#...#", "#...#", "#...#", "#...#" },
                ['o'] = new[] { ".....", ".....", ".###.", "#...#", "#...#", "#...#", ".###." },
                ['p'] = new[] { ".....", "####.", "#...#", "#...#", "####.", "#....", "#...." },
                ['q'] = new[] { ".....", ".####", "#...#", "#...#", ".####", "....#", "....#" },
                ['r'] = new[] { ".....", ".....", "#.##.", "##...", "#....", "#....", "#...." },
                ['s'] = new[] { ".....", ".....", ".####", "#....", ".###.", "....#", "####." },
                ['t'] = new[] { ".#...", ".#...", "####.", ".#...", ".#...", ".#..#", "..##." },
                ['u'] = new[] { ".....", ".....", "#...#", "#...#", "#...#", "#...#", ".####" },
                ['v'] = new[] { ".....", ".....", "#...#", "#...#", "#...#", ".#.#.", "..#.." },
                ['w'] = new[] { ".....", ".....", "#...#", "#...#", "#.#.#", "#.#.#", ".#.#." },
                ['x'] = new[] { ".....", ".....", "#...#", ".#.#.", "..#..", ".#.#.", "#...#" },
                ['y'] = new[] { ".....", "#...#", "#...#", "#...#", ".####", "....#", ".###." },
                ['z'] = new[] { ".....", ".....", "#####", "...#.", "..#..", ".#...", "#####" }
            };
        }
    }
}
