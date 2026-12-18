using UnityEngine;

/// <summary>
/// 手の側のキャラと、VR側の仕組み(VRTarget)をつなぐ。オンラインでは、残機はホストが減らす(OnlineMatchを参照)。
/// ・VRの弾に当たると、残機が減る（見られただけでは減らない）
/// ・撃つと「動いた」扱いになる。グー（隠れる動作）を出しているかをVRに伝える
/// ・バレている間は、画面にそう出す（オンラインでは、バレたかはVRの端末から届く）
/// ・銃声は、だるまには撃った人の位置から、手の側には一定の音量で聞こえる(HandSpeakerを参照)
/// ・場に出ていない間は、VRから狙えない
/// ・遮蔽物の裏に隠れている間は、VRの画面に体が映らず、狙うことも見つけることもできない(手の側どうしは見える)
/// </summary>
[RequireComponent(typeof(VRTarget), typeof(DisplayCharacter), typeof(DisplayLives))]
public class DisplayVRLink : MonoBehaviour
{
    VRTarget target;
    DisplayCharacter character;
    DisplayLives lives;
    PlayerScreen screen;
    Renderer[] body;
    int[] layers; // 隠れる前のレイヤー
    bool concealed;

    void Awake()
    {
        target = GetComponent<VRTarget>();
        character = GetComponent<DisplayCharacter>();
        lives = GetComponent<DisplayLives>();
        screen = GetComponent<PlayerScreen>();
        target.onHit.AddListener(lives.Hit);
        character.Shot += OnShot;
        if (!OnlineSession.InMatch) HandSpeaker.Ensure(); // オンラインでは、だるまは別の端末で聞く
        body = GetComponentsInChildren<Renderer>(true);
        layers = System.Array.ConvertAll(body, r => r.gameObject.layer);
    }

    void OnDestroy() => character.Shot -= OnShot;

    void OnShot(Bullet bullet)
    {
        target.ReportAction();
        HandSpeaker.PlayShot();
    }

    void Update()
    {
        character.SetSound3D(HandSpeaker.IsSplit);
        if (concealed != character.IsConcealed) SetConcealed(!concealed);
        // 有効にし直すと速さの記録も消えるので、出撃の瞬間移動は「動いた」にならない
        target.enabled = character.IsAlive && !concealed;
        target.IsHiding = character.IsHiding;
        if (!character.IsAlive) target.SetRevealed(false); // やられたら、バレていたのも消える
    }

    void OnGUI()
    {
        if (!target.IsRevealed || !character.IsAlive || MatchJudge.IsOver) return;
        var area = PlayerScreen.AreaOf(screen);
        var box = new Rect(area.x + area.width * 0.2f, area.height * 0.15f, area.width * 0.6f, area.height * 0.08f);
        GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
            new Color(0.5f, 0.1f, 0.7f, 0.6f), 0f, 0f);
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Screen.height / 28,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        GUI.Label(box, "バレた！ だるまに壁越しに見えている", style);
    }

    // VRのカメラだけが映さないレイヤーに移す
    void SetConcealed(bool value)
    {
        concealed = value;
        for (int i = 0; i < body.Length; i++)
            body[i].gameObject.layer = value ? PCVRControl.HandOnlyLayer : layers[i];
    }
}
