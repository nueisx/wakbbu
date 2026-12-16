using Meta.XR.EnvironmentDepth;
using UnityEngine;

namespace Interaction
{
    /// <summary>
    /// Quest 3 Depth API(환경 깊이 가림)를 켜고 끈다. 켜면 손가락처럼 공보다 가까운 실제 물체가 가상 공 앞에 보인다(WaxShell 셰이더가 가림을 지원한다).
    /// 손 제거(Remove Hands)는 끈다. 켜 두면 깊이에서 손이 지워져서 손가락이 공 앞에 안 보인다.
    /// Inspector의 Occlusion On으로 실행 중에도 켜고 끌 수 있다. 화면 문자열은 영어다.
    /// </summary>
    public class WaxBallDepthOcclusion : MonoBehaviour, IDebugStatus
    {
        [SerializeField] private EnvironmentDepthManager depthManager;
        [Tooltip("켜면 손가락이 공 앞에 보이게 환경 깊이로 가린다. 끄면 공이 항상 맨 앞에 그려진다.")]
        [SerializeField] private bool occlusionOn = true;
        [SerializeField] private OcclusionShadersMode mode = OcclusionShadersMode.SoftOcclusion;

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

        public string DebugStatus
        {
            get
            {
                if (depthManager == null) return "Depth: no manager";
                if (!EnvironmentDepthManager.IsSupported) return "Depth: not supported";
                if (!occlusionOn) return "Depth: OFF";
                return depthManager.IsDepthAvailable ? "Depth: ON (hands visible)" : "Depth: ON, waiting for depth";
            }
        }
    }
}
