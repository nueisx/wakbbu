using UnityEngine;
using WaxBall;

namespace Interaction
{
    /// <summary>손 추적 상태. Low는 신뢰도가 낮지만 위치는 나오는 상태(장갑을 낀 손).</summary>
    public enum HandTrackState
    {
        Lost,
        Low,
        Tracked
    }

    /// <summary>
    /// Quest 맨손 핸드트래킹에서 엄지·검지·중지 끝 위치와 손가락별 추적 신뢰도를 읽는 어댑터.
    /// 읽기만 하고 WaxBallContacts에는 아직 아무것도 넣지 않는다(접촉점 변환은 다음 단계).
    /// 켜 두면 손가락 끝에 작은 구 표시(markers)를 띄운다. 신뢰도가 높으면 손가락 색(엄지 빨강, 검지 초록, 중지 파랑),
    /// 낮으면 회색이고, 추적이 끊기면 숨긴다.
    /// OVRHand / OVRSkeleton은 씬 빌더가 양손을 연결하고, 읽는 손은 WaxBallTuning의 Ball Hand를 따른다.
    /// </summary>
    public class QuestHandFingertips : MonoBehaviour, IFingertipSource
    {
        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("양손을 다 연결한다. 어느 손을 읽을지는 WaxBallTuning의 Ball Hand가 정한다.")]
        [SerializeField] private OVRHand leftHand;
        [SerializeField] private OVRSkeleton leftSkeleton;
        [SerializeField] private OVRHand rightHand;
        [SerializeField] private OVRSkeleton rightSkeleton;
        [Tooltip("엄지, 검지, 중지 순서의 표시용 구. 비워 두면 표시하지 않는다.")]
        [SerializeField] private Transform[] markers = new Transform[WaxBallStateMachine.FingerCount];
        [SerializeField] private bool showMarkers = true;

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private OVRHand hand => Tuning.ballHand == BallHand.Left ? leftHand : rightHand;
        private OVRSkeleton skeleton => Tuning.ballHand == BallHand.Left ? leftSkeleton : rightSkeleton;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color[] FingerColors = { new Color(1f, 0.25f, 0.2f), new Color(0.3f, 0.9f, 0.3f), new Color(0.3f, 0.5f, 1f) };
        private static readonly Color LowConfidenceColor = new Color(0.6f, 0.6f, 0.6f);

        private readonly Transform[] tips = new Transform[WaxBallStateMachine.FingerCount];
        private Transform wrist;
        private Transform middleBase;
        private Renderer[] markerRenderers;
        private MaterialPropertyBlock block;
        private int cachedBoneCount = -1;
        private OVRSkeleton.SkeletonType cachedType;

        /// <summary>손이 추적되고 있는가(OVRHand.IsTracked).</summary>
        public bool HandTracked => hand != null && hand.IsTracked;

        /// <summary>손 전체 추적 신뢰도가 높은가.</summary>
        public bool HandHighConfidence => hand != null && hand.IsTracked && hand.HandConfidence == OVRHand.TrackingConfidence.High;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            markerRenderers = new Renderer[markers.Length];
            for (int i = 0; i < markers.Length; i++)
                if (markers[i] != null) markerRenderers[i] = markers[i].GetComponent<Renderer>();
        }

        private void Update()
        {
            RefreshTips();

            for (int i = 0; i < markers.Length; i++)
            {
                if (markers[i] == null) continue;

                // && 단축 평가로 sample이 채워지지 않을 수 있어서 따로 부른다.
                FingertipSample sample = default;
                bool tracked = showMarkers && TryGetFingertip((WaxFinger)i, out sample) && sample.tracked;
                markers[i].gameObject.SetActive(tracked);
                if (!tracked) continue;

                markers[i].position = sample.worldPosition;
                if (markerRenderers[i] == null) continue;
                markerRenderers[i].GetPropertyBlock(block);
                block.SetColor(BaseColorId, sample.highConfidence ? FingerColors[i] : LowConfidenceColor);
                markerRenderers[i].SetPropertyBlock(block);
            }
        }

        public bool TryGetFingertip(WaxFinger finger, out FingertipSample sample)
        {
            sample = default;
            int i = (int)finger;
            if (i < 0 || i >= tips.Length || hand == null || skeleton == null) return false;
            if (!hand.IsTracked || !skeleton.IsInitialized || !skeleton.IsDataValid || tips[i] == null) return false;

            sample.tracked = true;
            sample.worldPosition = tips[i].position;
            sample.highConfidence = hand.GetFingerConfidence(ToHandFinger(finger)) == OVRHand.TrackingConfidence.High;
            return true;
        }

        public HandTrackState GetHandState()
        {
            if (hand == null || skeleton == null || wrist == null) return HandTrackState.Lost;
            if (!hand.IsTracked || !skeleton.IsInitialized || !skeleton.IsDataValid) return HandTrackState.Lost;
            return hand.HandConfidence == OVRHand.TrackingConfidence.High ? HandTrackState.Tracked : HandTrackState.Low;
        }

        /// <summary>가운뎃손가락 밑마디(손바닥 중앙 방향의 기준점) 위치. 손목에서 이쪽으로 가면 손바닥 중앙 쪽이다.</summary>
        public bool TryGetMiddleBase(out Vector3 position)
        {
            position = default;
            if (hand == null || skeleton == null || middleBase == null) return false;
            if (!hand.IsTracked || !skeleton.IsInitialized || !skeleton.IsDataValid) return false;
            position = middleBase.position;
            return true;
        }

        public bool TryGetHandPose(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (hand == null || skeleton == null || wrist == null) return false;
            if (!hand.IsTracked || !skeleton.IsInitialized || !skeleton.IsDataValid) return false;

            position = wrist.position;
            rotation = wrist.rotation;
            return true;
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

        // 손 뼈대가 만들어지거나 종류(OVR/OpenXR)가 바뀌면 끝 뼈의 Transform을 다시 찾는다.
        private void RefreshTips()
        {
            if (skeleton == null || !skeleton.IsInitialized || skeleton.Bones == null)
            {
                cachedBoneCount = -1;
                System.Array.Clear(tips, 0, tips.Length);
                wrist = null;
                middleBase = null;
                return;
            }

            var type = skeleton.GetSkeletonType();
            if (skeleton.Bones.Count == cachedBoneCount && type == cachedType) return;
            cachedBoneCount = skeleton.Bones.Count;
            cachedType = type;

            bool openXr = type == OVRSkeleton.SkeletonType.XRHandLeft || type == OVRSkeleton.SkeletonType.XRHandRight;
            var ids = openXr
                ? new[] { OVRSkeleton.BoneId.XRHand_ThumbTip, OVRSkeleton.BoneId.XRHand_IndexTip, OVRSkeleton.BoneId.XRHand_MiddleTip }
                : new[] { OVRSkeleton.BoneId.Hand_ThumbTip, OVRSkeleton.BoneId.Hand_IndexTip, OVRSkeleton.BoneId.Hand_MiddleTip };

            var wristId = openXr ? OVRSkeleton.BoneId.XRHand_Wrist : OVRSkeleton.BoneId.Hand_WristRoot;
            var middleBaseId = openXr ? OVRSkeleton.BoneId.XRHand_MiddleProximal : OVRSkeleton.BoneId.Hand_Middle1;
            wrist = null;
            middleBase = null;
            foreach (var bone in skeleton.Bones)
            {
                if (bone.Id == wristId) wrist = bone.Transform;
                else if (bone.Id == middleBaseId) middleBase = bone.Transform;
            }

            for (int f = 0; f < tips.Length; f++)
            {
                tips[f] = null;
                foreach (var bone in skeleton.Bones)
                {
                    if (bone.Id == ids[f]) { tips[f] = bone.Transform; break; }
                }
            }
        }
    }
}
