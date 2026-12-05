using UnityEngine;

/// <summary>動作確認用。照準(緑の＋)と最後の着弾点(赤い四角)を画面に描く。</summary>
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

    void OnFired(Vector2 point)
    {
        lastHit = point;
        shots++;
        firedAt = Time.unscaledTime;
        Debug.Log($"Fire at {point}");
    }

    void OnGUI()
    {
        GUI.Label(new Rect(10, 10, 300, 20), $"hand: {receiver.HasHand}  shots: {shots}");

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
