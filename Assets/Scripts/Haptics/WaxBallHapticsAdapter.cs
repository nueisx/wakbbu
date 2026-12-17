// 팀 상태 머신(WaxBall) 이벤트를 WaxHapticsPlayer로 연결한다. WEART SDK 호출은 WaxHapticsPlayer 안에만 있다.
using UnityEngine;
using WaxBall;

namespace WaxHaptics
{
    [RequireComponent(typeof(WaxHapticsPlayer))]
    public class WaxBallHapticsAdapter : MonoBehaviour
    {
        [SerializeField] private WaxBallStateMachine stateMachine;
        [Tooltip("다 섞인 뒤(Mixed) 말랑한 진동을 계속 켤지. Mixed에서는 Crunched가 오지 않으므로 이걸 켜야 5단계 촉감이 남는다.")]
        [SerializeField] private bool mixFeel = false;

        private WaxHapticsPlayer _player;
        private bool _hapticsOn = true;

        /// <summary>진동 출력 켜기/끄기(시연 때 진동 있을 때와 없을 때를 비교하려고). 끄는 순간 진행 중인 진동도 멈춘다.</summary>
        public bool HapticsOn
        {
            get => _hapticsOn;
            set
            {
                if (_hapticsOn == value) return;
                _hapticsOn = value;
                if (!value && _player != null) _player.StopAll();
            }
        }

        private void Awake() => _player = GetComponent<WaxHapticsPlayer>();

        private void OnEnable()
        {
            stateMachine.StateChanged += OnStateChanged;
            stateMachine.Crunched += OnCrunched;
        }

        private void OnDisable()
        {
            stateMachine.StateChanged -= OnStateChanged;
            stateMachine.Crunched -= OnCrunched;
        }

        private void OnStateChanged(WaxBallState prev, WaxBallState next)
        {
            if (!_hapticsOn) return;
            switch (next)
            {
                case WaxBallState.Cracked when prev < WaxBallState.Cracked:
                    _player.PlayCrack();            // 소리 "딱"·균열 화면과 같은 순간
                    break;
                case WaxBallState.Broken:
                    _player.PlayBreak();            // 저항 해제 + 파삭
                    break;
                case WaxBallState.Mixed:
                    if (mixFeel) _player.SetMix(true);
                    break;
                case WaxBallState.Idle when prev >= WaxBallState.Cracked:
                    _player.StopAll();              // 리셋(재생성)
                    break;
            }
        }

        private void OnCrunched(WaxFinger finger, float strength)
        {
            if (!_hapticsOn) return;
            _player.PlayCrunch(ToHaptic(finger), strength);
        }

        private void Update()
        {
            if (!_hapticsOn) return;
            // 1~3) 깨지기 전(Idle/Pressed/Cracked): 쥐면 바로 딱딱한 껍질 저항, Broken 기준에서 파삭(StateChanged)
            if (stateMachine.State <= WaxBallState.Cracked)
                _player.SetHold(stateMachine.State >= WaxBallState.Pressed, stateMachine.State == WaxBallState.Cracked); // 화면·소리와 같은 상태 기준
            // 4~5) 깨진 뒤: 섞임 진행도에 따라 주무를 때 진동이 굵은 바삭 → 잘게 → 말랑으로 바뀐다(Crunched에서 재생)
            else
                _player.SetMixProgress(stateMachine.MixProgress);
        }

        private static HapticFinger ToHaptic(WaxFinger f) => f switch
        {
            WaxFinger.Thumb => HapticFinger.Thumb,
            WaxFinger.Index => HapticFinger.Index,
            _ => HapticFinger.Middle,
        };
    }
}
