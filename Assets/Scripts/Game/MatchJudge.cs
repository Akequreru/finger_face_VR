using UnityEngine;

/// <summary>
/// 勝敗を決める。
/// 手の側の勝ち: ゴールに着く / VRのHPを0にする。VRの側の勝ち: 手の側が全員脱落する / 制限時間まで守り切る。
/// 決まったら時間を止めて結果を出す。「もう一度」「タイトルへ」を、撃つかクリックで選ぶ。
/// </summary>
public class MatchJudge : MonoBehaviour
{
    /// <summary>勝敗が決まったか。決まった後は、撃つ・撃たれるなどを受け付けない。</summary>
    public static bool IsOver { get; internal set; }

    [Tooltip("制限時間(秒)。最初の1人が場に出てから数える。VRがいないシーンでは使わない")]
    [SerializeField] float timeLimit = 120f;
    float remaining;
    bool started;

    Goal goal;
    VRHealth vr; // VRがいないシーンではnull
    string winner, result;

    static MatchJudge instance;
    /// <summary>ダルマの結果の画面を出しているか。ガンファイトではfalse。</summary>
    public static bool IsShowingResult => instance != null && IsOver;
    readonly ShotMenu menu = new ShotMenu();
    float resultTime;
    const float ShotDelay = 1.5f; // 結果が出た瞬間の発射で、ボタンを選ばないようにする

    /// <summary>結果の画面で撃った。pointは全体の画面の中の位置。</summary>
    public static void Fire(Vector2 point)
    {
        if (instance != null && Time.unscaledTime - instance.resultTime >= ShotDelay) instance.menu.Fire(point);
    }

    void Awake()
    {
        instance = this;
        ConfigMenu.Ensure();
        IsOver = false;
        remaining = timeLimit;
        Time.timeScale = 1f;
    }

    void Start()
    {
        goal = FindAnyObjectByType<Goal>();
        vr = FindAnyObjectByType<VRHealth>();
    }

    void OnDestroy() => Time.timeScale = 1f;

    OnlineMatch online; // オンラインなら、ここでは決めずに、ホストが決めたことを表示する

    public float TimeLimit => timeLimit;
    /// <summary>試合が始まってからの秒数。始まる前は0。オンラインでは、ホストが決めた残り時間から求めるので、全端末でそろう。</summary>
    public float Elapsed => timeLimit - remaining;
    public void BeginOnline(OnlineMatch match) => online = match;

    public void SetTime(float remaining, bool started) => (this.remaining, this.started) = (remaining, started);

    void Update()
    {
        if (IsOver)
        {
            menu.Run();
            return;
        }
        if (online != null) return;
        if (vr != null && vr.Hp <= 0)
        {
            Finish(HandSide, "VRを倒した！");
            return;
        }
        var players = FindObjectsByType<DisplayCharacter>();
        foreach (var player in players)
        {
            if (!player.IsAlive) continue;
            started = true;
            if (goal == null || !goal.Contains(player.transform.position)) continue;
            var screen = player.GetComponent<PlayerScreen>();
            Finish(HandSide, players.Length > 1 && screen != null ? $"{screen.Index + 1}Pがゴール！" : "ゴール！");
            return;
        }
        if (vr == null || !started) return;
        if (AllEliminated())
        {
            Finish(VRSide, "全員脱落");
            return;
        }
        remaining = Mathf.Max(0f, remaining - Time.deltaTime);
        if (remaining <= 0f) Finish(VRSide, "時間切れ");
    }

    public const string HandSide = "手の側の勝ち", VRSide = "だるまの勝ち";

    static bool AllEliminated()
    {
        var lives = FindObjectsByType<DisplayLives>();
        return lives.Length > 0 && System.Array.TrueForAll(lives, l => l.IsEliminated);
    }

    /// <summary>勝敗を決めて、結果の画面を出す。</summary>
    public void Finish(string winner, string reason)
    {
        this.winner = winner;
        result = reason;
        IsOver = true;
        resultTime = Time.unscaledTime;
        Time.timeScale = 0f;
    }

    /// <summary>残り時間とだるまのHP。</summary>
    public string Summary
    {
        get
        {
            int seconds = Mathf.CeilToInt(remaining);
            return $"残り {seconds / 60}:{seconds % 60:00}　　VRのHP {vr.Hp} / {vr.MaxHp}";
        }
    }
    /// <summary>勝敗と理由。まだ決まっていなければ空。</summary>
    public string ResultText => IsOver ? $"{winner}\n{result}" : "";

    void OnGUI()
    {
        if (ConfigMenu.IsOpen || PhoneVR.IsDevice) return;
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Screen.height / 30,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        if (vr != null)
        {
            if (started && Mathf.CeilToInt(remaining) <= 10) style.normal.textColor = new Color(1f, 0.35f, 0.3f); // 残りわずか
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height * 0.05f), Summary, style);
            style.normal.textColor = Color.white;
        }

        if (!IsOver) return;
        GUI.depth = -10; // ほかの表示より手前
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, 0.6f), 0f, 0f);
        style.fontSize = Screen.height / 9;
        GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, Screen.height * 0.2f), winner, style);
        style.fontSize = Screen.height / 18;
        GUI.Label(new Rect(0, Screen.height * 0.52f, Screen.width, Screen.height * 0.1f), result, style);

        menu.Begin(ShotMenu.Aim());
        Rect left = new Rect(0.2f, 0.12f, 0.28f, 0.16f), right = new Rect(0.52f, 0.12f, 0.28f, 0.16f);
        if (online != null) online.DrawResultButtons(menu, left, right);
        else
        {
            menu.Button(left, "もう一度", GameScenes.Reload);
            menu.Button(right, "タイトルへ", () => GameScenes.Load(GameScenes.Title));
        }
        menu.DrawAim();
    }
}
