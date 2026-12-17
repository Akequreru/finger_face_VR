using UnityEngine;

/// <summary>最初の画面。遊ぶモードを、撃つかクリックで選ぶ。</summary>
[RequireComponent(typeof(HandAimReceiver))]
public class TitleMenu : MonoBehaviour
{
    readonly ShotMenu menu = new ShotMenu();
    HandAimReceiver receiver;

    void Awake()
    {
        Time.timeScale = 1f;
        receiver = GetComponent<HandAimReceiver>();
        receiver.Fired += OnFired;
        ConfigMenu.Ensure();
    }

    void OnDestroy() => receiver.Fired -= OnFired;

    void OnFired(Vector2 point)
    {
        if (receiver.IsCalibrating) return;
        if (ConfigMenu.IsOpen) ConfigMenu.Fire(point);
        else menu.Fire(point);
    }

    void Update()
    {
        receiver.KeepPlayers(1); // 2人プレイから戻ってきても、画面全体を1人で狙えるように
        menu.Run();
    }

    void OnGUI()
    {
        GUI.depth = 5; // 照準(HandAimDebugView)より奥
        if (ConfigMenu.IsOpen || receiver.IsCalibrating) return;
        ShotMenu.Label(new Rect(0f, 0.68f, 1f, 0.2f), "モードを選ぶ", 0.1f);
        menu.Begin(ShotMenu.Aim());
        menu.Button(new Rect(0.04f, 0.32f, 0.28f, 0.28f), "ダルマ", () => GameScenes.Load(GameScenes.Daruma), 0.07f);
        menu.Button(new Rect(0.36f, 0.32f, 0.28f, 0.28f), "ガンファイト", () => GameScenes.Load(GameScenes.Gunfight), 0.06f);
        menu.Button(new Rect(0.68f, 0.32f, 0.28f, 0.28f), "ダルマ\n(ステージ)", () => GameScenes.Load(GameScenes.StageDaruma), 0.055f);
        menu.Button(new Rect(0.375f, 0.12f, 0.25f, 0.13f), "設定", ConfigMenu.Open);
        ShotMenu.Label(new Rect(0f, 0.02f, 1f, 0.07f), "指で狙って撃つか、クリックで選ぶ　　C: 照準を合わせ直す", 0.028f);
    }
}
