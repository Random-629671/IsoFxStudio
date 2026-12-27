using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public sealed class EmitterBuilder {
        private readonly EmitterSpec _spec;
        private readonly FxBlueprint _blueprint;

        internal EmitterBuilder(EmitterSpec spec, FxBlueprint blueprint = null) {
            _spec = spec;
            _blueprint = blueprint;
        }

        public EmitterBuilder AttachTo(string motionName) {
            FxValidate.NotNullOrWhiteSpace(motionName, nameof(motionName), _spec.Name, "Emitter");
            _spec.ParentMotionName = motionName;
            return this;
        }

        public EmitterBuilder AnchorSocket(FxTrackSocket socket) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), socket)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{socket}'.", _spec.Name, "Emitter", nameof(AnchorSocket));
            }

            _spec.Socket = socket;
            return this;
        }

        public EmitterBuilder CustomShader(string shaderName, BlendModeKind blendMode = BlendModeKind.Additive) {
            FxValidate.NotNullOrWhiteSpace(shaderName, nameof(shaderName), _spec.Name, "Emitter");
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Emitter", nameof(CustomShader));
            }

            _spec.CustomShaderName = shaderName;
            _spec.CustomShaderBlendMode = blendMode;
            _spec.BlendMode = blendMode;
            return this;
        }

        public EmitterBuilder CustomShaderParams(Vector4 customParams) {
            FxValidate.Finite(customParams, nameof(customParams), _spec.Name, "Emitter");
            _spec.CustomShaderParams = customParams;
            return this;
        }

        public EmitterBuilder CustomShaderParams(float x, float y = 0f, float z = 0f, float w = 0f) {
            return CustomShaderParams(new Vector4(x, y, z, w));
        }

        public EmitterBuilder CustomShape(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Emitter");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Emitter");
            _spec.CustomShapeName = shapeName;
            _spec.ShapeAccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public EmitterBuilder CustomShape2(string shapeName, float accentStrength = 0.5f) {
            FxValidate.NotNullOrWhiteSpace(shapeName, nameof(shapeName), _spec.Name, "Emitter");
            FxValidate.NonNegative(accentStrength, nameof(accentStrength), _spec.Name, "Emitter");
            _spec.CustomShape2Name = shapeName;
            _spec.Shape2AccentStrength = Mathf.Clamp(accentStrength, 0f, 3f);
            return this;
        }

        public EmitterBuilder CustomMesh3D(string meshName) {
            FxValidate.NotNullOrWhiteSpace(meshName, nameof(meshName), _spec.Name, "Emitter");
            if (_spec.AlignMode != IsometricAlignMode.Mesh3DAlignedToVelocity) {
                _spec.AlignMode = IsometricAlignMode.Mesh3D;
            }

            _spec.CustomMesh3DName = meshName;
            _spec.ErosionAmount = Mathf.Min(_spec.ErosionAmount, 0.05f);
            return this;
        }

        public EmitterBuilder TwoSided(bool enabled = true) {
            _spec.TwoSided = enabled;
            return this;
        }

        public EmitterBuilder Shadows(bool cast = true, bool receive = true) {
            _spec.ShadowCasting = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
            _spec.ReceiveShadows = receive;
            return this;
        }

        public EmitterBuilder CastShadows(ShadowCastingMode mode = ShadowCastingMode.On) {
            if (!Enum.IsDefined(typeof(ShadowCastingMode), mode)) {
                throw new FxStudioBuildException($"Unsupported ShadowCastingMode '{mode}'.", _spec.Name, "Emitter", nameof(CastShadows));
            }

            _spec.ShadowCasting = mode;
            return this;
        }

        public EmitterBuilder ReceiveShadows(bool enabled = true) {
            _spec.ReceiveShadows = enabled;
            return this;
        }

        public EmitterBuilder OnCollisionSpawn(string childEmitterName) {
            FxValidate.NotNullOrWhiteSpace(childEmitterName, nameof(childEmitterName), _spec.Name, "Emitter");
            _spec.CollisionSubEmitterName = childEmitterName;
            return this;
        }

        public EmitterBuilder OnDeathSpawn(string childEmitterName) {
            FxValidate.NotNullOrWhiteSpace(childEmitterName, nameof(childEmitterName), _spec.Name, "Emitter");
            _spec.DeathSubEmitterName = childEmitterName;
            return this;
        }

        public EmitterBuilder TargetMesh() {
            _spec.EmissionShape = EmissionShapeKind.TargetMesh;
            return this;
        }

        public EmitterBuilder SpawnMode(EmitterSpawnMode spawnMode) {
            if (!Enum.IsDefined(typeof(EmitterSpawnMode), spawnMode)) {
                string valid = string.Join(", ", Enum.GetNames(typeof(EmitterSpawnMode)));
                throw new FxStudioBuildException($"Unsupported EmitterSpawnMode '{spawnMode}'. Valid options: {valid}.", _spec.Name, "Emitter", nameof(SpawnMode));
            }

            _spec.SpawnMode = spawnMode;
            return this;
        }

        public EmitterBuilder AngularSweep(
            float startAngleDeg,
            float sweepAngleDeg,
            float sweepSpeedDegPerSec = 0f,
            float radialBias = 1f,
            float tangentSwirl = 0f,
            float spiralStep = 0f) {
            FxValidate.Finite(startAngleDeg, nameof(startAngleDeg), _spec.Name, "Emitter");
            FxValidate.Finite(sweepAngleDeg, nameof(sweepAngleDeg), _spec.Name, "Emitter");
            FxValidate.NonNegative(sweepSpeedDegPerSec, nameof(sweepSpeedDegPerSec), _spec.Name, "Emitter");
            FxValidate.Finite(radialBias, nameof(radialBias), _spec.Name, "Emitter");
            FxValidate.Finite(tangentSwirl, nameof(tangentSwirl), _spec.Name, "Emitter");
            FxValidate.Finite(spiralStep, nameof(spiralStep), _spec.Name, "Emitter");

            _spec.SpawnMode = EmitterSpawnMode.AngularSweep;
            _spec.SweepStartAngleDeg = startAngleDeg;
            _spec.SweepAngleDeg = sweepAngleDeg;
            _spec.SweepSpeedDegPerSec = sweepSpeedDegPerSec;
            _spec.RadialBias = radialBias;
            _spec.TangentSwirl = tangentSwirl;
            _spec.SpiralStep = spiralStep;
            return this;
        }

        public EmitterBuilder ConvergeInward(
            float minRadius,
            float maxRadius,
            float tangentSwirl = 0f,
            bool spherical = false,
            bool burstOnly = true) {
            FxValidate.Positive(minRadius, nameof(minRadius), _spec.Name, "Emitter");
            FxValidate.Positive(maxRadius, nameof(maxRadius), _spec.Name, "Emitter");
            FxValidate.OrderedMinMax(minRadius, maxRadius, nameof(minRadius), nameof(maxRadius), _spec.Name, "Emitter");
            FxValidate.Finite(tangentSwirl, nameof(tangentSwirl), _spec.Name, "Emitter");

            _spec.SpawnMode = EmitterSpawnMode.ConvergeInward;
            _spec.ConvergeMinRadius = minRadius;
            _spec.ConvergeMaxRadius = maxRadius;
            _spec.EmissionRadius = maxRadius;
            _spec.TangentSwirl = tangentSwirl;
            _spec.ConvergeSpherical = spherical;
            if (burstOnly) {
                _spec.RateOverTime = 0f;
            }

            return this;
        }

        public EmitterBuilder Align(IsometricAlignMode alignMode) {
            if (!Enum.IsDefined(typeof(IsometricAlignMode), alignMode)) {
                string valid = string.Join(", ", Enum.GetNames(typeof(IsometricAlignMode)));
                throw new FxStudioBuildException($"Unsupported IsometricAlignMode '{alignMode}'. Valid options: {valid}.", _spec.Name, "Emitter", nameof(Align));
            }

            _spec.AlignMode = alignMode;
            return this;
        }

        public EmitterBuilder Mesh3D(Mesh3DShape shape) {
            if (!Enum.IsDefined(typeof(Mesh3DShape), shape)) {
                string valid = string.Join(", ", Enum.GetNames(typeof(Mesh3DShape)));
                throw new FxStudioBuildException($"Unsupported Mesh3DShape '{shape}'. Valid options: {valid}.", _spec.Name, "Emitter", nameof(Mesh3D));
            }

            if (_spec.AlignMode != IsometricAlignMode.Mesh3DAlignedToVelocity) {
                _spec.AlignMode = IsometricAlignMode.Mesh3D;
            }

            _spec.ParticleMeshShape = shape;
            _spec.CustomMesh3DName = string.Empty;
            _spec.ErosionAmount = Mathf.Min(_spec.ErosionAmount, 0.05f);
            return this;
        }

        public EmitterBuilder Blend(BlendModeKind blendMode) {
            if (!Enum.IsDefined(typeof(BlendModeKind), blendMode)) {
                throw new FxStudioBuildException($"Unsupported BlendModeKind '{blendMode}'.", _spec.Name, "Emitter", nameof(Blend));
            }

            _spec.BlendMode = blendMode;
            _spec.CustomShaderBlendMode = blendMode;
            return this;
        }

        public EmitterBuilder Color(Color color, float hdrMultiplier = 1f) {
            FxValidate.Finite(color, nameof(color), _spec.Name, "Emitter");
            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Emitter");

            _spec.HasExplicitColor = true;
            _spec.ExplicitColor = color;
            _spec.ColorHdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            _spec.HdrMultiplier = _spec.ColorHdrMultiplier;
            _spec.HasExplicitColorRole = false;
            return this;
        }

        public EmitterBuilder ColorRole(PaletteColorRole role, float hdrMultiplier = 1f) {
            if (_blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "Emitter", nameof(ColorRole));
            }

            FxValidate.Positive(hdrMultiplier, nameof(hdrMultiplier), _spec.Name, "Emitter");
            _spec.ColorRole = role;
            _spec.HasExplicitColorRole = true;
            _spec.HasExplicitColor = false;
            _spec.HdrMultiplier = Mathf.Max(0.05f, hdrMultiplier);
            return this;
        }

        public EmitterBuilder ColorOverLife(Gradient gradient) {
            _spec.ColorOverLifeGradient = gradient;
            if (gradient != null) {
                _spec.ColorRole = PaletteColorRole.White;
            }

            return this;
        }

        public EmitterBuilder MultiColorPalette(params Color[] colors) {
            if (colors == null || colors.Length == 0) {
                throw new FxStudioBuildException("Emitter MultiColorPalette colors cannot be null or empty.", _spec.Name, "Emitter", nameof(MultiColorPalette));
            }

            for (int i = 0; i < colors.Length; i++) {
                FxValidate.Finite(colors[i], $"colors[{i}]", _spec.Name, "Emitter");
            }

            int keyCount = Mathf.Min(8, colors.Length);
            var colorKeys = new GradientColorKey[keyCount];
            var alphaKeys = new GradientAlphaKey[keyCount];

            for (int i = 0; i < keyCount; i++) {
                int srcIdx = keyCount == colors.Length
                    ? i
                    : Mathf.RoundToInt(i * (colors.Length - 1) / (float)(keyCount - 1));
                Color c = colors[srcIdx];
                float stopTime = (i + 1f) / keyCount;
                colorKeys[i] = new GradientColorKey(new Color(c.r, c.g, c.b, 1f), stopTime);
                alphaKeys[i] = new GradientAlphaKey(Mathf.Clamp01(c.a), stopTime);
            }

            var grad = new Gradient {
                mode = GradientMode.Fixed
            };
            grad.SetKeys(colorKeys, alphaKeys);
            _spec.MultiColorGradient = grad;
            return this;
        }

        public EmitterBuilder MultiColorPalette(Gradient gradient) {
            if (gradient == null) {
                throw new FxStudioBuildException("Emitter MultiColorPalette gradient cannot be null.", _spec.Name, "Emitter", nameof(MultiColorPalette));
            }

            var copy = new Gradient {
                mode = gradient.mode
            };
            copy.SetKeys(gradient.colorKeys, gradient.alphaKeys);
            _spec.MultiColorGradient = copy;
            return this;
        }

        public EmitterBuilder TemperatureRamp(bool enabled = true) {
            if (enabled && _blueprint != null) {
                FxValidate.RequirePalette(_blueprint, _spec.Name, "Emitter", nameof(TemperatureRamp));
            }

            _spec.UseTemperatureRamp = enabled;
            if (enabled && !_spec.HasExplicitColorRole && !_spec.HasExplicitColor) {
                _spec.ColorRole = PaletteColorRole.White;
            }

            return this;
        }

        /// <summary>
        /// Replaces the burst list with a single primary burst. Use <see cref="AddBurst"/> to append multi-beat bursts.
        /// </summary>
        public EmitterBuilder Burst(int count, float timeSeconds = 0f) {
            FxValidate.NonNegative(count, nameof(count), _spec.Name, "Emitter");
            FxValidate.NonNegative(timeSeconds, nameof(timeSeconds), _spec.Name, "Emitter");

            _spec.HasExplicitBursts = true;
            _spec.Bursts ??= new List<EmitterBurstSpec>(4);
            _spec.Bursts.Clear();

            if (count > 0) {
                _spec.Bursts.Add(new EmitterBurstSpec {
                    Count = count,
                    Time = timeSeconds
                });
            }

            SyncBurstSummary();
            return this;
        }

        /// <summary>
        /// Appends an additional burst event for multi-beat emission.
        /// </summary>
        public EmitterBuilder AddBurst(int count, float timeSeconds = 0f) {
            FxValidate.NonNegative(count, nameof(count), _spec.Name, "Emitter");
            FxValidate.NonNegative(timeSeconds, nameof(timeSeconds), _spec.Name, "Emitter");

            if (!_spec.HasExplicitBursts) {
                _spec.HasExplicitBursts = true;
                _spec.Bursts ??= new List<EmitterBurstSpec>(4);
                _spec.Bursts.Clear();

                if (_spec.BurstCount > 0) {
                    _spec.Bursts.Add(new EmitterBurstSpec {
                        Count = _spec.BurstCount,
                        Time = Mathf.Max(0f, _spec.BurstTime)
                    });
                }
            } else {
                _spec.Bursts ??= new List<EmitterBurstSpec>(4);
            }

            if (count > 0) {
                _spec.Bursts.Add(new EmitterBurstSpec {
                    Count = count,
                    Time = timeSeconds
                });
            }

            SyncBurstSummary();
            return this;
        }

        public EmitterBuilder SetBurst(int count, float timeSeconds = 0f) {
            return Burst(count, timeSeconds);
        }

        public EmitterBuilder ClearBursts() {
            _spec.HasExplicitBursts = true;
            _spec.Bursts ??= new List<EmitterBurstSpec>(4);
            _spec.Bursts.Clear();
            _spec.BurstCount = 0;
            _spec.BurstTime = 0f;
            return this;
        }

        private void SyncBurstSummary() {
            if (_spec.Bursts == null || _spec.Bursts.Count == 0) {
                _spec.BurstCount = 0;
                _spec.BurstTime = 0f;
                return;
            }

            int sum = 0;
            float earliest = float.MaxValue;
            for (int i = 0; i < _spec.Bursts.Count; i++) {
                EmitterBurstSpec b = _spec.Bursts[i];
                if (b.Count <= 0) {
                    continue;
                }

                sum += b.Count;
                if (b.Time < earliest) {
                    earliest = b.Time;
                }
            }

            _spec.BurstCount = sum;
            _spec.BurstTime = sum > 0 ? earliest : 0f;
        }

        public EmitterBuilder RateOverTime(float rate) {
            FxValidate.NonNegative(rate, nameof(rate), _spec.Name, "Emitter");
            _spec.RateOverTime = rate;
            return this;
        }

        public EmitterBuilder Delay(float startDelaySeconds) {
            FxValidate.NonNegative(startDelaySeconds, nameof(startDelaySeconds), _spec.Name, "Emitter");
            _spec.StartDelay = startDelaySeconds;
            return this;
        }

        public EmitterBuilder Lifetime(float minSeconds, float maxSeconds) {
            FxValidate.Positive(minSeconds, nameof(minSeconds), _spec.Name, "Emitter");
            FxValidate.Positive(maxSeconds, nameof(maxSeconds), _spec.Name, "Emitter");
            FxValidate.OrderedMinMax(minSeconds, maxSeconds, nameof(minSeconds), nameof(maxSeconds), _spec.Name, "Emitter");
            _spec.LifetimeRange = new Vector2(Mathf.Max(0.02f, minSeconds), Mathf.Max(0.02f, maxSeconds));
            return this;
        }

        public EmitterBuilder Speed(float minSpeed, float maxSpeed) {
            FxValidate.NonNegative(minSpeed, nameof(minSpeed), _spec.Name, "Emitter");
            FxValidate.NonNegative(maxSpeed, nameof(maxSpeed), _spec.Name, "Emitter");
            FxValidate.OrderedMinMax(minSpeed, maxSpeed, nameof(minSpeed), nameof(maxSpeed), _spec.Name, "Emitter");
            _spec.SpeedRange = new Vector2(minSpeed, maxSpeed);
            return this;
        }

        public EmitterBuilder Size(float minSize, float maxSize, float endSizeScale = 1f) {
            FxValidate.Positive(minSize, nameof(minSize), _spec.Name, "Emitter");
            FxValidate.Positive(maxSize, nameof(maxSize), _spec.Name, "Emitter");
            FxValidate.OrderedMinMax(minSize, maxSize, nameof(minSize), nameof(maxSize), _spec.Name, "Emitter");
            FxValidate.NonNegative(endSizeScale, nameof(endSizeScale), _spec.Name, "Emitter");

            _spec.SizeRange = new Vector2(Mathf.Max(0.01f, minSize), Mathf.Max(0.01f, maxSize));
            _spec.EndSizeScale = endSizeScale;
            _spec.HasEndSizeScale = Mathf.Abs(endSizeScale - 1f) > 1e-4f;
            return this;
        }

        public EmitterBuilder SizeCurve(AnimationCurve curve) {
            _spec.SizeOverLifeCurve = curve;
            _spec.HasExplicitSizeCurve = curve != null;
            return this;
        }

        public EmitterBuilder Shape(EmissionShapeKind shape, float radius = 0.5f, float angleOrThickness = 45f) {
            if (!Enum.IsDefined(typeof(EmissionShapeKind), shape)) {
                string valid = string.Join(", ", Enum.GetNames(typeof(EmissionShapeKind)));
                throw new FxStudioBuildException($"Unsupported EmissionShapeKind '{shape}'. Valid options: {valid}.", _spec.Name, "Emitter", nameof(Shape));
            }

            FxValidate.Positive(radius, nameof(radius), _spec.Name, "Emitter");
            FxValidate.NonNegative(angleOrThickness, nameof(angleOrThickness), _spec.Name, "Emitter");

            _spec.EmissionShape = shape;
            _spec.EmissionRadius = Mathf.Max(0.01f, radius);
            if (shape == EmissionShapeKind.Cone) {
                _spec.ConeAngleDegrees = Mathf.Clamp(angleOrThickness, 0f, 90f);
            } else {
                _spec.ShapeRadiusThickness = Mathf.Clamp01(angleOrThickness);
            }

            return this;
        }

        public EmitterBuilder BoxShape(float sizeX, float sizeY, float sizeZ) {
            FxValidate.Positive(sizeX, nameof(sizeX), _spec.Name, "Emitter");
            FxValidate.Positive(sizeY, nameof(sizeY), _spec.Name, "Emitter");
            FxValidate.Positive(sizeZ, nameof(sizeZ), _spec.Name, "Emitter");

            _spec.EmissionShape = EmissionShapeKind.Box;
            _spec.ShapeBoxSize = new Vector3(
                Mathf.Max(0.01f, sizeX),
                Mathf.Max(0.01f, sizeY),
                Mathf.Max(0.01f, sizeZ));
            return this;
        }

        public EmitterBuilder Cone(float emissionRadius, float angleDegrees) {
            FxValidate.Positive(emissionRadius, nameof(emissionRadius), _spec.Name, "Emitter");
            FxValidate.Range(angleDegrees, 0f, 90f, nameof(angleDegrees), _spec.Name, "Emitter");

            _spec.EmissionShape = EmissionShapeKind.Cone;
            _spec.EmissionRadius = Mathf.Max(0.01f, emissionRadius);
            _spec.ConeAngleDegrees = angleDegrees;
            return this;
        }

        public EmitterBuilder Forces(float gravityModifier, float drag = 0f) {
            FxValidate.Finite(gravityModifier, nameof(gravityModifier), _spec.Name, "Emitter");
            FxValidate.NonNegative(drag, nameof(drag), _spec.Name, "Emitter");
            _spec.GravityModifier = gravityModifier;
            _spec.Drag = drag;
            return this;
        }

        public EmitterBuilder Drag(float drag) {
            FxValidate.NonNegative(drag, nameof(drag), _spec.Name, "Emitter");
            _spec.Drag = drag;
            return this;
        }

        public EmitterBuilder Turbulence(float strength, float frequency = 1.5f) {
            FxValidate.NonNegative(strength, nameof(strength), _spec.Name, "Emitter");
            FxValidate.Positive(frequency, nameof(frequency), _spec.Name, "Emitter");
            _spec.TurbulenceStrength = strength;
            _spec.TurbulenceFrequency = Mathf.Max(0.05f, frequency);
            return this;
        }

        public EmitterBuilder Offset(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(Offset), _spec.Name, "Emitter");
            _spec.LocalOffset = v;
            return this;
        }

        public EmitterBuilder RotationEuler(float x, float y, float z) {
            var v = new Vector3(x, y, z);
            FxValidate.Finite(v, nameof(RotationEuler), _spec.Name, "Emitter");
            _spec.LocalRotationEuler = v;
            return this;
        }

        public EmitterBuilder Rotation(float minDeg, float maxDeg, float angularVelMinDeg = 0f, float angularVelMaxDeg = 0f) {
            FxValidate.OrderedMinMax(minDeg, maxDeg, nameof(minDeg), nameof(maxDeg), _spec.Name, "Emitter");
            FxValidate.OrderedMinMax(angularVelMinDeg, angularVelMaxDeg, nameof(angularVelMinDeg), nameof(angularVelMaxDeg), _spec.Name, "Emitter");
            _spec.StartRotationDegRange = new Vector2(minDeg, maxDeg);
            _spec.AngularVelocityDegRange = new Vector2(angularVelMinDeg, angularVelMaxDeg);
            return this;
        }

        public EmitterBuilder Stretch(float velocityScale, float lengthScale) {
            FxValidate.NonNegative(velocityScale, nameof(velocityScale), _spec.Name, "Emitter");
            FxValidate.Positive(lengthScale, nameof(lengthScale), _spec.Name, "Emitter");

            _spec.AlignMode = IsometricAlignMode.VelocityStretched;
            _spec.StretchVelocityScale = Mathf.Clamp(velocityScale, 0f, 1f);
            _spec.StretchLengthScale = Mathf.Clamp(lengthScale, 0.2f, 10f);
            _spec.HasExplicitStretch = true;
            return this;
        }

        public EmitterBuilder ElevationBias(float meters) {
            FxValidate.Finite(meters, nameof(meters), _spec.Name, "Emitter");
            _spec.ElevationBias = meters;
            return this;
        }

        public EmitterBuilder Alpha(float alphaScale) {
            FxValidate.NonNegative(alphaScale, nameof(alphaScale), _spec.Name, "Emitter");
            _spec.AlphaScale = Mathf.Clamp(alphaScale, 0f, 2f);
            return this;
        }

        public EmitterBuilder AlphaCutout(float cutoff = 0.15f) {
            FxValidate.Range(cutoff, 0f, 0.95f, nameof(cutoff), _spec.Name, "Emitter");
            _spec.AlphaCutoff = cutoff;
            return this;
        }

        public EmitterBuilder ShaderTuning(float softness, float depthFade = 0.25f, float noiseScale = 3.5f, float scrollSpeed = 0.8f, float erosion = 0.3f) {
            FxValidate.Positive(softness, nameof(softness), _spec.Name, "Emitter");
            FxValidate.NonNegative(depthFade, nameof(depthFade), _spec.Name, "Emitter");
            FxValidate.Positive(noiseScale, nameof(noiseScale), _spec.Name, "Emitter");
            FxValidate.Finite(scrollSpeed, nameof(scrollSpeed), _spec.Name, "Emitter");
            FxValidate.Range(erosion, 0f, 1f, nameof(erosion), _spec.Name, "Emitter");

            _spec.Softness = Mathf.Clamp(softness, 0.05f, 4f);
            _spec.DepthFadeDistance = Mathf.Clamp(depthFade, 0f, 2f);
            _spec.NoiseScale = Mathf.Max(0.1f, noiseScale);
            _spec.ScrollSpeed = scrollSpeed;
            _spec.ErosionAmount = erosion;
            return this;
        }

        public EmitterBuilder Flowmap(float strength, float speed = 1.0f) {
            FxValidate.NonNegative(strength, nameof(strength), _spec.Name, "Emitter");
            FxValidate.Finite(speed, nameof(speed), _spec.Name, "Emitter");
            _spec.FlowStrength = Mathf.Clamp(strength, 0f, 0.5f);
            _spec.FlowSpeed = speed;
            return this;
        }

        public EmitterBuilder DarkCoreContrast(float contrast = 0.5f) {
            FxValidate.Range(contrast, 0f, 1f, nameof(contrast), _spec.Name, "Emitter");
            _spec.DarkCoreContrast = contrast;
            return this;
        }

        public EmitterBuilder FloorBounce(
            bool enabled,
            float bounce = 0.35f,
            float dampen = 0.25f,
            float angularDampen = 0.65f,
            float floorRadiusScale = 0.35f) {
            FxValidate.Range(bounce, 0f, 1f, nameof(bounce), _spec.Name, "Emitter");
            FxValidate.Range(dampen, 0f, 1f, nameof(dampen), _spec.Name, "Emitter");
            FxValidate.Range(angularDampen, 0f, 1f, nameof(angularDampen), _spec.Name, "Emitter");
            FxValidate.NonNegative(floorRadiusScale, nameof(floorRadiusScale), _spec.Name, "Emitter");

            _spec.FloorBounce = enabled;
            _spec.BounceFactor = bounce;
            _spec.DampenFactor = dampen;
            _spec.AngularDampenFactor = angularDampen;
            _spec.FloorRadiusScale = floorRadiusScale;
            return this;
        }

        public EmitterBuilder AllowSubGround(bool allow = true) {
            _spec.AllowSubGround = allow;
            return this;
        }

        public EmitterBuilder Orbit(float angularVelocityY) {
            FxValidate.Finite(angularVelocityY, nameof(angularVelocityY), _spec.Name, "Emitter");
            _spec.OrbitEnabled = true;
            _spec.OrbitVelocityY = angularVelocityY;
            return this;
        }

        public EmitterBuilder Orbit(float orbitalY, float radialSpeed, float orbitalX = 0f, float orbitalZ = 0f) {
            FxValidate.Finite(orbitalY, nameof(orbitalY), _spec.Name, "Emitter");
            FxValidate.Finite(radialSpeed, nameof(radialSpeed), _spec.Name, "Emitter");
            FxValidate.Finite(orbitalX, nameof(orbitalX), _spec.Name, "Emitter");
            FxValidate.Finite(orbitalZ, nameof(orbitalZ), _spec.Name, "Emitter");

            _spec.OrbitEnabled = true;
            _spec.OrbitVelocityY = orbitalY;
            _spec.RadialVelocity = radialSpeed;
            _spec.OrbitVelocityX = orbitalX;
            _spec.OrbitVelocityZ = orbitalZ;
            return this;
        }

        public EmitterBuilder ChargeOrbitBoost(float extraOrbitalY) {
            FxValidate.Finite(extraOrbitalY, nameof(extraOrbitalY), _spec.Name, "Emitter");
            _spec.ChargeOrbitBoost = extraOrbitalY;
            return this;
        }

        public EmitterBuilder ChargeReactivity(float hdrBoost = 0f) {
            FxValidate.Finite(hdrBoost, nameof(hdrBoost), _spec.Name, "Emitter");
            _spec.ChargeHdrBoost = Mathf.Clamp(hdrBoost, -0.8f, 4.0f);
            return this;
        }

        public EmitterBuilder InheritMotionVelocity(float factor = 1f) {
            FxValidate.Finite(factor, nameof(factor), _spec.Name, "Emitter");
            _spec.InheritMotionVelocityFactor = Mathf.Clamp(factor, -4f, 4f);
            return this;
        }

        public EmitterBuilder ZWrite(bool enabled = true) {
            _spec.ZWriteOverride = enabled;
            return this;
        }

        public EmitterBuilder MaxParticles(int count) {
            FxValidate.Range(count, 1, 8192, nameof(count), _spec.Name, "Emitter");
            _spec.MaxParticles = count;
            return this;
        }
    }
}
