using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Interaction
{
    /// <summary>
    /// Quest 손가락(양손 검지 끝)으로 월드 공간 캔버스의 버튼과 토글을 콕 눌러서 누르게 한다. EventSystem이나 레이캐스터 없이 동작한다.
    /// 검지 끝이 캔버스 앞쪽(보는 쪽)에서 캔버스 면으로 들어가는 순간 그 자리의 버튼을 한 번 누른 것으로 친다(손가락이 면 뒤로 더 들어가도 다시 누르지 않는다).
    /// 장갑(WEART) 연결 화면처럼 "자동 연결이 안 될 때만" 손으로 누르는 용도다. 캔버스는 씬의 월드 공간 캔버스를 주기적으로 찾는다.
    /// 화면 문자열이 없다.
    /// </summary>
    public class WorldCanvasPoke : MonoBehaviour
    {
        [Tooltip("검지 끝을 읽을 양손의 뼈대. 둘 중 하나만 있어도 된다.")]
        [SerializeField] private OVRSkeleton leftSkeleton;
        [SerializeField] private OVRSkeleton rightSkeleton;
        [Tooltip("검지 끝이 캔버스 앞쪽 이 거리(m) 안에서 면으로 들어가면 누른 것이다.")]
        [SerializeField, Range(0.005f, 0.05f)] private float pressDepth = 0.012f;
        [Tooltip("한 번 누른 버튼을 다시 누를 수 있기까지 걸리는 시간(초).")]
        [SerializeField, Min(0.1f)] private float cooldownSeconds = 0.8f;

        private const float RefreshSeconds = 0.5f;

        private sealed class Tip
        {
            public OVRSkeleton skeleton;
            public Transform bone;
            public int boneCount = -1;
            public bool hasPrevious;
            public Vector3 previous;
        }

        private readonly Tip[] tips = new Tip[2];
        private readonly List<Selectable> selectables = new List<Selectable>();
        private readonly Dictionary<Selectable, float> lastPressTime = new Dictionary<Selectable, float>();
        private float nextRefresh;

        private void Awake()
        {
            tips[0] = new Tip { skeleton = leftSkeleton };
            tips[1] = new Tip { skeleton = rightSkeleton };
        }

        private void Update()
        {
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + RefreshSeconds;
                RefreshSelectables();
            }

            foreach (var tip in tips) UpdateTip(tip);
        }

        // 월드 공간의 최상위 캔버스 아래 눌릴 수 있는 것들(버튼, 토글)을 모은다. 연결 화면에는 장갑이 발견될 때마다 항목이 생긴다.
        private void RefreshSelectables()
        {
            selectables.Clear();
            foreach (var canvas in FindObjectsOfType<Canvas>())
            {
                if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.WorldSpace) continue;
                foreach (var selectable in canvas.GetComponentsInChildren<Selectable>(false))
                {
                    if (selectable is Button || selectable is Toggle) selectables.Add(selectable);
                }
            }
        }

        private void UpdateTip(Tip tip)
        {
            Transform bone = FindIndexTip(tip);
            if (bone == null)
            {
                tip.hasPrevious = false;
                return;
            }

            Vector3 position = bone.position;
            if (tip.hasPrevious)
            {
                foreach (var selectable in selectables)
                {
                    if (selectable == null || !selectable.IsActive() || !selectable.interactable) continue;
                    if (Crossed(selectable, tip.previous, position)) Press(selectable);
                }
            }
            tip.previous = position;
            tip.hasPrevious = true;
        }

        // 이전 프레임에는 캔버스 앞쪽(pressDepth 바깥)에 있었고 지금은 안쪽으로 들어갔으며, 그 자리가 이 버튼 안인가.
        private bool Crossed(Selectable selectable, Vector3 before, Vector3 now)
        {
            var rect = (RectTransform)selectable.transform;
            Transform canvasTransform = selectable.GetComponentInParent<Canvas>().rootCanvas.transform;

            // 캔버스 앞쪽(보는 쪽)은 로컬 -z 방향이다. 앞쪽으로 얼마나 떨어져 있는지를 m로 잰다.
            float scale = Mathf.Abs(canvasTransform.lossyScale.z);
            float distanceBefore = -canvasTransform.InverseTransformPoint(before).z * scale;
            float distanceNow = -canvasTransform.InverseTransformPoint(now).z * scale;
            if (distanceBefore < pressDepth || distanceNow >= pressDepth || distanceNow < -0.05f) return false;

            Vector3 local = rect.InverseTransformPoint(now);
            return rect.rect.Contains(new Vector2(local.x, local.y));
        }

        private void Press(Selectable selectable)
        {
            if (lastPressTime.TryGetValue(selectable, out float last) && Time.unscaledTime - last < cooldownSeconds) return;
            lastPressTime[selectable] = Time.unscaledTime;

            var data = new PointerEventData(EventSystem.current);
            ExecuteEvents.Execute(selectable.gameObject, data, ExecuteEvents.pointerClickHandler);
        }

        // 손 뼈대가 만들어지거나 종류가 바뀌면 검지 끝 뼈를 다시 찾는다.
        private static Transform FindIndexTip(Tip tip)
        {
            var skeleton = tip.skeleton;
            if (skeleton == null || !skeleton.IsInitialized || !skeleton.IsDataValid || skeleton.Bones == null)
            {
                tip.boneCount = -1;
                tip.bone = null;
                return null;
            }

            if (tip.bone != null && skeleton.Bones.Count == tip.boneCount) return tip.bone;
            tip.boneCount = skeleton.Bones.Count;

            var type = skeleton.GetSkeletonType();
            bool openXr = type == OVRSkeleton.SkeletonType.XRHandLeft || type == OVRSkeleton.SkeletonType.XRHandRight;
            var id = openXr ? OVRSkeleton.BoneId.XRHand_IndexTip : OVRSkeleton.BoneId.Hand_IndexTip;
            tip.bone = null;
            foreach (var bone in skeleton.Bones)
            {
                if (bone.Id == id) { tip.bone = bone.Transform; break; }
            }
            return tip.bone;
        }
    }
}
