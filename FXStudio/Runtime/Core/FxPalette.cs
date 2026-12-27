using System;
using UnityEngine;

namespace FxStudio.Core {
    public enum PaletteColorRole {
        CoreHot = 0,
        MidBody = 1,
        EdgeShadow = 2,
        GroundTint = 3,
        LightColor = 4,
        White = 5,
        AccentCool = 6,
        AccentHot = 7
    }

    [Serializable]
    public struct FxPalette {
        public string Name;
        public Color CoreHot;
        public Color MidBody;
        public Color EdgeShadow;
        public Color GroundTint;
        public Color LightColor;
        public Color AccentCool;
        public Color AccentHot;
        public float HdrIntensity;

        public FxPalette(
            string name,
            Color coreHot,
            Color midBody,
            Color edgeShadow,
            Color groundTint,
            Color lightColor,
            Color accentCool,
            Color accentHot,
            float hdrIntensity) {
            string resolvedName = string.IsNullOrEmpty(name) ? "Custom" : name;
            FxValidate.Finite(coreHot, nameof(coreHot), resolvedName, "FxPalette");
            FxValidate.Finite(midBody, nameof(midBody), resolvedName, "FxPalette");
            FxValidate.Finite(edgeShadow, nameof(edgeShadow), resolvedName, "FxPalette");
            FxValidate.Finite(groundTint, nameof(groundTint), resolvedName, "FxPalette");
            FxValidate.Finite(lightColor, nameof(lightColor), resolvedName, "FxPalette");
            FxValidate.Finite(accentCool, nameof(accentCool), resolvedName, "FxPalette");
            FxValidate.Finite(accentHot, nameof(accentHot), resolvedName, "FxPalette");
            FxValidate.Positive(hdrIntensity, nameof(hdrIntensity), resolvedName, "FxPalette");

            Name = resolvedName;
            CoreHot = coreHot;
            MidBody = midBody;
            EdgeShadow = edgeShadow;
            GroundTint = groundTint;
            LightColor = lightColor;
            AccentCool = accentCool;
            AccentHot = accentHot;
            HdrIntensity = hdrIntensity;
        }

        public readonly Color GetRoleColor(PaletteColorRole role) {
            return role switch {
                PaletteColorRole.CoreHot => CoreHot,
                PaletteColorRole.MidBody => MidBody,
                PaletteColorRole.EdgeShadow => EdgeShadow,
                PaletteColorRole.GroundTint => GroundTint,
                PaletteColorRole.LightColor => LightColor,
                PaletteColorRole.White => Color.white,
                PaletteColorRole.AccentCool => AccentCool,
                PaletteColorRole.AccentHot => AccentHot,
                _ => throw new FxStudioBuildException(
                    $"Unknown PaletteColorRole '{role}'. Valid roles: CoreHot, MidBody, EdgeShadow, GroundTint, LightColor, White, AccentCool, AccentHot.")
            };
        }

        public readonly Color GetRoleHdrColor(PaletteColorRole role, float extraMultiplier = 1f) {
            Color baseColor = GetRoleColor(role);
            float factor = role == PaletteColorRole.CoreHot
                ? HdrIntensity * extraMultiplier
                : role == PaletteColorRole.AccentHot
                    ? Mathf.Lerp(1f, HdrIntensity, 0.75f) * extraMultiplier
                    : role == PaletteColorRole.MidBody
                        ? Mathf.Lerp(1f, HdrIntensity, 0.5f) * extraMultiplier
                        : role == PaletteColorRole.AccentCool
                            ? Mathf.Lerp(1f, HdrIntensity, 0.45f) * extraMultiplier
                            : extraMultiplier;
            return new Color(baseColor.r * factor, baseColor.g * factor, baseColor.b * factor, baseColor.a);
        }

        public readonly FxPalette WithIntensity(float hdrIntensity) {
            FxValidate.Positive(hdrIntensity, nameof(hdrIntensity), Name, "FxPalette");
            return new FxPalette(Name, CoreHot, MidBody, EdgeShadow, GroundTint, LightColor, AccentCool, AccentHot, hdrIntensity);
        }

        public readonly FxPalette WithAccents(Color accentCool, Color accentHot) {
            FxValidate.Finite(accentCool, nameof(accentCool), Name, "FxPalette");
            FxValidate.Finite(accentHot, nameof(accentHot), Name, "FxPalette");
            return new FxPalette(Name, CoreHot, MidBody, EdgeShadow, GroundTint, LightColor, accentCool, accentHot, HdrIntensity);
        }
    }
}
