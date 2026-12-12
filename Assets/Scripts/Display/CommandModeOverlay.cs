using UnityEngine;

/// <summary>移動指示モードの画面。ゲーム画面を薄く暗くして、左・前・右の矢印を出す。OnGUIから呼ぶ。</summary>
public static class CommandModeOverlay
{
    static readonly Color Selected = new Color(1f, 0.85f, 0.1f, 1f);
    static readonly Color Idle = new Color(1f, 1f, 1f, 0.6f);

    /// <summary>sizeは使える範囲の大きさ。呼ぶ側がGUI.BeginGroupで範囲を決めておく。</summary>
    public static void Draw(HandMove move, bool moving, Vector2 size, bool duel)
    {
        float unit = size.y / 10f;
        Fill(new Rect(0, 0, size.x, size.y), new Color(0f, 0.05f, 0.15f, 0.4f));

        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(unit * 0.6f),
            fontStyle = FontStyle.Bold,
        };
        Label(new Vector2(size.x / 2f, unit * 1.2f), moving ? "移動中" : "移動指示モード", style, moving ? Selected : Color.white, size.x);

        var center = new Vector2(size.x / 2f, size.y * 0.55f);
        float spread = Mathf.Min(unit * 3.5f, size.x * 0.35f);
        Arrow(center + new Vector2(-spread, 0), "←", unit, move == HandMove.Left, "左", style, size.x);
        Arrow(center + new Vector2(0, -unit * 0.5f), "↑", unit, move == HandMove.Forward, "前", style, size.x);
        Arrow(center + new Vector2(spread, 0), "→", unit, move == HandMove.Right, "右", style, size.x);

        style.fontSize = Mathf.RoundToInt(unit * 0.35f);
        if (duel) Arrow(center + new Vector2(0, unit * 2.2f), "↓", unit * 0.7f, move == HandMove.Back, "後ろ(手の甲)", style, size.x);

        style.wordWrap = true;
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(0, size.y - unit * 1.8f, size.x, unit * 1.6f),
            duel ? "手を倒すと、隣の遮蔽物まで走る / 手の甲を見せると後ろへ\nグーでしゃがむ / 走っている間は撃てない"
                : "手を左・前・右に倒すと、その方向へ進み続ける\nグーで止まって隠れる / 指さしで移動中も撃てる", style);
    }

    /// <summary>矢印の文字と、その下に名前。選ばれている矢印は大きく光る。</summary>
    static void Arrow(Vector2 center, string arrow, float unit, bool selected, string name, GUIStyle style, float width)
    {
        var arrowStyle = new GUIStyle(style) { fontSize = Mathf.RoundToInt(unit * (selected ? 2.8f : 2.2f)) };
        Label(center, arrow, arrowStyle, selected ? Selected : Idle, width);
        Label(center + new Vector2(0, unit * 1.9f), name, style, selected ? Selected : Color.white, width);
    }

    static void Label(Vector2 center, string text, GUIStyle style, Color color, float width)
    {
        style.normal.textColor = color;
        GUI.Label(new Rect(center.x - width / 2f, center.y - style.fontSize, width, style.fontSize * 2), text, style);
    }

    static void Fill(Rect rect, Color color) =>
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
}
