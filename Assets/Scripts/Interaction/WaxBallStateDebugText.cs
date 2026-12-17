using TMPro;
using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>현재 상태, grip, 섞임 진행도 등을 표시하는 디버그용 텍스트. 화면 UI 문자열은 영어로 쓴다.</summary>
    public class WaxBallStateDebugText : MonoBehaviour
    {
        [SerializeField] private WaxBallTuning tuning;
        [SerializeField] private WaxBallStateMachine stateMachine;
        [SerializeField] private TMP_Text label;
        [Tooltip("선택 사항. 비워 두면 같은 공에서 자동으로 찾는다. 연결하면 파손 흔적 수와 균열이 붙은 손가락을 표시한다.")]
        [SerializeField] private WaxBallDamage damage;
        [Tooltip("선택 사항. 비워 두면 씬에서 자동으로 찾는다. 연결하면 손 추적 상태와 손가락별 신뢰도, 손가락 끝 사이 거리를 표시한다.")]
        [SerializeField] private QuestHandFingertips fingertips;
        [Tooltip("선택 사항. 비워 두면 씬에서 자동으로 찾는다. 연결하면 필터 결과로 손가락 끝 거리를 보여 주고 거른 프레임 수를 표시한다.")]
        [SerializeField] private FilteredFingertips filtered;
        [Tooltip("선택 사항. 비워 두면 씬에서 자동으로 찾는다. 연결하면 CSV 기록 상태와 지금 해야 할 동작을 표시한다.")]
        [SerializeField] private FingertipRecorder recorder;
        [Tooltip("선택 사항. 비워 두면 씬에서 자동으로 찾는다. 연결하면 공 중심 모드, 쥔 손가락 수, 추정 오차를 표시한다.")]
        [SerializeField] private BallCenterEstimator estimator;
        [Tooltip("선택 사항. 비워 두면 씬에서 자동으로 찾는다. 연결하면 손가락별 누르는 세기, 침투 깊이, 캘리브레이션 상태를 표시한다.")]
        [SerializeField] private HandContactAdapter adapter;
        [Tooltip("선택 사항. 글자 뒤에 까는 반투명 검은 배경. 연결하면 글자 크기에 맞춰 늘어난다(밝은 하늘 배경에서도 읽히게).")]
        [SerializeField] private RectTransform background;
        [SerializeField] private float backgroundPadding = 10f;
        [Tooltip("켜면 FPS와 프레임 간격(ms)을 표시한다. 화면 주사율 기준이라 GPU 여유는 OVR Metrics Tool로 따로 본다.")]
        [SerializeField] private bool showFps;

        private WaxBallContacts contacts;
        private IDebugStatus[] extraStatus = new IDebugStatus[0];
        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private int crunchCount;
        private readonly int[] crunchPerFinger = new int[WaxBallStateMachine.FingerCount];
        private readonly System.Collections.Generic.Queue<float> crunchTimes = new System.Collections.Generic.Queue<float>();
        private string lastCrunchFinger = "-";
        private float lastCrunchStrength;
        private float smoothedFrameTime = 1f / 72f;

        private void Awake()
        {
            // 연결이 빠져 있어도 같은 공의 WaxBallDamage를 찾아 파손 줄을 표시한다.
            if (damage == null && stateMachine != null) damage = stateMachine.GetComponent<WaxBallDamage>();
            if (stateMachine != null) contacts = stateMachine.GetComponent<WaxBallContacts>();
            if (fingertips == null) fingertips = FindObjectOfType<QuestHandFingertips>();
            if (filtered == null) filtered = FindObjectOfType<FilteredFingertips>();
            if (recorder == null) recorder = FindObjectOfType<FingertipRecorder>();
            if (estimator == null) estimator = FindObjectOfType<BallCenterEstimator>();
            if (adapter == null) adapter = FindObjectOfType<HandContactAdapter>();

            // 장갑 연결 상태처럼 다른 컴포넌트가 한 줄 보여 주고 싶은 것을 모은다.
            var found = new System.Collections.Generic.List<IDebugStatus>();
            foreach (var behaviour in FindObjectsOfType<MonoBehaviour>())
            {
                if (behaviour is IDebugStatus status) found.Add(status);
            }
            extraStatus = found.ToArray();
        }

        private void OnEnable()
        {
            stateMachine.Crunched += HandleCrunched;
            stateMachine.StateChanged += HandleStateChanged;
        }

        private void OnDisable()
        {
            stateMachine.Crunched -= HandleCrunched;
            stateMachine.StateChanged -= HandleStateChanged;
        }

        // 리셋(Idle로 돌아감)하면 Crunch 표시도 처음 상태로 돌린다. 손을 살짝 푼 Pressed → Idle은 리셋이 아니다.
        private void HandleStateChanged(WaxBallState prev, WaxBallState next)
        {
            if (next != WaxBallState.Idle || prev < WaxBallState.Cracked) return;
            crunchCount = 0;
            System.Array.Clear(crunchPerFinger, 0, crunchPerFinger.Length);
            crunchTimes.Clear();
            lastCrunchFinger = "-";
            lastCrunchStrength = 0f;
        }

        private void HandleCrunched(WaxFinger finger, float strength)
        {
            crunchCount++;
            crunchPerFinger[(int)finger]++;
            crunchTimes.Enqueue(Time.unscaledTime);
            lastCrunchFinger = finger.ToString();
            lastCrunchStrength = strength;
        }

        // 손 추적 줄. 손가락별 신뢰도는 H(높음) / L(낮음) / -(추적 안 됨).
        // Gap은 엄지 끝에서 검지·중지 끝까지의 거리(cm)이고, 필터가 있으면 원본(r)과 필터 결과(f)를 같이 보여 준다.
        // Rej는 필터가 튄 값으로 보고 거른 프레임 수(엄지, 검지, 중지).
        private string HandText()
        {
            fingertips.TryGetFingertip(WaxFinger.Thumb, out FingertipSample thumb);
            fingertips.TryGetFingertip(WaxFinger.Index, out FingertipSample index);
            fingertips.TryGetFingertip(WaxFinger.Middle, out FingertipSample middle);

            string hand = fingertips.HandTracked ? $"tracked, {(fingertips.HandHighConfidence ? "High" : "Low")}" : "lost";
            string text = $"\nHand: {Tuning.ballHand} {hand}\nTips: T {Confidence(thumb)}  I {Confidence(index)}  M {Confidence(middle)}";

            if (filtered == null)
                return text + $"\nGap: T-I {Gap(thumb, index)} cm, T-M {Gap(thumb, middle)} cm";

            filtered.TryGetFingertip(WaxFinger.Thumb, out FingertipSample fThumb);
            filtered.TryGetFingertip(WaxFinger.Index, out FingertipSample fIndex);
            filtered.TryGetFingertip(WaxFinger.Middle, out FingertipSample fMiddle);
            return text + $"\nGap T-I: r {Gap(thumb, index)} f {Gap(fThumb, fIndex)} cm\nGap T-M: r {Gap(thumb, middle)} f {Gap(fThumb, fMiddle)} cm";
        }

        // Rej: 필터가 값을 거른 프레임 수(엄지, 검지, 중지)와 이유(spd 속도 제한, ovl 손가락 겹침).
        // Spk: 한 프레임짜리 튀는 값을 중앙 값으로 바꿔 쓴 횟수(엄지, 검지, 중지).
        private string FilterText()
        {
            return $"\nRej: T {filtered.RejectedCount(WaxFinger.Thumb)} I {filtered.RejectedCount(WaxFinger.Index)} M {filtered.RejectedCount(WaxFinger.Middle)} (spd {filtered.SpeedRejectTotal}, ovl {filtered.OverlapRejectTotal})"
                 + (filtered.SpeedRejectTotal > 0 ? $"\nSpd last: {filtered.LastSpeedRejectMotion * 1000f:0.0} mm in {filtered.LastSpeedRejectDeltaTime * 1000f:0.0} ms" : "")
                 + $"\nSpk: T {filtered.DespikedCount(WaxFinger.Thumb)} I {filtered.DespikedCount(WaxFinger.Index)} M {filtered.DespikedCount(WaxFinger.Middle)}";
        }

        // 공 중심: 모드, 쥐고 있는 손가락 수(0이면 안 쥔 것), 진짜 중심을 아는 시험 씬에서는 추정 오차(mm)와 중심을 거른 프레임 수.
        private string BallText()
        {
            string hold = estimator.Holding ? $"hold {estimator.HoldingTipCount}{(estimator.Frozen ? " frozen" : "")}{(estimator.ThumbExcluded ? " no-thumb" : "")}" : "no hold";
            string anchor = estimator.Mode == BallCenterEstimator.PlacementMode.WristAnchored ? (estimator.HasAnchor ? ", anchored" : ", NO anchor") : "";
            string error = estimator.ErrorMeters >= 0f ? $", err {estimator.ErrorMeters * 1000f:0.0} mm" : "";
            return $"Ball: {estimator.Mode}{anchor}, {hold}{error}, rej {estimator.RejectedCount}";
        }

        private static string Confidence(FingertipSample sample)
        {
            if (!sample.tracked) return "-";
            return sample.highConfidence ? "H" : "L";
        }

        private static string Gap(FingertipSample a, FingertipSample b)
        {
            if (!a.tracked || !b.tracked) return "-";
            return $"{Vector3.Distance(a.worldPosition, b.worldPosition) * 100f:0.0}";
        }

        // 위쪽은 한눈에 봐야 하는 줄(상태, Crunch, 세기, 굽힘, 캘리브레이션, 공 위치, FPS), 아래쪽은 자세한 진단 줄이다.
        private void Update()
        {
            while (crunchTimes.Count > 0 && Time.unscaledTime - crunchTimes.Peek() > 1f) crunchTimes.Dequeue();
            string text = "";
            foreach (var status in extraStatus)
            {
                if (status.ShowAtTop && !string.IsNullOrEmpty(status.DebugStatus)) text += status.DebugStatus + "\n";
            }
            text += $"State: {stateMachine.State}{(stateMachine.AwaitingRelease ? " (release to restart)" : "")}\nGrip: {stateMachine.Grip:0.00}  Mix: {stateMachine.MixProgress:P0}\nCrunch: {crunchCount} (T {crunchPerFinger[0]} I {crunchPerFinger[1]} M {crunchPerFinger[2]}), {crunchTimes.Count}/s{CrunchProgressText()}";

            if (adapter != null) text += "\n" + adapter.PressureText + "\n" + adapter.StatusText;
            if (estimator != null) text += "\n" + BallText();
            foreach (var status in extraStatus)
            {
                if (!status.ShowAtTop && !string.IsNullOrEmpty(status.DebugStatus)) text += "\n" + status.DebugStatus;
            }

            if (showFps)
            {
                smoothedFrameTime = Mathf.Lerp(smoothedFrameTime, Time.unscaledDeltaTime, 0.05f);
                text += $"\nFPS: {1f / smoothedFrameTime:0} ({smoothedFrameTime * 1000f:0.0} ms)";
            }
            if (recorder != null) text += "\n" + recorder.StatusText;

            if (damage != null)
            {
                string crack1 = damage.Crack1Finger.HasValue ? damage.Crack1Finger.Value.ToString() : "-";
                string crack2 = damage.Crack2Finger.HasValue ? damage.Crack2Finger.Value.ToString() : "-";
                text += $"\nDamage: {(damage.LocalMode ? "Local" : "Global")}, {damage.BrokenCellCount}/{damage.CellCount} plates\nDamaged: {(damage.LocalMode ? $"{damage.DamagedRatio:P0}" : "Global")}\nCracks: {crack1} / {crack2}";
            }

            if (fingertips != null) text += HandText();
            if (filtered != null) text += FilterText();

            label.text = text;
            FitBackground();
        }

        // Crunch 진행도(1이 되면 터진다)와 접촉 여부. Broken에서 횟수가 안 늘 때 세기가 안 변하는지(진행도가 그대로) 접촉이 없는지(-)를 구분한다.
        private string CrunchProgressText()
        {
            if (stateMachine.State != WaxBallState.Broken) return "";
            string text = "\nCrunch acc:";
            for (int i = 0; i < WaxBallStateMachine.FingerCount; i++)
            {
                var finger = (WaxFinger)i;
                bool touching = contacts != null && contacts.TryGetContact(finger, out _);
                text += $" {finger.ToString()[0]} {stateMachine.GetCrunchProgress(finger):0.00}{(touching ? "" : "(-)")}";
            }
            return text;
        }

        private void FitBackground()
        {
            if (background == null) return;
            var labelRect = (RectTransform)label.transform;
            Vector2 size = label.GetPreferredValues(label.text, labelRect.rect.width, 0f);
            background.anchorMin = labelRect.anchorMin;
            background.anchorMax = labelRect.anchorMax;
            background.pivot = labelRect.pivot;
            background.anchoredPosition = labelRect.anchoredPosition + new Vector2(-backgroundPadding, backgroundPadding);
            background.sizeDelta = new Vector2(Mathf.Min(size.x, labelRect.rect.width) + backgroundPadding * 2f, size.y + backgroundPadding * 2f);
        }
    }
}
