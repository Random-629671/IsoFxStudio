using System;
using FxStudio.Shapes;
using UnityEngine;

namespace FxStudio.Core {
    public sealed partial class FxBlueprint {
        public FxBlueprint LoadSvgShape2D(
            string name,
            string svgRelativePath,
            int resolution = 256,
            bool autoFit = true,
            float autoFitMargin = 0.06f,
            float softEdge = 0.012f) {
            return LoadSvgShape2DInternal(
                name,
                svgRelativePath,
                resolution,
                autoFit,
                autoFitMargin,
                softEdge,
                configureOverlay: null);
        }

        public FxBlueprint LoadSvgShape2D(
            string name,
            string svgRelativePath,
            Action<FxShape2DBuilder> configureOverlay) {
            return LoadSvgShape2DInternal(
                name,
                svgRelativePath,
                resolution: 256,
                autoFit: true,
                autoFitMargin: 0.06f,
                softEdge: 0.012f,
                configureOverlay: configureOverlay);
        }

        public FxBlueprint LoadSvgShape2D(
            string name,
            string svgRelativePath,
            int resolution,
            Action<FxShape2DBuilder> configureOverlay) {
            return LoadSvgShape2DInternal(
                name,
                svgRelativePath,
                resolution,
                autoFit: true,
                autoFitMargin: 0.06f,
                softEdge: 0.012f,
                configureOverlay: configureOverlay);
        }

        private FxBlueprint LoadSvgShape2DInternal(
            string name,
            string svgRelativePath,
            int resolution,
            bool autoFit,
            float autoFitMargin,
            float softEdge,
            Action<FxShape2DBuilder> configureOverlay) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("LoadSvgShape2D name cannot be null or empty.");
            }

            if (string.IsNullOrWhiteSpace(svgRelativePath)) {
                throw new FxStudioBuildException($"LoadSvgShape2D '{name}' svgRelativePath cannot be null or empty.");
            }

            if (float.IsNaN(softEdge) || float.IsInfinity(softEdge) || softEdge <= 0f) {
                throw new FxStudioBuildException($"LoadSvgShape2D '{name}' softEdge must be finite and > 0, got {softEdge}.");
            }

            FxSvgDocumentData svgDoc = FxEmbeddedSvgRegistry.ResolveOrThrow(OwnerDefinitionTypeName, svgRelativePath);
            if (svgDoc.Layers == null || svgDoc.Layers.Length == 0) {
                throw new FxStudioBuildException($"SVG '{svgRelativePath}' contains no vector layers.");
            }

            return DefineShape2D(name, resolution, s => {
                s.ViewBox(svgDoc.ViewBoxWidth, svgDoc.ViewBoxHeight);
                s.SoftEdge(softEdge);

                for (int i = 0; i < svgDoc.Layers.Length; i++) {
                    FxSvgLayerData layer = svgDoc.Layers[i];
                    if (layer == null || layer.Points == null || layer.SubpathPointCounts == null || layer.Points.Length < 2) {
                        continue;
                    }

                    if (layer.HasFill) {
                        if (layer.AccentOnly) {
                            s.FillContours(layer.Points, layer.SubpathPointCounts, ShapeCombineOp.PaintAccent, 0.01f);
                            s.AsAccent(layer.AccentStrength);
                        } else {
                            s.FillContours(layer.Points, layer.SubpathPointCounts, ShapeCombineOp.Union, 0.01f);
                            if (layer.IsAccent) {
                                s.FillContours(layer.Points, layer.SubpathPointCounts, ShapeCombineOp.PaintAccent, 0.01f);
                                s.AsAccent(layer.AccentStrength);
                            }
                        }
                    }

                    if (layer.HasStroke) {
                        float strokeW = Mathf.Max(0.001f, layer.StrokeWidth);
                        if (layer.AccentOnly) {
                            s.StrokeContours(layer.Points, layer.SubpathPointCounts, strokeW, ShapeCombineOp.PaintAccent, 0.01f);
                            s.AsAccent(layer.AccentStrength);
                        } else {
                            s.StrokeContours(layer.Points, layer.SubpathPointCounts, strokeW, ShapeCombineOp.Union, 0.01f);
                            if (layer.IsAccent) {
                                s.StrokeContours(layer.Points, layer.SubpathPointCounts, strokeW, ShapeCombineOp.PaintAccent, 0.01f);
                                s.AsAccent(layer.AccentStrength);
                            }
                        }
                    }
                }

                if (autoFit) {
                    s.AutoFit(autoFitMargin);
                }

                configureOverlay?.Invoke(s);
            });
        }
    }
}
