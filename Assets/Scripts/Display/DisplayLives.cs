using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 残機。撃たれると1つ減って、出撃位置を選び直す。0になったら脱落する。
/// VR側の攻撃が当たったら Hit() を呼ぶ。動作確認用に、Hキー(2PはJキー)でも撃たれる。
/// </summary>
[RequireComponent(typeof(DisplayCharacter), typeof(DisplaySpawn))]
public class DisplayLives : MonoBehaviour
{
    [SerializeField] int maxLives = 3;
    [Tooltip("撃たれたことを画面に出す秒数")]
    [SerializeField] float hitMessageSeconds = 1.5f;

    public int MaxLives => maxLives;
    public int Lives { get; private set; }
    public bool IsEliminated => Lives <= 0;
    /// <summary>脱落した時刻(Time.unscaledTime)。最後に脱落した人を勝敗の演出で映すのに使う。</summary>
    public float EliminatedTime { get; private set; } = float.NegativeInfinity;

    DisplayCharacter character;
    DisplaySpawn spawn;
    PlayerScreen screen;
    HandHud hud; // だるまのときは、残機をHUDが人型で出す
    float hitTime = float.NegativeInfinity;

    void Awake()
    {
        character = GetComponent<DisplayCharacter>();
        spawn = GetComponent<DisplaySpawn>();
        screen = GetComponent<PlayerScreen>();
        hud = GetComponent<HandHud>();
        if (hud == null) hud = gameObject.AddComponent<HandHud>();
        Lives = maxLives;
    }

    /// <summary>撃たれた。場に出ていない間は何も起きない。</summary>
    public void Hit()
    {
        if (!character.IsAlive || IsEliminated || MatchJudge.IsOver) return;
        if (OnlineSession.InMatch) return; // 残機を減らすのはホスト。SetLivesで届く
        SetLives(Lives - 1);
    }

    /// <summary>撃たれて、残機がlivesになった。</summary>
    public void SetLives(int lives)
    {
        Lives = lives;
        hitTime = Time.time;
        if (IsEliminated)
        {
            EliminatedTime = Time.unscaledTime;
            spawn.ShowEliminated();
        }
        else spawn.BeginRespawn();
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        bool second = screen != null && screen.Index == 1;
        if ((second ? keyboard.jKey : keyboard.hKey).wasPressedThisFrame) Hit();
    }

    void OnGUI()
    {
        if (MatchJudge.HidesOverlays) return; // 勝敗の演出は画面全体で出す
        var area = PlayerScreen.AreaOf(screen);
        GUI.BeginGroup(area);
        Draw(area.size);
        GUI.EndGroup();
    }

    void Draw(Vector2 size)
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = Screen.height / 22,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        if (!hud.enabled)
        {
            var icons = new string('●', Lives) + new string('○', maxLives - Lives);
            GUI.Label(new Rect(size.y * 0.03f, size.y * 0.89f, size.x, size.y * 0.08f),
                $"残機 {icons}", style);
        }

        float left = 1f - (Time.time - hitTime) / hitMessageSeconds;
        if (left <= 0f) return;
        // 画面を赤くして、だんだん戻す
        GUI.DrawTexture(new Rect(0, 0, size.x, size.y), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 0f, new Color(1f, 0f, 0f, 0.45f * left), 0f, 0f);
        style.alignment = TextAnchor.MiddleCenter;
        style.fontSize = Screen.height / 10;
        GUI.Label(new Rect(0, 0, size.x, size.y), "撃たれた！", style);
    }
}
