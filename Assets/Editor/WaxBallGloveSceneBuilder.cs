using Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WaxBall;

/// <summary>
/// 열려 있는 Quest 씬에 장갑 모드(GloveGrip)를 붙이는 메뉴. 순서: Create Quest WaxBall Scene → Add WEART To Quest Scene → Add Glove Grip To Quest Scene.
/// 다시 실행해도 중복되지 않는다(이전에 넣은 "GloveGrip" 오브젝트를 지우고 새로 넣는다). Create Quest WaxBall Scene을 다시 실행하면 이 구성도 지워지므로 이 메뉴를 다시 실행한다.
/// 하는 일: 공 위치를 손목 또는 컨트롤러 기준으로 바꾸고(GloveBallAnchor), 손가락 인식 기반 공 위치·접촉 입력(BallCenterEstimator, HandContactAdapter, HandPinchGesture)을 끈다.
/// 트리거를 grip으로 쓰지 않게 한다(트리거는 위치 맞추기 버튼).
/// </summary>
public static class WaxBallGloveSceneBuilder
{
    private const string RootName = "GloveGrip";

    [MenuItem("WaxBall/Add Glove Grip To Quest Scene")]
    public static void Build()
    {
        var machine = Object.FindObjectOfType<WaxBallStateMachine>();
        if (machine == null)
        {
            EditorUtility.DisplayDialog("Add Glove Grip To Quest Scene", "열려 있는 씬에 WaxBall이 없다. 먼저 WaxBall > Create Quest WaxBall Scene으로 씬을 만든다.", "OK");
            return;
        }

        WaxBallQuestSceneBuilder.DestroyAllNamed(RootName);

        var tuning = WaxBallTuningTools.LoadOrCreate();
        var ball = machine.transform;
        var root = new GameObject(RootName);

        // 1. 공 위치: 손목(Hand, 기본) 또는 컨트롤러(Controller) 기준 — WaxBallTuning의 Glove Anchor Mode
        var anchor = root.AddComponent<GloveBallAnchor>();
        WaxBallDevSceneBuilder.SetRef(anchor, "tuning", tuning);
        WaxBallDevSceneBuilder.SetRef(anchor, "ball", ball);
        var handSource = Object.FindObjectOfType<QuestHandFingertips>(true);
        if (handSource != null) WaxBallDevSceneBuilder.SetRef(anchor, "handSource", handSource);
        else Debug.LogWarning("QuestHandFingertips를 찾지 못했다. Hand 방식 공 위치가 동작하지 않는다.");

        // 2. 쥐기 입력: 장갑 굽힘값만 쓴다. 굽힘 입력(WeArtFingerCurl)은 WeArtGlove 오브젝트에 있다(Add WEART To Quest Scene).
        var contacts = machine.GetComponent<WaxBallContacts>();
        var grip = root.AddComponent<GloveGrip>();
        WaxBallDevSceneBuilder.SetRef(grip, "tuning", tuning);
        WaxBallDevSceneBuilder.SetRef(grip, "contacts", contacts);
        var glove = GameObject.Find("WeArtGlove");
        var curl = glove != null ? glove.GetComponent("WaxHaptics.WeArtFingerCurl") : null;
        if (curl != null) WaxBallDevSceneBuilder.SetRef(grip, "curlSource", curl);
        else Debug.LogWarning("WeArtGlove 오브젝트의 WeArtFingerCurl을 찾지 못했다. 먼저 WaxBall > Add WEART To Quest Scene을 실행한다. GloveGrip의 Curl Source가 비어 있다.");

        // 손가락 인식으로 공 위치와 접촉을 정하던 입력은 끈다(오브젝트는 그대로 두어 기록 도구가 손 상태를 계속 읽는다).
        foreach (var behaviour in new Behaviour[]
                 {
                     Object.FindObjectOfType<BallCenterEstimator>(true),
                     Object.FindObjectOfType<HandContactAdapter>(true),
                     Object.FindObjectOfType<HandPinchGesture>(true)
                 })
        {
            if (behaviour != null) behaviour.enabled = false;
        }

        var input = Object.FindObjectOfType<QuestControllerInput>(true);
        if (input != null)
        {
            var serialized = new SerializedObject(input);
            serialized.FindProperty("triggerDrivesGrip").boolValue = false;
            serialized.ApplyModifiedProperties();
        }

        // 컨트롤러를 묶어 두고 손 추적과 같이 쓰기
        var manager = Object.FindObjectOfType<OVRManager>(true);
        if (manager != null)
        {
            var serialized = new SerializedObject(manager);
            var property = serialized.FindProperty("launchSimultaneousHandsControllersOnStartup");
            if (property != null) property.boolValue = true;
            // Depth API는 Scene 권한이 있어야 동작한다. 시작할 때 권한을 요청한다.
            var scenePermission = serialized.FindProperty("requestScenePermissionOnStartup");
            if (scenePermission != null) scenePermission.boolValue = true;
            serialized.ApplyModifiedProperties();
        }

        // WEART 가상 손 숨기기, 연결 화면을 눈앞 1m에 놓고 연결되면 숨기기
        var placer = root.AddComponent<WeArtUiPlacer>();
        var autoConnect = Object.FindObjectOfType<WaxHaptics.WeArtAutoConnect>(true);
        if (autoConnect != null) WaxBallDevSceneBuilder.SetRef(placer, "autoConnect", autoConnect);
        else Debug.LogWarning("WeArtAutoConnect를 찾지 못했다. 연결되면 연결 화면을 숨기는 기능이 동작하지 않는다.");

        // 디버그 글자 켜기/끄기(옆 그립 + 트리거). 기본은 꺼짐이고 구석에 작은 한 줄만 보인다.
        var overlay = root.AddComponent<DebugOverlay>();
        WaxBallDevSceneBuilder.SetRef(overlay, "tuning", tuning);
        WaxBallDevSceneBuilder.SetRef(overlay, "stateMachine", machine);

        // WEART 캘리브레이션 다시 하기(이미 calibrated여도 처음부터)
        root.AddComponent<WeArtRecalibrate>();

        // 3. 진동 켜기/끄기(오른손 B). 기록은 옆 그립 + B로 옮긴다.
        var toggle = root.AddComponent<WaxHaptics.HapticsToggle>();
        WaxBallDevSceneBuilder.SetRef(toggle, "tuning", tuning);
        var hapticsAdapter = machine.GetComponent<WaxHaptics.WaxBallHapticsAdapter>();
        if (hapticsAdapter != null) WaxBallDevSceneBuilder.SetRef(toggle, "adapter", hapticsAdapter);
        else Debug.LogWarning("공에 WaxBallHapticsAdapter가 없다. 먼저 WaxBall > Add WEART To Quest Scene을 실행한다. 진동 켜기/끄기가 동작하지 않는다.");
        var recorder = Object.FindObjectOfType<FingertipRecorder>(true);
        if (recorder != null)
        {
            var recorderSerialized = new SerializedObject(recorder);
            recorderSerialized.FindProperty("requireGripForButton").boolValue = true;
            // 옆 그립 + B는 Depth 가림 켜기/끄기로 쓴다. CSV 기록은 컨트롤러 버튼으로 시작하지 않는다(Inspector에서 켠다).
            recorderSerialized.FindProperty("startWithButton").boolValue = false;
            recorderSerialized.ApplyModifiedProperties();
        }

        // 4. 손 가림: Depth API(환경 깊이 가림). 손 제거는 끈다. 켜고 끄기는 DepthOcclusion 오브젝트의 Occlusion On.
        var depth = new GameObject("DepthOcclusion");
        depth.transform.SetParent(root.transform, false);
        var depthManager = depth.AddComponent<Meta.XR.EnvironmentDepth.EnvironmentDepthManager>();
        var occlusion = depth.AddComponent<WaxBallDepthOcclusion>();
        WaxBallDevSceneBuilder.SetRef(occlusion, "depthManager", depthManager);
        WaxBallDevSceneBuilder.SetRef(occlusion, "tuning", tuning);

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log("Glove Grip을 Quest 씬에 넣었다. 공 위치 기준은 " + tuning.gloveAnchorMode + "(" + tuning.ballHand + "손)이다. 씬을 저장한 뒤 빌드한다.");
    }
}
