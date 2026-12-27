using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    [Serializable]
    public sealed class FxSvgLayerData {
        public Vector2[] Points;
        public int[] SubpathPointCounts;
        public bool HasFill;
        public bool HasStroke;
        public float StrokeWidth;
        public bool IsAccent;
        public bool AccentOnly;
        public float AccentStrength;

        public FxSvgLayerData(
            Vector2[] points,
            int[] subpathPointCounts,
            bool hasFill,
            bool hasStroke,
            float strokeWidth,
            bool isAccent = false,
            bool accentOnly = false,
            float accentStrength = 1f) {
            Points = points ?? Array.Empty<Vector2>();
            SubpathPointCounts = subpathPointCounts ?? Array.Empty<int>();
            HasFill = hasFill;
            HasStroke = hasStroke;
            StrokeWidth = Mathf.Max(0.001f, strokeWidth);
            IsAccent = isAccent;
            AccentOnly = accentOnly;
            AccentStrength = Mathf.Clamp(accentStrength, 0f, 2f);
        }
    }

    [Serializable]
    public sealed class FxSvgDocumentData {
        public float ViewBoxWidth;
        public float ViewBoxHeight;
        public FxSvgLayerData[] Layers;

        public FxSvgDocumentData(float viewBoxWidth, float viewBoxHeight, FxSvgLayerData[] layers) {
            if (float.IsNaN(viewBoxWidth) || float.IsInfinity(viewBoxWidth) || viewBoxWidth <= 0f) {
                throw new FxStudioBuildException($"FxSvgDocumentData ViewBoxWidth must be finite and positive, got {viewBoxWidth}.");
            }

            if (float.IsNaN(viewBoxHeight) || float.IsInfinity(viewBoxHeight) || viewBoxHeight <= 0f) {
                throw new FxStudioBuildException($"FxSvgDocumentData ViewBoxHeight must be finite and positive, got {viewBoxHeight}.");
            }

            ViewBoxWidth = viewBoxWidth;
            ViewBoxHeight = viewBoxHeight;
            Layers = layers ?? Array.Empty<FxSvgLayerData>();
        }
    }

    public static class FxSvgDocumentParser {
        private struct SvgMatrix2D {
            public float A;
            public float B;
            public float C;
            public float D;
            public float E;
            public float F;

            public static SvgMatrix2D Identity => new SvgMatrix2D { A = 1f, D = 1f };

            public Vector2 TransformPoint(Vector2 p) {
                return new Vector2(A * p.x + C * p.y + E, B * p.x + D * p.y + F);
            }

            public float AverageScale() {
                float det = Mathf.Abs(A * D - B * C);
                return det > 1e-8f ? Mathf.Sqrt(det) : 1f;
            }

            public static SvgMatrix2D Multiply(in SvgMatrix2D m1, in SvgMatrix2D m2) {
                return new SvgMatrix2D {
                    A = m1.A * m2.A + m1.C * m2.B,
                    B = m1.B * m2.A + m1.D * m2.B,
                    C = m1.A * m2.C + m1.C * m2.D,
                    D = m1.B * m2.C + m1.D * m2.D,
                    E = m1.A * m2.E + m1.C * m2.F + m1.E,
                    F = m1.B * m2.E + m1.D * m2.F + m1.F
                };
            }

            public static SvgMatrix2D Translate(float tx, float ty) {
                return new SvgMatrix2D { A = 1f, D = 1f, E = tx, F = ty };
            }

            public static SvgMatrix2D Scale(float sx, float sy) {
                return new SvgMatrix2D { A = sx, D = sy };
            }

            public static SvgMatrix2D Rotate(float deg) {
                float rad = deg * Mathf.Deg2Rad;
                float cos = Mathf.Cos(rad);
                float sin = Mathf.Sin(rad);
                return new SvgMatrix2D { A = cos, B = sin, C = -sin, D = cos };
            }

            public static SvgMatrix2D SkewX(float deg) {
                float rad = deg * Mathf.Deg2Rad;
                if (Mathf.Abs(Mathf.Cos(rad)) < 1e-4f) {
                    throw new FxStudioBuildException($"SVG skewX angle ({deg} deg) is singular.");
                }

                float tan = Mathf.Tan(rad);
                if (float.IsNaN(tan) || float.IsInfinity(tan)) {
                    throw new FxStudioBuildException($"SVG skewX angle ({deg} deg) produced non-finite tangent.");
                }

                return new SvgMatrix2D { A = 1f, C = tan, D = 1f };
            }

            public static SvgMatrix2D SkewY(float deg) {
                float rad = deg * Mathf.Deg2Rad;
                if (Mathf.Abs(Mathf.Cos(rad)) < 1e-4f) {
                    throw new FxStudioBuildException($"SVG skewY angle ({deg} deg) is singular.");
                }

                float tan = Mathf.Tan(rad);
                if (float.IsNaN(tan) || float.IsInfinity(tan)) {
                    throw new FxStudioBuildException($"SVG skewY angle ({deg} deg) produced non-finite tangent.");
                }

                return new SvgMatrix2D { A = 1f, B = tan, D = 1f };
            }
        }

        private struct SvgStyleState {
            public bool HasFill;
            public bool HasStroke;
            public float StrokeWidth;
            public bool DisplayHidden;
            public bool VisibilityHidden;
            public bool Hidden => DisplayHidden || VisibilityHidden;
            public bool IsAccent;
            public bool AccentOnly;
            public float AccentStrength;

            public static SvgStyleState Default => new SvgStyleState {
                HasFill = true,
                HasStroke = false,
                StrokeWidth = 1f,
                DisplayHidden = false,
                VisibilityHidden = false,
                IsAccent = false,
                AccentOnly = false,
                AccentStrength = 1f
            };
        }

        private struct ElementScope {
            public SvgMatrix2D Matrix;
            public SvgStyleState Style;
            public bool InsideIgnoredDefs;
        }

        public static FxSvgDocumentData ParseSvgXml(string svgXml, string sourceName = "<svg>") {
            if (string.IsNullOrWhiteSpace(svgXml)) {
                throw new FxStudioBuildException($"SVG source '{sourceName}' cannot be null or empty.");
            }

            var settings = new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = true
            };

            float vbMinX = 0f;
            float vbMinY = 0f;
            float vbWidth = 100f;
            float vbHeight = 100f;
            bool foundRootSvg = false;

            var layers = new List<FxSvgLayerData>(8);
            var scopeStack = new Stack<ElementScope>(8);
            scopeStack.Push(new ElementScope {
                Matrix = SvgMatrix2D.Identity,
                Style = SvgStyleState.Default,
                InsideIgnoredDefs = false
            });

            var rawPoints = new List<Vector2>(128);
            var rawSubpathCounts = new List<int>(8);

            try {
                using (var sr = new StringReader(svgXml))
                using (var reader = XmlReader.Create(sr, settings)) {
                    while (reader.Read()) {
                        if (reader.NodeType == XmlNodeType.EndElement) {
                            if (scopeStack.Count > 1) {
                                scopeStack.Pop();
                            }

                            continue;
                        }

                        if (reader.NodeType != XmlNodeType.Element) {
                            continue;
                        }

                        string localName = reader.LocalName;
                        bool isEmpty = reader.IsEmptyElement;
                        ElementScope parentScope = scopeStack.Peek();

                        if (string.Equals(localName, "svg", StringComparison.OrdinalIgnoreCase) && !foundRootSvg) {
                            foundRootSvg = true;
                            ParseSvgRootViewBox(reader, sourceName, out vbMinX, out vbMinY, out vbWidth, out vbHeight);
                        }

                        bool isDefsContainer = parentScope.InsideIgnoredDefs ||
                                               string.Equals(localName, "defs", StringComparison.OrdinalIgnoreCase) ||
                                               string.Equals(localName, "symbol", StringComparison.OrdinalIgnoreCase) ||
                                               string.Equals(localName, "clipPath", StringComparison.OrdinalIgnoreCase) ||
                                               string.Equals(localName, "mask", StringComparison.OrdinalIgnoreCase) ||
                                               string.Equals(localName, "pattern", StringComparison.OrdinalIgnoreCase);

                        SvgMatrix2D localMat = ParseTransformAttribute(reader.GetAttribute("transform"));
                        SvgMatrix2D combinedMat = SvgMatrix2D.Multiply(in parentScope.Matrix, in localMat);
                        SvgStyleState elementStyle = ParseElementStyle(reader, parentScope.Style, localName);

                        if (!isEmpty) {
                            scopeStack.Push(new ElementScope {
                                Matrix = combinedMat,
                                Style = elementStyle,
                                InsideIgnoredDefs = isDefsContainer
                            });
                        }

                        if (isDefsContainer || elementStyle.Hidden) {
                            continue;
                        }

                        if (!elementStyle.HasFill && !elementStyle.HasStroke) {
                            continue;
                        }

                        string pathData = ExtractShapePathData(reader, localName);
                        if (string.IsNullOrWhiteSpace(pathData)) {
                            continue;
                        }

                        rawPoints.Clear();
                        rawSubpathCounts.Clear();
                        FxSvgPathParser.Parse(pathData, vbHeight, svgYDown: false, rawPoints, rawSubpathCounts);

                        if (rawPoints.Count == 0 || rawSubpathCounts.Count == 0) {
                            continue;
                        }

                        var convertedPoints = new Vector2[rawPoints.Count];
                        for (int i = 0; i < rawPoints.Count; i++) {
                            Vector2 tp = combinedMat.TransformPoint(rawPoints[i]);
                            convertedPoints[i] = new Vector2(
                                tp.x - vbMinX,
                                vbHeight - (tp.y - vbMinY));
                        }

                        float scaledStroke = Mathf.Max(0.001f, elementStyle.StrokeWidth * combinedMat.AverageScale());
                        layers.Add(new FxSvgLayerData(
                            convertedPoints,
                            rawSubpathCounts.ToArray(),
                            elementStyle.HasFill,
                            elementStyle.HasStroke,
                            scaledStroke,
                            elementStyle.IsAccent,
                            elementStyle.AccentOnly,
                            elementStyle.AccentStrength));
                    }
                }
            } catch (XmlException ex) {
                throw new FxStudioBuildException($"Malformed SVG XML in '{sourceName}': {ex.Message}", ex);
            }

            if (!foundRootSvg) {
                throw new FxStudioBuildException($"SVG source '{sourceName}' does not contain a root <svg> element.");
            }

            if (layers.Count == 0) {
                throw new FxStudioBuildException(
                    $"SVG source '{sourceName}' contains no visible geometry (<path>, <circle>, <ellipse>, <rect>, <polygon>, <polyline>, or <line>).");
            }

            return new FxSvgDocumentData(vbWidth, vbHeight, layers.ToArray());
        }

        private static void ParseSvgRootViewBox(
            XmlReader reader,
            string sourceName,
            out float minX,
            out float minY,
            out float width,
            out float height) {
            minX = 0f;
            minY = 0f;
            width = 100f;
            height = 100f;

            string viewBoxAttr = reader.GetAttribute("viewBox");
            if (!string.IsNullOrWhiteSpace(viewBoxAttr)) {
                List<float> nums = ParseFloatList(viewBoxAttr);
                if (nums.Count != 4 || nums[2] <= 0f || nums[3] <= 0f) {
                    throw new FxStudioBuildException(
                        $"SVG '{sourceName}' has invalid viewBox='{viewBoxAttr}'. Expected 4 numbers with width > 0 and height > 0.");
                }

                minX = nums[0];
                minY = nums[1];
                width = nums[2];
                height = nums[3];
                return;
            }

            if (TryParseLength(reader.GetAttribute("width"), out float attrW) && attrW > 0f) {
                width = attrW;
            }

            if (TryParseLength(reader.GetAttribute("height"), out float attrH) && attrH > 0f) {
                height = attrH;
            }
        }

        private static string ExtractShapePathData(XmlReader reader, string localName) {
            switch (localName.ToLowerInvariant()) {
                case "path":
                    return reader.GetAttribute("d");

                case "circle": {
                    float cx = ReadLengthOrDefault(reader.GetAttribute("cx"), 0f);
                    float cy = ReadLengthOrDefault(reader.GetAttribute("cy"), 0f);
                    float r = ReadLengthOrDefault(reader.GetAttribute("r"), 0f);
                    if (r <= 0f) {
                        return null;
                    }

                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "M {0} {1} A {2} {2} 0 1 0 {3} {1} A {2} {2} 0 1 0 {0} {1} Z",
                        cx - r,
                        cy,
                        r,
                        cx + r);
                }

                case "ellipse": {
                    float cx = ReadLengthOrDefault(reader.GetAttribute("cx"), 0f);
                    float cy = ReadLengthOrDefault(reader.GetAttribute("cy"), 0f);
                    float rx = ReadLengthOrDefault(reader.GetAttribute("rx"), 0f);
                    float ry = ReadLengthOrDefault(reader.GetAttribute("ry"), 0f);
                    if (rx <= 0f || ry <= 0f) {
                        return null;
                    }

                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "M {0} {1} A {2} {3} 0 1 0 {4} {1} A {2} {3} 0 1 0 {0} {1} Z",
                        cx - rx,
                        cy,
                        rx,
                        ry,
                        cx + rx);
                }

                case "rect": {
                    float x = ReadLengthOrDefault(reader.GetAttribute("x"), 0f);
                    float y = ReadLengthOrDefault(reader.GetAttribute("y"), 0f);
                    float w = ReadLengthOrDefault(reader.GetAttribute("width"), 0f);
                    float h = ReadLengthOrDefault(reader.GetAttribute("height"), 0f);
                    if (w <= 0f || h <= 0f) {
                        return null;
                    }

                    float rx = ReadLengthOrDefault(reader.GetAttribute("rx"), 0f);
                    float ry = ReadLengthOrDefault(reader.GetAttribute("ry"), rx);
                    if (rx <= 0f && ry > 0f) {
                        rx = ry;
                    }

                    rx = Mathf.Clamp(rx, 0f, w * 0.5f);
                    ry = Mathf.Clamp(ry, 0f, h * 0.5f);
                    if (rx <= 1e-4f || ry <= 1e-4f) {
                        return string.Format(
                            CultureInfo.InvariantCulture,
                            "M {0} {1} H {2} V {3} H {0} Z",
                            x,
                            y,
                            x + w,
                            y + h);
                    }

                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "M {0} {1} H {2} A {3} {4} 0 0 1 {5} {6} V {7} A {3} {4} 0 0 1 {2} {8} H {0} A {3} {4} 0 0 1 {9} {7} V {6} A {3} {4} 0 0 1 {0} {1} Z",
                        x + rx,
                        y,
                        x + w - rx,
                        rx,
                        ry,
                        x + w,
                        y + ry,
                        y + h - ry,
                        y + h,
                        x);
                }

                case "polygon":
                    return BuildPolyPathData(reader.GetAttribute("points"), closed: true);

                case "polyline":
                    return BuildPolyPathData(reader.GetAttribute("points"), closed: false);

                case "line": {
                    float x1 = ReadLengthOrDefault(reader.GetAttribute("x1"), 0f);
                    float y1 = ReadLengthOrDefault(reader.GetAttribute("y1"), 0f);
                    float x2 = ReadLengthOrDefault(reader.GetAttribute("x2"), 0f);
                    float y2 = ReadLengthOrDefault(reader.GetAttribute("y2"), 0f);
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "M {0} {1} L {2} {3}",
                        x1,
                        y1,
                        x2,
                        y2);
                }

                default:
                    return null;
            }
        }

        private static string BuildPolyPathData(string pointsAttr, bool closed) {
            if (string.IsNullOrWhiteSpace(pointsAttr)) {
                return null;
            }

            List<float> coords = ParseFloatList(pointsAttr);
            if (coords.Count < 4) {
                return null;
            }

            int pairCount = coords.Count / 2;
            var sb = new StringBuilder(pairCount * 16);
            sb.AppendFormat(CultureInfo.InvariantCulture, "M {0} {1}", coords[0], coords[1]);
            for (int i = 1; i < pairCount; i++) {
                sb.AppendFormat(CultureInfo.InvariantCulture, " L {0} {1}", coords[i * 2], coords[i * 2 + 1]);
            }

            if (closed) {
                sb.Append(" Z");
            }

            return sb.ToString();
        }

        private static SvgStyleState ParseElementStyle(
            XmlReader reader,
            SvgStyleState parentStyle,
            string localName) {
            SvgStyleState st = parentStyle;

            string display = reader.GetAttribute("display");
            string visibility = reader.GetAttribute("visibility");
            if (string.Equals(display, "none", StringComparison.OrdinalIgnoreCase)) {
                st.DisplayHidden = true;
            }

            if (string.Equals(visibility, "hidden", StringComparison.OrdinalIgnoreCase)) {
                st.VisibilityHidden = true;
            } else if (string.Equals(visibility, "visible", StringComparison.OrdinalIgnoreCase)) {
                st.VisibilityHidden = false;
            }

            ApplyStyleProperty(ref st, "fill", reader.GetAttribute("fill"));
            ApplyStyleProperty(ref st, "stroke", reader.GetAttribute("stroke"));
            ApplyStyleProperty(ref st, "stroke-width", reader.GetAttribute("stroke-width"));
            ApplyStyleProperty(ref st, "opacity", reader.GetAttribute("opacity"));
            ApplyStyleProperty(ref st, "data-fx-accent", reader.GetAttribute("data-fx-accent"));

            string styleAttr = reader.GetAttribute("style");
            if (!string.IsNullOrWhiteSpace(styleAttr)) {
                string[] parts = styleAttr.Split(';');
                for (int i = 0; i < parts.Length; i++) {
                    string decl = parts[i];
                    int colonIdx = decl.IndexOf(':');
                    if (colonIdx <= 0) {
                        continue;
                    }

                    string propName = decl.Substring(0, colonIdx).Trim();
                    string propVal = decl.Substring(colonIdx + 1).Trim();
                    ApplyStyleProperty(ref st, propName, propVal);
                }
            }

            if (string.Equals(localName, "line", StringComparison.OrdinalIgnoreCase)) {
                st.HasFill = false;
                if (!st.HasStroke) {
                    st.HasStroke = true;
                }
            } else if (string.Equals(localName, "polyline", StringComparison.OrdinalIgnoreCase) &&
                       st.HasStroke &&
                       string.IsNullOrWhiteSpace(reader.GetAttribute("fill")) &&
                       !StyleDeclaresProperty(styleAttr, "fill")) {
                st.HasFill = false;
            }

            return st;
        }

        private static bool StyleDeclaresProperty(string styleAttr, string targetProp) {
            if (string.IsNullOrWhiteSpace(styleAttr)) {
                return false;
            }

            string[] parts = styleAttr.Split(';');
            for (int i = 0; i < parts.Length; i++) {
                int colon = parts[i].IndexOf(':');
                if (colon <= 0) {
                    continue;
                }

                string propName = parts[i].Substring(0, colon).Trim();
                if (string.Equals(propName, targetProp, StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }

            return false;
        }

        private static void ApplyStyleProperty(ref SvgStyleState st, string propName, string value) {
            if (string.IsNullOrWhiteSpace(value)) {
                return;
            }

            string v = value.Trim();
            switch (propName.ToLowerInvariant()) {
                case "display":
                    if (string.Equals(v, "none", StringComparison.OrdinalIgnoreCase)) {
                        st.DisplayHidden = true;
                    }

                    break;
                case "visibility":
                    if (string.Equals(v, "hidden", StringComparison.OrdinalIgnoreCase)) {
                        st.VisibilityHidden = true;
                    } else if (string.Equals(v, "visible", StringComparison.OrdinalIgnoreCase)) {
                        st.VisibilityHidden = false;
                    }

                    break;
                case "opacity":
                    if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float op) && op <= 0.001f) {
                        st.DisplayHidden = true;
                    }

                    break;
                case "fill":
                    if (string.Equals(v, "none", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(v, "transparent", StringComparison.OrdinalIgnoreCase)) {
                        st.HasFill = false;
                    } else {
                        st.HasFill = true;
                    }

                    break;
                case "stroke":
                    if (string.Equals(v, "none", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(v, "transparent", StringComparison.OrdinalIgnoreCase)) {
                        st.HasStroke = false;
                    } else {
                        st.HasStroke = true;
                    }

                    break;
                case "stroke-width":
                    if (TryParseLength(v, out float sw)) {
                        if (sw <= 0f) {
                            st.HasStroke = false;
                            st.StrokeWidth = 0f;
                        } else {
                            st.StrokeWidth = sw;
                        }
                    }

                    break;
                case "data-fx-accent":
                    if (string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)) {
                        st.IsAccent = true;
                        st.AccentOnly = false;
                        st.AccentStrength = 1f;
                    } else if (string.Equals(v, "only", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(v, "overlay", StringComparison.OrdinalIgnoreCase)) {
                        st.IsAccent = true;
                        st.AccentOnly = true;
                        st.AccentStrength = 1f;
                    } else if (string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)) {
                        st.IsAccent = false;
                        st.AccentOnly = false;
                    } else if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float strength)) {
                        st.IsAccent = strength > 0f;
                        st.AccentOnly = false;
                        st.AccentStrength = Mathf.Clamp(strength, 0f, 2f);
                    }

                    break;
            }
        }

        private static SvgMatrix2D ParseTransformAttribute(string transformAttr) {
            SvgMatrix2D result = SvgMatrix2D.Identity;
            if (string.IsNullOrWhiteSpace(transformAttr)) {
                return result;
            }

            int idx = 0;
            int len = transformAttr.Length;
            while (idx < len) {
                while (idx < len && (char.IsWhiteSpace(transformAttr[idx]) || transformAttr[idx] == ',')) {
                    idx++;
                }

                if (idx >= len) {
                    break;
                }

                int nameStart = idx;
                while (idx < len && char.IsLetter(transformAttr[idx])) {
                    idx++;
                }

                string fn = transformAttr.Substring(nameStart, idx - nameStart).ToLowerInvariant();
                while (idx < len && char.IsWhiteSpace(transformAttr[idx])) {
                    idx++;
                }

                if (idx >= len || transformAttr[idx] != '(') {
                    break;
                }

                int openIdx = idx;
                int closeIdx = transformAttr.IndexOf(')', openIdx + 1);
                if (closeIdx < 0) {
                    break;
                }

                string argsText = transformAttr.Substring(openIdx + 1, closeIdx - openIdx - 1);
                List<float> args = ParseFloatList(argsText);
                SvgMatrix2D next = SvgMatrix2D.Identity;

                switch (fn) {
                    case "translate" when args.Count >= 1:
                        next = SvgMatrix2D.Translate(args[0], args.Count >= 2 ? args[1] : 0f);
                        break;
                    case "scale" when args.Count >= 1:
                        next = SvgMatrix2D.Scale(args[0], args.Count >= 2 ? args[1] : args[0]);
                        break;
                    case "rotate" when args.Count >= 1:
                        if (args.Count >= 3) {
                            SvgMatrix2D t1 = SvgMatrix2D.Translate(args[1], args[2]);
                            SvgMatrix2D r = SvgMatrix2D.Rotate(args[0]);
                            SvgMatrix2D t2 = SvgMatrix2D.Translate(-args[1], -args[2]);
                            next = SvgMatrix2D.Multiply(in t1, SvgMatrix2D.Multiply(in r, in t2));
                        } else {
                            next = SvgMatrix2D.Rotate(args[0]);
                        }

                        break;
                    case "skewx" when args.Count >= 1:
                        next = SvgMatrix2D.SkewX(args[0]);
                        break;
                    case "skewy" when args.Count >= 1:
                        next = SvgMatrix2D.SkewY(args[0]);
                        break;
                    case "matrix" when args.Count >= 6:
                        next = new SvgMatrix2D {
                            A = args[0],
                            B = args[1],
                            C = args[2],
                            D = args[3],
                            E = args[4],
                            F = args[5]
                        };
                        break;
                }

                result = SvgMatrix2D.Multiply(in result, in next);
                idx = closeIdx + 1;
            }

            return result;
        }

        private static List<float> ParseFloatList(string raw) {
            var list = new List<float>(8);
            if (string.IsNullOrWhiteSpace(raw)) {
                return list;
            }

            int i = 0;
            int len = raw.Length;
            while (i < len) {
                while (i < len && (char.IsWhiteSpace(raw[i]) || raw[i] == ',')) {
                    i++;
                }

                if (i >= len) {
                    break;
                }

                int start = i;
                if (raw[i] == '+' || raw[i] == '-') {
                    i++;
                }

                bool hasDigits = false;
                while (i < len && char.IsDigit(raw[i])) {
                    hasDigits = true;
                    i++;
                }

                if (i < len && raw[i] == '.') {
                    i++;
                    while (i < len && char.IsDigit(raw[i])) {
                        hasDigits = true;
                        i++;
                    }
                }

                if (i < len && (raw[i] == 'e' || raw[i] == 'E')) {
                    i++;
                    if (i < len && (raw[i] == '+' || raw[i] == '-')) {
                        i++;
                    }

                    while (i < len && char.IsDigit(raw[i])) {
                        i++;
                    }
                }

                if (!hasDigits) {
                    i++;
                    continue;
                }

                string token = raw.Substring(start, i - start);
                if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float val) &&
                    !float.IsNaN(val) &&
                    !float.IsInfinity(val)) {
                    list.Add(val);
                }
            }

            return list;
        }

        private static bool TryParseLength(string raw, out float value) {
            value = 0f;
            if (string.IsNullOrWhiteSpace(raw)) {
                return false;
            }

            string trimmed = raw.Trim();
            if (trimmed.EndsWith("%", StringComparison.Ordinal)) {
                return false;
            }

            if (trimmed.EndsWith("px", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("pt", StringComparison.OrdinalIgnoreCase) ||
                trimmed.EndsWith("em", StringComparison.OrdinalIgnoreCase)) {
                trimmed = trimmed.Substring(0, trimmed.Length - 2).Trim();
            }

            return float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                   !float.IsNaN(value) &&
                   !float.IsInfinity(value);
        }

        private static float ReadLengthOrDefault(string raw, float fallback) {
            return TryParseLength(raw, out float v) ? v : fallback;
        }
    }
}
