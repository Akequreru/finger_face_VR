using UnityEngine;

/// <summary>
/// 勝敗を決める。今は手の側の勝ち方だけ(ゴールに着く / VRのHPを0にする)。
/// 決まったら時間を止めて結果を出す。「もう一度」「タイトルへ」を、撃つかクリックで選ぶ。
/// </summary>
public class MatchJudge : MonoBehaviour
{
    /// <summary>勝敗が決まったか。決まった後は、撃つ・撃たれるなどを受け付けない。</summary>
    public static bool IsOver { get; internal set; }

    Goal goal;
    VRHealth vr; // VRがいないシーンではnull
    string result;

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
        Time.timeScale = 1f;
    }

    void Start()
    {
        goal = FindAnyObjectByType<Goal>();
        vr = FindAnyObjectByType<VRHealth>();
    }

    void OnDestroy() => Time.timeScale = 1f;

    void Update()
    {
        if (IsOver)
        {
            menu.Run();
            return;
        }
        if (vr != null && vr.Hp <= 0)
        {
            Finish("VRを倒した！");
            return;
        }
        if (goal == null) return;
        foreach (var player in FindObjectsByType<DisplayCharacter>())
            if (player.IsAlive && goal.Contains(player.transform.position))
            {
                var screen = player.GetComponent<PlayerScreen>();
                Finish(FindObjectsByType<DisplayCharacter>().Length > 1 && screen != null
                    ? $"{screen.Index + 1}Pがゴール！" : "ゴール！");
                return;
            }
    }

    void Finish(string reason)
    {
        result = reason;
        IsOver = true;
        resultTime = Time.unscaledTime;
        Time.timeScale = 0f;
    }

    void OnGUI()
    {
        if (ConfigMenu.IsOpen) return;
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Screen.height / 30,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        if (vr != null)
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height * 0.05f), $"VRのHP {vr.Hp} / {vr.MaxHp}", style);

        if (!IsOver) return;
        GUI.depth = -10; // ほかの表示より手前
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 0f, new Color(0f, 0f, 0f, 0.6f), 0f, 0f);
        style.fontSize = Screen.height / 9;
        GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, Screen.height * 0.2f), "手の側の勝ち", style);
        style.fontSize = Screen.height / 18;
        GUI.Label(new Rect(0, Screen.height * 0.52f, Screen.width, Screen.height * 0.1f), result, style);

        menu.Begin(ShotMenu.Aim());
        menu.Button(new Rect(0.2f, 0.12f, 0.28f, 0.16f), "もう一度", GameScenes.Reload);
        menu.Button(new Rect(0.52f, 0.12f, 0.28f, 0.16f), "タイトルへ", () => GameScenes.Load(GameScenes.Title));
        menu.DrawAim();
    }
}
