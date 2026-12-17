using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 장갑 모드의 공 위치. 손가락 인식은 쓰지 않고 기준 하나만 따라간다(WaxBallTuning의 Glove Anchor Mode).
    /// - Hand(기본): Quest 손 추적의 손목 위치·방향. 장갑 때문에 신뢰도가 Low여도 쓰고, 값을 부드럽게 따라가며, 추적이 끊기면 마지막 위치를 유지한다.
    ///   쥐는 자세는 고정이다: 손바닥이 위, 공은 손바닥 위, 엄지는 공 앞(사용자 쪽), 검지·중지는 공 뒤.
    /// - Controller: 공을 쥐는 손의 컨트롤러(손목이나 팔뚝에 묶어 둔다). 아래 설명은 이 방식에 해당한다.
    /// 컨트롤러는 손에 쥐지 않아도 추적이 유지되어야 하므로 시작할 때 "손과 컨트롤러 동시 사용"을 켠다(OVRManager의 Launch Simultaneous Hands Controllers도 씬 빌더가 켠다).
    ///
    /// 위치 맞추기(Hand 방식): 트리거를 누르면 공이 손바닥 위(손목에서 손바닥 중앙 쪽 gloveHandPalmForward, 위로 공 반지름)에 바로 붙고 FOLLOW가 된다.
    /// 위치 맞추기(Controller 방식): 정렬 상태(ALIGN)에서는 가상 공이 공중에 고정되어 있다. 진짜 공을 쥐고 가상 공과 겹친 뒤 반대 손 컨트롤러의 트리거를 누르면
    /// 그 순간의 공 위치와 방향을 컨트롤러 기준으로 저장하고(FOLLOW) 그다음부터 컨트롤러를 따라온다. FOLLOW에서 트리거를 다시 누르면 ALIGN으로 돌아간다(그 자리에 고정).
    /// 미세 조정: 반대 손 스틱. 좌우와 앞뒤는 스틱, 위아래는 옆 그립 버튼을 누른 채 스틱 위아래. 방향은 머리 방향 기준이다.
    /// 저장한 위치는 PlayerPrefs에 남아서 다음 실행 때 바로 FOLLOW로 시작한다.
    /// 화면 문자열은 영어다.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class GloveBallAnchor : MonoBehaviour, IDebugStatus
    {
        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("가상 공(WaxBall 오브젝트).")]
        [SerializeField] private Transform ball;
        [Tooltip("Hand 방식에서 손목 위치·방향을 읽는 Quest 손 추적 입력(QuestHandFingertips).")]
        [SerializeField] private QuestHandFingertips handSource;
        [Tooltip("비워 두면 OVRCameraRig의 컨트롤러 앵커를 Ball Hand에 맞춰 찾는다.")]
        [SerializeField] private Transform leftControllerAnchor;
        [SerializeField] private Transform rightControllerAnchor;
        [SerializeField] private OVRInput.Button alignButton = OVRInput.Button.PrimaryIndexTrigger;
        [SerializeField] private OVRInput.Button verticalModifier = OVRInput.Button.PrimaryHandTrigger;
        [SerializeField, Range(0f, 0.9f)] private float stickDeadZone = 0.2f;
        [SerializeField, Min(0.1f)] private float saveDelaySeconds = 1f;
        [Tooltip("FOLLOW에서 ALIGN으로 돌아갈 때 트리거를 길게 눌러야 하는 시간(초).")]
        [SerializeField, Min(0.2f)] private float holdToAlignSeconds = 1f;

        private const string ControllerPrefsKey = "WaxBall.GloveBallAnchor";
        private const string HandPrefsKey = "WaxBall.GloveBallAnchor.Hand";
        private const string DiameterPrefsKey = "WaxBall.GloveBallDiameter";

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private OVRCameraRig rig;
        private Vector3 localPosition;
        private Quaternion localRotation = Quaternion.identity;
        private bool following;
        private bool controllerTracked;
        private float saveAt = -1f;
        private bool simultaneousRequested;
        private bool simultaneousOk;
        private HandTrackState handState = HandTrackState.Lost;
        private bool smoothValid;
        private float diameter;
        private float followStartTime = -999f;
        private float triggerHeldSince = -1f;
        private bool triggerNeedsRelease;
        private bool diameterStickArmed = true;

        /// <summary>FOLLOW 상태(저장한 위치로 컨트롤러를 따라가는 중)인가. false이면 ALIGN.</summary>
        public bool Following => following;

        /// <summary>공을 쥐는 손의 컨트롤러가 지금 추적되고 있는가.</summary>
        public bool ControllerTracked => controllerTracked;

        public bool ShowAtTop => true;

        /// <summary>FOLLOW 상태이고 기준(손목/컨트롤러)이 잡혀 있을 때만 true. ALIGN에서는 접촉을 받지 않아 공이 깨지지 않는다.</summary>
        public bool Aligned => following;

        /// <summary>트리거로 공을 붙인(FOLLOW가 된) 뒤 지난 시간(초). ALIGN이면 0.</summary>
        public float SecondsSinceFollow => following ? Time.unscaledTime - followStartTime : 0f;

        private bool UseHand => Tuning.gloveAnchorMode == GloveAnchorMode.Hand;
        private string PrefsKey => UseHand ? HandPrefsKey : ControllerPrefsKey;

        private OVRInput.Controller BallController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.LTouch : OVRInput.Controller.RTouch;
        private OVRInput.Controller ButtonController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;

        private Transform ControllerAnchor
        {
            get
            {
                if (leftControllerAnchor == null || rightControllerAnchor == null)
                {
                    if (rig == null) rig = FindObjectOfType<OVRCameraRig>();
                    if (rig != null)
                    {
                        if (leftControllerAnchor == null) leftControllerAnchor = rig.leftControllerAnchor;
                        if (rightControllerAnchor == null) rightControllerAnchor = rig.rightControllerAnchor;
                    }
                }
                return Tuning.ballHand == BallHand.Left ? leftControllerAnchor : rightControllerAnchor;
            }
        }

        private void Start()
        {
            if (ball == null)
            {
                Debug.LogError("GloveBallAnchor: ball이 비어 있다.", this);
                enabled = false;
                return;
            }

            diameter = LoadDiameter();
            ApplyVirtualSize();
            // 위치는 예전 저장값을 불러오지 않는다. 앱을 켤 때는 항상 ALIGN으로 시작해서 트리거로 맞춘다.

            if (UseHand)
            {
                if (handSource == null) handSource = FindObjectOfType<QuestHandFingertips>(true);
                if (handSource == null) Debug.LogWarning("GloveBallAnchor: Hand 방식인데 QuestHandFingertips가 없다. 공이 움직이지 않는다.", this);
                return;
            }

            // 컨트롤러를 손에 쥐지 않고 묶어 두어도 추적이 이어지게 한다.
            simultaneousRequested = true;
            simultaneousOk = OVRInput.EnableSimultaneousHandsAndControllers();
        }

        /// <summary>가상 공 지름을 WaxBallTuning의 Virtual Ball Diameter로 맞춘다(진짜 공보다 조금 크게, 기본 6.5cm).</summary>
        [ContextMenu("Apply Virtual Ball Size")]
        public void ApplyVirtualSize()
        {
            if (ball == null) return;
            Vector3 scale = Vector3.one * (diameter > 0f ? diameter : Tuning.virtualBallDiameter);
            var visual = ball.GetComponent<WaxBallShellVisual>();
            if (visual != null) visual.SetBaseScale(scale);
            else ball.localScale = scale;
        }

        // 기준 위치·방향(Hand = 손목, Controller = 컨트롤러 앵커). 추적이 끊기면 false.
        private bool TryGetAnchorPose(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (UseHand)
            {
                handState = handSource != null ? handSource.GetHandState() : HandTrackState.Lost;
                return handState != HandTrackState.Lost && handSource.TryGetHandPose(out position, out rotation);
            }

            var anchor = ControllerAnchor;
            controllerTracked = anchor != null && OVRInput.GetControllerPositionTracked(BallController) && OVRInput.GetControllerOrientationTracked(BallController);
            if (!controllerTracked) return false;
            position = anchor.position;
            rotation = anchor.rotation;
            return true;
        }

        private void LateUpdate()
        {
            bool tracked = TryGetAnchorPose(out Vector3 anchorPosition, out Quaternion anchorRotation);

            // 옆 그립을 누른 채 트리거는 디버그 글자 켜기/끄기(DebugOverlay)라서 위치 맞추기에서 뺀다.
            bool gripHeld = OVRInput.Get(verticalModifier, ButtonController);
            if (!following)
            {
                if (OVRInput.GetDown(alignButton, ButtonController) && !gripHeld)
                {
                    ToggleAlign(tracked, anchorPosition, anchorRotation);
                    triggerNeedsRelease = true; // 붙이려고 누른 트리거를 계속 누르고 있어도 바로 ALIGN으로 돌아가지 않게
                    triggerHeldSince = -1f;
                }
            }
            else
            {
                // FOLLOW에서 ALIGN으로 돌아가려면 트리거를 holdToAlignSeconds(1초) 길게 눌러야 한다(실수로 눌러서 풀리는 것 방지).
                bool pressed = OVRInput.Get(alignButton, ButtonController) && !gripHeld;
                if (!pressed) { triggerNeedsRelease = false; triggerHeldSince = -1f; }
                else if (!triggerNeedsRelease)
                {
                    if (triggerHeldSince < 0f) triggerHeldSince = Time.unscaledTime;
                    if (Time.unscaledTime - triggerHeldSince >= holdToAlignSeconds)
                    {
                        following = false;
                        triggerHeldSince = -1f;
                        triggerNeedsRelease = true;
                    }
                }
            }
            ApplyNudge(tracked, anchorRotation);

            if (following && tracked)
            {
                Vector3 targetPosition = anchorPosition + anchorRotation * localPosition;
                Quaternion targetRotation = anchorRotation * localRotation;
                if (UseHand && smoothValid)
                {
                    // 손 추적은 떨리므로 부드럽게 따라간다. 끊겼다 돌아오면 마지막 자리에서 이어서 다가간다.
                    float t = 1f - Mathf.Exp(-Tuning.gloveHandSmoothingHz * Time.unscaledDeltaTime);
                    targetPosition = Vector3.Lerp(ball.position, targetPosition, t);
                    targetRotation = Quaternion.Slerp(ball.rotation, targetRotation, t);
                }
                ball.position = targetPosition;
                ball.rotation = targetRotation;
                smoothValid = true;
            }
            else if (!following)
            {
                smoothValid = false;
            }

            if (saveAt >= 0f && Time.unscaledTime >= saveAt)
            {
                Save();
                saveAt = -1f;
            }
        }

        private void ToggleAlign(bool tracked, Vector3 anchorPosition, Quaternion anchorRotation)
        {
            if (following)
            {
                following = false; // 지금 자리에 고정한다
                return;
            }

            if (!tracked) return; // 기준이 안 보이면 저장할 수 없다

            Quaternion facing = HeadYawRotation(); // 이 순간의 머리 방향이 공의 앞(-z = 사용자 쪽)이 된다
            ball.rotation = facing;
            if (UseHand)
            {
                // 손바닥 위 자세 기준: 공을 지금 손바닥 위에 바로 붙인다(겹쳐 맞추지 않는다). 이후 스틱으로 미세 조정.
                if (handSource == null || !handSource.TryGetMiddleBase(out Vector3 middleBase)) return;
                Vector3 toPalm = middleBase - anchorPosition;
                if (toPalm.sqrMagnitude < 1e-6f) return;
                var t = Tuning;
                ball.position = anchorPosition + toPalm.normalized * t.gloveHandPalmForward + Vector3.up * (diameter * 0.5f + t.gloveHandPalmLift);
            }
            localPosition = Quaternion.Inverse(anchorRotation) * (ball.position - anchorPosition);
            localRotation = Quaternion.Inverse(anchorRotation) * facing;
            following = true;
            followStartTime = Time.unscaledTime;
            smoothValid = true;
            Save();
        }

        // 오른쪽 스틱 미세 조정. ALIGN에서는 공을 월드에서, FOLLOW에서는 저장한 기준 위치를 옮긴다.
        private void ApplyNudge(bool tracked, Quaternion anchorRotation)
        {
            Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, ButtonController);
            UpdateDiameter(stick);
            if (stick.magnitude < stickDeadZone) return;

            bool vertical = OVRInput.Get(verticalModifier, ButtonController);
            Quaternion yaw = HeadYawRotation();
            // 옆 그립을 누르고 있으면 스틱 위아래 = 높이, 좌우 = 지름(UpdateDiameter)이라서 좌우로는 위치를 옮기지 않는다.
            Vector3 delta = vertical ? new Vector3(0f, stick.y, 0f) : new Vector3(stick.x, 0f, stick.y);
            Vector3 world = yaw * delta * (Tuning.gloveNudgeSpeed * Time.unscaledDeltaTime);

            if (following)
            {
                if (!tracked) return;
                localPosition += Quaternion.Inverse(anchorRotation) * world;
                saveAt = Time.unscaledTime + saveDelaySeconds;
            }
            else
            {
                ball.position += world;
            }
        }

        // 옆 그립 + 스틱 좌우를 한 번 밀 때마다 지름이 gloveDiameterStep(0.5cm)씩 바뀐다. 정한 값은 저장한다.
        private void UpdateDiameter(Vector2 stick)
        {
            bool grip = OVRInput.Get(verticalModifier, ButtonController);
            if (!grip || Mathf.Abs(stick.x) < 0.3f) { diameterStickArmed = true; return; }
            if (!diameterStickArmed || Mathf.Abs(stick.x) < 0.7f) return;
            diameterStickArmed = false;

            float step = Tuning.gloveDiameterStep;
            diameter = Mathf.Clamp(Mathf.Round((diameter + Mathf.Sign(stick.x) * step) / step) * step, 0.04f, 0.12f);
            ApplyVirtualSize();
            try { PlayerPrefs.SetFloat(DiameterPrefsKey, diameter); PlayerPrefs.Save(); }
            catch (System.Exception e) { Debug.LogWarning("GloveBallAnchor: 지름을 저장하지 못했다. " + e.Message); }
        }

        private float LoadDiameter()
        {
            try { return Mathf.Clamp(PlayerPrefs.GetFloat(DiameterPrefsKey, Tuning.virtualBallDiameter), 0.04f, 0.12f); }
            catch { return Tuning.virtualBallDiameter; }
        }

        private static Quaternion HeadYawRotation()
        {
            var cam = Camera.main;
            if (cam == null) return Quaternion.identity;
            Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            return forward.sqrMagnitude < 1e-4f ? Quaternion.identity : Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        private void LoadSaved()
        {
            try
            {
                string text = PlayerPrefs.GetString(PrefsKey, "");
                if (string.IsNullOrEmpty(text)) return;
                string[] parts = text.Split(',');
                if (parts.Length != 7) return;
                var v = new float[7];
                for (int i = 0; i < 7; i++) v[i] = float.Parse(parts[i], System.Globalization.CultureInfo.InvariantCulture);
                localPosition = new Vector3(v[0], v[1], v[2]);
                localRotation = new Quaternion(v[3], v[4], v[5], v[6]).normalized;
                following = true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("GloveBallAnchor: 저장한 위치를 읽지 못했다. " + e.Message);
            }
        }

        private void Save()
        {
            try
            {
                var c = System.Globalization.CultureInfo.InvariantCulture;
                PlayerPrefs.SetString(PrefsKey, string.Join(",", localPosition.x.ToString("R", c), localPosition.y.ToString("R", c), localPosition.z.ToString("R", c),
                    localRotation.x.ToString("R", c), localRotation.y.ToString("R", c), localRotation.z.ToString("R", c), localRotation.w.ToString("R", c)));
                PlayerPrefs.Save();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("GloveBallAnchor: 위치를 저장하지 못했다. " + e.Message);
            }
        }

        /// <summary>저장한 위치를 지우고 ALIGN으로 돌아간다(그 자리에 고정).</summary>
        [ContextMenu("Forget Saved Ball Position")]
        public void ForgetSaved()
        {
            PlayerPrefs.DeleteKey(PrefsKey);
            following = false;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && following) Save();
        }

        public string DebugStatus
        {
            get
            {
                string hand = Tuning.ballHand == BallHand.Left ? "L" : "R";
                string mode = UseHand ? "Hand" : "Controller";
                string track = UseHand
                    ? handState.ToString().ToLowerInvariant()
                    : controllerTracked ? "tracked" : "lost";
                string sim = simultaneousRequested && !simultaneousOk ? " (simul. hands+ctrl FAILED)" : "";
                string where = $"{mode} {hand} | {track} | {diameter * 100f:0.0} cm";
                if (!following) return $"Ball: ALIGN {where} - {(UseHand ? "hold ball palm-up, press" : "overlap real ball, press")} {(Tuning.ballHand == BallHand.Left ? "R" : "L")}-Trigger{sim}";
                string hold = triggerHeldSince >= 0f ? $" | releasing {Mathf.Clamp01((Time.unscaledTime - triggerHeldSince) / holdToAlignSeconds):P0}" : "";
                return $"Ball: FOLLOW {where}{hold} | off {localPosition.x * 1000f:0} {localPosition.y * 1000f:0} {localPosition.z * 1000f:0} mm{sim}";
            }
        }
    }
}
