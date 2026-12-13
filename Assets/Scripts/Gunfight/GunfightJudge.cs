using UnityEngine;

/// <summary>
/// ガンファイトモードの試合を進める。先に相手の体力を0にした方の勝ち。
/// 体力の表示、結果、もう一度遊ぶ操作もここで出す。
/// </summary>
public class GunfightJudge : MonoBehaviour
{
    [Tooltip("1P、2Pの順")]
    [SerializeField] Duelist[] players;
    [SerializeField] float dividerWidth = 4f;

    // 「もう一度」のボタンの位置(自分の画面の中。左下を0,0、右上を1,1とする)
    static readonly Rect AgainButton = new Rect(0.25f, 0.3f, 0.5f, 0.15f);
    // タイトルは1Pの画面だけに出す
    static readonly Rect TitleButton = new Rect(0.25f, 0.12f, 0.5f, 0.13f);
    [Tooltip("結果が出てから、この秒数は撃っても「もう一度」にならない(勝った瞬間の発射で進まないように)")]
    [SerializeField] float againDelay = 1.5f;

    string[] results; // 決まるまではnull
    float resultTime;
    bool titleRequested;
    bool restartRequested; // 撃った瞬間ではなく次のUpdateで始め直す(同じ発射で出撃位置まで決まらないように)
    System.Action<Vector2>[] handlers;

    void Awake()
    {
        MatchJudge.IsOver = false;
        Time.timeScale = 1f;
        ConfigMenu.Ensure();
    }

    // どちらかが自分の「もう一度」を撃てば、もう一度
    void OnEnable()
    {
        handlers = new System.Action<Vector2>[players.Length];
        for (int i = 0; i < players.Length; i++)
        {
            bool first = i == 0;
            handlers[i] = point =>
            {
                if (results == null || ConfigMenu.IsOpen || Time.unscaledTime - resultTime < againDelay) return;
                if (AgainButton.Contains(point)) restartRequested = true;
                else if (first && TitleButton.Contains(point)) titleRequested = true;
            };
            players[i].GetComponent<HandAimReceiver>().Fired += handlers[i];
        }
    }

    void OnDisable()
    {
        for (int i = 0; i < players.Length; i++)
            if (players[i] != null) players[i].GetComponent<HandAimReceiver>().Fired -= handlers[i];
    }

    void OnDestroy() => Time.timeScale = 1f;

    void Update()
    {
        if (titleRequested)
        {
            titleRequested = false;
            GameScenes.Load(GameScenes.Title);
            return;
        }
        if (restartRequested) Restart();
        players[0].GetComponent<HandAimReceiver>().KeepPlayers(2);
    }

    // 弾はUpdateで当たるので、同時に倒れた場合も引き分けにできるようLateUpdateで見る
    void LateUpdate()
    {
        if (results != null) return;
        bool down1 = players[0].Hp <= 0, down2 = players[1].Hp <= 0;
        if (!down1 && !down2) return;
        results = down1 && down2 ? new[] { "DRAW", "DRAW" }
            : down1 ? new[] { "LOSE", "WIN" } : new[] { "WIN", "LOSE" };
        MatchJudge.IsOver = true;
        resultTime = Time.unscaledTime;
        Time.timeScale = 0f;
    }

    void Restart()
    {
        restartRequested = false;
        results = null;
        MatchJudge.IsOver = false;
        Time.timeScale = 1f;
        foreach (var bullet in FindObjectsByType<Bullet>()) Destroy(bullet.gameObject);
        foreach (var cover in FindObjectsByType<Cover>(FindObjectsInactive.Include)) cover.Restore();
        foreach (var player in players)
        {
            player.Restore();
            player.GetComponent<DisplaySpawn>().BeginSelection();
        }
    }

    void OnGUI()
    {
        if (ConfigMenu.IsOpen) return;
        // 結果の画面では、手の照準がボタンの上に見えるように奥へ描く
        GUI.depth = results == null ? -5 : 5;
        var label = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Screen.height / 36,
            fontStyle = FontStyle.Bold,
        };
        label.normal.textColor = Color.white;

        float half = Screen.width / 2f, h = Screen.height;
        for (int i = 0; i < 2; i++)
        {
            float left = half * i;
            // 上に相手、下に自分の体力
            DrawHp(new Rect(left + half * 0.25f, h * 0.005f, half * 0.5f, h * 0.03f), players[1 - i], "相手", label);
            DrawHp(new Rect(left + half * 0.25f, h * 0.955f, half * 0.5f, h * 0.03f), players[i], "自分", label);

            // 自分の体力の上に、残り弾
            var me = players[i];
            var ammo = me.IsReloading ? $"リロード中 {Mathf.CeilToInt(me.ReloadRemaining)}"
                : "弾 " + new string('●', me.Ammo) + new string('○', me.MaxAmmo - me.Ammo);
            GUI.Label(new Rect(left, h * 0.905f, half, h * 0.045f), ammo, label);
            if (me.GetComponent<DisplayCharacter>().IsStaggered)
                GUI.Label(new Rect(left, h * 0.3f, half, h * 0.1f), "遮蔽物が壊れた！", label);
        }
        GUI.DrawTexture(new Rect(half - dividerWidth / 2f, 0, dividerWidth, h), Texture2D.whiteTexture);

        if (results == null) return;
        Fill(new Rect(0, 0, Screen.width, h), new Color(0f, 0f, 0f, 0.55f));
        label.fontSize = Screen.height / 7;
        for (int i = 0; i < 2; i++) GUI.Label(new Rect(half * i, h * 0.3f, half, h * 0.2f), results[i], label);
        for (int i = 0; i < 2; i++)
        {
            var receiver = players[i].GetComponent<HandAimReceiver>();
            // クリックでもよい
            if (GUI.Button(InHalf(AgainButton), "もう一度(撃って選ぶ)", Style(AgainButton))) restartRequested = true;
            if (i == 0 && GUI.Button(InHalf(TitleButton), "タイトルへ", Style(TitleButton))) titleRequested = true;
            GUIStyle Style(Rect r) => ShotMenu.ButtonStyle(0.045f, receiver.HasHand && r.Contains(receiver.Aim));
            Rect InHalf(Rect r) => new Rect(half * (i + r.x), (1f - r.yMax) * h, r.width * half, r.height * h);
        }
    }

    static void DrawHp(Rect rect, Duelist player, string name, GUIStyle style)
    {
        float rate = (float)player.Hp / player.MaxHp;
        Fill(rect, new Color(0f, 0f, 0f, 0.6f));
        Fill(new Rect(rect.x, rect.y, rect.width * rate, rect.height),
            rate > 0.3f ? new Color(0.2f, 0.75f, 0.35f) : new Color(0.9f, 0.25f, 0.2f));
        GUI.Label(rect, $"{name} {player.Hp}", style);
    }

    static void Fill(Rect rect, Color color) =>
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
}
