using UnityEngine;
using WeArt.Components;
using WeArt.Core;

namespace WaxHaptics
{
    /// <summary>
    /// 장갑의 손가락 굽힘(Closure 0~1)으로 grip(0~1)을 만든다. (G1에는 압력 센서가 없어서 굽힘으로 대신함)
    /// 입력 쪽 스크립트라 팀 프로젝트에서는 Interaction 담당 영역과 겹친다 → 지금은 WeartLab 테스트용.
    /// 테스트 화면에서 O = 손 편 상태 기록, P = 꽉 쥔 상태 기록.
    /// </summary>
    public class WaxGripFromGlove : MonoBehaviour
    {
        public enum Aggregation { Average, Max }

        [Tooltip("Middleware에서 장갑에 설정한 손과 같아야 함")]
        public HandSide handSide = HandSide.Left;
        [Tooltip("세 손가락 굽힘을 합치는 방식")]
        public Aggregation aggregation = Aggregation.Average;
        [Tooltip("손을 편 상태의 굽힘 값 (이하면 grip 0)")]
        [Range(0f, 1f)] public float openClosure = 0.1f;
        [Tooltip("공을 꽉 쥔 상태의 굽힘 값 (이상이면 grip 1)")]
        [Range(0f, 1f)] public float squeezeClosure = 0.7f;
        [Tooltip("값이 튀는 걸 부드럽게 (클수록 빨리 따라감)")]
        public float smoothing = 15f;

        public float ThumbClosure { get; private set; }
        public float IndexClosure { get; private set; }
        public float MiddleClosure { get; private set; }
        public float RawClosure { get; private set; }
        public float Grip01 { get; private set; }

        private WeArtThimbleTrackingObject _thumb, _index, _middle;

        private void Awake()
        {
            _thumb = Create("Tracking_Thumb", ActuationPoint.Thumb);
            _index = Create("Tracking_Index", ActuationPoint.Index);
            _middle = Create("Tracking_Middle", ActuationPoint.Middle);
        }

        private WeArtThimbleTrackingObject Create(string objName, ActuationPoint point)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<WeArtThimbleTrackingObject>();
            t.HandSide = handSide;
            t.ActuationPoint = point;
            return t;
        }

        private void Update()
        {
            ThumbClosure = _thumb.Closure.Value;
            IndexClosure = _index.Closure.Value;
            MiddleClosure = _middle.Closure.Value;

            RawClosure = aggregation == Aggregation.Max
                ? Mathf.Max(ThumbClosure, Mathf.Max(IndexClosure, MiddleClosure))
                : (ThumbClosure + IndexClosure + MiddleClosure) / 3f;

            float target = Mathf.InverseLerp(openClosure, Mathf.Max(openClosure + 0.01f, squeezeClosure), RawClosure);
            float blend = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            Grip01 = Mathf.Lerp(Grip01, target, blend);
        }

        /// <summary>지금 굽힘을 "손 편 상태"로 기록</summary>
        public void CaptureOpen() => openClosure = RawClosure;

        /// <summary>지금 굽힘을 "꽉 쥔 상태"로 기록</summary>
        public void CaptureSqueeze() => squeezeClosure = Mathf.Max(RawClosure, openClosure + 0.05f);
    }
}
