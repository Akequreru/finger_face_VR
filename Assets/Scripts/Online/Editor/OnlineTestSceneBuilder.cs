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

    /// <summary>スマホVRの視界テストを、エディタで再生して見る。ダルマのシーンを開いて、手側なしで始める。</summary>
    [MenuItem("Tools/Online/Phone HUD Test In Editor")]
    public static void PlayHudTest()
    {
        if (EditorApplication.isPlaying) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(GameScenes.Daruma);
        PhoneHudTest.Requested = true;
        EditorApplication.EnterPlaymode();
    }

    [MenuItem("Tools/Online/Build Online Test (Windows)")]
    public static void Build() => BuildWindows(BuildOptions.ShowBuiltPlayer);

    /// <summary>だるま役のスマホ(Android)に入れるアプリを作る。終わったら、元のビルド先に戻す。</summary>
    [MenuItem("Tools/Online/Build Phone VR (Android)")]
    public static void BuildPhone() => BuildAndroid(BuildOptions.ShowBuiltPlayer);

    /// <summary>
    /// PC(Windows)とスマホ(Android)を続けて作り、つながっているスマホにはそのまま入れる(adb)。
    /// コードやシーンを変えた後は、両方を同じ版にそろえるために、これを使う。
    /// </summary>
    [MenuItem("Tools/Online/Build Both And Install Phone")]
    public static void BuildBoth()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        bool windows = BuildWindows(BuildOptions.None);
        bool android = BuildAndroid(BuildOptions.None);
        Debug.Log($"両方のビルド: Windows {(windows ? "成功" : "失敗")}、Android {(android ? "成功" : "失敗")}");
        if (android) InstallPhone();
        if (windows || android) EditorUtility.RevealInFinder("Builds");
    }

    /// <summary>
    /// スマホ(Android)だけを作って、つながっているスマホに入れる。PC側はUnityエディタで再生して遊ぶので、ビルドしない。
    /// </summary>
    [MenuItem("Tools/Online/Build Phone And Install")]
    public static void BuildPhoneAndInstall()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (BuildAndroid(BuildOptions.None)) InstallPhone();
    }

    // このPCで、スマホVRの役を動かすアプリ。エディタ(ホスト)と同時に動かせる
#if UNITY_EDITOR_OSX
    const string PcVrPath = "Builds/PhoneVRonPC/PhoneVR.app";
    const BuildTarget PcVrTarget = BuildTarget.StandaloneOSX;
#else
    const string PcVrPath = "Builds/PhoneVRonPC/PhoneVR.exe";
    const BuildTarget PcVrTarget = BuildTarget.StandaloneWindows64;
#endif

    /// <summary>
    /// スマホVRの役をこのPCのアプリとして作って起動する(-phonevr付き)。
    /// ホストはUnityエディタで再生すればよく、スマホがなくても、ホストとVRを1台で試せる。
    /// </summary>
    [MenuItem("Tools/Online/Build And Launch Phone VR On This PC")]
    public static void BuildAndLaunchOnPc()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (BuildFor(PcVrTarget, PcVrPath, BuildOptions.None, GameScenes.Title, GameScenes.Daruma)) LaunchOnPc();
    }

    /// <summary>作ってあるアプリを、ビルドし直さずに起動する。複数起動もできる。</summary>
    [MenuItem("Tools/Online/Launch Phone VR On This PC")]
    public static void LaunchOnPc()
    {
        var path = System.IO.Path.GetFullPath(PcVrPath);
        if (!System.IO.File.Exists(path) && !System.IO.Directory.Exists(path))
        {
            Debug.LogWarning($"{PcVrPath} がありません。Build And Launch Phone VR On This PC を先に実行してください");
            return;
        }
#if UNITY_EDITOR_OSX
        System.Diagnostics.Process.Start("open", $"-n \"{path}\" --args -phonevr"); // -n: すでに動いていても、もう1つ起動する
#else
        System.Diagnostics.Process.Start(path, "-phonevr");
#endif
    }

    static bool BuildWindows(BuildOptions options) =>
        BuildFor(BuildTarget.StandaloneWindows64, ExePath, options, GameScenes.Title, GameScenes.Daruma, GameScenes.Gunfight, ScenePath);

    static bool BuildAndroid(BuildOptions options) =>
        BuildFor(BuildTarget.Android, ApkPath, options, GameScenes.Title, GameScenes.Daruma); // スマホはタイトルから始める

    /// <summary>
    /// ビルド先をtargetに切り替えてからアプリを作り、元のビルド先に戻す。
    /// URPは、作るアプリではなく今選ばれているビルド先の画質設定を見て、使わないシェーダーを削る。
    /// PCのままAndroidを作ると、スマホで使うシェーダーが消えて、空しか映らなくなる。
    /// </summary>
    static bool BuildFor(BuildTarget target, string path, BuildOptions options, params string[] scenes)
    {
        var before = EditorUserBuildSettings.activeBuildTarget;
        if (before != target && !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(target), target))
        {
            Debug.LogError($"{path}: ビルド先を{target}に切り替えられません。Unity Hubで、このビルド先のモジュールを入れてください");
            return false;
        }
        try
        {
            var report = BuildPipeline.BuildPlayer(scenes, path, target, options);
            Debug.Log($"{path}: {report.summary.result}");
            return report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
        }
        finally
        {
            if (before != target)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(before), before);
        }
    }

    /// <summary>つながっているスマホにAPKを入れる。adbが見つからない・スマホがつながっていないときは、案内を出すだけ。</summary>
    static void InstallPhone()
    {
        var adb = FindAdb();
        if (adb == null)
        {
            Debug.LogWarning($"adbが見つかりません。{ApkPath} を手で入れてください");
            return;
        }
        var start = new System.Diagnostics.ProcessStartInfo(adb, $"install -r \"{System.IO.Path.GetFullPath(ApkPath)}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var process = System.Diagnostics.Process.Start(start);
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode == 0) Debug.Log($"スマホに入れました: {output.Trim()}");
        else Debug.LogWarning($"スマホに入れられませんでした(つながっていますか? 台数は1台ですか?): {output.Trim()}\n{ApkPath} を手で入れてください");
    }

    static string FindAdb()
    {
        string exe = Application.platform == RuntimePlatform.WindowsEditor ? "adb.exe" : "adb";
        var roots = new[]
        {
            EditorPrefs.GetString("AndroidSdkRoot"),
            System.Environment.GetEnvironmentVariable("ANDROID_HOME"),
            System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "Library/Android/sdk"),
        };
        foreach (var root in roots)
        {
            if (string.IsNullOrEmpty(root)) continue;
            var path = System.IO.Path.Combine(root, "platform-tools", exe);
            if (System.IO.File.Exists(path)) return path;
        }
        return null;
    }
}
