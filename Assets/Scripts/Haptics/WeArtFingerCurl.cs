using Interaction;
using UnityEngine;
using WaxBall;
using WeArt.Components;
using WeArt.Core;

namespace WaxHaptics
{
    /// <summary>
    /// 장갑 굽힘값(WeArtThimbleTrackingObject.Closure.Value, 0 = 편 손, 1 = 주먹)을 IFingerCurlSource로 내보낸다.
    /// HandContactAdapter의 Glove Curl Source에 끼우면 세기 계산, 캘리브레이션, 접촉 판정이 그대로 동작한다.
    /// 장갑을 낀 손은 WaxBallTuning의 Ball Hand를 따른다. (WaxBall/CLAUDE.md 예시 기준)
    /// </summary>
    public class WeArtFingerCurl : MonoBehaviour, IFingerCurlSource
    {
        [SerializeField] private WaxBallTuning tuning;
        [Tooltip("켜면 WEART 캘리브레이션 전에도 값을 내보낸다 (에디터 시험용). 끄면 캘리브레이션을 마쳐야 값이 나온다.")]
        [SerializeField] private bool allowUncalibrated = false;

        [Header("튀는 값 걸러내기 (장갑 Closure가 갑자기 0이나 1로 튐)")]
        [Tooltip("끄면 SDK 값을 그대로 쓴다 (예전 동작)")]
        [SerializeField] private bool filterGlitches = true;
        [Tooltip("한 프레임에 이보다 크게 바뀌면 '튐' 후보로 본다")]
        [Range(0.1f, 1f)] [SerializeField] private float maxJump = 0.35f;
        [Tooltip("튄 값이 이 시간(초) 넘게 계속되면 진짜 움직임으로 인정한다 (짧은 튐만 무시)")]
        [Range(0.02f, 0.5f)] [SerializeField] private float confirmSeconds = 0.12f;
        [Tooltip("0 근처(이 값 이하)로 떨어진 걸 '끊김'으로 본다")]
        [Range(0f, 0.1f)] [SerializeField] private float zeroEpsilon = 0.02f;
        [Tooltip("1 근처(이 값 이상)로 튄 걸 '튐'으로 본다")]
        [Range(0.9f, 1f)] [SerializeField] private float oneEpsilon = 0.98f;

        [Header("엄지(손가락) 0 고정 보완")]
        [Tooltip("한 손가락만 계속 0이고 나머지 둘은 굽어 있으면, 나머지 둘의 평균으로 대신 쓴다")]
        [SerializeField] private bool substituteDeadFinger = true;
        [Tooltip("다른 두 손가락이 이만큼 이상 굽어 있을 때만 대신 쓴다 (손을 편 상태와 구분)")]
        [Range(0.1f, 0.9f)] [SerializeField] private float othersBentThreshold = 0.3f;
        [Tooltip("이 시간(초) 넘게 0이면 '죽은 손가락'으로 본다")]
        [Range(0.1f, 2f)] [SerializeField] private float deadSeconds = 0.4f;

        private readonly float[] good = new float[3];        // 마지막으로 인정한 값
        private readonly bool[] hasGood = new bool[3];
        private readonly float[] pendingSince = { -1f, -1f, -1f }; // 튐 후보가 시작된 시각 (-1 = 없음)
        private readonly float[] zeroSince = { -1f, -1f, -1f };    // 0 근처가 시작된 시각 (-1 = 없음)
        private readonly float[] output = new float[3];       // 이번 프레임 최종 값
        private readonly bool[] substituted = new bool[3];
        private int lastFrame = -1;

        /// <summary>디버그용: 이번 프레임에 다른 손가락 평균으로 대신 쓰는 손가락이면 true</summary>
        public bool IsSubstituted(int finger) => finger >= 0 && finger < 3 && substituted[finger];

        private WeArtThimbleTrackingObject[] thimbles;
        private HandSide handSide;

        /// <summary>디버그용: 마지막으로 읽은 손가락별 굽힘값 (엄지, 검지, 중지)</summary>
        public float ThumbCurl => Read(0);
        public float IndexCurl => Read(1);
        public float MiddleCurl => Read(2);

        private void Awake()
        {
            var t = tuning != null ? tuning : WaxBallTuning.Default;
            handSide = t.ballHand == BallHand.Left ? HandSide.Left : HandSide.Right;

            // WaxHapticsPlayer가 손가락별 WeArtHapticObject를 만드는 것과 같은 방식
            thimbles = new[]
            {
                Create(ActuationPoint.Thumb),   // WaxFinger.Thumb  = 0
                Create(ActuationPoint.Index),   // WaxFinger.Index  = 1
                Create(ActuationPoint.Middle),  // WaxFinger.Middle = 2
            };
        }

        private WeArtThimbleTrackingObject Create(ActuationPoint point)
        {
            var go = new GameObject("Tracking_" + point);
            go.transform.SetParent(transform, false);
            var thimble = go.AddComponent<WeArtThimbleTrackingObject>();
            thimble.HandSide = handSide;
            thimble.ActuationPoint = point;
            return thimble;
        }

        /// <summary>디버그용: SDK가 준 Closure.Value 그대로(자르지 않음, 캘리브레이션 여부와 상관없이).</summary>
        public float RawClosure(int finger)
        {
            if (thimbles == null || finger < 0 || finger >= thimbles.Length || thimbles[finger] == null) return 0f;
            return thimbles[finger].Closure.Value;
        }

        private float Read(int i)
        {
            if (thimbles == null || i < 0 || i >= thimbles.Length || thimbles[i] == null) return 0f;
            Step();
            return output[i];
        }

        private float ReadRaw(int i) => (thimbles == null || thimbles[i] == null) ? 0f : Mathf.Clamp01(thimbles[i].Closure.Value);

        /// <summary>프레임마다 한 번: 튀는 값 걸러내고, 0에 붙은 손가락은 나머지 평균으로 대신 쓴다.</summary>
        private void Step()
        {
            if (lastFrame == Time.frameCount || thimbles == null) return;
            lastFrame = Time.frameCount;
            float now = Time.unscaledTime;

            for (int i = 0; i < 3; i++)
            {
                float raw = ReadRaw(i);
                if (!filterGlitches || !hasGood[i]) { good[i] = raw; hasGood[i] = true; pendingSince[i] = -1f; continue; }

                bool jump = Mathf.Abs(raw - good[i]) > maxJump;
                bool snapZero = raw <= zeroEpsilon && good[i] > zeroEpsilon + 0.1f;
                bool snapOne = raw >= oneEpsilon && good[i] < oneEpsilon - 0.3f;

                if (jump || snapZero || snapOne)
                {
                    // 튐 후보: 잠깐이면 무시(직전 값 유지), confirmSeconds 넘게 계속되면 진짜 움직임으로 인정
                    if (pendingSince[i] < 0f) pendingSince[i] = now;
                    if (now - pendingSince[i] >= confirmSeconds) { good[i] = raw; pendingSince[i] = -1f; }
                }
                else
                {
                    good[i] = raw;
                    pendingSince[i] = -1f;
                }
            }

            for (int i = 0; i < 3; i++)
            {
                output[i] = good[i];
                substituted[i] = false;
                if (!substituteDeadFinger) continue;

                if (good[i] <= zeroEpsilon) { if (zeroSince[i] < 0f) zeroSince[i] = now; }
                else zeroSince[i] = -1f;

                int a = (i + 1) % 3, b = (i + 2) % 3;
                bool dead = zeroSince[i] >= 0f && now - zeroSince[i] >= deadSeconds;
                if (dead && good[a] >= othersBentThreshold && good[b] >= othersBentThreshold)
                {
                    output[i] = (good[a] + good[b]) * 0.5f; // 다른 두 손가락은 굽었는데 이 손가락만 0 → 고장으로 보고 대신 씀
                    substituted[i] = true;
                }
            }
        }

        public bool TryGetCurl(WaxFinger finger, out float curl, out bool highConfidence)
        {
            curl = 0f;
            highConfidence = true; // 장갑은 신뢰도 값이 없으니 항상 true

            var controller = WeArtController.Instance;
            // Client.IsConnected는 PC(소켓) 기준이라 Quest(BLE)에서는 항상 false다. 그래서 컨트롤러 존재와 캘리브레이션만 본다.
            if (controller == null) return false;
            if (!allowUncalibrated && !controller.IsCalibrated) return false;

            int i = (int)finger;
            if (thimbles == null || i < 0 || i >= thimbles.Length) return false;

            curl = Read(i);
            return true;
        }
    }
}
