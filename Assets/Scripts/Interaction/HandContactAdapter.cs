using System.Globalization;
using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 손가락 끝 입력(IFingertipSource, 필터를 거친 것)과 공 중심(BallCenterEstimator)을 접촉점 입력(WaxBallContacts.SetContact)으로 바꾸는 어댑터.
    /// 누르는 세기(0~1)를 어디서 만들지는 Inspector의 Pressure Source로 고른다. 세기는 항상 손가락마다 따로 만들고 평균 내지 않는다
    /// (누른 손가락 근처만 깨지게 하려고). 전체 grip은 WaxBallContacts가 접촉점 세기를 합쳐서 따로 만든다.
    /// - FingerCurl: 손가락별 굽힘값(IFingerCurlSource: 지금은 Quest 손 관절 굽힘, 나중에는 WEART Closure). 허공에서 주먹을 쥐어도 깨지지 않게
    ///   손끝이 공 표면 근처에 있을 때만 세기로 인정한다.
    /// - FingertipPenetration: 손끝이 공 표면(기준 반지름)에서 얼마나 안쪽으로 들어갔는지(침투 깊이, FingertipPressure).
    /// 공을 쥐고 있지 않거나(estimator.Holding), 손가락 끝이 공 표면에서 contactMargin보다 바깥이면 그 손가락의 접촉점은 지운다.
    /// 캘리브레이션: StartCalibration()을 부르면 굽힘 방식은 "손 펴기" → "공 가볍게 쥐고 가만히" → "공 꽉 쥐고 가만히",
    /// 침투 방식은 "가볍게" → "꽉" 순서로 손가락마다 잰다. 재는 동안은 공이 깨지지 않게 접촉점을 넣지 않는다.
    /// 결과는 방식마다 따로 PlayerPrefs에 저장해서 앱을 다시 켜도 쓴다.
    /// 장갑(WEART)이 세기를 직접 주는 입력은 이 어댑터를 거치지 않고 같은 SetContact를 불러도 된다.
    /// 화면 문자열은 영어다.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class HandContactAdapter : MonoBehaviour
    {
        public enum PressureSource
        {
            /// <summary>손가락별 굽힘값(IFingerCurlSource)과 손끝 위치(공 표면 근처 확인).</summary>
            FingerCurl,
            /// <summary>손끝이 공 표면 안쪽으로 들어간 깊이.</summary>
            FingertipPenetration
        }

        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("손가락 끝 입력. IFingertipSource를 구현한 컴포넌트(FilteredFingertips 등).")]
        [SerializeField] private MonoBehaviour source;
        [SerializeField] private BallCenterEstimator estimator;
        [SerializeField] private WaxBallContacts contacts;

        [Header("누르는 세기")]
        [Tooltip("세기를 어디서 만들지 고른다. FingerCurl은 아래 Curl Source가 필요하다.")]
        [SerializeField] private PressureSource pressureSource = PressureSource.FingerCurl;
        [Tooltip("손가락별 굽힘값 입력. IFingerCurlSource를 구현한 컴포넌트(QuestFingerCurl). 장갑 칸이 비어 있을 때 쓴다.")]
        [SerializeField] private MonoBehaviour curlSource;
        [Tooltip("장갑(WEART) 굽힘값 입력(IFingerCurlSource). 비어 있으면 위의 Curl Source(Quest 굽힘값)를 그대로 쓰고, 채우면 이쪽만 쓴다. 장갑과 Quest는 굽힘값 범위가 달라서 캘리브레이션도 따로 저장한다.")]
        [SerializeField] private MonoBehaviour gloveCurlSource;

        private const string PenetrationPrefsKey = "WaxBall.PressureCalibration";
        private const string CurlPrefsKey = "WaxBall.CurlCalibration";
        private const string GloveCurlPrefsKey = "WaxBall.CurlCalibration.Glove";

        // 쥐기 판정이 잠깐 끊겨도(떨림으로 span 경계를 오갈 때) 접촉점을 바로 지우지 않는 시간(초)
        private const float HoldGrace = 0.15f;

        // 캘리브레이션: 각 단계 처음 이 시간(초)은 손을 자리 잡는 시간이라 재지 않는다.
        private const float CalibrationSettleSeconds = 0.7f;

        // 캘리브레이션 중 필요한 입력이 이 시간(초) 넘게 끊기면 실패로 본다.
        private const float CalibrationLostHoldSeconds = 1f;
        private const int CalibrationMinSamples = 20;
        private const float MessageSeconds = 6f;

        private enum CalibrationPhase { None, Open, Light, Firm }

        // 방식 하나의 캘리브레이션 값. open은 굽힘 방식에서만 쓴다.
        private sealed class Calibration
        {
            public bool done;
            public readonly float[] open = new float[WaxBallStateMachine.FingerCount];
            public readonly float[] light = new float[WaxBallStateMachine.FingerCount];
            public readonly float[] firm = new float[WaxBallStateMachine.FingerCount];
        }

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;

        private IFingertipSource sourceInterface;
        private IFingerCurlSource curlInterface;
        private readonly FingertipPressure[] pressures = new FingertipPressure[WaxBallStateMachine.FingerCount];
        private readonly FingertipSample[] samples = new FingertipSample[WaxBallStateMachine.FingerCount];
        private readonly float[] penetration = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] curl = new float[WaxBallStateMachine.FingerCount];
        private readonly bool[] curlValid = new bool[WaxBallStateMachine.FingerCount];
        private readonly bool[] curlHigh = new bool[WaxBallStateMachine.FingerCount];
        private readonly float[] sums = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] openMeasured = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] lightMeasured = new float[WaxBallStateMachine.FingerCount];
        private readonly Calibration penetrationCalibration = new Calibration();
        private readonly Calibration curlCalibration = new Calibration();
        private CalibrationPhase phase;
        private float phaseTime;
        private float calibrationLostTime;
        private int sampleCount;
        private float holdLostTime;
        private string message = "";
        private float messageUntil;
        private bool anchorCaptured;

        private string CurlKey => usingGlove ? GloveCurlPrefsKey : CurlPrefsKey;
        private bool usingGlove;

        private bool UseCurl => pressureSource == PressureSource.FingerCurl;
        private Calibration ActiveCalibration => UseCurl ? curlCalibration : penetrationCalibration;

        public PressureSource Source => pressureSource;
        public bool IsCalibrating => phase != CalibrationPhase.None;

        /// <summary>손가락의 보정을 모두 거친 세기(0~1).</summary>
        public float GetPressure(WaxFinger finger) => pressures[(int)finger].Value;

        /// <summary>손가락 끝의 침투 깊이(m). 공 표면 기준이고 안쪽이 양수다.</summary>
        public float GetPenetration(WaxFinger finger) => penetration[(int)finger];

        /// <summary>손가락 굽힘값(0~1). 입력이 없으면 값이 없다(IsCurlValid가 false).</summary>
        public float GetCurl(WaxFinger finger) => curl[(int)finger];
        public bool IsCurlValid(WaxFinger finger) => curlValid[(int)finger];

        /// <summary>디버그 텍스트에 보여 줄 캘리브레이션 상태 한 줄.</summary>
        public string StatusText
        {
            get
            {
                var t = Tuning;
                switch (phase)
                {
                    case CalibrationPhase.Open:
                        return $"Cal: OPEN your hand, hold still {Mathf.Max(0f, t.calibrationOpenSeconds - phaseTime):0.0}s";
                    case CalibrationPhase.Light:
                        return $"Cal: hold the ball LIGHTLY {Mathf.Max(0f, t.calibrationLightSeconds - phaseTime):0.0}s";
                    case CalibrationPhase.Firm:
                        return $"Cal: SQUEEZE firmly {Mathf.Max(0f, t.calibrationFirmSeconds - phaseTime):0.0}s";
                }
                if (Time.time < messageUntil) return message;
                return ActiveCalibration.done ? "Cal: saved" : "Cal: default";
            }
        }

        /// <summary>손가락별 세기, 침투 깊이(mm), (굽힘 방식이면) 굽힘값 줄.</summary>
        public string PressureText
        {
            get
            {
                string text =
                    $"Press: T {pressures[0].Value:0.00} I {pressures[1].Value:0.00} M {pressures[2].Value:0.00} ({(UseCurl ? (usingGlove ? "glove" : "curl") : "pen")})\n" +
                    $"Pen mm: T {penetration[0] * 1000f:0.0} I {penetration[1] * 1000f:0.0} M {penetration[2] * 1000f:0.0}";
                if (UseCurl)
                    text += $"\nCurl: T {CurlString(0)} I {CurlString(1)} M {CurlString(2)}";
                return text;
            }
        }

        private string CurlString(int i) => curlValid[i] ? curl[i].ToString("0.00", CultureInfo.InvariantCulture) : "--";

        private void Awake()
        {
            sourceInterface = source as IFingertipSource;
            if (sourceInterface == null) Debug.LogError("HandContactAdapter: source가 IFingertipSource가 아니다.", this);
            var glove = gloveCurlSource as IFingerCurlSource;
            usingGlove = glove != null;
            curlInterface = usingGlove ? glove : curlSource as IFingerCurlSource;
            if (UseCurl && curlInterface == null) Debug.LogError("HandContactAdapter: Pressure Source가 FingerCurl인데 curlSource가 IFingerCurlSource가 아니다.", this);
            for (int i = 0; i < pressures.Length; i++) pressures[i] = new FingertipPressure();
            LoadCalibration(PenetrationPrefsKey, penetrationCalibration, false);
            LoadCalibration(CurlKey, curlCalibration, true);
        }

        private void OnDisable()
        {
            if (contacts != null) contacts.ClearAllContacts();
        }

        /// <summary>캘리브레이션을 시작한다(왼손 엄지-중지 핀치 길게, 에디터에서는 O 키).</summary>
        public void StartCalibration()
        {
            phase = UseCurl ? CalibrationPhase.Open : CalibrationPhase.Light;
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

        private float RestValue(int i)
        {
            var t = Tuning;
            if (UseCurl) return curlCalibration.done ? curlCalibration.light[i] : t.curlDefaultLight;
            return penetrationCalibration.done ? penetrationCalibration.light[i] : 0f;
        }

        private float FullValue(int i)
        {
            var t = Tuning;
            if (UseCurl) return curlCalibration.done ? curlCalibration.firm[i] : t.curlDefaultFirm;
            return penetrationCalibration.done ? penetrationCalibration.firm[i] : t.pressureFullDepth;
        }

        private float OpenValue(int i) => curlCalibration.done ? curlCalibration.open[i] : Tuning.curlDefaultOpen;

        // 굽힘 방식에서는 굽힘값을, 침투 방식에서는 침투 깊이를 잰다.
        private float Measured(int i) => UseCurl ? curl[i] : penetration[i];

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

            bool allCurl = true;
            for (int i = 0; i < curl.Length; i++)
            {
                curlValid[i] = false;
                curlHigh[i] = false;
                curl[i] = 0f;
                if (curlInterface != null && curlInterface.TryGetCurl((WaxFinger)i, out float value, out bool high))
                {
                    curl[i] = value;
                    curlHigh[i] = high;
                    curlValid[i] = true;
                }
                else allCurl = false;
            }

            if (IsCalibrating)
            {
                // 재는 동안은 공이 깨지지 않게 접촉점을 넣지 않는다.
                ClearAll();
                UpdateCalibration(dt, UseCurl ? allCurl : allTracked);
                return;
            }

            // 공을 쥔 상태가 잠깐 끊기는 것은 넘기고, 오래 끊기면 접촉점을 모두 지운다.
            holdLostTime = estimator.Holding ? 0f : holdLostTime + dt;
            if (!estimator.HasCenter || holdLostTime > HoldGrace)
            {
                ClearAll();
                return;
            }

            bool spanOk = !UseCurl || SpanWideEnough(t);

            for (int i = 0; i < samples.Length; i++)
            {
                var finger = (WaxFinger)i;
                if (!samples[i].tracked || (UseCurl && !curlValid[i]))
                {
                    contacts.ClearContact(finger);
                    pressures[i].Reset();
                    continue;
                }

                if (UseCurl)
                {
                    // 허공에서 쥔 주먹은 세기로 인정하지 않는다: 손끝이 공 표면 근처(바깥 contactMargin ~ 안쪽 curlContactMaxPenetration)에 있고,
                    // 세 손끝이 공 지름만큼 벌어져 있고, 이 손가락이 편 손보다 충분히 굽혀져 있을 때만 쓴다.
                    float grip = OpenValue(i) + (RestValue(i) - OpenValue(i)) * t.curlGripFraction;
                    bool nearSurface = penetration[i] > -t.contactMargin && penetration[i] < t.curlContactMaxPenetration;
                    if (!spanOk || !nearSurface || curl[i] < grip)
                    {
                        contacts.ClearContact(finger);
                        pressures[i].Reset();
                        continue;
                    }

                    float curlPressure = pressures[i].Update(curl[i], RestValue(i), FullValue(i), t.curlDeadZone, dt, !curlHigh[i], t);
                    contacts.SetContact(finger, estimator.ToBallSpace(samples[i].worldPosition), curlPressure);
                    continue;
                }

                float pressure = pressures[i].Update(penetration[i], RestValue(i), FullValue(i), t.pressureDeadZone, dt, !samples[i].highConfidence, t);

                // 손가락 끝이 공 표면보다 contactMargin 넘게 바깥이면 닿지 않은 것이다.
                if (penetration[i] > -t.contactMargin)
                    contacts.SetContact(finger, estimator.ToBallSpace(samples[i].worldPosition), pressure);
                else
                    contacts.ClearContact(finger);
            }
        }

        // 추적되는 손끝 중 가장 먼 두 점의 거리가 공 지름 * curlMinSpanScale 이상인가(주먹이면 손끝이 모여 있다).
        private bool SpanWideEnough(WaxBallTuning t)
        {
            float widest = 0f;
            for (int a = 0; a < samples.Length; a++)
            {
                if (!samples[a].tracked) continue;
                for (int b = a + 1; b < samples.Length; b++)
                {
                    if (!samples[b].tracked) continue;
                    widest = Mathf.Max(widest, Vector3.Distance(samples[a].worldPosition, samples[b].worldPosition));
                }
            }
            return widest >= t.ballDiameter * t.curlMinSpanScale;
        }

        /// <summary>저장된 캘리브레이션(지금 고른 방식의 것)을 지우고 기본값으로 돌아간다. 에디터에서 컴포넌트 메뉴로 부른다.</summary>
        [ContextMenu("Clear Saved Calibration")]
        public void ClearSavedCalibration()
        {
            PlayerPrefs.DeleteKey(UseCurl ? CurlKey : PenetrationPrefsKey);
            ActiveCalibration.done = false;
            message = "Cal: cleared";
            messageUntil = Time.time + MessageSeconds;
        }

        private void ClearAll()
        {
            contacts.ClearAllContacts();
            for (int i = 0; i < pressures.Length; i++) pressures[i].Reset();
        }

        private void UpdateCalibration(float dt, bool inputOk)
        {
            var t = Tuning;

            // 공을 쥐는 단계(가볍게, 꽉)에서는 공을 쥔 상태여야 재고, 손 펴기 단계는 입력만 있으면 된다.
            bool ok = inputOk && (phase == CalibrationPhase.Open || estimator.Holding);
            calibrationLostTime = ok ? 0f : calibrationLostTime + dt;
            if (calibrationLostTime > CalibrationLostHoldSeconds)
            {
                FailCalibration(phase == CalibrationPhase.Open ? "Cal: failed (lost the hand)" : "Cal: failed (lost the ball)");
                return;
            }

            phaseTime += dt;
            if (ok && phaseTime >= CalibrationSettleSeconds)
            {
                for (int i = 0; i < sums.Length; i++) sums[i] += Measured(i);
                sampleCount++;
            }

            float duration = phase == CalibrationPhase.Open ? t.calibrationOpenSeconds
                : phase == CalibrationPhase.Light ? t.calibrationLightSeconds : t.calibrationFirmSeconds;
            if (phaseTime < duration) return;

            if (sampleCount < CalibrationMinSamples)
            {
                FailCalibration("Cal: failed (too few samples)");
                return;
            }

            if (phase == CalibrationPhase.Open)
            {
                for (int i = 0; i < sums.Length; i++) openMeasured[i] = sums[i] / sampleCount;
                phase = CalibrationPhase.Light;
                BeginPhase();
                return;
            }

            if (phase == CalibrationPhase.Light)
            {
                for (int i = 0; i < sums.Length; i++) lightMeasured[i] = sums[i] / sampleCount;

                // 공을 편하게 쥔 이 자리를 공 위치(손목 기준)로 저장한다. 모드가 WristAnchored일 때 이후 공이 손목을 따라간다.
                anchorCaptured = estimator.TryCaptureWristAnchor();
                phase = CalibrationPhase.Firm;
                BeginPhase();
                return;
            }

            float minRange = UseCurl ? t.curlCalibrationMinRange : t.calibrationMinRange;
            var firmMeasured = new float[sums.Length];
            for (int i = 0; i < firmMeasured.Length; i++)
            {
                firmMeasured[i] = sums[i] / sampleCount;
                if (firmMeasured[i] - lightMeasured[i] < minRange)
                {
                    FailCalibration($"Cal: failed ({(WaxFinger)i} range too small)");
                    return;
                }
                if (UseCurl && lightMeasured[i] <= openMeasured[i])
                {
                    FailCalibration($"Cal: failed ({(WaxFinger)i} open >= light)");
                    return;
                }
            }

            var result = ActiveCalibration;
            System.Array.Copy(openMeasured, result.open, result.open.Length);
            System.Array.Copy(lightMeasured, result.light, result.light.Length);
            System.Array.Copy(firmMeasured, result.firm, result.firm.Length);
            result.done = true;
            SaveCalibration(UseCurl ? CurlKey : PenetrationPrefsKey, result, UseCurl);
            phase = CalibrationPhase.None;

            float scale = UseCurl ? 100f : 1000f;
            string unit = UseCurl ? "x100" : "mm";
            message = $"Cal: done, range {unit} T {(result.firm[0] - result.light[0]) * scale:0.0} I {(result.firm[1] - result.light[1]) * scale:0.0} M {(result.firm[2] - result.light[2]) * scale:0.0}{(anchorCaptured ? ", ball anchored" : "")}";
            messageUntil = Time.time + MessageSeconds;
        }

        // 실패하면 이전 값(저장된 값 또는 기본값)을 그대로 쓴다.
        private void FailCalibration(string reason)
        {
            phase = CalibrationPhase.None;
            message = reason;
            messageUntil = Time.time + MessageSeconds;
        }

        // 침투 방식: rest(가볍게) 세 개 + full(꽉) 세 개. 굽힘 방식: open, light, firm 세 개씩.
        private static void SaveCalibration(string key, Calibration cal, bool withOpen)
        {
            int n = cal.light.Length;
            var parts = new string[(withOpen ? 3 : 2) * n];
            for (int i = 0; i < n; i++)
            {
                int k = 0;
                if (withOpen) parts[k++ * n + i] = Format(cal.open[i]);
                parts[k++ * n + i] = Format(cal.light[i]);
                parts[k * n + i] = Format(cal.firm[i]);
            }
            PlayerPrefs.SetString(key, string.Join(",", parts));
            PlayerPrefs.Save();
        }

        private static string Format(float value) => value.ToString("F5", CultureInfo.InvariantCulture);

        private static void LoadCalibration(string key, Calibration cal, bool withOpen)
        {
            string saved = PlayerPrefs.GetString(key, "");
            if (string.IsNullOrEmpty(saved)) return;

            int n = cal.light.Length;
            int groups = withOpen ? 3 : 2;
            string[] parts = saved.Split(',');
            if (parts.Length != groups * n) return;

            var open = new float[n];
            var light = new float[n];
            var firm = new float[n];
            for (int i = 0; i < n; i++)
            {
                int k = 0;
                if (withOpen && !Parse(parts[k++ * n + i], out open[i])) return;
                if (!Parse(parts[k++ * n + i], out light[i])) return;
                if (!Parse(parts[k * n + i], out firm[i])) return;
                if (firm[i] - light[i] < 0.001f) return;
            }

            System.Array.Copy(open, cal.open, n);
            System.Array.Copy(light, cal.light, n);
            System.Array.Copy(firm, cal.firm, n);
            cal.done = true;
        }

        private static bool Parse(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
