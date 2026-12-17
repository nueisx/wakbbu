using Interaction;
using UnityEngine;
using WaxBall;

namespace WaxHaptics
{
    /// <summary>
    /// 오른손 컨트롤러 B 버튼으로 진동 출력을 켜고 끈다(시연에서 진동 있을 때와 없을 때를 비교). 옆 그립을 누른 채 B는 기록 시작이라서 무시한다.
    /// 지금 상태는 디버그 텍스트 맨 위에 표시한다. 화면 문자열은 영어다.
    /// </summary>
    public class HapticsToggle : MonoBehaviour, IDebugStatus
    {
        [SerializeField] private WaxBallTuning tuning;
        [SerializeField] private WaxBallHapticsAdapter adapter;
        [SerializeField] private OVRInput.Button toggleButton = OVRInput.Button.Two;
        [SerializeField] private OVRInput.Button modifierButton = OVRInput.Button.PrimaryHandTrigger;

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private OVRInput.Controller ButtonController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;

        public bool ShowAtTop => true;

        public string DebugStatus => adapter == null ? "Haptics: no adapter" : $"Haptics: {(adapter.HapticsOn ? "ON" : "OFF")} (press R-B)";

        private void Awake()
        {
            if (adapter == null) adapter = FindObjectOfType<WaxBallHapticsAdapter>();
        }

        private void Update()
        {
            if (adapter == null) return;
            if (OVRInput.GetDown(toggleButton, ButtonController) && !OVRInput.Get(modifierButton, ButtonController))
                adapter.HapticsOn = !adapter.HapticsOn;
        }
    }
}
