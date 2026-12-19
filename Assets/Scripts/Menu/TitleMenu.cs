using System;
using UnityEngine;

/// <summary>
/// 最初の画面。撃つかクリックで選ぶ。
/// ローカル対戦かネット対戦 → ダルマかガンファイト → (ネット対戦なら)部屋を立てるか入る、の順に進む。
/// ダルマはローカル対戦でも、スマホVRがつながるのを待ってから始める。
/// スマホVRでは、この画面の代わりに見つめて選ぶ画面(PhoneTitleMenu)を出す。
/// </summary>
[RequireComponent(typeof(HandAimReceiver))]
public class TitleMenu : MonoBehaviour
{
    [Header("スマホVR")]
    [Tooltip("ボタンを何秒見つめたら決定するか")]
    [SerializeField] float gazeSeconds = 3f;

    enum Page { Top, Mode, NetRole, Host, Join }

    // 試合から戻ってきたときに、続きの画面を出す
    static Page page;
    static bool online;
    static OnlineMode mode;

    readonly ShotMenu menu = new ShotMenu();
    HandAimReceiver receiver;
    NetPlayMenu net;

    void Awake()
    {
        Time.timeScale = 1f;
        receiver = GetComponent<HandAimReceiver>();
        if (PhoneVR.IsDevice)
        {
            receiver.enabled = false;
            if (TryGetComponent<HandAimDebugView>(out var view)) view.enabled = false;
            PhoneTitleMenu.Begin(gazeSeconds);
            enabled = false;
            return;
        }
        receiver.Fired += OnFired;
        ConfigMenu.Ensure();
        // 部屋の画面のまま試合に入っていたら、部屋を立てるか入るかの画面に戻す
        if (page == Page.Host || page == Page.Join) page = online ? Page.NetRole : Page.Mode;
        else if (!online) page = Page.Top;
        net = new NetPlayMenu(menu);
    }

    void OnDestroy()
    {
        if (receiver != null) receiver.Fired -= OnFired;
        net?.Dispose();
    }

    void OnFired(Vector2 point)
    {
        if (receiver.IsCalibrating) return;
        if (ConfigMenu.IsOpen) ConfigMenu.Fire(point);
        else menu.Fire(point);
    }

    void Update()
    {
        receiver.KeepPlayers(1); // 2人プレイから戻ってきても、画面全体を1人で狙えるように
        net.Update();
        menu.Run();
    }

    void Go(Page next) => page = next;

    void OnGUI()
    {
        GUI.depth = 5; // 照準(HandAimDebugView)より奥
        if (ConfigMenu.IsOpen || receiver.IsCalibrating) return;
        menu.Begin(ShotMenu.Aim());
        switch (page)
        {
            case Page.Top:
                ShotMenu.Label(new Rect(0f, 0.72f, 1f, 0.2f), "finger face VR", 0.1f);
                Column(0.62f,
                    ("ローカル対戦", () => { online = false; Go(Page.Mode); }),
                    ("ネット対戦", () => { online = true; Go(Page.Mode); }),
                    ("設定", ConfigMenu.Open),
                    ("ゲームを終わる", Quit));
                break;
            case Page.Mode:
                ShotMenu.Label(new Rect(0f, 0.72f, 1f, 0.2f), online ? "ネット対戦: モードを選ぶ" : "ローカル対戦: モードを選ぶ", 0.08f);
                menu.Button(new Rect(0.12f, 0.34f, 0.35f, 0.28f), "ダルマ", () => ChooseMode(OnlineMode.Daruma), 0.07f);
                menu.Button(new Rect(0.53f, 0.34f, 0.35f, 0.28f), "ガンファイト", () => ChooseMode(OnlineMode.Gunfight), 0.07f);
                BackButton(Page.Top);
                break;
            case Page.NetRole:
                ShotMenu.Label(new Rect(0f, 0.72f, 1f, 0.2f), $"ネット対戦({ModeName(mode)})", 0.08f);
                menu.Button(new Rect(0.12f, 0.34f, 0.35f, 0.28f), "部屋を立てる", () => { net.BeginHost(mode); Go(Page.Host); }, 0.06f);
                menu.Button(new Rect(0.53f, 0.34f, 0.35f, 0.28f), "部屋に入る", () => { net.BeginJoin(mode); Go(Page.Join); }, 0.06f);
                BackButton(Page.Mode);
                break;
            case Page.Host:
            case Page.Join:
                if (!net.Draw()) page = online ? Page.NetRole : Page.Mode; // 「戻る」か「部屋を閉じる」
                break;
        }
        ShotMenu.Label(new Rect(0f, 0.01f, 1f, 0.06f), "指で狙って撃つか、クリックで選ぶ　　C: 照準を合わせ直す", 0.026f);
        menu.DrawAim();
    }

    void ChooseMode(OnlineMode chosen)
    {
        mode = chosen;
        if (online) Go(Page.NetRole);
        else if (chosen == OnlineMode.Daruma)
        {
            net.BeginLocal(); // ダルマはスマホVRとつないで遊ぶ
            Go(Page.Host);
        }
        else GameScenes.Load(GameScenes.Gunfight);
    }

    void BackButton(Page to) => menu.Button(new Rect(0.375f, 0.12f, 0.25f, 0.12f), "戻る", () => Go(to));

    /// <summary>ボタンを上から縦に並べる。topは一番上のボタンの上端。</summary>
    void Column(float top, params (string text, Action action)[] buttons)
    {
        const float height = 0.11f, gap = 0.025f;
        for (int i = 0; i < buttons.Length; i++)
            menu.Button(new Rect(0.33f, top - height - i * (height + gap), 0.34f, height), buttons[i].text, buttons[i].action);
    }

    public static string ModeName(OnlineMode mode) => mode == OnlineMode.Gunfight ? "ガンファイト" : "ダルマ";

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
