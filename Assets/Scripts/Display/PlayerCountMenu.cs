using UnityEngine;

/// <summary>
/// 最初に1人プレイか2人プレイかを選ぶ画面。選んだ人数のキャラを出して、
/// 手の認識(hand_aim.py)にも同じ人数にするよう伝える。
/// </summary>
public class PlayerCountMenu : MonoBehaviour
{
    [Tooltip("1P、2Pの順。シーンでは非アクティブにしておく")]
    [SerializeField] GameObject[] players;
    [Tooltip("選ぶまでの背景を映すカメラ")]
    [SerializeField] GameObject menuCamera;
    [Tooltip("画面を分けた境目の線の太さ(ピクセル)")]
    [SerializeField] float dividerWidth = 4f;

    int count; // 0ならまだ選んでいない
    HandAimReceiver receiver; // 1Pの受信役。人数を伝えるのにも使う
    float nextRequest;

    void Choose(int chosen)
    {
        count = chosen;
        menuCamera.SetActive(false);
        for (int i = 0; i < count; i++)
        {
            players[i].GetComponent<PlayerScreen>().Setup(i, count);
            players[i].SetActive(true);
        }
        receiver = players[0].GetComponent<HandAimReceiver>();
    }

    void Update()
    {
        // 認識の人数が違う間は、伝え続ける(後から起動しても合うように)
        if (count == 0 || receiver.Players == 0 || receiver.Players == count) return;
        if (Time.unscaledTime < nextRequest) return;
        nextRequest = Time.unscaledTime + 2f;
        receiver.RequestPlayers(count);
    }

    void DrawDividers()
    {
        GUI.depth = -1; // 移動指示の暗い幕などより手前に描く
        for (int i = 1; i < count; i++)
        {
            float x = (float)Screen.width * i / count - dividerWidth / 2f;
            GUI.DrawTexture(new Rect(x, 0, dividerWidth, Screen.height), Texture2D.whiteTexture);
        }
    }

    void OnGUI()
    {
        if (count != 0)
        {
            DrawDividers();
            return;
        }
        float unit = Screen.height / 10f;
        var title = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(unit * 0.8f),
            fontStyle = FontStyle.Bold,
        };
        title.normal.textColor = Color.white;
        GUI.Label(new Rect(0, unit * 2f, Screen.width, unit * 1.5f), "何人で遊ぶ？", title);

        var button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(unit * 0.6f) };
        float width = unit * 4f, left = Screen.width / 2f;
        if (GUI.Button(new Rect(left - width - unit * 0.3f, unit * 4.5f, width, unit * 2f), "1人", button)) Choose(1);
        if (GUI.Button(new Rect(left + unit * 0.3f, unit * 4.5f, width, unit * 2f), "2人", button)) Choose(2);
    }
}
