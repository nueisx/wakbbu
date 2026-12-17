using Meta.XR.EnvironmentDepth;
using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// Quest 3 Depth API(환경 깊이 가림)를 켜고 끈다. 켜면 손가락처럼 공보다 가까운 실제 물체가 가상 공 앞에 보인다(WaxShell 셰이더가 가림을 지원한다).
    /// 손 제거(Remove Hands)는 끈다. 켜 두면 깊이에서 손이 지워져서 손가락이 공 앞에 안 보인다.
    /// Inspector의 Occlusion On으로 실행 중에도 켜고 끌 수 있다. 화면 문자열은 영어다.
    /// </summary>
    public class WaxBallDepthOcclusion : MonoBehaviour, IDebugStatus
    {
        [SerializeField] private WaxBallTuning tuning;
        [SerializeField] private EnvironmentDepthManager depthManager;
        [Tooltip("켜면 손가락이 공 앞에 보이게 환경 깊이로 가린다. 끄면 공이 항상 맨 앞에 그려진다.")]
        [SerializeField] private bool occlusionOn = true;
        [SerializeField] private OcclusionShadersMode mode = OcclusionShadersMode.SoftOcclusion;
        [Tooltip("켜고 끄는 조합: 반대 손 컨트롤러의 옆 그립 + B (에디터에서는 O 키).")]
        [SerializeField] private OVRInput.Button toggleButton = OVRInput.Button.Two;
        [SerializeField] private OVRInput.Button modifierButton = OVRInput.Button.PrimaryHandTrigger;
        [SerializeField] private KeyCode editorToggleKey = KeyCode.O;

        private static readonly int MarginId = Shader.PropertyToID("_WaxDepthMargin");
        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private OVRInput.Controller ButtonController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;

        private bool applied;
        private bool lastOn;

        public bool OcclusionOn { get => occlusionOn; set => occlusionOn = value; }

        private void Awake()
        {
            if (depthManager == null) depthManager = GetComponent<EnvironmentDepthManager>();
            Apply();
        }

        private void Update()
        {
            if (Input.GetKeyDown(editorToggleKey)
                || (OVRInput.Get(modifierButton, ButtonController) && OVRInput.GetDown(toggleButton, ButtonController)))
                occlusionOn = !occlusionOn;

            // WaxShell이 읽는 가림 여유(m). 가상 공 표면보다 이만큼 이상 앞의 물체만 공을 가린다.
            Shader.SetGlobalFloat(MarginId, Tuning.depthOcclusionMargin);
            if (!applied || lastOn != occlusionOn) Apply();
        }

        private void Apply()
        {
            applied = true;
            lastOn = occlusionOn;
            if (depthManager == null) return;
            depthManager.RemoveHands = false;
            depthManager.OcclusionShadersMode = occlusionOn ? mode : OcclusionShadersMode.None;
            depthManager.enabled = occlusionOn;
        }

        public bool ShowAtTop => true;

        public string DebugStatus
        {
            get
            {
                if (depthManager == null) return "Depth: no manager";
                if (!EnvironmentDepthManager.IsSupported) return "Depth: not supported";
                if (!occlusionOn) return "Depth: OFF (R-Grip + B)";
                return depthManager.IsDepthAvailable ? "Depth: ON (R-Grip + B)" : "Depth: ON, waiting for depth";
            }
        }
    }
}
