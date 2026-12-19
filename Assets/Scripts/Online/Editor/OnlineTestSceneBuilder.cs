using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>通信の動作確認用のシーンを作り、ほかのPCで試すためのexeにする。メニュー: Tools/Online</summary>
public static class OnlineTestSceneBuilder
{
    const string ScenePath = GameScenes.OnlineTest;
    const string ExePath = "Builds/OnlineTest/OnlineTest.exe";
    const string ApkPath = "Builds/PhoneVR/finger_face_vr.apk";

    [MenuItem("Tools/Online/Create Online Test Scene")]
    public static void Create()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.08f, 0.1f, 0.15f);
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.gameObject.AddComponent<AudioListener>();
        new GameObject("OnlineTestMenu").AddComponent<OnlineTestMenu>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"Created {ScenePath}");
    }

    [MenuItem("Tools/Online/Build Online Test (Windows)")]
    public static void Build()
    {
        var report = BuildPipeline.BuildPlayer(new[] { GameScenes.Title, GameScenes.Daruma, GameScenes.Gunfight, ScenePath }, ExePath, BuildTarget.StandaloneWindows64, BuildOptions.ShowBuiltPlayer);
        Debug.Log($"{ExePath}: {report.summary.result}");
    }

    /// <summary>だるま役のスマホ(Android)に入れるアプリを作る。終わったら、元のビルド先に戻す。</summary>
    [MenuItem("Tools/Online/Build Phone VR (Android)")]
    public static void BuildPhone()
    {
        var target = EditorUserBuildSettings.activeBuildTarget;
        var report = BuildPipeline.BuildPlayer(new[] { GameScenes.Title, GameScenes.Daruma }, ApkPath, BuildTarget.Android, BuildOptions.ShowBuiltPlayer);
        Debug.Log($"{ApkPath}: {report.summary.result}");
        if (EditorUserBuildSettings.activeBuildTarget != target)
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(target), target);
    }
}
