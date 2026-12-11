using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 動作確認用。照準を画面に描く。
/// Cキーでキャリブレーションを始める(Escで中止)。2人プレイでは、1キーで1Pだけ、2キーで2Pだけ。
/// Rキーで手の動きの記録を開始・保存。記録中にスペースキーで印を付ける。
/// </summary>
[RequireComponent(typeof(HandAimReceiver))]
public class HandAimDebugView : MonoBehaviour
{
    [Tooltip("照準の大きさ(横線の長さ。画面の高さを1とした比率)")]
    [SerializeField] float reticleSize = 0.25f;
    [Tooltip("照準の線の太さ(ピクセル)")]
    [SerializeField] float reticleWidth = 2f;
    [Tooltip("照準の色。A(アルファ)を下げるほど透ける")]
    [SerializeField] Color reticleColor = new Color(0f, 1f, 0f, 0.7f);

    HandAimReceiver receiver;
    PlayerScreen screen;
    Rect area; // この人の画面の範囲
    int shots;

    void Awake()
    {
        receiver = GetComponent<HandAimReceiver>();
        screen = GetComponent<PlayerScreen>();
    }
    void OnEnable() => receiver.Fired += OnFired;
    void OnDisable() => receiver.Fired -= OnFired;

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        var own = screen != null && screen.Index == 1 ? keyboard.digit2Key : keyboard.digit1Key;
        if (keyboard.cKey.wasPressedThisFrame || own.wasPressedThisFrame) receiver.StartCalibration();
        if (keyboard.escapeKey.wasPressedThisFrame) receiver.CancelCalibration();
        if (keyboard.rKey.wasPressedThisFrame) receiver.ToggleRecording();
        if (keyboard.spaceKey.wasPressedThisFrame) receiver.AddMark();
    }

    void OnFired(Vector2 point)
    {
        shots++;
        Debug.Log($"Fire at {point}");
    }

    void OnGUI()
    {
        area = PlayerScreen.AreaOf(screen);
        GUI.BeginGroup(area);
        Draw();
        GUI.EndGroup();
    }

    void Draw()
    {
        GUI.Label(new Rect(10, 10, 400, 20), $"hand: {receiver.HasHand}  shots: {shots}  [C] calibrate  [R] record");
        if (receiver.IsRecording)
        {
            var previous = GUI.color;
            GUI.color = Color.red;
            GUI.Label(new Rect(10, 50, 400, 20), $"● REC  marks: {receiver.Marks}  [Space] mark  [R] save");
            GUI.color = previous;
        }

        if (receiver.IsCalibrating)
        {
            // 灰色の間に丸を狙い、黄色になったらそのまま止める
            var color = receiver.CalibrationRecording ? Color.yellow : Color.gray;
            DrawSquare(receiver.CalibrationTarget, 30f, 30f, color);
            DrawSquare(receiver.CalibrationTarget, 6f, 6f, Color.black);
            GUI.Label(new Rect(10, 30, 500, 20),
                $"Aim at the square and hold ({receiver.CalibrationStep}/5)  [Esc] cancel"
                + (receiver.HasHand ? "" : "  NO HAND"));
            return;
        }

        if (receiver.HasHand && !receiver.IsCommandMode && !receiver.IsHideMode) DrawReticle(receiver.Aim);
    }

    /// <summary>中心を空けた＋に四角を重ね、真ん中に点を打つ。薄い黒のふちで、明るい背景でも見えるようにする。</summary>
    void DrawReticle(Vector2 viewport)
    {
        var center = new Vector2(viewport.x * area.width, (1f - viewport.y) * area.height);
        float halfWidth = area.height * reticleSize / 2;    // 横線の端まで
        float halfHeight = halfWidth * 0.68f;               // 縦線の端まで
        float box = halfWidth * 0.43f;                      // 四角の辺まで
        float gap = halfWidth * 0.14f;                      // 中心の空き
        float line = reticleWidth;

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

        var edge = new Color(0f, 0f, 0f, reticleColor.a * 0.5f);
        foreach (var part in parts) Fill(Grow(part, 1f), center, edge);
        Fill(Grow(dotRect, 1f), center, edge, round: true);
        foreach (var part in parts) Fill(part, center, reticleColor);
        Fill(dotRect, center, reticleColor, round: true);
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

    void DrawSquare(Vector2 viewport, float width, float height, Color color)
    {
        var previous = GUI.color;
        GUI.color = color;
        float x = viewport.x * area.width;
        float y = (1f - viewport.y) * area.height;
        GUI.DrawTexture(new Rect(x - width / 2, y - height / 2, width, height), Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
