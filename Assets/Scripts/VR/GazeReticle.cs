using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 視界中央の照準「＋」と、撃てるようになるまでの円ゲージを表示する。撃てるようになると「＋」がオレンジになる。
/// 強化弾が貯まり始めると外側にもう1つの円ゲージが出て、撃てるようになると「＋」が強化弾の色（VRAttackController.powerColor）になる。
/// 頭（カメラ）の子にメッシュを作って描くので、VRでもずれずに追従する。
/// </summary>
public class GazeReticle : MonoBehaviour
{
    public GazeAimer aimer;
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
    [Tooltip("＋の大きさ")]
    public float crossSize = 0.03f;
    public float lineThickness = 0.003f;
    [Tooltip("撃てるようになるまでのゲージの半径")]
    public float gaugeRadius = 0.025f;
    [Tooltip("強化弾のゲージの半径")]
    public float powerGaugeRadius = 0.034f;

    [Header("狙える範囲の表示（調整用）")]
    public bool showAimRange = true;
    public Color aimRangeColor = new Color(1f, 1f, 1f, 0.15f);

    [Header("色")]
    public Color idleColor = new Color(1f, 1f, 1f, 0.8f);
    [Tooltip("撃てるようになったときの「＋」の色")]
    public Color aimedColor = new Color(1f, 0.6f, 0.1f, 1f);
    public Color cooldownColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
    public Color gaugeColor = new Color(1f, 0.25f, 0.1f, 1f);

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

        UpdateDepth();

        bool ready = attack != null && attack.IsReady; // トリガーを引けば撃てる
        bool powerReady = attack != null && attack.IsPowerReady;
        bool cooling = attack != null && (attack.IsCoolingDown || !attack.HasAmmo); // 弾切れも灰色
        float progress = attack != null ? attack.ChargeProgress : 0f;
        float power = attack != null ? attack.PowerProgress : 0f;
        Color crossColor = cooling ? cooldownColor : powerReady ? attack.powerColor : ready ? aimedColor : idleColor;

        _v.Clear(); _c.Clear(); _t.Clear();

        // 狙える範囲（aimAngle）の円
        if (showAimRange && aimer != null)
        {
            float r = Mathf.Tan(aimer.aimAngle * Mathf.Deg2Rad) * distance;
            VRHudUtil.AddArc(_v, _c, _t, r, lineThickness * 0.5f, 1f, 64, aimRangeColor);
        }

        // ＋
        VRHudUtil.AddQuad(_v, _c, _t, Vector2.zero, new Vector2(crossSize, lineThickness), crossColor);
        VRHudUtil.AddQuad(_v, _c, _t, Vector2.zero, new Vector2(lineThickness, crossSize), crossColor);

        // 撃てるようになるまでのゲージ
        if (progress > 0f)
            VRHudUtil.AddArc(_v, _c, _t, gaugeRadius, lineThickness * 1.5f, progress, 48, gaugeColor);
        if (power > 0f)
            VRHudUtil.AddArc(_v, _c, _t, powerGaugeRadius, lineThickness * 1.5f, power, 48, attack.powerColor);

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
        Transform head = aimer != null ? aimer.Head : null;
        if (head == null) return false;

        var mf = VRHudUtil.CreateHudObject("Gaze Reticle", head, VRHudUtil.CreateOverlayMaterial(), out _mesh);
        _hud = mf.transform;
        return true;
    }

    void OnDestroy()
    {
        if (_hud != null) Destroy(_hud.gameObject);
        if (_mesh != null) Destroy(_mesh);
    }
}
