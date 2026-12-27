using System;
using UnityEngine;

namespace FxStudio.Core {
    public static class FxEase {
        public static float Clamp01(float t) {
            if (!(t > 0f)) {
                return 0f;
            }

            return t >= 1f ? 1f : t;
        }

        public static float Remap01(float value, float start, float end) {
            float span = end - start;
            if (!(span > 1e-5f)) {
                return value >= end ? 1f : 0f;
            }

            return Clamp01((value - start) / span);
        }

        public static float SmoothStep01(float t) {
            float x = Clamp01(t);
            return x * x * (3f - 2f * x);
        }

        public static float SmoothStep(float edge0, float edge1, float value) {
            return SmoothStep01(Remap01(value, edge0, edge1));
        }

        public static float SmootherStep01(float t) {
            float x = Clamp01(t);
            return x * x * x * (x * (x * 6f - 15f) + 10f);
        }

        public static float EaseInQuad(float t) {
            float x = Clamp01(t);
            return x * x;
        }

        public static float EaseOutQuad(float t) {
            float inv = 1f - Clamp01(t);
            return 1f - inv * inv;
        }

        public static float EaseInOutQuad(float t) {
            float x = Clamp01(t);
            if (x < 0.5f) {
                return 2f * x * x;
            }

            float inv = 1f - x;
            return 1f - 2f * inv * inv;
        }

        public static float EaseInCubic(float t) {
            float x = Clamp01(t);
            return x * x * x;
        }

        public static float EaseOutCubic(float t) {
            float inv = 1f - Clamp01(t);
            return 1f - inv * inv * inv;
        }

        public static float EaseInOutCubic(float t) {
            float x = Clamp01(t);
            if (x < 0.5f) {
                return 4f * x * x * x;
            }

            float inv = -2f * x + 2f;
            return 1f - 0.5f * inv * inv * inv;
        }

        public static float EaseOutBack(float t, float overshoot = 1.70158f) {
            float x = Clamp01(t);
            float c1 = overshoot > 0f ? overshoot : 0f;
            float c3 = c1 + 1f;
            float u = x - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        public static float EaseInBack(float t, float overshoot = 1.70158f) {
            float x = Clamp01(t);
            float c1 = overshoot > 0f ? overshoot : 0f;
            float c3 = c1 + 1f;
            return c3 * x * x * x - c1 * x * x;
        }

        public static float EaseInExpo(float t) {
            float x = Clamp01(t);
            if (x <= 0f) {
                return 0f;
            }

            if (x >= 1f) {
                return 1f;
            }

            return Mathf.Pow(2f, 10f * x - 10f);
        }

        public static float EaseOutExpo(float t) {
            float x = Clamp01(t);
            if (x <= 0f) {
                return 0f;
            }

            if (x >= 1f) {
                return 1f;
            }

            return 1f - Mathf.Pow(2f, -10f * x);
        }

        public static float ExpDecay(float elapsedSincePeak, float decayRate) {
            if (!(elapsedSincePeak >= 0f)) {
                return 0f;
            }

            if (!(decayRate > 0f)) {
                return 1f;
            }

            return Mathf.Exp(-elapsedSincePeak * decayRate);
        }

        public static float PulseWindow(
            float time,
            float startTime,
            float endTime,
            float fadeInSeconds = 0.08f,
            float fadeOutSeconds = 0.18f) {
            if (!(endTime > startTime) || !(time > startTime) || !(time < endTime)) {
                return 0f;
            }

            float attack = fadeInSeconds > 1e-5f
                ? SmoothStep01((time - startTime) / fadeInSeconds)
                : 1f;
            float release = fadeOutSeconds > 1e-5f
                ? SmoothStep01((endTime - time) / fadeOutSeconds)
                : 1f;
            return attack * release;
        }

        public static float SnapBeforePeak(
            float time,
            float peakTime,
            float compressDuration,
            float minScale = 0.18f) {
            if (!(compressDuration > 1e-5f)) {
                return time < peakTime ? 1f : minScale;
            }

            float start = peakTime - compressDuration;
            if (time <= start) {
                return 1f;
            }

            if (time >= peakTime) {
                return minScale;
            }

            float u = (time - start) / compressDuration;
            return Mathf.Lerp(1f, minScale, EaseInExpo(u));
        }
    }

    public readonly struct FxPhaseClock {
        public readonly float Time;
        public readonly float Duration;
        public readonly float NormalizedTime;
        public readonly float ClimaxTime;

        public FxPhaseClock(float elapsedSeconds, float duration, float climaxTime = -1f) {
            float safeDuration = duration > 1e-5f ? duration : 1e-5f;
            float safeTime = elapsedSeconds > 0f ? elapsedSeconds : 0f;
            Time = safeTime;
            Duration = safeDuration;
            NormalizedTime = FxEase.Clamp01(safeTime / safeDuration);
            ClimaxTime = climaxTime >= 0f
                ? Mathf.Min(climaxTime, safeDuration)
                : safeDuration * 0.65f;
        }

        public static FxPhaseClock From(FxScriptContext ctx, float climaxTime = -1f) {
            if (ctx == null) {
                throw new ArgumentNullException(nameof(ctx));
            }

            return new FxPhaseClock(ctx.ElapsedSeconds, ctx.Duration, climaxTime);
        }

        public bool IsBeforeClimax => Time < ClimaxTime;
        public bool IsAtOrAfterClimax => Time >= ClimaxTime;
        public float TimeUntilClimax => ClimaxTime > Time ? ClimaxTime - Time : 0f;
        public float TimeSinceClimax => Time > ClimaxTime ? Time - ClimaxTime : 0f;
        public float PreClimaxProgress => ClimaxTime > 1e-5f ? FxEase.Clamp01(Time / ClimaxTime) : 1f;
        public float PostClimaxProgress => Duration > ClimaxTime + 1e-5f
            ? FxEase.Clamp01((Time - ClimaxTime) / (Duration - ClimaxTime))
            : (Time >= ClimaxTime ? 1f : 0f);

        public bool InWindow(float startTime, float endTime) {
            return Time >= startTime && Time <= endTime;
        }

        public float LocalProgress(float startTime, float endTime) {
            return FxEase.Remap01(Time, startTime, endTime);
        }

        public float LocalSmooth(float startTime, float endTime) {
            return FxEase.SmoothStep01(FxEase.Remap01(Time, startTime, endTime));
        }

        public float WindowEnvelope(
            float startTime,
            float endTime,
            float fadeInSeconds = 0.08f,
            float fadeOutSeconds = 0.18f) {
            return FxEase.PulseWindow(Time, startTime, endTime, fadeInSeconds, fadeOutSeconds);
        }

        public float ElapsedSince(float triggerTime) {
            return Time > triggerTime ? Time - triggerTime : 0f;
        }

        public float DecaySince(float triggerTime, float decayRate) {
            return Time >= triggerTime ? FxEase.ExpDecay(Time - triggerTime, decayRate) : 0f;
        }

        public float ClimaxFlash(float decayRate) {
            return Time >= ClimaxTime ? FxEase.ExpDecay(Time - ClimaxTime, decayRate) : 0f;
        }

        public float ClimaxSnap(float compressDuration, float minScale = 0.18f) {
            return FxEase.SnapBeforePeak(Time, ClimaxTime, compressDuration, minScale);
        }

        public int GetActIndex(float act2Start, float act3Start, float act4Start) {
            if (Time < act2Start) {
                return 1;
            }

            if (Time < act3Start) {
                return 2;
            }

            return Time < act4Start ? 3 : 4;
        }
    }
}
