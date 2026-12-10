using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 動作確認用。照準(緑の＋)と最後の着弾点(赤い四角)を画面に描く。
/// Cキーでキャリブレーションを始める(Escで中止)。
/// </summary>
[RequireComponent(typeof(HandAimReceiver))]
public class HandAimDebugView : MonoBehaviour
{
    HandAimReceiver receiver;
    Vector2 lastHit;
    int shots;
    float firedAt;

    void Awake() => receiver = GetComponent<HandAimReceiver>();
    void OnEnable() => receiver.Fired += OnFired;
    void OnDisable() => receiver.Fired -= OnFired;

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.cKey.wasPressedThisFrame) receiver.StartCalibration();
        if (keyboard.escapeKey.wasPressedThisFrame) receiver.CancelCalibration();
    }

    void OnFired(Vector2 point)
    {
        lastHit = point;
        shots++;
        firedAt = Time.unscaledTime;
        Debug.Log($"Fire at {point}");
    }

    void OnGUI()
    {
        GUI.Label(new Rect(10, 10, 300, 20), $"hand: {receiver.HasHand}  shots: {shots}  [C] calibrate");

        if (receiver.IsCalibrating)
        {
            // 灰色の間に丸を狙い、黄色になったらそのまま止める
            var color = receiver.CalibrationRecording ? Color.yellow : Color.gray;
            Draw(receiver.CalibrationTarget, 30f, 30f, color);
            Draw(receiver.CalibrationTarget, 6f, 6f, Color.black);
            GUI.Label(new Rect(10, 30, 500, 20),
                $"Aim at the square and hold ({receiver.CalibrationStep}/5)  [Esc] cancel"
                + (receiver.HasHand ? "" : "  NO HAND"));
            return;
        }

        if (shots > 0)
        {
            float size = Time.unscaledTime - firedAt < 0.2f ? 40f : 12f;
            Draw(lastHit, size, size, Color.red);
        }
        if (receiver.HasHand)
        {
            Draw(receiver.Aim, 30f, 4f, Color.green);
            Draw(receiver.Aim, 4f, 30f, Color.green);
        }
    }

    static void Draw(Vector2 viewport, float width, float height, Color color)
    {
        var previous = GUI.color;
        GUI.color = color;
        float x = viewport.x * Screen.width;
        float y = (1f - viewport.y) * Screen.height;
        GUI.DrawTexture(new Rect(x - width / 2, y - height / 2, width, height), Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
