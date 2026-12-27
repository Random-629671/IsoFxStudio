using System;
using System.Collections.Generic;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Shapes {
    public enum MeshAxis {
        ForwardZ = 0,
        UpY = 1
    }

    public enum CustomMesh3DCommandKind {
        RawMesh = 0,
        Lathe = 1,
        Extrude2D = 2,
        SweepTube = 3,
        Loft = 4,
        Cylinder = 5,
        Box = 6,
        Polyhedron = 7,
        Cone = 8,
        Plane = 9
    }

    public enum PolyhedronKind {
        Tetrahedron = 0,
        Octahedron = 1,
        Dodecahedron = 2,
        Icosahedron = 3
    }

    public enum MeshUvProjectionKind {
        None = 0,
        CylindricalHeight = 1,
        BoxProject = 2
    }

    [Serializable]
    public struct MeshTaperProfileOp {
        public bool Enabled;
        public AnimationCurve RadiusScaleByY;
        public float ScaleX;
        public float ScaleZ;
        public float SlantX;
        public float SlantZ;
    }

    [Serializable]
    public struct MeshNoiseWarpOp {
        public bool Enabled;
        public float Amplitude;
        public float Frequency;
        public uint Seed;
        public Vector3 AxisScale;
        public float MidHeightBoost;
    }

    [Serializable]
    public struct MeshBuryBaseOp {
        public bool Enabled;
        public float Depth;
        public float BaseThresholdY;
    }

    [Serializable]
    public struct MeshHeightVertexColorOp {
        public bool Enabled;
        public float BottomShade;
        public float TopShade;
        public float Power;
        public float UpNormalBoost;
    }

    [Serializable]
    public struct CustomMesh3DMetrics {
        public int VertexCount;
        public int TriangleCount;
        public Vector3 BoundsSize;
    }

    [Serializable]
    public sealed class CustomMesh3DCommand {
        public CustomMesh3DCommandKind Kind;

        public int RadialSegments;
        public bool CapEnds;
        public bool CapStart;
        public bool FlatShading;

        public float Depth;
        public float Bevel;
        public int BevelSegments;

        public float StartRadius;
        public float EndRadius;
        public AnimationCurve RadiusCurve;
        public AnimationCurve ScaleCurveX;
        public AnimationCurve ScaleCurveY;
        public AnimationCurve TwistCurve;

        public int PointsStartIndex;
        public int PointsCount;
        public int SubpathStartsIndex;
        public int SubpathCount;
        public int CrossSectionStartIndex;
        public int CrossSectionCount;

        public int RawVertexStartIndex;
        public int RawVertexCount;
        public int RawTriangleStartIndex;
        public int RawTriangleCount;
        public bool HasRawNormals;
        public int RawNormalStartIndex;
        public bool HasRawUvs;
        public int RawUvStartIndex;
        public bool HasRawUv2s;
        public int RawUv2StartIndex;
        public bool HasRawColors;
        public int RawColorStartIndex;
        public bool HasRawTangents;
        public int RawTangentStartIndex;

        public bool HasTransform;
        public Vector3 Offset;
        public Vector3 EulerDeg;
        public Vector3 Scale = Vector3.one;

        public bool HasRegionColor;
        public Color RegionColor = Color.white;

        public int RadialRepeatCount;
        public Vector3 RadialAxis = Vector3.up;
        public Vector3 RadialCenter;
        public float RadialStartDeg;
        public MeshAxis Axis;

        public float BottomRadius;
        public float TopRadius;
        public float Height;
        public float Width;
        public Vector3 BoxSize = Vector3.one;
        public int SegX = 1;
        public int SegY = 1;
        public int SegZ = 1;
        public int HeightSegments = 1;
        public bool CapBottom = true;
        public bool CapTop = true;
        public PolyhedronKind PolyhedronKind;
        public float PolyhedronRadius = 0.5f;
        public int PolyhedronDetail;

        public MeshTaperProfileOp TaperProfile;
        public MeshNoiseWarpOp NoiseWarp;
        public MeshBuryBaseOp BuryBase;
        public MeshHeightVertexColorOp HeightVertexColor;
        public MeshUvProjectionKind UvProjection;
        public float UvProjectionScale = 1f;
    }

    [Serializable]
    public sealed class CustomMesh3DSpec {
        public const int MaxVertices = 16000;
        public const int MaxTriangles = 32768;
        public const int MaxCommands = 64;
        public const int MaxRadialRepeats = 64;

        public string Name { get; }
        public IReadOnlyList<CustomMesh3DCommand> Commands => _commands;
        public IReadOnlyList<Vector2> Points2D => _points2D;
        public IReadOnlyList<Vector3> Points3D => _points3D;
        public IReadOnlyList<int> SubpathPointCounts => _subpathPointCounts;
        public IReadOnlyList<Vector3> RawVertices => _rawVertices;
        public IReadOnlyList<int> RawTriangles => _rawTriangles;
        public IReadOnlyList<Vector3> RawNormals => _rawNormals;
        public IReadOnlyList<Vector2> RawUvs => _rawUvs;
        public IReadOnlyList<Vector2> RawUv2s => _rawUv2s;
        public IReadOnlyList<Color32> RawColors => _rawColors;
        public IReadOnlyList<Vector4> RawTangents => _rawTangents;
        public MeshAxis PrimaryAxis { get; }
        public bool HasExplicitAxis { get; }
        public bool HasBuryBase { get; }
        public ulong ContentHash { get; }

        private readonly List<CustomMesh3DCommand> _commands;
        private readonly List<Vector2> _points2D;
        private readonly List<Vector3> _points3D;
        private readonly List<int> _subpathPointCounts;
        private readonly List<Vector3> _rawVertices;
        private readonly List<int> _rawTriangles;
        private readonly List<Vector3> _rawNormals;
        private readonly List<Vector2> _rawUvs;
        private readonly List<Vector2> _rawUv2s;
        private readonly List<Color32> _rawColors;
        private readonly List<Vector4> _rawTangents;

        public CustomMesh3DSpec(
            string name,
            List<CustomMesh3DCommand> commands,
            List<Vector2> points2D,
            List<Vector3> points3D,
            List<int> subpathPointCounts)
            : this(
                name,
                commands,
                points2D,
                points3D,
                subpathPointCounts,
                null,
                null,
                null,
                null,
                null,
                null,
                null) {
        }

        public CustomMesh3DSpec(
            string name,
            List<CustomMesh3DCommand> commands,
            List<Vector2> points2D,
            List<Vector3> points3D,
            List<int> subpathPointCounts,
            List<Vector3> rawVertices,
            List<int> rawTriangles,
            List<Vector3> rawNormals,
            List<Vector2> rawUvs,
            List<Vector2> rawUv2s,
            List<Color32> rawColors,
            List<Vector4> rawTangents,
            MeshAxis primaryAxis = MeshAxis.ForwardZ,
            bool hasExplicitAxis = false,
            bool hasBuryBase = false) {
            if (string.IsNullOrWhiteSpace(name)) {
                throw new FxStudioBuildException("CustomMesh3D name cannot be null or empty.");
            }

            if (commands == null || commands.Count == 0) {
                throw new FxStudioBuildException(
                    $"CustomMesh3D '{name}' must contain at least one geometry command.");
            }

            if (commands.Count > MaxCommands) {
                throw new FxStudioBuildException(
                    $"CustomMesh3D '{name}' exceeded max commands ({MaxCommands}), got {commands.Count}.");
            }

            bool computedHasBuryBase = hasBuryBase;
            var copiedCommands = new List<CustomMesh3DCommand>(commands.Count);
            for (int i = 0; i < commands.Count; i++) {
                if (commands[i] == null) {
                    throw new FxStudioBuildException(
                        $"CustomMesh3D '{name}' contains a null command at index {i}.");
                }

                if (commands[i].BuryBase.Enabled) {
                    computedHasBuryBase = true;
                }

                copiedCommands.Add(CloneCommand(commands[i]));
            }

            Name = name;
            _commands = copiedCommands;
            _points2D = points2D != null ? new List<Vector2>(points2D) : new List<Vector2>(0);
            _points3D = points3D != null ? new List<Vector3>(points3D) : new List<Vector3>(0);
            _subpathPointCounts = subpathPointCounts != null ? new List<int>(subpathPointCounts) : new List<int>(0);
            _rawVertices = rawVertices != null ? new List<Vector3>(rawVertices) : new List<Vector3>(0);
            _rawTriangles = rawTriangles != null ? new List<int>(rawTriangles) : new List<int>(0);
            _rawNormals = rawNormals != null ? new List<Vector3>(rawNormals) : new List<Vector3>(0);
            _rawUvs = rawUvs != null ? new List<Vector2>(rawUvs) : new List<Vector2>(0);
            _rawUv2s = rawUv2s != null ? new List<Vector2>(rawUv2s) : new List<Vector2>(0);
            _rawColors = rawColors != null ? new List<Color32>(rawColors) : new List<Color32>(0);
            _rawTangents = rawTangents != null ? new List<Vector4>(rawTangents) : new List<Vector4>(0);
            PrimaryAxis = primaryAxis;
            HasExplicitAxis = hasExplicitAxis;
            HasBuryBase = computedHasBuryBase;
            ContentHash = ComputeContentHash();
        }

        private static CustomMesh3DCommand CloneCommand(CustomMesh3DCommand src) {
            return new CustomMesh3DCommand {
                Kind = src.Kind,
                RadialSegments = src.RadialSegments,
                CapEnds = src.CapEnds,
                CapStart = src.CapStart,
                FlatShading = src.FlatShading,
                Depth = src.Depth,
                Bevel = src.Bevel,
                BevelSegments = src.BevelSegments,
                StartRadius = src.StartRadius,
                EndRadius = src.EndRadius,
                RadiusCurve = CloneCurve(src.RadiusCurve),
                ScaleCurveX = CloneCurve(src.ScaleCurveX),
                ScaleCurveY = CloneCurve(src.ScaleCurveY),
                TwistCurve = CloneCurve(src.TwistCurve),
                PointsStartIndex = src.PointsStartIndex,
                PointsCount = src.PointsCount,
                SubpathStartsIndex = src.SubpathStartsIndex,
                SubpathCount = src.SubpathCount,
                CrossSectionStartIndex = src.CrossSectionStartIndex,
                CrossSectionCount = src.CrossSectionCount,
                RawVertexStartIndex = src.RawVertexStartIndex,
                RawVertexCount = src.RawVertexCount,
                RawTriangleStartIndex = src.RawTriangleStartIndex,
                RawTriangleCount = src.RawTriangleCount,
                HasRawNormals = src.HasRawNormals,
                RawNormalStartIndex = src.RawNormalStartIndex,
                HasRawUvs = src.HasRawUvs,
                RawUvStartIndex = src.RawUvStartIndex,
                HasRawUv2s = src.HasRawUv2s,
                RawUv2StartIndex = src.RawUv2StartIndex,
                HasRawColors = src.HasRawColors,
                RawColorStartIndex = src.RawColorStartIndex,
                HasRawTangents = src.HasRawTangents,
                RawTangentStartIndex = src.RawTangentStartIndex,
                HasTransform = src.HasTransform,
                Offset = src.Offset,
                EulerDeg = src.EulerDeg,
                Scale = src.Scale,
                HasRegionColor = src.HasRegionColor,
                RegionColor = src.RegionColor,
                RadialRepeatCount = src.RadialRepeatCount,
                RadialAxis = src.RadialAxis,
                RadialCenter = src.RadialCenter,
                RadialStartDeg = src.RadialStartDeg,
                Axis = src.Axis,
                BottomRadius = src.BottomRadius,
                TopRadius = src.TopRadius,
                Height = src.Height,
                Width = src.Width,
                BoxSize = src.BoxSize,
                SegX = src.SegX,
                SegY = src.SegY,
                SegZ = src.SegZ,
                HeightSegments = src.HeightSegments,
                CapBottom = src.CapBottom,
                CapTop = src.CapTop,
                PolyhedronKind = src.PolyhedronKind,
                PolyhedronRadius = src.PolyhedronRadius,
                PolyhedronDetail = src.PolyhedronDetail,
                TaperProfile = new MeshTaperProfileOp {
                    Enabled = src.TaperProfile.Enabled,
                    RadiusScaleByY = CloneCurve(src.TaperProfile.RadiusScaleByY),
                    ScaleX = src.TaperProfile.ScaleX,
                    ScaleZ = src.TaperProfile.ScaleZ,
                    SlantX = src.TaperProfile.SlantX,
                    SlantZ = src.TaperProfile.SlantZ
                },
                NoiseWarp = src.NoiseWarp,
                BuryBase = src.BuryBase,
                HeightVertexColor = src.HeightVertexColor,
                UvProjection = src.UvProjection,
                UvProjectionScale = src.UvProjectionScale
            };
        }

        private static AnimationCurve CloneCurve(AnimationCurve src) {
            if (src == null) {
                return null;
            }

            return new AnimationCurve(src.keys) {
                preWrapMode = src.preWrapMode,
                postWrapMode = src.postWrapMode
            };
        }

        private ulong ComputeContentHash() {
            const ulong fnvOffset = 14695981039346656037UL;
            ulong hash = fnvOffset;

            MixInt(ref hash, _commands.Count);
            for (int i = 0; i < _commands.Count; i++) {
                CustomMesh3DCommand cmd = _commands[i];
                MixInt(ref hash, (int)cmd.Kind);
                MixInt(ref hash, cmd.RadialSegments);
                MixInt(ref hash, cmd.CapEnds ? 1 : 0);
                MixInt(ref hash, cmd.CapStart ? 1 : 0);
                MixInt(ref hash, cmd.FlatShading ? 1 : 0);
                MixFloat(ref hash, cmd.Depth);
                MixFloat(ref hash, cmd.Bevel);
                MixInt(ref hash, cmd.BevelSegments);
                MixFloat(ref hash, cmd.StartRadius);
                MixFloat(ref hash, cmd.EndRadius);
                MixCurve(ref hash, cmd.RadiusCurve);
                MixCurve(ref hash, cmd.ScaleCurveX);
                MixCurve(ref hash, cmd.ScaleCurveY);
                MixCurve(ref hash, cmd.TwistCurve);
                MixInt(ref hash, cmd.PointsStartIndex);
                MixInt(ref hash, cmd.PointsCount);
                MixInt(ref hash, cmd.SubpathStartsIndex);
                MixInt(ref hash, cmd.SubpathCount);
                MixInt(ref hash, cmd.CrossSectionStartIndex);
                MixInt(ref hash, cmd.CrossSectionCount);
                MixInt(ref hash, cmd.RawVertexStartIndex);
                MixInt(ref hash, cmd.RawVertexCount);
                MixInt(ref hash, cmd.RawTriangleStartIndex);
                MixInt(ref hash, cmd.RawTriangleCount);
                MixInt(ref hash, cmd.HasRawNormals ? 1 : 0);
                MixInt(ref hash, cmd.RawNormalStartIndex);
                MixInt(ref hash, cmd.HasRawUvs ? 1 : 0);
                MixInt(ref hash, cmd.RawUvStartIndex);
                MixInt(ref hash, cmd.HasRawUv2s ? 1 : 0);
                MixInt(ref hash, cmd.RawUv2StartIndex);
                MixInt(ref hash, cmd.HasRawColors ? 1 : 0);
                MixInt(ref hash, cmd.RawColorStartIndex);
                MixInt(ref hash, cmd.HasRawTangents ? 1 : 0);
                MixInt(ref hash, cmd.RawTangentStartIndex);
                MixInt(ref hash, cmd.HasTransform ? 1 : 0);
                MixVector3(ref hash, cmd.Offset);
                MixVector3(ref hash, cmd.EulerDeg);
                MixVector3(ref hash, cmd.Scale);
                MixInt(ref hash, cmd.HasRegionColor ? 1 : 0);
                MixColor(ref hash, cmd.RegionColor);
                MixInt(ref hash, cmd.RadialRepeatCount);
                MixVector3(ref hash, cmd.RadialAxis);
                MixVector3(ref hash, cmd.RadialCenter);
                MixFloat(ref hash, cmd.RadialStartDeg);
                MixInt(ref hash, (int)cmd.Axis);
                MixFloat(ref hash, cmd.BottomRadius);
                MixFloat(ref hash, cmd.TopRadius);
                MixFloat(ref hash, cmd.Height);
                MixFloat(ref hash, cmd.Width);
                MixVector3(ref hash, cmd.BoxSize);
                MixInt(ref hash, cmd.SegX);
                MixInt(ref hash, cmd.SegY);
                MixInt(ref hash, cmd.SegZ);
                MixInt(ref hash, cmd.HeightSegments);
                MixInt(ref hash, cmd.CapBottom ? 1 : 0);
                MixInt(ref hash, cmd.CapTop ? 1 : 0);
                MixInt(ref hash, (int)cmd.PolyhedronKind);
                MixFloat(ref hash, cmd.PolyhedronRadius);
                MixInt(ref hash, cmd.PolyhedronDetail);
                MixInt(ref hash, cmd.TaperProfile.Enabled ? 1 : 0);
                MixCurve(ref hash, cmd.TaperProfile.RadiusScaleByY);
                MixFloat(ref hash, cmd.TaperProfile.ScaleX);
                MixFloat(ref hash, cmd.TaperProfile.ScaleZ);
                MixFloat(ref hash, cmd.TaperProfile.SlantX);
                MixFloat(ref hash, cmd.TaperProfile.SlantZ);
                MixInt(ref hash, cmd.NoiseWarp.Enabled ? 1 : 0);
                MixFloat(ref hash, cmd.NoiseWarp.Amplitude);
                MixFloat(ref hash, cmd.NoiseWarp.Frequency);
                MixUInt(ref hash, cmd.NoiseWarp.Seed);
                MixVector3(ref hash, cmd.NoiseWarp.AxisScale);
                MixFloat(ref hash, cmd.NoiseWarp.MidHeightBoost);
                MixInt(ref hash, cmd.BuryBase.Enabled ? 1 : 0);
                MixFloat(ref hash, cmd.BuryBase.Depth);
                MixFloat(ref hash, cmd.BuryBase.BaseThresholdY);
                MixInt(ref hash, cmd.HeightVertexColor.Enabled ? 1 : 0);
                MixFloat(ref hash, cmd.HeightVertexColor.BottomShade);
                MixFloat(ref hash, cmd.HeightVertexColor.TopShade);
                MixFloat(ref hash, cmd.HeightVertexColor.Power);
                MixFloat(ref hash, cmd.HeightVertexColor.UpNormalBoost);
                MixInt(ref hash, (int)cmd.UvProjection);
                MixFloat(ref hash, cmd.UvProjectionScale);
            }

            MixInt(ref hash, HasExplicitAxis ? 1 : 0);
            MixInt(ref hash, (int)PrimaryAxis);

            MixInt(ref hash, _points2D.Count);
            for (int i = 0; i < _points2D.Count; i++) {
                MixVector2(ref hash, _points2D[i]);
            }

            MixInt(ref hash, _points3D.Count);
            for (int i = 0; i < _points3D.Count; i++) {
                MixVector3(ref hash, _points3D[i]);
            }

            MixInt(ref hash, _subpathPointCounts.Count);
            for (int i = 0; i < _subpathPointCounts.Count; i++) {
                MixInt(ref hash, _subpathPointCounts[i]);
            }

            MixInt(ref hash, _rawVertices.Count);
            for (int i = 0; i < _rawVertices.Count; i++) {
                MixVector3(ref hash, _rawVertices[i]);
            }

            MixInt(ref hash, _rawTriangles.Count);
            for (int i = 0; i < _rawTriangles.Count; i++) {
                MixInt(ref hash, _rawTriangles[i]);
            }

            MixInt(ref hash, _rawNormals.Count);
            for (int i = 0; i < _rawNormals.Count; i++) {
                MixVector3(ref hash, _rawNormals[i]);
            }

            MixInt(ref hash, _rawUvs.Count);
            for (int i = 0; i < _rawUvs.Count; i++) {
                MixVector2(ref hash, _rawUvs[i]);
            }

            MixInt(ref hash, _rawUv2s.Count);
            for (int i = 0; i < _rawUv2s.Count; i++) {
                MixVector2(ref hash, _rawUv2s[i]);
            }

            MixInt(ref hash, _rawColors.Count);
            for (int i = 0; i < _rawColors.Count; i++) {
                Color32 c = _rawColors[i];
                uint packed = (uint)c.r | ((uint)c.g << 8) | ((uint)c.b << 16) | ((uint)c.a << 24);
                MixUInt(ref hash, packed);
            }

            MixInt(ref hash, _rawTangents.Count);
            for (int i = 0; i < _rawTangents.Count; i++) {
                MixVector4(ref hash, _rawTangents[i]);
            }

            hash ^= hash >> 30;
            hash *= 0xBF58476D1CE4E5B9UL;
            hash ^= hash >> 27;
            hash *= 0x94D049BB133111EBUL;
            hash ^= hash >> 31;
            return hash == 0UL ? 1UL : hash;
        }

        private static void MixCurve(ref ulong hash, AnimationCurve curve) {
            if (curve == null) {
                MixInt(ref hash, 0);
                return;
            }

            int len = curve.length;
            MixInt(ref hash, 1);
            MixInt(ref hash, (int)curve.preWrapMode);
            MixInt(ref hash, (int)curve.postWrapMode);
            MixInt(ref hash, len);
            for (int i = 0; i < len; i++) {
                Keyframe k = curve[i];
                MixFloat(ref hash, k.time);
                MixFloat(ref hash, k.value);
                MixFloat(ref hash, k.inTangent);
                MixFloat(ref hash, k.outTangent);
                MixFloat(ref hash, k.inWeight);
                MixFloat(ref hash, k.outWeight);
                MixInt(ref hash, (int)k.weightedMode);
            }
        }

        private static void MixInt(ref ulong hash, int val) {
            MixUInt(ref hash, unchecked((uint)val));
        }

        private static void MixUInt(ref ulong hash, uint val) {
            const ulong fnvPrime = 1099511628211UL;
            hash ^= val & 0xFFu;
            hash *= fnvPrime;
            hash ^= (val >> 8) & 0xFFu;
            hash *= fnvPrime;
            hash ^= (val >> 16) & 0xFFu;
            hash *= fnvPrime;
            hash ^= (val >> 24) & 0xFFu;
            hash *= fnvPrime;
        }

        private static void MixFloat(ref ulong hash, float val) {
            float normalized = val == 0f ? 0f : val;
            int bits = BitConverter.SingleToInt32Bits(normalized);
            MixInt(ref hash, bits);
        }

        private static void MixVector2(ref ulong hash, Vector2 v) {
            MixFloat(ref hash, v.x);
            MixFloat(ref hash, v.y);
        }

        private static void MixVector3(ref ulong hash, Vector3 v) {
            MixFloat(ref hash, v.x);
            MixFloat(ref hash, v.y);
            MixFloat(ref hash, v.z);
        }

        private static void MixVector4(ref ulong hash, Vector4 v) {
            MixFloat(ref hash, v.x);
            MixFloat(ref hash, v.y);
            MixFloat(ref hash, v.z);
            MixFloat(ref hash, v.w);
        }

        private static void MixColor(ref ulong hash, Color c) {
            MixFloat(ref hash, c.r);
            MixFloat(ref hash, c.g);
            MixFloat(ref hash, c.b);
            MixFloat(ref hash, c.a);
        }
    }
}
