using UnityEngine;
using WeArt.Components;

namespace Interaction
{
    /// <summary>
    /// WEART 캘리브레이션을 이미 끝낸(calibrated) 뒤에 다시 누르면 처음부터 다시 하게 한다.
    /// 이미 RUN인 장갑은 StartDeviceAndCalibration을 무시하므로, 같은 버튼(오른손 스틱 클릭)이 눌리면
    /// RUN을 멈추고 캘리브레이션을 지운 뒤 잠시 기다렸다가 다시 시작한다. 처음 하는 캘리브레이션은 WeArtAutoConnect가 한다.
    /// 진행 상황과 실패 이유는 디버그 텍스트 맨 위에 표시한다. 화면 문자열은 영어다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class WeArtRecalibrate : MonoBehaviour, IDebugStatus
    {
        [Tooltip("WeArtAutoConnect의 Calibrate Button과 같은 버튼으로 둔다.")]
        [SerializeField] private OVRInput.Button button = OVRInput.Button.PrimaryThumbstick;
        [SerializeField] private OVRInput.Button modifierButton = OVRInput.Button.PrimaryHandTrigger;
        [Tooltip("멈춘 뒤 다시 시작하기까지 기다리는 시간(초).")]
        [SerializeField, Min(0.2f)] private float restartDelay = 1.5f;
        [Tooltip("다시 시작하고 이 시간(초) 안에 calibrated가 안 되면 이유를 표시한다.")]
        [SerializeField, Min(5f)] private float timeoutSeconds = 20f;

        private enum Step { None, Waiting, Calibrating }

        private Step step;
        private float stepTime;
        private string message = "";
        private float messageUntil;

        public bool ShowAtTop => true;
        public string DebugStatus => Time.unscaledTime < messageUntil || step != Step.None ? "Recalibrate: " + message : "";

        // 반대 손(컨트롤러 버튼 쪽)은 WeArtAutoConnect와 같게 오른손 컨트롤러다.
        private static OVRInput.Controller Controller => OVRInput.Controller.RTouch;

        // WeArtAutoConnect.Update가 먼저 시작 호출을 한 뒤(이미 calibrated면 무시됨) 이 컴포넌트가 처리하도록 실행 순서가 뒤다.
        private void Update()
        {
            var weart = WeArtController.Instance;
            if (OVRInput.GetDown(button, Controller) && !OVRInput.Get(modifierButton, Controller))
            {
                if (weart == null) Say("no WeArtController in scene", 5f);
                else if (weart.IsCalibrated) Begin(weart);
                else if (step == Step.None) Say("not calibrated yet, normal calibration started (is the glove connected?)", 5f);
            }

            if (weart == null) return;
            if (step == Step.Waiting && Time.unscaledTime - stepTime >= restartDelay)
            {
                weart.StartDeviceAndCalibration();
                step = Step.Calibrating;
                stepTime = Time.unscaledTime;
                message = "calibrating, hold the glove still, then open/close your hand";
            }
            else if (step == Step.Calibrating)
            {
                if (weart.IsCalibrated)
                {
                    step = Step.None;
                    Say("done (calibrated)", 5f);
                }
                else if (Time.unscaledTime - stepTime > timeoutSeconds)
                {
                    step = Step.None;
                    Say($"no response after {timeoutSeconds:0}s. Is the glove still connected? Power-cycle the glove and press again", 10f);
                }
            }
        }

        private void Begin(WeArtController weart)
        {
            weart.StopRun();
            weart.ResetCalibration();
            step = Step.Waiting;
            stepTime = Time.unscaledTime;
            message = "reset, restarting...";
        }

        private void Say(string text, float seconds)
        {
            message = text;
            messageUntil = Time.unscaledTime + seconds;
        }
    }
}
