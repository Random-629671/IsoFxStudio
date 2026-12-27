using FxStudio.Core;
using FxStudio.Shaders;
using UnityEngine;

namespace FxStudio.Builders {
    public sealed partial class FxCompiledInstance {
        public void SetSocketWorldPosition(FxTrackSocket socket, Vector3 worldPosition) {
            int idx = (int)socket;
            if (idx <= 0 || idx >= SocketCount) {
                return;
            }

            _hasSocketWorldOverride[idx] = true;
            _socketWorldOverrides[idx] = worldPosition;
        }

        public void BindSocketTransform(FxTrackSocket socket, Transform targetTransform) {
            int idx = (int)socket;
            if (idx <= 0 || idx >= SocketCount) {
                return;
            }

            _boundSocketTransforms[idx] = targetTransform;
        }

        public void ClearSocketOverrides() {
            for (int i = 0; i < SocketCount; i++) {
                _hasSocketWorldOverride[i] = false;
                _socketWorldOverrides[i] = Vector3.zero;
                _boundSocketTransforms[i] = null;
            }
        }

        public Vector3 ResolveSocketLocalPosition(FxTrackSocket socket) {
            if (socket == FxTrackSocket.DefaultRoot) {
                return Vector3.zero;
            }

            int idx = (int)socket;
            if (idx > 0 && idx < SocketCount) {
                Transform boundTrans = _boundSocketTransforms[idx];
                if (boundTrans != null) {
                    return RootTransform.InverseTransformPoint(boundTrans.position);
                }

                if (_hasSocketWorldOverride[idx]) {
                    return RootTransform.InverseTransformPoint(_socketWorldOverrides[idx]);
                }
            }

            Vector3 origin = GetAnchorOriginOffset(Blueprint.Meta.AnchorMode);
            Vector3 target = GetSocketDefaultOffsetFromCasterGround(socket);
            return (target - origin) * Blueprint.Scale;
        }

        public Vector3 ResolveImpactWorldPosition() {
            if (_disposed || RootTransform == null) {
                return Vector3.zero;
            }

            int targetCenterIdx = (int)FxTrackSocket.TargetCenter;
            if (_boundSocketTransforms[targetCenterIdx] != null) {
                return _boundSocketTransforms[targetCenterIdx].position;
            }

            if (_hasSocketWorldOverride[targetCenterIdx]) {
                return _socketWorldOverrides[targetCenterIdx];
            }

            int targetFeetIdx = (int)FxTrackSocket.TargetFeet;
            if (_boundSocketTransforms[targetFeetIdx] != null) {
                return _boundSocketTransforms[targetFeetIdx].position + new Vector3(0f, 0.90f * Blueprint.Scale * _runtimeScale, 0f);
            }

            if (_hasSocketWorldOverride[targetFeetIdx]) {
                return _socketWorldOverrides[targetFeetIdx] + new Vector3(0f, 0.90f * Blueprint.Scale * _runtimeScale, 0f);
            }

            FxAnchorMode anchorMode = Blueprint.Meta.AnchorMode;
            if (anchorMode == FxAnchorMode.TargetCenter || anchorMode == FxAnchorMode.CasterCenter) {
                return RootTransform.position;
            }

            return RootTransform.TransformPoint(new Vector3(0f, 0.90f * Blueprint.Scale, 0f));
        }

        public void BindMeshRenderer(MeshRenderer targetRenderer, bool followTransform = true) {
            if (targetRenderer == null) {
                throw new FxStudioBuildException("Target MeshRenderer cannot be null.");
            }

            if (!targetRenderer.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) {
                throw new FxStudioBuildException(
                    $"Target MeshRenderer '{targetRenderer.name}' does not have a valid MeshFilter/sharedMesh.");
            }

            _boundMeshRenderer = targetRenderer;
            _boundMeshFilter = mf;
            _boundSkinnedRenderer = null;
            _boundExternalPoseMesh = null;
            _followBoundRendererTransform = followTransform;
            _hasFrozenAfterimagePose = false;

            ApplyBoundMeshToShells(mf.sharedMesh);
            ApplyTargetMeshToEmitters(targetRenderer, null, null);
            SyncBoundTargetTransform();
        }

        public void BindSkinnedMeshLive(
            SkinnedMeshRenderer sourceSkinned,
            Mesh pooledTargetMesh,
            bool followTransform = true) {
            if (sourceSkinned == null) {
                throw new FxStudioBuildException("Source SkinnedMeshRenderer cannot be null.");
            }

            if (pooledTargetMesh == null) {
                throw new FxStudioBuildException("Pooled target mesh cannot be null for live skinned binding.");
            }

            _boundMeshRenderer = null;
            _boundMeshFilter = null;
            _boundSkinnedRenderer = sourceSkinned;
            _boundExternalPoseMesh = pooledTargetMesh;
            _followBoundRendererTransform = followTransform;
            _hasFrozenAfterimagePose = false;

            sourceSkinned.BakeMesh(pooledTargetMesh, useScale: true);
            ApplyBoundMeshToShells(pooledTargetMesh);
            ApplyTargetMeshToEmitters(null, sourceSkinned, null);
            SyncBoundTargetTransform();
        }

        public void BindSkinnedAfterimageSnapshot(
            SkinnedMeshRenderer sourceSkinned,
            Mesh pooledSnapshotMesh) {
            if (sourceSkinned == null) {
                throw new FxStudioBuildException("Source SkinnedMeshRenderer cannot be null.");
            }

            if (pooledSnapshotMesh == null) {
                throw new FxStudioBuildException("Pooled snapshot mesh cannot be null for afterimage binding.");
            }

            _boundMeshRenderer = null;
            _boundMeshFilter = null;
            _boundSkinnedRenderer = null;
            _boundExternalPoseMesh = pooledSnapshotMesh;
            _followBoundRendererTransform = false;
            _hasFrozenAfterimagePose = true;
            _frozenAfterimageWorldPos = sourceSkinned.transform.position;
            _frozenAfterimageWorldRot = sourceSkinned.transform.rotation;

            sourceSkinned.BakeMesh(pooledSnapshotMesh, useScale: true);
            ApplyBoundMeshToShells(pooledSnapshotMesh);
            ApplyTargetMeshToEmitters(null, null, pooledSnapshotMesh);
            SyncBoundTargetTransform();
        }

        public void RefreshLiveSkinnedPose() {
            if (_disposed || _boundSkinnedRenderer == null || _boundExternalPoseMesh == null) {
                return;
            }

            _boundSkinnedRenderer.BakeMesh(_boundExternalPoseMesh, useScale: true);
        }

        public void ClearTargetRendererBinding() {
            _boundMeshRenderer = null;
            _boundMeshFilter = null;
            _boundSkinnedRenderer = null;
            _boundExternalPoseMesh = null;
            _followBoundRendererTransform = false;
            _hasFrozenAfterimagePose = false;

            for (int i = 0; i < _boundMeshShells.Count; i++) {
                FxCompiledBoundMeshShell shell = _boundMeshShells[i];
                if (shell.MeshFilter != null) {
                    shell.MeshFilter.sharedMesh = shell.FallbackMesh;
                }

                if (shell.Transform != null) {
                    shell.Transform.localPosition = Vector3.zero;
                    shell.Transform.localRotation = Quaternion.identity;
                    shell.Transform.localScale = Vector3.one * Blueprint.Scale;
                }
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                FxCompiledOuterShell os = _outerShells[i];
                if (os.ParentKind != FxOuterShellParentKind.BoundMeshShell || os.MeshFilter == null) {
                    continue;
                }

                if (os.ParentIndex >= 0 && os.ParentIndex < _boundMeshShells.Count) {
                    os.MeshFilter.sharedMesh = _boundMeshShells[os.ParentIndex].FallbackMesh;
                }
            }

            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                if (ce.Spec.EmissionShape != EmissionShapeKind.TargetMesh || ce.ParticleSystem == null) {
                    continue;
                }

                ParticleSystem.ShapeModule shape = ce.ParticleSystem.shape;
                shape.meshRenderer = null;
                shape.skinnedMeshRenderer = null;
                shape.shapeType = ParticleSystemShapeType.Mesh;
                shape.mesh = ce.TargetMeshFallback;
                ce.ParticleSystem.transform.localPosition =
                    (ce.ParentMotionIndex < 0 ? ResolveSocketLocalPosition(ce.Spec.Socket) : Vector3.zero) +
                    ce.Spec.LocalOffset * Blueprint.Scale;
                ce.ParticleSystem.transform.localRotation = Quaternion.Euler(ce.Spec.LocalRotationEuler);
                ce.ParticleSystem.transform.localScale = Vector3.one;
            }
        }

        public void SyncBoundTargetTransform() {
            if (_disposed) {
                return;
            }

            if (_boundMeshRenderer != null && _boundMeshFilter != null && _boundMeshFilter.sharedMesh != null) {
                ApplyBoundMeshToShells(_boundMeshFilter.sharedMesh);
            }

            if (TryGetBoundShellWorldTransform(
                out Vector3 worldPos,
                out Quaternion worldRot,
                out Vector3 baseCompensatedScale)) {
                for (int i = 0; i < _boundMeshShells.Count; i++) {
                    FxCompiledBoundMeshShell shell = _boundMeshShells[i];
                    if (shell.Transform == null || shell.ParentMotionIndex >= 0) {
                        continue;
                    }

                    shell.Transform.SetPositionAndRotation(worldPos, worldRot);
                    shell.Transform.localScale = baseCompensatedScale *
                        Mathf.Max(MinAxisScale, shell.LastEvaluatedScale > 0f ? shell.LastEvaluatedScale : 1f);
                }

                if (_hasFrozenAfterimagePose) {
                    for (int i = 0; i < _emitters.Count; i++) {
                        FxCompiledEmitter ce = _emitters[i];
                        if (ce.Spec.EmissionShape != EmissionShapeKind.TargetMesh ||
                            ce.ParticleSystem == null ||
                            ce.ParentMotionIndex >= 0) {
                            continue;
                        }

                        ce.ParticleSystem.transform.SetPositionAndRotation(worldPos, worldRot);
                        ce.ParticleSystem.transform.localScale = baseCompensatedScale;
                    }
                }
            }
        }

        private bool TryGetBoundShellWorldTransform(
            out Vector3 worldPos,
            out Quaternion worldRot,
            out Vector3 baseCompensatedScale) {
            Vector3 rootLossy = RootTransform.lossyScale;

            if (_boundMeshRenderer != null && _followBoundRendererTransform) {
                Transform targetTrans = _boundMeshRenderer.transform;
                Vector3 worldLossy = targetTrans.lossyScale;
                worldPos = targetTrans.position;
                worldRot = targetTrans.rotation;
                baseCompensatedScale = new Vector3(
                    SafeDivide(worldLossy.x, rootLossy.x),
                    SafeDivide(worldLossy.y, rootLossy.y),
                    SafeDivide(worldLossy.z, rootLossy.z));
                return true;
            }

            if (_boundSkinnedRenderer != null && _followBoundRendererTransform) {
                Transform targetTrans = _boundSkinnedRenderer.transform;
                worldPos = targetTrans.position;
                worldRot = targetTrans.rotation;
                baseCompensatedScale = new Vector3(
                    SafeDivide(1f, rootLossy.x),
                    SafeDivide(1f, rootLossy.y),
                    SafeDivide(1f, rootLossy.z));
                return true;
            }

            if (_hasFrozenAfterimagePose) {
                worldPos = _frozenAfterimageWorldPos;
                worldRot = _frozenAfterimageWorldRot;
                baseCompensatedScale = new Vector3(
                    SafeDivide(1f, rootLossy.x),
                    SafeDivide(1f, rootLossy.y),
                    SafeDivide(1f, rootLossy.z));
                return true;
            }

            worldPos = Vector3.zero;
            worldRot = Quaternion.identity;
            baseCompensatedScale = Vector3.one;
            return false;
        }

        private void ApplyBoundMeshToShells(Mesh mesh) {
            for (int i = 0; i < _boundMeshShells.Count; i++) {
                if (_boundMeshShells[i].MeshFilter != null) {
                    _boundMeshShells[i].MeshFilter.sharedMesh = mesh;
                }
            }

            for (int i = 0; i < _outerShells.Count; i++) {
                if (_outerShells[i].ParentKind == FxOuterShellParentKind.BoundMeshShell &&
                    _outerShells[i].MeshFilter != null) {
                    _outerShells[i].MeshFilter.sharedMesh = mesh;
                }
            }
        }

        private void ApplyTargetMeshToEmitters(
            MeshRenderer meshRenderer,
            SkinnedMeshRenderer skinnedRenderer,
            Mesh staticSnapshotMesh) {
            for (int i = 0; i < _emitters.Count; i++) {
                FxCompiledEmitter ce = _emitters[i];
                if (ce.Spec.EmissionShape != EmissionShapeKind.TargetMesh || ce.ParticleSystem == null) {
                    continue;
                }

                ParticleSystem.ShapeModule shape = ce.ParticleSystem.shape;
                shape.meshRenderer = null;
                shape.skinnedMeshRenderer = null;

                if (meshRenderer != null) {
                    shape.shapeType = ParticleSystemShapeType.MeshRenderer;
                    shape.meshRenderer = meshRenderer;
                } else if (skinnedRenderer != null) {
                    shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
                    shape.skinnedMeshRenderer = skinnedRenderer;
                } else if (staticSnapshotMesh != null) {
                    shape.shapeType = ParticleSystemShapeType.Mesh;
                    shape.mesh = staticSnapshotMesh;
                }
            }
        }

        private void EvaluateBoundMeshShell(
            FxCompiledBoundMeshShell shell,
            float elapsedSeconds,
            float normalizedTime) {
            if (shell.Renderer == null || shell.Transform == null) {
                return;
            }

            if (shell.IsMuted) {
                shell.Renderer.enabled = false;
                shell.LastEvaluatedActive = false;
                return;
            }

            BoundMeshShellSpec spec = shell.Spec;
            EnsureTrackSharedMaterialBound(
                shell.Renderer,
                shell.ResolvedCustomShaderKey,
                spec.CustomShaderBlendMode);

            float trackDur = Mathf.Max(0.01f, spec.Duration);
            float aftermathDur = spec.Looping ? 0f : Mathf.Max(0f, spec.AftermathTailDuration);
            float totalDur = trackDur + aftermathDur;
            float localTime = elapsedSeconds - spec.StartTime;
            bool withinTime = spec.Looping || (localTime >= 0f && localTime <= totalDur);
            bool active = !_isEmittingStopped
                ? withinTime
                : (_stopFadeAlphaMultiplier > 1e-4f && withinTime);

            shell.Renderer.enabled = active;
            shell.LastEvaluatedActive = active;
            if (!active) {
                return;
            }

            float norm;
            float scaleCurveVal;
            float alphaCurveVal;
            float extrudeMul = 1f;
            float sinkProgress = 0f;

            if (!spec.Looping && aftermathDur > 0f && localTime > trackDur) {
                float aftermathU = Mathf.Clamp01((localTime - trackDur) / aftermathDur);
                norm = 1f;
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(1f)) : 1f;
                alphaCurveVal = ComputeAftermathFadeAlpha(spec.AlphaCurve, aftermathU);
                if (spec.ExtrudeCurve != null) {
                    extrudeMul = spec.ExtrudeCurve.Evaluate(1f);
                }

                if (spec.AftermathSinkIntoGround) {
                    sinkProgress = aftermathU * aftermathU;
                }
            } else {
                norm = spec.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, localTime), trackDur) / trackDur
                    : Mathf.Clamp01(localTime / trackDur);
                scaleCurveVal = spec.ScaleCurve != null ? Mathf.Max(MinAxisScale, spec.ScaleCurve.Evaluate(norm)) : 1f;
                alphaCurveVal = spec.AlphaCurve != null ? spec.AlphaCurve.Evaluate(norm) : 1f;
                if (spec.ExtrudeCurve != null) {
                    extrudeMul = spec.ExtrudeCurve.Evaluate(norm);
                }
            }

            float sx = spec.ScaleCurveX != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveX.Evaluate(norm)) : 1f;
            float sy = spec.ScaleCurveY != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveY.Evaluate(norm)) : 1f;
            float sz = spec.ScaleCurveZ != null ? Mathf.Max(MinAxisScale, spec.ScaleCurveZ.Evaluate(norm)) : 1f;
            var curveScale3D = new Vector3(sx, sy, sz);

            float rx = spec.RotationCurveX != null ? spec.RotationCurveX.Evaluate(norm) : 0f;
            float ry = spec.RotationCurveY != null ? spec.RotationCurveY.Evaluate(norm) : 0f;
            float rz = spec.RotationCurveZ != null ? spec.RotationCurveZ.Evaluate(norm) : 0f;
            Quaternion curveRot = Quaternion.Euler(rx, ry, rz);

            float finalAlpha = spec.Alpha * alphaCurveVal * _stopFadeAlphaMultiplier;
            float effExtrude = spec.ShellExtrude * extrudeMul * Blueprint.Scale * _runtimeScale;

            shell.LastEvaluatedAlpha = finalAlpha;
            shell.LastEvaluatedScale = scaleCurveVal;
            shell.LastEvaluatedExtrude = effExtrude;
            shell.LastEvaluatedLocalTime = localTime;
            shell.LastEvaluatedDuration = trackDur;

            if (TryGetBoundShellWorldTransform(
                out Vector3 worldPos,
                out Quaternion worldRot,
                out Vector3 baseCompensatedScale)) {
                if (shell.ParentMotionIndex < 0) {
                    float worldSinkY = -0.55f * Blueprint.Scale * _runtimeScale * sinkProgress;
                    Vector3 anchorWorld = worldPos + new Vector3(0f, worldSinkY, 0f);
                    Vector3 finalScale = Vector3.Scale(baseCompensatedScale, curveScale3D) * Mathf.Max(MinAxisScale, scaleCurveVal);
                    finalScale.x = Mathf.Max(MinAxisScale, finalScale.x);
                    finalScale.y = Mathf.Max(MinAxisScale, finalScale.y);
                    finalScale.z = Mathf.Max(MinAxisScale, finalScale.z);
                    Quaternion finalRot = worldRot * curveRot;
                    if (spec.PivotOffset.sqrMagnitude > 1e-8f) {
                        Vector3 pivotWorld = anchorWorld + worldRot * Vector3.Scale(spec.PivotOffset, baseCompensatedScale);
                        shell.Transform.SetPositionAndRotation(
                            pivotWorld + finalRot * Vector3.Scale(-spec.PivotOffset, finalScale),
                            finalRot);
                    } else {
                        shell.Transform.SetPositionAndRotation(anchorWorld, finalRot);
                    }

                    shell.Transform.localScale = finalScale;
                }
            } else {
                Vector3 baseScale = Vector3.one * Blueprint.Scale;
                Vector3 finalScale = curveScale3D * (Blueprint.Scale * scaleCurveVal);
                finalScale.x = Mathf.Max(MinAxisScale, finalScale.x);
                finalScale.y = Mathf.Max(MinAxisScale, finalScale.y);
                finalScale.z = Mathf.Max(MinAxisScale, finalScale.z);
                if (shell.ParentMotionIndex < 0) {
                    Vector3 socketOffset = ResolveSocketLocalPosition(spec.Socket);
                    float localSinkY = -0.55f * Blueprint.Scale * sinkProgress;
                    Vector3 anchorPos = socketOffset + new Vector3(0f, localSinkY, 0f);
                    if (spec.PivotOffset.sqrMagnitude > 1e-8f) {
                        Vector3 pivotLocal = anchorPos + Vector3.Scale(spec.PivotOffset, baseScale);
                        shell.Transform.localPosition = pivotLocal + curveRot * Vector3.Scale(-spec.PivotOffset, finalScale);
                    } else {
                        shell.Transform.localPosition = anchorPos;
                    }
                }

                shell.Transform.localRotation = curveRot;
                shell.Transform.localScale = finalScale;
            }

            float effectiveProgress = _hasProgressOverride ? _overrideProgress01 : norm;
            float sweepEnd = spec.SweepProgressCurve != null ? Mathf.Clamp01(spec.SweepProgressCurve.Evaluate(norm)) : 1f;
            float sweepStart = spec.TailProgressCurve != null ? Mathf.Clamp01(spec.TailProgressCurve.Evaluate(norm)) : 0f;
            float sweepSoftness = spec.SweepSoftness > 1e-4f ? spec.SweepSoftness : 0.06f;

            ApplyShellShaderProperties(
                shell.Renderer,
                spec.Name,
                parentTrackName: null,
                shell.ResolvedCustomShaderKey,
                spec.CustomShaderParams,
                spec.ColorRole,
                spec.HasExplicitColor,
                spec.ExplicitColor,
                spec.HasExplicitColor ? spec.ColorHdrMultiplier : spec.HdrMultiplier,
                finalAlpha,
                elapsedSeconds,
                effectiveProgress,
                spec.FresnelPower,
                spec.ScrollSpeedU,
                spec.ScrollSpeedV,
                spec.NoiseScale,
                spec.ErosionAmount,
                spec.DepthFadeDistance,
                spec.FlowStrength,
                spec.FlowSpeed,
                spec.DarkCoreContrast,
                spec.TwoSided,
                spec.UvWrapMode,
                spec.UvTiling,
                spec.UvScrollSpeed,
                spec.UvSwirlOrWarp,
                shell.CustomShapeTexture,
                spec.ShapeAccentStrength,
                shell.CustomShape2Texture,
                spec.Shape2AccentStrength,
                spec.ZWriteOverride,
                sweepStart,
                sweepEnd,
                sweepSoftness,
                (float)spec.RevealClipAxis);
        }

        private void EvaluateOuterShell(
            FxCompiledOuterShell os,
            float elapsedSeconds,
            float normalizedTime) {
            if (os.Renderer == null || os.Transform == null) {
                return;
            }

            if (os.IsMuted) {
                os.Renderer.enabled = false;
                return;
            }

            EnsureTrackSharedMaterialBound(
                os.Renderer,
                os.ResolvedCustomShaderKey,
                os.CustomShaderBlendMode);

            bool parentActive = false;
            float parentAlpha = 0f;
            float parentLocalTime = 0f;
            float parentDuration = EffectiveDuration;
            bool parentLooping = Blueprint.Meta.IsLooping;
            float parentExtrude = 0f;

            switch (os.ParentKind) {
                case FxOuterShellParentKind.Shield: {
                    if (os.ParentIndex < 0 || os.ParentIndex >= _shields.Count) {
                        os.Renderer.enabled = false;
                        return;
                    }

                    FxCompiledShield p = _shields[os.ParentIndex];
                    parentActive = p.LastEvaluatedActive;
                    parentAlpha = p.LastEvaluatedAlpha;
                    parentLocalTime = p.LastEvaluatedLocalTime;
                    parentDuration = Mathf.Max(0.01f, p.LastEvaluatedDuration);
                    break;
                }
                case FxOuterShellParentKind.Mesh3D: {
                    if (os.ParentIndex < 0 || os.ParentIndex >= _meshes3D.Count) {
                        os.Renderer.enabled = false;
                        return;
                    }

                    FxCompiledMesh3D p = _meshes3D[os.ParentIndex];
                    parentActive = p.LastEvaluatedActive;
                    parentAlpha = p.LastEvaluatedAlpha;
                    parentLocalTime = p.LastEvaluatedLocalTime;
                    parentDuration = Mathf.Max(0.01f, p.LastEvaluatedDuration);
                    parentLooping = p.Spec.Looping;
                    break;
                }
                case FxOuterShellParentKind.BoundMeshShell: {
                    if (os.ParentIndex < 0 || os.ParentIndex >= _boundMeshShells.Count) {
                        os.Renderer.enabled = false;
                        return;
                    }

                    FxCompiledBoundMeshShell p = _boundMeshShells[os.ParentIndex];
                    parentActive = p.LastEvaluatedActive;
                    parentAlpha = p.LastEvaluatedAlpha;
                    parentLocalTime = p.LastEvaluatedLocalTime;
                    parentDuration = Mathf.Max(0.01f, p.LastEvaluatedDuration);
                    parentLooping = p.Spec.Looping;
                    parentExtrude = p.LastEvaluatedExtrude;
                    break;
                }
            }

            if (!parentActive || parentAlpha <= 1e-4f) {
                os.Renderer.enabled = false;
                return;
            }

            float shellAlpha;
            float shellFresnel;
            float shellExtrude;
            float shellScaleMul;

            if (os.IsEcho && os.EchoSpec != null) {
                if (!EvaluatePulseEchoWave(
                    os.EchoSpec,
                    os.EchoIndex,
                    parentLocalTime,
                    parentDuration,
                    parentLooping,
                    os.ParentKind == FxOuterShellParentKind.BoundMeshShell,
                    parentExtrude,
                    Blueprint.Scale * _runtimeScale,
                    out shellScaleMul,
                    out shellAlpha,
                    out shellExtrude)) {
                    os.Renderer.enabled = false;
                    return;
                }

                shellAlpha *= parentAlpha;
                shellFresnel = ResolveParentFresnel(os.ParentKind, os.ParentIndex);
            } else if (os.ShellSpec != null) {
                shellScaleMul = os.ShellSpec.ScaleMultiplier;
                shellAlpha = parentAlpha * os.ShellSpec.AlphaMultiplier;
                shellFresnel = os.ShellSpec.FresnelPower;
                shellExtrude = parentExtrude + os.ShellSpec.ExtrudeMeters * Blueprint.Scale * _runtimeScale;
            } else {
                os.Renderer.enabled = false;
                return;
            }

            if (shellAlpha <= 1e-4f) {
                os.Renderer.enabled = false;
                return;
            }

            os.Renderer.enabled = true;
            os.Transform.localScale = Vector3.one * Mathf.Max(MinAxisScale, shellScaleMul);
            CopyParentParametersToShellMpb(os, shellAlpha, shellFresnel, shellExtrude, elapsedSeconds, normalizedTime);
        }

        private void CopyParentParametersToShellMpb(
            FxCompiledOuterShell os,
            float shellAlpha,
            float shellFresnel,
            float shellExtrude,
            float elapsedSeconds,
            float normalizedTime) {
            if (os.ParentKind == FxOuterShellParentKind.Shield) {
                ShieldSpec s = _shields[os.ParentIndex].Spec;
                ApplyShellShaderProperties(
                    os.Renderer,
                    os.Name,
                    os.ParentTrackName,
                    os.ResolvedCustomShaderKey,
                    os.CustomShaderParams,
                    s.ColorRole,
                    s.HasExplicitColor,
                    s.ExplicitColor,
                    s.HasExplicitColor ? s.ColorHdrMultiplier : s.HdrMultiplier,
                    shellAlpha,
                    elapsedSeconds,
                    normalizedTime,
                    shellFresnel,
                    0.35f,
                    s.PulseSpeed,
                    4.0f,
                    0.2f,
                    s.ContactRimWidth,
                    0f,
                    1f,
                    0f,
                    twoSided: false,
                    s.UvWrapMode,
                    s.UvTiling,
                    s.UvScrollSpeed,
                    s.UvSwirlOrWarp,
                    os.CustomShapeTexture,
                    s.ShapeAccentStrength,
                    os.CustomShape2Texture,
                    s.Shape2AccentStrength,
                    os.ZWriteOverride,
                    0f,
                    1f,
                    0.06f,
                    0f);
            } else if (os.ParentKind == FxOuterShellParentKind.Mesh3D) {
                Mesh3DSpec m = _meshes3D[os.ParentIndex].Spec;
                float norm = m.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, elapsedSeconds - m.StartTime), Mathf.Max(0.01f, m.Duration)) / Mathf.Max(0.01f, m.Duration)
                    : Mathf.Clamp01((elapsedSeconds - m.StartTime) / Mathf.Max(0.01f, m.Duration));
                float sweepEnd = m.SweepProgressCurve != null ? Mathf.Clamp01(m.SweepProgressCurve.Evaluate(norm)) : 1f;
                float sweepStart = m.TailProgressCurve != null ? Mathf.Clamp01(m.TailProgressCurve.Evaluate(norm)) : 0f;
                float sweepSoft = m.SweepSoftness > 1e-4f ? m.SweepSoftness : 0.06f;
                ApplyShellShaderProperties(
                    os.Renderer,
                    os.Name,
                    os.ParentTrackName,
                    os.ResolvedCustomShaderKey,
                    os.CustomShaderParams,
                    m.ColorRole,
                    m.HasExplicitColor,
                    m.ExplicitColor,
                    m.HasExplicitColor ? m.ColorHdrMultiplier : m.HdrMultiplier,
                    shellAlpha,
                    elapsedSeconds,
                    normalizedTime,
                    shellFresnel,
                    m.ScrollSpeedU,
                    m.ScrollSpeedV,
                    m.NoiseScale,
                    m.ErosionAmount,
                    m.DepthFadeDistance,
                    m.FlowStrength,
                    m.FlowSpeed,
                    m.DarkCoreContrast,
                    m.TwoSided,
                    m.UvWrapMode,
                    m.UvTiling,
                    m.UvScrollSpeed,
                    m.UvSwirlOrWarp,
                    os.CustomShapeTexture,
                    m.ShapeAccentStrength,
                    os.CustomShape2Texture,
                    m.Shape2AccentStrength,
                    os.ZWriteOverride,
                    sweepStart,
                    sweepEnd,
                    sweepSoft,
                    (float)m.RevealClipAxis);
            } else {
                BoundMeshShellSpec b = _boundMeshShells[os.ParentIndex].Spec;
                float norm = b.Looping
                    ? Mathf.Repeat(Mathf.Max(0f, elapsedSeconds - b.StartTime), Mathf.Max(0.01f, b.Duration)) / Mathf.Max(0.01f, b.Duration)
                    : Mathf.Clamp01((elapsedSeconds - b.StartTime) / Mathf.Max(0.01f, b.Duration));
                float sweepEnd = b.SweepProgressCurve != null ? Mathf.Clamp01(b.SweepProgressCurve.Evaluate(norm)) : 1f;
                float sweepStart = b.TailProgressCurve != null ? Mathf.Clamp01(b.TailProgressCurve.Evaluate(norm)) : 0f;
                float sweepSoft = b.SweepSoftness > 1e-4f ? b.SweepSoftness : 0.06f;
                ApplyShellShaderProperties(
                    os.Renderer,
                    os.Name,
                    os.ParentTrackName,
                    os.ResolvedCustomShaderKey,
                    os.CustomShaderParams,
                    b.ColorRole,
                    b.HasExplicitColor,
                    b.ExplicitColor,
                    b.HasExplicitColor ? b.ColorHdrMultiplier : b.HdrMultiplier,
                    shellAlpha,
                    elapsedSeconds,
                    normalizedTime,
                    shellFresnel,
                    b.ScrollSpeedU,
                    b.ScrollSpeedV,
                    b.NoiseScale,
                    b.ErosionAmount,
                    b.DepthFadeDistance,
                    b.FlowStrength,
                    b.FlowSpeed,
                    b.DarkCoreContrast,
                    b.TwoSided,
                    b.UvWrapMode,
                    b.UvTiling,
                    b.UvScrollSpeed,
                    b.UvSwirlOrWarp,
                    os.CustomShapeTexture,
                    b.ShapeAccentStrength,
                    os.CustomShape2Texture,
                    b.Shape2AccentStrength,
                    os.ZWriteOverride,
                    sweepStart,
                    sweepEnd,
                    sweepSoft,
                    (float)b.RevealClipAxis);
            }
        }

        private float ResolveParentFresnel(FxOuterShellParentKind kind, int idx) {
            return kind switch {
                FxOuterShellParentKind.Shield => _shields[idx].Spec.FresnelPower,
                FxOuterShellParentKind.Mesh3D => _meshes3D[idx].Spec.FresnelPower,
                FxOuterShellParentKind.BoundMeshShell => _boundMeshShells[idx].Spec.FresnelPower,
                _ => 2.5f
            };
        }

        private void ApplyShellShaderProperties(
            MeshRenderer renderer,
            string trackName,
            string parentTrackName,
            string resolvedCustomShaderKey,
            Vector4 customShaderParams,
            PaletteColorRole colorRole,
            bool hasExplicitColor,
            Color explicitColor,
            float hdrMultiplier,
            float alpha,
            float elapsedSeconds,
            float progress01,
            float fresnelPower,
            float scrollU,
            float scrollV,
            float noiseScale,
            float erosion,
            float depthFade,
            float flowStrength,
            float flowSpeed,
            float darkCoreContrast,
            bool twoSided,
            UvWrapMode uvWrapMode,
            Vector2 uvTiling,
            Vector2 uvScrollSpeed,
            float uvSwirlOrWarp,
            Texture2D customShapeTex,
            float shapeAccentStrength,
            Texture2D customShape2Tex,
            float shape2AccentStrength,
            bool? zWriteOverride,
            float sweepStart,
            float sweepEnd,
            float sweepSoftness,
            float uvClipAxis) {
            float baseHdr = HasPalette ? _activePalette.HdrIntensity : 1f;
            float hdrIntensity = baseHdr * hdrMultiplier;

            _sharedMpb.Clear();
            if (HasPalette) {
                ShaderRecipeRegistry.ApplyPaletteToBlock(_sharedMpb, in _activePalette, alpha);
                if (hasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, explicitColor);
                } else if (colorRole != PaletteColorRole.White) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, _activePalette.GetRoleColor(colorRole));
                }
            } else {
                ShaderRecipeRegistry.ApplyNoPaletteToBlock(_sharedMpb, hdrIntensity, alpha);
                if (hasExplicitColor) {
                    _sharedMpb.SetColor(ShaderRecipeRegistry.PropMidColor, explicitColor);
                }
            }

            float floorWorldY = GetFloorSurfaceWorldY();

            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxTime, elapsedSeconds);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFxProgress, progress01);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFresnelPower, fresnelPower);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeedU, scrollU);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropScrollSpeed, scrollV);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropNoiseScale, noiseScale);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropErosion, erosion);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDepthFade, depthFade);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowStrength, flowStrength);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropFlowSpeed, flowSpeed);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropDarkCoreContrast, darkCoreContrast);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropCullMode, twoSided ? 0f : 2f);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvWrapMode, (float)uvWrapMode);
            _sharedMpb.SetVector(
                ShaderRecipeRegistry.PropUvTilingScroll,
                new Vector4(uvTiling.x, uvTiling.y, uvScrollSpeed.x, uvScrollSpeed.y));
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvSwirlWarp, uvSwirlOrWarp);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepStart, sweepStart);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepEnd, sweepEnd);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropSweepSoftness, sweepSoftness);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUvClipAxis, uvClipAxis);
            _sharedMpb.SetFloat(ShaderRecipeRegistry.PropHdrIntensity, hdrIntensity);

            if (customShapeTex != null) {
                _sharedMpb.SetTexture(ShaderRecipeRegistry.PropShapeTex, customShapeTex);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropUseCustomShape, 1f);
                _sharedMpb.SetFloat(ShaderRecipeRegistry.PropShapeAccentStrength, shapeAccentStrength);
            }

            ApplySecondaryShapeToBlock(_sharedMpb, customShape2Tex, shape2AccentStrength);
            if (!string.IsNullOrEmpty(parentTrackName) && !string.Equals(parentTrackName, trackName, System.StringComparison.Ordinal)) {
                ApplyUserUniformsToBlock(_sharedMpb, parentTrackName);
            }

            ApplyCustomShaderCommonBlock(_sharedMpb, trackName, resolvedCustomShaderKey, customShaderParams, floorWorldY, zWriteOverride);
            renderer.SetPropertyBlock(_sharedMpb);
        }

        public static bool EvaluatePulseEchoWave(
            PulseEchoSpec echo,
            int echoIndex,
            float parentLocalTime,
            float parentDuration,
            bool isLooping,
            bool extrudeOnly,
            float parentExtrudeMeters,
            float worldScale,
            out float outScaleMul,
            out float outAlphaMul,
            out float outExtrudeMeters) {
            return EvaluatePulseEchoWave(
                echo.EchoCount,
                echo.IntervalSeconds,
                echo.EndScaleMultiplier,
                echo.StartAlpha,
                echoIndex,
                parentLocalTime,
                parentDuration,
                isLooping,
                extrudeOnly,
                parentExtrudeMeters,
                worldScale,
                out outScaleMul,
                out outAlphaMul,
                out outExtrudeMeters);
        }

        public static bool EvaluatePulseEchoWave(
            int echoCount,
            float intervalSeconds,
            float endScaleMultiplier,
            float startAlpha,
            int echoIndex,
            float parentLocalTime,
            float parentDuration,
            bool isLooping,
            bool extrudeOnly,
            float parentExtrudeMeters,
            float worldScale,
            out float outScaleMul,
            out float outAlphaMul,
            out float outExtrudeMeters) {
            int count = Mathf.Max(1, echoCount);
            float interval = Mathf.Max(0.02f, intervalSeconds);
            float safeDur = Mathf.Max(0.02f, parentDuration);
            float u;

            if (isLooping) {
                float rawPeriod = count * interval;
                int cycles = Mathf.Max(1, Mathf.RoundToInt(safeDur / rawPeriod));
                float loopPeriod = safeDur / cycles;
                float phaseOffset = echoIndex / (float)count;
                u = Mathf.Repeat(Mathf.Max(0f, parentLocalTime) / loopPeriod + phaseOffset, 1f);
            } else {
                float echoStart = echoIndex * interval;
                float echoLife = Mathf.Max(0.14f, interval * 1.5f);
                if (parentLocalTime < echoStart || parentLocalTime > echoStart + echoLife) {
                    outScaleMul = 1f;
                    outAlphaMul = 0f;
                    outExtrudeMeters = parentExtrudeMeters;
                    return false;
                }

                u = Mathf.Clamp01((parentLocalTime - echoStart) / echoLife);
            }

            float inv = 1f - u;
            float easedOut = 1f - inv * inv;
            float fadeIn = Mathf.Clamp01(u / 0.10f);
            float fadeOut = 1f - u;

            outAlphaMul = startAlpha * fadeIn * fadeOut;
            if (extrudeOnly) {
                outScaleMul = 1f;
                outExtrudeMeters = parentExtrudeMeters + Mathf.Max(0f, endScaleMultiplier - 1f) * 0.28f * easedOut * worldScale;
            } else {
                outScaleMul = Mathf.Lerp(1f, endScaleMultiplier, easedOut);
                outExtrudeMeters = parentExtrudeMeters;
            }

            return outAlphaMul > 1e-4f;
        }

        private static Vector3 GetAnchorOriginOffset(FxAnchorMode anchorMode) {
            return anchorMode switch {
                FxAnchorMode.OriginGround => Vector3.zero,
                FxAnchorMode.CasterCenter => new Vector3(0f, 0.95f, 0f),
                FxAnchorMode.CasterWeaponTip => new Vector3(0.30f, 0.86f, 0.55f),
                FxAnchorMode.TargetFeet => new Vector3(0f, 0f, 1.9f),
                FxAnchorMode.TargetCenter => new Vector3(0f, 0.95f, 1.9f),
                FxAnchorMode.CasterToTargetRay => Vector3.zero,
                _ => Vector3.zero
            };
        }

        private static Vector3 GetSocketDefaultOffsetFromCasterGround(FxTrackSocket socket) {
            return socket switch {
                FxTrackSocket.DefaultRoot => Vector3.zero,
                FxTrackSocket.OriginGround => Vector3.zero,
                FxTrackSocket.CasterCenter => new Vector3(0f, 0.95f, 0f),
                FxTrackSocket.CasterWeaponTip => new Vector3(0.30f, 0.86f, 0.55f),
                FxTrackSocket.TargetFeet => new Vector3(0f, 0f, 1.9f),
                FxTrackSocket.TargetCenter => new Vector3(0f, 0.95f, 1.9f),
                _ => Vector3.zero
            };
        }

        private static float SafeDivide(float num, float den) {
            return Mathf.Abs(den) > 1e-5f ? num / den : num;
        }
    }
}
