using UnityEngine;
using WaxHaptics;

namespace Interaction
{
    /// <summary>
    /// WEART SDK 프리팹의 눈에 띄는 것을 정리한다. SDK 쪽 코드는 건드리지 않고 씬에 있는 오브젝트만 만진다.
    /// - 가상 손(WEARTLeftHand / WEARTRightHand, 장갑 모양)은 충돌 판정에 쓰이므로 오브젝트는 두고 렌더러만 끈다.
    /// - 장갑 연결 화면(BleConnectionPanel)은 시작하고 잠시 뒤 눈앞 distance(기본 1m)에 머리 방향(좌우만)으로 똑바로 세운다.
    ///   장갑이 연결되면 화면을 숨기고(Canvas만 끈다), 연결이 끊기면 다시 보여 준다.
    ///   오브젝트를 비활성화하지 않는 이유: SDK가 이 화면의 코루틴과 이벤트 처리를 계속 쓴다.
    /// </summary>
    public class WeArtUiPlacer : MonoBehaviour
    {
        [SerializeField] private WeArtAutoConnect autoConnect;
        [Tooltip("연결 화면을 눈앞 이 거리(m)에 놓는다.")]
        [SerializeField, Min(0.3f)] private float distance = 1f;
        [Tooltip("머리 높이에서 화면 중심까지의 높이 차(m). 음수면 눈높이보다 아래.")]
        [SerializeField] private float heightOffset = -0.05f;
        [Tooltip("시작하고 이 시간(초) 뒤에 한 번 놓는다(머리 추적이 잡힌 뒤).")]
        [SerializeField, Min(0f)] private float placeDelaySeconds = 1.5f;
        [Tooltip("연결 화면 월드 캔버스의 크기 배율. 1이면 SDK 프리팹 크기 그대로.")]
        [SerializeField, Min(0.01f)] private float panelScale = 1f;

        private Transform panel;
        private Canvas[] panelCanvases;
        private float startTime;
        private bool placed;
        private float nextScan;
        private float connectedSince = -1f;
        private bool panelHidden;
        private Renderer[] handRenderers = new Renderer[0];

        private void Start()
        {
            startTime = Time.unscaledTime;
            if (autoConnect == null) autoConnect = FindObjectOfType<WeArtAutoConnect>();
        }

        private void Update()
        {
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 1f;
                Scan();
            }

            if (!placed && panel != null && Time.unscaledTime - startTime >= placeDelaySeconds) PlacePanel();
            UpdatePanelVisibility();
        }

        // 가상 손은 SDK가 켜 둘 수 있어서 1초마다 다시 끈다. 연결 화면은 비활성 상태일 수 있어 비활성 오브젝트도 찾는다.
        private void Scan()
        {
            if (panel == null)
            {
                foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
                {
                    if (t.name != "BleConnectionPanel" || !t.gameObject.scene.IsValid()) continue;
                    panel = t;
                    panelCanvases = t.GetComponentsInChildren<Canvas>(true);
                    break;
                }
            }

            foreach (var r in handRenderers) if (r != null) r.enabled = false;
            if (handRenderers.Length == 0)
            {
                var list = new System.Collections.Generic.List<Renderer>();
                foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
                {
                    if ((t.name == "WEARTLeftHand" || t.name == "WEARTRightHand" || t.name == "Hands") && t.gameObject.scene.IsValid())
                        list.AddRange(t.GetComponentsInChildren<Renderer>(true));
                }
                handRenderers = list.ToArray();
            }
        }

        private void PlacePanel()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();

            panel.position = cam.transform.position + forward * distance + Vector3.up * heightOffset;
            panel.rotation = Quaternion.LookRotation(forward, Vector3.up); // 월드 캔버스는 보는 방향(+z)과 같은 쪽을 향해야 글자가 바로 읽힌다
            panel.localScale *= panelScale;
            placed = true;
        }

        // 연결된 상태가 1초 이어지면 숨기고, 연결이 풀리면 바로 보여 준다.
        private void UpdatePanelVisibility()
        {
            if (panelCanvases == null || autoConnect == null) return;
            bool connected = autoConnect.DebugStatus.StartsWith("Glove: connected");
            if (connected)
            {
                if (connectedSince < 0f) connectedSince = Time.unscaledTime;
            }
            else
            {
                connectedSince = -1f;
            }

            bool hide = connected && Time.unscaledTime - connectedSince >= 1f;
            if (hide == panelHidden) return;
            panelHidden = hide;
            foreach (var canvas in panelCanvases) if (canvas != null) canvas.enabled = !hide;
        }
    }
}
