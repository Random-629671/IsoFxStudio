using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Core;
using FxStudio.Editor.Staging;
using Unity.Collections;
using UnityEngine;

namespace FxStudio.Editor.Mcp {
    public struct ContactTile {
        public Texture2D Texture;
        public string Title;
        public string Subtitle;
        public Color32 AccentBorderColor;
        public bool HasAccentBorder;
    }

    public static class ContactSheetStitcher {
        private static readonly Color32 SheetBackgroundColor = new Color32(16, 18, 22, 255);
        private static readonly Color32 HeaderBackgroundColor = new Color32(26, 30, 38, 255);
        private static readonly Color32 HeaderBorderColor = new Color32(58, 68, 86, 255);
        private static readonly Color32 DefaultTileBorderColor = new Color32(48, 56, 70, 255);
        private static readonly Color32 BadgeBackgroundColor = new Color32(10, 12, 16, 200);
        private static readonly Color32 LegendPanelColor = new Color32(10, 12, 16, 224);
        private static readonly Color32 ClipRowHighlightColor = new Color32(105, 18, 18, 215);
        private static readonly Color32 ClipAlertColor = new Color32(255, 92, 82, 255);
        private static readonly Color32 AnomalyCircleColor = new Color32(255, 48, 48, 255);
        private static readonly Color32 InactiveTrackColor = new Color32(142, 150, 165, 255);
        private static readonly Color32 TextPrimaryColor = new Color32(236, 240, 248, 255);
        private static readonly Color32 TextSecondaryColor = new Color32(168, 186, 214, 255);

        private static readonly Color32[] TrackAttributionColors = {
            new Color32(60, 225, 255, 255),
            new Color32(255, 195, 50, 255),
            new Color32(255, 95, 215, 255),
            new Color32(105, 245, 105, 255),
            new Color32(255, 130, 50, 255),
            new Color32(165, 135, 255, 255),
            new Color32(250, 245, 90, 255),
            new Color32(75, 245, 195, 255)
        };

        public static Texture2D StitchGrid(
            IReadOnlyList<ContactTile> tiles,
            int columns,
            string headerTitle,
            string headerSubtitle,
            int borderPx = 2,
            int outerPadding = 8,
            int cellGap = 6,
            int headerHeight = 46) {
            if (tiles == null || tiles.Count == 0) {
                throw new FxStudioBuildException("Cannot stitch an empty ContactSheet.");
            }

            Texture2D firstTex = tiles[0].Texture;
            if (firstTex == null) {
                throw new FxStudioBuildException("First ContactTile texture cannot be null.");
            }

            int tileWidth = firstTex.width;
            int tileHeight = firstTex.height;
            int cols = Mathf.Clamp(columns, 1, tiles.Count);
            int rows = Mathf.CeilToInt(tiles.Count / (float)cols);

            int sheetWidth = outerPadding * 2 + cols * tileWidth + (cols - 1) * cellGap;
            int sheetHeight = outerPadding * 2 + headerHeight + rows * tileHeight + (rows - 1) * cellGap;

            var sheetPixels = new Color32[sheetWidth * sheetHeight];
            FillBuffer(sheetPixels, SheetBackgroundColor);

            FxBitmapFont.FillRect(sheetPixels, sheetWidth, sheetHeight, 0, 0, sheetWidth, headerHeight, HeaderBackgroundColor);
            FxBitmapFont.FillRect(sheetPixels, sheetWidth, sheetHeight, 0, headerHeight - 2, sheetWidth, 2, HeaderBorderColor);

            if (!string.IsNullOrEmpty(headerTitle)) {
                FxBitmapFont.DrawText(sheetPixels, sheetWidth, sheetHeight, 12, 7, headerTitle, TextPrimaryColor, scale: 2);
            }

            if (!string.IsNullOrEmpty(headerSubtitle)) {
                FxBitmapFont.DrawText(sheetPixels, sheetWidth, sheetHeight, 12, 26, headerSubtitle, TextSecondaryColor, scale: 1);
            }

            for (int i = 0; i < tiles.Count; i++) {
                ContactTile tile = tiles[i];
                if (tile.Texture == null) {
                    continue;
                }

                int col = i % cols;
                int row = i / cols;
                int dstX = outerPadding + col * (tileWidth + cellGap);
                int dstY = headerHeight + outerPadding + row * (tileHeight + cellGap);

                if (tile.Texture.format == TextureFormat.RGBA32) {
                    NativeArray<Color32> srcRaw = tile.Texture.GetRawTextureData<Color32>();
                    BlitTileTopDownNative(
                        srcRaw,
                        tile.Texture.width,
                        tile.Texture.height,
                        sheetPixels,
                        sheetWidth,
                        sheetHeight,
                        dstX,
                        dstY,
                        tileWidth,
                        tileHeight);
                } else {
                    BlitTileTopDown(
                        tile.Texture.GetPixels32(),
                        tile.Texture.width,
                        tile.Texture.height,
                        sheetPixels,
                        sheetWidth,
                        sheetHeight,
                        dstX,
                        dstY,
                        tileWidth,
                        tileHeight);
                }

                Color32 border = tile.HasAccentBorder ? tile.AccentBorderColor : DefaultTileBorderColor;
                int bThick = tile.HasAccentBorder ? Mathf.Max(3, borderPx) : borderPx;
                FxBitmapFont.DrawRectOutline(sheetPixels, sheetWidth, sheetHeight, dstX, dstY, tileWidth, tileHeight, bThick, border);

                int labelY = dstY + 8;
                if (!string.IsNullOrEmpty(tile.Title)) {
                    Color32 titleColor = tile.HasAccentBorder ? tile.AccentBorderColor : TextPrimaryColor;
                    FxBitmapFont.DrawTextWithBadge(
                        sheetPixels,
                        sheetWidth,
                        sheetHeight,
                        dstX + 10,
                        labelY,
                        tile.Title,
                        titleColor,
                        BadgeBackgroundColor,
                        scale: tileWidth >= 420 ? 2 : 1,
                        padding: 4);
                    labelY += tileWidth >= 420 ? 22 : 14;
                }

                if (!string.IsNullOrEmpty(tile.Subtitle)) {
                    FxBitmapFont.DrawTextWithBadge(
                        sheetPixels,
                        sheetWidth,
                        sheetHeight,
                        dstX + 10,
                        labelY,
                        tile.Subtitle,
                        TextSecondaryColor,
                        BadgeBackgroundColor,
                        scale: 1,
                        padding: 3);
                }
            }

            var output = new Texture2D(sheetWidth, sheetHeight, TextureFormat.RGBA32, mipChain: false, linear: false);
            try {
                output.SetPixels32(sheetPixels);
                output.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                return output;
            } catch {
                UnityEngine.Object.DestroyImmediate(output);
                throw;
            }
        }

        public static void AnnotateSingleTile(
            Texture2D targetTex,
            string headerLine,
            string footerLine) {
            if (targetTex == null) {
                return;
            }

            int w = targetTex.width;
            int h = targetTex.height;
            Color32[] pixels = targetTex.GetPixels32();

            if (!string.IsNullOrEmpty(headerLine)) {
                FxBitmapFont.DrawTextWithBadge(
                    pixels,
                    w,
                    h,
                    12,
                    12,
                    headerLine,
                    TextPrimaryColor,
                    BadgeBackgroundColor,
                    scale: w >= 768 ? 2 : 1,
                    padding: 5);
            }

            if (!string.IsNullOrEmpty(footerLine)) {
                int scale = w >= 768 ? 2 : 1;
                int textH = FxBitmapFont.MeasureTextHeight(footerLine, scale);
                FxBitmapFont.DrawTextWithBadge(
                    pixels,
                    w,
                    h,
                    12,
                    h - textH - 12,
                    footerLine,
                    TextSecondaryColor,
                    BadgeBackgroundColor,
                    scale: scale,
                    padding: 5);
            }

            targetTex.SetPixels32(pixels);
            targetTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        public static void OverlayAnomalyHighlight(
            Texture2D targetTex,
            TrackTelemetryEntry targetTrack,
            FxAuditIssue issue,
            bool dashedRing = false,
            string footerHint = null) {
            if (targetTex == null || issue == null) {
                return;
            }

            int w = targetTex.width;
            int h = targetTex.height;
            Color32[] pixels = targetTex.GetPixels32();

            if (targetTrack != null && (targetTrack.HasScreenBBox || targetTrack.IsOnScreen)) {
                float cxNorm = targetTrack.IsOnScreen
                    ? targetTrack.ScreenCentroidX
                    : Mathf.Clamp01((targetTrack.ScreenBBoxMinX + targetTrack.ScreenBBoxMaxX) * 0.5f);
                float cyNorm = targetTrack.IsOnScreen
                    ? targetTrack.ScreenCentroidY
                    : Mathf.Clamp01((targetTrack.ScreenBBoxMinY + targetTrack.ScreenBBoxMaxY) * 0.5f);

                int cx = Mathf.Clamp(Mathf.RoundToInt(cxNorm * (w - 1)), 16, w - 17);
                int cy = Mathf.Clamp(Mathf.RoundToInt(cyNorm * (h - 1)), 16, h - 17);
                float ringRadius = Mathf.Max(22f, w * 0.08f);

                if (targetTrack.HasScreenBBox) {
                    int bx0 = Mathf.Clamp(Mathf.RoundToInt(targetTrack.ScreenBBoxMinX * (w - 1)), 3, w - 10);
                    int by0 = Mathf.Clamp(Mathf.RoundToInt(targetTrack.ScreenBBoxMinY * (h - 1)), 3, h - 10);
                    int bx1 = Mathf.Clamp(Mathf.RoundToInt(targetTrack.ScreenBBoxMaxX * (w - 1)), bx0 + 6, w - 3);
                    int by1 = Mathf.Clamp(Mathf.RoundToInt(targetTrack.ScreenBBoxMaxY * (h - 1)), by0 + 6, h - 3);
                    int boxW = bx1 - bx0 + 1;
                    int boxH = by1 - by0 + 1;

                    FxBitmapFont.DrawRectOutline(pixels, w, h, bx0, by0, boxW, boxH, thickness: 3, AnomalyCircleColor);
                    ringRadius = Mathf.Clamp(Mathf.Max(boxW, boxH) * 0.62f, 22f, w * 0.44f);
                }

                DrawScreenCircle(pixels, w, h, cx, cy, ringRadius, 36, AnomalyCircleColor, thickness: 3, dashed: dashedRing);

                string badge = !string.IsNullOrEmpty(targetTrack.Tag)
                    ? $"[!{targetTrack.Tag}] {issue.Code}"
                    : $"[!] {issue.Code}";
                int badgeX = Mathf.Clamp(cx - FxBitmapFont.MeasureTextWidth(badge, 1) / 2, 8, Mathf.Max(8, w - 180));
                int badgeY = Mathf.Clamp(Mathf.RoundToInt(cy - ringRadius) - 16, 44, h - 42);
                FxBitmapFont.DrawTextWithBadge(
                    pixels,
                    w,
                    h,
                    badgeX,
                    badgeY,
                    badge,
                    AnomalyCircleColor,
                    BadgeBackgroundColor,
                    scale: 1,
                    padding: 3);
            } else {
                DrawScreenCircle(pixels, w, h, w * 0.5f, h * 0.5f, w * 0.24f, 36, AnomalyCircleColor, thickness: 2, dashed: true);
                FxBitmapFont.DrawTextWithBadge(
                    pixels,
                    w,
                    h,
                    10,
                    h - 36,
                    $"[!] {issue.Code}",
                    AnomalyCircleColor,
                    BadgeBackgroundColor,
                    scale: 1,
                    padding: 4);
            }

            if (!string.IsNullOrEmpty(footerHint)) {
                int maxChars = Mathf.Max(20, (w - 20) / 6);
                string trimmed = footerHint.Length > maxChars
                    ? footerHint.Substring(0, maxChars - 3) + "..."
                    : footerHint;
                FxBitmapFont.DrawTextWithBadge(
                    pixels,
                    w,
                    h,
                    8,
                    h - 18,
                    trimmed,
                    TextPrimaryColor,
                    ClipRowHighlightColor,
                    scale: 1,
                    padding: 3);
            }

            targetTex.SetPixels32(pixels);
            targetTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        public static void OverlayTrackAttribution(
            Texture2D targetTex,
            IReadOnlyList<TrackTelemetryEntry> tracks,
            string topHeader) {
            if (targetTex == null) {
                return;
            }

            int w = targetTex.width;
            int h = targetTex.height;
            Color32[] pixels = targetTex.GetPixels32();

            int headerScale = w >= 768 ? 2 : 1;
            if (!string.IsNullOrEmpty(topHeader)) {
                FxBitmapFont.DrawTextWithBadge(pixels, w, h, 12, 12, topHeader, TextPrimaryColor, BadgeBackgroundColor, headerScale, 5);
            }

            if (tracks == null || tracks.Count == 0) {
                FxBitmapFont.DrawTextWithBadge(pixels, w, h, 12, h - 28, "No compiled tracks on FX.", TextSecondaryColor, BadgeBackgroundColor, 1, 5);
                targetTex.SetPixels32(pixels);
                targetTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                return;
            }

            int rowHeight = 13;
            int legendPad = 8;
            int legendTitleH = 14;
            int maxRows = Mathf.Max(1, Mathf.Min(tracks.Count, (h / 3) / rowHeight));
            int legendHeight = legendTitleH + maxRows * rowHeight + legendPad * 2;
            int legendX = 8;
            int legendY = h - legendHeight - 8;
            int legendW = w - 16;

            var placedBadgeRects = new List<RectInt>(tracks.Count);
            int badgeScale = w >= 768 ? 2 : 1;
            int headerBottomLimit = headerScale >= 2 ? 42 : 28;

            for (int i = 0; i < tracks.Count; i++) {
                TrackTelemetryEntry track = tracks[i];
                if (!track.IsVisible || !track.IsOnScreen) {
                    continue;
                }

                Color32 trackColor = TrackAttributionColors[i % TrackAttributionColors.Length];
                if (track.HasScreenBBox) {
                    int bx0 = Mathf.Clamp(Mathf.RoundToInt(track.ScreenBBoxMinX * (w - 1)), 2, w - 9);
                    int by0 = Mathf.Clamp(Mathf.RoundToInt(track.ScreenBBoxMinY * (h - 1)), 2, h - 9);
                    int bx1 = Mathf.Clamp(Mathf.RoundToInt(track.ScreenBBoxMaxX * (w - 1)), bx0 + 6, w - 2);
                    int by1 = Mathf.Clamp(Mathf.RoundToInt(track.ScreenBBoxMaxY * (h - 1)), by0 + 6, h - 2);

                    int boxW = bx1 - bx0 + 1;
                    int boxH = by1 - by0 + 1;
                    FxBitmapFont.DrawRectOutline(pixels, w, h, bx0, by0, boxW, boxH, thickness: track.IsClippingFloor ? 3 : 2, trackColor);
                    if (track.IsClippingFloor && boxW > 8 && boxH > 8) {
                        FxBitmapFont.DrawRectOutline(pixels, w, h, bx0 + 3, by0 + 3, boxW - 6, boxH - 6, thickness: 1, ClipAlertColor);
                    }
                }

                int cx = Mathf.Clamp(Mathf.RoundToInt(track.ScreenCentroidX * (w - 1)), 6, w - 7);
                int cy = Mathf.Clamp(Mathf.RoundToInt(track.ScreenCentroidY * (h - 1)), 6, h - 7);
                FxBitmapFont.FillRect(pixels, w, h, cx - 2, cy - 2, 5, 5, trackColor);

                string badgeText = track.IsClippingFloor ? $"[{track.Tag}!]" : $"[{track.Tag}]";
                int badgeTextW = FxBitmapFont.MeasureTextWidth(badgeText, badgeScale);
                int badgeTextH = FxBitmapFont.MeasureTextHeight(badgeText, badgeScale);
                int badgePad = 3;
                int boxFullW = badgeTextW + badgePad * 2;
                int boxFullH = badgeTextH + badgePad * 2;

                int badgeX = Mathf.Clamp(cx - boxFullW / 2, 8, w - boxFullW - 8);
                int badgeY = Mathf.Clamp(cy - boxFullH / 2, headerBottomLimit, legendY - boxFullH - 6);

                var candidateRect = new RectInt(badgeX, badgeY, boxFullW, boxFullH);
                int stepDir = -1;
                for (int tries = 0; tries < 12 && OverlapsAny(candidateRect, placedBadgeRects); tries++) {
                    int nextY = candidateRect.y + stepDir * (boxFullH + 4);
                    if (nextY < headerBottomLimit) {
                        stepDir = 1;
                        nextY = cy + (tries + 1) * (boxFullH + 4);
                    }

                    if (nextY + boxFullH > legendY - 4) {
                        badgeX = Mathf.Clamp(badgeX + boxFullW + 6, 8, w - boxFullW - 8);
                        nextY = Mathf.Clamp(cy - boxFullH / 2, headerBottomLimit, legendY - boxFullH - 6);
                    }

                    candidateRect = new RectInt(badgeX, nextY, boxFullW, boxFullH);
                }

                placedBadgeRects.Add(candidateRect);

                int badgeCenterX = candidateRect.x + candidateRect.width / 2;
                int badgeCenterY = candidateRect.y + candidateRect.height / 2;
                if (Mathf.Abs(badgeCenterX - cx) > 6 || Mathf.Abs(badgeCenterY - cy) > 6) {
                    FxBitmapFont.DrawLine(pixels, w, h, cx, cy, badgeCenterX, badgeCenterY, trackColor, thickness: 1);
                }

                Color32 badgeTextColor = track.IsClippingFloor ? ClipAlertColor : trackColor;
                FxBitmapFont.DrawTextWithBadge(
                    pixels,
                    w,
                    h,
                    candidateRect.x + badgePad,
                    candidateRect.y + badgePad,
                    badgeText,
                    badgeTextColor,
                    BadgeBackgroundColor,
                    badgeScale,
                    badgePad);
            }

            FxBitmapFont.FillRect(pixels, w, h, legendX, legendY, legendW, legendHeight, LegendPanelColor, alphaBlend: true);
            FxBitmapFont.DrawRectOutline(pixels, w, h, legendX, legendY, legendW, legendHeight, 1, HeaderBorderColor);
            FxBitmapFont.DrawText(pixels, w, h, legendX + legendPad, legendY + 5, "TRACK ATTRIBUTION LEGEND", TextPrimaryColor, scale: 1);

            int maxChars = Mathf.Max(24, (legendW - 32) / 6);
            for (int i = 0; i < maxRows; i++) {
                TrackTelemetryEntry track = tracks[i];
                int rowY = legendY + legendTitleH + 4 + i * rowHeight;
                Color32 trackColor = track.IsVisible
                    ? TrackAttributionColors[i % TrackAttributionColors.Length]
                    : InactiveTrackColor;

                if (track.IsClippingFloor) {
                    FxBitmapFont.FillRect(pixels, w, h, legendX + 2, rowY - 1, legendW - 4, rowHeight - 1, ClipRowHighlightColor, alphaBlend: true);
                }

                FxBitmapFont.FillRect(
                    pixels,
                    w,
                    h,
                    legendX + legendPad,
                    rowY + 1,
                    7,
                    7,
                    track.IsClippingFloor ? ClipAlertColor : trackColor);

                string lineToken = track.SourceLine > 0 ? $"L{track.SourceLine}" : "L?";
                string statusPart;
                if (!track.IsVisible) {
                    statusPart = "inactive";
                } else if (track.HasValidBounds) {
                    statusPart = string.Format(
                        CultureInfo.InvariantCulture,
                        "Y:[{0:0.00}..{1:0.00}m]{2}",
                        track.WorldBoundsMin.y,
                        track.WorldBoundsMax.y,
                        track.IsClippingFloor ? " [CLIP]" : string.Empty);
                } else {
                    statusPart = track.Kind;
                }

                string rowText = $"[{track.Tag}] {track.Name} -> {track.DslMethod} ({lineToken}, {statusPart})";
                if (rowText.Length > maxChars) {
                    rowText = rowText.Substring(0, maxChars - 3) + "...";
                }

                Color32 textColor = track.IsClippingFloor
                    ? ClipAlertColor
                    : (track.IsVisible ? TextPrimaryColor : InactiveTrackColor);
                FxBitmapFont.DrawText(pixels, w, h, legendX + legendPad + 12, rowY + 1, rowText, textColor, scale: 1);
            }

            targetTex.SetPixels32(pixels);
            targetTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        public static void OverlayBoundsWireframe(
            Texture2D targetTex,
            Camera camera,
            FxFrameSnapshot snapshot,
            FxMeta meta,
            string topHeader,
            string bottomStats,
            Vector3? anchorGroundOrigin = null) {
            if (targetTex == null || camera == null) {
                return;
            }

            int w = targetTex.width;
            int h = targetTex.height;
            Color32[] pixels = targetTex.GetPixels32();

            Matrix4x4 viewMat = camera.worldToCameraMatrix;
            Matrix4x4 projMat = camera.projectionMatrix;
            float nearZ = camera.nearClipPlane;
            Vector3 origin = anchorGroundOrigin ?? Vector3.zero;
            origin.y = 0f;

            DrawWorldCircle(
                pixels,
                w,
                h,
                viewMat,
                projMat,
                nearZ,
                origin + new Vector3(0f, 0.02f, 0f),
                meta.BoundsHintRadius,
                36,
                new Color32(70, 220, 255, 220),
                thickness: 2);

            DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, origin, origin + new Vector3(1.2f, 0f, 0f), new Color32(255, 80, 80, 255), 3);
            DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, origin, origin + new Vector3(0f, 1.8f, 0f), new Color32(90, 240, 110, 255), 3);
            DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, origin, origin + new Vector3(0f, 0f, 1.2f), new Color32(80, 150, 255, 255), 3);

            if (snapshot != null && snapshot.HasValidBounds) {
                Bounds b = snapshot.WorldBounds;
                Vector3 min = b.min;
                Vector3 max = b.max;

                var c = new Vector3[8];
                c[0] = new Vector3(min.x, min.y, min.z);
                c[1] = new Vector3(max.x, min.y, min.z);
                c[2] = new Vector3(max.x, min.y, max.z);
                c[3] = new Vector3(min.x, min.y, max.z);
                c[4] = new Vector3(min.x, max.y, min.z);
                c[5] = new Vector3(max.x, max.y, min.z);
                c[6] = new Vector3(max.x, max.y, max.z);
                c[7] = new Vector3(min.x, max.y, max.z);

                var boxColor = new Color32(255, 215, 45, 255);
                var floorClipColor = new Color32(255, 70, 70, 255);

                Color32 bottomColor = min.y < -0.05f ? floorClipColor : boxColor;
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[0], c[1], bottomColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[1], c[2], bottomColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[2], c[3], bottomColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[3], c[0], bottomColor, 2);

                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[4], c[5], boxColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[5], c[6], boxColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[6], c[7], boxColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[7], c[4], boxColor, 2);

                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[0], c[4], boxColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[1], c[5], boxColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[2], c[6], boxColor, 2);
                DrawWorldSegment(pixels, w, h, viewMat, projMat, nearZ, c[3], c[7], boxColor, 2);
            }

            if (!string.IsNullOrEmpty(topHeader)) {
                FxBitmapFont.DrawTextWithBadge(pixels, w, h, 12, 12, topHeader, TextPrimaryColor, BadgeBackgroundColor, w >= 768 ? 2 : 1, 5);
            }

            if (!string.IsNullOrEmpty(bottomStats)) {
                int scale = w >= 768 ? 2 : 1;
                int textH = FxBitmapFont.MeasureTextHeight(bottomStats, scale);
                FxBitmapFont.DrawTextWithBadge(pixels, w, h, 12, h - textH - 12, bottomStats, new Color32(255, 224, 110, 255), BadgeBackgroundColor, scale, 5);
            }

            targetTex.SetPixels32(pixels);
            targetTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        }

        public static Texture2D BuildOverdrawHeatmapTexture(
            Texture2D beautyBackdrop,
            Color[] overdrawRawPixels,
            int width,
            int height,
            OverdrawMeasurement measurement,
            float budgetMaxLayers,
            string topHeader,
            string bottomStats) {
            if (overdrawRawPixels == null || overdrawRawPixels.Length != width * height) {
                throw new FxStudioBuildException("Overdraw raw pixel buffer dimensions do not match target image.");
            }

            Color32[] backdrop = beautyBackdrop != null && beautyBackdrop.width == width && beautyBackdrop.height == height
                ? beautyBackdrop.GetPixels32()
                : null;

            var outPixels = new Color32[width * height];
            var softHaloColor = new Color32(55, 115, 195, 255);
            for (int i = 0; i < outPixels.Length; i++) {
                float layers = overdrawRawPixels[i].r * 32.0f;
                float softHalo = overdrawRawPixels[i].g * 32.0f;
                Color32 baseTone;
                if (backdrop != null) {
                    Color32 b = backdrop[i];
                    byte luma = (byte)Mathf.Clamp((b.r * 77 + b.g * 150 + b.b * 29) >> 10, 12, 64);
                    baseTone = new Color32(luma, luma, (byte)Mathf.Min(255, luma + 6), 255);
                } else {
                    baseTone = new Color32(14, 16, 20, 255);
                }

                if (layers > 0.25f) {
                    Color32 heat = EvaluateOverdrawColor(layers);
                    float alpha = Mathf.Clamp(0.65f + (layers / 8f) * 0.35f, 0.65f, 1f);
                    outPixels[i] = Color32.Lerp(baseTone, heat, alpha);
                } else if (softHalo > 0.25f) {
                    float haloAlpha = Mathf.Clamp(0.28f + (softHalo / 12f) * 0.42f, 0.28f, 0.72f);
                    outPixels[i] = Color32.Lerp(baseTone, softHaloColor, haloAlpha);
                } else {
                    outPixels[i] = baseTone;
                }
            }

            int barWidth = Mathf.Clamp(width / 28, 16, 26);
            int barHeight = Mathf.Clamp(height / 2, 160, height - 100);
            int barX = width - barWidth - 18;
            int barY = 72;

            FxBitmapFont.FillRect(outPixels, width, height, barX - 42, barY - 24, barWidth + 52, barHeight + 36, BadgeBackgroundColor, alphaBlend: true);
            FxBitmapFont.DrawText(outPixels, width, height, barX - 36, barY - 18, "LAYERS", TextPrimaryColor, scale: 1);

            for (int py = 0; py < barHeight; py++) {
                float frac = 1f - (py / (float)Mathf.Max(1, barHeight - 1));
                float sampleLayer = frac * 10.0f;
                Color32 c = EvaluateOverdrawColor(sampleLayer);
                FxBitmapFont.FillRect(outPixels, width, height, barX, barY + py, barWidth, 1, c);
            }

            FxBitmapFont.DrawRectOutline(outPixels, width, height, barX, barY, barWidth, barHeight, 1, TextSecondaryColor);
            FxBitmapFont.DrawText(outPixels, width, height, barX - 34, barY, "10+", new Color32(255, 190, 255, 255), 1);
            FxBitmapFont.DrawText(outPixels, width, height, barX - 34, barY + Mathf.RoundToInt(barHeight * 0.30f), "7x", new Color32(255, 80, 60, 255), 1);
            FxBitmapFont.DrawText(outPixels, width, height, barX - 34, barY + Mathf.RoundToInt(barHeight * 0.55f), "4x", new Color32(255, 220, 50, 255), 1);
            FxBitmapFont.DrawText(outPixels, width, height, barX - 34, barY + Mathf.RoundToInt(barHeight * 0.80f), "2x", new Color32(40, 235, 140, 255), 1);
            FxBitmapFont.DrawText(outPixels, width, height, barX - 34, barY + barHeight - 8, "0x", TextSecondaryColor, 1);

            int scale = width >= 768 ? 2 : 1;
            if (!string.IsNullOrEmpty(topHeader)) {
                FxBitmapFont.DrawTextWithBadge(outPixels, width, height, 12, 12, topHeader, TextPrimaryColor, BadgeBackgroundColor, scale, 5);
            }

            if (!string.IsNullOrEmpty(bottomStats)) {
                int textH = FxBitmapFont.MeasureTextHeight(bottomStats, scale);
                bool overBudget = measurement.PeakLayers > budgetMaxLayers;
                Color32 statColor = overBudget ? new Color32(255, 95, 80, 255) : new Color32(130, 240, 175, 255);
                FxBitmapFont.DrawTextWithBadge(outPixels, width, height, 12, height - textH - 12, bottomStats, statColor, BadgeBackgroundColor, scale, 5);
            }

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false, linear: false);
            try {
                tex.SetPixels32(outPixels);
                tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                return tex;
            } catch {
                UnityEngine.Object.DestroyImmediate(tex);
                throw;
            }
        }

        private static void DrawScreenCircle(
            Color32[] buffer,
            int width,
            int height,
            float cx,
            float cyTopDown,
            float radius,
            int segments,
            Color32 color,
            int thickness,
            bool dashed) {
            if (radius <= 2f || segments < 8) {
                return;
            }

            for (int i = 0; i < segments; i++) {
                if (dashed && (i % 2 == 1)) {
                    continue;
                }

                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                float x0 = cx + Mathf.Cos(a0) * radius;
                float y0 = cyTopDown + Mathf.Sin(a0) * radius;
                float x1 = cx + Mathf.Cos(a1) * radius;
                float y1 = cyTopDown + Mathf.Sin(a1) * radius;
                FxBitmapFont.DrawLine(buffer, width, height, x0, y0, x1, y1, color, thickness, dashed: false);
            }
        }

        private static bool OverlapsAny(RectInt candidate, List<RectInt> placed) {
            for (int i = 0; i < placed.Count; i++) {
                RectInt p = placed[i];
                if (candidate.x < p.xMax + 2 &&
                    candidate.xMax + 2 > p.x &&
                    candidate.y < p.yMax + 2 &&
                    candidate.yMax + 2 > p.y) {
                    return true;
                }
            }

            return false;
        }

        private static Color32 EvaluateOverdrawColor(float layers) {
            if (layers <= 1.0f) {
                float t = Mathf.Clamp01(layers);
                return Color32.Lerp(new Color32(20, 75, 210, 255), new Color32(25, 195, 255, 255), t);
            }

            if (layers <= 2.5f) {
                float t = Mathf.Clamp01((layers - 1.0f) / 1.5f);
                return Color32.Lerp(new Color32(25, 195, 255, 255), new Color32(30, 235, 120, 255), t);
            }

            if (layers <= 4.5f) {
                float t = Mathf.Clamp01((layers - 2.5f) / 2.0f);
                return Color32.Lerp(new Color32(30, 235, 120, 255), new Color32(255, 225, 45, 255), t);
            }

            if (layers <= 7.0f) {
                float t = Mathf.Clamp01((layers - 4.5f) / 2.5f);
                return Color32.Lerp(new Color32(255, 225, 45, 255), new Color32(255, 65, 35, 255), t);
            }

            float hotT = Mathf.Clamp01((layers - 7.0f) / 4.0f);
            return Color32.Lerp(new Color32(255, 65, 35, 255), new Color32(255, 210, 255, 255), hotT);
        }

        private static void DrawWorldCircle(
            Color32[] buffer,
            int width,
            int height,
            Matrix4x4 viewMat,
            Matrix4x4 projMat,
            float nearZ,
            Vector3 center,
            float radius,
            int segments,
            Color32 color,
            int thickness) {
            if (radius <= 0.01f || segments < 6) {
                return;
            }

            for (int i = 0; i < segments; i++) {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                Vector3 p0 = center + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 p1 = center + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                DrawWorldSegment(buffer, width, height, viewMat, projMat, nearZ, p0, p1, color, thickness, dashed: i % 2 == 1);
            }
        }

        private static void DrawWorldSegment(
            Color32[] buffer,
            int width,
            int height,
            Matrix4x4 viewMat,
            Matrix4x4 projMat,
            float nearZ,
            Vector3 worldA,
            Vector3 worldB,
            Color32 color,
            int thickness,
            bool dashed = false) {
            if (!TryProjectSegmentTopDown(viewMat, projMat, nearZ, width, height, worldA, worldB, out Vector2 a2d, out Vector2 b2d)) {
                return;
            }

            FxBitmapFont.DrawLine(buffer, width, height, a2d.x, a2d.y, b2d.x, b2d.y, color, thickness, dashed, dashPeriod: 10);
        }

        private static bool TryProjectSegmentTopDown(
            Matrix4x4 viewMat,
            Matrix4x4 projMat,
            float nearZ,
            int width,
            int height,
            Vector3 worldA,
            Vector3 worldB,
            out Vector2 topDownA,
            out Vector2 topDownB) {
            Vector3 va = viewMat.MultiplyPoint3x4(worldA);
            Vector3 vb = viewMat.MultiplyPoint3x4(worldB);
            float clipZ = -(nearZ + 0.01f);

            bool aBehind = va.z > clipZ;
            bool bBehind = vb.z > clipZ;
            if (aBehind && bBehind) {
                topDownA = default;
                topDownB = default;
                return false;
            }

            if (aBehind) {
                float t = (clipZ - va.z) / (vb.z - va.z);
                va = Vector3.Lerp(va, vb, t);
            } else if (bBehind) {
                float t = (clipZ - vb.z) / (va.z - vb.z);
                vb = Vector3.Lerp(vb, va, t);
            }

            topDownA = ViewPointToTopDownPixel(projMat, va, width, height);
            topDownB = ViewPointToTopDownPixel(projMat, vb, width, height);
            return true;
        }

        private static Vector2 ViewPointToTopDownPixel(Matrix4x4 projMat, Vector3 viewPos, int width, int height) {
            Vector4 clip = projMat * new Vector4(viewPos.x, viewPos.y, viewPos.z, 1f);
            float invW = Mathf.Abs(clip.w) > 1e-6f ? 1f / clip.w : 1f;
            float ndcX = clip.x * invW;
            float ndcY = clip.y * invW;

            float px = (ndcX * 0.5f + 0.5f) * (width - 1);
            float pyTopDown = (1f - (ndcY * 0.5f + 0.5f)) * (height - 1);
            return new Vector2(px, pyTopDown);
        }

        private static void BlitTileTopDownNative(
            NativeArray<Color32> srcPixels,
            int srcW,
            int srcH,
            Color32[] dstPixels,
            int dstW,
            int dstH,
            int dstX,
            int dstYTopDown,
            int copyW,
            int copyH) {
            int maxRows = Mathf.Min(srcH, copyH);
            int maxCols = Mathf.Min(srcW, copyW);

            for (int ty = 0; ty < maxRows; ty++) {
                int dstRowTopDown = dstYTopDown + ty;
                if (dstRowTopDown < 0 || dstRowDownOutOfBounds(dstRowTopDown, dstH)) {
                    continue;
                }

                int srcRowIndex = (srcH - 1 - ty) * srcW;
                int dstRowIndex = (dstH - 1 - dstRowTopDown) * dstW;
                for (int tx = 0; tx < maxCols; tx++) {
                    int dstCol = dstX + tx;
                    if (dstCol >= 0 && dstCol < dstW) {
                        dstPixels[dstRowIndex + dstCol] = srcPixels[srcRowIndex + tx];
                    }
                }
            }
        }

        private static bool dstRowDownOutOfBounds(int dstRowTopDown, int dstH) {
            return dstRowTopDown < 0 || dstRowTopDown >= dstH;
        }

        private static void BlitTileTopDown(
            Color32[] srcPixels,
            int srcW,
            int srcH,
            Color32[] dstPixels,
            int dstW,
            int dstH,
            int dstX,
            int dstYTopDown,
            int copyW,
            int copyH) {
            int maxRows = Mathf.Min(srcH, copyH);
            int maxCols = Mathf.Min(srcW, copyW);

            for (int ty = 0; ty < maxRows; ty++) {
                int dstRowTopDown = dstYTopDown + ty;
                if (dstRowTopDown < 0 || dstRowTopDown >= dstH) {
                    continue;
                }

                int srcRowIndex = (srcH - 1 - ty) * srcW;
                int dstRowIndex = (dstH - 1 - dstRowTopDown) * dstW;
                for (int tx = 0; tx < maxCols; tx++) {
                    int dstCol = dstX + tx;
                    if (dstCol >= 0 && dstCol < dstW) {
                        dstPixels[dstRowIndex + dstCol] = srcPixels[srcRowIndex + tx];
                    }
                }
            }
        }

        private static void FillBuffer(Color32[] buffer, Color32 color) {
            for (int i = 0; i < buffer.Length; i++) {
                buffer[i] = color;
            }
        }
    }
}
