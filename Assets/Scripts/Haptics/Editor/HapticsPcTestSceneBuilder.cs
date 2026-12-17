#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WaxHaptics.EditorTools
{
    /// <summary>
    /// PC + WEART Middleware로 장갑 촉감을 바로 느껴 보는 임시 테스트 씬을 만든다 (저장 안 함, 커밋 대상 아님).
    /// WEART 프리팹 + 카메라 + HapticsLab(WaxHapticsPlayer, WaxHapticsTestBench 손 모드).
    /// </summary>
    public static class HapticsPcTestSceneBuilder
    {
        private const string WeartPrefabPath = "Packages/com.weart.sdk/Runtime/Prefabs/WEART.prefab";

        [MenuItem("WaxBall/Haptics/Create PC Haptics Test Scene (unsaved)")]
        public static void Create()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WeartPrefabPath);
            if (prefab == null)
            {
                EditorUtility.DisplayDialog("PC Haptics Test", WeartPrefabPath + " 를 찾지 못했다.", "OK");
                return;
            }
            var weart = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            // 손 모델 표시용 추적 오브젝트는 추적 소스(컨트롤러)가 없으면 에러를 계속 내서 끈다. 촉감과는 무관.
            foreach (var mb in weart.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && (mb.GetType().Name == "WeArtDeviceTrackingObject" || mb.GetType().Name == "WeArtDeviceStatusDisplay")) mb.enabled = false;

            var lab = new GameObject("HapticsLab");
            lab.AddComponent<WaxHapticsPlayer>();
            lab.AddComponent<WaxGripFromGlove>();
            lab.AddComponent<WaxHapticsTestBench>();
            Selection.activeGameObject = lab;
            Debug.Log("[PC Haptics Test] 씬 준비됨. Middleware RUNNING 확인 → Play → L(캘리브레이션) → O/P → 공 주무르기. 이 씬은 저장하지 말 것.");
        }
    }
}
#endif
