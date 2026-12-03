using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 손가락별 굽힘값(0~1, 0 = 쫙 편 손, 1 = 꽉 쥔 주먹)을 주는 입력. 단위가 없는 값이라 장비마다 범위가 다르고,
    /// 공을 쥐었을 때 어디까지 가는지는 HandContactAdapter의 캘리브레이션(손 펴기 / 가볍게 쥐기 / 꽉 쥐기)이 맞춘다.
    /// 지금은 Quest 손 관절 굽힘(QuestFingerCurl), 나중에는 WEART의 WeArtThimbleTrackingObject.Closure.Value를 이 모양으로 감싸서 쓴다.
    /// 장비 SDK에 의존하는 구현은 Assets/Scripts/Haptics/에 둔다. 이 인터페이스는 SDK에 의존하지 않는다.
    /// </summary>
    public interface IFingerCurlSource
    {
        /// <summary>손가락 굽힘값(0~1). 값이 없으면 false(추적이 끊김, 장갑 연결 안 됨 등). 신뢰도를 모르는 장비는 highConfidence를 true로 준다.</summary>
        bool TryGetCurl(WaxFinger finger, out float curl, out bool highConfidence);
    }
}
