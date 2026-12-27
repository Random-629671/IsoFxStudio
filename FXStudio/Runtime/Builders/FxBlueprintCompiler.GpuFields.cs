using System;
using FxStudio.Core;
using FxStudio.Shapes;
using UnityEngine;
using UnityEngine.Rendering;

namespace FxStudio.Builders {
    public static partial class FxBlueprintCompiler {
        private static FxCompiledGpuField BuildGpuFieldObject(
            GpuFieldSpec spec,
            FxBlueprint bp,
            float scale,
            Transform parent,
            FxCompiledInstance owner,
            int parentMotionIndex,
            int fieldOrderIndex,
            uint seed) {
            if (spec.Count < 1 || spec.Count > GpuFieldSpec.MaxParticleCount) {
                throw new FxStudioBuildException(
                    $"GpuField '{spec.Name}' in FX '{bp.Meta.Id}' count must be in [1, {GpuFieldSpec.MaxParticleCount}], got {spec.Count}.",
                    spec.Name,
                    "GpuField",
                    "Build");
            }

            if (string.IsNullOrWhiteSpace(spec.CustomShaderName)) {
                throw new FxStudioBuildException(
                    $"GpuField '{spec.Name}' in FX '{bp.Meta.Id}' must specify .CustomShader(shaderName, blendMode).",
                    spec.Name,
                    "GpuField",
                    "Build");
            }

            if (spec.CustomSampler == null) {
                throw new FxStudioBuildException(
                    $"GpuField '{spec.Name}' in FX '{bp.Meta.Id}' must call .FillCustom(sampler) with a non-null sampler.",
                    spec.Name,
                    "GpuField",
                    "Build");
            }

            if (spec.HasExplicitColor) {
                FxValidate.Finite(spec.ExplicitColor, nameof(spec.ExplicitColor), spec.Name, "GpuField");
                FxValidate.NonNegative(spec.ColorHdrMultiplier, nameof(spec.ColorHdrMultiplier), spec.Name, "GpuField");
            } else if (!bp.HasPalette && spec.HasExplicitColorRole) {
                throw new FxStudioBuildException(
                    $"GpuField '{spec.Name}' in FX '{bp.Meta.Id}' uses .ColorRole(...) without .Color(...), but no FxPalette was supplied.",
                    spec.Name,
                    "GpuField",
                    "Build");
            }

            Texture2D customShapeTex = null;
            if (!string.IsNullOrEmpty(spec.CustomShapeName)) {
                ShapeTextureHandle shapeHandle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShapeName,
                    "GpuField",
                    spec.Name,
                    owner,
                    out _);
                customShapeTex = shapeHandle.Texture;
            }

            Texture2D customShape2Tex = null;
            if (!string.IsNullOrEmpty(spec.CustomShape2Name)) {
                ShapeTextureHandle shape2Handle = ResolveAndAcquireCustomShape2D(
                    bp,
                    spec.CustomShape2Name,
                    "GpuField",
                    spec.Name,
                    owner,
                    out _);
                customShape2Tex = shape2Handle.Texture;
            }

            Material sharedMat = ResolveTrackSharedMaterial(
                bp,
                "GpuField",
                spec.Name,
                spec.CustomShaderName,
                spec.CustomShaderBlendMode,
                out string resolvedCustomShaderKey);

            uint trackSalt = FxRng.HashString(spec.Name) ^ (uint)((fieldOrderIndex + 1) * 6151);
            Mesh fieldMesh = BuildGpuFieldMesh(spec, scale, seed, trackSalt, out Bounds localBounds);
            owner.RegisterOwnedMesh(fieldMesh);

            var go = new GameObject($"GpuField_{spec.Name}");
            go.transform.SetParent(parent, worldPositionStays: false);
            Vector3 socketOffset = parentMotionIndex < 0
                ? owner.ResolveSocketLocalPosition(spec.Socket)
                : Vector3.zero;
            go.transform.localPosition = socketOffset + spec.LocalOffset * scale;
            go.transform.localRotation = Quaternion.Euler(spec.LocalRotationEuler);
            go.transform.localScale = Vector3.one;

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = fieldMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = sharedMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.localBounds = localBounds;

            return new FxCompiledGpuField {
                Spec = spec,
                Transform = go.transform,
                MeshFilter = filter,
                Renderer = renderer,
                Mesh = fieldMesh,
                LocalBounds = localBounds,
                CustomShapeTexture = customShapeTex,
                CustomShape2Texture = customShape2Tex,
                ResolvedCustomShaderKey = resolvedCustomShaderKey,
                TrackSalt = trackSalt,
                ParentMotionIndex = parentMotionIndex
            };
        }

        private static Mesh BuildGpuFieldMesh(
            GpuFieldSpec spec,
            float scale,
            uint seed,
            uint trackSalt,
            out Bounds outLocalBounds) {
            int count = Mathf.Clamp(spec.Count, 1, GpuFieldSpec.MaxParticleCount);
            int vertCount = count * 4;
            int indexCount = count * 6;

            var vertices = new Vector3[vertCount];
            var normals = new Vector3[vertCount];
            var colors = new Color[vertCount];
            var uv0 = new Vector2[vertCount];
            var uv1 = new Vector4[vertCount];
            var uv2 = new Vector4[vertCount];
            var indices = new int[indexCount];

            Vector3 minSamplePos = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 maxSamplePos = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            float maxSampleSize = 0.05f;
            float maxSampleSpeed = 0f;

            for (int i = 0; i < count; i++) {
                GpuFieldParticleSample sample = spec.CustomSampler(i);
                ValidateFiniteSample(spec.Name, i, in sample);

                Vector3 scaledPos = sample.Position * scale;
                Vector3 scaledVel = sample.Velocity * scale;
                float speed = scaledVel.magnitude;
                float scaledSize = Mathf.Max(0.002f, sample.Size * scale);
                float lifetime = Mathf.Max(0.01f, sample.Lifetime);
                float seed01 = Mathf.Repeat(sample.RandomSeed01, 1f);
                float tierId = sample.TierId;
                Color col = sample.Color;

                minSamplePos = Vector3.Min(minSamplePos, scaledPos);
                maxSamplePos = Vector3.Max(maxSamplePos, scaledPos);
                if (scaledSize > maxSampleSize) {
                    maxSampleSize = scaledSize;
                }

                if (speed > maxSampleSpeed) {
                    maxSampleSpeed = speed;
                }

                int vBase = i * 4;
                vertices[vBase + 0] = scaledPos;
                vertices[vBase + 1] = scaledPos;
                vertices[vBase + 2] = scaledPos;
                vertices[vBase + 3] = scaledPos;

                normals[vBase + 0] = Vector3.up;
                normals[vBase + 1] = Vector3.up;
                normals[vBase + 2] = Vector3.up;
                normals[vBase + 3] = Vector3.up;

                colors[vBase + 0] = col;
                colors[vBase + 1] = col;
                colors[vBase + 2] = col;
                colors[vBase + 3] = col;

                uv0[vBase + 0] = new Vector2(-0.5f, -0.5f);
                uv0[vBase + 1] = new Vector2(0.5f, -0.5f);
                uv0[vBase + 2] = new Vector2(0.5f, 0.5f);
                uv0[vBase + 3] = new Vector2(-0.5f, 0.5f);

                var velAttr = new Vector4(scaledVel.x, scaledVel.y, scaledVel.z, speed);
                var metaAttr = new Vector4(scaledSize, lifetime, seed01, tierId);

                uv1[vBase + 0] = velAttr;
                uv1[vBase + 1] = velAttr;
                uv1[vBase + 2] = velAttr;
                uv1[vBase + 3] = velAttr;

                uv2[vBase + 0] = metaAttr;
                uv2[vBase + 1] = metaAttr;
                uv2[vBase + 2] = metaAttr;
                uv2[vBase + 3] = metaAttr;

                int iBase = i * 6;
                indices[iBase + 0] = vBase + 0;
                indices[iBase + 1] = vBase + 3;
                indices[iBase + 2] = vBase + 2;
                indices[iBase + 3] = vBase + 0;
                indices[iBase + 4] = vBase + 2;
                indices[iBase + 5] = vBase + 1;
            }

            outLocalBounds = ComputeConservativeGpuFieldBounds(
                spec,
                scale,
                minSamplePos,
                maxSamplePos,
                maxSampleSize,
                maxSampleSpeed);

            var mesh = new Mesh {
                name = $"FxStudio_GpuField_{spec.Name}",
                indexFormat = IndexFormat.UInt16
            };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.colors = colors;
            mesh.uv = uv0;
            mesh.SetUVs(1, uv1);
            mesh.SetUVs(2, uv2);
            mesh.triangles = indices;
            mesh.bounds = outLocalBounds;
            return mesh;
        }

        private static Bounds ComputeConservativeGpuFieldBounds(
            GpuFieldSpec spec,
            float scale,
            Vector3 minSamplePos,
            Vector3 maxSamplePos,
            float maxSampleSize,
            float maxSampleSpeed) {
            if (spec.HasExplicitBounds) {
                Vector3 c = spec.ExplicitBoundsCenter * scale;
                Vector3 sz = spec.ExplicitBoundsSize * scale;
                return new Bounds(c, new Vector3(Mathf.Max(0.05f, sz.x), Mathf.Max(0.05f, sz.y), Mathf.Max(0.05f, sz.z)));
            }

            float pad = maxSampleSize + maxSampleSpeed * 0.55f;
            Vector3 bMin = minSamplePos - new Vector3(pad, maxSampleSize * 0.5f, pad);
            Vector3 bMax = maxSamplePos + new Vector3(pad, pad, pad);
            if (!spec.AllowSubGround && minSamplePos.y >= 0f && bMin.y < 0.01f * scale) {
                bMin.y = 0.01f * scale;
            }

            if (bMax.x - bMin.x < 0.05f) {
                float midX = (bMin.x + bMax.x) * 0.5f;
                bMin.x = midX - 0.025f;
                bMax.x = midX + 0.025f;
            }

            if (bMax.y - bMin.y < 0.05f) {
                bMax.y = bMin.y + 0.05f;
            }

            if (bMax.z - bMin.z < 0.05f) {
                float midZ = (bMin.z + bMax.z) * 0.5f;
                bMin.z = midZ - 0.025f;
                bMax.z = midZ + 0.025f;
            }

            var bounds = new Bounds();
            bounds.SetMinMax(bMin, bMax);
            return bounds;
        }

        private static void ValidateFiniteSample(string fieldName, int index, in GpuFieldParticleSample s) {
            Color c = s.Color;
            if (float.IsNaN(s.Position.x) || float.IsInfinity(s.Position.x) ||
                float.IsNaN(s.Position.y) || float.IsInfinity(s.Position.y) ||
                float.IsNaN(s.Position.z) || float.IsInfinity(s.Position.z) ||
                float.IsNaN(s.Velocity.x) || float.IsInfinity(s.Velocity.x) ||
                float.IsNaN(s.Velocity.y) || float.IsInfinity(s.Velocity.y) ||
                float.IsNaN(s.Velocity.z) || float.IsInfinity(s.Velocity.z) ||
                float.IsNaN(s.Size) || float.IsInfinity(s.Size) ||
                float.IsNaN(s.Lifetime) || float.IsInfinity(s.Lifetime) ||
                float.IsNaN(s.RandomSeed01) || float.IsInfinity(s.RandomSeed01) ||
                float.IsNaN(s.TierId) || float.IsInfinity(s.TierId) ||
                float.IsNaN(c.r) || float.IsInfinity(c.r) ||
                float.IsNaN(c.g) || float.IsInfinity(c.g) ||
                float.IsNaN(c.b) || float.IsInfinity(c.b) ||
                float.IsNaN(c.a) || float.IsInfinity(c.a)) {
                throw new FxStudioBuildException(
                    $"GpuField '{fieldName}' particle[{index}] contains non-finite values.",
                    fieldName,
                    "GpuField",
                    "BuildGpuFieldMesh");
            }
        }
    }
}
