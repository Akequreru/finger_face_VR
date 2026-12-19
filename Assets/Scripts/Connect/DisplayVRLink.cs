using UnityEngine;

/// <summary>
/// 手の側のキャラと、VR側の仕組み(VRTarget)をつなぐ。オンラインでは、残機はホストが減らす(OnlineMatchを参照)。
/// ・VRの弾に当たると、残機が減る（見られただけでは減らない）
/// ・撃つと「動いた」扱いになる。グー（隠れる動作）を出しているかをVRに伝える
/// ・だるまの視界に入っている間（バレるまでの残り時間も）と、バレている間は、画面にそう出す
///   （オンラインでは、バレたかはVRの端末から、VRの向きと状態も届く。残り時間はこの端末で数えるので、通信の遅れの分ずれる）
/// ・銃声は、だるまには撃った人の位置から、手の側には一定の音量で聞こえる(HandSpeakerを参照)
/// ・場に出ていない間は、VRから狙えない
/// ・遮蔽物の裏に隠れている間は、VRの画面に体が映らず、狙うことも見つけることもできない(手の側どうしは見える)
/// ・だるまの目が疲れている間も、VRの画面に体が映らず狙えない。ただし弾は当たる。撃った直後などは見える(VRTarget.IsSeenWhileTired)
/// ・手側の画面の端の色(HandHud)のために、見られているか(Sight)を決める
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
    bool hiddenFromVR; // VRの画面に映さないレイヤーにしているか
    DarumaTurnController turn; // オンラインでVRがほかの端末のときは無効で、届いた向きと状態が入る
    float seenSince = -1f;     // だるまの視界に入った時刻。入っていなければ -1

    public enum Sight
    {
        None,
        /// <summary>目が開いただるまの視界に入っている。まだバレていない(猶予中か、グーを出している)</summary>
        Watched,
        /// <summary>だるまから見えてしまう。バレた・遮蔽物を壊された・目が疲れただるまに撃ったのを見られた</summary>
        Seen,
    }

    /// <summary>だるまに見られているか。手側の画面の端の色に使う。</summary>
    public Sight State { get; private set; }
    /// <summary>Watchedのとき、バレるまでの猶予のうち、過ぎた割合(0〜1)。</summary>
    public float WatchProgress { get; private set; }
    /// <summary>グーを出して、見逃してもらえる状態か。</summary>
    public bool IsHiding => character.IsHidingFromVR;
    /// <summary>Seenのとき、見えてしまう時間の残りの割合(0〜1)。バレているときは1(いつまでか、この端末では分からない)。</summary>
    public float SeenLeft { get; private set; }
    /// <summary>グーを出せば助かるか。画面の真ん中にグーのマークを出す。</summary>
    public bool NeedsHide { get; private set; }

    /// <summary>目が疲れただるまに、撃ったのを見られている(グーを出すと消える)。</summary>
    bool IsShotSeen => turn != null && turn.IsFacingField && turn.IsTired && !character.IsHidingFromVR
        && Time.time - target.LastActionTime < VRTarget.ShotVisibleSeconds;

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

    void Start() => turn = FindAnyObjectByType<DarumaTurnController>(FindObjectsInactive.Include);

    void OnDestroy() => character.Shot -= OnShot;

    /// <summary>だるまが振り向いていて、その視界に入っているか（このときグーを出していないとバレる）</summary>
    bool IsSeen => turn != null && turn.IsFacingField && !turn.IsTired && turn.InView(target.AimPosition);

    void OnShot(Bullet bullet)
    {
        target.ReportAction();
        HandSpeaker.PlayShot();
    }

    void Update()
    {
        character.SetSound3D(HandSpeaker.IsSplit);
        concealed = character.IsConcealed;
        // 有効にし直すと速さの記録も消えるので、出撃の瞬間移動は「動いた」にならない
        target.enabled = character.IsAlive && !concealed;
        target.IsHiding = character.IsHidingFromVR; // 閉じた傘の裏では、グーを出していても見つかる
        target.IsConcealed = concealed;
        // 目が疲れたかで映すかを変えるのは、VRの画面がこの端末にあるとき(だるまが動いているとき)だけ
        target.IsUnseen = turn != null && turn.isActiveAndEnabled && turn.IsTired && !target.IsSeenWhileTired(character.IsExposed);
        if (hiddenFromVR != (concealed || target.IsUnseen)) HideFromVR(!hiddenFromVR);
        if (!character.IsAlive) target.SetRevealed(false); // やられたら、バレていたのも消える
        bool seen = character.IsAlive && IsSeen;
        if (!seen) seenSince = -1f;
        else if (seenSince < 0f) seenSince = Time.time;

        WatchProgress = seen && turn.graceTime > 0f ? Mathf.Clamp01((Time.time - seenSince) / turn.graceTime) : 0f;
        if (!character.IsAlive || MatchJudge.IsOver) State = Sight.None;
        else if (target.IsRevealed || character.IsExposed || IsShotSeen) State = Sight.Seen;
        else State = seen ? Sight.Watched : Sight.None;

        float left = target.IsRevealed ? 1f : 0f;
        if (character.IsExposed) left = Mathf.Max(left, character.ExposedLeft / character.ExposedSeconds);
        if (IsShotSeen) left = Mathf.Max(left, 1f - (Time.time - target.LastActionTime) / VRTarget.ShotVisibleSeconds);
        SeenLeft = left;
        // 壊された後は、グーを出しても隠れきれないので出さない。閉じた傘の裏でグーを出しているときも出さない(端の赤で分かる)
        NeedsHide = State != Sight.None && !character.IsHiding && !character.IsStaggered && !character.IsExposed
            && (State == Sight.Watched || target.IsRevealed || IsShotSeen);
    }

    void OnGUI()
    {
        if (!character.IsAlive || MatchJudge.IsOver || !HandHudSettings.Current.showText) return;
        string text;
        Color color;
        if (target.IsRevealed) (text, color) = ("バレた！ だるまに壁越しに見えている", new Color(0.5f, 0.1f, 0.7f, 0.6f));
        else if (character.IsExposed) (text, color) = ($"遮蔽物を壊された！ あと{character.ExposedLeft:0.0}秒 だるまから丸見え", new Color(0.7f, 0.05f, 0.05f, 0.6f));
        else if (IsShotSeen) (text, color) = ("撃ったのを見られている　グーで消える", new Color(0.7f, 0.05f, 0.05f, 0.6f));
        else if (seenSince >= 0f) (text, color) = (SeenText(), new Color(0.85f, 0.4f, 0.05f, 0.6f));
        else return;
        var area = PlayerScreen.AreaOf(screen);
        // 上の真ん中にはHUD(体力・だるまのアイコン・弾)があるので、その下に出す
        var box = new Rect(area.x + area.width * 0.2f, area.height * 0.30f, area.width * 0.6f, area.height * 0.08f);
        GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, 0f);
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Screen.height / 28,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        GUI.Label(box, text, style);
    }

    /// <summary>視界に入っている間の文字。グーを出していれば続けるように、出していなければバレるまでの残り時間を出す</summary>
    string SeenText()
    {
        if (character.IsHiding) return "だるまに見られている　グーを続けて";
        float left = turn.graceTime - (Time.time - seenSince);
        return left > 0f ? $"だるまに見られている　あと{left:0.0}秒でバレる" : "だるまに見られている　グーを出して";
    }

    // VRのカメラだけが映さないレイヤーに移す
    void HideFromVR(bool value)
    {
        hiddenFromVR = value;
        for (int i = 0; i < body.Length; i++)
            body[i].gameObject.layer = value ? PCVRControl.HandOnlyLayer : layers[i];
    }
}
