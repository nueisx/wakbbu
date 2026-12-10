using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// Quest 핸드트래킹의 손가락 관절 굽힘으로 손가락별 굽힘값(0~1)을 만든다(IFingerCurlSource).
    /// 손가락마다 뼈 다섯 점(손목 쪽 → 끝)을 잇는 선분이 관절 세 곳에서 꺾인 각도를 더해 270도로 나눈다. 손가락 끝 위치 하나보다 관절 전체를 쓰고,
    /// 공 중심 추정에 의존하지 않는다. 가려진 손가락은 추적이 추정으로 채우므로 신뢰도가 Low이면 highConfidence가 false다.
    /// 읽기만 한다. 세기로 바꾸는 일은 HandContactAdapter가 한다. 원본 각도(도)는 기록 도구가 읽는다.
    /// OVRHand / OVRSkeleton은 씬 빌더가 양손을 연결하고, 읽는 손은 WaxBallTuning의 Ball Hand를 따른다.
    /// </summary>
    public class QuestFingerCurl : MonoBehaviour, IFingerCurlSource
    {
        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("양손을 다 연결한다. 어느 손을 읽을지는 WaxBallTuning의 Ball Hand가 정한다.")]
        [SerializeField] private OVRHand leftHand;
        [SerializeField] private OVRSkeleton leftSkeleton;
        [SerializeField] private OVRHand rightHand;
        [SerializeField] private OVRSkeleton rightSkeleton;

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private OVRHand hand => Tuning.ballHand == BallHand.Left ? leftHand : rightHand;
        private OVRSkeleton skeleton => Tuning.ballHand == BallHand.Left ? leftSkeleton : rightSkeleton;

        // 굽힘 각도 합이 이 값(도)이면 굽힘값 1이다. 값은 캘리브레이션이 다시 맞추므로 단위만 0~1 근처로 만드는 용도다.
        public const float FullBendDegrees = 270f;

        private const int ChainLength = 5;

        private readonly Transform[][] chains = new Transform[WaxBallStateMachine.FingerCount][];
        private readonly float[] bendDegrees = new float[WaxBallStateMachine.FingerCount];
        private bool valid;
        private int cachedBoneCount = -1;
        private OVRSkeleton.SkeletonType cachedType;

        public bool Valid => valid;

        /// <summary>손가락 관절 굽힘 각도의 합(도).</summary>
        public float GetBendDegrees(WaxFinger finger) => bendDegrees[(int)finger];

        private void Awake()
        {
            for (int i = 0; i < chains.Length; i++) chains[i] = new Transform[ChainLength];
        }

        private void Update()
        {
            valid = false;
            if (hand == null || skeleton == null || !hand.IsTracked || !skeleton.IsInitialized || !skeleton.IsDataValid || skeleton.Bones == null)
            {
                cachedBoneCount = -1;
                return;
            }

            RefreshChains();

            for (int i = 0; i < chains.Length; i++)
            {
                bendDegrees[i] = ComputeBend(chains[i]);
                if (bendDegrees[i] < 0f) return;
            }
            valid = true;
        }

        public bool TryGetCurl(WaxFinger finger, out float curl, out bool highConfidence)
        {
            curl = 0f;
            highConfidence = false;
            int i = (int)finger;
            if (!valid || i < 0 || i >= bendDegrees.Length) return false;

            curl = Mathf.Clamp01(bendDegrees[i] / FullBendDegrees);
            highConfidence = hand.GetFingerConfidence(ToHandFinger(finger)) == OVRHand.TrackingConfidence.High;
            return true;
        }

        // 다섯 점 중 가운데 세 점에서 꺾인 각도(도)의 합. 점이 비면 -1.
        private static float ComputeBend(Transform[] chain)
        {
            for (int i = 0; i < chain.Length; i++) if (chain[i] == null) return -1f;

            float sum = 0f;
            for (int i = 1; i < chain.Length - 1; i++)
            {
                Vector3 before = chain[i].position - chain[i - 1].position;
                Vector3 after = chain[i + 1].position - chain[i].position;
                if (before.sqrMagnitude < 1e-8f || after.sqrMagnitude < 1e-8f) return -1f;
                sum += Vector3.Angle(before, after);
            }
            return sum;
        }

        private static OVRHand.HandFinger ToHandFinger(WaxFinger finger)
        {
            switch (finger)
            {
                case WaxFinger.Thumb: return OVRHand.HandFinger.Thumb;
                case WaxFinger.Index: return OVRHand.HandFinger.Index;
                default: return OVRHand.HandFinger.Middle;
            }
        }

        // 손 뼈대가 만들어지거나 종류(OVR/OpenXR)가 바뀌면 뼈의 Transform을 다시 찾는다.
        private void RefreshChains()
        {
            var type = skeleton.GetSkeletonType();
            if (skeleton.Bones.Count == cachedBoneCount && type == cachedType) return;
            cachedBoneCount = skeleton.Bones.Count;
            cachedType = type;

            bool openXr = type == OVRSkeleton.SkeletonType.XRHandLeft || type == OVRSkeleton.SkeletonType.XRHandRight;
            OVRSkeleton.BoneId[][] ids = openXr
                ? new[]
                {
                    new[] { OVRSkeleton.BoneId.XRHand_Wrist, OVRSkeleton.BoneId.XRHand_ThumbMetacarpal, OVRSkeleton.BoneId.XRHand_ThumbProximal, OVRSkeleton.BoneId.XRHand_ThumbDistal, OVRSkeleton.BoneId.XRHand_ThumbTip },
                    new[] { OVRSkeleton.BoneId.XRHand_IndexMetacarpal, OVRSkeleton.BoneId.XRHand_IndexProximal, OVRSkeleton.BoneId.XRHand_IndexIntermediate, OVRSkeleton.BoneId.XRHand_IndexDistal, OVRSkeleton.BoneId.XRHand_IndexTip },
                    new[] { OVRSkeleton.BoneId.XRHand_MiddleMetacarpal, OVRSkeleton.BoneId.XRHand_MiddleProximal, OVRSkeleton.BoneId.XRHand_MiddleIntermediate, OVRSkeleton.BoneId.XRHand_MiddleDistal, OVRSkeleton.BoneId.XRHand_MiddleTip },
                }
                : new[]
                {
                    new[] { OVRSkeleton.BoneId.Hand_Thumb0, OVRSkeleton.BoneId.Hand_Thumb1, OVRSkeleton.BoneId.Hand_Thumb2, OVRSkeleton.BoneId.Hand_Thumb3, OVRSkeleton.BoneId.Hand_ThumbTip },
                    new[] { OVRSkeleton.BoneId.Hand_WristRoot, OVRSkeleton.BoneId.Hand_Index1, OVRSkeleton.BoneId.Hand_Index2, OVRSkeleton.BoneId.Hand_Index3, OVRSkeleton.BoneId.Hand_IndexTip },
                    new[] { OVRSkeleton.BoneId.Hand_WristRoot, OVRSkeleton.BoneId.Hand_Middle1, OVRSkeleton.BoneId.Hand_Middle2, OVRSkeleton.BoneId.Hand_Middle3, OVRSkeleton.BoneId.Hand_MiddleTip },
                };

            for (int f = 0; f < chains.Length; f++)
            {
                for (int k = 0; k < ChainLength; k++)
                {
                    chains[f][k] = null;
                    foreach (var bone in skeleton.Bones)
                    {
                        if (bone.Id == ids[f][k]) { chains[f][k] = bone.Transform; break; }
                    }
                }
            }
        }
    }
}
