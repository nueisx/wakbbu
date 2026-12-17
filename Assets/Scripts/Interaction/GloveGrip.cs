using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 장갑 모드의 쥐기 입력. 손가락 인식(핸드트래킹)은 쓰지 않고, 장갑 굽힘값(IFingerCurlSource, 보통 WeArtFingerCurl의 Closure 0~1)만으로
    /// 손가락마다 누르는 세기를 만들어 WaxBallContacts에 넣는다.
    /// - 접촉 자리는 공 표면의 정해진 위치다(WaxBallTuning: 엄지 앞, 검지/중지 뒤). 공 로컬 방향이라 공이 컨트롤러와 함께 돌면 같이 돈다.
    /// - 허공 주먹 방지: Closure가 Glove Air Fist Closure(기본 0.85) 이상이면 공이 없는 것으로 보고 그 손가락의 접촉을 지운다(세기 0).
    /// - 세기: Closure를 가볍게 쥘 때(Light) = 0.3, 꽉 쥘 때(Firm) = 1이 되게 손가락마다 따로 편다. 값은 반대 손 컨트롤러의
    ///   "옆 그립 버튼을 누른 채 스틱 누르기"로 캘리브레이션(가볍게 쥐기 → 꽉 쥐기)하고 PlayerPrefs에 남긴다. 안 했으면 Tuning의 기본값을 쓴다.
    /// 장갑 SDK를 직접 부르지 않는다(IFingerCurlSource만 쓴다). 화면 문자열은 영어다.
    /// </summary>
    public class GloveGrip : MonoBehaviour, IDebugStatus
    {
        private enum CalPhase { None, Light, Firm }

        [SerializeField] private WaxBallTuning tuning;
        [SerializeField] private WaxBallContacts contacts;
        [Tooltip("장갑 굽힘 입력. IFingerCurlSource를 구현한 컴포넌트(WeArtFingerCurl).")]
        [SerializeField] private MonoBehaviour curlSource;
        [SerializeField] private OVRInput.Button calibrateButton = OVRInput.Button.PrimaryThumbstick;
        [Tooltip("캘리브레이션은 이 버튼을 누른 채 위 버튼을 눌러 시작한다(안 누르고 스틱만 누르면 WEART 캘리브레이션).")]
        [SerializeField] private OVRInput.Button modifierButton = OVRInput.Button.PrimaryHandTrigger;

        private const string PrefsKey = "WaxBall.GloveCalibration";
        private const float SettleSeconds = 0.7f;
        private const float MinRange = 0.03f;

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private IFingerCurlSource source;
        private readonly float[] smoothed = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] held = new float[WaxBallStateMachine.FingerCount]; // 떨림 무시 구간을 거친 값
        private readonly bool[] hasValue = new bool[WaxBallStateMachine.FingerCount];
        private readonly float[] closure = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] pressure = new float[WaxBallStateMachine.FingerCount];
        private readonly bool[] airFist = new bool[WaxBallStateMachine.FingerCount];
        private readonly float[] lightValue = new float[WaxBallStateMachine.FingerCount];
        private readonly float[] firm = new float[WaxBallStateMachine.FingerCount];
        private bool calibrated;

        private CalPhase phase;
        private float phaseStart;
        private readonly float[] sum = new float[WaxBallStateMachine.FingerCount];
        private readonly int[] samples = new int[WaxBallStateMachine.FingerCount];
        private readonly float[] lightMeasured = new float[WaxBallStateMachine.FingerCount];
        private string calMessage = "";
        private float calMessageUntil;

        private GloveBallAnchor anchor;

        public bool ShowAtTop => true;

        private void Awake()
        {
            source = curlSource as IFingerCurlSource;
            if (source == null) Debug.LogError("GloveGrip: curlSource가 IFingerCurlSource가 아니다.", this);
            if (contacts == null) contacts = FindObjectOfType<WaxBallContacts>();
            anchor = FindObjectOfType<GloveBallAnchor>();
            if (contacts != null)
            {
                // 골무가 헐거워 한 손가락만 반응해도 깨지도록 공 전체 grip은 손가락별 세기의 최댓값으로 한다(평균 아님).
                contacts.Aggregation = GripAggregation.Max;
                // 공을 계속 쥐고 있으므로 리셋 뒤에는 손을 풀 때까지가 아니라 짧은 시간만 무시한다.
                if (contacts.StateMachine != null) contacts.StateMachine.SetResetIgnoreSeconds(Tuning.gloveResetIgnoreSeconds);
            }
            ResetToDefaults();
            LoadCalibration();
        }

        private void OnDisable()
        {
            if (contacts != null) contacts.ClearAllContacts();
        }

        private OVRInput.Controller ButtonController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;

        private void ResetToDefaults()
        {
            for (int i = 0; i < lightValue.Length; i++)
            {
                lightValue[i] = Tuning.gloveDefaultLight;
                firm[i] = Tuning.gloveDefaultFirm;
            }
            calibrated = false;
        }

        private void Update()
        {
            if (OVRInput.Get(modifierButton, ButtonController) && OVRInput.GetDown(calibrateButton, ButtonController)) StartCalibration();

            if (source == null || contacts == null) return;

            var t0 = Tuning;
            // 위치 맞추기(ALIGN) 전, 그리고 붙인 직후 gloveAttachIgnoreSeconds 동안은 공이 손에 없으므로 접촉을 넣지 않는다(맞추기 전에 깨지지 않게). 굽힘 값 읽기와 캘리브레이션은 계속한다.
            bool blocked = anchor != null && (!anchor.Aligned || anchor.SecondsSinceFollow < t0.gloveAttachIgnoreSeconds);
            if (blocked) contacts.ClearAllContacts();

            var t = Tuning;
            float alpha = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(t.gloveSmoothSeconds, 0.001f));

            for (int i = 0; i < WaxBallStateMachine.FingerCount; i++)
            {
                var finger = (WaxFinger)i;
                if (!source.TryGetCurl(finger, out float curl, out _))
                {
                    hasValue[i] = false;
                    airFist[i] = false;
                    pressure[i] = 0f;
                    contacts.ClearContact(finger);
                    continue;
                }

                // 처음 값은 그대로 받고 그다음부터 부드럽게 따라간다(다시 값이 들어올 때 옛 값에서 끌려오지 않게).
                smoothed[i] = hasValue[i] ? Mathf.Lerp(smoothed[i], curl, alpha) : curl;
                // 떨림 무시 구간: 부드럽게 한 값이 마지막 인정 값에서 dz 미만으로 움직이면 변화로 세지 않는다. 넘으면 넘은 만큼만 따라간다.
                // 세기, 주무르기(섞임), Crunch가 모두 이 값에서 나온다.
                float dz = t.gloveJitterDeadZone;
                if (!hasValue[i]) held[i] = smoothed[i];
                else if (smoothed[i] - held[i] > dz) held[i] = smoothed[i] - dz;
                else if (held[i] - smoothed[i] > dz) held[i] = smoothed[i] + dz;
                hasValue[i] = true;
                closure[i] = held[i];

                // 캘리브레이션 전에는 허공 주먹 판정을 끈다. 한 뒤에는 꽉 쥐기 값보다 margin 이상 클 때만 AIR.
                airFist[i] = calibrated && closure[i] >= firm[i] + t.gloveAirFistMargin;
                if (airFist[i])
                {
                    pressure[i] = 0f;
                    contacts.ClearContact(finger);
                    continue;
                }

                pressure[i] = ToPressure(i, closure[i]);
                if (blocked) pressure[i] = 0f;
                else contacts.SetContactLocal(finger, Direction(finger), pressure[i]);
            }

            if (phase != CalPhase.None) UpdateCalibration();
        }

        private Vector3 Direction(WaxFinger finger)
        {
            var t = Tuning;
            Vector3 d = finger == WaxFinger.Thumb ? t.gloveThumbDirection : finger == WaxFinger.Index ? t.gloveIndexDirection : t.gloveMiddleDirection;
            return d.sqrMagnitude < 1e-6f ? Vector3.forward : d.normalized;
        }

        // 0 ~ Light를 0 ~ 0.3, Light ~ Firm을 0.3 ~ 1로 편다(Firm 위는 1).
        private float ToPressure(int i, float value)
        {
            float l = Mathf.Max(0.01f, lightValue[i]);
            float f = Mathf.Max(l + 0.01f, firm[i]);
            if (value <= l) return Mathf.Clamp01(value / l) * 0.3f;
            return Mathf.Clamp01(0.3f + 0.7f * (value - l) / (f - l));
        }

        /// <summary>가볍게 쥐기 → 꽉 쥐기 순서로 손가락별 Closure를 잰다. 장갑이 값을 내지 않으면 시작하지 않는다.</summary>
        [ContextMenu("Start Glove Calibration")]
        public void StartCalibration()
        {
            if (source == null) return;
            bool anyValue = false;
            for (int i = 0; i < hasValue.Length; i++) anyValue |= hasValue[i];
            if (!anyValue)
            {
                Message("Glove cal: no glove values (WEART not calibrated?)");
                return;
            }
            BeginPhase(CalPhase.Light);
        }

        private void BeginPhase(CalPhase next)
        {
            phase = next;
            phaseStart = Time.unscaledTime;
            for (int i = 0; i < sum.Length; i++)
            {
                sum[i] = 0f;
                samples[i] = 0;
            }
        }

        private void UpdateCalibration()
        {
            float elapsed = Time.unscaledTime - phaseStart;
            if (elapsed >= SettleSeconds)
            {
                for (int i = 0; i < sum.Length; i++)
                {
                    if (!hasValue[i]) continue;
                    sum[i] += smoothed[i]; // 캘리브레이션은 평균이라 떨림 무시 구간 이전의 부드러운 값을 쓴다
                    samples[i]++;
                }
            }

            if (elapsed < Tuning.gloveCalibrationSeconds) return;

            if (phase == CalPhase.Light)
            {
                for (int i = 0; i < sum.Length; i++) lightMeasured[i] = samples[i] > 0 ? sum[i] / samples[i] : -1f;
                BeginPhase(CalPhase.Firm);
                return;
            }

            // Firm 끝: 손가락마다 Firm이 Light보다 MinRange 이상 커야 인정한다. 못 미치는 손가락은 이전 값을 유지한다.
            int accepted = 0;
            bool hadCalibration = calibrated;
            for (int i = 0; i < sum.Length; i++)
            {
                float firmMeasured = samples[i] > 0 ? sum[i] / samples[i] : -1f;
                if (lightMeasured[i] < 0f || firmMeasured < 0f) continue;
                if (firmMeasured - lightMeasured[i] < MinRange) continue;
                lightValue[i] = lightMeasured[i];
                firm[i] = firmMeasured;
                accepted++;
            }
            phase = CalPhase.None;

            if (accepted > 0)
            {
                calibrated = true;
                SaveCalibration();
                Message(accepted == sum.Length ? $"Glove cal: done ({accepted}/3 fingers)" : $"Glove cal: done ({accepted}/3 fingers), others kept previous values");
            }
            else Message("Glove cal: FAILED - previous values kept" + (hadCalibration ? "" : " (defaults)") + ", squeeze harder than the light grip");
        }

        private void Message(string text)
        {
            calMessage = text;
            calMessageUntil = Time.unscaledTime + 5f;
        }

        private void LoadCalibration()
        {
            try
            {
                string text = PlayerPrefs.GetString(PrefsKey, "");
                if (string.IsNullOrEmpty(text)) return;
                string[] parts = text.Split(',');
                if (parts.Length != lightValue.Length * 2) return;
                var c = System.Globalization.CultureInfo.InvariantCulture;
                for (int i = 0; i < lightValue.Length; i++)
                {
                    lightValue[i] = float.Parse(parts[i], c);
                    firm[i] = float.Parse(parts[lightValue.Length + i], c);
                }
                calibrated = true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("GloveGrip: 저장한 캘리브레이션을 읽지 못했다. " + e.Message);
                ResetToDefaults();
            }
        }

        private void SaveCalibration()
        {
            try
            {
                var c = System.Globalization.CultureInfo.InvariantCulture;
                var parts = new string[lightValue.Length * 2];
                for (int i = 0; i < lightValue.Length; i++)
                {
                    parts[i] = lightValue[i].ToString("R", c);
                    parts[lightValue.Length + i] = firm[i].ToString("R", c);
                }
                PlayerPrefs.SetString(PrefsKey, string.Join(",", parts));
                PlayerPrefs.Save();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("GloveGrip: 캘리브레이션을 저장하지 못했다. " + e.Message);
            }
        }

        public string DebugStatus
        {
            get
            {
                string text = "Grip: " + Finger(0, "T") + "  " + Finger(1, "I") + "  " + Finger(2, "M");
                if (phase != CalPhase.None)
                {
                    float left = Mathf.Max(0f, Tuning.gloveCalibrationSeconds - (Time.unscaledTime - phaseStart));
                    text += $"\nGlove cal: {(phase == CalPhase.Light ? "squeeze LIGHTLY" : "squeeze FIRMLY")} {left:0.0}s";
                }
                else if (Time.unscaledTime < calMessageUntil) text += "\n" + calMessage;
                else text += $"\nGlove cal: {(calibrated ? "saved" : "default")} (hold R-Grip + click R-Stick)";
                return text;
            }
        }

        private string Finger(int i, string name)
        {
            if (!hasValue[i]) return $"{name} -";
            return $"{name} c{closure[i]:0.00} p{pressure[i]:0.00}{(airFist[i] ? " AIR" : "")}";
        }
    }
}
