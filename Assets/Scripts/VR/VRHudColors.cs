using UnityEngine;

/// <summary>
/// だるまの視界(HUD)の色を、1か所にまとめたもの。Assets/Resources/VRHudColors.asset を選んで、インスペクターで変える。
/// メニュー Tools/VR/HUDの色 で、そのファイルを選べる。変えるとすぐGameビューに出る(再生していなくても)。
/// 使う部品: DarumaHud(体力・視界・弾・残機)、GazeReticle(照準と円ゲージ)、OffscreenTargetIndicator(相手の方向の三角)、VRVignette(視界の端)。
/// 飛んでいく弾そのものの色は、VRAttackControllerで決める。
/// </summary>
[CreateAssetMenu(fileName = "VRHudColors", menuName = "finger face VR/HUDの色")]
public class VRHudColors : ScriptableObject
{
    [Header("共通")]
    [Tooltip("ゲージやアイコンの黒い縁")]
    public Color outline = new Color(0f, 0f, 0f, 0.9f);
    [Tooltip("バーの空いている所")]
    public Color barBack = new Color(0.08f, 0.08f, 0.08f, 0.7f);
    [Tooltip("なくなった弾や残機")]
    public Color empty = new Color(0.4f, 0.4f, 0.4f, 1f);

    [Header("体力")]
    public Color health = new Color(0.85f, 0.1f, 0.1f, 1f);
    [Tooltip("体力のバーの左下の数字")]
    public Color healthText = new Color(1f, 1f, 1f, 1f);

    [Header("視界ゲージ(見張りの持ち時間)")]
    public Color view = new Color(0.1f, 0.45f, 1f, 1f);
    [Tooltip("使い切って、目が疲れている間")]
    public Color viewTired = new Color(0.45f, 0.45f, 0.45f, 1f);

    [Header("弾")]
    [Tooltip("ある弾(通常弾)")]
    public Color ammo = new Color(1f, 0.8f, 0f, 1f);
    [Tooltip("強化弾。強化弾を撃てるときの弾のアイコンと、照準の外側の円ゲージ")]
    public Color power = new Color(0.3f, 0.8f, 1f, 1f);
    [Tooltip("次の1発がたまるまでのバー")]
    public Color reload = new Color(1f, 0.5f, 0f, 1f);

    [Header("照準")]
    public Color reticle = new Color(1f, 1f, 1f, 0.8f);
    [Tooltip("撃てるようになったとき")]
    public Color reticleReady = new Color(1f, 0.6f, 0.1f, 1f);
    [Tooltip("撃った直後や弾切れのとき")]
    public Color reticleCooldown = new Color(0.5f, 0.5f, 0.5f, 0.6f);
    [Tooltip("照準の内側の円ゲージ(通常弾を撃てるようになるまで)")]
    public Color normalGauge = new Color(1f, 0.25f, 0.1f, 1f);
    [Tooltip("狙える範囲の薄い円")]
    public Color aimRange = new Color(1f, 1f, 1f, 0.15f);

    [Header("そのほか")]
    [Tooltip("残機の人型(ふだんはその人のプレイヤーの色。色が分からないときだけ使う)")]
    public Color life = new Color(1f, 1f, 1f, 1f);
    [Tooltip("バレた人の方向の三角(OffscreenTargetIndicatorのusePlayerColorをオフにしたとき。ふだんはその人のプレイヤーの色)")]
    public Color marker = new Color(1f, 0.75f, 0f, 1f);
    [Tooltip("目が疲れたときの視界の端")]
    public Color vignetteTired = new Color(0f, 0f, 0f, 0.92f);
    [Tooltip("撃たれたときの視界の端")]
    public Color vignetteDamage = new Color(0.9f, 0f, 0f, 0.75f);

    static VRHudColors current;

    /// <summary>Resources/VRHudColors。なければ、ここに書いた色。</summary>
    public static VRHudColors Current
    {
        get
        {
            if (current == null) current = Resources.Load<VRHudColors>("VRHudColors");
            if (current == null) current = CreateInstance<VRHudColors>();
            return current;
        }
    }

#if UNITY_EDITOR
    // 色を変えたら、再生していなくてもすぐ描き直す
    void OnValidate()
    {
        UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }
#endif
}
