using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>シーンの行き来。</summary>
public static class GameScenes
{
    public const string Title = "Assets/Scenes/Title.unity";
    public const string Daruma = "Assets/Scenes/Test/ConnectTest.unity";
    public const string Gunfight = "Assets/Scenes/Test/GunfightTest.unity";
    public const string TestStage = "Assets/Scenes/Stages/TestStage.unity";
    /// <summary>TestStageでダルマを遊ぶシーン。Tools/Connect/Create TestStage Daruma Sceneで作る。</summary>
    public const string StageDaruma = "Assets/Scenes/Stages/TestStageDaruma.unity";
    public const string OnlineTest = "Assets/Scenes/Test/OnlineTest.unity";

    public static void Load(string path)
    {
        // 次のシーンの受信役が同じポートを開けるように、先に閉じる
        foreach (var receiver in Object.FindObjectsByType<HandAimReceiver>()) receiver.enabled = false;
        Time.timeScale = 1f;
#if UNITY_EDITOR
        // エディタでは、ビルドの一覧に入っていないシーンも開ける
        UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
#else
        SceneManager.LoadScene(path);
#endif
    }

    /// <summary>今のシーンを最初からやり直す。</summary>
    public static void Reload() => Load(SceneManager.GetActiveScene().path);
}
