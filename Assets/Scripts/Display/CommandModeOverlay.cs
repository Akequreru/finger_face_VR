using UnityEngine;

/// <summary>移動指示モードの画面。ゲーム画面を薄く暗くして、左・前・右の矢印を出す。OnGUIから呼ぶ。</summary>
/// <remarks>遮蔽物がない方向の矢印は、ほとんど見えないくらい薄くする。</remarks>
public static class CommandModeOverlay
{
    static readonly Color Selected = new Color(1f, 0.85f, 0.1f, 1f);
    static readonly Color Idle = new Color(1f, 1f, 1f, 0.6f);

    static readonly Color Unavailable = new Color(1f, 1f, 1f, 0.12f);

    public static void Draw(HandMove move, bool hasLeft, bool hasForward, bool hasRight, bool moving)
    {
        float unit = Screen.height / 10f;
        Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0.05f, 0.15f, 0.4f));

        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(unit * 0.6f),
            fontStyle = FontStyle.Bold,
        };
        Label(new Vector2(Screen.width / 2f, unit * 1.2f), moving ? "移動中" : "移動指示モード", style, moving ? Selected : Color.white);

        var center = new Vector2(Screen.width / 2f, Screen.height * 0.55f);
        Arrow(center + new Vector2(-unit * 3.5f, 0), "←", unit, move == HandMove.Left, hasLeft, "左", style);
        Arrow(center + new Vector2(0, -unit * 0.5f), "↑", unit, move == HandMove.Forward, hasForward, "前", style);
        Arrow(center + new Vector2(unit * 3.5f, 0), "→", unit, move == HandMove.Right, hasRight, "右", style);

        style.fontSize = Mathf.RoundToInt(unit * 0.35f);
        Label(new Vector2(Screen.width / 2f, Screen.height - unit), "手を左・前・右に倒すと、その遮蔽物まで進む / 指さしに変えると移動中も撃てる", style, Color.white);
    }

    /// <summary>矢印の文字と、その下に名前。選ばれている矢印は大きく光る。</summary>
    static void Arrow(Vector2 center, string arrow, float unit, bool selected, bool available, string name, GUIStyle style)
    {
        selected &= available;
        var arrowStyle = new GUIStyle(style) { fontSize = Mathf.RoundToInt(unit * (selected ? 2.8f : 2.2f)) };
        Label(center, arrow, arrowStyle, !available ? Unavailable : selected ? Selected : Idle);
        Label(center + new Vector2(0, unit * 1.9f), available ? name : name + "(なし)", style,
            selected ? Selected : available ? Color.white : Idle);
    }

    static void Label(Vector2 center, string text, GUIStyle style, Color color)
    {
        style.normal.textColor = color;
        GUI.Label(new Rect(center.x - Screen.width / 2f, center.y - style.fontSize, Screen.width, style.fontSize * 2), text, style);
    }

    static void Fill(Rect rect, Color color) =>
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
}
