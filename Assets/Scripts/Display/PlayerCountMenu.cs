using UnityEngine;

/// <summary>
/// 最初に1人プレイか2人プレイかを選ぶ画面。選んだ人数のキャラを出して、
/// 手の認識(hand_aim.py)にも同じ人数にするよう伝える。
/// ボタンは指で狙って撃つか、クリックで選ぶ。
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
    HandAimReceiver menuReceiver; // 選ぶまでの間、1Pの手を受け取る
    int shotChoice;               // 撃って選んだ人数。次のUpdateで反映する

    // ボタンの位置(画面の左下を0,0、右上を1,1とする)
    static readonly Rect OneButton = new Rect(0.2f, 0.3f, 0.27f, 0.22f);
    static readonly Rect TwoButton = new Rect(0.53f, 0.3f, 0.27f, 0.22f);

    void Awake()
    {
        menuReceiver = gameObject.AddComponent<HandAimReceiver>();
        menuReceiver.Fired += OnFired;
    }

    // 受信の途中で受信役を止めないように、ここでは覚えるだけにする
    void OnFired(Vector2 point)
    {
        if (OneButton.Contains(point)) shotChoice = 1;
        else if (TwoButton.Contains(point)) shotChoice = 2;
    }

    void Choose(int chosen)
    {
        count = chosen;
        menuReceiver.Fired -= OnFired;
        menuReceiver.enabled = false; // ポートを空けてから、キャラの受信役を出す
        Destroy(menuReceiver);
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
        if (count == 0 && shotChoice != 0) Choose(shotChoice);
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
        if (GUI.Button(OnScreen(OneButton), "1人", button)) Choose(1);
        if (GUI.Button(OnScreen(TwoButton), "2人", button)) Choose(2);

        if (count != 0 || !menuReceiver.HasHand) return;
        var aim = new Vector2(menuReceiver.Aim.x * Screen.width, (1f - menuReceiver.Aim.y) * Screen.height);
        float size = unit * 0.5f;
        GUI.color = Color.green;
        GUI.DrawTexture(new Rect(aim.x - size, aim.y - 2f, size * 2f, 4f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(aim.x - 2f, aim.y - size, 4f, size * 2f), Texture2D.whiteTexture);
    }

    static Rect OnScreen(Rect r) => new Rect(r.x * Screen.width, (1f - r.yMax) * Screen.height,
        r.width * Screen.width, r.height * Screen.height);
}
