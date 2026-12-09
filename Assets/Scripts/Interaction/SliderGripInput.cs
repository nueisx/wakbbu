using UnityEngine;
using UnityEngine.UI;
using WaxBall;

namespace Interaction
{
    /// <summary>
    /// 장비 없는 에디터 테스트용 입력 어댑터. Slider 값을 grip으로 넘기고, R 키로 리셋한다.
    /// </summary>
    public class SliderGripInput : MonoBehaviour
    {
        [SerializeField] private WaxBallStateMachine stateMachine;
        [SerializeField] private Slider gripSlider;
        [SerializeField] private KeyCode resetKey = KeyCode.R;
        [Tooltip("끄면 Slider가 grip을 직접 넣지 않는다. 가짜 손(FakeFingertipSource)이 Slider를 손가락이 누르는 정도로 쓰고, grip은 접촉점 세기에서 나올 때 끈다.")]
        [SerializeField] private bool driveGrip = true;

        private void OnEnable()
        {
            if (driveGrip) gripSlider.onValueChanged.AddListener(stateMachine.SetGrip);
        }

        private void OnDisable()
        {
            gripSlider.onValueChanged.RemoveListener(stateMachine.SetGrip);
        }

        private void Update()
        {
            if (Input.GetKeyDown(resetKey)) ResetAll();
        }

        /// <summary>재생성 버튼과 R 키 공용. 슬라이더도 0으로 되돌린다.</summary>
        public void ResetAll()
        {
            gripSlider.SetValueWithoutNotify(0f);
            stateMachine.ResetBall();
        }
    }
}
