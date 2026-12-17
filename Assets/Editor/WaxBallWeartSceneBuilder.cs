using Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WaxBall;
using WaxHaptics;

/// <summary>
/// 열려 있는 Quest 씬(Dev_WaxBallQuest)에 WEART 장갑 연결을 붙이는 메뉴. "WaxBall/Create Quest WaxBall Scene"으로 씬을 먼저 만든 뒤 실행한다.
/// 다시 실행해도 중복되지 않는다(이전에 넣은 WEART 오브젝트를 지우고 새로 넣는다). Create Quest WaxBall Scene을 다시 실행하면 이 구성도 지워지므로 이 메뉴를 다시 실행한다.
/// 넣는 것:
/// 1. SDK의 WEART.prefab(WeArtController, 연결 화면, 캘리브레이션 화면). SDK 메뉴 "WEART/Add Weart Startup Components"와 같은 프리팹이다.
///    Device Generation은 이 메뉴가 항상 TD로 설정한다.
/// 2. WeArtGlove 오브젝트: 장갑 자동 연결(WeArtAutoConnect), 손가락으로 연결 화면 누르기(WorldCanvasPoke).
/// 3. 공에 햅틱 출력(WaxHapticsPlayer, WaxBallHapticsAdapter).
/// 4. 굽힘 입력 자리: HandContactAdapter의 Glove Curl Source. 팀이 WaxHaptics.WeArtFingerCurl을 만들어 두었으면 자동으로 붙이고, 없으면 비워 둔다(비어 있으면 Quest 굽힘값을 쓴다).
/// 장갑을 끼는 손은 WaxBallTuning의 Ball Hand를 따른다. 캘리브레이션 연결은 아직 하지 않는다.
/// </summary>
public static class WaxBallWeartSceneBuilder
{
    private const string WeartPrefabPath = "Packages/com.weart.sdk/Runtime/Prefabs/WEART.prefab";
    private const string CurlTypeName = "WaxHaptics.WeArtFingerCurl";

    // 공(0, 0, 거리)의 왼쪽에 SDK 프리팹(연결 화면 포함)을 둔다. 프리팹 안의 화면 배치는 Quest에서 보고 맞춘다.
    private static readonly Vector3 WeartOffsetFromBall = new Vector3(-0.35f, 0f, 0f);

    [MenuItem("WaxBall/Add WEART To Quest Scene")]
    public static void Build()
    {
        var machine = Object.FindObjectOfType<WaxBallStateMachine>();
        if (machine == null)
        {
            EditorUtility.DisplayDialog("Add WEART To Quest Scene", "열려 있는 씬에 WaxBall이 없다. 먼저 WaxBall > Create Quest WaxBall Scene으로 씬을 만든다.", "OK");
            return;
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WeartPrefabPath);
        if (prefab == null)
        {
            EditorUtility.DisplayDialog("Add WEART To Quest Scene", WeartPrefabPath + " 를 찾지 못했다. Packages/com.weart.sdk가 있는지 확인한다.", "OK");
            return;
        }

        foreach (var name in new[] { "WEART", "WeArtGlove" })
            WaxBallQuestSceneBuilder.DestroyAllNamed(name);

        var tuning = WaxBallTuningTools.LoadOrCreate();
        var ball = machine.gameObject;

        // 1. SDK 프리팹
        var wear = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        wear.transform.position = ball.transform.position + WeartOffsetFromBall;
        HideVirtualHands(wear);
        SetDeviceGenerationTd(wear);

        // 2. 장갑 연결 보조
        var glove = new GameObject("WeArtGlove");
        var autoConnect = glove.AddComponent<WeArtAutoConnect>();
        WaxBallDevSceneBuilder.SetRef(autoConnect, "tuning", tuning);

        var poke = glove.AddComponent<WorldCanvasPoke>();
        // 어느 손인지는 손 앵커 이름으로 가린다(씬 빌더가 LeftHandAnchor / RightHandAnchor 아래에 손을 넣는다).
        foreach (var skeleton in Object.FindObjectsOfType<OVRSkeleton>(true))
        {
            string path = GetPath(skeleton.transform);
            if (path.Contains("LeftHandAnchor")) WaxBallDevSceneBuilder.SetRef(poke, "leftSkeleton", skeleton);
            else if (path.Contains("RightHandAnchor")) WaxBallDevSceneBuilder.SetRef(poke, "rightSkeleton", skeleton);
        }

        // 3. 햅틱 출력
        var player = ball.GetComponent<WaxHapticsPlayer>();
        if (player == null) player = ball.AddComponent<WaxHapticsPlayer>();
        WaxBallDevSceneBuilder.SetRef(player, "tuning", tuning);

        var haptics = ball.GetComponent<WaxBallHapticsAdapter>();
        if (haptics == null) haptics = ball.AddComponent<WaxBallHapticsAdapter>();
        WaxBallDevSceneBuilder.SetRef(haptics, "stateMachine", machine);

        // 4. 굽힘 입력 자리. 팀의 WeArtFingerCurl이 있으면 붙이고, 없으면 비워 둔다(Quest 굽힘값을 쓴다).
        var adapter = Object.FindObjectOfType<HandContactAdapter>();
        var recorder = Object.FindObjectOfType<FingertipRecorder>();
        var curlType = System.Type.GetType(CurlTypeName + ", Assembly-CSharp");
        string curlMessage = "Glove Curl Source는 비어 있다(Quest 굽힘값 사용). 팀이 WaxHaptics.WeArtFingerCurl을 만들면 이 메뉴를 다시 실행하면 자동으로 붙는다.";
        if (curlType != null && typeof(MonoBehaviour).IsAssignableFrom(curlType))
        {
            var curl = (MonoBehaviour)glove.AddComponent(curlType);
            if (adapter != null) WaxBallDevSceneBuilder.SetRef(adapter, "gloveCurlSource", curl);
            if (recorder != null) WaxBallDevSceneBuilder.SetRef(recorder, "weartCurl", curl);
            curlMessage = "WaxHaptics.WeArtFingerCurl을 WeArtGlove에 붙이고 HandContactAdapter의 Glove Curl Source와 FingertipRecorder의 Weart Curl에 연결했다.";
        }
        else if (adapter != null)
        {
            WaxBallDevSceneBuilder.SetRef(adapter, "gloveCurlSource", null);
        }

        EditorSceneManager.MarkSceneDirty(wear.scene);
        Selection.activeGameObject = glove;
        Debug.Log("WEART를 Quest 씬에 넣었다. 장갑을 끼는 손: " + tuning.ballHand + "(WaxBallTuning의 Ball Hand). "
                  + "Device Generation은 TD로 설정했다. " + curlMessage
                  + " 씬을 저장한 뒤 빌드한다. SDK 프리팹의 화면 배치는 Quest에서 보고 맞춘다.");
    }

    // 이 메뉴는 Device Generation을 항상 TD(0)로 맞춘다(Inspector에서 손으로 바꾸지 않아도 된다).
    private static void SetDeviceGenerationTd(GameObject wear)
    {
        foreach (var behaviour in wear.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour == null || behaviour.GetType().Name != "WeArtController") continue;
            var serialized = new SerializedObject(behaviour);
            var property = serialized.FindProperty("_deviceGeneration");
            if (property == null) continue;
            property.intValue = 0; // DeviceGeneration.TD
            serialized.ApplyModifiedProperties();
            return;
        }
        Debug.LogWarning("WeArtController의 _deviceGeneration을 찾지 못했다. Device Generation을 Inspector에서 TD로 바꾼다.");
    }

    private static string GetPath(Transform t)
    {
        string path = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }

    // SDK 프리팹의 가상 손은 캘리브레이션 때 충돌 판정으로 쓰이므로 오브젝트는 두고 눈에 보이는 것만 끈다.
    private static void HideVirtualHands(GameObject wear)
    {
        var hands = wear.transform.Find("Hands");
        if (hands == null) return;
        foreach (var renderer in hands.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
    }
}
