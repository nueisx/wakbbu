using System.IO;
using Interaction;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using WaxBall;

/// <summary>
/// Quest 실기기용 왁뿌볼 테스트 씬(Dev_WaxBallQuest.unity)을 만든다.
/// 패스스루가 켜진 Dev_QuestBuildTest 씬을 바탕으로 큐브 대신 왁뿌볼을 눈앞 35cm에 둔다.
/// grip은 오른손 컨트롤러 트리거, 리셋은 A 버튼이고, 디버그 텍스트는 공 옆 월드 공간에 작게 띄운다.
/// 맨손 핸드트래킹용으로 양손에 손 뼈대 표시(OVRHandPrefab의 OVRSkeletonRenderer)를 붙이고, 오른손 엄지·검지·중지 끝에 표시 구를 띄운다.
/// 손가락 끝 위치는 QuestHandFingertips 어댑터가 읽는다(접촉점 입력으로의 변환은 아직 없다).
/// 에디터용 Slider 씬(dev_waxball)은 건드리지 않는다.
/// </summary>
public static class WaxBallQuestSceneBuilder
{
    private const string SourceScenePath = "Assets/Scenes/Dev_QuestBuildTest.unity";
    private const string TargetScenePath = "Assets/Scenes/Dev_WaxBallQuest.unity";
    private const string HandPrefabPath = "Packages/com.meta.xr.sdk.core/Prefabs/OVRHandPrefab.prefab";
    private const string MarkerMaterialPath = "Assets/Materials/FingertipMarker.mat";
    private const float MarkerDiameter = 0.012f;
    private const float FilteredMarkerDiameter = 0.007f;

    private const float BallDiameter = 0.07f;
    private const float BallDistance = 0.35f;

    // 디버그 텍스트: 캔버스 한 변 픽셀과 월드 크기(m/픽셀). 500px x 0.0003 = 15cm.
    private const float CanvasScale = 0.0003f;
    private static readonly Vector2 CanvasSize = new Vector2(500f, 660f);
    private const float CanvasOffsetX = 0.12f;

    [MenuItem("WaxBall/Create Quest WaxBall Scene")]
    private static void Create()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // 이미 있으면 같은 파일(GUID 유지)을 다시 열어 오브젝트만 새로 만든다.
        if (!File.Exists(TargetScenePath) && !AssetDatabase.CopyAsset(SourceScenePath, TargetScenePath))
        {
            Debug.LogError(SourceScenePath + " 를 복사하지 못했다. Dev_QuestBuildTest 씬이 있는지 확인한다.");
            return;
        }

        var scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);

        // 큐브와 포스트 프로세싱(Quest 성능)을 지우고, 여러 번 실행해도 중복되지 않게 이전 결과도 지운다.
        foreach (var name in new[] { "Cube", "Global Volume", "WaxBall", "WaxBallDebug", "QuestInput", "FakeFingers", "HandFingertips", "WEART", "WeArtGlove" })
            DestroyAllNamed(name);

        var ball = CreateBall(out WaxBallStateMachine machine, out WaxBallContacts contacts, out WaxBallDamage damage);
        WaxBallTuningTools.AssignToOpenScene();
        CreateInput(machine, contacts);
        CreateFakeFingersInactive(ball.transform, contacts, machine);
        var fingertips = CreateHandTracking(ball.transform, machine, contacts);
        CreateDebugCanvas(ball.transform, machine, damage, fingertips);

        AddToBuildSettings();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = ball;
        Debug.Log("Dev_WaxBallQuest 씬을 만들었다. Build Settings에는 이 씬만 켜져 있다. 장갑(WEART)을 쓰려면 WaxBall > Add WEART To Quest Scene을 이어서 실행한다.");
    }

    private static GameObject CreateBall(out WaxBallStateMachine machine, out WaxBallContacts contacts, out WaxBallDamage damage)
    {
        var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "WaxBall";
        Object.DestroyImmediate(ball.GetComponent<Collider>());
        ball.transform.position = new Vector3(0f, 0f, BallDistance);
        ball.transform.localScale = Vector3.one * BallDiameter;
        ball.GetComponent<Renderer>().sharedMaterial = WaxBallDevSceneBuilder.LoadOrCreateShellMaterial();

        machine = ball.AddComponent<WaxBallStateMachine>();
        var visual = ball.AddComponent<WaxBallShellVisual>();
        contacts = ball.AddComponent<WaxBallContacts>();
        damage = ball.AddComponent<WaxBallDamage>();

        WaxBallDevSceneBuilder.SetRef(visual, "stateMachine", machine);
        WaxBallDevSceneBuilder.SetRef(visual, "damage", damage);
        WaxBallDevSceneBuilder.SetRef(contacts, "stateMachine", machine);
        WaxBallDevSceneBuilder.SetRef(damage, "stateMachine", machine);
        WaxBallDevSceneBuilder.SetRef(damage, "contacts", contacts);
        return ball;
    }

    private static void CreateInput(WaxBallStateMachine machine, WaxBallContacts contacts)
    {
        var input = new GameObject("QuestInput").AddComponent<QuestControllerInput>();
        WaxBallDevSceneBuilder.SetRef(input, "stateMachine", machine);

        // 손 추적 접촉점이 있는 동안은 손이 grip을 넣고(Drive Grip), 없으면 트리거가 grip을 넣는다.
        WaxBallDevSceneBuilder.SetRef(input, "contacts", contacts);
        var contactsSerialized = new SerializedObject(contacts);
        contactsSerialized.FindProperty("driveGrip").boolValue = true;
        contactsSerialized.ApplyModifiedProperties();
    }

    // 가짜 손가락은 꺼 둔다. 켜지 않으면 접촉점 입력이 없어서 공 전체가 깨진다(셰이더가 가장 무거운 경우).
    // 켜면 고정된 세 손가락 자리 주변에서만 깨지는 접촉점 방식을 Quest에서 볼 수 있다.
    private static void CreateFakeFingersInactive(Transform ball, WaxBallContacts contacts, WaxBallStateMachine machine)
    {
        WaxBallDevSceneBuilder.CreateFakeFingers(ball, contacts, machine);
        var fakeFingers = GameObject.Find("FakeFingers");
        if (fakeFingers != null) fakeFingers.SetActive(false);
    }

    // 양손 뼈대 표시와 오른손 손가락 끝 표시. 손 모양(메시)은 끄고 뼈대만 보인다(패스스루의 실제 손과 겹쳐 가리지 않게).
    private static QuestHandFingertips CreateHandTracking(Transform ball, WaxBallStateMachine machine, WaxBallContacts contacts)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HandPrefabPath);
        if (prefab == null)
        {
            Debug.LogError(HandPrefabPath + " 를 찾지 못했다. Meta XR Core SDK가 설치되어 있는지 확인한다.");
            return null;
        }

        var left = AddHand(prefab, "LeftHandAnchor", "LeftHandTracking", OVRHand.Hand.HandLeft);
        var right = AddHand(prefab, "RightHandAnchor", "RightHandTracking", OVRHand.Hand.HandRight);
        if (right == null) return null;

        var root = new GameObject("HandFingertips");
        var tracker = root.AddComponent<QuestHandFingertips>();
        var tuningAsset = WaxBallTuningTools.LoadOrCreate();
        WaxBallDevSceneBuilder.SetRef(tracker, "tuning", tuningAsset);
        SetBothHands(tracker, left, right);

        // 손가락별 굽힘값(Quest 손 관절 굽힘). 나중에 장갑(WEART) 굽힘 입력으로 갈아끼울 수 있다(HandContactAdapter의 curlSource).
        var curlSource = root.AddComponent<QuestFingerCurl>();
        WaxBallDevSceneBuilder.SetRef(curlSource, "tuning", tuningAsset);
        SetBothHands(curlSource, left, right);

        var material = LoadOrCreateMarkerMaterial();
        var serialized = new SerializedObject(tracker);
        var markers = serialized.FindProperty("markers");
        markers.arraySize = WaxBallStateMachine.FingerCount;
        for (int i = 0; i < WaxBallStateMachine.FingerCount; i++)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "Tip" + (WaxFinger)i;
            Object.DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.SetParent(root.transform, false);
            marker.transform.localScale = Vector3.one * MarkerDiameter;
            if (material != null) marker.GetComponent<Renderer>().sharedMaterial = material;
            markers.GetArrayElementAtIndex(i).objectReferenceValue = marker.transform;
        }
        serialized.ApplyModifiedProperties();

        // 필터를 거친 손가락 끝(작은 흰 구)과 CSV 기록 도구. 원본은 위 큰 구, 필터 결과는 이 작은 구다.
        var filtered = root.AddComponent<FilteredFingertips>();
        WaxBallDevSceneBuilder.SetRef(filtered, "tuning", WaxBallTuningTools.LoadOrCreate());
        WaxBallDevSceneBuilder.SetRef(filtered, "source", tracker);
        var filteredSerialized = new SerializedObject(filtered);
        var filteredMarkers = filteredSerialized.FindProperty("markers");
        filteredMarkers.arraySize = WaxBallStateMachine.FingerCount;
        for (int i = 0; i < WaxBallStateMachine.FingerCount; i++)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "FilteredTip" + (WaxFinger)i;
            Object.DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.SetParent(root.transform, false);
            marker.transform.localScale = Vector3.one * FilteredMarkerDiameter;
            if (material != null) marker.GetComponent<Renderer>().sharedMaterial = material;
            filteredMarkers.GetArrayElementAtIndex(i).objectReferenceValue = marker.transform;
        }
        filteredSerialized.ApplyModifiedProperties();

        var recorder = root.AddComponent<FingertipRecorder>();
        WaxBallDevSceneBuilder.SetRef(recorder, "filtered", filtered);
        WaxBallDevSceneBuilder.SetRef(recorder, "hand", tracker);
        WaxBallDevSceneBuilder.SetRef(recorder, "questCurl", curlSource);

        // 공 중심 계산(Follow Hand)과 왼손 엄지-검지 핀치 리셋(진행 원은 왼손 위에 뜬다).
        var tuning = WaxBallTuningTools.LoadOrCreate();
        var estimator = root.AddComponent<BallCenterEstimator>();
        WaxBallDevSceneBuilder.SetRef(estimator, "tuning", tuning);
        WaxBallDevSceneBuilder.SetRef(estimator, "source", filtered);
        WaxBallDevSceneBuilder.SetRef(estimator, "ball", ball);

        var gesture = root.AddComponent<HandPinchGesture>();
        WaxBallDevSceneBuilder.SetRef(gesture, "tuning", tuning);
        if (left != null)
        {
            WaxBallDevSceneBuilder.SetRef(gesture, "leftHand", left.GetComponent<OVRHand>());
            WaxBallDevSceneBuilder.SetRef(gesture, "leftAnchor", left.transform.parent);
        }
        WaxBallDevSceneBuilder.SetRef(gesture, "rightHand", right.GetComponent<OVRHand>());
        WaxBallDevSceneBuilder.SetRef(gesture, "rightAnchor", right.transform.parent);
        var ring = new GameObject("ResetRing").AddComponent<PinchProgressRing>();
        ring.transform.SetParent(root.transform, false);
        WaxBallDevSceneBuilder.SetRef(gesture, "resetRing", ring);
        UnityEditor.Events.UnityEventTools.AddPersistentListener(gesture.OnReset, machine.ResetBall);

        // 침투 세기와 SetContact 연결, 왼손 엄지-중지 핀치 길게 = 캘리브레이션(진행 원은 왼손 위 오른쪽에 뜬다)
        var adapter = root.AddComponent<HandContactAdapter>();
        WaxBallDevSceneBuilder.SetRef(adapter, "tuning", tuning);
        WaxBallDevSceneBuilder.SetRef(adapter, "source", filtered);
        WaxBallDevSceneBuilder.SetRef(adapter, "estimator", estimator);
        WaxBallDevSceneBuilder.SetRef(adapter, "contacts", contacts);
        WaxBallDevSceneBuilder.SetRef(adapter, "curlSource", curlSource);
        WaxBallDevSceneBuilder.SetRef(recorder, "estimator", estimator);
        WaxBallDevSceneBuilder.SetRef(recorder, "adapter", adapter);
        var calibrateRing = new GameObject("CalibrateRing").AddComponent<PinchProgressRing>();
        calibrateRing.transform.SetParent(root.transform, false);
        var ringSerialized = new SerializedObject(calibrateRing);
        ringSerialized.FindProperty("label").stringValue = "Calibrate";
        ringSerialized.FindProperty("color").colorValue = new Color(0.3f, 0.6f, 1f);
        ringSerialized.FindProperty("anchorOffset").vector3Value = new Vector3(0.08f, 0.09f, 0f);
        ringSerialized.ApplyModifiedProperties();
        WaxBallDevSceneBuilder.SetRef(gesture, "calibrateRing", calibrateRing);
        UnityEditor.Events.UnityEventTools.AddPersistentListener(gesture.OnCalibrate, adapter.StartCalibration);

        // 공 위치는 손목 기준으로 따라가게 한다. 캘리브레이션의 "가볍게 쥐기"가 끝날 때와 리셋할 때(estimator가 BallReset을 구독) 지금 쥔 자리를 손목 기준으로 저장한다.
        var estimatorSerialized = new SerializedObject(estimator);
        estimatorSerialized.FindProperty("mode").enumValueIndex = (int)BallCenterEstimator.PlacementMode.WristAnchored;
        estimatorSerialized.ApplyModifiedProperties();
        return tracker;
    }

    // 공을 쥐는 손은 WaxBallTuning의 Ball Hand가 정하므로 양손의 OVRHand / OVRSkeleton을 다 연결한다.
    private static void SetBothHands(Component target, GameObject left, GameObject right)
    {
        if (left != null)
        {
            WaxBallDevSceneBuilder.SetRef(target, "leftHand", left.GetComponent<OVRHand>());
            WaxBallDevSceneBuilder.SetRef(target, "leftSkeleton", left.GetComponent<OVRSkeleton>());
        }
        WaxBallDevSceneBuilder.SetRef(target, "rightHand", right.GetComponent<OVRHand>());
        WaxBallDevSceneBuilder.SetRef(target, "rightSkeleton", right.GetComponent<OVRSkeleton>());
    }

    // 카메라 리그의 손 앵커 아래에 OVRHandPrefab을 넣고 왼손/오른손을 정한다. 다시 실행하면 이전 것을 지우고 새로 넣는다.
    private static GameObject AddHand(GameObject prefab, string anchorName, string handName, OVRHand.Hand handType)
    {
        Transform anchor = null;
        foreach (var t in Object.FindObjectsOfType<Transform>(true))
        {
            // 부모를 지우면 그 자식은 이미 지워진 상태라 null 검사를 먼저 한다.
            if (t != null && t.name == handName) Object.DestroyImmediate(t.gameObject);
        }
        foreach (var t in Object.FindObjectsOfType<Transform>(true))
        {
            if (t.name == anchorName) { anchor = t; break; }
        }
        if (anchor == null)
        {
            Debug.LogError(anchorName + " 를 찾지 못했다. 씬에 카메라 리그(OVRCameraRig)가 있는지 확인한다.");
            return null;
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, anchor);
        instance.name = handName;
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;

        var hand = new SerializedObject(instance.GetComponent<OVRHand>());
        hand.FindProperty("HandType").intValue = (int)handType;
        hand.ApplyModifiedProperties();

        var skeletonRenderer = instance.GetComponent<OVRSkeletonRenderer>();
        if (skeletonRenderer != null) skeletonRenderer.enabled = true;
        var meshRenderer = instance.GetComponent<OVRMeshRenderer>();
        if (meshRenderer != null) meshRenderer.enabled = false;
        var skinned = instance.GetComponent<SkinnedMeshRenderer>();
        if (skinned != null) skinned.enabled = false;
        return instance;
    }

    internal static Material LoadOrCreateMarkerMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(MarkerMaterialPath);
        if (material != null) return material;

        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
        {
            Debug.LogError("Universal Render Pipeline/Unlit 셰이더를 찾지 못했다.");
            return null;
        }

        material = new Material(shader);
        AssetDatabase.CreateAsset(material, MarkerMaterialPath);
        return material;
    }

    private static void CreateDebugCanvas(Transform ball, WaxBallStateMachine machine, WaxBallDamage damage, QuestHandFingertips fingertips)
    {
        var canvasGo = new GameObject("WaxBallDebug", typeof(Canvas));
        canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;

        var canvasRect = (RectTransform)canvasGo.transform;
        canvasRect.sizeDelta = CanvasSize;
        canvasRect.localScale = Vector3.one * CanvasScale;
        canvasRect.position = ball.position + new Vector3(CanvasOffsetX, 0f, 0f);

        // 밝은 방에서도 읽히도록 반투명한 검은 배경을 깐다.
        var background = new GameObject("Background", typeof(Image));
        background.transform.SetParent(canvasRect, false);
        background.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.75f);
        Stretch((RectTransform)background.transform, 0f);

        var labelGo = new GameObject("Label", typeof(TextMeshProUGUI));
        labelGo.transform.SetParent(canvasRect, false);
        var label = labelGo.GetComponent<TextMeshProUGUI>();
        label.fontSize = 30f;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.color = Color.white;
        Stretch((RectTransform)labelGo.transform, 12f);

        canvasGo.AddComponent<FaceHeadset>();

        var debugText = canvasGo.AddComponent<WaxBallStateDebugText>();
        WaxBallDevSceneBuilder.SetRef(debugText, "tuning", WaxBallTuningTools.LoadOrCreate());
        WaxBallDevSceneBuilder.SetRef(debugText, "stateMachine", machine);
        WaxBallDevSceneBuilder.SetRef(debugText, "label", label);
        WaxBallDevSceneBuilder.SetRef(debugText, "damage", damage);
        if (fingertips != null) WaxBallDevSceneBuilder.SetRef(debugText, "fingertips", fingertips);
        var showFps = new SerializedObject(debugText);
        showFps.FindProperty("showFps").boolValue = true;
        showFps.ApplyModifiedProperties();
    }

    // Build Settings에서 이 씬만 켠다(Quest에서 바로 Build And Run 하면 이 씬이 실행된다).
    private static void AddToBuildSettings()
    {
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>();
        foreach (var existing in EditorBuildSettings.scenes)
        {
            if (existing.path == TargetScenePath) continue;
            scenes.Add(new EditorBuildSettingsScene(existing.path, false));
        }
        scenes.Insert(0, new EditorBuildSettingsScene(TargetScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static void Stretch(RectTransform rect, float margin)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(margin, margin);
        rect.offsetMax = new Vector2(-margin, -margin);
    }

    // 꺼져 있는 오브젝트(FakeFingers)도 찾기 위해 비활성 오브젝트까지 검색한다. 씬의 루트 오브젝트만 지운다.
    internal static void DestroyAllNamed(string name)
    {
        foreach (var t in Object.FindObjectsOfType<Transform>(true))
        {
            if (t != null && t.parent == null && t.name == name) Object.DestroyImmediate(t.gameObject);
        }
    }
}
