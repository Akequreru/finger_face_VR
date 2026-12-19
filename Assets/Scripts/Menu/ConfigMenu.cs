using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 設定画面。タイトルへ戻るボタンもここにある。各画面の「設定」、左上の「メニュー」、Tabキーで開く。
/// 開いている間は時間が止まる(オンラインでは、ほかの人も止まってしまうので止めない)。2人プレイで撃って選べるのは1Pだけ。
/// </summary>
public class ConfigMenu : MonoBehaviour
{
    static ConfigMenu instance;

    public static bool IsOpen => instance != null && instance.open;

    readonly ShotMenu menu = new ShotMenu();
    bool open;
    float timeScale; // 開く前の時間の速さ
    AudioSource sample;
    bool inTitle;

    /// <summary>このシーンで設定画面を使えるようにする。</summary>
    public static void Ensure()
    {
        if (instance == null) instance = new GameObject("ConfigMenu").AddComponent<ConfigMenu>();
    }

    /// <summary>pointは全体の画面の中の位置。</summary>
    public static void Fire(Vector2 point)
    {
        if (IsOpen) instance.menu.Fire(point);
    }

    /// <summary>試合中に、左上の「メニュー」を撃ったら開く。ボタンに当たっていなければfalse。</summary>
    public static bool FireAtButton(Vector2 point) => instance != null && !instance.open && instance.menu.Fire(point);

    /// <summary>試合中に1Pが狙っている位置(全体の画面の中)。「メニュー」の色を変えるのに使う。</summary>
    public static Vector2? ButtonAim { private get; set; }

    public static void Open()
    {
        Ensure();
        if (!instance.open) instance.Toggle();
    }

    void Awake()
    {
        sample = GunSound.AddSource(gameObject, "gun_fire");
        ButtonAim = null;
        inTitle = FindAnyObjectByType<TitleMenu>() != null;
    }

    void Toggle()
    {
        open = !open;
        if (OnlineSession.InMatch) return;
        if (open) (timeScale, Time.timeScale) = (Time.timeScale, 0f);
        else Time.timeScale = timeScale;
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame) Toggle();
        menu.Run();
    }

    void Change(Config.Setting setting, int direction)
    {
        setting.Change(direction);
        if (setting == Config.Volume) sample.PlayOneShot(sample.clip); // 大きさが分かるように鳴らす
    }

    void OnGUI()
    {
        if (PhoneVR.IsDevice) return; // スマホVRには出さない
        GUI.depth = -20; // どの表示よりも手前
        menu.Begin(open ? ShotMenu.Aim() : ButtonAim);
        if (!open)
        {
            if (!inTitle && !MatchJudge.IsStaging) menu.HudButton(new Rect(0.008f, 0.935f, 0.11f, 0.05f),
                $"メニュー <size={Mathf.RoundToInt(Screen.height * 0.016f)}>Tab</size>", Toggle, 0.022f);
            return;
        }
        ShotMenu.Dim(0.93f);
        ShotMenu.Label(new Rect(0f, 0.87f, 1f, 0.12f), "設定", 0.07f);

        float y = 0.76f;
        foreach (var setting in Config.All)
        {
            ShotMenu.Label(new Rect(0.1f, y, 0.36f, 0.1f), setting.Label, 0.045f, TextAnchor.MiddleLeft);
            menu.Button(new Rect(0.48f, y, 0.12f, 0.1f), "−", () => Change(setting, -1));
            ShotMenu.Label(new Rect(0.6f, y, 0.16f, 0.1f), $"{setting.Percent}%", 0.045f);
            menu.Button(new Rect(0.76f, y, 0.12f, 0.1f), "＋", () => Change(setting, 1));
            y -= 0.12f;
        }
        if (HandSpeaker.DeviceName != null && !OnlineSession.InMatch)
        {
            ShotMenu.Label(new Rect(0.1f, y, 0.36f, 0.1f), "手側のスピーカー(ダルマ)", 0.035f, TextAnchor.MiddleLeft);
            ShotMenu.Label(new Rect(0.44f, y, 0.31f, 0.1f), HandSpeaker.DeviceName, 0.025f);
            menu.Button(new Rect(0.76f, y, 0.12f, 0.1f), "変更", HandSpeaker.Next, 0.04f);
        }

        menu.Button(new Rect(0.1f, 0.06f, 0.24f, 0.12f), "元に戻す", () =>
        {
            foreach (var setting in Config.All) setting.Reset();
        }, 0.04f);
        if (OnlineSession.InMatch) menu.Button(new Rect(0.37f, 0.06f, 0.24f, 0.12f), "部屋を出る", OnlineSession.Leave, 0.04f);
        else if (!inTitle) menu.Button(new Rect(0.37f, 0.06f, 0.24f, 0.12f), "タイトルへ", () => GameScenes.Load(GameScenes.Title), 0.04f);
        menu.Button(new Rect(0.64f, 0.06f, 0.24f, 0.12f), "閉じる", Toggle, 0.04f);
        menu.DrawAim();
    }
}
