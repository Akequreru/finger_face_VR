using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>TestStageでEscを押すとタイトルへ戻る。シーンに手を入れずに、読み込まれたときに自分で付く。</summary>
public class StageExit : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (SceneManager.GetActiveScene().path == GameScenes.TestStage)
            new GameObject(nameof(StageExit)).AddComponent<StageExit>();
    }

    void Update()
    {
        if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        GameScenes.Load(GameScenes.Title);
    }

    void OnGUI()
    {
        GUI.Label(new Rect(10, 10, 300, 24), "Esc: タイトルへ");
    }
}
