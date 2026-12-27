using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using FxStudio.Builders;
using FxStudio.Core;
using UnityEngine;

namespace FxStudio.Editor.Export {
    public readonly struct FxMixedAudioCue {
        public string FxId { get; }
        public string DisplayName { get; }
        public int SegmentIndex { get; }
        public float SegmentStartSeconds { get; }
        public float LocalTimeSeconds { get; }
        public float ReelTimeSeconds { get; }
        public string SfxCategory { get; }
        public float Pitch { get; }
        public float Volume { get; }
        public string Source { get; }

        public FxMixedAudioCue(
            string fxId,
            string displayName,
            int segmentIndex,
            float segmentStartSeconds,
            float localTimeSeconds,
            float reelTimeSeconds,
            string sfxCategory,
            float pitch,
            float volume,
            string source) {
            FxId = fxId ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            SegmentIndex = segmentIndex;
            SegmentStartSeconds = segmentStartSeconds;
            LocalTimeSeconds = localTimeSeconds;
            ReelTimeSeconds = reelTimeSeconds;
            SfxCategory = sfxCategory ?? nameof(FxSfxCategory.Generic);
            Pitch = pitch;
            Volume = volume;
            Source = source ?? string.Empty;
        }
    }

    public static class FxAudioCueMixer {
        public const int DefaultSampleRate = 48000;
        public const int ChannelCount = 2;
        public const float TailCarryOverSeconds = 0.45f;

        public static List<FxMixedAudioCue> ResolveCuesForBlueprint(
            FxBlueprint bp,
            FxMeta meta,
            int segmentIndex,
            float segmentStartSec,
            float segmentDurationSec,
            float playbackSpeed = 1.0f) {
            var cues = new List<FxMixedAudioCue>(4);
            string displayName = string.IsNullOrWhiteSpace(meta.DisplayName) ? meta.Id : meta.DisplayName;
            float invSpeed = 1f / Mathf.Max(0.05f, playbackSpeed);
            float maxLocalSec = Mathf.Max(0.01f, segmentDurationSec);

            if (bp != null && bp.AudioCues.Count > 0) {
                for (int i = 0; i < bp.AudioCues.Count; i++) {
                    FxAudioCueSpec spec = bp.AudioCues[i];
                    if (spec == null) {
                        continue;
                    }

                    float localT = Mathf.Clamp(spec.TimeSeconds * invSpeed, 0f, maxLocalSec);
                    cues.Add(new FxMixedAudioCue(
                        meta.Id,
                        displayName,
                        segmentIndex,
                        segmentStartSec,
                        localT,
                        segmentStartSec + localT,
                        spec.SfxCategory,
                        spec.Pitch,
                        spec.Volume,
                        "explicit"));
                }

                return cues;
            }

            FxSfxCategory primaryCategory = InferPrimarySfxCategory(meta);
            if (bp != null && bp.ActCues.Count > 0) {
                for (int i = 0; i < bp.ActCues.Count; i++) {
                    ActCueSpec act = bp.ActCues[i];
                    if (act == null) {
                        continue;
                    }

                    int hitCount = act.TotalHitCount;
                    float cumulativePriorHitStop = 0f;
                    for (int h = 0; h < hitCount; h++) {
                        ActHitEventSpec hitEvent = act.GetChronologicalHitEvent(h);
                        float hitWallSec = Mathf.Max(0f, hitEvent.Timestamp) + cumulativePriorHitStop;
                        float hitT = Mathf.Clamp(hitWallSec * invSpeed, 0f, maxLocalSec);
                        if (h == 0 && act.Preset != ActPreset.AuraLoop && hitEvent.Timestamp > 0.08f) {
                            float windupLead = Mathf.Clamp(act.WindupDuration * 0.65f, 0.06f, 0.22f);
                            float windupT = Mathf.Max(0f, (hitWallSec - windupLead) * invSpeed);
                            FxSfxCategory windupCat = meta.Category == FxCategory.StatusAura
                                ? FxSfxCategory.ChargeHum
                                : FxSfxCategory.CastWhoosh;
                            cues.Add(new FxMixedAudioCue(
                                meta.Id,
                                displayName,
                                segmentIndex,
                                segmentStartSec,
                                windupT,
                                segmentStartSec + windupT,
                                windupCat.ToString(),
                                1.0f,
                                0.48f,
                                "synthesized_act_windup"));
                        }

                        cues.Add(new FxMixedAudioCue(
                            meta.Id,
                            displayName,
                            segmentIndex,
                            segmentStartSec,
                            hitT,
                            segmentStartSec + hitT,
                            primaryCategory.ToString(),
                            1.0f,
                            0.92f,
                            "synthesized_act_hit"));
                        cumulativePriorHitStop += Mathf.Max(0f, hitEvent.HitStopDuration);
                    }
                }

                return cues;
            }

            float fallbackHit = Mathf.Clamp(meta.Duration * 0.15f * invSpeed, 0f, maxLocalSec);
            cues.Add(new FxMixedAudioCue(
                meta.Id,
                displayName,
                segmentIndex,
                segmentStartSec,
                fallbackHit,
                segmentStartSec + fallbackHit,
                primaryCategory.ToString(),
                1.0f,
                0.85f,
                "synthesized_fallback"));
            return cues;
        }

        public static float[] RenderSegmentStereoPcm(
            IReadOnlyList<FxMixedAudioCue> segmentCues,
            float segmentStartSec,
            int totalSampleFrames,
            int sampleRate,
            float[] carryOverTail,
            out float[] nextCarryOverTail) {
            int safeFrames = Mathf.Max(1, totalSampleFrames);
            int minTailFrames = Mathf.Max(1, Mathf.RoundToInt(TailCarryOverSeconds * sampleRate));
            int requiredTotalFrames = safeFrames + minTailFrames;

            if (carryOverTail != null && carryOverTail.Length > 0) {
                int incomingFrames = carryOverTail.Length / ChannelCount;
                if (incomingFrames > requiredTotalFrames) {
                    requiredTotalFrames = incomingFrames;
                }
            }

            if (segmentCues != null) {
                for (int i = 0; i < segmentCues.Count; i++) {
                    FxMixedAudioCue cue = segmentCues[i];
                    float localOffsetSec = Mathf.Max(0f, cue.ReelTimeSeconds - segmentStartSec);
                    int startSampleFrame = Mathf.Clamp(Mathf.RoundToInt(localOffsetSec * sampleRate), 0, safeFrames - 1);
                    ResolveSynthProfile(
                        ParseCategory(cue.SfxCategory),
                        out float durationSec,
                        out _,
                        out _,
                        out _,
                        out _,
                        out _,
                        out _,
                        out _);
                    int cueEndFrame = startSampleFrame + Mathf.Max(64, Mathf.RoundToInt(durationSec * sampleRate));
                    if (cueEndFrame > requiredTotalFrames) {
                        requiredTotalFrames = cueEndFrame;
                    }
                }
            }

            int tailFrames = Mathf.Max(minTailFrames, requiredTotalFrames - safeFrames);
            var mixBuffer = new float[requiredTotalFrames * ChannelCount];

            if (carryOverTail != null && carryOverTail.Length > 0) {
                int copyFloats = Mathf.Min(carryOverTail.Length, mixBuffer.Length);
                Array.Copy(carryOverTail, 0, mixBuffer, 0, copyFloats);
            }

            if (segmentCues != null) {
                for (int i = 0; i < segmentCues.Count; i++) {
                    FxMixedAudioCue cue = segmentCues[i];
                    float localOffsetSec = Mathf.Max(0f, cue.ReelTimeSeconds - segmentStartSec);
                    int startSampleFrame = Mathf.Clamp(Mathf.RoundToInt(localOffsetSec * sampleRate), 0, safeFrames - 1);
                    uint seed = ComputeDeterministicSeed(cue.FxId, cue.SegmentIndex, i, cue.SfxCategory);
                    SynthesizeCueIntoBuffer(
                        mixBuffer,
                        requiredTotalFrames,
                        startSampleFrame,
                        sampleRate,
                        cue,
                        seed);
                }
            }

            var output = new float[safeFrames * ChannelCount];
            for (int i = 0; i < output.Length; i++) {
                output[i] = SoftLimit(mixBuffer[i]);
            }

            nextCarryOverTail = new float[tailFrames * ChannelCount];
            for (int i = 0; i < nextCarryOverTail.Length; i++) {
                int srcIdx = safeFrames * ChannelCount + i;
                nextCarryOverTail[i] = srcIdx < mixBuffer.Length ? mixBuffer[srcIdx] : 0f;
            }

            return output;
        }

        public static void WriteAudioCuesJson(
            string jsonPath,
            IReadOnlyList<FxMixedAudioCue> cues,
            float totalDurationSeconds,
            int sampleRate,
            int fps) {
            if (string.IsNullOrWhiteSpace(jsonPath)) {
                throw new FxStudioBuildException("Audio cues JSON output path cannot be empty.");
            }

            string resolved = Path.GetFullPath(jsonPath);
            string dir = Path.GetDirectoryName(resolved);
            if (!string.IsNullOrEmpty(dir)) {
                Directory.CreateDirectory(dir);
            }

            var cueList = new List<object>(cues != null ? cues.Count : 0);
            if (cues != null) {
                for (int i = 0; i < cues.Count; i++) {
                    FxMixedAudioCue c = cues[i];
                    cueList.Add(new Dictionary<string, object> {
                        { "fxId", c.FxId },
                        { "displayName", c.DisplayName },
                        { "segmentIndex", c.SegmentIndex },
                        { "segmentStartSeconds", c.SegmentStartSeconds },
                        { "localTimeSeconds", c.LocalTimeSeconds },
                        { "reelTimeSeconds", c.ReelTimeSeconds },
                        { "sfxCategory", c.SfxCategory },
                        { "pitch", c.Pitch },
                        { "volume", c.Volume },
                        { "source", c.Source }
                    });
                }
            }

            var root = new Dictionary<string, object> {
                { "schemaVersion", 1 },
                { "sampleRate", sampleRate },
                { "channels", ChannelCount },
                { "fps", fps },
                { "totalDurationSeconds", totalDurationSeconds },
                { "cueCount", cueList.Count },
                { "cues", cueList }
            };

            File.WriteAllText(resolved, FxJson.Stringify(root, pretty: true), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        private static FxSfxCategory InferPrimarySfxCategory(FxMeta meta) {
            return meta.Category switch {
                FxCategory.MeleeSlash => FxSfxCategory.SlashSteel,
                FxCategory.GroundAoe => FxSfxCategory.HeavySlam,
                FxCategory.Impact => FxSfxCategory.Explosion,
                FxCategory.Projectile => FxSfxCategory.ImpactHit,
                FxCategory.Telegraph => FxSfxCategory.ChargeHum,
                FxCategory.StatusAura => FxSfxCategory.ShieldPulse,
                _ => FxSfxCategory.ImpactHit
            };
        }

        private static FxSfxCategory ParseCategory(string raw) {
            if (!string.IsNullOrWhiteSpace(raw) && Enum.TryParse(raw.Trim(), ignoreCase: true, out FxSfxCategory parsed)) {
                return parsed;
            }

            return FxSfxCategory.Generic;
        }

        private static void SynthesizeCueIntoBuffer(
            float[] stereoBuffer,
            int bufferFrames,
            int startFrame,
            int sampleRate,
            in FxMixedAudioCue cue,
            uint seed) {
            FxSfxCategory cat = ParseCategory(cue.SfxCategory);
            float pitch = Mathf.Clamp(cue.Pitch, 0.25f, 4.0f);
            float vol = Mathf.Clamp(cue.Volume, 0f, 1.5f);
            if (vol <= 0.001f) {
                return;
            }

            ResolveSynthProfile(
                cat,
                out float durationSec,
                out float fStart,
                out float fEnd,
                out float toneMix,
                out float noiseMix,
                out float shimmerMix,
                out float attackSec,
                out float decayRate);

            int cueFrames = Mathf.Max(64, Mathf.RoundToInt(durationSec * sampleRate));
            int endFrame = Mathf.Min(bufferFrames, startFrame + cueFrames);
            var rng = new FxRng(seed);

            float pan = ((cue.SegmentIndex % 3) - 1) * 0.14f;
            float gainL = Mathf.Sqrt(0.5f * (1f - pan)) * vol * 0.68f;
            float gainR = Mathf.Sqrt(0.5f * (1f + pan)) * vol * 0.68f;

            float phase0 = 0f;
            float phase1 = 0f;
            float lpState = 0f;
            float invSr = 1f / sampleRate;

            for (int f = startFrame; f < endFrame; f++) {
                float t = (f - startFrame) * invSr;
                float u = Mathf.Clamp01(t / durationSec);
                float attack = attackSec > 1e-4f ? Mathf.Clamp01(t / attackSec) : 1f;
                float env = attack * Mathf.Exp(-decayRate * u);

                float freq = Mathf.Lerp(fStart, fEnd, 1f - Mathf.Exp(-4.5f * u)) * pitch;
                phase0 += freq * invSr;
                phase1 += freq * 1.498f * invSr;

                float tone = Mathf.Sin(phase0 * (Mathf.PI * 2f)) * 0.72f +
                             Mathf.Sin(phase1 * (Mathf.PI * 2f)) * 0.28f;

                float rawNoise = rng.Range(-1f, 1f);
                float lpCoeff = cat == FxSfxCategory.LightningCrack || cat == FxSfxCategory.GlassShatter ? 0.45f : 0.14f;
                lpState += (rawNoise - lpState) * lpCoeff;
                float noise = (cat == FxSfxCategory.FrostShatter || cat == FxSfxCategory.GlassShatter || cat == FxSfxCategory.SlashSteel)
                    ? (rawNoise - lpState * 0.7f)
                    : lpState;

                float shimmer = shimmerMix > 0.001f
                    ? Mathf.Sin(phase0 * (Mathf.PI * 6f) + Mathf.Sin(t * 28f)) * shimmerMix
                    : 0f;

                float mono = (tone * toneMix + noise * noiseMix + shimmer) * env;
                float stereoDelta = (rawNoise * 0.06f * noiseMix) * env;

                int idx = f * ChannelCount;
                stereoBuffer[idx] += (mono + stereoDelta) * gainL;
                stereoBuffer[idx + 1] += (mono - stereoDelta) * gainR;
            }
        }

        private static void ResolveSynthProfile(
            FxSfxCategory cat,
            out float durationSec,
            out float fStart,
            out float fEnd,
            out float toneMix,
            out float noiseMix,
            out float shimmerMix,
            out float attackSec,
            out float decayRate) {
            switch (cat) {
                case FxSfxCategory.Explosion:
                case FxSfxCategory.HeavySlam:
                    durationSec = 0.58f;
                    fStart = 155f;
                    fEnd = 42f;
                    toneMix = 0.78f;
                    noiseMix = 0.68f;
                    shimmerMix = 0f;
                    attackSec = 0.004f;
                    decayRate = 4.6f;
                    break;
                case FxSfxCategory.FireBurst:
                    durationSec = 0.50f;
                    fStart = 180f;
                    fEnd = 58f;
                    toneMix = 0.45f;
                    noiseMix = 0.85f;
                    shimmerMix = 0.10f;
                    attackSec = 0.012f;
                    decayRate = 4.2f;
                    break;
                case FxSfxCategory.SlashSteel:
                    durationSec = 0.28f;
                    fStart = 880f;
                    fEnd = 240f;
                    toneMix = 0.55f;
                    noiseMix = 0.65f;
                    shimmerMix = 0.35f;
                    attackSec = 0.003f;
                    decayRate = 6.2f;
                    break;
                case FxSfxCategory.FrostShatter:
                case FxSfxCategory.GlassShatter:
                    durationSec = 0.42f;
                    fStart = 1320f;
                    fEnd = 480f;
                    toneMix = 0.45f;
                    noiseMix = 0.55f;
                    shimmerMix = 0.55f;
                    attackSec = 0.002f;
                    decayRate = 5.4f;
                    break;
                case FxSfxCategory.LightningCrack:
                    durationSec = 0.36f;
                    fStart = 620f;
                    fEnd = 95f;
                    toneMix = 0.50f;
                    noiseMix = 0.90f;
                    shimmerMix = 0.28f;
                    attackSec = 0.002f;
                    decayRate = 5.8f;
                    break;
                case FxSfxCategory.ArcaneChime:
                case FxSfxCategory.ShieldPulse:
                    durationSec = 0.52f;
                    fStart = 440f;
                    fEnd = 660f;
                    toneMix = 0.72f;
                    noiseMix = 0.14f;
                    shimmerMix = 0.42f;
                    attackSec = 0.014f;
                    decayRate = 3.8f;
                    break;
                case FxSfxCategory.WaterSplash:
                    durationSec = 0.48f;
                    fStart = 280f;
                    fEnd = 110f;
                    toneMix = 0.32f;
                    noiseMix = 0.85f;
                    shimmerMix = 0.18f;
                    attackSec = 0.010f;
                    decayRate = 4.4f;
                    break;
                case FxSfxCategory.PaperFlutter:
                case FxSfxCategory.VineRustle:
                    durationSec = 0.34f;
                    fStart = 340f;
                    fEnd = 210f;
                    toneMix = 0.22f;
                    noiseMix = 0.82f;
                    shimmerMix = 0.14f;
                    attackSec = 0.012f;
                    decayRate = 5.0f;
                    break;
                case FxSfxCategory.DigitalGlitch:
                    durationSec = 0.32f;
                    fStart = 960f;
                    fEnd = 320f;
                    toneMix = 0.65f;
                    noiseMix = 0.45f;
                    shimmerMix = 0.48f;
                    attackSec = 0.002f;
                    decayRate = 6.0f;
                    break;
                case FxSfxCategory.PortalOpen:
                case FxSfxCategory.ChargeHum:
                    durationSec = 0.56f;
                    fStart = 110f;
                    fEnd = 220f;
                    toneMix = 0.75f;
                    noiseMix = 0.32f;
                    shimmerMix = 0.28f;
                    attackSec = 0.025f;
                    decayRate = 3.2f;
                    break;
                case FxSfxCategory.CastWhoosh:
                    durationSec = 0.24f;
                    fStart = 220f;
                    fEnd = 520f;
                    toneMix = 0.22f;
                    noiseMix = 0.78f;
                    shimmerMix = 0.05f;
                    attackSec = 0.028f;
                    decayRate = 5.5f;
                    break;
                default:
                    durationSec = 0.34f;
                    fStart = 240f;
                    fEnd = 72f;
                    toneMix = 0.72f;
                    noiseMix = 0.52f;
                    shimmerMix = 0.12f;
                    attackSec = 0.004f;
                    decayRate = 5.2f;
                    break;
            }
        }

        private static uint ComputeDeterministicSeed(string fxId, int segmentIndex, int cueIndex, string category) {
            unchecked {
                uint hash = 2166136261u;
                if (!string.IsNullOrEmpty(fxId)) {
                    for (int i = 0; i < fxId.Length; i++) {
                        hash = (hash ^ fxId[i]) * 16777619u;
                    }
                }

                if (!string.IsNullOrEmpty(category)) {
                    for (int i = 0; i < category.Length; i++) {
                        hash = (hash ^ category[i]) * 16777619u;
                    }
                }

                hash ^= (uint)(segmentIndex * 7919 + cueIndex * 104729);
                return hash == 0u ? 1u : hash;
            }
        }

        private static float SoftLimit(float sample) {
            const float threshold = 0.6f;
            const float headroom = 1f - threshold;
            float abs = sample < 0f ? -sample : sample;
            if (abs <= threshold) {
                return sample;
            }

            float limited = threshold + headroom * (float)Math.Tanh((abs - threshold) / headroom);
            return sample < 0f ? -limited : limited;
        }
    }
}
