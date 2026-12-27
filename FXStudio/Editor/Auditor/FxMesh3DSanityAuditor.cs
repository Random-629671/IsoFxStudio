using System;
using System.Collections.Generic;
using System.Globalization;
using FxStudio.Core;
using FxStudio.Editor.Staging;
using FxStudio.Shapes;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Auditor {
    public struct Mesh3DSanityReport {
        public int VertexCount;
        public int TriangleCount;
        public int DegenerateTriangleCount;
        public float DegenerateRatio;
        public bool HasNormalAnomaly;
        public bool IsClosedInverted;
        public int FlippedVertexNormalTriCount;
        public int NonManifoldWindingEdgeCount;
        public bool HasTangledSpine;
        public float MaxSpineKinkAngleDeg;
        public int TangledPointIndex;
        public float MaxRadiusToSegmentRatio;
        public string TangledCommandKind;
        public bool HasBlobSilhouette;
        public float SilhouetteSolidity;
        public float MeanSilhouetteOverlap;
        public int MaxRadialRepeat;
        public bool HasUvStretch;
        public float UvStretchRatio;
        public float ZeroUvTriangleRatio;

        public bool HasAnyError =>
            DegenerateRatio > 0.15f ||
            HasNormalAnomaly ||
            HasTangledSpine;

        public bool HasAnyIssue =>
            DegenerateRatio > 0.05f ||
            HasNormalAnomaly ||
            HasTangledSpine ||
            HasBlobSilhouette ||
            HasUvStretch;

        public string FormatDiagnosticSubtitle() {
            string kinkToken = HasTangledSpine
                ? string.Format(CultureInfo.InvariantCulture, "{0:0}d!", MaxSpineKinkAngleDeg)
                : "OK";
            string normToken = HasNormalAnomaly ? " | Norm=ERR!" : string.Empty;
            string blobToken = HasBlobSilhouette ? " | Blob!" : string.Empty;
            return string.Format(
                CultureInfo.InvariantCulture,
                "V={0} T={1} | Degen={2:0.0}% | Kink={3} | UVStretch={4:0.0}x{5}{6}",
                VertexCount,
                TriangleCount,
                DegenerateRatio * 100f,
                kinkToken,
                UvStretchRatio,
                normToken,
                blobToken);
        }
    }

    public static class FxMesh3DSanityAuditor {
        private const float DegenerateWarningRatio = 0.05f;
        private const float DegenerateErrorRatio = 0.15f;
        private const float MaxAllowedSpineBendDeg = 110f;
        private const float MaxAllowedRadiusToSegmentRatio = 0.85f;
        private const float MinLoftBendDegForPinchCheck = 15f;
        private const float MaxAllowedUvStretch = 8.0f;
        private const int SilhouetteGridSize = 64;
        private const float DefaultIsoPitchDeg = 48f;
        private const float DefaultIsoYawDeg = 45f;

        public static Mesh3DSanityReport Analyze(CustomMesh3DSpec spec, Mesh mesh) {
            return Analyze(spec, mesh, stageProfile: null);
        }

        public static Mesh3DSanityReport Analyze(
            CustomMesh3DSpec spec,
            Mesh mesh,
            PreviewStageProfile stageProfile) {
            var summary = new Mesh3DSanityReport {
                UvStretchRatio = 1.0f
            };

            if (spec == null || mesh == null) {
                return summary;
            }

            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Vector2[] uvs = mesh.uv;
            int[] triangles = mesh.triangles;

            summary.VertexCount = vertices != null ? vertices.Length : 0;
            summary.TriangleCount = triangles != null ? triangles.Length / 3 : 0;

            AnalyzeSpecTopology(spec, ref summary);

            if (vertices == null || triangles == null || triangles.Length < 3) {
                return summary;
            }

            ResolveIsoSilhouetteAngles(stageProfile, out float isoPitchDeg, out float isoYawDeg);
            AnalyzeTrianglesNormalsAndUv(spec, vertices, normals, uvs, triangles, ref summary);
            AnalyzeIsoSilhouette(vertices, triangles, isoPitchDeg, isoYawDeg, ref summary);
            return summary;
        }

        public static bool AnalyzeAndReport(
            CustomMesh3DSpec spec,
            Mesh mesh,
            FxAuditReport report,
            out Mesh3DSanityReport summary) {
            return AnalyzeAndReport(spec, mesh, report, out summary, budget: null);
        }

        public static bool AnalyzeAndReport(
            CustomMesh3DSpec spec,
            Mesh mesh,
            FxAuditReport report,
            out Mesh3DSanityReport summary,
            FxMetricsBudget? budget) {
            return AnalyzeAndReport(spec, mesh, report, out summary, budget, isAdvisoryBudget: false);
        }

        public static bool AnalyzeAndReport(
            CustomMesh3DSpec spec,
            Mesh mesh,
            FxAuditReport report,
            out Mesh3DSanityReport summary,
            FxMetricsBudget? budget,
            bool isAdvisoryBudget) {
            return AnalyzeAndReport(spec, mesh, report, out summary, budget, isAdvisoryBudget, stageProfile: null);
        }

        public static bool AnalyzeAndReport(
            CustomMesh3DSpec spec,
            Mesh mesh,
            FxAuditReport report,
            out Mesh3DSanityReport summary,
            FxMetricsBudget? budget,
            bool isAdvisoryBudget,
            PreviewStageProfile stageProfile) {
            summary = Analyze(spec, mesh, stageProfile);
            if (report == null) {
                return summary.HasAnyError || (!isAdvisoryBudget && ExceedsBudget(in summary, budget));
            }

            bool hasError = false;
            string meshName = spec != null ? spec.Name : (mesh != null ? mesh.name : "<unknown>");

            if (budget.HasValue) {
                FxMetricsBudget b = budget.Value;
                FxAuditSeverity budgetSev = isAdvisoryBudget ? FxAuditSeverity.Info : FxAuditSeverity.Error;
                if (b.MaxCustomMeshVertices > 0 && summary.VertexCount > b.MaxCustomMeshVertices) {
                    if (!isAdvisoryBudget) {
                        hasError = true;
                    }

                    report.AddIssue(
                        budgetSev,
                        "FX_MESH_BUDGET_EXCEEDED",
                        $"CustomMesh3D '{meshName}' vertex count ({summary.VertexCount}) exceeds FxMetricsBudget limit ({b.MaxCustomMeshVertices}).",
                        trackName: meshName,
                        fixHint: "Simplify mesh geometry, reduce RepeatRadial count, or raise Meta.BudgetTier / BudgetOverrides.MaxCustomMeshVertices.");
                }

                if (b.MaxCustomMeshTriangles > 0 && summary.TriangleCount > b.MaxCustomMeshTriangles) {
                    if (!isAdvisoryBudget) {
                        hasError = true;
                    }

                    report.AddIssue(
                        budgetSev,
                        "FX_MESH_BUDGET_EXCEEDED",
                        $"CustomMesh3D '{meshName}' triangle count ({summary.TriangleCount}) exceeds FxMetricsBudget limit ({b.MaxCustomMeshTriangles}).",
                        trackName: meshName,
                        fixHint: "Simplify mesh geometry, reduce RepeatRadial count, or raise Meta.BudgetTier / BudgetOverrides.MaxCustomMeshTriangles.");
                }
            }

            if (summary.DegenerateRatio > DegenerateWarningRatio) {
                bool isError = summary.DegenerateRatio > DegenerateErrorRatio;
                if (isError) {
                    hasError = true;
                }

                const string degenFix = "Remove duplicate/collinear contour points, keep taperTip >= 0.04, or use a safe 3D archetype.";
                report.AddIssue(
                    isError ? FxAuditSeverity.Error : FxAuditSeverity.Warning,
                    "FX_MESH_DEGENERATE_TRIS",
                    $"CustomMesh3D '{meshName}' has {summary.DegenerateTriangleCount}/{summary.TriangleCount} degenerate or needle-thin triangles ({summary.DegenerateRatio * 100f:0.0}%, threshold {DegenerateWarningRatio * 100f:0}%). Fix Hint: {degenFix}",
                    trackName: meshName,
                    fixHint: degenFix);
            }

            if (summary.HasNormalAnomaly) {
                hasError = true;
                string detail = summary.IsClosedInverted
                    ? "closed mesh has negative signed volume (inside-out winding)"
                    : (summary.NonManifoldWindingEdgeCount > 0
                        ? $"{summary.NonManifoldWindingEdgeCount} shared edges have opposite triangle winding"
                        : $"{summary.FlippedVertexNormalTriCount} triangles have vertex normals opposing their face winding");
                const string normalFix = "Ensure CCW 2D contours in Extrude2D, ascending or consistent Lathe profiles, or switch to a parametric archetype.";
                report.AddIssue(
                    FxAuditSeverity.Error,
                    "FX_MESH_NORMAL_ANOMALY",
                    $"CustomMesh3D '{meshName}' failed normal integrity check ({detail}). Fix Hint: {normalFix}",
                    trackName: meshName,
                    fixHint: normalFix);
            }

            if (summary.HasTangledSpine) {
                hasError = true;
                string cmdLabel = !string.IsNullOrEmpty(summary.TangledCommandKind)
                    ? summary.TangledCommandKind
                    : "SweepTube";
                if (summary.MaxSpineKinkAngleDeg > MaxAllowedSpineBendDeg) {
                    string kinkFix = $"Smoothly subdivide {cmdLabel} spine/ring centers so consecutive bends stay < 75 deg.";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_MESH_TANGLED_SPINE",
                        $"CustomMesh3D '{meshName}' {cmdLabel} has a sharp spine kink of {summary.MaxSpineKinkAngleDeg:0.0} deg (> {MaxAllowedSpineBendDeg:0} deg) at spine point index {summary.TangledPointIndex}. Fix Hint: {kinkFix}",
                        trackName: meshName,
                        fixHint: kinkFix);
                } else {
                    string ratioFix = $"Reduce {cmdLabel} radius/cross-section size or increase spacing between consecutive spine points/rings.";
                    report.AddIssue(
                        FxAuditSeverity.Error,
                        "FX_MESH_TANGLED_SPINE",
                        $"CustomMesh3D '{meshName}' {cmdLabel} radius/segmentLength ratio ({summary.MaxRadiusToSegmentRatio:0.00}) exceeds {MaxAllowedRadiusToSegmentRatio:0.00} near spine point index {summary.TangledPointIndex}, causing self-intersection. Fix Hint: {ratioFix}",
                        trackName: meshName,
                        fixHint: ratioFix);
                }
            }

            if (summary.HasBlobSilhouette) {
                const string blobFix = "Reduce RepeatRadial count (recommended 3..7) or increase radial offset radius to preserve negative-space silhouette readability.";
                report.AddIssue(
                    FxAuditSeverity.Warning,
                    "FX_MESH_BLOB_SILHOUETTE",
                    $"CustomMesh3D '{meshName}' projects as an overly dense overlapping blob at ISO 48 (solidity={summary.SilhouetteSolidity * 100f:0.0}%, overlap={summary.MeanSilhouetteOverlap:0.0}x, RepeatRadial={summary.MaxRadialRepeat}). Fix Hint: {blobFix}",
                    trackName: meshName,
                    fixHint: blobFix);
            }

            if (summary.HasUvStretch) {
                const string uvFix = "Avoid extreme non-uniform scale spikes or collapsed profile segments, or apply .WrapUv(UvWrapMode.TriplanarLocal, ...) on Mesh3DBuilder.";
                report.AddIssue(
                    FxAuditSeverity.Warning,
                    "FX_MESH_UV_STRETCH",
                    $"CustomMesh3D '{meshName}' exhibits excessive UV distortion (stretch={summary.UvStretchRatio:0.0}x > {MaxAllowedUvStretch:0.0}x, zeroUvTris={summary.ZeroUvTriangleRatio * 100f:0.0}%). Fix Hint: {uvFix}",
                    trackName: meshName,
                    fixHint: uvFix);
            }

            return hasError;
        }

        private static void ResolveIsoSilhouetteAngles(
            PreviewStageProfile stageProfile,
            out float pitchDeg,
            out float yawDeg) {
            PreviewStageProfile resolved = stageProfile != null
                ? stageProfile
                : AssetDatabase.LoadAssetAtPath<PreviewStageProfile>(PreviewStageProfile.DefaultAssetPath);
            if (resolved != null) {
                pitchDeg = resolved.TopDownIsoPitchDegrees;
                yawDeg = resolved.TopDownIsoYawDegrees;
                return;
            }

            pitchDeg = DefaultIsoPitchDeg;
            yawDeg = DefaultIsoYawDeg;
        }

        private static bool ExceedsBudget(in Mesh3DSanityReport summary, FxMetricsBudget? budget) {
            if (!budget.HasValue) {
                return false;
            }

            FxMetricsBudget b = budget.Value;
            return (b.MaxCustomMeshVertices > 0 && summary.VertexCount > b.MaxCustomMeshVertices) ||
                   (b.MaxCustomMeshTriangles > 0 && summary.TriangleCount > b.MaxCustomMeshTriangles);
        }

        private static void AnalyzeSpecTopology(CustomMesh3DSpec spec, ref Mesh3DSanityReport summary) {
            int maxRepeat = 1;
            for (int c = 0; c < spec.Commands.Count; c++) {
                CustomMesh3DCommand cmd = spec.Commands[c];
                if (cmd.RadialRepeatCount > maxRepeat) {
                    maxRepeat = cmd.RadialRepeatCount;
                }

                if (cmd.Kind == CustomMesh3DCommandKind.SweepTube) {
                    AnalyzeSpineTopology(spec, cmd, isLoft: false, ref summary);
                } else if (cmd.Kind == CustomMesh3DCommandKind.Loft) {
                    AnalyzeLoftTopology(spec, cmd, ref summary);
                }
            }

            summary.MaxRadialRepeat = maxRepeat;
        }

        private static void AnalyzeLoftTopology(
            CustomMesh3DSpec spec,
            CustomMesh3DCommand cmd,
            ref Mesh3DSanityReport summary) {
            bool hasRingSubpaths =
                cmd.SubpathCount >= 2 &&
                spec.SubpathPointCounts != null &&
                cmd.SubpathStartsIndex >= 0 &&
                cmd.SubpathStartsIndex + cmd.SubpathCount <= spec.SubpathPointCounts.Count &&
                spec.Points3D != null &&
                cmd.PointsStartIndex >= 0 &&
                cmd.PointsStartIndex + cmd.PointsCount <= spec.Points3D.Count;

            if (hasRingSubpaths) {
                var ringCenters = new List<Vector3>(cmd.SubpathCount);
                var ringRadii = new List<float>(cmd.SubpathCount);
                int cursor = cmd.PointsStartIndex;
                int limit = cmd.PointsStartIndex + cmd.PointsCount;

                for (int s = 0; s < cmd.SubpathCount; s++) {
                    int ringCount = spec.SubpathPointCounts[cmd.SubpathStartsIndex + s];
                    if (ringCount <= 0 || cursor + ringCount > limit) {
                        break;
                    }

                    Vector3 sum = Vector3.zero;
                    for (int p = 0; p < ringCount; p++) {
                        sum += spec.Points3D[cursor + p];
                    }

                    Vector3 centroid = sum / ringCount;
                    float maxR = 0f;
                    for (int p = 0; p < ringCount; p++) {
                        float r = Vector3.Distance(spec.Points3D[cursor + p], centroid);
                        if (r > maxR) {
                            maxR = r;
                        }
                    }

                    cursor += ringCount;
                    if (ringCenters.Count == 0 || Vector3.Distance(centroid, ringCenters[ringCenters.Count - 1]) > 1e-5f) {
                        ringCenters.Add(centroid);
                        ringRadii.Add(maxR);
                    } else if (maxR > ringRadii[ringRadii.Count - 1]) {
                        ringRadii[ringRadii.Count - 1] = maxR;
                    }
                }

                EvaluateSpinePointsAndRadii(ringCenters, ringRadii, isLoft: true, commandLabel: "Loft", ref summary);
                return;
            }

            AnalyzeSpineTopology(spec, cmd, isLoft: true, ref summary);
        }

        private static void AnalyzeSpineTopology(
            CustomMesh3DSpec spec,
            CustomMesh3DCommand cmd,
            bool isLoft,
            ref Mesh3DSanityReport summary) {
            if (spec.Points3D == null ||
                cmd.PointsCount < 2 ||
                cmd.PointsStartIndex < 0 ||
                cmd.PointsStartIndex + cmd.PointsCount > spec.Points3D.Count) {
                return;
            }

            var pts = new List<Vector3>(cmd.PointsCount);
            for (int i = 0; i < cmd.PointsCount; i++) {
                Vector3 pt = spec.Points3D[cmd.PointsStartIndex + i];
                if (pts.Count == 0 || Vector3.Distance(pt, pts[pts.Count - 1]) > 1e-5f) {
                    pts.Add(pt);
                }
            }

            if (pts.Count < 2) {
                return;
            }

            float baseCrossSectionRadius = 0f;
            if (isLoft &&
                spec.Points2D != null &&
                cmd.CrossSectionCount > 0 &&
                cmd.CrossSectionStartIndex >= 0 &&
                cmd.CrossSectionStartIndex + cmd.CrossSectionCount <= spec.Points2D.Count) {
                for (int i = 0; i < cmd.CrossSectionCount; i++) {
                    float r = spec.Points2D[cmd.CrossSectionStartIndex + i].magnitude;
                    if (r > baseCrossSectionRadius) {
                        baseCrossSectionRadius = r;
                    }
                }
            }

            var arcLen = new float[pts.Count];
            float totalLen = 0f;
            for (int i = 1; i < pts.Count; i++) {
                totalLen += Vector3.Distance(pts[i - 1], pts[i]);
                arcLen[i] = totalLen;
            }

            var radii = new List<float>(pts.Count);
            for (int i = 0; i < pts.Count; i++) {
                float t = totalLen > 1e-5f ? arcLen[i] / totalLen : 0f;
                float radMul = cmd.RadiusCurve != null ? Mathf.Max(0f, cmd.RadiusCurve.Evaluate(t)) : 1f;
                float scaleX = cmd.ScaleCurveX != null ? Mathf.Abs(cmd.ScaleCurveX.Evaluate(t)) : 1f;
                float scaleY = cmd.ScaleCurveY != null ? Mathf.Abs(cmd.ScaleCurveY.Evaluate(t)) : 1f;
                float scaleMax = Mathf.Max(scaleX, scaleY);
                float baseR = baseCrossSectionRadius > 1e-5f
                    ? baseCrossSectionRadius
                    : Mathf.Lerp(cmd.StartRadius, cmd.EndRadius, t);
                radii.Add(Mathf.Max(0f, baseR * radMul * scaleMax));
            }

            EvaluateSpinePointsAndRadii(pts, radii, isLoft, isLoft ? "Loft" : "SweepTube", ref summary);
        }

        private static void EvaluateSpinePointsAndRadii(
            List<Vector3> pts,
            List<float> radii,
            bool isLoft,
            string commandLabel,
            ref Mesh3DSanityReport summary) {
            if (pts == null || pts.Count < 2) {
                return;
            }

            var bendDegs = new float[pts.Count];
            for (int i = 1; i < pts.Count - 1; i++) {
                Vector3 dPrev = (pts[i] - pts[i - 1]).normalized;
                Vector3 dNext = (pts[i + 1] - pts[i]).normalized;
                float bendDeg = Vector3.Angle(dPrev, dNext);
                bendDegs[i] = bendDeg;
                if (bendDeg > summary.MaxSpineKinkAngleDeg) {
                    summary.MaxSpineKinkAngleDeg = bendDeg;
                    if (bendDeg > MaxAllowedSpineBendDeg) {
                        summary.HasTangledSpine = true;
                        summary.TangledPointIndex = i;
                        summary.TangledCommandKind = commandLabel;
                    }
                }
            }

            if (radii == null || radii.Count != pts.Count) {
                return;
            }

            for (int i = 0; i < pts.Count - 1; i++) {
                float segLen = Vector3.Distance(pts[i], pts[i + 1]);
                if (segLen <= 1e-5f) {
                    continue;
                }

                float localBendDeg = Mathf.Max(bendDegs[i], bendDegs[i + 1]);
                if (isLoft && localBendDeg < MinLoftBendDegForPinchCheck) {
                    continue;
                }

                float ratio = Mathf.Max(radii[i], radii[i + 1]) / segLen;
                if (ratio > summary.MaxRadiusToSegmentRatio) {
                    summary.MaxRadiusToSegmentRatio = ratio;
                    if (ratio > MaxAllowedRadiusToSegmentRatio && !summary.HasTangledSpine) {
                        summary.HasTangledSpine = true;
                        summary.TangledPointIndex = i + 1;
                        summary.TangledCommandKind = commandLabel;
                    }
                }
            }
        }

        private static void AnalyzeTrianglesNormalsAndUv(
            CustomMesh3DSpec spec,
            Vector3[] vertices,
            Vector3[] normals,
            Vector2[] uvs,
            int[] triangles,
            ref Mesh3DSanityReport summary) {
            int triCount = triangles.Length / 3;
            bool hasNormals = normals != null && normals.Length == vertices.Length;
            bool hasUvs = uvs != null && uvs.Length == vertices.Length;

            float minY = float.MaxValue;
            float maxY = float.MinValue;
            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            for (int v = 0; v < vertices.Length; v++) {
                Vector3 p = vertices[v];
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
                if (p.z < minZ) minZ = p.z;
                if (p.z > maxZ) maxZ = p.z;
            }

            float epsY = Mathf.Max(0.01f, (maxY - minY) * 0.08f);
            float epsZ = Mathf.Max(0.01f, (maxZ - minZ) * 0.08f);

            int degenCount = 0;
            int flippedNormalCount = 0;
            int invalidNormalCount = 0;
            int zeroUvCount = 0;
            double signedVolumeAccum = 0.0;

            var edgeCounts = new Dictionary<EdgeKey, int>(triCount * 2);
            var directedEdges = new HashSet<EdgeKey>(triCount * 3);
            int nonManifoldOppositeCount = 0;

            var uvScaleSamples = new List<float>(triCount);
            float totalWorldArea = 0f;
            float totalUvArea = 0f;

            for (int t = 0; t < triCount; t++) {
                int i0 = triangles[t * 3];
                int i1 = triangles[t * 3 + 1];
                int i2 = triangles[t * 3 + 2];
                if (i0 < 0 || i0 >= vertices.Length ||
                    i1 < 0 || i1 >= vertices.Length ||
                    i2 < 0 || i2 >= vertices.Length) {
                    continue;
                }

                Vector3 a = vertices[i0];
                Vector3 b = vertices[i1];
                Vector3 c = vertices[i2];

                Vector3 e01 = b - a;
                Vector3 e02 = c - a;
                Vector3 e12 = c - b;

                float len01Sq = e01.sqrMagnitude;
                float len02Sq = e02.sqrMagnitude;
                float len12Sq = e12.sqrMagnitude;
                float maxEdgeSq = Mathf.Max(len01Sq, Mathf.Max(len02Sq, len12Sq));

                Vector3 cross = Vector3.Cross(e01, e02);
                float area2 = cross.magnitude;
                float area = area2 * 0.5f;
                totalWorldArea += area;

                bool hasValidGeometry = area >= 1e-7f &&
                                        len01Sq >= 1e-10f &&
                                        len02Sq >= 1e-10f &&
                                        len12Sq >= 1e-10f;

                float uvArea = 0f;
                bool hasValidUv = false;
                if (hasUvs) {
                    Vector2 uv0 = uvs[i0];
                    Vector2 uv1 = uvs[i1];
                    Vector2 uv2 = uvs[i2];
                    Vector2 duv1 = uv1 - uv0;
                    Vector2 duv2 = uv2 - uv0;
                    uvArea = 0.5f * Mathf.Abs(duv1.x * duv2.y - duv1.y * duv2.x);
                    hasValidUv = uvArea >= 1e-7f;
                }

                bool isIntentionalApexTri = false;
                if (hasValidGeometry && hasValidUv) {
                    float minEdgeSq = len01Sq;
                    Vector3 sA = a;
                    Vector3 sB = b;
                    if (len02Sq < minEdgeSq) {
                        minEdgeSq = len02Sq;
                        sA = a;
                        sB = c;
                    }

                    if (len12Sq < minEdgeSq) {
                        minEdgeSq = len12Sq;
                        sA = b;
                        sB = c;
                    }

                    bool atTipY = (Mathf.Abs(sA.y - maxY) <= epsY && Mathf.Abs(sB.y - maxY) <= epsY) ||
                                  (Mathf.Abs(sA.y - minY) <= epsY && Mathf.Abs(sB.y - minY) <= epsY);
                    bool atTipZ = (Mathf.Abs(sA.z - maxZ) <= epsZ && Mathf.Abs(sB.z - maxZ) <= epsZ) ||
                                  (Mathf.Abs(sA.z - minZ) <= epsZ && Mathf.Abs(sB.z - minZ) <= epsZ);
                    if (minEdgeSq < maxEdgeSq * 0.16f && (atTipY || atTipZ)) {
                        isIntentionalApexTri = true;
                    }
                }

                bool isDegen = !hasValidGeometry ||
                               (!isIntentionalApexTri && area2 > 1e-9f && (maxEdgeSq / area2) > 35.0f);
                if (isDegen) {
                    degenCount++;
                }

                signedVolumeAccum += Vector3.Dot(a, Vector3.Cross(b, c));

                if (!hasNormals) {
                    invalidNormalCount++;
                } else {
                    Vector3 n0 = normals[i0];
                    Vector3 n1 = normals[i1];
                    Vector3 n2 = normals[i2];
                    if (n0.sqrMagnitude < 1e-6f || n1.sqrMagnitude < 1e-6f || n2.sqrMagnitude < 1e-6f) {
                        invalidNormalCount++;
                    } else if (area2 > 1e-7f) {
                        Vector3 faceN = cross / area2;
                        Vector3 avgN = (n0 + n1 + n2).normalized;
                        if (Vector3.Dot(faceN, avgN) < -0.15f) {
                            flippedNormalCount++;
                        }
                    }
                }

                TrackEdge(a, b, edgeCounts, directedEdges, ref nonManifoldOppositeCount);
                TrackEdge(b, c, edgeCounts, directedEdges, ref nonManifoldOppositeCount);
                TrackEdge(c, a, edgeCounts, directedEdges, ref nonManifoldOppositeCount);

                if (hasUvs) {
                    totalUvArea += uvArea;

                    if (area > 1e-6f) {
                        if (uvArea < 1e-7f) {
                            zeroUvCount++;
                        } else if (!isIntentionalApexTri) {
                            float ratio = Mathf.Sqrt(area / uvArea);
                            uvScaleSamples.Add(ratio);
                        }
                    }
                }
            }

            int boundaryEdgeCount = 0;
            foreach (KeyValuePair<EdgeKey, int> kv in edgeCounts) {
                if (kv.Value == 1) {
                    boundaryEdgeCount++;
                }
            }

            float boundaryRatio = edgeCounts.Count > 0 ? boundaryEdgeCount / (float)edgeCounts.Count : 1f;
            bool mostlyClosed = boundaryRatio < 0.05f && totalWorldArea > 1e-4f;
            bool closedInverted = mostlyClosed && signedVolumeAccum < -1e-4;

            summary.DegenerateTriangleCount = degenCount;
            summary.DegenerateRatio = triCount > 0 ? degenCount / (float)triCount : 0f;
            summary.IsClosedInverted = closedInverted;
            summary.FlippedVertexNormalTriCount = flippedNormalCount;
            summary.NonManifoldWindingEdgeCount = nonManifoldOppositeCount;

            bool highFlippedRatio = triCount > 0 && (flippedNormalCount / (float)triCount) > 0.05f;
            summary.HasNormalAnomaly =
                closedInverted ||
                invalidNormalCount > 0 ||
                highFlippedRatio ||
                nonManifoldOppositeCount > Mathf.Max(2, triCount / 20);

            summary.ZeroUvTriangleRatio = triCount > 0 ? zeroUvCount / (float)triCount : 0f;
            if (!hasUvs || (totalWorldArea > 1e-4f && totalUvArea < 1e-6f)) {
                summary.UvStretchRatio = 99.9f;
                summary.HasUvStretch = true;
            } else if (uvScaleSamples.Count >= 3) {
                uvScaleSamples.Sort();
                float median = Mathf.Max(1e-5f, uvScaleSamples[uvScaleSamples.Count / 2]);
                int p95Idx = Mathf.Clamp(Mathf.FloorToInt(uvScaleSamples.Count * 0.95f), 0, uvScaleSamples.Count - 1);
                int p05Idx = Mathf.Clamp(Mathf.FloorToInt(uvScaleSamples.Count * 0.05f), 0, uvScaleSamples.Count - 1);
                float maxRatio = Mathf.Max(uvScaleSamples[p95Idx] / median, median / Mathf.Max(1e-5f, uvScaleSamples[p05Idx]));
                summary.UvStretchRatio = maxRatio;
                summary.HasUvStretch = maxRatio > MaxAllowedUvStretch || summary.ZeroUvTriangleRatio > 0.15f;
            } else {
                summary.UvStretchRatio = 1.0f;
                summary.HasUvStretch = summary.ZeroUvTriangleRatio > 0.25f;
            }
        }

        private readonly struct QuantizedPos : IEquatable<QuantizedPos> {
            public readonly int X;
            public readonly int Y;
            public readonly int Z;

            public QuantizedPos(Vector3 p) {
                X = Mathf.RoundToInt(p.x * 10000f);
                Y = Mathf.RoundToInt(p.y * 10000f);
                Z = Mathf.RoundToInt(p.z * 10000f);
            }

            public bool Equals(QuantizedPos other) => X == other.X && Y == other.Y && Z == other.Z;

            public override bool Equals(object obj) => obj is QuantizedPos other && Equals(other);

            public override int GetHashCode() {
                unchecked {
                    int h = X;
                    h = (h * 397) ^ Y;
                    return (h * 397) ^ Z;
                }
            }

            public int CompareTo(QuantizedPos other) {
                if (X != other.X) return X.CompareTo(other.X);
                if (Y != other.Y) return Y.CompareTo(other.Y);
                return Z.CompareTo(other.Z);
            }
        }

        private readonly struct EdgeKey : IEquatable<EdgeKey> {
            public readonly QuantizedPos A;
            public readonly QuantizedPos B;

            public EdgeKey(QuantizedPos a, QuantizedPos b) {
                A = a;
                B = b;
            }

            public bool Equals(EdgeKey other) => A.Equals(other.A) && B.Equals(other.B);

            public override bool Equals(object obj) => obj is EdgeKey other && Equals(other);

            public override int GetHashCode() {
                unchecked {
                    return (A.GetHashCode() * 397) ^ B.GetHashCode();
                }
            }
        }

        private static void TrackEdge(
            Vector3 a,
            Vector3 b,
            Dictionary<EdgeKey, int> edgeCounts,
            HashSet<EdgeKey> directedEdges,
            ref int nonManifoldOppositeCount) {
            var qa = new QuantizedPos(a);
            var qb = new QuantizedPos(b);
            if (qa.Equals(qb)) {
                return;
            }

            EdgeKey undirected = qa.CompareTo(qb) <= 0 ? new EdgeKey(qa, qb) : new EdgeKey(qb, qa);
            edgeCounts[undirected] = edgeCounts.TryGetValue(undirected, out int c) ? c + 1 : 1;

            var directed = new EdgeKey(qa, qb);
            if (!directedEdges.Add(directed)) {
                nonManifoldOppositeCount++;
            }
        }

        private static void AnalyzeIsoSilhouette(
            Vector3[] vertices,
            int[] triangles,
            float isoPitchDeg,
            float isoYawDeg,
            ref Mesh3DSanityReport summary) {
            Quaternion invIsoRot = Quaternion.Inverse(Quaternion.Euler(isoPitchDeg, isoYawDeg, 0f));
            var projVerts = new Vector2[vertices.Length];

            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minY = float.MaxValue;
            float maxY = float.MinValue;

            for (int i = 0; i < vertices.Length; i++) {
                Vector3 v = invIsoRot * vertices[i];
                projVerts[i] = new Vector2(v.x, v.y);
                if (v.x < minX) {
                    minX = v.x;
                }

                if (v.x > maxX) {
                    maxX = v.x;
                }

                if (v.y < minY) {
                    minY = v.y;
                }

                if (v.y > maxY) {
                    maxY = v.y;
                }
            }

            float span = Mathf.Max(maxX - minX, maxY - minY);
            if (span < 1e-4f) {
                return;
            }

            float cx = (minX + maxX) * 0.5f;
            float cy = (minY + maxY) * 0.5f;
            float paddedHalf = span * 0.52f;
            float invGridSpan = (SilhouetteGridSize - 1) / (paddedHalf * 2f);
            float originX = cx - paddedHalf;
            float originY = cy - paddedHalf;

            var gridCounts = new ushort[SilhouetteGridSize * SilhouetteGridSize];
            var backGridCounts = new ushort[SilhouetteGridSize * SilhouetteGridSize];
            int triCount = triangles.Length / 3;
            int frontRasterized = 0;

            for (int t = 0; t < triCount; t++) {
                int i0 = triangles[t * 3];
                int i1 = triangles[t * 3 + 1];
                int i2 = triangles[t * 3 + 2];
                if (i0 < 0 || i0 >= projVerts.Length ||
                    i1 < 0 || i1 >= projVerts.Length ||
                    i2 < 0 || i2 >= projVerts.Length) {
                    continue;
                }

                Vector2 p0 = projVerts[i0];
                Vector2 p1 = projVerts[i1];
                Vector2 p2 = projVerts[i2];

                float gx0 = (p0.x - originX) * invGridSpan;
                float gy0 = (p0.y - originY) * invGridSpan;
                float gx1 = (p1.x - originX) * invGridSpan;
                float gy1 = (p1.y - originY) * invGridSpan;
                float gx2 = (p2.x - originX) * invGridSpan;
                float gy2 = (p2.y - originY) * invGridSpan;

                float triArea2 = (gx1 - gx0) * (gy2 - gy0) - (gy1 - gy0) * (gx2 - gx0);
                if (Mathf.Abs(triArea2) < 1e-4f) {
                    continue;
                }

                ushort[] targetGrid = triArea2 > 0f ? gridCounts : backGridCounts;
                if (triArea2 > 0f) {
                    frontRasterized++;
                }

                int bxMin = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(gx0, Mathf.Min(gx1, gx2))), 0, SilhouetteGridSize - 1);
                int bxMax = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(gx0, Mathf.Max(gx1, gx2))), 0, SilhouetteGridSize - 1);
                int byMin = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(gy0, Mathf.Min(gy1, gy2))), 0, SilhouetteGridSize - 1);
                int byMax = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(gy0, Mathf.Max(gy1, gy2))), 0, SilhouetteGridSize - 1);

                float invArea2 = 1f / triArea2;
                for (int py = byMin; py <= byMax; py++) {
                    float sy = py + 0.5f;
                    int rowBase = py * SilhouetteGridSize;
                    for (int px = bxMin; px <= bxMax; px++) {
                        float sx = px + 0.5f;
                        float w0 = ((gx1 - sx) * (gy2 - sy) - (gy1 - sy) * (gx2 - sx)) * invArea2;
                        float w1 = ((gx2 - sx) * (gy0 - sy) - (gy2 - sy) * (gx0 - sx)) * invArea2;
                        float w2 = 1f - w0 - w1;
                        if (w0 >= -1e-4f && w1 >= -1e-4f && w2 >= -1e-4f) {
                            targetGrid[rowBase + px]++;
                        }
                    }
                }
            }

            if (frontRasterized == 0) {
                gridCounts = backGridCounts;
            }

            int filled = 0;
            int totalHits = 0;
            int activeXMin = SilhouetteGridSize;
            int activeXMax = -1;
            int activeYMin = SilhouetteGridSize;
            int activeYMax = -1;

            for (int py = 0; py < SilhouetteGridSize; py++) {
                int rowBase = py * SilhouetteGridSize;
                for (int px = 0; px < SilhouetteGridSize; px++) {
                    int c = gridCounts[rowBase + px];
                    if (c > 0) {
                        filled++;
                        totalHits += c;
                        if (px < activeXMin) {
                            activeXMin = px;
                        }

                        if (px > activeXMax) {
                            activeXMax = px;
                        }

                        if (py < activeYMin) {
                            activeYMin = py;
                        }

                        if (py > activeYMax) {
                            activeYMax = py;
                        }
                    }
                }
            }

            if (filled == 0 || activeXMax < activeXMin || activeYMax < activeYMin) {
                return;
            }

            int bboxPixels = Mathf.Max(1, (activeXMax - activeXMin + 1) * (activeYMax - activeYMin + 1));
            float solidity = filled / (float)bboxPixels;
            float meanOverlap = totalHits / (float)filled;

            summary.SilhouetteSolidity = solidity;
            summary.MeanSilhouetteOverlap = meanOverlap;

            bool denseRadialBlob = summary.MaxRadialRepeat >= 10 && solidity > 0.72f;
            bool moderateRadialBlob = summary.MaxRadialRepeat >= 8 && solidity > 0.68f && meanOverlap > 3.2f;
            bool extremeOverlapBlob = solidity > 0.88f && meanOverlap > 4.2f && summary.MaxRadialRepeat >= 4;

            summary.HasBlobSilhouette = denseRadialBlob || moderateRadialBlob || extremeOverlapBlob;
        }
    }
}
