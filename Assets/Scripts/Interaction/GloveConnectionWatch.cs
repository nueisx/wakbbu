using UnityEngine;
using WaxHaptics;
using WeArt.Components;

namespace Interaction
{
    /// <summary>
    /// 장갑 연결이 중간에 끊기면 상태 줄에 "Glove LOST"를 표시하고, 다시 붙으면 캘리브레이션이 풀려 있으니
    /// 스틱 클릭으로 다시 하라고 알려 준다. 끊기면 SDK가 calibrated를 지우므로(IsCalibrated = false) 스틱 클릭이 처음 캘리브레이션과
    /// 똑같이 동작한다(WeArtAutoConnect). 이 컴포넌트는 표시만 하고 장갑을 건드리지 않는다. 화면 문자열은 영어다.
    /// </summary>
    public class GloveConnectionWatch : MonoBehaviour, IDebugStatus
    {
        [SerializeField] private WeArtAutoConnect autoConnect;
        [Tooltip("끊겼다고 보기 전에 연결 상태가 이 시간(초) 이어서 아니어야 한다(연결 확인이 잠깐 흔들리는 것을 무시).")]
        [SerializeField, Min(0f)] private float lostDelaySeconds = 1.5f;

        private bool everConnected;
        private bool lost;
        private float notConnectedSince = -1f;

        /// <summary>한 번이라도 연결된 뒤 지금 끊겨 있는가.</summary>
        public bool Lost => lost;

        /// <summary>구석 상태 줄에 쓰는 짧은 글자. 문제가 없으면 빈 문자열.</summary>
        public string ShortText => lost ? "Glove LOST" : NeedsCalibration ? "Glove: calibrate" : "";

        private bool Connected => autoConnect != null && autoConnect.DebugStatus.StartsWith("Glove: connected");

        private bool NeedsCalibration
        {
            get
            {
                var controller = WeArtController.Instance;
                return everConnected && Connected && controller != null && !controller.IsCalibrated;
            }
        }

        public bool ShowAtTop => true;

        public string DebugStatus
        {
            get
            {
                if (lost) return "Glove LOST - reconnecting (keep the glove on and powered)";
                if (NeedsCalibration) return "Glove reconnected - press R-Stick click to calibrate again";
                return "";
            }
        }

        private void Start()
        {
            if (autoConnect == null) autoConnect = FindObjectOfType<WeArtAutoConnect>();
        }

        private void Update()
        {
            if (autoConnect == null) return;
            if (Connected)
            {
                everConnected = true;
                lost = false;
                notConnectedSince = -1f;
            }
            else if (everConnected)
            {
                if (notConnectedSince < 0f) notConnectedSince = Time.unscaledTime;
                if (Time.unscaledTime - notConnectedSince >= lostDelaySeconds) lost = true;
            }
        }
    }
}
