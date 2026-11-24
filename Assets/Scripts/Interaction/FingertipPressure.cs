using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 손가락 하나의 누르는 세기(0~1) 계산(침투 깊이 → 세기). 위치가 떨려도 세기가 튀지 않게 단계마다 보정한다.
    /// 1. 침투 깊이를 (rest ~ full) 범위로 0~1로 바꾼다. rest는 가볍게 쥘 때, full은 꽉 쥘 때의 침투이고, pressureDeadZone 안은 0이다.
    /// 2. One Euro 필터로 떨림을 누른다(느릴 때는 강하게, 빠르게 쥘 때는 지연 없이).
    /// 3. 변화가 pressureChangeDeadband보다 작으면 무시한다. Crunch는 세기 변화량을 쌓아서 터지므로 떨림이 쌓이지 않게 한다.
    /// 4. 변화 속도를 pressureMaxSlew로 제한해서 한 프레임짜리 튐이 세기를 확 올리지 못하게 한다.
    /// 손가락 신뢰도가 Low이면 값을 갱신하지 않고 직전 세기를 유지한다. 장비와 무관하다(침투 깊이만 받는다).
    /// </summary>
    public sealed class FingertipPressure
    {
        // 변화 속도 추정에 쓰는 차단 주파수(Hz).
        private const float DerivativeCutoff = 1f;

        private float lastNormalized;
        private float velocity;
        private float smoothed;
        private bool hasValue;

        /// <summary>보정을 모두 거친 세기(0~1). 접촉점에 넣는 값이다.</summary>
        public float Value { get; private set; }

        /// <summary>필터 전, 침투 깊이를 범위로 바꾼 값(0~1). 진단용이다.</summary>
        public float Normalized { get; private set; }

        public void Reset()
        {
            hasValue = false;
            Value = 0f;
            Normalized = 0f;
            velocity = 0f;
            smoothed = 0f;
        }

        public float Update(float penetration, float rest, float full, float deltaTime, bool lowConfidence, WaxBallTuning tuning)
        {
            float dt = Mathf.Max(deltaTime, 1e-3f);
            float range = full - rest - tuning.pressureDeadZone;
            Normalized = range > 1e-4f ? Mathf.Clamp01((penetration - rest - tuning.pressureDeadZone) / range) : 0f;

            if (!hasValue)
            {
                hasValue = true;
                lastNormalized = Normalized;
                smoothed = Normalized;
                Value = Normalized;
                velocity = 0f;
                return Value;
            }

            float rawVelocity = (Normalized - lastNormalized) / dt;
            lastNormalized = Normalized;

            // 신뢰도가 낮으면 직전 세기를 유지한다.
            if (lowConfidence) return Value;

            velocity = Mathf.Lerp(velocity, rawVelocity, Alpha(DerivativeCutoff, dt));
            float cutoff = tuning.pressureMinCutoff + tuning.pressureBeta * Mathf.Abs(velocity);
            smoothed = Mathf.Lerp(smoothed, Normalized, Alpha(cutoff, dt));

            // 0과 1 근처의 떨림은 끝값으로 모으고(0에서 잔떨림이 남지 않게), 그 사이는 작은 변화를 무시한다.
            float deadband = tuning.pressureChangeDeadband;
            float target;
            if (smoothed < deadband * 0.5f) target = 0f;
            else if (smoothed > 1f - deadband * 0.5f) target = 1f;
            else target = Mathf.Abs(smoothed - Value) >= deadband ? smoothed : Value;

            Value = Mathf.MoveTowards(Value, target, tuning.pressureMaxSlew * dt);
            return Value;
        }

        private static float Alpha(float cutoff, float dt)
        {
            float tau = 1f / (2f * Mathf.PI * Mathf.Max(cutoff, 1e-3f));
            return 1f / (1f + tau / dt);
        }
    }
}
