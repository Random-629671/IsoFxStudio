using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Runtime;

namespace FxStudio.Editor.Mcp {
    public static partial class IsoFxOffscreenRenderer {
        private static readonly HashSet<string> ExcludedUtilityMethods = new HashSet<string>(StringComparer.Ordinal) {
            "ToString",
            "Equals",
            "GetHashCode",
            "GetType"
        };

        private static List<object> BuildDslBuildersCatalog(string filter) {
            var groups = new List<object>(24);

            const string defContract =
                "public sealed class MyFx : FxDefinitionBase, ISimulatedFx | " +
                "DefaultPalette => null (explicit colors via // @Uniform color, SetSharedColors/SetUniformColor, or .Color(...)) | " +
                "public override FxMeta Meta => new FxMeta(...); | " +
                "public override void Build(FxBlueprint bp, FxContext ctx)";
            if (MatchesFilter("FxDefinitionBase", filter) || MatchesFilter(defContract, filter)) {
                groups.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "builder", "FxDefinitionBase" },
                    { "namespace", typeof(FxDefinitionBase).Namespace ?? string.Empty },
                    { "contract", defContract }
                });
            }

            AddConstructorGroup(groups, "FxMeta", "new FxMeta", typeof(FxMeta), filter);
            AddMemberGroup(groups, "FxContext", "ctx.", typeof(FxContext), filter, includeStatic: false, includeInstance: true);
            AddMethodGroup(groups, "FxBlueprint", "bp.", typeof(FxBlueprint), filter);
            AddMethodGroup(
                groups,
                "FxBlueprintArchetypes (static extensions on FxBlueprint)",
                "bp.",
                typeof(FxBlueprintArchetypes),
                filter,
                includeStatic: true,
                includeInstance: false,
                stripExtensionThisParameter: true);
            AddMethodGroup(groups, "MotionRigBuilder (bp.AddMotionRig)", ".", typeof(MotionRigBuilder), filter);
            AddMethodGroup(groups, "EmitterBuilder (bp.AddEmitter / bp.AddEmitterBurst)", ".", typeof(EmitterBuilder), filter);
            AddMethodGroup(groups, "GpuFieldBuilder (bp.AddGpuField)", ".", typeof(GpuFieldBuilder), filter);
            AddMethodGroup(groups, "GroundDecalBuilder (bp.AddGroundDecal/AddGroundRing/AddShaderRingDecal)", ".", typeof(GroundDecalBuilder), filter);
            AddMethodGroup(groups, "SlashMeshBuilder (bp.AddSlashArc/AddRingArc)", ".", typeof(SlashMeshBuilder), filter);
            AddMethodGroup(groups, "TrailBuilder (bp.AddTrail)", ".", typeof(TrailBuilder), filter);
            AddMethodGroup(groups, "RibbonTrailBuilder (bp.AddRibbonTrail)", ".", typeof(RibbonTrailBuilder), filter);
            AddMethodGroup(groups, "LightBuilder (bp.AddPulseLight)", ".", typeof(LightBuilder), filter);
            AddMethodGroup(groups, "ShieldBuilder (bp.AddShieldSphere)", ".", typeof(ShieldBuilder), filter);
            AddMethodGroup(groups, "BeamBuilder (bp.AddBeam)", ".", typeof(BeamBuilder), filter);
            AddMethodGroup(groups, "Mesh3DBuilder (bp.AddMesh3D / bp.AddCustomMesh3D)", ".", typeof(Mesh3DBuilder), filter);
            AddMethodGroup(groups, "MeshArrayBuilder (bp.AddMeshArray / bp.AddCustomMeshArray / bp.AddCraterRockRing)", ".", typeof(MeshArrayBuilder), filter);
            AddMethodGroup(groups, "ArrayItemImpactBuilder (MeshArray.OnItemImpact)", ".", typeof(ArrayItemImpactBuilder), filter);
            AddMethodGroup(groups, "BoundMeshShellBuilder (bp.AddBoundMeshShell)", ".", typeof(BoundMeshShellBuilder), filter);
            AddMethodGroup(groups, "ActCueBuilder (bp.AddActCue)", ".", typeof(ActCueBuilder), filter);
            AddMethodGroup(groups, "FxCurves (static)", "FxCurves.", typeof(FxCurves), filter, includeStatic: true, includeInstance: false);
            AddMethodGroup(groups, "IsoFx (runtime facade)", "IsoFx.", typeof(IsoFx), filter, includeStatic: true, includeInstance: false);
            AddMethodGroup(groups, "IsoFxInstance (runtime handle)", "instance.", typeof(IsoFxInstance), filter);

            return groups;
        }

        private static Dictionary<string, object> BuildArchetypeHelpersCatalog(string filter) {
            var archetypes = new[] {
                "bp.AddShaderRingDecal(name, radius, startTime, duration, color, hdrMultiplier=1.25f, customShaderName=null, blendMode=Additive, elevationBias=0.025f, alpha=1.0f) -> GroundDecalBuilder (FilledDisc, scale=1, snapToFloor=true)",
                "bp.AddBuoyantDustEmitter(name, burstCount, burstTime, color, emissionRadius=1.4f, liftGravity=-0.35f, drag=1.8f, ..., blendMode=AlphaBlend, maxParticles=0) -> EmitterBuilder (requires negative liftGravity; pair with @RequireDepth On + FxSoftDepthFade)",
                "bp.AddBallisticDebrisEmitter(name, burstCount, burstTime, color, customMesh3DName=null, fallbackShape=GeodesicSphere, gravity=1.8f, drag=0.45f, bounce=0.35f, dampen=0.25f, ..., blendMode=Opaque, maxParticles=0) -> EmitterBuilder (floor bounce, Mesh3D, shadows when Opaque)",
                "bp.AddVelocitySparkEmitter(name, burstCount, burstTime, color, gravity=1.4f, drag=1.6f, bounce=0.45f, dampen=0.25f, stretchVelocityScale=0.14f, stretchLengthScale=2.6f, ..., blendMode=Additive, maxParticles=0) -> EmitterBuilder (velocity-stretched + floor bounce)",
                "bp.AddCraterRockRing(name, count, customMeshVariants, ringRadius, startTime, activeDuration, aftermathTailSeconds, color, customShaderName=null, blendMode=Opaque, rumbleLeadInSeconds=0.25f, rumbleAmplitudeXZ=0.04f, rumbleFrequencyHz=48f, ...) -> MeshArrayBuilder (Opaque/Multiply/Premultiplied required when aftermathTailSeconds > 0)",
                "bp.DefineCraterCrackMap(name, resolution=256, crackCount=12, seed=1337u, crackWidth=0.018f, radialReach=0.92f) | (name, resolution, Action<FxShape2DBuilder>) -> FxBlueprint (RGBA: R=radial cracks, G=concentric cracks, B=bowl, A=+V streak)"
            };

            var newBuilderApis = new[] {
                "FxBlueprint factories: AddCustomMesh3D(name, customMeshName), AddCustomMeshArray(name, customMeshName, count), AddGpuField(name, count, sampler), AddEmitterBurst(name, count, time = 0f)",
                "MotionRigBuilder: OrbitDegPerSec, AngularSpeedDegCurve",
                "Mesh3DBuilder: SpinCurve, AngularSpeedCurve, AngularSpeedDegCurve",
                "GroundDecalBuilder & SlashMeshBuilder: ArcSweep(startDeg, sweepDeg, segments); GroundDecalBuilder.Softness(softness), GroundDecalBuilder.NoiseScale(noiseScale)",
                "BeamBuilder: ScrollAndErosion",
                "ActCueBuilder: OpticalPunch(Action<OpticalPunchBuilder>)",
                "EmitterBuilder: Burst(count, time) replaces bursts vs AddBurst(count, time) appends burst",
                "MeshArrayBuilder & ArrayItemImpactBuilder: explicit Color overloads for AttachItemRibbonTrail, SpawnShockwaveRing, SpawnImpactSparks, PulseLocalLight; ItemRibbonShaderTuning(scrollSpeed, noiseScale, erosion)",
                "RibbonTrailBuilder: ShaderTuning(scrollSpeed, noiseScale, erosionAmount)",
                "FxShape2DBuilder: Rect(...) alias for Box(...)"
            };

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "policy", "Obsolete overloads and legacy unused* parameter overloads are omitted; prefer the concise factories, explicit Color overloads, and archetypes below." },
                { "archetypes", FilterStringList(archetypes, filter) },
                { "ergonomicApis", FilterStringList(newBuilderApis, filter) }
            };
        }

        private static Dictionary<string, object> BuildScriptingCatalog(string filter) {
            var types = new List<object>(10);
            AddMemberGroup(types, "IFxScriptedFx", "this.", typeof(IFxScriptedFx), filter, includeStatic: false, includeInstance: true);
            AddMemberGroup(types, "FxScriptContext", "ctx.", typeof(FxScriptContext), filter, includeStatic: true, includeInstance: true);
            AddMemberGroup(types, "FxUniform", "FxUniform.", typeof(FxUniform), filter, includeStatic: true, includeInstance: true);
            AddMemberGroup(types, "FxEase", "FxEase.", typeof(FxEase), filter, includeStatic: true, includeInstance: false);
            AddMemberGroup(types, "FxPhaseClock", "clock.", typeof(FxPhaseClock), filter, includeStatic: true, includeInstance: true);
            AddMemberGroup(types, "IPureFx", "this.", typeof(IPureFx), filter, includeStatic: false, includeInstance: true);
            AddMemberGroup(types, "FxPureEvalState", "state.", typeof(FxPureEvalState), filter, includeStatic: false, includeInstance: true);
            AddMemberGroup(types, "FxRng", "rng.", typeof(FxRng), filter, includeStatic: true, includeInstance: true);
            AddMemberGroup(types, "FxBudgetOverrides", "overrides.", typeof(FxBudgetOverrides), filter, includeStatic: false, includeInstance: true);

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "maxUniformWritesPerFrame", FxScriptContext.MaxUniformWrites },
                { "uniformNamePattern", "^[A-Za-z][A-Za-z0-9_]{0,31}$" },
                { "types", types }
            };
        }

        private static Dictionary<string, object> BuildToolGroupsCatalog(string filter) {
            var coreAuthoring = new[] {
                "scaffold_fx { name, category?, templateType?, overwrite?, refreshAssets? }",
                "write_fx_assets_batch { fxClassName, files:[{ fileName, content }], overwrite?, refreshAssets? } (atomic)",
                "apply_and_verify { fxId | fxClassName, seed?, refreshAssets?, auditProfile?: 'Strict' }",
                "live_update_uniforms { fxId?, uniforms: [{ name, type, value, trackName? }] }"
            };
            var visualCritic = new[] {
                "inspect_api_and_catalog { query?, section?: 'builders|shaders|meshes|shapes|scripting|budgets|stage|recipes|all' }",
                "render { fxId, mode: 'frame|strip|window|anomalies|isolated|all|contact_sheet|video|debug|reel', autoFrameBounds?: true, fps?, perspective?, lighting?, seed?, tileSize? }",
                "get_fx_status { fxId?, auditProfile?: 'Strict', includeSimMetrics?, seed? }"
            };
            var bakeAndExport = new[] {
                "bake_prefab { fxId, outputFolder?, scale?, requireAuditPass? }",
                "export_media { fxId, mode: 'video|debug|reel', ... } (also available via render mode 'video|debug|reel')"
            };

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "coreAuthoring", FilterStringList(coreAuthoring, filter) },
                { "visualCritic", FilterStringList(visualCritic, filter) },
                { "bakeAndExport", FilterStringList(bakeAndExport, filter) }
            };
        }

        private static Dictionary<string, object> BuildCustomDirectoryInfoCatalog(string filter) {
            var allEndpoints = new[] {
                "GET /health",
                "POST /rpc/scaffold_fx { name, category?, templateType?, overwrite?, refreshAssets? }",
                "POST /rpc/write_fx_assets_batch { fxClassName, files:[{ fileName, content }], overwrite?, refreshAssets? }",
                "POST /rpc/apply_and_verify { fxId | fxClassName, seed?, refreshAssets?, auditProfile?: 'Strict' }",
                "POST /rpc/live_update_uniforms { fxId?, uniforms: [{ name, type, value, trackName? }] }",
                "POST /rpc/inspect_api_and_catalog { query?, section? }",
                "POST /rpc/render { fxId, mode: 'frame|strip|window|anomalies|isolated|all|contact_sheet|video|debug|reel', autoFrameBounds?: true, fps?, perspective?, lighting?, seed?, tileSize? }",
                "POST /rpc/get_fx_status { fxId?, auditProfile?: 'Strict', includeSimMetrics?, seed? }",
                "POST /rpc/bake_prefab { fxId, outputFolder?, scale?, requireAuditPass? }",
                "POST /rpc/export_media { fxId, mode: 'video|debug|reel', ... }",
                "POST /rpc/inspect_definition_source { fxId? | className?, fileName?, includeAllFiles? }",
                "POST /rpc/list_fx_assets { fxClassName? | fxId?, includeGenerated? }",
                "POST /rpc/read_fx_asset { relativePath | fxClassName+fileName }",
                "POST /rpc/write_fx_asset { relativePath | fxClassName+fileName, content, overwrite?, refreshAssets? }",
                "POST /rpc/delete_fx_asset { relativePath | fxClassName+fileName, refreshAssets? }",
                "POST /rpc/sync_custom_assets { fxClassName? | fxId? }",
                "POST /rpc/generate_custom_shader { snippetPath | fxClassName+snippetName, hlslCode? }",
                "POST /rpc/compile_and_audit { fxId | '*', seed?, refreshAssets?, includeMilestoneStrip?, autoCaptureIsolatedTracks?, auditProfile?: 'Strict' }",
                "POST /rpc/get_job_status { jobId | id }"
            };

            return new Dictionary<string, object>(StringComparer.Ordinal) {
                { "definitionsRoot", FxStudioPaths.DefinitionsFolder },
                { "localShaderBindingSyntax", ".CustomShader(\"<SnippetName>\", BlendModeKind.<Mode>)" },
                { "svgBindingSyntax", "bp.LoadSvgShape2D(name, \"<file>.svg\", resolution)" },
                { "rampBindingSyntax", "bp.DefineRamp2D(name, gradient, width, height)" },
                { "endpoints", FilterStringList(allEndpoints, filter) }
            };
        }

        private static bool IsObsoleteOrUnusedOverload(MethodBase method) {
            if (method == null) {
                return true;
            }

            if (method.IsDefined(typeof(ObsoleteAttribute), inherit: false)) {
                return true;
            }

            ParameterInfo[] parameters = method.GetParameters();
            for (int i = 0; i < parameters.Length; i++) {
                string paramName = parameters[i].Name;
                if (!string.IsNullOrEmpty(paramName) &&
                    paramName.StartsWith("unused", StringComparison.OrdinalIgnoreCase)) {
                    return true;
                }
            }

            return false;
        }

        private static void AddConstructorGroup(
            List<object> groups,
            string groupName,
            string ctorPrefix,
            Type type,
            string filter) {
            ConstructorInfo[] ctors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
            if (ctors.Length == 0) {
                return;
            }

            bool groupMatches = MatchesFilter(groupName, filter);
            var matched = new List<object>(ctors.Length);
            for (int i = 0; i < ctors.Length; i++) {
                if (IsObsoleteOrUnusedOverload(ctors[i])) {
                    continue;
                }

                string sig = $"{ctorPrefix}({FormatParameters(ctors[i].GetParameters())})";
                if (groupMatches || MatchesFilter(sig, filter)) {
                    matched.Add(sig);
                }
            }

            if (matched.Count > 0) {
                groups.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "builder", groupName },
                    { "namespace", type.Namespace ?? string.Empty },
                    { "constructors", matched }
                });
            }
        }

        private static void AddMethodGroup(
            List<object> groups,
            string groupName,
            string prefix,
            Type type,
            string filter,
            bool includeStatic = false,
            bool includeInstance = true,
            bool stripExtensionThisParameter = false) {
            List<string> sigs = CollectMethodSignatures(
                type,
                prefix,
                includeStatic,
                includeInstance,
                stripExtensionThisParameter);
            if (sigs.Count == 0) {
                return;
            }

            bool groupMatches = MatchesFilter(groupName, filter);
            var matched = new List<object>(sigs.Count);
            for (int i = 0; i < sigs.Count; i++) {
                if (groupMatches || MatchesFilter(sigs[i], filter)) {
                    matched.Add(sigs[i]);
                }
            }

            if (matched.Count > 0) {
                groups.Add(new Dictionary<string, object>(StringComparer.Ordinal) {
                    { "builder", groupName },
                    { "namespace", type.Namespace ?? string.Empty },
                    { "methods", matched }
                });
            }
        }

        private static void AddMemberGroup(
            List<object> groups,
            string groupName,
            string prefix,
            Type type,
            string filter,
            bool includeStatic,
            bool includeInstance) {
            bool groupMatches = MatchesFilter(groupName, filter);

            var constructors = new List<object>();
            if (!type.IsInterface && !type.IsAbstract) {
                ConstructorInfo[] ctors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < ctors.Length; i++) {
                    if (IsObsoleteOrUnusedOverload(ctors[i])) {
                        continue;
                    }

                    string sig = $"new {type.Name}({FormatParameters(ctors[i].GetParameters())})";
                    if (groupMatches || MatchesFilter(sig, filter)) {
                        constructors.Add(sig);
                    }
                }
            }

            List<string> rawMembers = CollectFieldsAndProperties(type, includeStatic, includeInstance);
            var members = new List<object>(rawMembers.Count);
            for (int i = 0; i < rawMembers.Count; i++) {
                if (groupMatches || MatchesFilter(rawMembers[i], filter)) {
                    members.Add(rawMembers[i]);
                }
            }

            List<string> rawMethods = CollectMethodSignatures(type, prefix, includeStatic, includeInstance);
            var methods = new List<object>(rawMethods.Count);
            for (int i = 0; i < rawMethods.Count; i++) {
                if (groupMatches || MatchesFilter(rawMethods[i], filter)) {
                    methods.Add(rawMethods[i]);
                }
            }

            if (constructors.Count == 0 && members.Count == 0 && methods.Count == 0) {
                return;
            }

            var entry = new Dictionary<string, object>(StringComparer.Ordinal) {
                { "type", groupName },
                { "namespace", type.Namespace ?? string.Empty }
            };
            if (constructors.Count > 0) {
                entry["constructors"] = constructors;
            }

            if (members.Count > 0) {
                entry["fieldsAndProperties"] = members;
            }

            if (methods.Count > 0) {
                entry["methods"] = methods;
            }

            groups.Add(entry);
        }

        private static List<string> CollectFieldsAndProperties(
            Type type,
            bool includeStatic,
            bool includeInstance) {
            BindingFlags flags = BindingFlags.Public | BindingFlags.DeclaredOnly;
            if (includeStatic) {
                flags |= BindingFlags.Static;
            }

            if (includeInstance) {
                flags |= BindingFlags.Instance;
            }

            var result = new List<string>(16);

            FieldInfo[] fields = type.GetFields(flags);
            for (int i = 0; i < fields.Length; i++) {
                FieldInfo f = fields[i];
                if (f.IsSpecialName || f.IsDefined(typeof(ObsoleteAttribute), inherit: false)) {
                    continue;
                }

                string modifier = f.IsLiteral ? "const " : (f.IsStatic ? "static " : string.Empty);
                result.Add($"{modifier}{FormatTypeName(f.FieldType)} {f.Name}");
            }

            PropertyInfo[] props = type.GetProperties(flags);
            for (int i = 0; i < props.Length; i++) {
                PropertyInfo p = props[i];
                if (p.IsSpecialName || p.IsDefined(typeof(ObsoleteAttribute), inherit: false)) {
                    continue;
                }

                MethodInfo getter = p.GetGetMethod(nonPublic: false);
                bool isStatic = getter != null && getter.IsStatic;
                string modifier = isStatic ? "static " : string.Empty;
                result.Add($"{modifier}{FormatTypeName(p.PropertyType)} {p.Name}");
            }

            return result;
        }

        private static List<string> CollectMethodSignatures(
            Type type,
            string prefix,
            bool includeStatic,
            bool includeInstance,
            bool stripExtensionThisParameter = false) {
            BindingFlags flags = BindingFlags.Public | BindingFlags.DeclaredOnly;
            if (includeStatic) {
                flags |= BindingFlags.Static;
            }

            if (includeInstance) {
                flags |= BindingFlags.Instance;
            }

            MethodInfo[] methods = type.GetMethods(flags);
            var sigs = new List<string>(methods.Length);

            for (int i = 0; i < methods.Length; i++) {
                MethodInfo m = methods[i];
                if (m.IsSpecialName ||
                    ExcludedUtilityMethods.Contains(m.Name) ||
                    IsObsoleteOrUnusedOverload(m)) {
                    continue;
                }

                string genericSuffix = string.Empty;
                if (m.IsGenericMethodDefinition) {
                    Type[] gArgs = m.GetGenericArguments();
                    var gNames = new string[gArgs.Length];
                    for (int g = 0; g < gArgs.Length; g++) {
                        gNames[g] = gArgs[g].Name;
                    }

                    genericSuffix = "<" + string.Join(", ", gNames) + ">";
                }

                int skipParams = stripExtensionThisParameter &&
                                 m.IsDefined(typeof(ExtensionAttribute), inherit: false)
                    ? 1
                    : 0;
                string returnPrefix = m.ReturnType != null && m.ReturnType != type && m.ReturnType != typeof(void)
                    ? $"{FormatTypeName(m.ReturnType)} "
                    : string.Empty;
                string staticPrefix = m.IsStatic && includeInstance ? "static " : string.Empty;

                sigs.Add($"{staticPrefix}{returnPrefix}{prefix}{m.Name}{genericSuffix}({FormatParameters(m.GetParameters(), skipParams)})");
            }

            return sigs;
        }

        private static string FormatParameters(ParameterInfo[] parameters, int startIndex = 0) {
            if (parameters == null || parameters.Length <= startIndex) {
                return string.Empty;
            }

            var sb = new StringBuilder((parameters.Length - startIndex) * 24);
            for (int i = startIndex; i < parameters.Length; i++) {
                if (i > startIndex) {
                    sb.Append(", ");
                }

                ParameterInfo p = parameters[i];
                if (p.IsDefined(typeof(ParamArrayAttribute), inherit: false)) {
                    sb.Append("params ");
                } else if (p.ParameterType.IsByRef) {
                    if (p.IsOut) {
                        sb.Append("out ");
                    } else if (p.IsIn) {
                        sb.Append("in ");
                    } else {
                        sb.Append("ref ");
                    }
                }

                Type rawType = p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType;
                sb.Append(FormatTypeName(rawType));
                sb.Append(' ');
                sb.Append(p.Name);

                if (p.HasDefaultValue) {
                    sb.Append(" = ");
                    sb.Append(FormatDefaultValue(p.DefaultValue, rawType));
                }
            }

            return sb.ToString();
        }

        private static string FormatTypeName(Type type) {
            if (type == null) {
                return "object";
            }

            Type nullableUnderlying = Nullable.GetUnderlyingType(type);
            if (nullableUnderlying != null) {
                return FormatTypeName(nullableUnderlying) + "?";
            }

            if (type.IsArray) {
                return FormatTypeName(type.GetElementType()) + "[]";
            }

            if (type == typeof(void)) return "void";
            if (type == typeof(bool)) return "bool";
            if (type == typeof(byte)) return "byte";
            if (type == typeof(sbyte)) return "sbyte";
            if (type == typeof(short)) return "short";
            if (type == typeof(ushort)) return "ushort";
            if (type == typeof(int)) return "int";
            if (type == typeof(uint)) return "uint";
            if (type == typeof(long)) return "long";
            if (type == typeof(ulong)) return "ulong";
            if (type == typeof(float)) return "float";
            if (type == typeof(double)) return "double";
            if (type == typeof(decimal)) return "decimal";
            if (type == typeof(char)) return "char";
            if (type == typeof(string)) return "string";
            if (type == typeof(object)) return "object";

            if (type.IsGenericType) {
                string baseName = type.Name;
                int tickIdx = baseName.IndexOf('`');
                if (tickIdx >= 0) {
                    baseName = baseName.Substring(0, tickIdx);
                }

                Type[] args = type.GetGenericArguments();
                var argNames = new string[args.Length];
                for (int i = 0; i < args.Length; i++) {
                    argNames[i] = FormatTypeName(args[i]);
                }

                return $"{baseName}<{string.Join(", ", argNames)}>";
            }

            return type.Name;
        }

        private static string FormatDefaultValue(object value, Type paramType) {
            if (value == null || value == DBNull.Value) {
                if (paramType != null && paramType.IsValueType && Nullable.GetUnderlyingType(paramType) == null) {
                    return "default";
                }

                return "null";
            }

            if (value is bool b) {
                return b ? "true" : "false";
            }

            if (value is string s) {
                return "\"" + s + "\"";
            }

            if (value is float f) {
                return f.ToString("0.####", CultureInfo.InvariantCulture) + "f";
            }

            if (value is double d) {
                return d.ToString("0.####", CultureInfo.InvariantCulture);
            }

            if (value is uint u) {
                return u.ToString(CultureInfo.InvariantCulture) + "u";
            }

            if (value is IFormattable formattable && !(value is Enum)) {
                return formattable.ToString(null, CultureInfo.InvariantCulture);
            }

            Type enumType = Nullable.GetUnderlyingType(paramType) ?? paramType;
            if (enumType != null && enumType.IsEnum) {
                return $"{enumType.Name}.{value}";
            }

            return value.ToString();
        }

        private static string ExtractMethodNameFromSignature(string sig, string prefix) {
            int searchFrom = 0;
            if (!string.IsNullOrEmpty(prefix)) {
                int dotIdx = sig.IndexOf(prefix, StringComparison.Ordinal);
                if (dotIdx >= 0) {
                    searchFrom = dotIdx + prefix.Length;
                }
            }

            int parenIdx = sig.IndexOf('(', searchFrom);
            int angleIdx = sig.IndexOf('<', searchFrom);
            int end = parenIdx >= 0 ? parenIdx : sig.Length;
            if (angleIdx >= 0 && angleIdx < end) {
                end = angleIdx;
            }

            return end > searchFrom ? sig.Substring(searchFrom, end - searchFrom) : sig;
        }
    }
}
