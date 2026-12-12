using UnityEngine;

/// <summary>
/// 勝敗を決める。今は手の側の勝ち方だけ(ゴールに着く / VRのHPを0にする)。
/// 決まったら時間を止めて結果を出す。もう一度遊ぶときは再生し直す。
/// </summary>
public class MatchJudge : MonoBehaviour
{
    /// <summary>勝敗が決まったか。決まった後は、撃つ・撃たれるなどを受け付けない。</summary>
    public static bool IsOver { get; internal set; }

    Goal goal;
    VRHealth vr; // VRがいないシーンではnull
    string result;

    void Awake()
    {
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
        if (IsOver) return;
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
        Time.timeScale = 0f;
    }

    void OnGUI()
    {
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
    }
}
