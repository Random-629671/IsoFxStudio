using System;
using FxStudio.Core;
using FxStudio.Shapes;
using UnityEngine;

namespace FxStudio.Builders {
    /// <summary>
    /// Ergonomic explicit-color archetype helpers for common isometric VFX setups.
    /// Placed in FxStudio.Builders; validates blend modes and invariants fail-fast.
    /// </summary>
    public static class FxBlueprintArchetypes {
        /// <summary>
        /// Adds a ground decal forced to <see cref="DecalShape.FilledDisc"/> with constant scale 1.0
        /// so shader-driven shockwave/ring expansion is never clipped by CircleRing mesh geometry.
        /// </summary>
        public static GroundDecalBuilder AddShaderRingDecal(
            this FxBlueprint bp,
            string name,
            float radius,
            float startTime,
            float duration,
            Color color,
            float hdrMultiplier = 1.25f,
            string customShaderName = null,
            BlendModeKind blendMode = BlendModeKind.Additive,
            float elevationBias = 0.025f,
            float alpha = 1.0f) {
            RequireBlueprint(bp, name, "GroundDecal", nameof(AddShaderRingDecal));
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "GroundDecal");
            FxValidate.Positive(radius, nameof(radius), name, "GroundDecal");
            FxValidate.NonNegative(startTime, nameof(startTime), name, "GroundDecal");
            FxValidate.Positive(duration, nameof(duration), name, "GroundDecal");
            FxValidate.Finite(color, nameof(color), name, "GroundDecal");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), name, "GroundDecal");
            FxValidate.Positive(elevationBias, nameof(elevationBias), name, "GroundDecal");
            FxValidate.NonNegative(alpha, nameof(alpha), name, "GroundDecal");
            ValidateExplicitBlendColor(name, "GroundDecal", color, blendMode);

            GroundDecalBuilder builder = bp.AddGroundDecal(name, DecalShape.FilledDisc)
                .Radius(radius)
                .ScaleCurve(AnimationCurve.Constant(0f, 1f, 1f))
                .SnapToFloor(true)
                .ElevationBias(elevationBias)
                .Window(startTime, duration)
                .Color(color, hdrMultiplier)
                .Alpha(alpha, hdrMultiplier)
                .Blend(blendMode);

            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                builder.CustomShader(customShaderName, blendMode);
            }

            return builder;
        }

        /// <summary>
        /// Adds a buoyant rising dust emitter (negative gravity lift, camera-facing billboard,
        /// AlphaBlend). Recommended paired shader uses <c>// @RequireDepth On</c> + <c>FxSoftDepthFade</c>.
        /// </summary>
        public static EmitterBuilder AddBuoyantDustEmitter(
            this FxBlueprint bp,
            string name,
            int burstCount,
            float burstTime,
            Color color,
            float emissionRadius = 1.4f,
            float liftGravity = -0.35f,
            float drag = 1.8f,
            float minLifetime = 0.65f,
            float maxLifetime = 1.35f,
            float minSpeed = 0.6f,
            float maxSpeed = 2.0f,
            float minSize = 0.35f,
            float maxSize = 0.85f,
            float endSizeScale = 1.45f,
            float hdrMultiplier = 1.0f,
            float alpha = 0.65f,
            string customShaderName = null,
            BlendModeKind blendMode = BlendModeKind.AlphaBlend,
            int maxParticles = 0) {
            RequireBlueprint(bp, name, "Emitter", nameof(AddBuoyantDustEmitter));
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "Emitter");
            FxValidate.Positive(burstCount, nameof(burstCount), name, "Emitter");
            FxValidate.NonNegative(burstTime, nameof(burstTime), name, "Emitter");
            FxValidate.Finite(color, nameof(color), name, "Emitter");
            FxValidate.Finite(liftGravity, nameof(liftGravity), name, "Emitter");
            if (liftGravity >= 0f) {
                throw new FxStudioBuildException(
                    $"[Emitter '{name}'] AddBuoyantDustEmitter requires negative liftGravity (got {liftGravity}). Fix: pass a negative gravity modifier such as -0.35f.",
                    name,
                    "Emitter",
                    nameof(AddBuoyantDustEmitter));
            }

            ValidateExplicitBlendColor(name, "Emitter", color, blendMode);
            int resolvedMax = maxParticles > 0 ? Mathf.Max(burstCount, maxParticles) : burstCount;

            EmitterBuilder builder = bp.AddEmitter(name)
                .Burst(burstCount, burstTime)
                .MaxParticles(resolvedMax)
                .Shape(EmissionShapeKind.CircleEdge, emissionRadius, 1f)
                .Forces(liftGravity, drag)
                .Lifetime(minLifetime, maxLifetime)
                .Speed(minSpeed, maxSpeed)
                .Size(minSize, maxSize, endSizeScale)
                .Align(IsometricAlignMode.CameraFacingWithPitchBias)
                .Color(color, hdrMultiplier)
                .Alpha(alpha)
                .Blend(blendMode);

            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                builder.CustomShader(customShaderName, blendMode);
            }

            return builder;
        }

        /// <summary>
        /// Adds a 3D ballistic debris emitter with positive gravity, floor bounce, and Mesh3D alignment
        /// (prevents floating rock/debris chunks).
        /// </summary>
        public static EmitterBuilder AddBallisticDebrisEmitter(
            this FxBlueprint bp,
            string name,
            int burstCount,
            float burstTime,
            Color color,
            string customMesh3DName = null,
            Mesh3DShape fallbackShape = Mesh3DShape.GeodesicSphere,
            float gravity = 1.8f,
            float drag = 0.45f,
            float bounce = 0.35f,
            float dampen = 0.25f,
            float emissionRadius = 0.6f,
            float coneAngleDeg = 42f,
            float minLifetime = 0.55f,
            float maxLifetime = 1.25f,
            float minSpeed = 3.2f,
            float maxSpeed = 7.5f,
            float minSize = 0.08f,
            float maxSize = 0.22f,
            float hdrMultiplier = 1.0f,
            string customShaderName = null,
            BlendModeKind blendMode = BlendModeKind.Opaque,
            int maxParticles = 0) {
            RequireBlueprint(bp, name, "Emitter", nameof(AddBallisticDebrisEmitter));
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "Emitter");
            FxValidate.Positive(burstCount, nameof(burstCount), name, "Emitter");
            FxValidate.NonNegative(burstTime, nameof(burstTime), name, "Emitter");
            FxValidate.Finite(color, nameof(color), name, "Emitter");
            FxValidate.Positive(gravity, nameof(gravity), name, "Emitter");
            ValidateExplicitBlendColor(name, "Emitter", color, blendMode);

            int resolvedMax = maxParticles > 0 ? Mathf.Max(burstCount, maxParticles) : burstCount;
            EmitterBuilder builder = bp.AddEmitter(name)
                .Burst(burstCount, burstTime)
                .MaxParticles(resolvedMax)
                .Cone(emissionRadius, coneAngleDeg)
                .Forces(gravity, drag)
                .FloorBounce(true, bounce, dampen)
                .Lifetime(minLifetime, maxLifetime)
                .Speed(minSpeed, maxSpeed)
                .Size(minSize, maxSize, 1f)
                .SizeCurve(FxCurves.ClampedSmooth(
                    (0.00f, 0.15f),
                    (0.06f, 1.00f),
                    (0.78f, 1.00f),
                    (1.00f, 0.00f)))
                .Color(color, hdrMultiplier)
                .Blend(blendMode);

            if (!string.IsNullOrWhiteSpace(customMesh3DName)) {
                builder.CustomMesh3D(customMesh3DName);
            } else {
                builder.Mesh3D(fallbackShape);
            }

            if (blendMode == BlendModeKind.Opaque) {
                builder.Shadows(true, true);
            }

            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                builder.CustomShader(customShaderName, blendMode);
            }

            return builder;
        }

        /// <summary>
        /// Adds a velocity-stretched spark emitter with positive gravity and floor bounce
        /// (ensures sparks align along velocity instead of tumbling sideways).
        /// </summary>
        public static EmitterBuilder AddVelocitySparkEmitter(
            this FxBlueprint bp,
            string name,
            int burstCount,
            float burstTime,
            Color color,
            float gravity = 1.4f,
            float drag = 1.6f,
            float bounce = 0.45f,
            float dampen = 0.25f,
            float stretchVelocityScale = 0.14f,
            float stretchLengthScale = 2.6f,
            float emissionRadius = 0.4f,
            float coneAngleDeg = 55f,
            float minLifetime = 0.22f,
            float maxLifetime = 0.55f,
            float minSpeed = 4.5f,
            float maxSpeed = 10.5f,
            float minSize = 0.04f,
            float maxSize = 0.10f,
            float hdrMultiplier = 1.85f,
            string customShaderName = null,
            BlendModeKind blendMode = BlendModeKind.Additive,
            int maxParticles = 0) {
            RequireBlueprint(bp, name, "Emitter", nameof(AddVelocitySparkEmitter));
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "Emitter");
            FxValidate.Positive(burstCount, nameof(burstCount), name, "Emitter");
            FxValidate.NonNegative(burstTime, nameof(burstTime), name, "Emitter");
            FxValidate.Finite(color, nameof(color), name, "Emitter");
            FxValidate.Positive(gravity, nameof(gravity), name, "Emitter");
            ValidateExplicitBlendColor(name, "Emitter", color, blendMode);

            int resolvedMax = maxParticles > 0 ? Mathf.Max(burstCount, maxParticles) : burstCount;
            EmitterBuilder builder = bp.AddEmitter(name)
                .Burst(burstCount, burstTime)
                .MaxParticles(resolvedMax)
                .Cone(emissionRadius, coneAngleDeg)
                .Forces(gravity, drag)
                .FloorBounce(true, bounce, dampen)
                .Lifetime(minLifetime, maxLifetime)
                .Speed(minSpeed, maxSpeed)
                .Size(minSize, maxSize, 0.2f)
                .Stretch(stretchVelocityScale, stretchLengthScale)
                .Color(color, hdrMultiplier)
                .Blend(blendMode);

            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                builder.CustomShader(customShaderName, blendMode);
            }

            return builder;
        }

        /// <summary>
        /// Adds a crater rock ring <see cref="MeshArrayBuilder"/> using <c>CustomMeshes3D</c> variants,
        /// real-time shadows, <c>AftermathRumble</c>, and <c>AftermathTail(sinkIntoGround: true)</c>
        /// with Opaque blend and Y-scale locked at 1.0 at t=1 to avoid double-exit.
        /// </summary>
        public static MeshArrayBuilder AddCraterRockRing(
            this FxBlueprint bp,
            string name,
            int count,
            string[] customMeshVariants,
            float ringRadius,
            float startTime,
            float activeDuration,
            float aftermathTailSeconds,
            Color color,
            string customShaderName = null,
            BlendModeKind blendMode = BlendModeKind.Opaque,
            float rumbleLeadInSeconds = 0.25f,
            float rumbleAmplitudeXZ = 0.04f,
            float rumbleFrequencyHz = 48f,
            float hdrMultiplier = 1.0f,
            Vector3? baseScale = null,
            float startDeg = 0f,
            bool snapToFloor = true) {
            RequireBlueprint(bp, name, "MeshArray", nameof(AddCraterRockRing));
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "MeshArray");
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), name, "MeshArray");
            if (customMeshVariants == null || customMeshVariants.Length == 0) {
                throw new FxStudioBuildException(
                    $"[MeshArray '{name}'] AddCraterRockRing requires at least one custom mesh variant.",
                    name,
                    "MeshArray",
                    nameof(AddCraterRockRing));
            }

            FxValidate.Positive(ringRadius, nameof(ringRadius), name, "MeshArray");
            FxValidate.NonNegative(startTime, nameof(startTime), name, "MeshArray");
            FxValidate.Positive(activeDuration, nameof(activeDuration), name, "MeshArray");
            FxValidate.NonNegative(aftermathTailSeconds, nameof(aftermathTailSeconds), name, "MeshArray");
            FxValidate.Finite(color, nameof(color), name, "MeshArray");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), name, "MeshArray");
            if (aftermathTailSeconds > 0f && (blendMode == BlendModeKind.Additive || blendMode == BlendModeKind.AlphaBlend)) {
                throw new FxStudioBuildException(
                    $"[MeshArray '{name}'] AddCraterRockRing requires Opaque, Multiply, or Premultiplied blend mode when aftermathTailSeconds > 0 (got '{blendMode}').",
                    name,
                    "MeshArray",
                    nameof(AddCraterRockRing));
            }

            Vector3 scale = baseScale ?? Vector3.one;
            FxValidate.Positive(scale.x, "baseScale.x", name, "MeshArray");
            FxValidate.Positive(scale.y, "baseScale.y", name, "MeshArray");
            FxValidate.Positive(scale.z, "baseScale.z", name, "MeshArray");

            MeshArrayBuilder builder = bp.AddMeshArray(name, count)
                .CustomMeshes3D(customMeshVariants)
                .CircleRing(Vector3.zero, ringRadius, count, startDeg)
                .OrientToLayout(ArrayOrientationMode.FaceOutward)
                .Scale3D(scale.x, scale.y, scale.z)
                .ScaleCurve(AnimationCurve.Constant(0f, 1f, 1f))
                .Scale3DCurves(curveY: FxCurves.ClampedSmooth(
                    (0.00f, 0.05f),
                    (0.06f, 1.12f),
                    (0.14f, 1.00f),
                    (1.00f, 1.00f)))
                .SnapToFloor(snapToFloor)
                .Shadows(true, true)
                .Window(startTime, activeDuration)
                .AftermathRumble(rumbleLeadInSeconds, rumbleAmplitudeXZ, rumbleFrequencyHz)
                .AftermathTail(aftermathTailSeconds, sinkIntoGround: aftermathTailSeconds > 0f)
                .Color(color, hdrMultiplier)
                .Blend(blendMode);

            if (!string.IsNullOrWhiteSpace(customShaderName)) {
                builder.CustomShader(customShaderName, blendMode);
            }

            return builder;
        }

        /// <summary>
        /// Defines a deterministic RGBA crater crack map with unified +V streak orientation convention:
        /// R = primary radial jagged fracture cracks, G = concentric ring stress cracks,
        /// B = crater bowl rim cavity mask, A = directional streak mask aligned along +V.
        /// </summary>
        public static FxBlueprint DefineCraterCrackMap(
            this FxBlueprint bp,
            string name,
            int resolution = 256,
            int crackCount = 12,
            uint seed = 1337u,
            float crackWidth = 0.018f,
            float radialReach = 0.92f) {
            RequireBlueprint(bp, name, "CustomShape2D", nameof(DefineCraterCrackMap));
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "CustomShape2D");
            FxValidate.Range(resolution, 16, 1024, nameof(resolution), name, "CustomShape2D");
            FxValidate.Range(crackCount, 3, 64, nameof(crackCount), name, "CustomShape2D");
            FxValidate.Positive(crackWidth, nameof(crackWidth), name, "CustomShape2D");
            FxValidate.Range(radialReach, 0.1f, 1.0f, nameof(radialReach), name, "CustomShape2D");

            uint baseSeed = seed == 0u ? 1u : seed;
            var crackAngles = new float[crackCount];
            var crackLengths = new float[crackCount];
            var crackPhases = new float[crackCount];
            for (int c = 0; c < crackCount; c++) {
                float baseAngle = (c / (float)crackCount) * Mathf.PI * 2f;
                float angleJitter = (Hash01(c * 3 + 1, baseSeed) - 0.5f) * (Mathf.PI * 1.1f / crackCount);
                crackAngles[c] = baseAngle + angleJitter;
                crackLengths[c] = radialReach * (0.58f + 0.42f * Hash01(c * 3 + 2, baseSeed));
                crackPhases[c] = Hash01(c * 3 + 3, baseSeed) * Mathf.PI * 2f;
            }

            return bp.DefineRamp2D(name, resolution, resolution, (u, v) => {
                Vector2 p = new Vector2(u * 2f - 1f, v * 2f - 1f);
                float r = p.magnitude;
                float theta = Mathf.Atan2(p.y, p.x);

                // R: primary radial jagged fracture cracks.
                float primaryCrack = 0f;
                for (int c = 0; c < crackCount; c++) {
                    float len = crackLengths[c];
                    if (r > len + crackWidth * 2f || r < 0.03f) {
                        continue;
                    }

                    float wobble = Mathf.Sin(r * 19f + crackPhases[c]) * 0.055f +
                                   Mathf.Sin(r * 43f + crackPhases[c] * 1.7f) * 0.025f;
                    float dAngle = WrapAngleRad(theta - (crackAngles[c] + wobble));
                    float arcDist = Mathf.Abs(dAngle) * r;
                    float taper = Mathf.Clamp01(1f - r / Mathf.Max(0.05f, len));
                    float widthHere = crackWidth * (0.45f + 0.85f * taper);
                    float line = 1f - SmoothStep01(widthHere * 0.35f, widthHere, arcDist);
                    float reachFade = Mathf.Clamp01((len - r) / Mathf.Max(0.04f, crackWidth * 4f));
                    float val = line * reachFade;
                    if (val > primaryCrack) {
                        primaryCrack = val;
                    }
                }

                // G: concentric stress fractures around the rim.
                float ringMask1 = 1f - SmoothStep01(0.008f, 0.032f, Mathf.Abs(r - 0.34f - Mathf.Sin(theta * 5f + baseSeed) * 0.025f));
                float ringMask2 = 1f - SmoothStep01(0.010f, 0.040f, Mathf.Abs(r - 0.62f - Mathf.Sin(theta * 7f - baseSeed * 0.3f) * 0.035f));
                float ringCracks = Mathf.Clamp01(Mathf.Max(ringMask1, ringMask2 * 0.8f));

                // B: crater cavity bowl falloff.
                float bowl = 1f - SmoothStep01(0.08f, radialReach, r);

                // A: unified +V directional streak mask (head sharp toward v=1, tapered tail toward v=0).
                float xCenter = Mathf.Abs(u - 0.5f) * 2f;
                float vTaperWidth = Mathf.Lerp(0.08f, 0.48f, Mathf.Clamp01(v));
                float streakLateral = 1f - SmoothStep01(vTaperWidth * 0.35f, vTaperWidth, xCenter);
                float streakLength = SmoothStep01(0.0f, 0.25f, v) * (1f - SmoothStep01(0.82f, 1.0f, v));
                float streakPlusV = Mathf.Clamp01(streakLateral * streakLength);

                return new Color(primaryCrack, ringCracks, bowl, streakPlusV);
            });
        }

        /// <summary>
        /// Defines a custom SDF crater crack map via <see cref="FxShape2DBuilder"/> with upfront validation.
        /// Convention: orient directional/streak sprites along the +V axis.
        /// </summary>
        public static FxBlueprint DefineCraterCrackMap(
            this FxBlueprint bp,
            string name,
            int resolution,
            Action<FxShape2DBuilder> configure) {
            RequireBlueprint(bp, name, "CustomShape2D", nameof(DefineCraterCrackMap));
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "CustomShape2D");
            FxValidate.Range(resolution, 16, 1024, nameof(resolution), name, "CustomShape2D");
            if (configure == null) {
                throw new FxStudioBuildException(
                    $"[CustomShape2D '{name}'] DefineCraterCrackMap configure callback cannot be null.",
                    name,
                    "CustomShape2D",
                    nameof(DefineCraterCrackMap));
            }

            return bp.DefineShape2D(name, resolution, configure);
        }

        private static void RequireBlueprint(FxBlueprint bp, string trackName, string trackKind, string callerName) {
            if (bp == null) {
                throw new FxStudioBuildException(
                    $"[{trackKind} '{trackName}'] {callerName} requires a non-null FxBlueprint.",
                    trackName,
                    trackKind,
                    callerName);
            }
        }

        private static void ValidateExplicitBlendColor(string trackName, string trackKind, Color color, BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException(
                    $"Unsupported BlendModeKind '{blendMode}'.",
                    trackName,
                    trackKind,
                    nameof(ValidateExplicitBlendColor));
            }

            if (blendMode == BlendModeKind.Additive && color.maxColorComponent <= 1e-4f) {
                throw new FxStudioBuildException(
                    $"[{trackKind} '{trackName}'] ExplicitColor ({color}) is pure black on Additive blend and renders invisible. Fix: brighten color or use BlendModeKind.AlphaBlend / Multiply.",
                    trackName,
                    trackKind,
                    "BlackAdditiveColor");
            }
        }

        private static float SmoothStep01(float edge0, float edge1, float x) {
            float denom = edge1 - edge0;
            if (Mathf.Abs(denom) <= 1e-6f) {
                return x >= edge1 ? 1f : 0f;
            }

            float t = Mathf.Clamp01((x - edge0) / denom);
            return t * t * (3f - 2f * t);
        }

        private static float WrapAngleRad(float angle) {
            float twoPi = Mathf.PI * 2f;
            float wrapped = (angle + Mathf.PI) % twoPi;
            if (wrapped < 0f) {
                wrapped += twoPi;
            }

            return wrapped - Mathf.PI;
        }

        private static float Hash01(int index, uint seed) {
            uint h = unchecked((uint)index * 0x9E3779B1u ^ seed * 0x85EBCA77u);
            h ^= h >> 15;
            h = unchecked(h * 0x2C1B3C6Du);
            h ^= h >> 12;
            h = unchecked(h * 0x297A2D39u);
            h ^= h >> 15;
            return (h & 0x00FFFFFFu) / 16777216f;
        }
    }
}
