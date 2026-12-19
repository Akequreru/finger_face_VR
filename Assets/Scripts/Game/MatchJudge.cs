using UnityEngine;

/// <summary>
/// 勝敗を決める。
/// 手の側の勝ち: ゴールに着く / VRのHPを0にする。VRの側の勝ち: 手の側が全員脱落する / 制限時間まで守り切る。
/// 決まったら結果を出す。「もう一度」「タイトルへ」を、撃つかクリックで選ぶ。
/// 手側の端末では、その前に決まった瞬間を画面全体で映し(FinishCinematic。時間はスロー)、時間を止めて、
/// VICTORYかDEFEATを大きく出してから結果を出す。時間切れは映さずにVICTORY・DEFEATから。VRの端末は、すぐに結果を出す。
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
    float resultTime = float.PositiveInfinity; // 結果とボタンを出した時刻。出すまでは無限
    const float ShotDelay = 0.5f; // 結果が出た瞬間の発射で、ボタンを選ばないようにする

    // 勝敗の演出(手側の端末だけ)
    float finishTime;
    FinishCinematic cinematic;
    bool staged;      // 演出をするか(VRの端末ではしない)
    string title;     // VICTORYかDEFEAT。手側の人がいない端末(観戦)では勝った側
    Color titleColor;
    static HandHudSettings S => HandHudSettings.Current;
    float SinceFinish => Time.unscaledTime - finishTime;
    float CinematicSeconds => cinematic != null ? S.finishSeconds : 0f;
    bool InCinematic => staged && SinceFinish < CinematicSeconds;
    bool InResult => !staged || SinceFinish >= CinematicSeconds + S.titleSeconds;

    /// <summary>勝敗の演出か結果を、手側の端末で出しているか。出撃の画面・残機・照準などの表示は、この間は出さない。</summary>
    public static bool HidesOverlays => instance != null && IsOver && instance.staged;
    /// <summary>決まった瞬間を映しているか、VICTORY・DEFEATを出しているところ(結果とボタンはまだ)。左上のメニューも出さない。</summary>
    public static bool IsStaging => HidesOverlays && !instance.InResult;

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
            if (staged && !InCinematic) Time.timeScale = 0f; // 映し終わったら止める
            if (InResult && float.IsPositiveInfinity(resultTime)) resultTime = Time.unscaledTime;
            menu.Run();
            return;
        }
        if (online != null) return;
        if (vr != null && vr.Hp <= 0)
        {
            Finish(HandSide, "VRを倒した！", DarumaShot());
            return;
        }
        var players = FindObjectsByType<DisplayCharacter>();
        foreach (var player in players)
        {
            if (!player.IsAlive) continue;
            started = true;
            if (goal == null || !goal.Contains(player.transform.position)) continue;
            var screen = player.GetComponent<PlayerScreen>();
            Finish(HandSide, players.Length > 1 && screen != null ? $"{screen.Index + 1}Pがゴール！" : "ゴール！",
                new FinishShot(FinishShot.Kind.Goal, player.transform));
            return;
        }
        if (vr == null || !started) return;
        if (AllEliminated())
        {
            Finish(VRSide, "全員脱落", LastEliminatedShot());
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

    /// <summary>倒されただるまを映す。手側から見えるだるまの姿(VRFigure)。</summary>
    public static FinishShot DarumaShot()
    {
        var figure = FindAnyObjectByType<VRFigure>();
        return figure != null ? new FinishShot(FinishShot.Kind.Daruma, figure.transform) : default;
    }

    /// <summary>この端末で最後に脱落した人が飛ばされるのを映す。</summary>
    static FinishShot LastEliminatedShot()
    {
        DisplayLives last = null;
        foreach (var lives in FindObjectsByType<DisplayLives>())
            if (lives.IsEliminated && (last == null || lives.EliminatedTime > last.EliminatedTime)) last = lives;
        return last != null ? new FinishShot(FinishShot.Kind.Eliminated, last.transform) : default;
    }

    /// <summary>勝敗を決めて、結果の画面を出す。shotは、手側の端末で決まった瞬間に映すもの。</summary>
    public void Finish(string winner, string reason, FinishShot shot = default)
    {
        this.winner = winner;
        result = reason;
        IsOver = true;
        finishTime = Time.unscaledTime;
        resultTime = float.PositiveInfinity;
        staged = online == null || !online.IsVR; // VRの端末は今のまま
        if (staged)
        {
            cinematic = FinishCinematic.Play(shot);
            bool handPlayer = online != null ? online.LocalHands > 0 : FindObjectsByType<DisplayCharacter>().Length > 0;
            bool decided = winner == HandSide || winner == VRSide;
            bool won = winner == HandSide;
            title = handPlayer && decided ? (won ? S.victoryText : S.defeatText) : winner;
            titleColor = handPlayer && decided ? (won ? S.victoryColor : S.defeatColor) : Color.white;
        }
        Time.timeScale = cinematic != null ? S.finishSlowMotion : 0f;
    }

    /// <summary>残り時間とだるまのHP。</summary>
    public string Summary => $"{TimeText}　　VRのHP {vr.Hp} / {vr.MaxHp}";

    /// <summary>残り時間。</summary>
    public string TimeText
    {
        get
        {
            int seconds = Mathf.CeilToInt(remaining);
            return $"残り {seconds / 60}:{seconds % 60:00}";
        }
    }
    /// <summary>勝敗と理由。まだ決まっていなければ空。</summary>
    public string ResultText => IsOver ? $"{winner}\n{result}" : "";

    void OnGUI()
    {
        if (ConfigMenu.IsOpen || PhoneVR.IsDevice) return;
        if (staged && IsOver)
        {
            DrawFinish();
            return;
        }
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
            // 手側のHUDが出ていれば、体力はそのバーで分かるので、残り時間だけ
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height * 0.05f), HandHud.ShownCount > 0 ? TimeText : Summary, style);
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

    /// <summary>手側の端末の勝敗の演出: 映している間は上下に黒い帯、止めたらVICTORY・DEFEAT、その後に結果とボタン。</summary>
    void DrawFinish()
    {
        GUI.depth = -10; // ほかの表示より手前
        float w = Screen.width, h = Screen.height, t = SinceFinish;
        if (InCinematic)
        {
            // 黒い帯が上下から入ってくる
            float bar = h * S.finishLetterbox * Mathf.SmoothStep(0f, 1f, t / 0.4f);
            GUI.DrawTexture(new Rect(0, 0, w, bar), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.black, 0f, 0f);
            GUI.DrawTexture(new Rect(0, h - bar, w, bar), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.black, 0f, 0f);
            return;
        }

        float since = t - CinematicSeconds; // 止めてからの秒数
        bool result = InResult;
        float dim = result ? 0.6f : Mathf.Lerp(0f, 0.35f, since / 0.3f);
        GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, dim), 0f, 0f);

        // 大きく出てきて、少し弾んで止まる
        float pop = Mathf.Clamp01(since / 0.35f);
        float scale = since < 0.35f ? Mathf.Lerp(1.8f, 0.95f, 1f - (1f - pop) * (1f - pop)) : Mathf.Lerp(0.95f, 1f, Mathf.Clamp01((since - 0.35f) / 0.15f));
        var color = titleColor;
        color.a *= pop;
        var titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Max(1, Mathf.RoundToInt(h * S.titleSize * (title.Length > 8 ? 0.55f : 1f) * scale)),
            fontStyle = FontStyle.Bold,
            clipping = TextClipping.Overflow,
        };
        var titleRect = new Rect(0, h * 0.27f, w, h * 0.26f);
        OutlinedLabel(titleRect, title, titleStyle, color, Mathf.Max(2f, h * 0.006f));
        if (!result) return;

        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Screen.height / 18, fontStyle = FontStyle.Bold };
        OutlinedLabel(new Rect(0, h * 0.53f, w, h * 0.1f), this.result, style, Color.white, Mathf.Max(1f, h * 0.003f));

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

    /// <summary>黒い縁を付けた文字。</summary>
    static void OutlinedLabel(Rect r, string text, GUIStyle style, Color color, float outline)
    {
        style.normal.textColor = new Color(0f, 0f, 0f, 0.85f * color.a);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.PI / 4f;
            GUI.Label(new Rect(r.x + Mathf.Cos(angle) * outline, r.y + Mathf.Sin(angle) * outline, r.width, r.height), text, style);
        }
        style.normal.textColor = color;
        GUI.Label(r, text, style);
    }
}
