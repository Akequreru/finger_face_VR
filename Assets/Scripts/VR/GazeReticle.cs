using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 視界中央の照準（円と中心の点。見やすいように黒い縁付き）と、撃てるようになるまでの円ゲージを表示する。撃てるようになると照準がオレンジになる。
/// 強化弾が貯まり始めると外側にもう1つの円ゲージが出て、撃てるようになると照準が強化弾の色（VRAttackController.powerColor）になる。
/// 頭（カメラ）の子にメッシュを作って描くので、VRでもずれずに追従する。
/// 再生していないときも、位置や大きさを確かめられるように、両方のゲージが途中まで貯まった見本を出す。
/// </summary>
[ExecuteAlways]
public class GazeReticle : MonoBehaviour
{
    public GazeAimer aimer;
    [Tooltip("aimerがないときに使う頭(だるまの目の映像をほかのPCで出すとき)")]
    public Transform head;
    /// <summary>ゲージの値をほかから入れる(だるまの目の映像をほかのPCで出すとき)。charge・powerは0〜1。nullならattackから読む。</summary>
    public System.Func<(float charge, float power)> gaugeSource;
    [Tooltip("aimerがないときの、狙える範囲の円の角度(度)。0なら出さない")]
    public float rangeAngle = 0f;
    public VRAttackController attack;

    [Header("配置（頭のローカル座標。XR Originの拡大率は自動で反映される）")]
    [Tooltip("大きさの基準にする距離。下の各サイズはこの距離に置いたときの大きさ")]
    public float distance = 1f;

    [Header("奥行き（照準が二重に見えるのを防ぐ）")]
    [Tooltip("照準を、見ている物（狙っている相手・壁・地面）と同じ距離に表示する。見た目の大きさは変わらない")]
    public bool matchDepth = true;
    [Tooltip("照準を置く距離の下限・上限（頭のローカル座標）")]
    public float minDepth = 0.5f;
    public float maxDepth = 50f;
    [Tooltip("距離が変わるときの追従の速さ（大きいほど速い）")]
    public float depthFollowSpeed = 15f;

    [Header("形")]
    [Tooltip("照準の円の直径")]
    public float crossSize = 0.03f;
    [Tooltip("中心の点の半径")]
    public float dotRadius = 0.003f;
    [Tooltip("黒い縁の太さ")]
    public float outline = 0.0025f;
    public float lineThickness = 0.003f;
    [Tooltip("撃てるようになるまでのゲージの半径")]
    public float gaugeRadius = 0.025f;
    [Tooltip("強化弾のゲージの半径")]
    public float powerGaugeRadius = 0.034f;

    [Header("狙える範囲の表示（調整用）")]
    public bool showAimRange = true;


    // 色は VRHudColors にまとめてある
    static VRHudColors C => VRHudColors.Current;

    Transform _hud;
    Mesh _mesh;
    float _depth = -1f; // 現在の表示距離（頭のローカル座標）。-1 は未初期化
    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Color32> _c = new List<Color32>();
    readonly List<int> _t = new List<int>();

    void Reset()
    {
        aimer = GetComponent<GazeAimer>();
        attack = GetComponent<VRAttackController>();
    }

    void LateUpdate()
    {
        if (_hud == null && !CreateHud()) return;

        bool playing = Application.isPlaying;
        if (playing && aimer != null) UpdateDepth();
        else if (gaugeSource != null) _hud.localPosition = new Vector3(0f, 0f, distance);
        else _hud.localPosition = new Vector3(0f, 0f, distance);

        bool ready = playing && attack != null && attack.IsReady; // トリガーを引けば撃てる
        bool powerReady = playing && attack != null && attack.IsPowerReady;
        bool cooling = playing && attack != null && (attack.IsCoolingDown || !attack.HasAmmo); // 弾切れも灰色
        float progress = playing ? (attack != null ? attack.ChargeProgress : 0f) : 0.7f; // 見本は途中まで
        float power = playing ? (attack != null ? attack.PowerProgress : 0f) : 0.4f;
        if (playing && gaugeSource != null)
        {
            (progress, power) = gaugeSource();
            ready = progress >= 1f;
            powerReady = power >= 1f;
        }
        Color crossColor = cooling ? C.reticleCooldown : powerReady ? C.power : ready ? C.reticleReady : C.reticle;

        _v.Clear(); _c.Clear(); _t.Clear();

        // 狙える範囲（aimAngle）の円
        float rangeDeg = aimer != null ? aimer.aimAngle : rangeAngle;
        if (showAimRange && rangeDeg > 0f)
        {
            float r = Mathf.Tan(rangeDeg * Mathf.Deg2Rad) * distance;
            VRHudUtil.AddArc(_v, _c, _t, r, lineThickness * 0.5f, 1f, 64, C.aimRange);
        }

        // 円と中心の点。先に黒で一回り太く描いて、縁にする
        float ring = crossSize * 0.5f, thick = lineThickness * 1.5f;
        VRHudUtil.AddArc(_v, _c, _t, ring, thick + outline * 2f, 1f, 48, C.outline);
        VRHudUtil.AddArc(_v, _c, _t, (dotRadius + outline) * 0.5f, dotRadius + outline, 1f, 16, C.outline);
        VRHudUtil.AddArc(_v, _c, _t, ring, thick, 1f, 48, crossColor);
        VRHudUtil.AddArc(_v, _c, _t, dotRadius * 0.5f, dotRadius, 1f, 16, crossColor);

        // 撃てるようになるまでのゲージ
        if (progress > 0f)
        {
            VRHudUtil.AddArc(_v, _c, _t, gaugeRadius, lineThickness * 1.5f + outline * 2f, progress, 48, C.outline);
            VRHudUtil.AddArc(_v, _c, _t, gaugeRadius, lineThickness * 1.5f, progress, 48, C.normalGauge);
        }
        if (power > 0f)
        {
            VRHudUtil.AddArc(_v, _c, _t, powerGaugeRadius, lineThickness * 1.5f + outline * 2f, power, 48, C.outline);
            VRHudUtil.AddArc(_v, _c, _t, powerGaugeRadius, lineThickness * 1.5f, power, 48, C.power);
        }

        VRHudUtil.Apply(_mesh, _v, _c, _t);
    }

    /// <summary>
    /// 照準を見ている物と同じ距離に置き、距離に比例して拡大して見た目の大きさを一定に保つ。
    /// （目の焦点を相手に合わせたとき、照準だけ手前にあると二重に見えるため）
    /// </summary>
    void UpdateDepth()
    {
        float target = distance;

        if (matchDepth)
        {
            Transform head = aimer.Head;
            float scale = Mathf.Max(head.lossyScale.z, 0.0001f); // XR Originの拡大率
            float worldDepth = -1f;

            if (aimer.HasAim)
            {
                // 狙っている相手（遮蔽物）までの奥行き
                worldDepth = Vector3.Dot(aimer.AimPoint - head.position, head.forward);
            }
            else if (Physics.Raycast(head.position, head.forward, out var hit,
                         maxDepth * scale, aimer.obstacleMask, QueryTriggerInteraction.Ignore))
            {
                // 視線の先にある壁や地面までの距離
                worldDepth = hit.distance;
            }
            else
            {
                worldDepth = maxDepth * scale; // 空など何もない方向
            }

            target = Mathf.Clamp(worldDepth / scale, minDepth, maxDepth);
        }

        if (_depth < 0f)
            _depth = target;
        else
            _depth = Mathf.Lerp(_depth, target, 1f - Mathf.Exp(-depthFollowSpeed * Time.deltaTime));

        _hud.localPosition = new Vector3(0f, 0f, _depth);
        _hud.localScale = Vector3.one * (_depth / Mathf.Max(distance, 0.0001f));
    }

    bool CreateHud()
    {
        Transform head = aimer != null ? aimer.Head : this.head;
        if (head == null) return false;

        VRHudUtil.RemoveOld(head, "Gaze Reticle");
        var material = VRHudUtil.CreateOverlayMaterial();
        var mf = VRHudUtil.CreateHudObject("Gaze Reticle", head, material, out _mesh);
        _hud = mf.transform;
        VRHudUtil.MarkPreview(_hud.gameObject, _mesh, material);
        _depth = -1f;
        return true;
    }

    void OnDisable()
    {
        if (!Application.isPlaying) Cleanup();
    }

    void OnDestroy() => Cleanup();

    void Cleanup()
    {
        VRHudUtil.Dispose(_hud, _mesh);
        _hud = null;
        _mesh = null;
    }
}
