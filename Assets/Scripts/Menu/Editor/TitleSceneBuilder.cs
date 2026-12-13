using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// タイトルのシーンを作り、ビルドの一覧に入れる。メニュー: Tools/Title/Create Title Scene
/// </summary>
public static class TitleSceneBuilder
{
    [MenuItem("Tools/Title/Create Title Scene")]
    public static void Create()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camera = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.08f, 0.1f, 0.15f);
        camera.cullingMask = 0;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.gameObject.AddComponent<AudioListener>();

        var title = new GameObject("TitleMenu");
        title.AddComponent<HandAimReceiver>();
        title.AddComponent<HandAimDebugView>(); // 照準の表示とキャリブレーション
        title.AddComponent<TitleMenu>();

        EditorSceneManager.SaveScene(scene, GameScenes.Title);

        // タイトルを最初に開くシーンにする。元からあるシーンは後ろに残す
        var scenes = new List<EditorBuildSettingsScene>();
        foreach (var path in new[] { GameScenes.Title, GameScenes.Daruma, GameScenes.Gunfight })
            scenes.Add(new EditorBuildSettingsScene(path, true));
        scenes.AddRange(EditorBuildSettings.scenes.Where(old => scenes.All(s => s.path != old.path)).ToArray());
        EditorBuildSettings.scenes = scenes.ToArray();
        Debug.Log($"Created {GameScenes.Title}");
    }
}
