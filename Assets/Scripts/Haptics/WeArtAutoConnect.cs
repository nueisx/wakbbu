using System.IO;
using Interaction;
using UnityEngine;
using WaxBall;
using WeArt.Bluetooth;
using WeArt.Components;
using WeArt.Core;
using WeArt.TouchUI;

namespace WaxHaptics
{
    /// <summary>
    /// 장갑(WEART) 연결을 누르지 않고 되게 한다. SDK의 연결 화면(BleConnectionPanel)이 하는 일을 이어받는다.
    /// - 저장된 장갑이 있으면 SDK가 찾는 즉시 스스로 연결한다(이 컴포넌트는 그 시간을 graceSeconds만큼 기다려 준다).
    /// - 저장된 장갑이 없거나 연결이 안 되면, 처음 찾은 장갑의 연결 버튼을 대신 눌러서 연결하고 "기억하기"를 켠다(다음부터는 SDK가 자동 연결).
    /// - 장갑을 끼는 손은 WaxBallTuning의 Ball Hand를 따른다(TouchDIVER는 연결 때 손 방향을 이 값으로 정한다).
    /// 이 방식이 안 되면 연결 화면을 손가락으로 눌러서 연결한다(WorldCanvasPoke).
    /// WEART SDK를 부르는 코드라서 Haptics 폴더에 둔다. 화면 문자열은 영어다.
    /// </summary>
    public class WeArtAutoConnect : MonoBehaviour, IDebugStatus
    {
        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("장갑을 처음 찾은 뒤 저장된 장갑의 자동 연결이 먼저 되도록 기다리는 시간(초).")]
        [SerializeField, Min(0f)] private float graceSeconds = 4f;
        [Tooltip("연결이 안 될 때 연결 버튼을 다시 누르는 간격(초).")]
        [SerializeField, Min(1f)] private float retrySeconds = 8f;
        [SerializeField] private bool autoConnectFirstDevice = true;
        [Tooltip("WEART 캘리브레이션을 시작하는 오른손 컨트롤러 버튼. 손 인식과 상관없이 컨트롤러로 누른다. 기본: 오른쪽 스틱 누르기.")]
        [SerializeField] private OVRInput.Button calibrateButton = OVRInput.Button.PrimaryThumbstick;
        [Tooltip("비워 두면 같은 오브젝트에서 찾는다. 연결하면 손가락별 Closure 원본값을 표시한다.")]
        [SerializeField] private WeArtFingerCurl curl;

        private const float CheckInterval = 0.5f;
        private const string RememberedDevicesFile = "RememberedDevices.txt";

        private float nextCheck;
        private float firstSeenTime = -1f;
        private float lastTryTime = -999f;
        private string status = "Glove: waiting for controller";
        private float calibrationStartTime = -1f;
        private WeArtStatusTracker tracker;

        // 장갑 줄은 디버그 텍스트 맨 위에 두 줄: 연결·WEART 상태, 손가락별 Closure 원본값.
        public string DebugStatus => status + " | " + WeartStateText() + "\n" + ClosureText() + "\nCalibrate: " + ButtonName();
        public bool ShowAtTop => true;

        private string ButtonName()
        {
            switch (calibrateButton)
            {
                case OVRInput.Button.PrimaryThumbstick: return "press R-Stick click";
                case OVRInput.Button.One: return "press R-A";
                case OVRInput.Button.Two: return "press R-B";
                case OVRInput.Button.PrimaryHandTrigger: return "press R-Grip";
                default: return "press R-" + calibrateButton;
            }
        }

        // IDLE / CALIBRATING / RUN은 SDK가 한 값으로 주지 않아서 캘리브레이션 시작 버튼과 IsCalibrated로 정한다. 괄호는 SDK 상태 추적기 값 그대로.
        private string WeartStateText()
        {
            var controller = WeArtController.Instance;
            if (controller == null) return "WEART: none";
            string state = controller.IsCalibrated ? "RUN" : (calibrationStartTime >= 0f ? $"CALIBRATING {Time.unscaledTime - calibrationStartTime:0}s" : "IDLE");
            if (tracker == null) tracker = FindObjectOfType<WeArtStatusTracker>(true);
            string sdk = tracker != null ? tracker.CurrentStatus.ToString() : "no tracker";
            return $"WEART: {state} (sdk {sdk})";
        }

        private string ClosureText()
        {
            if (curl == null) return "Closure raw: no WeArtFingerCurl";
            return $"Closure raw: T {curl.RawClosure(0):0.000} I {curl.RawClosure(1):0.000} M {curl.RawClosure(2):0.000}";
        }

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;

        /// <summary>공을 쥐는 손(장갑을 낀 손)을 WEART의 HandSide로 바꾼 것.</summary>
        public HandSide GloveHandSide => Tuning.ballHand == BallHand.Left ? HandSide.Left : HandSide.Right;

        private void Awake()
        {
            if (curl == null) curl = GetComponent<WeArtFingerCurl>();
        }

        private void Update()
        {
            // 옆 그립을 누른 채 스틱을 누르면 장갑 세기 캘리브레이션(GloveGrip)이라서 WEART 캘리브레이션은 시작하지 않는다.
            if (OVRInput.GetDown(calibrateButton, OVRInput.Controller.RTouch) && !OVRInput.Get(OVRInput.Button.PrimaryHandTrigger, OVRInput.Controller.RTouch)) StartCalibration();
            if (calibrationStartTime >= 0f && WeArtController.Instance != null && WeArtController.Instance.IsCalibrated) calibrationStartTime = -1f;

            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckInterval;
            Check();
        }

        /// <summary>WEART 캘리브레이션을 시작한다(장갑이 연결되어 있어야 한다). 컨트롤러 버튼이나 Inspector 컨텍스트 메뉴로 부른다.</summary>
        [ContextMenu("Start Calibration")]
        public void StartCalibration()
        {
            var controller = WeArtController.Instance;
            if (controller == null)
            {
                status = "Glove: no WeArtController in scene";
                return;
            }
            controller.StartDeviceAndCalibration();
            calibrationStartTime = Time.unscaledTime;
        }

        private void Check()
        {
            var controller = WeArtController.Instance;
            if (controller == null)
            {
                status = "Glove: no WeArtController in scene";
                return;
            }

            var holders = FindObjectsOfType<TouchDIVERInfo>(true);
            if (holders.Length == 0)
            {
                calibrationStartTime = -1f; // 끊긴 뒤에는 SDK가 캘리브레이션을 지우므로 CALIBRATING 표시도 푼다
                firstSeenTime = -1f;
                status = "Glove: scanning...";
                return;
            }

            TouchDIVERInfo candidate = null;
            foreach (var holder in holders)
            {
                if (holder.BleDevice == null) continue;
                switch (holder.BleDevice.DeviceStatus)
                {
                    case DeviceStatus.Connected:
                        firstSeenTime = -1f;
                        status = $"Glove: connected ({GloveHandSide}){(controller.IsCalibrated ? ", calibrated" : ", not calibrated")}";
                        return;
                    case DeviceStatus.Connecting:
                    case DeviceStatus.Disconnecting:
                        calibrationStartTime = -1f;
                        status = "Glove: connecting...";
                        return;
                }

                // 연결 버튼이 보이고 눌릴 수 있는 장갑만 후보다.
                if (candidate == null && holder.ConnectButton != null && holder.ConnectButton.gameObject.activeInHierarchy && holder.ConnectButton.interactable)
                    candidate = holder;
            }

            calibrationStartTime = -1f; // 여기까지 왔으면 연결된 장갑이 없다

            if (candidate == null)
            {
                status = "Glove: found, waiting";
                return;
            }

            if (firstSeenTime < 0f) firstSeenTime = Time.unscaledTime;
            float waited = Time.unscaledTime - firstSeenTime;

            if (!autoConnectFirstDevice)
            {
                status = "Glove: found, press Connect";
                return;
            }

            if (waited < graceSeconds)
            {
                status = $"Glove: found, auto-connect in {graceSeconds - waited:0}s";
                return;
            }

            if (Time.unscaledTime - lastTryTime < retrySeconds)
            {
                status = "Glove: connecting...";
                return;
            }

            lastTryTime = Time.unscaledTime;
            if (controller.DeviceGeneration == DeviceGeneration.TD) candidate.SetHandSide(GloveHandSide);
            candidate.RememberToggle.SetIsOnWithoutNotify(true);
            candidate.ConnectButton.onClick.Invoke();
            status = "Glove: connecting...";
        }

        /// <summary>저장된 장갑 목록(RememberedDevices.txt)을 지운다. 예전에 다른 손으로 저장한 장갑이 자동 연결되는 것을 막을 때 쓴다(Android 기기에서는 앱 데이터를 지우거나 이 메뉴를 쓴다).</summary>
        [ContextMenu("Forget Remembered Gloves")]
        public void ForgetRememberedGloves()
        {
            string path = Path.Combine(Application.persistentDataPath, RememberedDevicesFile);
            if (File.Exists(path)) File.Delete(path);
            status = "Glove: remembered list cleared";
        }
    }
}
