using System.Globalization;
using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 손가락 끝 입력(IFingertipSource, 필터를 거친 것)과 공 중심(BallCenterEstimator)을 접촉점 입력(WaxBallContacts.SetContact)으로 바꾸는 어댑터.
    /// 손가락 끝이 공 표면(기준 반지름)에서 얼마나 안쪽으로 들어갔는지(침투 깊이)로 누르는 세기를 만든다(FingertipPressure).
    /// 공을 쥐고 있지 않거나(estimator.Holding), 손가락 끝이 공 표면에서 contactMargin보다 바깥이면 그 손가락의 접촉점은 지운다.
    /// 캘리브레이션: StartCalibration()을 부르면 "가볍게 쥐고 가만히"(침투 rest) → "꽉 쥐고 가만히"(침투 full) 순서로 손가락마다 잰다.
    /// 재는 동안은 공이 깨지지 않게 접촉점을 넣지 않는다. 결과는 PlayerPrefs에 저장해서 앱을 다시 켜도 쓴다.
    /// 장갑(WEART)이 세기를 직접 주는 입력은 이 어댑터를 거치지 않고 같은 SetContact를 부르면 된다.
    /// 화면 문자열은 영어다.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class HandContactAdapter : MonoBehaviour
    {
        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("손가락 끝 입력. IFingertipSource를 구현한 컴포넌트(FilteredFingertips 등).")]
        [SerializeField] private MonoBehaviour source;
        [SerializeField] private BallCenterEstimator estimator;
        [SerializeField] private WaxBallContacts contacts;

        private const string PrefsKey = "WaxBall.PressureCalibration";

        // 쥐기 판정이 잠깐 끊겨도(떨림으로 span 경계를 오갈 때) 접촉점을 바로 지우지 않는 시간(초)
        private const float HoldGrace = 0.15f;

        // 캘리브레이션: 각 단계 처음 이 시간(초)은 손을 자리 잡는 시간이라 재지 않는다.
        private const float CalibrationSettleSeconds = 0.7f;

        // 캘리브레이션 중 공을 쥔 상태가 이 시간(초) 넘게 끊기면 실패로 본다.
        private const float CalibrationLostHoldSeconds = 1f;
        private const int CalibrationMinSamples = 20;
        private const float MessageSeconds = 6f;

        private enum CalibrationPhase { None, Light, Firm }

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;

        private IFingertipSource sourceInterface;
        private readonly FingertipPressure[] pressures = new FingertipPressure[WaxBallStateMachine.FingerCount];
        private readonly FingertipSample[] samples = new FingertipSample[WaxBallStateMachine.FingerCount];
        private readonly float[] penetration = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] rest = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] full = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] sums = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] lightRest = new float[WaxBallStateMachine.FingerCount];
        private bool calibrated;
        private CalibrationPhase phase;
        private float phaseTime;
        private float calibrationLostTime;
        private int sampleCount;
        private float holdLostTime;
        private string message = "";
        private float messageUntil;

        public bool IsCalibrating => phase != CalibrationPhase.None;

        /// <summary>손가락의 보정을 모두 거친 세기(0~1).</summary>
        public float GetPressure(WaxFinger finger) => pressures[(int)finger].Value;

        /// <summary>손가락 끝의 침투 깊이(m). 공 표면 기준이고 안쪽이 양수다.</summary>
        public float GetPenetration(WaxFinger finger) => penetration[(int)finger];

        /// <summary>디버그 텍스트에 보여 줄 캘리브레이션 상태 한 줄.</summary>
        public string StatusText
        {
            get
            {
                var t = Tuning;
                if (phase == CalibrationPhase.Light)
                    return $"Cal: hold the ball LIGHTLY {Mathf.Max(0f, t.calibrationLightSeconds - phaseTime):0.0}s";
                if (phase == CalibrationPhase.Firm)
                    return $"Cal: SQUEEZE firmly {Mathf.Max(0f, t.calibrationFirmSeconds - phaseTime):0.0}s";
                if (Time.time < messageUntil) return message;
                return calibrated ? "Cal: saved" : "Cal: default";
            }
        }

        /// <summary>손가락별 세기와 침투 깊이(mm) 두 줄.</summary>
        public string PressureText =>
            $"Press: T {pressures[0].Value:0.00} I {pressures[1].Value:0.00} M {pressures[2].Value:0.00}\n" +
            $"Pen mm: T {penetration[0] * 1000f:0.0} I {penetration[1] * 1000f:0.0} M {penetration[2] * 1000f:0.0}";

        private void Awake()
        {
            sourceInterface = source as IFingertipSource;
            if (sourceInterface == null) Debug.LogError("HandContactAdapter: source가 IFingertipSource가 아니다.", this);
            for (int i = 0; i < pressures.Length; i++) pressures[i] = new FingertipPressure();
            LoadCalibration();
        }

        private void OnDisable()
        {
            if (contacts != null) contacts.ClearAllContacts();
        }

        /// <summary>캘리브레이션을 시작한다(왼손 엄지-중지 핀치 길게, 에디터에서는 O 키).</summary>
        public void StartCalibration()
        {
            phase = CalibrationPhase.Light;
            BeginPhase();
            message = "";
        }

        private void BeginPhase()
        {
            phaseTime = 0f;
            calibrationLostTime = 0f;
            sampleCount = 0;
            System.Array.Clear(sums, 0, sums.Length);
        }

        private void LateUpdate()
        {
            if (sourceInterface == null || estimator == null || contacts == null) return;

            var t = Tuning;
            float dt = Time.deltaTime;
            float radius = t.ballDiameter * 0.5f + t.ballFingertipPadOffset;

            bool allTracked = true;
            for (int i = 0; i < samples.Length; i++)
            {
                sourceInterface.TryGetFingertip((WaxFinger)i, out FingertipSample sample);
                samples[i] = sample;
                if (!sample.tracked) { allTracked = false; penetration[i] = 0f; continue; }
                penetration[i] = estimator.HasCenter ? radius - Vector3.Distance(sample.worldPosition, estimator.Center) : 0f;
            }

            if (IsCalibrating)
            {
                // 재는 동안은 공이 깨지지 않게 접촉점을 넣지 않는다.
                ClearAll();
                UpdateCalibration(dt, allTracked);
                return;
            }

            // 공을 쥔 상태가 잠깐 끊기는 것은 넘기고, 오래 끊기면 접촉점을 모두 지운다.
            holdLostTime = estimator.Holding ? 0f : holdLostTime + dt;
            if (!estimator.HasCenter || holdLostTime > HoldGrace)
            {
                ClearAll();
                return;
            }

            for (int i = 0; i < samples.Length; i++)
            {
                var finger = (WaxFinger)i;
                if (!samples[i].tracked)
                {
                    contacts.ClearContact(finger);
                    pressures[i].Reset();
                    continue;
                }

                float pressure = pressures[i].Update(penetration[i], GetRest(i), GetFull(i), dt, !samples[i].highConfidence, t);

                // 손가락 끝이 공 표면보다 contactMargin 넘게 바깥이면 닿지 않은 것이다.
                if (penetration[i] > -t.contactMargin)
                    contacts.SetContact(finger, estimator.ToBallSpace(samples[i].worldPosition), pressure);
                else
                    contacts.ClearContact(finger);
            }
        }

        /// <summary>저장된 캘리브레이션을 지우고 기본값(pressureFullDepth)으로 돌아간다. 에디터에서 컴포넌트 메뉴로 부른다.</summary>
        [ContextMenu("Clear Saved Calibration")]
        public void ClearSavedCalibration()
        {
            PlayerPrefs.DeleteKey(PrefsKey);
            calibrated = false;
            message = "Cal: cleared";
            messageUntil = Time.time + MessageSeconds;
        }

        private float GetRest(int i) => calibrated ? rest[i] : 0f;
        private float GetFull(int i) => calibrated ? full[i] : Tuning.pressureFullDepth;

        private void ClearAll()
        {
            contacts.ClearAllContacts();
            for (int i = 0; i < pressures.Length; i++) pressures[i].Reset();
        }

        private void UpdateCalibration(float dt, bool allTracked)
        {
            var t = Tuning;
            bool ok = estimator.Holding && allTracked;
            calibrationLostTime = ok ? 0f : calibrationLostTime + dt;
            if (calibrationLostTime > CalibrationLostHoldSeconds)
            {
                FailCalibration("Cal: failed (lost the ball)");
                return;
            }

            phaseTime += dt;
            if (ok && phaseTime >= CalibrationSettleSeconds)
            {
                for (int i = 0; i < sums.Length; i++) sums[i] += penetration[i];
                sampleCount++;
            }

            float duration = phase == CalibrationPhase.Light ? t.calibrationLightSeconds : t.calibrationFirmSeconds;
            if (phaseTime < duration) return;

            if (sampleCount < CalibrationMinSamples)
            {
                FailCalibration("Cal: failed (too few samples)");
                return;
            }

            if (phase == CalibrationPhase.Light)
            {
                for (int i = 0; i < sums.Length; i++) lightRest[i] = sums[i] / sampleCount;
                phase = CalibrationPhase.Firm;
                BeginPhase();
                return;
            }

            var newFull = new float[full.Length];
            for (int i = 0; i < newFull.Length; i++)
            {
                newFull[i] = sums[i] / sampleCount;
                if (newFull[i] - lightRest[i] < t.calibrationMinRange)
                {
                    FailCalibration($"Cal: failed ({(WaxFinger)i} range too small)");
                    return;
                }
            }

            System.Array.Copy(lightRest, rest, rest.Length);
            System.Array.Copy(newFull, full, full.Length);
            calibrated = true;
            SaveCalibration();
            phase = CalibrationPhase.None;
            message = $"Cal: done, range mm T {(full[0] - rest[0]) * 1000f:0.0} I {(full[1] - rest[1]) * 1000f:0.0} M {(full[2] - rest[2]) * 1000f:0.0}";
            messageUntil = Time.time + MessageSeconds;
        }

        // 실패하면 이전 값(저장된 값 또는 기본값)을 그대로 쓴다.
        private void FailCalibration(string reason)
        {
            phase = CalibrationPhase.None;
            message = reason;
            messageUntil = Time.time + MessageSeconds;
        }

        private void SaveCalibration()
        {
            var parts = new string[rest.Length + full.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                parts[i] = rest[i].ToString("F5", CultureInfo.InvariantCulture);
                parts[rest.Length + i] = full[i].ToString("F5", CultureInfo.InvariantCulture);
            }
            PlayerPrefs.SetString(PrefsKey, string.Join(",", parts));
            PlayerPrefs.Save();
        }

        private void LoadCalibration()
        {
            string saved = PlayerPrefs.GetString(PrefsKey, "");
            if (string.IsNullOrEmpty(saved)) return;

            string[] parts = saved.Split(',');
            if (parts.Length != rest.Length + full.Length) return;

            var loadedRest = new float[rest.Length];
            var loadedFull = new float[full.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out loadedRest[i])) return;
                if (!float.TryParse(parts[rest.Length + i], NumberStyles.Float, CultureInfo.InvariantCulture, out loadedFull[i])) return;
                if (loadedFull[i] - loadedRest[i] < 0.001f) return;
            }

            System.Array.Copy(loadedRest, rest, rest.Length);
            System.Array.Copy(loadedFull, full, full.Length);
            calibrated = true;
        }
    }
}
