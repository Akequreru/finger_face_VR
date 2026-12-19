using UnityEngine;

/// <summary>
/// 最初に1人プレイか2人プレイかを選ぶ画面。選んだ人数のキャラを出して、
/// 手の認識(hand_aim.py)にも同じ人数にするよう伝える。
/// ボタンは指で狙って撃つか、クリックで選ぶ。
/// </summary>
public class PlayerCountMenu : MonoBehaviour
{
    [Tooltip("1P、2Pの順。シーンでは非アクティブにしておく")]
    [SerializeField] GameObject[] players;
    [Tooltip("選ぶまでの背景を映すカメラ")]
    [SerializeField] GameObject menuCamera;
    [Tooltip("画面を分けた境目の線の太さ(ピクセル)")]
    [SerializeField] float dividerWidth = 4f;

    int count; // 0ならまだ選んでいない
    bool online; // 部屋に入るときに人数を決めてあるので、ここでは選ばない
    HandAimReceiver receiver; // 1Pの受信役。人数を伝えるのにも使う
    HandAimReceiver menuReceiver; // 選ぶまでの間、1Pの手を受け取る
    readonly ShotMenu menu = new ShotMenu();

    // ボタンの位置(画面の左下を0,0、右上を1,1とする)
    static readonly Rect OneButton = new Rect(0.2f, 0.3f, 0.27f, 0.22f);
    static readonly Rect TwoButton = new Rect(0.53f, 0.3f, 0.27f, 0.22f);
    static readonly Rect ConfigButton = new Rect(0.2f, 0.1f, 0.27f, 0.13f);
    static readonly Rect TitleButton = new Rect(0.53f, 0.1f, 0.27f, 0.13f);

    bool hudTest; // スマホVRの視界テスト。手側はいない

    void Awake()
    {
        hudTest = PhoneHudTest.Requested;
        online = OnlineSession.InMatch || hudTest; // 視界テストでも、人数は選ばず手の受信も始めない
        if (online) return; // VR役では、手の受信を始めない
        menuReceiver = gameObject.AddComponent<HandAimReceiver>();
        menuReceiver.Fired += OnFired;
    }

    void Start()
    {
        if (!online) return;
        if (hudTest)
        {
            PhoneHudTest.Begin(menuCamera);
            return;
        }
        var match = gameObject.AddComponent<OnlineMatch>();
        match.Begin(players, menuCamera);
        if (match.LocalHands > 0) Show(match.LocalHands);
    }

    void OnFired(Vector2 point)
    {
        if (ConfigMenu.IsOpen) ConfigMenu.Fire(point);
        else menu.Fire(point);
    }

    void Choose(int chosen)
    {
        menuReceiver.Fired -= OnFired;
        menuReceiver.enabled = false; // ポートを空けてから、キャラの受信役を出す
        Destroy(menuReceiver);
        Show(chosen);
    }

    void Show(int chosen)
    {
        count = chosen;
        menuCamera.SetActive(false);
        for (int i = 0; i < count; i++)
        {
            players[i].GetComponent<PlayerScreen>().Setup(i, count);
            players[i].SetActive(true);
        }
        receiver = players[0].GetComponent<HandAimReceiver>();
    }

    void Update()
    {
        if (count != 0)
        {
            receiver.KeepPlayers(count);
            return;
        }
        if (online) return;
        menuReceiver.KeepPlayers(1); // 選ぶ画面は、1人で画面全体を狙う
        menu.Run();
    }

    void DrawDividers()
    {
        GUI.depth = -1; // 移動指示の暗い幕などより手前に描く
        for (int i = 1; i < count; i++)
        {
            float x = (float)Screen.width * i / count - dividerWidth / 2f;
            GUI.DrawTexture(new Rect(x, 0, dividerWidth, Screen.height), Texture2D.whiteTexture);
        }
    }

    void OnGUI()
    {
        if (ConfigMenu.IsOpen) return;
        if (count != 0)
        {
            if (!MatchJudge.HidesOverlays) DrawDividers(); // 勝敗の演出は、2人プレイでも画面全体で1つ
            return;
        }
        if (online) return;
        float unit = Screen.height / 10f;
        var title = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(unit * 0.8f),
            fontStyle = FontStyle.Bold,
        };
        title.normal.textColor = Color.white;
        GUI.Label(new Rect(0, unit * 2f, Screen.width, unit * 1.5f), "何人で遊ぶ？", title);

        menu.Begin(ShotMenu.Aim());
        menu.Button(OneButton, "1人", () => Choose(1), 0.06f);
        menu.Button(TwoButton, "2人", () => Choose(2), 0.06f);
        menu.Button(ConfigButton, "設定", ConfigMenu.Open);
        menu.Button(TitleButton, "タイトルへ", () => GameScenes.Load(GameScenes.Title));
        menu.DrawAim();
    }
}
