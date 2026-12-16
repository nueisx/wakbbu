namespace Interaction
{
    /// <summary>디버그 텍스트에 한 줄(또는 몇 줄)을 더 보여 주고 싶은 컴포넌트가 구현한다(장갑 연결 상태 등). WaxBallStateDebugText가 씬에서 찾아서 보여 준다.</summary>
    public interface IDebugStatus
    {
        string DebugStatus { get; }

        /// <summary>true이면 디버그 텍스트 맨 위에 보여 준다(장갑 연결 상태처럼 먼저 봐야 하는 줄).</summary>
        bool ShowAtTop => false;
    }
}
