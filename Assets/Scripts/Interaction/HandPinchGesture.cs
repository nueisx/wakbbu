using UnityEngine;
using UnityEngine.Events;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 왼손 엄지-검지 핀치를 길게 누르면(기본 1초) 리셋하고, 엄지-중지 핀치를 길게 누르면 캘리브레이션을 시작하는 제스처.
    /// 누르는 동안 진행 원(PinchProgressRing)이 채워진다. 컨트롤러 없이 손만 쓸 때 A 버튼 대신 쓴다.
    /// 에디터에서는 키보드(리셋 기본 P, 캘리브레이션 기본 O)를 누르고 있는 것으로 대신한다.
    /// 왼손 검지 핀치는 Meta 시스템 제스처(손바닥을 얼굴 쪽으로 향하고 핀치 = 메뉴)와 겹치므로, 시스템 제스처가 진행 중이면 무시한다.
    /// 손바닥이 얼굴을 향하지 않게 핀치하는 것이 안전하다.
    /// 발동하면 onReset / onCalibrate가 불린다(리셋은 에디터 Slider 씬에서는 슬라이더도 0으로 돌리는 SliderGripInput.ResetAll, Quest 씬에서는 ResetBall을 연결).
    /// </summary>
    public class HandPinchGesture : MonoBehaviour
    {
        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("왼손. 비우면(에디터) 키보드만 쓴다.")]
        [SerializeField] private OVRHand leftHand;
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

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;

        /// <summary>리셋 핀치 진행(0~1). 디버그 표시용.</summary>
        public float ResetProgress => resetHold.Progress;

        private void Update()
        {
            bool pinching = Input.GetKey(resetKey) || LeftIndexPinch();
            resetHold.Update(pinching, Time.deltaTime, Tuning.pinchHoldSeconds);

            if (resetRing != null) resetRing.SetProgress(resetHold.Progress);
            if (resetHold.Triggered) onReset.Invoke();

            bool calibratePinch = Input.GetKey(calibrateKey) || LeftMiddlePinch();
            calibrateHold.Update(calibratePinch, Time.deltaTime, Tuning.pinchHoldSeconds);

            if (calibrateRing != null) calibrateRing.SetProgress(calibrateHold.Progress);
            if (calibrateHold.Triggered) onCalibrate.Invoke();
        }

        private bool LeftMiddlePinch()
        {
            if (leftHand == null || !leftHand.IsTracked || leftHand.IsSystemGestureInProgress) return false;
            return leftHand.GetFingerIsPinching(OVRHand.HandFinger.Middle);
        }

        private bool LeftIndexPinch()
        {
            if (leftHand == null || !leftHand.IsTracked || leftHand.IsSystemGestureInProgress) return false;
            return leftHand.GetFingerIsPinching(OVRHand.HandFinger.Index);
        }
    }
}
