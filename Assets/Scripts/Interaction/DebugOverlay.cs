using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WaxAudio;
using WaxBall;
using WaxHaptics;

namespace Interaction
{
    /// <summary>
    /// 시연용 디버그 글자 켜기/끄기. 기본은 꺼짐이고, 꺼져 있어도 시야 왼쪽 아래 구석에 작은 한 줄(State, Haptics, Sound, Glove)만 보인다.
    /// 켜고 끄기: 반대 손 컨트롤러의 옆 그립 + 트리거(에디터에서는 D 키). 옆 그립을 누른 채일 때 트리거의 위치 맞추기는 동작하지 않는다.
    /// 자세한 디버그 글자는 Canvas만 끄므로(오브젝트는 켜 둔다) 꺼져 있어도 Crunch 횟수 같은 집계는 이어진다. 화면 문자열은 영어다.
    /// </summary>
    public class DebugOverlay : MonoBehaviour
    {
        [SerializeField] private WaxBallTuning tuning;
        [SerializeField] private WaxBallStateMachine stateMachine;
        [Tooltip("자세한 디버그 글자의 Canvas(WaxBallStateDebugText가 있는 오브젝트). 비워 두면 자동으로 찾는다.")]
        [SerializeField] private Canvas detailCanvas;
        [SerializeField] private WaxBallHapticsAdapter haptics;
        [SerializeField] private WaxBallAudio audioPlayer;
        [SerializeField] private WeArtAutoConnect glove;
        [SerializeField] private GloveConnectionWatch gloveWatch;
        [SerializeField] private bool detailsOn = false;
        [SerializeField] private OVRInput.Button toggleButton = OVRInput.Button.PrimaryIndexTrigger;
        [SerializeField] private OVRInput.Button modifierButton = OVRInput.Button.PrimaryHandTrigger;
        [SerializeField] private KeyCode editorToggleKey = KeyCode.D;
        [Tooltip("작은 한 줄이 놓이는 자리(머리 기준, m). 왼쪽 아래 구석.")]
        [SerializeField] private Vector3 compactOffset = new Vector3(-0.2f, -0.17f, 0.6f);

        private WaxBallTuning Tuning => tuning != null ? tuning : WaxBallTuning.Default;
        private OVRInput.Controller ButtonController => Tuning.ballHand == BallHand.Left ? OVRInput.Controller.RTouch : OVRInput.Controller.LTouch;
        private TextMeshProUGUI compactLabel;
        private Transform compactRoot;

        public bool DetailsOn
        {
            get => detailsOn;
            set { detailsOn = value; ApplyVisibility(); }
        }

        private void Start()
        {
            if (stateMachine == null) stateMachine = FindObjectOfType<WaxBallStateMachine>();
            if (detailCanvas == null)
            {
                var text = FindObjectOfType<WaxBallStateDebugText>();
                if (text != null) detailCanvas = text.GetComponentInParent<Canvas>();
            }
            if (haptics == null) haptics = FindObjectOfType<WaxBallHapticsAdapter>();
            if (audioPlayer == null) audioPlayer = FindObjectOfType<WaxBallAudio>();
            if (glove == null) glove = FindObjectOfType<WeArtAutoConnect>();
            if (gloveWatch == null) gloveWatch = FindObjectOfType<GloveConnectionWatch>();
            BuildCompactLabel();
            ApplyVisibility();
        }

        private void Update()
        {
            if (Input.GetKeyDown(editorToggleKey)
                || (OVRInput.Get(modifierButton, ButtonController) && OVRInput.GetDown(toggleButton, ButtonController)))
                DetailsOn = !detailsOn;

            if (compactLabel != null && compactLabel.transform.parent.gameObject.activeSelf)
            {
                string state = stateMachine != null ? stateMachine.State.ToString() : "-";
                string hap = haptics != null ? (haptics.HapticsOn ? "ON" : "OFF") : "-";
                string snd = audioPlayer != null ? (audioPlayer.SoundOn ? "ON" : "OFF") : "-";
                compactLabel.text = $"State {state} | Haptics {hap} | Sound {snd} | {GloveText()}";
            }
        }

        // WeArtAutoConnect의 첫 줄에서 " | " 앞부분만 쓴다(예: "Glove: connected (Left)").
        private string GloveText()
        {
            if (glove == null) return "Glove: -";
            if (gloveWatch != null && !string.IsNullOrEmpty(gloveWatch.ShortText)) return gloveWatch.ShortText;
            string status = glove.DebugStatus;
            int cut = status.IndexOf(" | ", System.StringComparison.Ordinal);
            return cut > 0 ? status.Substring(0, cut) : status.Split('\n')[0];
        }

        private void ApplyVisibility()
        {
            if (detailCanvas != null) detailCanvas.enabled = detailsOn;
            if (compactRoot != null) compactRoot.gameObject.SetActive(!detailsOn);
        }

        // 머리(Main Camera)에 붙는 작은 월드 캔버스. 글자 뒤에 반투명 검은 배경을 깐다(밝은 배경에서도 읽히게).
        private void BuildCompactLabel()
        {
            var cam = Camera.main;
            if (cam == null) return;

            var go = new GameObject("DebugCompact", typeof(Canvas));
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = compactOffset;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.0004f;
            go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(900f, 44f);
            rect.pivot = new Vector2(0f, 0.5f);

            var bg = new GameObject("Background", typeof(Image));
            bg.transform.SetParent(go.transform, false);
            var bgRect = (RectTransform)bg.transform;
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = bgRect.offsetMax = Vector2.zero;
            bg.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);

            var textGo = new GameObject("Text", typeof(TextMeshProUGUI));
            textGo.transform.SetParent(go.transform, false);
            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(10f, 0f);
            textRect.offsetMax = new Vector2(-10f, 0f);
            compactLabel = textGo.GetComponent<TextMeshProUGUI>();
            compactLabel.fontSize = 26f;
            compactLabel.alignment = TextAlignmentOptions.MidlineLeft;
            compactLabel.enableWordWrapping = false;
            compactLabel.color = Color.white;
            compactRoot = go.transform;
        }
    }
}
