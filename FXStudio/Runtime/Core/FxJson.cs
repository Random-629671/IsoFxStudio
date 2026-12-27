using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FxStudio.Core {
    public static partial class FxJson {
        public static object Parse(string json) {
            if (string.IsNullOrWhiteSpace(json)) {
                return null;
            }

            var parser = new Parser(json);
            object value = parser.ParseValue();
            parser.EnsureEndOfInput();
            return value;
        }

        public static Dictionary<string, object> ParseObject(string json) {
            if (string.IsNullOrWhiteSpace(json)) {
                return null;
            }

            object parsed = Parse(json);
            if (parsed is Dictionary<string, object> dict) {
                return dict;
            }

            throw new FormatException("Expected JSON root object ('{...}').");
        }

        public static string Stringify(object value, bool pretty = false) {
            var sb = new StringBuilder(256);
            WriteValue(sb, value, pretty, 0);
            return sb.ToString();
        }

        public static Dictionary<string, object> ToAuditReportDictionary(FxAuditReport report) {
            if (report == null) {
                return new Dictionary<string, object>(StringComparer.Ordinal);
            }

            var issues = new List<object>(report.Issues.Count);
            var errorIssues = new List<object>(report.Errors != null ? report.Errors.Count : 4);
            var advisoryIssues = new List<object>(report.Advisories != null ? report.Advisories.Count : 8);

            for (int i = 0; i < report.Issues.Count; i++) {
                FxAuditIssue issue = report.Issues[i];
                if (issue == null) {
                    continue;
                }

                issues.Add(SerializeAuditIssueMap(issue, includeCategory: false));
                if (issue.Severity == FxAuditSeverity.Error) {
                    errorIssues.Add(SerializeAuditIssueMap(issue, includeCategory: true));
                } else {
                    advisoryIssues.Add(SerializeAuditIssueMap(issue, includeCategory: true));
                }
            }

            var lifecycles = new List<object>(report.TrackLifecycles.Count);
            for (int i = 0; i < report.TrackLifecycles.Count; i++) {
                FxTrackLifecycleSummary lc = report.TrackLifecycles[i];
                lifecycles.Add(SerializeLifecycleSummary(lc));
            }

            var errors = new List<object>(report.CompilerErrors.Count);
            for (int i = 0; i < report.CompilerErrors.Count; i++) {
                errors.Add(report.CompilerErrors[i] ?? string.Empty);
            }

            FxAuditMetrics m = report.Metrics ?? new FxAuditMetrics();
            var metricsMap = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "duration", m.Duration },
                { "effectiveTotalDuration", m.EffectiveTotalDuration },
                { "isLooping", m.IsLooping },
                { "emitterCount", m.EmitterCount },
                { "peakAliveParticles", m.PeakAliveParticles },
                { "estimatedDrawCalls", m.EstimatedDrawCalls },
                { "minY", m.MinY },
                { "maxY", m.MaxY },
                { "boundsRadius", m.BoundsRadius },
                { "loopSeamPositionDelta", m.LoopSeamPositionDelta },
                { "loopSeamParticleDelta", m.LoopSeamParticleDelta },
                { "peakOverdrawLayers", m.PeakOverdrawLayers },
                { "peakHardOverdrawLayers", m.PeakHardOverdrawLayers },
                { "p95HardOverdrawLayers", m.P95HardOverdrawLayers },
                { "meanHardOverdrawLayers", m.MeanHardOverdrawLayers },
                { "peakSoftHaloLayers", m.PeakSoftHaloLayers },
                { "meanSoftHaloLayers", m.MeanSoftHaloLayers },
                { "peakRawGeometryOverdrawLayers", m.PeakRawGeometryOverdrawLayers },
                { "overdrawCoverageRatio", m.OverdrawCoverageRatio },
                { "peakCoverageRatio", m.PeakCoverageRatio },
                { "sustainedCameraOcclusionSeconds", m.SustainedCameraOcclusionSeconds },
                { "customShape2DCount", m.CustomShape2DCount },
                { "maxCustomShapeResolution", m.MaxCustomShapeResolution },
                { "minCustomShapeOccupancy", m.MinCustomShapeOccupancy },
                { "customMesh3DCount", m.CustomMesh3DCount },
                { "totalCustomMeshVertices", m.TotalCustomMeshVertices },
                { "totalCustomMeshTriangles", m.TotalCustomMeshTriangles },
                { "peakDistortionTracks", m.PeakDistortionTracks },
                { "meanLuminance", m.MeanLuminance },
                { "peakLuminance", m.PeakLuminance },
                { "neutralMeanSaturation", m.NeutralMeanSaturation },
                { "neutralBlowoutWhiteRatio", m.NeutralBlowoutWhiteRatio },
                { "daylightMeanSaturation", m.DaylightMeanSaturation },
                { "daylightContrastDelta", m.DaylightContrastDelta },
                { "darkMeanSaturation", m.DarkMeanSaturation },
                { "aoeFootprintCentroidOffset", m.AoeFootprintCentroidOffset },
                { "aoeFootprintMaxRadius", m.AoeFootprintMaxRadius },
                { "aoeFootprintSymmetryRatio", m.AoeFootprintSymmetryRatio },
                { "runtimeBranchCompiledOk", m.RuntimeBranchCompiledOk },
                { "abruptPopCount", m.AbruptPopCount },
                { "zFightPairCount", m.ZFightPairCount },
                { "flickerCount", m.FlickerCount },
                { "teleportDiscontinuityCount", m.TeleportDiscontinuityCount },
                { "deadFrameCount", m.DeadFrameCount }
            };

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "fxId", report.FxId ?? string.Empty },
                { "passed", report.Passed },
                { "errorCount", errorIssues.Count },
                { "advisoryCount", advisoryIssues.Count },
                { "metrics", metricsMap },
                { "errors", errorIssues },
                { "advisories", advisoryIssues },
                { "issues", issues },
                { "trackLifecycles", lifecycles },
                { "compilerErrors", errors },
                { "fxStatus", SerializeStatusSnapshot(report.FxStatus ?? new FxStatusSnapshot()) }
            };
        }

        private static Dictionary<string, object> SerializeAuditIssueMap(FxAuditIssue issue, bool includeCategory) {
            var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "severity", issue.Severity.ToString() },
                { "code", issue.Code ?? string.Empty }
            };

            if (includeCategory) {
                map["category"] = FxAuditReport.ResolveIssueCategory(issue);
            }

            map["filePath"] = issue.FilePath ?? string.Empty;
            map["line"] = issue.Line;
            map["trackName"] = issue.TrackName ?? string.Empty;
            map["trackTag"] = issue.TrackTag ?? string.Empty;
            map["timestamp"] = issue.Timestamp;
            map["message"] = issue.Message ?? string.Empty;
            map["fixHint"] = issue.FixHint ?? string.Empty;
            return map;
        }

        public static string SerializeAuditReport(FxAuditReport report, bool pretty = true) {
            if (report == null) {
                return "{}";
            }

            return Stringify(ToAuditReportDictionary(report), pretty);
        }

        public static Dictionary<string, object> SerializeLifecycleSummary(FxTrackLifecycleSummary lc) {
            if (lc == null) {
                return new Dictionary<string, object>();
            }

            var map = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "tag", lc.Tag ?? string.Empty },
                { "name", lc.Name ?? string.Empty },
                { "kind", lc.Kind ?? string.Empty },
                { "dslMethod", lc.DslMethod ?? string.Empty },
                { "sourceLocation", lc.SourceLocation ?? string.Empty },
                { "sourceFile", lc.SourceFile ?? string.Empty },
                { "sourceLine", lc.SourceLine },
                { "sourceEndLine", lc.SourceEndLine },
                { "startTime", lc.StartTime },
                { "endTime", lc.EndTime },
                { "activeDuration", lc.ActiveDuration },
                { "alphaStart", lc.AlphaStart },
                { "alphaPeak", lc.AlphaPeak },
                { "alphaPreEnd", lc.AlphaPreEnd },
                { "alphaEnd", lc.AlphaEnd },
                { "lastVisibleAlpha", lc.LastVisibleAlpha },
                { "fadeOutDurationMs", lc.FadeOutDurationMs },
                { "minY", lc.MinY },
                { "maxY", lc.MaxY },
                { "meanSaturation", lc.MeanSaturation },
                { "peakRadialSpeedMps", lc.PeakRadialSpeedMps },
                { "initialAccelRatio", lc.InitialAccelRatio },
                { "hasAbruptPop", lc.HasAbruptPop },
                { "fixHint", lc.FixHint ?? string.Empty }
            };
            if (!string.IsNullOrEmpty(lc.DecalSilhouetteKind)) {
                map["decalSilhouetteKind"] = lc.DecalSilhouetteKind;
                map["decalRadialPeakCount"] = lc.DecalRadialPeakCount;
                map["decalOuterRingRatio"] = lc.DecalOuterRingRatio;
                map["decalAngularFillRatio"] = lc.DecalAngularFillRatio;
                map["decalAngularUniformity"] = lc.DecalAngularUniformity;
                map["decalFloorLumaLift"] = lc.DecalFloorLumaLift;
                map["decalOrphanAftermathSeconds"] = lc.DecalOrphanAftermathSeconds;
            }

            return map;
        }

        private static void WriteValue(StringBuilder sb, object value, bool pretty, int indent) {
            if (value == null) {
                sb.Append("null");
                return;
            }

            switch (value) {
                case string s:
                    WriteEscapedString(sb, s);
                    return;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    return;
                case int i:
                    sb.Append(i.ToString(CultureInfo.InvariantCulture));
                    return;
                case long l:
                    sb.Append(l.ToString(CultureInfo.InvariantCulture));
                    return;
                case uint u:
                    sb.Append(u.ToString(CultureInfo.InvariantCulture));
                    return;
                case float f:
                    if (float.IsNaN(f) || float.IsInfinity(f)) {
                        sb.Append("0");
                    } else {
                        sb.Append(f.ToString("0.####", CultureInfo.InvariantCulture));
                    }

                    return;
                case double d:
                    if (double.IsNaN(d) || double.IsInfinity(d)) {
                        sb.Append("0");
                    } else {
                        sb.Append(d.ToString("0.######", CultureInfo.InvariantCulture));
                    }

                    return;
                case IDictionary dict:
                    WriteObject(sb, dict, pretty, indent);
                    return;
                case IEnumerable list:
                    WriteArray(sb, list, pretty, indent);
                    return;
                default:
                    WriteEscapedString(sb, value.ToString());
                    return;
            }
        }

        private static void WriteObject(StringBuilder sb, IDictionary dict, bool pretty, int indent) {
            sb.Append('{');
            bool first = true;
            foreach (DictionaryEntry entry in dict) {
                if (!first) {
                    sb.Append(',');
                }

                if (pretty) {
                    sb.Append('\n');
                    AppendIndent(sb, indent + 1);
                }

                WriteEscapedString(sb, Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty);
                sb.Append(pretty ? ": " : ":");
                WriteValue(sb, entry.Value, pretty, indent + 1);
                first = false;
            }

            if (pretty && !first) {
                sb.Append('\n');
                AppendIndent(sb, indent);
            }

            sb.Append('}');
        }

        private static void WriteArray(StringBuilder sb, IEnumerable list, bool pretty, int indent) {
            sb.Append('[');
            bool first = true;
            foreach (object item in list) {
                if (!first) {
                    sb.Append(',');
                }

                if (pretty) {
                    sb.Append('\n');
                    AppendIndent(sb, indent + 1);
                }

                WriteValue(sb, item, pretty, indent + 1);
                first = false;
            }

            if (pretty && !first) {
                sb.Append('\n');
                AppendIndent(sb, indent);
            }

            sb.Append(']');
        }

        private static void AppendIndent(StringBuilder sb, int indent) {
            for (int i = 0; i < indent; i++) {
                sb.Append("  ");
            }
        }

        private static void WriteEscapedString(StringBuilder sb, string text) {
            sb.Append('"');
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                switch (c) {
                    case '"':
                        sb.Append("\\\"");
                        break;
                    case '\\':
                        sb.Append("\\\\");
                        break;
                    case '\b':
                        sb.Append("\\b");
                        break;
                    case '\f':
                        sb.Append("\\f");
                        break;
                    case '\n':
                        sb.Append("\\n");
                        break;
                    case '\r':
                        sb.Append("\\r");
                        break;
                    case '\t':
                        sb.Append("\\t");
                        break;
                    default:
                        if (c < ' ') {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        } else {
                            sb.Append(c);
                        }

                        break;
                }
            }

            sb.Append('"');
        }
    }
}
