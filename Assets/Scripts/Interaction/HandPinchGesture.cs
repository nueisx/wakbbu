using UnityEngine;
using UnityEngine.Events;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 공을 쥐는 손(WaxBallTuning의 Ball Hand)의 반대 손으로 엄지-검지 핀치를 길게 누르면(기본 1초) 리셋하고, 엄지-중지 핀치를 길게 누르면 캘리브레이션을 시작하는 제스처.
    /// 누르는 동안 진행 원(PinchProgressRing)이 핀치하는 손 위에서 채워진다. 컨트롤러 없이 손만 쓸 때 A 버튼 대신 쓴다.
    /// 에디터에서는 키보드(리셋 기본 P, 캘리브레이션 기본 O)를 누르고 있는 것으로 대신한다.
    /// 검지 핀치는 Meta 시스템 제스처(손바닥을 얼굴 쪽으로 향하고 핀치 = 메뉴)와 겹칠 수 있으므로, 시스템 제스처가 진행 중이면 무시한다.
    /// 손바닥이 얼굴을 향하지 않게 핀치하는 것이 안전하다.
    /// 발동하면 onReset / onCalibrate가 불린다(리셋은 에디터 Slider 씬에서는 슬라이더도 0으로 돌리는 SliderGripInput.ResetAll, Quest 씬에서는 ResetBall을 연결).
    /// </summary>
    public class HandPinchGesture : MonoBehaviour
    {
        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("양손. 비우면(에디터) 키보드만 쓴다. 핀치하는 손은 공을 쥐는 손(Ball Hand)의 반대 손이다.")]
        [SerializeField] private OVRHand leftHand;
        [SerializeField] private OVRHand rightHand;
        [Tooltip("진행 원이 따라다닐 양손의 위치(손 앵커).")]
        [SerializeField] private Transform leftAnchor;
        [SerializeField] private Transform rightAnchor;
        [Tooltip("에디터에서 핀치 대신 누르고 있을 키.")]
        [SerializeField] private KeyCode resetKey = KeyCode.P;
        [SerializeField] private PinchProgressRing resetRing;
        [SerializeField] private UnityEvent onReset = new UnityEvent();

        [Tooltip("에디터에서 엄지-중지 핀치 대신 누르고 있을 키(캘리브레이션 시작).")]
        [SerializeField] private KeyCode calibrateKey = KeyCode.O;
        [SerializeField] private PinchProgressRing calibrateRing;
        [SerializeField] private UnityEvent onCalibrate = new UnityEvent();

        private readonly PinchHold resetHold = new PinchHold();
        private readonly PinchHold calibrateHold = new PinchHold();

        /// <summary>리셋이 발동할 때 불리는 이벤트(씬 빌더가 연결한다).</summary>
        public UnityEvent OnReset => onReset;

        /// <summary>캘리브레이션 핀치가 발동할 때 불리는 이벤트(씬 빌더가 연결한다).</summary>
        public UnityEvent OnCalibrate => onCalibrate;

        private BallHand appliedBallHand = (BallHand)(-1);

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;

        /// <summary>리셋 핀치 진행(0~1). 디버그 표시용.</summary>
        public float ResetProgress => resetHold.Progress;

        // 핀치하는 손 = 공을 쥐는 손의 반대 손
        private OVRHand PinchHand => Tuning.ballHand == BallHand.Left ? rightHand : leftHand;

        // 진행 원을 핀치하는 손 위로 옮긴다. 오른손이면 좌우를 뒤집어서 캘리브레이션 원이 손의 바깥쪽에 뜨게 한다.
        private void ApplyRingAnchors()
        {
            if (appliedBallHand == Tuning.ballHand) return;
            appliedBallHand = Tuning.ballHand;

            bool pinchIsRight = appliedBallHand == BallHand.Left;
            Transform anchor = pinchIsRight ? rightAnchor : leftAnchor;
            if (resetRing != null) resetRing.SetAnchor(anchor, pinchIsRight);
            if (calibrateRing != null) calibrateRing.SetAnchor(anchor, pinchIsRight);
        }

        private void Update()
        {
            ApplyRingAnchors();
            bool pinching = Input.GetKey(resetKey) || IndexPinch();
            resetHold.Update(pinching, Time.deltaTime, Tuning.pinchHoldSeconds);

            if (resetRing != null) resetRing.SetProgress(resetHold.Progress);
            if (resetHold.Triggered) onReset.Invoke();

            bool calibratePinch = Input.GetKey(calibrateKey) || MiddlePinch();
            calibrateHold.Update(calibratePinch, Time.deltaTime, Tuning.pinchHoldSeconds);

            if (calibrateRing != null) calibrateRing.SetProgress(calibrateHold.Progress);
            if (calibrateHold.Triggered) onCalibrate.Invoke();
        }

        private bool MiddlePinch()
        {
            var hand = PinchHand;
            if (hand == null || !hand.IsTracked || hand.IsSystemGestureInProgress) return false;
            return hand.GetFingerIsPinching(OVRHand.HandFinger.Middle);
        }

        private bool IndexPinch()
        {
            var hand = PinchHand;
            if (hand == null || !hand.IsTracked || hand.IsSystemGestureInProgress) return false;
            return hand.GetFingerIsPinching(OVRHand.HandFinger.Index);
        }
    }
}
