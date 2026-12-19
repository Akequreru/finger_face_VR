using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 指で撃つか、クリックで選ぶボタンの集まり。位置は画面の左下を(0,0)、右上を(1,1)とする。
/// OnGUIでBeginの後にButtonを並べ、撃たれたらFire、UpdateでRunを呼ぶ。
/// </summary>
public class ShotMenu
{
    readonly List<(Rect area, Action action)> buttons = new List<(Rect, Action)>();
    Action chosen; // 受信や描画の途中でシーンを変えないように、次のRunで実行する

    Vector2? aim;  // 狙っている位置。手が映っていなければnull

    /// <summary>aimは、狙っているボタンの色を変えるのに使う。</summary>
    public void Begin(Vector2? aim)
    {
        buttons.Clear();
        this.aim = aim;
    }

    /// <summary>狙っている(aimed)ボタンは、マウスを乗せたときと同じ色になる。</summary>
    public static GUIStyle ButtonStyle(float fontSize, bool aimed)
    {
        var style = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(Screen.height * fontSize) };
        if (aimed) style.normal = style.hover;
        return style;
    }

    public void Button(Rect area, string text, Action action, float fontSize = 0.05f)
    {
        buttons.Add((area, action));
        var style = ButtonStyle(fontSize, aim.HasValue && area.Contains(aim.Value));
        if (GUI.Button(OnScreen(area), text, style)) chosen = action;
    }

    /// <summary>試合中の画面のHUDと同じ見た目のボタン(HandHud.Button)。</summary>
    public void HudButton(Rect area, string text, Action action, float fontSize)
    {
        buttons.Add((area, action));
        bool aimed = aim.HasValue && area.Contains(aim.Value);
        if (HandHud.Button(OnScreen(area), text, aimed, 0f, Screen.height * fontSize, HandHudSettings.Current)) chosen = action;
    }

    /// <summary>pointのボタンを選ぶ。ボタンがなければfalse。</summary>
    public bool Fire(Vector2 point)
    {
        foreach (var (area, action) in buttons)
        {
            if (!area.Contains(point)) continue;
            chosen = action;
            return true;
        }
        return false;
    }

    public void Run()
    {
        var action = chosen;
        chosen = null;
        action?.Invoke();
    }

    public static void Label(Rect area, string text, float fontSize, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = anchor,
            fontSize = Mathf.RoundToInt(Screen.height * fontSize),
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        GUI.Label(OnScreen(area), text, style);
    }

    /// <summary>画面全体を暗くする。</summary>
    public static void Dim(float alpha) => GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height),
        Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.04f, 0.05f, 0.08f, alpha), 0f, 0f);

    /// <summary>全体の画面のメニューを操作できる人か。2人プレイでは1Pだけ。</summary>
    public static bool CanOperate(PlayerScreen screen) => screen == null || screen.Index == 0;

    /// <summary>操作する人が狙っている位置。2人プレイでも画面全体を狙える。手が映っていなければnull。</summary>
    public static Vector2? Aim()
    {
        foreach (var receiver in UnityEngine.Object.FindObjectsByType<HandAimReceiver>())
            if (receiver.HasHand && CanOperate(receiver.GetComponent<PlayerScreen>())) return receiver.Aim;
        return null;
    }

    /// <summary>その人の画面の中の位置を、全体の画面の中の位置に直す。</summary>
    public static Vector2 ToScreen(PlayerScreen screen, Vector2 point)
    {
        if (screen == null) return point;
        var view = screen.Viewport;
        return new Vector2(view.x + point.x * view.width, view.y + point.y * view.height);
    }

    /// <summary>Beginで渡した位置に、試合中と同じ照準を描く。ボタンを並べた後に呼ぶ。</summary>
    public void DrawAim()
    {
        if (aim.HasValue) HandAimDebugView.DrawReticle(new Vector2(Screen.width, Screen.height), aim.Value);
    }

    static Rect OnScreen(Rect r) => new Rect(r.x * Screen.width, (1f - r.yMax) * Screen.height,
        r.width * Screen.width, r.height * Screen.height);
}
