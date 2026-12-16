using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WaxAudio;
using WaxBall;

/// <summary>
/// 열려 있는 씬(Dev_WaxBall, Dev_WaxBallQuest 어느 쪽이든)의 공에 소리(WaxBallAudio)를 붙이고 Assets/Audio/WakbbuAudio의 소리 파일을 연결한다.
/// 다시 실행해도 중복되지 않는다. 씬 만들기 메뉴를 다시 돌리면 지워지므로 그때 다시 실행한다.
/// </summary>
public static class WaxBallAudioSceneBuilder
{
    private const string Dir = "Assets/Audio/WakbbuAudio/";

    [MenuItem("WaxBall/Add Sound To Scene")]
    public static void Build()
    {
        var machine = Object.FindObjectOfType<WaxBallStateMachine>();
        if (machine == null)
        {
            EditorUtility.DisplayDialog("Add Sound To Scene", "열려 있는 씬에 WaxBall이 없다.", "OK");
            return;
        }

        var audio = machine.GetComponent<WaxBallAudio>();
        if (audio == null) audio = machine.gameObject.AddComponent<WaxBallAudio>();

        WaxBallDevSceneBuilder.SetRef(audio, "tuning", WaxBallTuningTools.LoadOrCreate());
        WaxBallDevSceneBuilder.SetRef(audio, "stateMachine", machine);

        var serialized = new SerializedObject(audio);
        SetClips(serialized, "pressedClips", "soft_crunch_01", "soft_crunch_02", "press_burst");
        SetClip(serialized, "crackClip", "crack_big");
        SetClip(serialized, "breakClip", "break_burst");
        SetClips(serialized, "crunchClips", "crunch_01", "crunch_02", "crunch_03", "crunch_04", "crunch_05", "crunch_06", "crunch_07", "crunch_08", "crunch_09");
        SetClip(serialized, "rubLoopClip", "rub_loop_soft");
        SetClips(serialized, "squishClips", "squish_01", "squish_02");
        serialized.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(machine.gameObject.scene);
        Selection.activeGameObject = machine.gameObject;
        Debug.Log("공에 WaxBallAudio를 붙이고 소리 파일을 연결했다. 씬을 저장한다. 에디터에서는 M 키로 소리를 켜고 끈다.");
    }

    private static AudioClip Load(string name)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Dir + name + ".wav");
        if (clip == null) Debug.LogWarning(Dir + name + ".wav 를 찾지 못했다.");
        return clip;
    }

    private static void SetClip(SerializedObject serialized, string property, string name)
    {
        serialized.FindProperty(property).objectReferenceValue = Load(name);
    }

    private static void SetClips(SerializedObject serialized, string property, params string[] names)
    {
        var array = serialized.FindProperty(property);
        array.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = Load(names[i]);
    }
}
