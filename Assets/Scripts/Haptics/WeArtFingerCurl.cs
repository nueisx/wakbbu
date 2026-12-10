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
            return Mathf.Clamp01(thimbles[i].Closure.Value);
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
