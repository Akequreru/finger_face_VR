using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 照準と、キャリブレーションの画面を描く。
/// 自分の画面の右上の「照準合わせ」を、クリックするか2秒狙い続けると、その人だけキャリブレーションを始める。
/// 試合前に出撃位置を選んでいる間(時間がまだ進んでいない)は、ボタンを見出しの下に大きく出し、撃っても始められる。
/// Cキーでキャリブレーションを始める(Escで中止)。2人プレイでは、1キーで1Pだけ、2キーで2Pだけ。
/// Rキーで手の動きの記録を開始・保存。記録中にスペースキーで印を付ける。
/// </summary>
[RequireComponent(typeof(HandAimReceiver))]
public class HandAimDebugView : MonoBehaviour
{
    // 照準の見た目。メニューや結果の画面でも同じものを使う
    const float ReticleSize = 0.25f; // 横線の長さ(画面の高さを1とした比率)
    const float ReticleWidth = 2f;   // 線の太さ(ピクセル)
    static readonly Color ReticleColor = new Color(0f, 1f, 0f, 0.7f); // Aを下げるほど透ける

    HandAimReceiver receiver;
    PlayerScreen screen;
    DisplaySpawn spawn; // 試合の画面にだけある
    Rect area; // この人の画面の範囲

    const float ButtonHoldSeconds = 2f; // 撃ち合いの途中で誤って始まらないように長めにする
    float buttonHeld;                   // 「照準合わせ」を狙い続けている秒数

    // hand_aim.pyのCALIB_SETTLE_SECとCALIB_HOLD_SECに合わせる(輪の動きに使うだけ)
    const float SettleSeconds = 1f, HoldSeconds = 1f;
    (int step, bool recording, bool hasHand) phase; // キャリブレーションの今の段階
    float phaseStart;

    void Awake()
    {
        receiver = GetComponent<HandAimReceiver>();
        screen = GetComponent<PlayerScreen>();
        spawn = GetComponent<DisplaySpawn>();
        character = GetComponent<DisplayCharacter>();
    }
    DisplayCharacter character; // 遮蔽物を壊されて動けない間は、照準を灰色にする(だるまさんがころんだのみ)

    /// <summary>試合前に出撃位置を選んでいるところか。このときはボタンを大きく出す(急がなくてよいので)。</summary>
    bool BeforeMatch => spawn != null && spawn.IsSelecting && !spawn.HasTimeLimit;

    /// <summary>
    /// 撃った点(自分の画面の中の0〜1、左下が原点)が、試合前の大きなボタンなら、キャリブレーションを始めてtrue。
    /// 出撃位置を選ぶ撃ちと重なるので、DisplayHandInputが先に聞く。
    /// </summary>
    public bool FireAtButton(Vector2 viewportPoint)
    {
        if (!BeforeMatch || receiver.IsCalibrating) return false;
        var view = PlayerScreen.AreaOf(screen);
        var point = new Vector2(viewportPoint.x * view.width, (1f - viewportPoint.y) * view.height);
        if (!ButtonArea(view).Contains(point)) return false;
        receiver.StartCalibration();
        return true;
    }

    void Update()
    {
        var now = (receiver.CalibrationStep, receiver.CalibrationRecording, receiver.HasHand);
        if (now != phase) (phase, phaseStart) = (now, Time.unscaledTime);
        if (ConfigMenu.IsOpen)
        {
            buttonHeld = 0f;
            return;
        }
        HoldButton();

        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        var own = screen != null && screen.Index == 1 ? keyboard.digit2Key : keyboard.digit1Key;
        if (keyboard.cKey.wasPressedThisFrame || own.wasPressedThisFrame) receiver.StartCalibration();
        if (keyboard.escapeKey.wasPressedThisFrame) receiver.CancelCalibration();
        if (keyboard.rKey.wasPressedThisFrame) receiver.ToggleRecording();
        if (keyboard.spaceKey.wasPressedThisFrame) receiver.AddMark();
    }

    /// <summary>ボタンの位置(自分の画面の中のピクセル)。ふだんは右上、試合前は見出し(出撃位置を選ぶ)の下の真ん中。</summary>
    Rect ButtonArea(Rect area)
    {
        float h = area.height;
        if (BeforeMatch) return new Rect((area.width - h * 0.6f) / 2f, h * 0.15f, h * 0.6f, h * 0.1f);
        return new Rect(area.width - h * 0.215f, h * 0.015f, h * 0.2f, h * 0.05f); // 左上のメニューと同じ高さと上のすき間
    }

    // キーやマウスに手が届かなくても始められるように、狙い続けるだけでも始める
    void HoldButton()
    {
        var view = PlayerScreen.AreaOf(screen);
        var button = ButtonArea(view);
        var aim = new Vector2(receiver.Aim.x * view.width, (1f - receiver.Aim.y) * view.height);
        // 右上のときは、照準がずれていても届くように、画面の外側も当たりにする
        bool onButton = BeforeMatch ? button.Contains(aim) : aim.x >= button.x && aim.y <= button.yMax;
        bool aimed = receiver.HasHand && !receiver.IsCalibrating && !receiver.IsCommandMode && !receiver.IsHideMode && onButton;
        buttonHeld = aimed ? buttonHeld + Time.unscaledDeltaTime : 0f;
        if (buttonHeld < ButtonHoldSeconds) return;
        buttonHeld = 0f;
        receiver.StartCalibration();
    }

    void OnGUI()
    {
        if (ConfigMenu.IsOpen || MatchJudge.HidesOverlays) return; // 勝敗の演出は画面全体で出す(照準はMatchJudgeが描く)
        GUI.depth = receiver.IsCalibrating ? -8 : 0; // キャリブレーション中は、体力などの表示より手前
        area = PlayerScreen.AreaOf(screen);
        GUI.BeginGroup(area);
        Draw();
        GUI.EndGroup();
    }

    void Draw()
    {
        if (receiver.IsRecording)
        {
            var previous = GUI.color;
            GUI.color = Color.red;
            GUI.Label(new Rect(10, area.height * 0.07f + 40, 400, 20), $"● REC  marks: {receiver.Marks}  [Space] mark  [R] save");
            GUI.color = previous;
        }

        if (receiver.IsCalibrating)
        {
            DrawCalibration();
            return;
        }

        DrawButton();
        // ダルマの結果の画面では、MatchJudgeが画面全体に照準を描く
        if (receiver.HasHand && !receiver.IsCommandMode && !receiver.IsHideMode && !MatchJudge.IsShowingResult)
            DrawReticle(area.size, receiver.Aim,
                character != null && !character.IsDuel && character.IsStaggered ? HandHudSettings.Current.staggerReticle : (Color?)null);
    }

    void DrawButton()
    {
        var button = ButtonArea(area);
        int key = screen != null ? screen.Index + 1 : 1;
        float font = Screen.height * (BeforeMatch ? 0.03f : 0.022f);
        string text = BeforeMatch ? $"照準を合わせる <size={Mathf.RoundToInt(font * 0.75f)}>{key}</size>\n<size={Mathf.RoundToInt(font * 0.6f)}>ずれていたら、撃つか2秒狙う</size>"
            : $"照準合わせ <size={Mathf.RoundToInt(font * 0.75f)}>{key}</size>";
        // 試合中のHUDと同じ見た目。狙い続けている間、下に黄色のバーが伸びる
        if (HandHud.Button(button, text, buttonHeld > 0f, buttonHeld / ButtonHoldSeconds, font, HandHudSettings.Current))
            receiver.StartCalibration();
    }

    /// <summary>
    /// 狙う丸と、今することを大きく出す。
    /// 狙う間は、大きな輪が丸に向かって縮む。縮みきったら黄色になるので、そのまま止める。
    /// </summary>
    void DrawCalibration()
    {
        float h = area.height;
        Fill(new Rect(0, 0, area.width, h), Vector2.zero, new Color(0f, 0f, 0f, 0.8f));

        var target = new Vector2(receiver.CalibrationTarget.x * area.width, (1f - receiver.CalibrationTarget.y) * h);
        float elapsed = Time.unscaledTime - phaseStart;
        bool recording = receiver.CalibrationRecording && receiver.HasHand;
        float radius = h * 0.045f;
        var color = recording ? Color.yellow : receiver.HasHand ? Color.white : Color.red;

        if (recording) // 記録が進むほど、中が黄色で埋まる
            Disc(target, radius * Mathf.Clamp01(elapsed / HoldSeconds), new Color(1f, 0.9f, 0.1f, 0.7f));
        else if (receiver.HasHand)
            Ring(target, Mathf.Lerp(h * 0.22f, radius, elapsed / SettleSeconds), h * 0.004f, color);
        Ring(target, radius, h * 0.007f, color);
        Disc(target, h * 0.008f, Color.red);

        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(h * 0.045f),
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = color;
        string text = !receiver.HasHand ? "手が見えません" : recording ? "そのまま止める！" : "丸の中心を指さす";
        GUI.Label(new Rect(0, h * 0.2f, area.width, h * 0.07f), text, style);
        style.normal.textColor = Color.white;
        style.fontSize = Mathf.RoundToInt(h * 0.026f);
        GUI.Label(new Rect(0, h * 0.74f, area.width, h * 0.05f), $"{receiver.CalibrationStep} / 5 か所目　　[Esc] やめる", style);
    }

    static void Disc(Vector2 center, float radius, Color color) =>
        Fill(new Rect(-radius, -radius, radius * 2f, radius * 2f), center, color, round: true);

    static void Ring(Vector2 center, float radius, float width, Color color) =>
        GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 0f, color, width, radius);

    /// <summary>中心を空けた＋に四角を重ね、真ん中に点を打つ。薄い黒のふちで、明るい背景でも見えるようにする。</summary>
    /// <param name="color">照準の色。nullならふだんの色</param>
    public static void DrawReticle(Vector2 size, Vector2 viewport, Color? color = null)
    {
        var main = color ?? ReticleColor;
        var center = new Vector2(viewport.x * size.x, (1f - viewport.y) * size.y);
        float halfWidth = size.y * ReticleSize * Config.ReticleSize.Rate / 2;    // 横線の端まで
        float halfHeight = halfWidth * 0.68f;               // 縦線の端まで
        float box = halfWidth * 0.43f;                      // 四角の辺まで
        float gap = halfWidth * 0.14f;                      // 中心の空き
        float line = ReticleWidth;

        // 中心からのずれと大きさ
        var parts = new[]
        {
            Bar(-halfWidth, 0, -gap, 0, line), Bar(gap, 0, halfWidth, 0, line),    // 横線
            Bar(0, -halfHeight, 0, -gap, line), Bar(0, gap, 0, halfHeight, line),  // 縦線
            Bar(-box, -box, box, -box, line), Bar(-box, box, box, box, line),      // 四角の上下
            Bar(-box, -box, -box, box, line), Bar(box, -box, box, box, line),      // 四角の左右
        };
        float dot = Mathf.Max(4f, line * 2.5f);
        var dotRect = new Rect(-dot / 2, -dot / 2, dot, dot);

        var edge = new Color(0f, 0f, 0f, main.a * 0.5f);
        foreach (var part in parts) Fill(Grow(part, 1f), center, edge);
        Fill(Grow(dotRect, 1f), center, edge, round: true);
        foreach (var part in parts) Fill(part, center, main);
        Fill(dotRect, center, main, round: true);
    }

    /// <summary>水平か垂直の線を表す四角形。</summary>
    static Rect Bar(float x1, float y1, float x2, float y2, float width) =>
        Rect.MinMaxRect(x1 - width / 2, y1 - width / 2, x2 + width / 2, y2 + width / 2);

    static Rect Grow(Rect r, float by) => Rect.MinMaxRect(r.xMin - by, r.yMin - by, r.xMax + by, r.yMax + by);

    static void Fill(Rect rect, Vector2 center, Color color, bool round = false)
    {
        rect.position += center;
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f,
            round ? rect.width / 2 : 0f);
    }
}
