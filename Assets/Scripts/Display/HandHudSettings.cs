using UnityEngine;

/// <summary>
/// 手側の画面のHUD(HandHud)の配置・大きさ・色・アイコン。Assets/Resources/HandHudSettings.asset を選んで、インスペクターで変える。
/// メニュー Tools/Display/手側HUDの設定 でファイルを選べる(なければ作る)。Tools/Display/手側HUDの見本 で、再生しなくても見た目を確かめられる。
/// 再生中に変えても、すぐ画面に出る。
///
/// 位置と大きさは、その人の画面(2人プレイなら左右の半分)の高さを1とした比率。体力のバーの幅だけは、画面の幅に対する比率。
/// </summary>
[CreateAssetMenu(fileName = "HandHudSettings", menuName = "finger face VR/手側HUDの設定")]
public class HandHudSettings : ScriptableObject
{
    [Header("共通")]
    [Tooltip("バーやマーク、人型の黒い縁")]
    public Color outline = new Color(0f, 0f, 0f, 0.85f);
    [Tooltip("縁の太さ")]
    [Range(0f, 0.02f)] public float border = 0.004f;

    [Header("ダルマの体力(画面の上)")]
    [Tooltip("バーの上端の高さ。上の残り時間の文字と重ならないようにする")]
    [Range(0f, 0.5f)] public float healthTop = 0.055f;
    [Tooltip("バーの幅(画面の幅に対する比率)")]
    [Range(0.05f, 1f)] public float healthWidth = 0.5f;
    [Range(0.005f, 0.1f)] public float healthHeight = 0.03f;
    public Color health = new Color(0.85f, 0.1f, 0.1f, 1f);
    [Tooltip("バーの減った所")]
    public Color healthBack = new Color(0.08f, 0.08f, 0.08f, 0.7f);
    [Tooltip("バーの中に出す数字。{0}が残り、{1}が最大。空なら出さない")]
    public string healthFormat = "{0} / {1}";
    public Color healthText = Color.white;

    [Header("ダルマのアイコン(体力のバーの真下。視界ゲージを兼ねる)")]
    [Tooltip("こちらを向いているとき。空なら Resources/HandHud/DarumaFront")]
    public Texture2D iconFront;
    [Tooltip("後ろを向いているとき。空なら Resources/HandHud/DarumaBack")]
    public Texture2D iconBack;
    [Tooltip("アイコンの円の直径")]
    [Range(0.02f, 0.4f)] public float iconSize = 0.13f;
    [Tooltip("画像の真ん中を丸く切り取る、円の直径(画像の幅に対する比率)。小さくするほど、だるまが大きく映る")]
    [Range(0.1f, 1f)] public float iconCrop = 0.86f;
    [Tooltip("体力のバーとアイコンのすき間")]
    [Range(0f, 0.1f)] public float iconGap = 0.01f;
    [Tooltip("視界ゲージの減った分(アイコンの上から)にかける色。暗くするほど、減ったのが分かりやすい")]
    public Color iconDrained = new Color(0.3f, 0.3f, 0.3f, 1f);
    [Tooltip("視界ゲージが無くなったとき(目が疲れた)。灰色にしたアイコンにかける色")]
    public Color iconEmpty = new Color(0.85f, 0.85f, 0.85f, 1f);
    [Tooltip("減った所と残っている所の境目の線。透明なら出さない")]
    public Color iconDrainLine = new Color(1f, 1f, 1f, 0.6f);

    [Header("ダルマの弾(アイコンの真下)")]
    [Tooltip("マーク1つの高さ")]
    [Range(0.01f, 0.1f)] public float ammoSize = 0.035f;
    [Tooltip("マークの幅(高さに対する比率)")]
    [Range(0.2f, 1f)] public float ammoAspect = 0.55f;
    [Tooltip("マークどうしのすき間")]
    [Range(0f, 0.05f)] public float ammoSpacing = 0.01f;
    [Tooltip("アイコンとマークのすき間")]
    [Range(0f, 0.1f)] public float ammoGap = 0.01f;
    public Color ammo = new Color(1f, 0.8f, 0f, 1f);
    [Tooltip("なくなった弾")]
    public Color ammoEmpty = new Color(0.4f, 0.4f, 0.4f, 1f);

    [Header("残機(左下。いちばん下が自分、その上に味方)")]
    [Tooltip("画面の左端からのすき間")]
    [Range(0f, 0.3f)] public float livesLeft = 0.03f;
    [Tooltip("画面の下端からのすき間")]
    [Range(0f, 0.3f)] public float livesBottom = 0.03f;
    [Tooltip("自分の人型1つの高さ。幅はこの0.7倍")]
    [Range(0.01f, 0.2f)] public float selfLifeSize = 0.07f;
    [Tooltip("味方の人型の大きさ(自分に対する比率)")]
    [Range(0.2f, 1f)] public float allyScale = 0.6f;
    [Tooltip("人型どうしのすき間(人型の高さに対する比率)")]
    [Range(0f, 1f)] public float lifeSpacing = 0.15f;
    [Tooltip("自分の行と、すぐ上の味方の行のすき間")]
    [Range(0f, 0.2f)] public float allyGap = 0.04f;
    [Tooltip("味方の行どうしのすき間")]
    [Range(0f, 0.1f)] public float rowGap = 0.025f;
    [Tooltip("人型の右に、P1などの名前を出すか")]
    public bool showLabels = true;
    [Tooltip("減った残機")]
    public Color lifeEmpty = new Color(0.4f, 0.4f, 0.4f, 1f);
    [Tooltip("プレイヤーの色が分からないときの人型の色")]
    public Color life = Color.white;
    [Tooltip("脱落した人の行の濃さ")]
    [Range(0f, 1f)] public float eliminatedAlpha = 0.4f;

    [Header("文字")]
    [Tooltip("「だるまに見られている」などの帯の文字と「隠れています」を出すか。ふだんは、端の赤やグーのマークなどで分かるので出さない(説明や練習用)")]
    public bool showText = false;

    [Header("画面の端(だるまに見られている・見えている)")]
    [Tooltip("赤くする幅")]
    [Range(0.02f, 0.5f)] public float edgeWidth = 0.14f;
    [Tooltip("バレる直前の幅。視界に入ってから、だんだんこの幅まで太くなる(グーを出している間は太くならない)")]
    [Range(0.02f, 0.6f)] public float edgeWidthMax = 0.3f;
    [Tooltip("見えてしまう時間が残りわずかのときの、幅と濃さ(残りがあるときを1とした比率)。残りに合わせて細く薄くなり、終わると消える")]
    [Range(0f, 1f)] public float edgeFadeTo = 0.3f;
    [Tooltip("だるまの視界に入っている(まだバレていない)間。点滅する")]
    public Color watchedEdge = new Color(1f, 0.1f, 0.05f, 0.7f);
    [Tooltip("だるまから見えてしまう間(バレた・遮蔽物を壊された・撃ったのを見られた)。点滅せず赤いまま")]
    public Color seenEdge = new Color(0.95f, 0f, 0f, 0.7f);
    [Tooltip("視界に入った直後と、グーを出している間の点滅(1秒に何回)")]
    [Range(0.2f, 10f)] public float blinkSlow = 1.5f;
    [Tooltip("バレる直前の点滅(1秒に何回)。視界に入ってから、だんだん速くなる")]
    [Range(0.2f, 15f)] public float blinkFast = 6f;

    [Header("グーのマーク(グーを出せば助かるとき、画面の真ん中に点滅)")]
    [Tooltip("グーの絵。空なら、丸い形で描く")]
    public Texture2D fistIcon;
    [Range(0.03f, 0.5f)] public float fistSize = 0.16f;
    [Tooltip("マークの真ん中の高さ(上から)")]
    [Range(0f, 1f)] public float fistY = 0.55f;
    public Color fist = new Color(1f, 0.95f, 0.85f, 0.95f);
    [Tooltip("点滅(1秒に何回)")]
    [Range(0.2f, 10f)] public float fistBlink = 3f;

    [Header("動けない間(遮蔽物を壊された)")]
    [Tooltip("照準の色")]
    public Color staggerReticle = new Color(0.55f, 0.55f, 0.55f, 0.9f);
    [Tooltip("照準のまわりの、減っていく円(点を並べる)。残りの時間だけ点が残る")]
    public Color staggerRing = new Color(1f, 1f, 1f, 0.9f);
    [Range(0.01f, 0.3f)] public float staggerRingRadius = 0.075f;
    [Range(4, 64)] public int staggerRingDots = 24;
    [Range(0.002f, 0.05f)] public float staggerRingDotSize = 0.012f;
    [Tooltip("壊された瞬間に視点を揺らす大きさ(度)。0なら揺らさない")]
    [Range(0f, 10f)] public float shakeDegrees = 2.5f;
    [Tooltip("揺れが収まるまでの秒数")]
    [Range(0f, 2f)] public float shakeSeconds = 0.4f;

    [Header("自分の人型(左下)で、自分の状態を出す")]
    [Tooltip("だるまから見えてしまう間の、人型の縁")]
    public Color selfSeenOutline = new Color(1f, 0.1f, 0.05f, 1f);
    [Tooltip("そのときの縁の太さ(人型の高さに対する比率)")]
    [Range(0f, 0.3f)] public float selfSeenBorder = 0.12f;
    [Tooltip("遮蔽物の裏で隠れきっている間の、人型の濃さ")]
    [Range(0f, 1f)] public float concealedAlpha = 0.35f;

    [Header("ボタン(左上のメニューと、右上の照準合わせ)")]
    public Color buttonBack = new Color(0.08f, 0.08f, 0.08f, 0.7f);
    [Tooltip("照準を合わせている(狙っている)とき")]
    public Color buttonAimed = new Color(0.22f, 0.22f, 0.22f, 0.85f);
    [Tooltip("照準を合わせているときの縁")]
    public Color buttonAimedOutline = new Color(1f, 0.8f, 0f, 1f);
    public Color buttonText = Color.white;
    [Tooltip("狙い続けて押すまでのバー(照準合わせ)")]
    public Color buttonHold = new Color(1f, 0.8f, 0f, 1f);
    [Tooltip("角の丸み(ボタンの高さに対する比率。0.5で両端が半円)")]
    [Range(0f, 0.5f)] public float buttonRadius = 0.3f;

    [Header("勝敗の演出(手側の画面。2人プレイでも画面全体で1つ)")]
    [Tooltip("決まってから止めるまでの、映している間の時間の速さ(1で普通)")]
    [Range(0f, 1f)] public float finishSlowMotion = 0.25f;
    [Tooltip("映す秒数。この後に時間を止めて、VICTORYかDEFEATを出す。時間切れでは映さない")]
    [Range(0.5f, 8f)] public float finishSeconds = 3f;
    [Tooltip("今の画面の位置から、映す相手まで寄る秒数")]
    [Range(0.1f, 4f)] public float finishMoveSeconds = 1.2f;
    [Tooltip("映している間に回り込む角度(度)")]
    [Range(-90f, 90f)] public float finishOrbit = 20f;
    [Tooltip("カメラの高さ(相手までの距離に対する比率)")]
    [Range(-0.5f, 1.5f)] public float finishHeight = 0.25f;
    [Tooltip("だるまを倒したとき: だるまの大きさの何倍の距離まで寄るか")]
    [Range(0.5f, 10f)] public float finishDarumaDistance = 2.2f;
    [Tooltip("ゴールしたとき: ゴールした人の前の何mから映すか")]
    [Range(0.5f, 15f)] public float finishGoalDistance = 2.8f;
    [Tooltip("全員脱落のとき: 撃たれた人を横の何mから映すか。飛ばされても、この距離のままついていく")]
    [Range(0.5f, 30f)] public float finishEliminatedDistance = 1.6f;
    [Tooltip("全員脱落のとき: カメラの画角(度)。小さいほど、飛ばされる人だけが大きく映る")]
    [Range(10f, 90f)] public float finishEliminatedFov = 40f;
    [Tooltip("全員脱落のとき: カメラの高さ(飛ばされる人からの距離に対する比率)。0で同じ高さ")]
    [Range(-0.5f, 1.5f)] public float finishEliminatedHeight = 0.1f;
    [Tooltip("全員脱落のとき: 撃たれてから飛ばされるまでの秒数(撃たれた瞬間を見せる)")]
    [Range(0f, 2f)] public float finishFlyDelay = 0.4f;
    [Tooltip("飛ばされる速さ(m/秒。だるまから遠ざかる向き)")]
    [Range(0f, 30f)] public float finishFlySpeed = 4f;
    [Tooltip("飛ばされるときの上向きの速さ(m/秒)")]
    [Range(0f, 30f)] public float finishFlyUp = 5f;
    [Tooltip("飛ばされるときの回る速さ(度/秒)")]
    [Range(0f, 2000f)] public float finishFlySpin = 540f;
    [Tooltip("飛ばされたときの重力(m/秒²)")]
    [Range(0f, 50f)] public float finishFlyGravity = 14f;
    [Tooltip("だるまを倒したとき: 倒れ始めるまでの秒数")]
    [Range(0f, 2f)] public float finishToppleDelay = 0.3f;
    [Tooltip("だるまを倒したとき: その場で後ろに倒れきるまでの秒数(最後に一度だけ小さく弾む)")]
    [Range(0.1f, 3f)] public float finishToppleSeconds = 0.6f;
    [Tooltip("だるまを倒したとき: 倒れる角度(度)")]
    [Range(10f, 120f)] public float finishToppleAngle = 90f;
    [Tooltip("映している間の、上下の黒い帯の高さ")]
    [Range(0f, 0.3f)] public float finishLetterbox = 0.09f;
    [Tooltip("VICTORY・DEFEATを出す秒数。この後に結果とボタンを出す")]
    [Range(0f, 5f)] public float titleSeconds = 1.6f;
    [Tooltip("VICTORY・DEFEATの文字の高さ")]
    [Range(0.05f, 0.5f)] public float titleSize = 0.2f;
    public string victoryText = "VICTORY";
    public string defeatText = "DEFEAT";
    public Color victoryColor = new Color(1f, 0.82f, 0.2f, 1f);
    public Color defeatColor = new Color(0.55f, 0.65f, 0.9f, 1f);

    public Texture2D Front => iconFront != null ? iconFront : Resources.Load<Texture2D>("HandHud/DarumaFront");
    public Texture2D Back => iconBack != null ? iconBack : Resources.Load<Texture2D>("HandHud/DarumaBack");

    static HandHudSettings current;

    /// <summary>Resources/HandHudSettings。なければ、ここに書いた値。</summary>
    public static HandHudSettings Current
    {
        get
        {
            if (current == null) current = Resources.Load<HandHudSettings>("HandHudSettings");
            if (current == null)
            {
                current = CreateInstance<HandHudSettings>();
                current.hideFlags = HideFlags.DontSave;
            }
            return current;
        }
    }

    /// <summary>メニューでファイルを作ったときに、作る前の仮の設定を捨てる。</summary>
    public static void Forget() => current = null;

#if UNITY_EDITOR
    // 変えたら、再生していなくてもすぐ描き直す
    void OnValidate()
    {
        UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }
#endif
}
