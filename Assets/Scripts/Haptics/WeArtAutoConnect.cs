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

        private const float CheckInterval = 0.5f;
        private const string RememberedDevicesFile = "RememberedDevices.txt";

        private float nextCheck;
        private float firstSeenTime = -1f;
        private float lastTryTime = -999f;
        private string status = "Glove: waiting for controller";

        public string DebugStatus => status;

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;

        /// <summary>공을 쥐는 손(장갑을 낀 손)을 WEART의 HandSide로 바꾼 것.</summary>
        public HandSide GloveHandSide => Tuning.ballHand == BallHand.Left ? HandSide.Left : HandSide.Right;

        private void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + CheckInterval;
            Check();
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
                        status = "Glove: connecting...";
                        return;
                }

                // 연결 버튼이 보이고 눌릴 수 있는 장갑만 후보다.
                if (candidate == null && holder.ConnectButton != null && holder.ConnectButton.gameObject.activeInHierarchy && holder.ConnectButton.interactable)
                    candidate = holder;
            }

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
