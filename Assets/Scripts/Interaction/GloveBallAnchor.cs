using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 장갑 모드의 공 위치. 손가락 인식은 쓰지 않고, 공을 쥐는 손(Ball Hand)의 컨트롤러(손목이나 팔뚝에 묶어 둔다)를 따라간다.
    /// 컨트롤러는 손에 쥐지 않아도 추적이 유지되어야 하므로 시작할 때 "손과 컨트롤러 동시 사용"을 켠다(OVRManager의 Launch Simultaneous Hands Controllers도 씬 빌더가 켠다).
    ///
    /// 위치 맞추기: 정렬 상태(ALIGN)에서는 가상 공이 공중에 고정되어 있다. 진짜 공을 쥐고 가상 공과 겹친 뒤 반대 손 컨트롤러의 트리거를 누르면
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
        [Tooltip("비워 두면 OVRCameraRig의 컨트롤러 앵커를 Ball Hand에 맞춰 찾는다.")]
        [SerializeField] private Transform leftControllerAnchor;
        [SerializeField] private Transform rightControllerAnchor;
        [SerializeField] private OVRInput.Button alignButton = OVRInput.Button.PrimaryIndexTrigger;
        [SerializeField] private OVRInput.Button verticalModifier = OVRInput.Button.PrimaryHandTrigger;
        [SerializeField, Range(0f, 0.9f)] private float stickDeadZone = 0.2f;
        [SerializeField, Min(0.1f)] private float saveDelaySeconds = 1f;

        private const string PrefsKey = "WaxBall.GloveBallAnchor";

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private OVRCameraRig rig;
        private Vector3 localPosition;
        private Quaternion localRotation = Quaternion.identity;
        private bool following;
        private bool controllerTracked;
        private float saveAt = -1f;
        private bool simultaneousRequested;
        private bool simultaneousOk;

        /// <summary>FOLLOW 상태(저장한 위치로 컨트롤러를 따라가는 중)인가. false이면 ALIGN.</summary>
        public bool Following => following;

        /// <summary>공을 쥐는 손의 컨트롤러가 지금 추적되고 있는가.</summary>
        public bool ControllerTracked => controllerTracked;

        public bool ShowAtTop => true;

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

            ApplyVirtualSize();
            LoadSaved();

            // 컨트롤러를 손에 쥐지 않고 묶어 두어도 추적이 이어지게 한다.
            simultaneousRequested = true;
            simultaneousOk = OVRInput.EnableSimultaneousHandsAndControllers();
        }

        /// <summary>가상 공 지름을 WaxBallTuning의 Virtual Ball Diameter로 맞춘다(진짜 공보다 조금 크게, 기본 6.5cm).</summary>
        [ContextMenu("Apply Virtual Ball Size")]
        public void ApplyVirtualSize()
        {
            if (ball == null) return;
            Vector3 scale = Vector3.one * Tuning.virtualBallDiameter;
            var visual = ball.GetComponent<WaxBallShellVisual>();
            if (visual != null) visual.SetBaseScale(scale);
            else ball.localScale = scale;
        }

        private void LateUpdate()
        {
            var anchor = ControllerAnchor;
            controllerTracked = anchor != null && OVRInput.GetControllerPositionTracked(BallController) && OVRInput.GetControllerOrientationTracked(BallController);

            if (OVRInput.GetDown(alignButton, ButtonController)) ToggleAlign(anchor);
            ApplyNudge(anchor);

            if (following && controllerTracked)
            {
                ball.position = anchor.TransformPoint(localPosition);
                ball.rotation = anchor.rotation * localRotation;
            }

            if (saveAt >= 0f && Time.unscaledTime >= saveAt)
            {
                Save();
                saveAt = -1f;
            }
        }

        private void ToggleAlign(Transform anchor)
        {
            if (following)
            {
                following = false; // 지금 자리에 고정한다
                return;
            }

            if (anchor == null || !controllerTracked) return; // 컨트롤러가 안 보이면 저장할 수 없다

            Quaternion facing = HeadYawRotation();
            ball.rotation = facing;
            localPosition = anchor.InverseTransformPoint(ball.position);
            localRotation = Quaternion.Inverse(anchor.rotation) * facing;
            following = true;
            Save();
        }

        // 오른쪽 스틱 미세 조정. ALIGN에서는 공을 월드에서, FOLLOW에서는 저장한 컨트롤러 기준 위치를 옮긴다.
        private void ApplyNudge(Transform anchor)
        {
            Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, ButtonController);
            if (stick.magnitude < stickDeadZone) return;

            bool vertical = OVRInput.Get(verticalModifier, ButtonController);
            Quaternion yaw = HeadYawRotation();
            Vector3 delta = vertical ? new Vector3(stick.x, stick.y, 0f) : new Vector3(stick.x, 0f, stick.y);
            Vector3 world = yaw * delta * (Tuning.gloveNudgeSpeed * Time.unscaledDeltaTime);

            if (following)
            {
                if (anchor == null) return;
                localPosition += anchor.InverseTransformVector(world);
                saveAt = Time.unscaledTime + saveDelaySeconds;
            }
            else
            {
                ball.position += world;
            }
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
                string sim = simultaneousRequested && !simultaneousOk ? " (simul. hands+ctrl FAILED)" : "";
                string track = controllerTracked ? "" : " | CTRL LOST";
                if (!following) return $"Ball: ALIGN - overlap real ball, press {(Tuning.ballHand == BallHand.Left ? "R" : "L")}-Trigger{track}{sim}";
                return $"Ball: FOLLOW {hand}-ctrl | off {localPosition.x * 1000f:0} {localPosition.y * 1000f:0} {localPosition.z * 1000f:0} mm{track}{sim}";
            }
        }
    }
}
