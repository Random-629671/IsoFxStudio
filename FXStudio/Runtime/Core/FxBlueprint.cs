using System;
using System.Collections.Generic;
using FxStudio.Builders;
using FxStudio.Shapes;
using UnityEngine;

namespace FxStudio.Core {
    public sealed partial class FxBlueprint {
        private const int MaxUnityGradientColorKeys = 8;

        private readonly List<MotionSpec> _motions = new List<MotionSpec>(4);
        private readonly List<EmitterSpec> _emitters = new List<EmitterSpec>(8);
        private readonly List<GroundDecalSpec> _decals = new List<GroundDecalSpec>(4);
        private readonly List<SlashSpec> _slashes = new List<SlashSpec>(2);
        private readonly List<TrailSpec> _trails = new List<TrailSpec>(2);
        private readonly List<RibbonTrailSpec> _ribbonTrails = new List<RibbonTrailSpec>(2);
        private readonly List<LightSpec> _lights = new List<LightSpec>(2);
        private readonly List<ShieldSpec> _shields = new List<ShieldSpec>(2);
        private readonly List<BeamSpec> _beams = new List<BeamSpec>(2);
        private readonly List<Mesh3DSpec> _meshes3D = new List<Mesh3DSpec>(4);
        private readonly List<TrackArraySpec> _meshArrays = new List<TrackArraySpec>(4);
        private readonly List<BoundMeshShellSpec> _boundMeshShells = new List<BoundMeshShellSpec>(2);
        private readonly List<GpuFieldSpec> _gpuFields = new List<GpuFieldSpec>(4);
        private readonly List<ActCueSpec> _actCues = new List<ActCueSpec>(2);
        private readonly List<FxEventCueSpec> _eventCues = new List<FxEventCueSpec>(4);
        private readonly List<FxAudioCueSpec> _audioCues = new List<FxAudioCueSpec>(4);
        private readonly List<ActorStatusTintSpec> _actorStatusTints = new List<ActorStatusTintSpec>(2);
        private readonly List<CustomShape2DSpec> _customShapes2D = new List<CustomShape2DSpec>(4);
        private readonly Dictionary<string, CustomShape2DSpec> _customShapes2DByName =
            new Dictionary<string, CustomShape2DSpec>(4, StringComparer.Ordinal);
        private readonly List<CustomMesh3DSpec> _customMeshes3D = new List<CustomMesh3DSpec>(4);
        private readonly Dictionary<string, CustomMesh3DSpec> _customMeshes3DByName =
            new Dictionary<string, CustomMesh3DSpec>(4, StringComparer.Ordinal);
        private readonly List<FxChannelCurveSpec> _channelCurves = new List<FxChannelCurveSpec>(2);
        private readonly List<FxBloomTrackSpec> _bloomTracks = new List<FxBloomTrackSpec>(2);
        private readonly List<FxUniformBindingSpec> _uniformBindings = new List<FxUniformBindingSpec>(4);
        private readonly List<string> _buildValidationWarnings = new List<string>(4);
        private FxChargeDecaySpec _chargeDecay;

        public FxMeta Meta { get; }
        public FxExecutionMode ExecutionMode { get; }
        public bool HasPalette { get; private set; }
        public FxPalette Palette { get; private set; }
        public float Scale { get; }
        public string OwnerDefinitionTypeName { get; }
        public float ChargeBloomIntensityBoost { get; private set; }
        public float ChargeBloomThresholdDrop { get; private set; }
        public FxChargeDecaySpec ChargeDecay => _chargeDecay;

        public IReadOnlyList<MotionSpec> Motions => _motions;
        public IReadOnlyList<EmitterSpec> Emitters => _emitters;
        public IReadOnlyList<GroundDecalSpec> Decals => _decals;
        public IReadOnlyList<SlashSpec> Slashes => _slashes;
        public IReadOnlyList<TrailSpec> Trails => _trails;
        public IReadOnlyList<RibbonTrailSpec> RibbonTrails => _ribbonTrails;
        public IReadOnlyList<LightSpec> Lights => _lights;
        public IReadOnlyList<ShieldSpec> Shields => _shields;
        public IReadOnlyList<BeamSpec> Beams => _beams;
        public IReadOnlyList<Mesh3DSpec> Meshes3D => _meshes3D;
        public IReadOnlyList<TrackArraySpec> MeshArrays => _meshArrays;
        public IReadOnlyList<BoundMeshShellSpec> BoundMeshShells => _boundMeshShells;
        public IReadOnlyList<GpuFieldSpec> GpuFields => _gpuFields;
        public IReadOnlyList<ActCueSpec> ActCues => _actCues;
        public IReadOnlyList<FxEventCueSpec> EventCues => _eventCues;
        public IReadOnlyList<FxAudioCueSpec> AudioCues => _audioCues;
        public IReadOnlyList<ActorStatusTintSpec> ActorStatusTints => _actorStatusTints;
        public IReadOnlyList<CustomShape2DSpec> CustomShapes2D => _customShapes2D;
        public IReadOnlyList<CustomMesh3DSpec> CustomMeshes3D => _customMeshes3D;
        public IReadOnlyList<FxChannelCurveSpec> ChannelCurves => _channelCurves;
        public IReadOnlyList<FxBloomTrackSpec> BloomTracks => _bloomTracks;
        public IReadOnlyList<FxUniformBindingSpec> UniformBindings => _uniformBindings;
        public IReadOnlyList<string> BuildValidationWarnings => _buildValidationWarnings;

        public FxBlueprint(
            FxMeta meta,
            FxExecutionMode executionMode,
            FxPalette? palette = null,
            float scale = 1f,
            string ownerDefinitionTypeName = null) {
            FxValidate.Positive(scale, nameof(scale), meta.Id, "FxBlueprint");

            Meta = meta;
            ExecutionMode = executionMode;
            HasPalette = palette.HasValue;
            Palette = palette ?? FxContext.NeutralPalette;
            Scale = scale;
            OwnerDefinitionTypeName = ownerDefinitionTypeName ?? string.Empty;
        }

        public void SetPalette(FxPalette? palette) {
            HasPalette = palette.HasValue;
            Palette = palette ?? FxContext.NeutralPalette;
        }

        public FxBlueprint DefineShape2D(string name, int resolution, Action<FxShape2DBuilder> configure) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("DefineShape2D name cannot be null or empty.");
            }

            if (configure == null) {
                throw new FxStudioBuildException($"DefineShape2D '{name}' configure callback cannot be null.");
            }

            EnsureUniqueCustomShape2DName(name);
            CustomShape2DSpec.ValidateResolution(resolution, name);
            ValidateHighResShapeTier(name, resolution);

            var builder = new FxShape2DBuilder();
            configure(builder);
            CustomShape2DFrameSpec frame = builder.BuildFrame(name);
            var frames = new List<CustomShape2DFrameSpec>(1) { frame };
            var spec = new CustomShape2DSpec(name, resolution, 1, 1, frames);

            _customShapes2D.Add(spec);
            _customShapes2DByName[name] = spec;
            return this;
        }

        public FxBlueprint DefineFlipbook2D(
            string name,
            int frameResolution,
            int cols,
            int rows,
            Action<FxShape2DBuilder, int, int> configure) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("DefineFlipbook2D name cannot be null or empty.");
            }

            if (configure == null) {
                throw new FxStudioBuildException($"DefineFlipbook2D '{name}' configure callback cannot be null.");
            }

            if (cols < 1 || rows < 1 || (cols == 1 && rows == 1)) {
                throw new FxStudioBuildException(
                    $"DefineFlipbook2D '{name}' requires cols >= 1, rows >= 1 and total frames > 1, got {cols}x{rows}.");
            }

            EnsureUniqueCustomShape2DName(name);
            CustomShape2DSpec.ValidateResolution(frameResolution, name);
            ValidateHighResShapeTier(name, frameResolution);

            int totalFrames = cols * rows;
            var frames = new List<CustomShape2DFrameSpec>(totalFrames);
            for (int f = 0; f < totalFrames; f++) {
                var builder = new FxShape2DBuilder();
                configure(builder, f, totalFrames);
                frames.Add(builder.BuildFrame($"{name}[{f}]"));
            }

            var spec = new CustomShape2DSpec(name, frameResolution, cols, rows, frames);
            _customShapes2D.Add(spec);
            _customShapes2DByName[name] = spec;
            return this;
        }

        public FxBlueprint DefineRamp2D(
            string name,
            Gradient gradient,
            int width = 256,
            int height = 4) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("DefineRamp2D name cannot be null or empty.");
            }

            EnsureUniqueCustomShape2DName(name);
            CustomShape2DSpec.ValidateRampDimensions(width, height, name);
            ValidateHighResShapeTier(name, Mathf.Max(width, height));

            Color32[] pixels = FxRamp2DBuilder.BuildPixelsFromGradient(name, gradient, width, height);
            CustomShape2DSpec spec = CustomShape2DSpec.CreateRamp(name, width, height, pixels);
            _customShapes2D.Add(spec);
            _customShapes2DByName[name] = spec;
            return this;
        }

        public FxBlueprint DefineRamp2D(
            string name,
            IReadOnlyList<Gradient> rowGradients,
            int width = 256,
            int height = 64) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("DefineRamp2D name cannot be null or empty.");
            }

            EnsureUniqueCustomShape2DName(name);
            CustomShape2DSpec.ValidateRampDimensions(width, height, name);
            ValidateHighResShapeTier(name, Mathf.Max(width, height));

            Color32[] pixels = FxRamp2DBuilder.BuildPixelsFromRowGradients(name, width, height, rowGradients);
            CustomShape2DSpec spec = CustomShape2DSpec.CreateRamp(name, width, height, pixels);
            _customShapes2D.Add(spec);
            _customShapes2DByName[name] = spec;
            return this;
        }

        public FxBlueprint DefineRamp2D(
            string name,
            int width,
            int height,
            Func<float, float, Color> evaluateRgba) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("DefineRamp2D name cannot be null or empty.");
            }

            EnsureUniqueCustomShape2DName(name);
            CustomShape2DSpec.ValidateRampDimensions(width, height, name);
            ValidateHighResShapeTier(name, Mathf.Max(width, height));

            Color32[] pixels = FxRamp2DBuilder.BuildPixelsFromFunc(name, width, height, evaluateRgba);
            CustomShape2DSpec spec = CustomShape2DSpec.CreateRamp(name, width, height, pixels);
            _customShapes2D.Add(spec);
            _customShapes2DByName[name] = spec;
            return this;
        }

        public FxBlueprint DefineRamp2D(
            string name,
            int width,
            int height,
            Action<FxRamp2DBuilder> configure) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("DefineRamp2D name cannot be null or empty.");
            }

            if (configure == null) {
                throw new FxStudioBuildException($"DefineRamp2D '{name}' configure callback cannot be null.");
            }

            EnsureUniqueCustomShape2DName(name);
            CustomShape2DSpec.ValidateRampDimensions(width, height, name);
            ValidateHighResShapeTier(name, Mathf.Max(width, height));

            var builder = new FxRamp2DBuilder();
            configure(builder);
            Color32[] pixels = builder.BuildPixels(name, width, height);
            CustomShape2DSpec spec = CustomShape2DSpec.CreateRamp(name, width, height, pixels);
            _customShapes2D.Add(spec);
            _customShapes2DByName[name] = spec;
            return this;
        }

        public void RegisterCustomShape2D(CustomShape2DSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("CustomShape2DSpec cannot be null.");
            }

            EnsureUniqueCustomShape2DName(spec.Name);
            _customShapes2D.Add(spec);
            _customShapes2DByName[spec.Name] = spec;
        }

        public bool TryGetCustomShape2D(string name, out CustomShape2DSpec spec) {
            if (string.IsNullOrEmpty(name)) {
                spec = null;
                return false;
            }

            return _customShapes2DByName.TryGetValue(name, out spec);
        }

        public FxBlueprint DefineMesh3D(string name, Action<FxCustomMesh3DBuilder> configure) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("DefineMesh3D name cannot be null or empty.");
            }

            if (configure == null) {
                throw new FxStudioBuildException($"DefineMesh3D '{name}' configure callback cannot be null.");
            }

            EnsureUniqueCustomMesh3DName(name);

            var builder = new FxCustomMesh3DBuilder(OwnerDefinitionTypeName);
            configure(builder);
            CustomMesh3DSpec spec = builder.BuildSpec(name);
            ValidateRawMeshBudget(spec);

            _customMeshes3D.Add(spec);
            _customMeshes3DByName[name] = spec;
            return this;
        }

        public void RegisterCustomMesh3D(CustomMesh3DSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("CustomMesh3DSpec cannot be null.");
            }

            EnsureUniqueCustomMesh3DName(spec.Name);
            ValidateRawMeshBudget(spec);
            _customMeshes3D.Add(spec);
            _customMeshes3DByName[spec.Name] = spec;
        }

        public bool TryGetCustomMesh3D(string name, out CustomMesh3DSpec spec) {
            if (string.IsNullOrEmpty(name)) {
                spec = null;
                return false;
            }

            return _customMeshes3DByName.TryGetValue(name, out spec);
        }

        public MotionRigBuilder AddMotionRig(string name) {
            var spec = MotionSpec.CreateDefault(name, Meta);
            for (int i = 0; i < _motions.Count; i++) {
                if (string.Equals(_motions[i].Name, spec.Name, StringComparison.Ordinal)) {
                    throw new FxStudioBuildException($"Duplicate MotionRig name '{spec.Name}' in FX '{Meta.Id}'.");
                }
            }

            _motions.Add(spec);
            return new MotionRigBuilder(spec);
        }

        public EmitterBuilder AddEmitter(string name) {
            var spec = EmitterSpec.CreateDefault(name, Meta);
            _emitters.Add(spec);
            return new EmitterBuilder(spec, this);
        }

        public EmitterBuilder AddEmitterBurst(string name, int count, float time = 0f) {
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "Emitter");
            FxValidate.Positive(count, nameof(count), name, "Emitter");
            FxValidate.NonNegative(time, nameof(time), name, "Emitter");
            EnsureUniqueTrackName(name, "Emitter");

            var spec = EmitterSpec.CreateDefault(name, Meta);
            spec.HasExplicitBursts = true;
            spec.Bursts = new List<EmitterBurstSpec>(1) {
                new EmitterBurstSpec {
                    Count = count,
                    Time = time
                }
            };
            if (count > spec.MaxParticles) {
                spec.MaxParticles = count;
            }

            _emitters.Add(spec);
            return new EmitterBuilder(spec, this);
        }

        public GroundDecalBuilder AddGroundDecal(string name, DecalShape shape) {
            if (!Enum.IsDefined(typeof(DecalShape), shape)) {
                string validShapes = string.Join(", ", Enum.GetNames(typeof(DecalShape)));
                throw new FxStudioBuildException($"Unsupported DecalShape '{shape}'. Valid options: {validShapes}.");
            }

            var spec = GroundDecalSpec.CreateDefault(name, shape, Meta);
            _decals.Add(spec);
            return new GroundDecalBuilder(spec, this);
        }

        public GroundDecalBuilder AddGroundRing(
            string name,
            Vector3 centerOffset,
            float radius,
            float startDeg,
            float sweepDeg,
            Vector3 localRotation,
            float thickness = 0.08f,
            int segments = 64) {
            var spec = GroundDecalSpec.CreateDefault(name, DecalShape.CircleRing, Meta);
            _decals.Add(spec);
            return new GroundDecalBuilder(spec, this).Ring(centerOffset, radius, startDeg, sweepDeg, localRotation, thickness, segments);
        }

        public SlashMeshBuilder AddSlashArc(string name) {
            var spec = SlashSpec.CreateDefault(name, Meta);
            _slashes.Add(spec);
            return new SlashMeshBuilder(spec, this);
        }

        public SlashMeshBuilder AddSlashArc(string name, SlashSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("SlashSpec cannot be null.");
            }

            spec.Name = string.IsNullOrWhiteSpace(name) ? spec.Name : name;
            if (string.IsNullOrWhiteSpace(spec.Name)) {
                throw new FxStudioBuildException("SlashArc name cannot be null or empty.");
            }

            _slashes.Add(spec);
            return new SlashMeshBuilder(spec, this);
        }

        public SlashMeshBuilder AddRingArc(
            string name,
            Vector3 centerOffset,
            float radius,
            float startDeg,
            float sweepDeg,
            Vector3 localRotation,
            float ringWidth = 0.25f,
            int segments = 32) {
            var spec = SlashSpec.CreateDefault(name, Meta);
            _slashes.Add(spec);
            return new SlashMeshBuilder(spec, this).Ring(centerOffset, radius, startDeg, sweepDeg, localRotation, ringWidth, segments);
        }

        public TrailBuilder AddTrail(string name) {
            var spec = TrailSpec.CreateDefault(name, Meta);
            _trails.Add(spec);
            return new TrailBuilder(spec, this);
        }

        public TrailBuilder AddTrail(string name, TrailSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("TrailSpec cannot be null.");
            }

            spec.Name = string.IsNullOrWhiteSpace(name) ? spec.Name : name;
            if (string.IsNullOrWhiteSpace(spec.Name)) {
                throw new FxStudioBuildException("Trail name cannot be null or empty.");
            }

            _trails.Add(spec);
            return new TrailBuilder(spec, this);
        }

        public RibbonTrailBuilder AddRibbonTrail(string name) {
            var spec = RibbonTrailSpec.CreateDefault(name, Meta);
            _ribbonTrails.Add(spec);
            return new RibbonTrailBuilder(spec, this);
        }

        public RibbonTrailBuilder AddRibbonTrail(string name, RibbonTrailSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("RibbonTrailSpec cannot be null.");
            }

            spec.Name = string.IsNullOrWhiteSpace(name) ? spec.Name : name;
            if (string.IsNullOrWhiteSpace(spec.Name)) {
                throw new FxStudioBuildException("RibbonTrail name cannot be null or empty.");
            }

            _ribbonTrails.Add(spec);
            return new RibbonTrailBuilder(spec, this);
        }

        public LightBuilder AddPulseLight(string name) {
            var spec = LightSpec.CreateDefault(name, Meta);
            _lights.Add(spec);
            return new LightBuilder(spec);
        }

        public LightBuilder AddPulseLight(string name, LightSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("LightSpec cannot be null.");
            }

            spec.Name = string.IsNullOrWhiteSpace(name) ? spec.Name : name;
            if (string.IsNullOrWhiteSpace(spec.Name)) {
                throw new FxStudioBuildException("Light name cannot be null or empty.");
            }

            _lights.Add(spec);
            return new LightBuilder(spec);
        }

        public ShieldBuilder AddShieldSphere(string name) {
            var spec = ShieldSpec.CreateDefault(name, Meta);
            _shields.Add(spec);
            return new ShieldBuilder(spec, this);
        }

        public BeamBuilder AddBeam(string name) {
            var spec = BeamSpec.CreateDefault(name, Meta);
            _beams.Add(spec);
            return new BeamBuilder(spec, this);
        }

        public Mesh3DBuilder AddMesh3D(string name) {
            var spec = Mesh3DSpec.CreateCustom(name, Meta);
            _meshes3D.Add(spec);
            return new Mesh3DBuilder(spec, this);
        }

        public Mesh3DBuilder AddCustomMesh3D(string name, string customMeshName) {
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "Mesh3D");
            FxValidate.NotNullOrWhiteSpace(customMeshName, nameof(customMeshName), name, "Mesh3D");
            EnsureUniqueTrackName(name, "Mesh3D");

            var spec = Mesh3DSpec.CreateCustom(name, Meta);
            spec.CustomMesh3DName = customMeshName;
            spec.RequireCustomMesh3D = true;
            _meshes3D.Add(spec);
            return new Mesh3DBuilder(spec, this);
        }

        public Mesh3DBuilder AddMesh3D(string name, Mesh3DShape shape) {
            if (!Enum.IsDefined(typeof(Mesh3DShape), shape)) {
                string validShapes = string.Join(", ", Enum.GetNames(typeof(Mesh3DShape)));
                throw new FxStudioBuildException($"Unsupported Mesh3DShape '{shape}'. Valid options: {validShapes}.");
            }

            var spec = Mesh3DSpec.CreateDefault(name, shape, Meta);
            _meshes3D.Add(spec);
            return new Mesh3DBuilder(spec, this);
        }

        public MeshArrayBuilder AddMeshArray(string name, int count = 1) {
            var spec = TrackArraySpec.CreateDefault(name, count, Meta, requireCustomMesh: true);
            _meshArrays.Add(spec);
            return new MeshArrayBuilder(spec, this);
        }

        public MeshArrayBuilder AddCustomMeshArray(string name, string customMeshName, int count) {
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "MeshArray");
            FxValidate.NotNullOrWhiteSpace(customMeshName, nameof(customMeshName), name, "MeshArray");
            FxValidate.Range(count, 1, TrackArraySpec.MaxInstanceCount, nameof(count), name, "MeshArray");
            EnsureUniqueTrackName(name, "MeshArray");

            var spec = TrackArraySpec.CreateDefault(name, count, Meta, requireCustomMesh: true);
            spec.CustomMesh3DName = customMeshName;
            spec.RequireCustomMesh3D = true;
            _meshArrays.Add(spec);
            return new MeshArrayBuilder(spec, this);
        }

        public MeshArrayBuilder AddMeshArray(string name, Mesh3DShape shape, int count = 1) {
            if (!Enum.IsDefined(typeof(Mesh3DShape), shape)) {
                string validShapes = string.Join(", ", Enum.GetNames(typeof(Mesh3DShape)));
                throw new FxStudioBuildException($"Unsupported Mesh3DShape '{shape}'. Valid options: {validShapes}.");
            }

            var spec = TrackArraySpec.CreateDefault(name, count, Meta, requireCustomMesh: false);
            spec.Shape = shape;

            if (shape == Mesh3DShape.PlanarDisc || shape == Mesh3DShape.BillboardQuad) {
                spec.ErosionAmount = 0f;
                spec.DepthFadeDistance = 0f;
            }

            _meshArrays.Add(spec);
            return new MeshArrayBuilder(spec, this);
        }

        public MeshArrayBuilder AddMeshArray(string name, TrackArraySpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("TrackArraySpec cannot be null.");
            }

            spec.Name = string.IsNullOrWhiteSpace(spec.Name) ? name : (string.IsNullOrWhiteSpace(name) ? spec.Name : name);
            if (string.IsNullOrWhiteSpace(spec.Name)) {
                throw new FxStudioBuildException("MeshArray name cannot be null or empty.");
            }

            _meshArrays.Add(spec);
            return new MeshArrayBuilder(spec, this);
        }

        public BoundMeshShellBuilder AddBoundMeshShell(string name) {
            var spec = BoundMeshShellSpec.CreateDefault(name, Meta);
            _boundMeshShells.Add(spec);
            return new BoundMeshShellBuilder(spec, this);
        }

        public GpuFieldBuilder AddGpuField(string name, int count = 512) {
            var spec = GpuFieldSpec.CreateDefault(name, count, Meta);
            _gpuFields.Add(spec);
            return new GpuFieldBuilder(spec, this);
        }

        public GpuFieldBuilder AddGpuField(string name, int count, Func<int, GpuFieldParticleSample> sampler) {
            FxValidate.NotNullOrWhiteSpace(name, nameof(name), name, "GpuField");
            FxValidate.Range(count, 1, GpuFieldSpec.MaxParticleCount, nameof(count), name, "GpuField");
            if (sampler == null) {
                throw new FxStudioBuildException(
                    $"[GpuField '{name}'] sampler cannot be null. Fix: pass a deterministic Func<int, GpuFieldParticleSample>.");
            }

            EnsureUniqueTrackName(name, "GpuField");

            var spec = GpuFieldSpec.CreateDefault(name, count, Meta);
            spec.FillMode = GpuFieldFillMode.Custom;
            spec.CustomSampler = sampler;
            _gpuFields.Add(spec);
            return new GpuFieldBuilder(spec, this);
        }

        public GpuFieldBuilder AddGpuField(string name, GpuFieldSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("GpuFieldSpec cannot be null.");
            }

            spec.Name = string.IsNullOrWhiteSpace(name) ? spec.Name : name;
            if (string.IsNullOrWhiteSpace(spec.Name)) {
                throw new FxStudioBuildException("GpuField name cannot be null or empty.");
            }

            _gpuFields.Add(spec);
            return new GpuFieldBuilder(spec, this);
        }

        public ActCueBuilder AddActCue(ActPreset preset) {
            var spec = ActCueSpec.CreatePreset(preset, Meta);
            _actCues.Add(spec);
            return new ActCueBuilder(spec);
        }

        public ActCueBuilder AddActCue(ActCueSpec spec) {
            if (spec == null) {
                throw new FxStudioBuildException("ActCueSpec cannot be null.");
            }

            _actCues.Add(spec);
            return new ActCueBuilder(spec);
        }

        public FxBlueprint AddEventCue(float timestamp, string tag) {
            if (float.IsNaN(timestamp) || float.IsInfinity(timestamp) || timestamp < 0f) {
                throw new FxStudioBuildException($"AddEventCue timestamp must be finite and >= 0, got {timestamp}.");
            }

            if (string.IsNullOrWhiteSpace(tag)) {
                throw new FxStudioBuildException("AddEventCue tag cannot be null or empty.");
            }

            _eventCues.Add(new FxEventCueSpec {
                Timestamp = timestamp,
                Tag = tag
            });
            return this;
        }

        public FxBlueprint AddAudioCue(
            float timeSec,
            FxSfxCategory sfxCategory,
            float pitch = 1.0f,
            float volume = 1.0f) {
            if (!Enum.IsDefined(typeof(FxSfxCategory), sfxCategory)) {
                throw new FxStudioBuildException($"Unsupported FxSfxCategory '{sfxCategory}' in AddAudioCue.");
            }

            return AddAudioCue(timeSec, sfxCategory.ToString(), pitch, volume);
        }

        public FxBlueprint AddAudioCue(
            float timeSec,
            string sfxCategory,
            float pitch = 1.0f,
            float volume = 1.0f) {
            if (float.IsNaN(timeSec) || float.IsInfinity(timeSec) || timeSec < 0f) {
                throw new FxStudioBuildException($"AddAudioCue timeSec must be finite and >= 0, got {timeSec}.");
            }

            if (string.IsNullOrWhiteSpace(sfxCategory)) {
                throw new FxStudioBuildException("AddAudioCue sfxCategory cannot be null or empty.");
            }

            if (float.IsNaN(pitch) || float.IsInfinity(pitch) || pitch <= 0f) {
                throw new FxStudioBuildException($"AddAudioCue pitch must be finite and > 0, got {pitch}.");
            }

            if (float.IsNaN(volume) || float.IsInfinity(volume) || volume < 0f) {
                throw new FxStudioBuildException($"AddAudioCue volume must be finite and >= 0, got {volume}.");
            }

            _audioCues.Add(new FxAudioCueSpec {
                TimeSeconds = timeSec,
                SfxCategory = sfxCategory.Trim(),
                Pitch = Mathf.Clamp(pitch, 0.25f, 4.0f),
                Volume = Mathf.Clamp(volume, 0f, 1.5f)
            });
            return this;
        }

        public FxBlueprint AddActorStatusTint(
            FxTrackSocket target,
            Color tint,
            float startTime,
            float duration,
            string mode = "tint",
            float intensity = 1.0f) {
            if (!Enum.IsDefined(typeof(FxTrackSocket), target)) {
                throw new FxStudioBuildException($"Unsupported FxTrackSocket '{target}' in AddActorStatusTint.");
            }

            if (float.IsNaN(startTime) || float.IsInfinity(startTime) || startTime < 0f) {
                throw new FxStudioBuildException($"AddActorStatusTint startTime must be finite and >= 0, got {startTime}.");
            }

            if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0f) {
                throw new FxStudioBuildException($"AddActorStatusTint duration must be finite and > 0, got {duration}.");
            }

            if (float.IsNaN(intensity) || float.IsInfinity(intensity) || intensity <= 0f) {
                throw new FxStudioBuildException($"AddActorStatusTint intensity must be finite and > 0, got {intensity}.");
            }

            if (float.IsNaN(tint.r) || float.IsInfinity(tint.r) ||
                float.IsNaN(tint.g) || float.IsInfinity(tint.g) ||
                float.IsNaN(tint.b) || float.IsInfinity(tint.b) ||
                float.IsNaN(tint.a) || float.IsInfinity(tint.a)) {
                throw new FxStudioBuildException("AddActorStatusTint tint color components must be finite.");
            }

            string resolvedMode = string.IsNullOrWhiteSpace(mode) ? "tint" : mode.Trim();
            _actorStatusTints.Add(new ActorStatusTintSpec {
                TargetSocket = target,
                Role = ActorStatusTintSpec.ResolveRole(target),
                TintColor = tint,
                StartTime = startTime,
                Duration = duration,
                Mode = resolvedMode,
                Intensity = Mathf.Clamp(intensity, 0.05f, 3.0f)
            });
            return this;
        }

        public FxBlueprint SetChannelCurve(
            FxChannelId channel,
            AnimationCurve curve,
            float startTime = 0f,
            float duration = 0f,
            bool additive = false) {
            if (!Enum.IsDefined(typeof(FxChannelId), channel)) {
                throw new FxStudioBuildException($"Unsupported FxChannelId '{channel}'.");
            }

            if (curve == null) {
                throw new FxStudioBuildException("SetChannelCurve curve cannot be null.");
            }

            if (float.IsNaN(startTime) || float.IsInfinity(startTime) || startTime < 0f ||
                float.IsNaN(duration) || float.IsInfinity(duration) || duration < 0f) {
                throw new FxStudioBuildException("SetChannelCurve startTime and duration must be finite and >= 0.");
            }

            _channelCurves.Add(new FxChannelCurveSpec {
                Channel = channel,
                Curve = curve,
                StartTime = startTime,
                Duration = duration,
                Additive = additive
            });
            return this;
        }

        public FxBlueprint SetChargeDecayAfter(
            float decayStartTime,
            float decayDuration = 0.5f,
            AnimationCurve decayCurve = null) {
            if (float.IsNaN(decayStartTime) || float.IsInfinity(decayStartTime) || decayStartTime < 0f ||
                float.IsNaN(decayDuration) || float.IsInfinity(decayDuration) || decayDuration <= 0f) {
                throw new FxStudioBuildException("SetChargeDecayAfter timing parameters must be finite with decayStartTime >= 0 and decayDuration > 0.");
            }

            _chargeDecay = new FxChargeDecaySpec {
                Enabled = true,
                DecayStartTime = decayStartTime,
                DecayDuration = decayDuration,
                DecayCurve = decayCurve
            };
            return this;
        }

        public FxBlueprint AddBloomBoostCurve(
            AnimationCurve intensityBoostCurve,
            float startTime = 0f,
            float duration = 0f,
            float thresholdDrop = 0f) {
            if (intensityBoostCurve == null) {
                throw new FxStudioBuildException("AddBloomBoostCurve intensityBoostCurve cannot be null.");
            }

            if (float.IsNaN(startTime) || float.IsInfinity(startTime) || startTime < 0f ||
                float.IsNaN(duration) || float.IsInfinity(duration) || duration < 0f ||
                float.IsNaN(thresholdDrop) || float.IsInfinity(thresholdDrop)) {
                throw new FxStudioBuildException("AddBloomBoostCurve parameters must be finite.");
            }

            _bloomTracks.Add(new FxBloomTrackSpec {
                IntensityBoostCurve = intensityBoostCurve,
                StartTime = startTime,
                Duration = duration,
                ThresholdDrop = Mathf.Clamp(thresholdDrop, 0f, 0.75f)
            });
            return this;
        }

        public FxBlueprint BindChargeToBloom(float maxIntensityBoost, float maxThresholdDrop = 0.12f) {
            if (float.IsNaN(maxIntensityBoost) || float.IsInfinity(maxIntensityBoost) ||
                float.IsNaN(maxThresholdDrop) || float.IsInfinity(maxThresholdDrop)) {
                throw new FxStudioBuildException("BindChargeToBloom parameters must be finite.");
            }

            ChargeBloomIntensityBoost = Mathf.Clamp(maxIntensityBoost, 0f, 3.0f);
            ChargeBloomThresholdDrop = Mathf.Clamp(maxThresholdDrop, 0f, 0.75f);
            return this;
        }

        public FxBlueprint SetUniform(string uniformName, float value) {
            return AddUniformBinding(null, uniformName, FxScriptContext.KindFloat, new Vector4(value, 0f, 0f, 0f), 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetUniformInt(string uniformName, int value) {
            return AddUniformBinding(null, uniformName, FxScriptContext.KindInt, new Vector4(value, 0f, 0f, 0f), value, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetUniformVector2(string uniformName, Vector2 value) {
            return AddUniformBinding(null, uniformName, FxScriptContext.KindVector, new Vector4(value.x, value.y, 0f, 0f), 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetUniformVector3(string uniformName, Vector3 value) {
            return AddUniformBinding(null, uniformName, FxScriptContext.KindVector, new Vector4(value.x, value.y, value.z, 0f), 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetUniformVector(string uniformName, Vector4 value) {
            return AddUniformBinding(null, uniformName, FxScriptContext.KindVector, value, 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetUniformColor(string uniformName, Color value) {
            return AddUniformBinding(null, uniformName, FxScriptContext.KindColor, new Vector4(value.r, value.g, value.b, value.a), 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetSharedColors(params (string uniformName, Color value)[] pairs) {
            if (pairs == null) {
                throw new FxStudioBuildException("SetSharedColors pairs cannot be null.");
            }

            for (int i = 0; i < pairs.Length; i++) {
                SetUniformColor(pairs[i].uniformName, pairs[i].value);
            }

            return this;
        }

        public FxBlueprint SetUniformCurve(
            string uniformName,
            AnimationCurve curve,
            float startTime = 0f,
            float duration = 0f,
            float multiplier = 1f) {
            if (curve == null) {
                throw new FxStudioBuildException($"SetUniformCurve '{uniformName}' curve cannot be null.");
            }

            return AddUniformBinding(null, uniformName, FxScriptContext.KindFloat, Vector4.zero, 0, curve, null, startTime, duration, multiplier);
        }

        public FxBlueprint SetUniformGradient(
            string uniformName,
            Gradient gradient,
            float startTime = 0f,
            float duration = 0f,
            float hdrMultiplier = 1f) {
            if (gradient == null) {
                throw new FxStudioBuildException($"SetUniformGradient '{uniformName}' gradient cannot be null.");
            }

            return AddUniformBinding(null, uniformName, FxScriptContext.KindColor, Vector4.zero, 0, null, gradient, startTime, duration, hdrMultiplier);
        }

        public FxBlueprint SetTrackUniform(string trackName, string uniformName, float value) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackUniform trackName cannot be null or empty.");
            }

            return AddUniformBinding(trackName, uniformName, FxScriptContext.KindFloat, new Vector4(value, 0f, 0f, 0f), 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetTrackUniformInt(string trackName, string uniformName, int value) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackUniformInt trackName cannot be null or empty.");
            }

            return AddUniformBinding(trackName, uniformName, FxScriptContext.KindInt, new Vector4(value, 0f, 0f, 0f), value, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetTrackUniformVector2(string trackName, string uniformName, Vector2 value) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackUniformVector2 trackName cannot be null or empty.");
            }

            return AddUniformBinding(trackName, uniformName, FxScriptContext.KindVector, new Vector4(value.x, value.y, 0f, 0f), 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetTrackUniformVector3(string trackName, string uniformName, Vector3 value) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackUniformVector3 trackName cannot be null or empty.");
            }

            return AddUniformBinding(trackName, uniformName, FxScriptContext.KindVector, new Vector4(value.x, value.y, value.z, 0f), 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetTrackUniformVector(string trackName, string uniformName, Vector4 value) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackUniformVector trackName cannot be null or empty.");
            }

            return AddUniformBinding(trackName, uniformName, FxScriptContext.KindVector, value, 0, null, null, 0f, 0f, 1f);
        }

        public FxBlueprint SetTrackUniformColor(string trackName, string uniformName, Color value) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackUniformColor trackName cannot be null or empty.");
            }

            return AddUniformBinding(trackName, uniformName, FxScriptContext.KindColor, new Vector4(value.r, value.g, value.b, value.a), 0, null, null, 0f, 0f, 1f);
        }

        internal bool UpsertUniformBindingConstant(
            string trackName,
            string uniformName,
            byte kind,
            Vector4 constant,
            int intConstant,
            out int bindingIndex) {
            for (int i = 0; i < _uniformBindings.Count; i++) {
                FxUniformBindingSpec b = _uniformBindings[i];
                if (b != null &&
                    string.Equals(b.UniformName, uniformName, StringComparison.Ordinal) &&
                    string.Equals(b.TrackName, trackName, StringComparison.Ordinal)) {
                    b.Kind = kind;
                    b.Constant = constant;
                    b.IntConstant = intConstant;
                    b.Curve = null;
                    b.Gradient = null;
                    bindingIndex = i;
                    return true;
                }
            }

            _uniformBindings.Add(new FxUniformBindingSpec {
                TrackName = trackName,
                UniformName = uniformName,
                Kind = kind,
                Constant = constant,
                IntConstant = intConstant,
                Curve = null,
                Gradient = null,
                StartTime = 0f,
                Duration = 0f,
                Multiplier = 1f
            });
            bindingIndex = _uniformBindings.Count - 1;
            return false;
        }

        public FxBlueprint SetTrackUniformCurve(
            string trackName,
            string uniformName,
            AnimationCurve curve,
            float startTime = 0f,
            float duration = 0f,
            float multiplier = 1f) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackUniformCurve trackName cannot be null or empty.");
            }

            if (curve == null) {
                throw new FxStudioBuildException($"SetTrackUniformCurve '{trackName}.{uniformName}' curve cannot be null.");
            }

            return AddUniformBinding(trackName, uniformName, FxScriptContext.KindFloat, Vector4.zero, 0, curve, null, startTime, duration, multiplier);
        }

        public FxBlueprint SetTrackUniformGradient(
            string trackName,
            string uniformName,
            Gradient gradient,
            float startTime = 0f,
            float duration = 0f,
            float hdrMultiplier = 1f) {
            if (string.IsNullOrWhiteSpace(trackName)) {
                throw new FxStudioBuildException("SetTrackUniformGradient trackName cannot be null or empty.");
            }

            if (gradient == null) {
                throw new FxStudioBuildException($"SetTrackUniformGradient '{trackName}.{uniformName}' gradient cannot be null.");
            }

            return AddUniformBinding(trackName, uniformName, FxScriptContext.KindColor, Vector4.zero, 0, null, gradient, startTime, duration, hdrMultiplier);
        }

        public void ValidateAfterBuild() {
            _buildValidationWarnings.Clear();

            var allTrackNames = new HashSet<string>(StringComparer.Ordinal);
            var motionNames = new HashSet<string>(StringComparer.Ordinal);
            var mesh3DNames = new HashSet<string>(StringComparer.Ordinal);
            var emitterNames = new HashSet<string>(StringComparer.Ordinal);
            var meshArrayNames = new HashSet<string>(StringComparer.Ordinal);

            // 1. Register names & fail fast on empty/duplicate track names across all track lists.
            for (int i = 0; i < _motions.Count; i++) {
                MotionSpec spec = _motions[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "MotionRig", allTrackNames);
                motionNames.Add(spec.Name);
            }

            for (int i = 0; i < _emitters.Count; i++) {
                EmitterSpec spec = _emitters[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "Emitter", allTrackNames);
                emitterNames.Add(spec.Name);
            }

            for (int i = 0; i < _decals.Count; i++) {
                GroundDecalSpec spec = _decals[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "GroundDecal", allTrackNames);
            }

            for (int i = 0; i < _slashes.Count; i++) {
                SlashSpec spec = _slashes[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "SlashArc", allTrackNames);
            }

            for (int i = 0; i < _trails.Count; i++) {
                TrailSpec spec = _trails[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "Trail", allTrackNames);
            }

            for (int i = 0; i < _ribbonTrails.Count; i++) {
                RibbonTrailSpec spec = _ribbonTrails[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "RibbonTrail", allTrackNames);
            }

            for (int i = 0; i < _lights.Count; i++) {
                LightSpec spec = _lights[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "Light", allTrackNames);
            }

            for (int i = 0; i < _shields.Count; i++) {
                ShieldSpec spec = _shields[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "Shield", allTrackNames);
            }

            for (int i = 0; i < _beams.Count; i++) {
                BeamSpec spec = _beams[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "Beam", allTrackNames);
            }

            for (int i = 0; i < _meshes3D.Count; i++) {
                Mesh3DSpec spec = _meshes3D[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "Mesh3D", allTrackNames);
                mesh3DNames.Add(spec.Name);
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                TrackArraySpec spec = _meshArrays[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "MeshArray", allTrackNames);
                meshArrayNames.Add(spec.Name);
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                BoundMeshShellSpec spec = _boundMeshShells[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "BoundMeshShell", allTrackNames);
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                GpuFieldSpec spec = _gpuFields[i];
                if (spec == null) continue;
                RegisterTrackName(spec.Name, "GpuField", allTrackNames);
            }

            float actualMaxRadius = 0f;

            // 2..8. Validate Emitters.
            var emitterIndexByName = new Dictionary<string, int>(_emitters.Count, StringComparer.Ordinal);
            for (int i = 0; i < _emitters.Count; i++) {
                if (_emitters[i] != null) {
                    emitterIndexByName[_emitters[i].Name] = i;
                }
            }

            for (int i = 0; i < _emitters.Count; i++) {
                EmitterSpec e = _emitters[i];
                if (e == null) continue;

                ValidateParentMotionRef(e.ParentMotionName, e.Name, "Emitter", motionNames);

                if (!string.IsNullOrEmpty(e.CollisionSubEmitterName)) {
                    if (string.Equals(e.CollisionSubEmitterName, e.Name, StringComparison.Ordinal)) {
                        throw new FxStudioBuildException(
                            $"[Emitter '{e.Name}'] OnCollisionSpawn references itself (cycle). Fix: point to a different Emitter track.",
                            e.Name, "Emitter", "ValidateAfterBuild.SubEmitterCycle");
                    }

                    if (!emitterNames.Contains(e.CollisionSubEmitterName)) {
                        throw new FxStudioBuildException(
                            $"[Emitter '{e.Name}'] OnCollisionSpawn target Emitter '{e.CollisionSubEmitterName}' does not exist. Fix: create that Emitter or fix the track name.",
                            e.Name, "Emitter", "ValidateAfterBuild.OrphanSubEmitter");
                    }
                }

                if (!string.IsNullOrEmpty(e.DeathSubEmitterName)) {
                    if (string.Equals(e.DeathSubEmitterName, e.Name, StringComparison.Ordinal)) {
                        throw new FxStudioBuildException(
                            $"[Emitter '{e.Name}'] OnDeathSpawn references itself (cycle). Fix: point to a different Emitter track.",
                            e.Name, "Emitter", "ValidateAfterBuild.SubEmitterCycle");
                    }

                    if (!emitterNames.Contains(e.DeathSubEmitterName)) {
                        throw new FxStudioBuildException(
                            $"[Emitter '{e.Name}'] OnDeathSpawn target Emitter '{e.DeathSubEmitterName}' does not exist. Fix: create that Emitter or fix the track name.",
                            e.Name, "Emitter", "ValidateAfterBuild.OrphanSubEmitter");
                    }
                }

                int totalBurstCount = 0;
                if (e.HasExplicitBursts) {
                    if (e.Bursts != null) {
                        for (int b = 0; b < e.Bursts.Count; b++) {
                            int bc = e.Bursts[b].Count;
                            if (bc > 0) {
                                totalBurstCount += bc;
                            }
                        }
                    }
                } else if (e.BurstCount > 0) {
                    totalBurstCount = e.BurstCount;
                }

                if (totalBurstCount <= 0 && e.RateOverTime <= 0f) {
                    throw new FxStudioBuildException(
                        $"[Emitter '{e.Name}'] emits zero particles (no burst > 0 and RateOverTime <= 0). Fix: call .Burst(...), .BurstAt(...), or .Rate(...).",
                        e.Name, "Emitter", "ValidateAfterBuild.EmptyEmitter");
                }

                if (totalBurstCount > e.MaxParticles) {
                    throw new FxStudioBuildException(
                        $"[Emitter '{e.Name}'] total burst count ({totalBurstCount}) exceeds MaxParticles ({e.MaxParticles}). Fix: increase .MaxParticles({totalBurstCount}) or reduce burst counts.",
                        e.Name, "Emitter", "ValidateAfterBuild.BurstExceedsMaxParticles");
                }

                bool hasStretch = e.HasExplicitStretch ||
                                  Mathf.Abs(e.StretchVelocityScale) > 1e-4f ||
                                  Mathf.Abs(e.StretchLengthScale - 1f) > 1e-4f;
                if (hasStretch && e.AlignMode != IsometricAlignMode.VelocityStretched) {
                    throw new FxStudioBuildException(
                        $"[Emitter '{e.Name}'] configures Stretch while AlignMode is '{e.AlignMode}'. Fix: set alignment to IsometricAlignMode.VelocityStretched or remove .Stretch(...).",
                        e.Name, "Emitter", "ValidateAfterBuild.StretchAlignMismatch");
                }

                bool hasEndSizeConflict = (e.HasEndSizeScale && (e.HasExplicitSizeCurve || e.SizeOverLifeCurve != null)) ||
                                          (Mathf.Abs(e.EndSizeScale - 1f) > 1e-4f && e.SizeOverLifeCurve != null);
                if (hasEndSizeConflict) {
                    throw new FxStudioBuildException(
                        $"[Emitter '{e.Name}'] sets both EndSizeScale ({e.EndSizeScale}) and SizeOverLifeCurve. Fix: use either .Size(min, max, endSizeScale) or .SizeCurve(...), not both.",
                        e.Name, "Emitter", "ValidateAfterBuild.SizeCurveConflict");
                }

                ValidateAdditiveExplicitColor(
                    e.Name, "Emitter", e.HasExplicitColor, e.ExplicitColor,
                    e.CustomShaderName, e.CustomShaderBlendMode, e.BlendMode);

                ValidateGradientKeyLimit(e.MultiColorGradient, e.Name, "Emitter", "MultiColorGradient");
                ValidateGradientKeyLimit(e.ColorOverLifeGradient, e.Name, "Emitter", "ColorOverLifeGradient");
            }

            ValidateSubEmitterCycles(emitterIndexByName);

            // GroundDecals.
            for (int i = 0; i < _decals.Count; i++) {
                GroundDecalSpec d = _decals[i];
                if (d == null) continue;

                ValidateParentMotionRef(d.ParentMotionName, d.Name, "GroundDecal", motionNames);

                if (d.AftermathTailDuration > 0f && d.AftermathSinkIntoGround) {
                    throw new FxStudioBuildException(
                        $"[GroundDecal '{d.Name}'] AftermathSinkIntoGround cannot be enabled on a ground decal. Fix: pass sinkIntoGround: false to .AftermathTail(...).",
                        d.Name, "GroundDecal", "ValidateAfterBuild.DecalSinkIntoGround");
                }

                ValidateAdditiveExplicitColor(
                    d.Name, "GroundDecal", d.HasExplicitColor, d.ExplicitColor,
                    d.CustomShaderName, d.CustomShaderBlendMode, BlendModeKind.AlphaBlend);

                float offsetXZ = new Vector2(d.LocalOffset.x, d.LocalOffset.z).magnitude;
                float decalExtent = d.Shape == DecalShape.LineStrip ? Mathf.Abs(d.Length) : Mathf.Abs(d.Radius);
                float r = offsetXZ + decalExtent;
                if (r > actualMaxRadius) {
                    actualMaxRadius = r;
                }
            }

            // Slashes.
            for (int i = 0; i < _slashes.Count; i++) {
                SlashSpec s = _slashes[i];
                if (s == null) continue;

                ValidateParentMotionRef(s.ParentMotionName, s.Name, "SlashArc", motionNames);
                ValidateAdditiveExplicitColor(
                    s.Name, "SlashArc", s.HasExplicitColor, s.ExplicitColor,
                    s.CustomShaderName, s.CustomShaderBlendMode, BlendModeKind.Additive);
            }

            // Trails.
            for (int i = 0; i < _trails.Count; i++) {
                TrailSpec t = _trails[i];
                if (t == null) continue;

                ValidateParentMotionRef(t.ParentMotionName, t.Name, "Trail", motionNames);
                ValidateAdditiveExplicitColor(
                    t.Name, "Trail", t.HasExplicitColor, t.ExplicitColor,
                    t.CustomShaderName, t.CustomShaderBlendMode, BlendModeKind.Additive);
            }

            // Lights.
            for (int i = 0; i < _lights.Count; i++) {
                LightSpec l = _lights[i];
                if (l == null) continue;

                ValidateParentMotionRef(l.ParentMotionName, l.Name, "Light", motionNames);
            }

            // Shields.
            for (int i = 0; i < _shields.Count; i++) {
                ShieldSpec s = _shields[i];
                if (s == null) continue;

                ValidateParentMotionRef(s.ParentMotionName, s.Name, "Shield", motionNames);
                ValidateAdditiveExplicitColor(
                    s.Name, "Shield", s.HasExplicitColor, s.ExplicitColor,
                    s.CustomShaderName, s.CustomShaderBlendMode, BlendModeKind.Additive);

                float r = new Vector2(s.LocalOffset.x, s.LocalOffset.z).magnitude + Mathf.Abs(s.Radius);
                if (r > actualMaxRadius) {
                    actualMaxRadius = r;
                }
            }

            // Beams.
            for (int i = 0; i < _beams.Count; i++) {
                BeamSpec b = _beams[i];
                if (b == null) continue;

                ValidateParentMotionRef(b.ParentMotionName, b.Name, "Beam", motionNames);

                if (!string.IsNullOrEmpty(b.StartEndpointRef) && !allTrackNames.Contains(b.StartEndpointRef)) {
                    throw new FxStudioBuildException(
                        $"[Beam '{b.Name}'] StartEndpointRef '{b.StartEndpointRef}' does not match any track in FX '{Meta.Id}'. Fix: create that track or fix AttachEndpoints startRef.",
                        b.Name, "Beam", "ValidateAfterBuild.OrphanBeamEndpoint");
                }

                if (!string.IsNullOrEmpty(b.EndEndpointRef) && !allTrackNames.Contains(b.EndEndpointRef)) {
                    throw new FxStudioBuildException(
                        $"[Beam '{b.Name}'] EndEndpointRef '{b.EndEndpointRef}' does not match any track in FX '{Meta.Id}'. Fix: create that track or fix AttachEndpoints endRef.",
                        b.Name, "Beam", "ValidateAfterBuild.OrphanBeamEndpoint");
                }

                ValidateAdditiveExplicitColor(
                    b.Name, "Beam", b.HasExplicitColor, b.ExplicitColor,
                    b.CustomShaderName, b.CustomShaderBlendMode, BlendModeKind.Additive);
            }

            // Meshes3D.
            var meshIndexByName = new Dictionary<string, int>(_meshes3D.Count, StringComparer.Ordinal);
            for (int i = 0; i < _meshes3D.Count; i++) {
                if (_meshes3D[i] != null) {
                    meshIndexByName[_meshes3D[i].Name] = i;
                }
            }

            for (int i = 0; i < _meshes3D.Count; i++) {
                Mesh3DSpec m = _meshes3D[i];
                if (m == null) continue;

                ValidateParentMotionRef(m.ParentMotionName, m.Name, "Mesh3D", motionNames);

                if (!string.IsNullOrEmpty(m.ParentMeshName)) {
                    if (string.Equals(m.ParentMeshName, m.Name, StringComparison.Ordinal)) {
                        throw new FxStudioBuildException(
                            $"[Mesh3D '{m.Name}'] AttachToMesh references itself (cycle). Fix: attach to a different Mesh3D track.",
                            m.Name, "Mesh3D", "ValidateAfterBuild.MeshParentCycle");
                    }

                    if (!mesh3DNames.Contains(m.ParentMeshName)) {
                        throw new FxStudioBuildException(
                            $"[Mesh3D '{m.Name}'] AttachToMesh target Mesh3D '{m.ParentMeshName}' does not exist. Fix: create that Mesh3D or fix the track name.",
                            m.Name, "Mesh3D", "ValidateAfterBuild.OrphanMeshParent");
                    }
                }

                ValidateAftermathSinkBlend(m.Name, "Mesh3D", m.AftermathTailDuration, m.AftermathSinkIntoGround, m.CustomShaderBlendMode);
                ValidateAdditiveExplicitColor(
                    m.Name, "Mesh3D", m.HasExplicitColor, m.ExplicitColor,
                    m.CustomShaderName, m.CustomShaderBlendMode, BlendModeKind.Additive);

                float offsetXZ = new Vector2(m.LocalOffset.x, m.LocalOffset.z).magnitude;
                float halfXZ = 0.5f * Mathf.Max(Mathf.Abs(m.BaseScale3D.x), Mathf.Abs(m.BaseScale3D.z));
                float r = offsetXZ + halfXZ;
                if (r > actualMaxRadius) {
                    actualMaxRadius = r;
                }
            }

            ValidateMeshParentCycles(meshIndexByName);

            // MeshArrays.
            var arrayIndexByName = new Dictionary<string, int>(_meshArrays.Count, StringComparer.Ordinal);
            for (int i = 0; i < _meshArrays.Count; i++) {
                if (_meshArrays[i] != null) {
                    arrayIndexByName[_meshArrays[i].Name] = i;
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                TrackArraySpec a = _meshArrays[i];
                if (a == null) continue;

                FxValidate.Range(a.Count, 1, TrackArraySpec.MaxInstanceCount, nameof(a.Count), a.Name, "MeshArray");
                ValidateParentMotionRef(a.ParentMotionName, a.Name, "MeshArray", motionNames);

                if (!string.IsNullOrEmpty(a.RngSeedSourceTrackName)) {
                    if (string.Equals(a.RngSeedSourceTrackName, a.Name, StringComparison.Ordinal)) {
                        throw new FxStudioBuildException(
                            $"[MeshArray '{a.Name}'] SyncRngSeedFrom references itself (cycle). Fix: reference a different source track.",
                            a.Name, "MeshArray", "ValidateAfterBuild.RngSeedCycle");
                    }

                    if (!allTrackNames.Contains(a.RngSeedSourceTrackName)) {
                        throw new FxStudioBuildException(
                            $"[MeshArray '{a.Name}'] SyncRngSeedFrom target '{a.RngSeedSourceTrackName}' does not exist in FX '{Meta.Id}'. Fix: create that track or fix the source name.",
                            a.Name, "MeshArray", "ValidateAfterBuild.OrphanRngSeedSource");
                    }
                }

                bool hasCustomStaggerPower = a.HasCustomStaggerPower || Mathf.Abs(a.StaggerPower - 1f) > 1e-4f;
                if (hasCustomStaggerPower && a.StaggerTotalSpan <= 0f && a.StaggerDelay <= 0f) {
                    throw new FxStudioBuildException(
                        $"[MeshArray '{a.Name}'] sets StaggerPower ({a.StaggerPower}) while both StaggerTotalSpan and StaggerDelay are 0. Fix: set StaggerTotalSpan or StaggerDelay > 0.",
                        a.Name, "MeshArray", "ValidateAfterBuild.InactiveStaggerPower");
                }

                if (a.AftermathTailDuration > 0f && a.AftermathSinkIntoGround) {
                    ValidateAftermathSinkBlend(a.Name, "MeshArray", a.AftermathTailDuration, a.AftermathSinkIntoGround, a.CustomShaderBlendMode);

                    float endScaleUniform = a.ScaleCurve != null ? a.ScaleCurve.Evaluate(1f) : 1f;
                    float endScaleY = a.ScaleCurveY != null ? a.ScaleCurveY.Evaluate(1f) : 1f;
                    float effectiveEndScaleY = endScaleUniform * endScaleY;
                    if (effectiveEndScaleY < 0.2f) {
                        throw new FxStudioBuildException(
                            $"[MeshArray '{a.Name}'] combines AftermathSinkIntoGround with ScaleY ({effectiveEndScaleY:F3}) < 0.2 at t=1 (double-exit). Fix: keep end scale Y >= 0.2 or disable AftermathSinkIntoGround.",
                            a.Name, "MeshArray", "ValidateAfterBuild.AftermathDoubleExit");
                    }
                }

                ValidateAdditiveExplicitColor(
                    a.Name, "MeshArray", a.HasExplicitColor, a.ExplicitColor,
                    a.CustomShaderName, a.CustomShaderBlendMode, BlendModeKind.Additive);

                if (a.HasItemRibbonTrail) {
                    ValidateAdditiveExplicitColor(
                        a.Name, "MeshArray.ItemRibbon", a.HasItemRibbonExplicitColor, a.ItemRibbonExplicitColor,
                        a.ItemRibbonCustomShaderName, a.ItemRibbonCustomBlendMode, BlendModeKind.Additive);
                }

                if (a.ItemImpact != null && a.ItemImpact.Enabled) {
                    if (a.ItemImpact.SpawnShockwave) {
                        ValidateAdditiveExplicitColor(
                            a.Name, "MeshArray.ImpactShockwave", a.ItemImpact.HasShockwaveExplicitColor, a.ItemImpact.ShockwaveExplicitColor,
                            a.ItemImpact.ShockwaveCustomShaderName, a.ItemImpact.ShockwaveCustomBlendMode, BlendModeKind.Additive);
                    }

                    if (a.ItemImpact.SpawnSparks) {
                        ValidateAdditiveExplicitColor(
                            a.Name, "MeshArray.ImpactSparks", a.ItemImpact.HasSparkExplicitColor, a.ItemImpact.SparkExplicitColor,
                            a.ItemImpact.SparkCustomShaderName, a.ItemImpact.SparkCustomBlendMode, BlendModeKind.Additive);
                    }
                }

                if (a.PerItemColorMode == ArrayPerItemColorMode.PaletteStops &&
                    a.PerItemPaletteStops != null &&
                    a.PerItemPaletteStops.Length > MaxUnityGradientColorKeys) {
                    throw new FxStudioBuildException(
                        $"[MeshArray '{a.Name}'] PerItemPaletteStops has {a.PerItemPaletteStops.Length} entries (max {MaxUnityGradientColorKeys}). Fix: reduce palette stops to <= {MaxUnityGradientColorKeys}.",
                        a.Name, "MeshArray", "ValidateAfterBuild.PaletteStopsLimit");
                }

                ValidateGradientKeyLimit(a.PerItemColorGradient, a.Name, "MeshArray", "PerItemColorGradient");

                float r = EstimateMeshArrayRadiusXZ(a);
                if (r > actualMaxRadius) {
                    actualMaxRadius = r;
                }
            }

            ValidateRngSeedCycles(arrayIndexByName);

            // BoundMeshShells.
            for (int i = 0; i < _boundMeshShells.Count; i++) {
                BoundMeshShellSpec b = _boundMeshShells[i];
                if (b == null) continue;

                ValidateParentMotionRef(b.ParentMotionName, b.Name, "BoundMeshShell", motionNames);
                ValidateAftermathSinkBlend(b.Name, "BoundMeshShell", b.AftermathTailDuration, b.AftermathSinkIntoGround, b.CustomShaderBlendMode);
                ValidateAdditiveExplicitColor(
                    b.Name, "BoundMeshShell", b.HasExplicitColor, b.ExplicitColor,
                    b.CustomShaderName, b.CustomShaderBlendMode, BlendModeKind.Additive);
            }

            // GpuFields.
            for (int i = 0; i < _gpuFields.Count; i++) {
                GpuFieldSpec gf = _gpuFields[i];
                if (gf == null) continue;

                ValidateParentMotionRef(gf.ParentMotionName, gf.Name, "GpuField", motionNames);

                if (gf.CustomSampler == null) {
                    throw new FxStudioBuildException(
                        $"[GpuField '{gf.Name}'] has null CustomSampler. Fix: call .FillCustom(sampler) or use AddGpuField(name, count, sampler).",
                        gf.Name, "GpuField", "ValidateAfterBuild.MissingCustomSampler");
                }

                ValidateAdditiveExplicitColor(
                    gf.Name, "GpuField", gf.HasExplicitColor, gf.ExplicitColor,
                    gf.CustomShaderName, gf.CustomShaderBlendMode, BlendModeKind.Additive);
            }

            // Uniform bindings.
            for (int i = 0; i < _uniformBindings.Count; i++) {
                FxUniformBindingSpec ub = _uniformBindings[i];
                if (ub == null) continue;

                if (!string.IsNullOrEmpty(ub.TrackName) && !allTrackNames.Contains(ub.TrackName)) {
                    throw new FxStudioBuildException(
                        $"[UniformBinding '{ub.TrackName}.{ub.UniformName}'] target track '{ub.TrackName}' does not exist in FX '{Meta.Id}'. Fix: create the track before binding or fix the track name.",
                        ub.TrackName, "UniformBinding", "ValidateAfterBuild.OrphanUniformTrack");
                }

                ValidateGradientKeyLimit(ub.Gradient, ub.TrackName, "UniformBinding", ub.UniformName);
            }

            // 9. Soft bounds drift warning (exposed via BuildValidationWarnings without breaking valid legacy FX).
            if (Meta.BoundsHintRadius > 0f && actualMaxRadius > Meta.BoundsHintRadius * 1.5f) {
                _buildValidationWarnings.Add(
                    $"[FX '{Meta.Id}'] Estimated XZ radius ({actualMaxRadius:F2}m) exceeds BoundsHintRadius ({Meta.BoundsHintRadius:F2}m) by > 1.5x. Fix: raise Meta.BoundsHintRadius to at least {actualMaxRadius:F2}f.");
            }
        }

        private void RegisterTrackName(string name, string trackKind, HashSet<string> allTrackNames) {
            FxValidate.NotNullOrWhiteSpace(name, "Name", name, trackKind);
            if (!allTrackNames.Add(name)) {
                throw new FxStudioBuildException(
                    $"[{trackKind} '{name}'] Duplicate track name in FX '{Meta.Id}'. Fix: give every track a unique name.",
                    name, trackKind, "ValidateAfterBuild.DuplicateName");
            }
        }

        private void EnsureUniqueTrackName(string name, string trackKind) {
            if (ContainsTrackName(name)) {
                throw new FxStudioBuildException(
                    $"[{trackKind} '{name}'] Duplicate track name in FX '{Meta.Id}'. Fix: give every track a unique name.",
                    name, trackKind, "DuplicateName");
            }
        }

        private bool ContainsTrackName(string name) {
            for (int i = 0; i < _motions.Count; i++) if (_motions[i] != null && string.Equals(_motions[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _emitters.Count; i++) if (_emitters[i] != null && string.Equals(_emitters[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _decals.Count; i++) if (_decals[i] != null && string.Equals(_decals[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _slashes.Count; i++) if (_slashes[i] != null && string.Equals(_slashes[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _trails.Count; i++) if (_trails[i] != null && string.Equals(_trails[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _ribbonTrails.Count; i++) if (_ribbonTrails[i] != null && string.Equals(_ribbonTrails[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _lights.Count; i++) if (_lights[i] != null && string.Equals(_lights[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _shields.Count; i++) if (_shields[i] != null && string.Equals(_shields[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _beams.Count; i++) if (_beams[i] != null && string.Equals(_beams[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _meshes3D.Count; i++) if (_meshes3D[i] != null && string.Equals(_meshes3D[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _meshArrays.Count; i++) if (_meshArrays[i] != null && string.Equals(_meshArrays[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _boundMeshShells.Count; i++) if (_boundMeshShells[i] != null && string.Equals(_boundMeshShells[i].Name, name, StringComparison.Ordinal)) return true;
            for (int i = 0; i < _gpuFields.Count; i++) if (_gpuFields[i] != null && string.Equals(_gpuFields[i].Name, name, StringComparison.Ordinal)) return true;
            return false;
        }

        private static void ValidateParentMotionRef(
            string parentMotionName,
            string trackName,
            string trackKind,
            HashSet<string> motionNames) {
            if (string.IsNullOrEmpty(parentMotionName) || motionNames.Contains(parentMotionName)) {
                return;
            }

            throw new FxStudioBuildException(
                $"[{trackKind} '{trackName}'] AttachTo MotionRig '{parentMotionName}' does not exist. Fix: add MotionRig '{parentMotionName}' or fix AttachTo name.",
                trackName, trackKind, "ValidateAfterBuild.OrphanParentMotion");
        }

        private static void ValidateAdditiveExplicitColor(
            string trackName,
            string trackKind,
            bool hasExplicitColor,
            Color explicitColor,
            string customShaderName,
            BlendModeKind customBlend,
            BlendModeKind defaultBlend) {
            if (!hasExplicitColor) {
                return;
            }

            bool isAdditive = string.IsNullOrEmpty(customShaderName)
                ? defaultBlend == BlendModeKind.Additive
                : customBlend == BlendModeKind.Additive;
            if (isAdditive && explicitColor.maxColorComponent <= 1e-4f) {
                throw new FxStudioBuildException(
                    $"[{trackKind} '{trackName}'] ExplicitColor ({explicitColor}) is pure black on Additive blend and renders invisible. Fix: brighten ExplicitColor or switch blend mode to AlphaBlend / Multiply.",
                    trackName, trackKind, "ValidateAfterBuild.BlackAdditiveColor");
            }
        }

        private static void ValidateAftermathSinkBlend(
            string trackName,
            string trackKind,
            float aftermathTailDuration,
            bool sinkIntoGround,
            BlendModeKind blendMode) {
            if (aftermathTailDuration <= 0f || !sinkIntoGround) {
                return;
            }

            if (blendMode == BlendModeKind.Additive || blendMode == BlendModeKind.AlphaBlend) {
                throw new FxStudioBuildException(
                    $"[{trackKind} '{trackName}'] AftermathSinkIntoGround is incompatible with blend mode '{blendMode}' (only Opaque/Lit or Multiply/Premultiplied tracks). Fix: pass sinkIntoGround: false or use Opaque/Lit blend.",
                    trackName, trackKind, "ValidateAfterBuild.AftermathSinkBlend");
            }
        }

        private static void ValidateGradientKeyLimit(
            Gradient gradient,
            string trackName,
            string trackKind,
            string fieldName) {
            if (gradient != null && gradient.colorKeys != null && gradient.colorKeys.Length > MaxUnityGradientColorKeys) {
                throw new FxStudioBuildException(
                    $"[{trackKind} '{trackName}'] {fieldName} has {gradient.colorKeys.Length} color keys (Unity limit {MaxUnityGradientColorKeys}). Fix: reduce color keys to <= {MaxUnityGradientColorKeys}.",
                    trackName, trackKind, "ValidateAfterBuild.GradientKeyLimit");
            }
        }

        private void ValidateSubEmitterCycles(Dictionary<string, int> emitterIndexByName) {
            int count = _emitters.Count;
            if (count <= 1) {
                return;
            }

            var state = new byte[count]; // 0=unvisited, 1=visiting, 2=visited
            var stack = new Stack<(int index, bool exiting)>(count);

            for (int start = 0; start < count; start++) {
                if (state[start] != 0 || _emitters[start] == null) {
                    continue;
                }

                stack.Push((start, false));
                while (stack.Count > 0) {
                    (int idx, bool exiting) = stack.Pop();
                    if (exiting) {
                        state[idx] = 2;
                        continue;
                    }

                    if (state[idx] == 2) {
                        continue;
                    }

                    state[idx] = 1;
                    stack.Push((idx, true));

                    EmitterSpec e = _emitters[idx];
                    if (e == null) {
                        continue;
                    }

                    if (!string.IsNullOrEmpty(e.CollisionSubEmitterName) &&
                        emitterIndexByName.TryGetValue(e.CollisionSubEmitterName, out int colIdx)) {
                        if (state[colIdx] == 1) {
                            throw new FxStudioBuildException(
                                $"[Emitter '{e.Name}'] sub-emitter cycle detected via OnCollisionSpawn -> '{e.CollisionSubEmitterName}'. Fix: break the circular sub-emitter reference.",
                                e.Name, "Emitter", "ValidateAfterBuild.SubEmitterCycle");
                        }

                        if (state[colIdx] == 0) {
                            stack.Push((colIdx, false));
                        }
                    }

                    if (!string.IsNullOrEmpty(e.DeathSubEmitterName) &&
                        emitterIndexByName.TryGetValue(e.DeathSubEmitterName, out int deathIdx)) {
                        if (state[deathIdx] == 1) {
                            throw new FxStudioBuildException(
                                $"[Emitter '{e.Name}'] sub-emitter cycle detected via OnDeathSpawn -> '{e.DeathSubEmitterName}'. Fix: break the circular sub-emitter reference.",
                                e.Name, "Emitter", "ValidateAfterBuild.SubEmitterCycle");
                        }

                        if (state[deathIdx] == 0) {
                            stack.Push((deathIdx, false));
                        }
                    }
                }
            }
        }

        private void ValidateMeshParentCycles(Dictionary<string, int> meshIndexByName) {
            int count = _meshes3D.Count;
            if (count <= 1) {
                return;
            }

            for (int i = 0; i < count; i++) {
                Mesh3DSpec m = _meshes3D[i];
                if (m == null || string.IsNullOrEmpty(m.ParentMeshName)) {
                    continue;
                }

                int steps = 0;
                int cursor = i;
                while (steps <= count) {
                    Mesh3DSpec curr = _meshes3D[cursor];
                    if (curr == null || string.IsNullOrEmpty(curr.ParentMeshName)) {
                        break;
                    }

                    if (!meshIndexByName.TryGetValue(curr.ParentMeshName, out int nextIdx)) {
                        break;
                    }

                    if (nextIdx == i) {
                        throw new FxStudioBuildException(
                            $"[Mesh3D '{m.Name}'] cyclic AttachToMesh chain detected. Fix: break the circular ParentMeshName reference.",
                            m.Name, "Mesh3D", "ValidateAfterBuild.MeshParentCycle");
                    }

                    cursor = nextIdx;
                    steps++;
                }
            }
        }

        private void ValidateRngSeedCycles(Dictionary<string, int> arrayIndexByName) {
            int count = _meshArrays.Count;
            if (count <= 1) {
                return;
            }

            for (int i = 0; i < count; i++) {
                TrackArraySpec a = _meshArrays[i];
                if (a == null || string.IsNullOrEmpty(a.RngSeedSourceTrackName)) {
                    continue;
                }

                int steps = 0;
                int cursor = i;
                while (steps <= count) {
                    TrackArraySpec curr = _meshArrays[cursor];
                    if (curr == null || string.IsNullOrEmpty(curr.RngSeedSourceTrackName)) {
                        break;
                    }

                    if (!arrayIndexByName.TryGetValue(curr.RngSeedSourceTrackName, out int nextIdx)) {
                        break;
                    }

                    if (nextIdx == i) {
                        throw new FxStudioBuildException(
                            $"[MeshArray '{a.Name}'] cyclic SyncRngSeedFrom chain detected. Fix: break the circular RngSeedSourceTrackName reference.",
                            a.Name, "MeshArray", "ValidateAfterBuild.RngSeedCycle");
                    }

                    cursor = nextIdx;
                    steps++;
                }
            }
        }

        private static float EstimateMeshArrayRadiusXZ(TrackArraySpec a) {
            float offsetXZ = new Vector2(a.LocalOffset.x, a.LocalOffset.z).magnitude;
            float centerXZ = new Vector2(a.LayoutCenter.x, a.LayoutCenter.z).magnitude;
            float layoutExtent = 0f;

            switch (a.LayoutKind) {
                case ArrayLayoutKind.Line: {
                    float startR = new Vector2(a.LineStart.x, a.LineStart.z).magnitude;
                    float endR = new Vector2(a.LineEnd.x, a.LineEnd.z).magnitude;
                    layoutExtent = Mathf.Max(startR, endR) + (a.BilateralPairs ? Mathf.Abs(a.BilateralHalfWidth) : 0f);
                    break;
                }
                case ArrayLayoutKind.Arc:
                case ArrayLayoutKind.CircleRing:
                    layoutExtent = centerXZ + Mathf.Abs(a.LayoutRadius);
                    break;
                case ArrayLayoutKind.Grid:
                    layoutExtent = centerXZ + 0.5f * a.GridSizeXZ.magnitude;
                    break;
                case ArrayLayoutKind.GoldenSpiralShell:
                case ArrayLayoutKind.HemisphereShell:
                    layoutExtent = centerXZ + Mathf.Max(Mathf.Abs(a.ShellRadiusMin), Mathf.Abs(a.ShellRadiusMax));
                    break;
                case ArrayLayoutKind.ConcentricRings: {
                    float maxRing = 0f;
                    if (a.RingRadii != null) {
                        for (int r = 0; r < a.RingRadii.Length; r++) {
                            float absR = Mathf.Abs(a.RingRadii[r]);
                            if (absR > maxRing) {
                                maxRing = absR;
                            }
                        }
                    }

                    layoutExtent = centerXZ + maxRing;
                    break;
                }
                case ArrayLayoutKind.ScatterDisc:
                    layoutExtent = centerXZ + Mathf.Max(Mathf.Abs(a.ScatterMinRadius), Mathf.Abs(a.ScatterMaxRadius));
                    break;
                case ArrayLayoutKind.AlongSpline: {
                    float maxWp = 0f;
                    if (a.SplineWaypoints != null) {
                        for (int w = 0; w < a.SplineWaypoints.Length; w++) {
                            Vector3 wp = a.LayoutCenter + a.SplineWaypoints[w];
                            float wpR = new Vector2(wp.x, wp.z).magnitude;
                            if (wpR > maxWp) {
                                maxWp = wpR;
                            }
                        }
                    }

                    layoutExtent = maxWp;
                    break;
                }
            }

            return offsetXZ + layoutExtent;
        }

        private FxBlueprint AddUniformBinding(
            string trackName,
            string uniformName,
            byte kind,
            Vector4 constant,
            int intConstant,
            AnimationCurve curve,
            Gradient gradient,
            float startTime,
            float duration,
            float multiplier) {
            FxUniform.ValidateName(uniformName);
            FxValidate.Finite(constant, uniformName, trackName, "UniformBinding");
            FxValidate.NonNegative(startTime, nameof(startTime), trackName, "UniformBinding");
            FxValidate.NonNegative(duration, nameof(duration), trackName, "UniformBinding");
            FxValidate.Finite(multiplier, nameof(multiplier), trackName, "UniformBinding");

            _uniformBindings.Add(new FxUniformBindingSpec {
                TrackName = trackName,
                UniformName = uniformName,
                Kind = kind,
                Constant = constant,
                IntConstant = intConstant,
                Curve = curve,
                Gradient = gradient,
                StartTime = startTime,
                Duration = duration,
                Multiplier = multiplier
            });
            return this;
        }

        public float ComputeTotalDurationWithAftermath(float baseDurationOverride = 0f) {
            float total = Mathf.Max(0.01f, baseDurationOverride > 0f ? baseDurationOverride : Meta.Duration);
            if (Meta.IsLooping) {
                return total;
            }

            for (int i = 0; i < _decals.Count; i++) {
                GroundDecalSpec d = _decals[i];
                if (d.Looping || d.AftermathTailDuration <= 0f) {
                    continue;
                }

                float end = d.StartTime + Mathf.Max(0.01f, d.Duration) + d.AftermathTailDuration;
                if (end > total) {
                    total = end;
                }
            }

            for (int i = 0; i < _meshes3D.Count; i++) {
                Mesh3DSpec m = _meshes3D[i];
                if (!m.Looping) {
                    float end = m.StartTime + Mathf.Max(0.01f, m.Duration) + Mathf.Max(0f, m.AftermathTailDuration);
                    if (m.PulseEcho != null) {
                        float echoEnd = m.StartTime + ComputeNonLoopingPulseEchoEnd(m.PulseEcho);
                        if (echoEnd > end) {
                            end = echoEnd;
                        }
                    }

                    if (end > total) {
                        total = end;
                    }
                }
            }

            for (int i = 0; i < _meshArrays.Count; i++) {
                TrackArraySpec a = _meshArrays[i];
                if (a.Looping) {
                    continue;
                }

                int count = Mathf.Clamp(a.Count, 1, TrackArraySpec.MaxInstanceCount);
                bool isBilateral = a.LayoutKind == ArrayLayoutKind.Line && a.BilateralPairs;
                int staggerCount = isBilateral ? Mathf.Max(1, (count + 1) / 2) : count;
                float maxItemStart = a.StartTime;
                for (int s = 0; s < staggerCount; s++) {
                    float itemStart = TrackArraySpec.ComputeArrayItemStartTime(in a, s, staggerCount);
                    if (itemStart > maxItemStart) {
                        maxItemStart = itemStart;
                    }
                }
                float itemDur = a.ItemDuration > 0f ? a.ItemDuration : Mathf.Max(0.01f, a.Duration);
                float ribbonExtra = a.HasItemRibbonTrail
                    ? itemDur * Mathf.Clamp(a.ItemRibbonTrailFraction, 0.02f, 1.0f)
                    : 0f;
                float tailExtra = Mathf.Max(Mathf.Max(0f, a.AftermathTailDuration), ribbonExtra);
                if (a.ItemImpact != null && a.ItemImpact.Enabled) {
                    float impactTail = 0f;
                    if (a.ItemImpact.SpawnShockwave) {
                        impactTail = Mathf.Max(impactTail, a.ItemImpact.ShockwaveDuration);
                    }
                    if (a.ItemImpact.SpawnSparks) {
                        impactTail = Mathf.Max(impactTail, a.ItemImpact.SparkLifetimeMax);
                    }
                    if (a.ItemImpact.PulseLight) {
                        impactTail = Mathf.Max(impactTail, a.ItemImpact.LightDuration);
                    }
                    tailExtra = Mathf.Max(tailExtra, impactTail);
                }

                float end = maxItemStart + itemDur + tailExtra;
                if (end > total) {
                    total = end;
                }
            }

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                BoundMeshShellSpec b = _boundMeshShells[i];
                if (!b.Looping) {
                    float end = b.StartTime + Mathf.Max(0.01f, b.Duration) + Mathf.Max(0f, b.AftermathTailDuration);
                    if (b.PulseEcho != null) {
                        float echoEnd = b.StartTime + ComputeNonLoopingPulseEchoEnd(b.PulseEcho);
                        if (echoEnd > end) {
                            end = echoEnd;
                        }
                    }

                    if (end > total) {
                        total = end;
                    }
                }
            }

            for (int i = 0; i < _gpuFields.Count; i++) {
                GpuFieldSpec gf = _gpuFields[i];
                if (!gf.Looping) {
                    float end = gf.StartTime + Mathf.Max(0.01f, gf.Duration) + Mathf.Max(0f, gf.AftermathTailDuration);
                    if (end > total) {
                        total = end;
                    }
                }
            }

            for (int i = 0; i < _shields.Count; i++) {
                ShieldSpec s = _shields[i];
                if (s.Duration > 0f) {
                    float end = s.StartTime + s.Duration;
                    if (end > total) {
                        total = end;
                    }
                }

                if (s.PulseEcho != null) {
                    float echoStart = s.Duration > 0f ? s.StartTime : 0f;
                    float echoEnd = echoStart + ComputeNonLoopingPulseEchoEnd(s.PulseEcho);
                    if (echoEnd > total) {
                        total = echoEnd;
                    }
                }
            }

            return total;
        }

        private static float ComputeNonLoopingPulseEchoEnd(PulseEchoSpec echo) {
            if (echo == null) {
                return 0f;
            }

            int count = Mathf.Max(1, echo.EchoCount);
            float interval = Mathf.Max(0.02f, echo.IntervalSeconds);
            float echoLife = Mathf.Max(0.14f, interval * 1.5f);
            return (count - 1) * interval + echoLife;
        }

        private void ValidateHighResShapeTier(string shapeName, int resolution) {
            if (resolution > 512 &&
                Meta.BudgetTier != FxBudgetTier.Showcase &&
                Meta.BudgetOverrides.MaxCustomShapeResolution < resolution) {
                throw new FxStudioBuildException(
                    $"CustomShape2D '{shapeName}' resolution {resolution} requires FxBudgetTier.Showcase " +
                    $"(or BudgetOverrides.MaxCustomShapeResolution >= {resolution}), current tier is {Meta.BudgetTier}.");
            }
        }

        private void ValidateRawMeshBudget(CustomMesh3DSpec spec) {
            bool hasRaw = false;
            int specVerts = 0;
            int specTris = 0;
            for (int i = 0; i < spec.Commands.Count; i++) {
                CustomMesh3DCommand cmd = spec.Commands[i];
                if (cmd.Kind != CustomMesh3DCommandKind.RawMesh) {
                    continue;
                }

                hasRaw = true;
                int repeat = cmd.RadialRepeatCount > 1 ? cmd.RadialRepeatCount : 1;
                specVerts += cmd.RawVertexCount * repeat;
                specTris += (cmd.RawTriangleCount / 3) * repeat;
            }

            if (!hasRaw) {
                return;
            }

            int cumulativeVerts = specVerts;
            int cumulativeTris = specTris;
            for (int m = 0; m < _customMeshes3D.Count; m++) {
                CustomMesh3DSpec existing = _customMeshes3D[m];
                for (int c = 0; c < existing.Commands.Count; c++) {
                    CustomMesh3DCommand cmd = existing.Commands[c];
                    if (cmd.Kind != CustomMesh3DCommandKind.RawMesh) {
                        continue;
                    }

                    int repeat = cmd.RadialRepeatCount > 1 ? cmd.RadialRepeatCount : 1;
                    cumulativeVerts += cmd.RawVertexCount * repeat;
                    cumulativeTris += (cmd.RawTriangleCount / 3) * repeat;
                }
            }

            FxMetricsBudget budget = FxMetricsBudget.Resolve(Meta);
            if (cumulativeVerts > budget.MaxCustomMeshVertices || cumulativeTris > budget.MaxCustomMeshTriangles) {
                throw new FxStudioBuildException(
                    $"RawMesh '{spec.Name}' in FX '{Meta.Id}' causes total RawMesh geometry ({cumulativeVerts} verts / {cumulativeTris} tris) " +
                    $"to exceed {Meta.BudgetTier} FxMetricsBudget ({budget.MaxCustomMeshVertices} verts / {budget.MaxCustomMeshTriangles} tris). " +
                    $"Reduce vertex/triangle count, raise Meta.BudgetTier, or configure BudgetOverrides.");
            }
        }

        private void EnsureUniqueCustomShape2DName(string name) {
            if (_customShapes2DByName.ContainsKey(name)) {
                throw new FxStudioBuildException(
                    $"Duplicate CustomShape2D name '{name}' in FX '{Meta.Id}'.");
            }
        }

        private void EnsureUniqueCustomMesh3DName(string name) {
            if (_customMeshes3DByName.ContainsKey(name)) {
                throw new FxStudioBuildException(
                    $"Duplicate CustomMesh3D name '{name}' in FX '{Meta.Id}'.");
            }
        }
    }
}
