using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Core;
using FxStudio.Editor.Auditor;
using UnityEditor;
using UnityEngine;

namespace FxStudio.Editor.Baker {
    public sealed class FxBakeOptions {
        public string OutputRootFolder = IsoFxPrefabBaker.DefaultOutputRoot;
        public FxPalette? PaletteOverride;
        public float Scale = 1f;
        public uint Seed = 1234u;
        public bool RequireAuditPass = true;
        public bool OverwriteExisting = true;
    }

    public sealed class FxBakeResult {
        public bool Success;
        public bool BakeCompatible = true;
        public string FxId;
        public string PrefabAssetPath;
        public readonly List<string> MaterialAssetPaths = new List<string>();
        public readonly List<string> MeshAssetPaths = new List<string>();
        public readonly List<string> TextureAssetPaths = new List<string>();
        public readonly List<string> Warnings = new List<string>();
    }

    public static partial class IsoFxPrefabBaker {
        public const string DefaultOutputRoot = FxStudioPaths.DefaultPrefabOutputRoot;

        public static FxBakeResult BakeDefinition(IFxDefinition definition, FxBakeOptions options = null) {
            if (definition == null) {
                throw new FxStudioBuildException("Cannot bake a null IFxDefinition.");
            }

            options ??= new FxBakeOptions();
            ValidateBakeOptions(options);

            if (options.RequireAuditPass) {
                FxAuditReport report = FxAuditorRunner.AuditDefinitionFull(definition);
                if (!report.Passed) {
                    throw new FxStudioBuildException(
                        $"Cannot bake FX '{definition.Meta.Id}' because audit failed:\n{FxJson.SerializeAuditReport(report)}");
                }
            }

            return ExecuteBakePipeline(definition, options);
        }

        public static List<FxBakeResult> BakeAllVerifiedDefinitions(FxBakeOptions sharedOptions = null) {
            sharedOptions ??= new FxBakeOptions();
            ValidateBakeOptions(sharedOptions);

            List<IFxDefinition> definitions = FxAuditorRunner.DiscoverAllDefinitions();
            var results = new List<FxBakeResult>(definitions.Count);

            for (int i = 0; i < definitions.Count; i++) {
                results.Add(BakeDefinition(definitions[i], sharedOptions));
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return results;
        }

        public static void CollectBakeCompatibilityWarnings(
            IFxDefinition definition,
            FxBlueprint inspectedBp,
            List<string> bakeWarnings,
            out bool bakeCompatible) {
            bakeCompatible = true;
            if (bakeWarnings == null) {
                return;
            }

            if (definition is IPureFx) {
                bakeCompatible = false;
                bakeWarnings.Add("Definition implements IPureFx; procedural EvaluatePure(...) logic does not execute in baked prefabs.");
            }

            if (definition is IFxScriptedFx) {
                bakeWarnings.Add(
                    "Definition implements IFxScriptedFx; EvaluateScript(...) is statically sampled at 60Hz (capped at 1200 samples) during bake. Any dependency on dynamic runtime sockets, runtime overrides, or external state will not execute dynamically in baked prefabs.");
            }

            if (inspectedBp == null) {
                return;
            }

            bool hasTargetMesh = inspectedBp.BoundMeshShells.Count > 0;
            if (!hasTargetMesh) {
                for (int i = 0; i < inspectedBp.Emitters.Count; i++) {
                    if (inspectedBp.Emitters[i].EmissionShape == EmissionShapeKind.TargetMesh) {
                        hasTargetMesh = true;
                        break;
                    }
                }
            }

            if (hasTargetMesh) {
                bakeWarnings.Add("BoundMeshShell or TargetMesh emitter tracks require calling IsoFxBakedAnimator.BindTargetRenderer(...) at runtime; baked prefabs use fallback geometry until bound.");
            }

            for (int i = 0; i < inspectedBp.Beams.Count; i++) {
                BeamSpec b = inspectedBp.Beams[i];
                if (b.StartAnchor == BeamAnchorEndpoint.TargetCenter ||
                    b.StartAnchor == BeamAnchorEndpoint.TargetFeet ||
                    b.EndAnchor == BeamAnchorEndpoint.TargetCenter ||
                    b.EndAnchor == BeamAnchorEndpoint.TargetFeet) {
                    bakeWarnings.Add("Beams anchored to TargetCenter/TargetFeet require calling IsoFxBakedAnimator.SetEndpoints(...) at runtime.");
                    break;
                }
            }

            if (inspectedBp.Shields.Count > 0) {
                bakeWarnings.Add("Runtime shield impact ripples (NotifyShieldImpact) require live IsoFxInstance playback.");
            }
        }

        private static void ValidateBakeOptions(FxBakeOptions options) {
            if (string.IsNullOrWhiteSpace(options.OutputRootFolder)) {
                throw new FxStudioBuildException("OutputRootFolder cannot be null or empty.");
            }

            if (!options.OutputRootFolder.StartsWith("Assets/", StringComparison.Ordinal) &&
                !string.Equals(options.OutputRootFolder, "Assets", StringComparison.Ordinal)) {
                throw new FxStudioBuildException(
                    $"OutputRootFolder must reside inside 'Assets/', got '{options.OutputRootFolder}'.");
            }

            if (float.IsNaN(options.Scale) || float.IsInfinity(options.Scale) || options.Scale <= 0f) {
                throw new FxStudioBuildException($"Bake scale must be finite and positive, got {options.Scale}.");
            }
        }
    }
}
