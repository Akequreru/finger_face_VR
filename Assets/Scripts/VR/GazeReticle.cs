using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 視界中央の照準「＋」と、見つめ時間の円ゲージを表示する。
/// 頭（カメラ）の子にメッシュを作って描くので、VRでもずれずに追従する。
/// </summary>
public class GazeReticle : MonoBehaviour
{
    public GazeAimer aimer;
    public VRAttackController attack;

    [Header("配置（頭のローカル座標。XR Originの拡大率は自動で反映される）")]
    [Tooltip("目の前どれくらいの位置に表示するか")]
    public float distance = 1f;
    [Tooltip("＋の大きさ")]
    public float crossSize = 0.03f;
    public float lineThickness = 0.003f;
    [Tooltip("見つめ時間ゲージの半径")]
    public float gaugeRadius = 0.025f;

    [Header("狙える範囲の表示（調整用）")]
    public bool showAimRange = true;
    public Color aimRangeColor = new Color(1f, 1f, 1f, 0.15f);

    [Header("色")]
    public Color idleColor = new Color(1f, 1f, 1f, 0.8f);
    public Color aimedColor = new Color(1f, 0.6f, 0.1f, 1f);
    public Color cooldownColor = new Color(0.5f, 0.5f, 0.5f, 0.6f);
    public Color gaugeColor = new Color(1f, 0.25f, 0.1f, 1f);

    Transform _hud;
    Mesh _mesh;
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

        _hud.localPosition = new Vector3(0f, 0f, distance);

        bool aimed = aimer != null && aimer.CurrentTarget != null;
        bool cooling = attack != null && attack.IsCoolingDown;
        float progress = attack != null ? attack.DwellProgress : 0f;
        Color crossColor = cooling ? cooldownColor : aimed ? aimedColor : idleColor;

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

        // 見つめ時間ゲージ
        if (progress > 0f)
            VRHudUtil.AddArc(_v, _c, _t, gaugeRadius, lineThickness * 1.5f, progress, 48, gaugeColor);

        VRHudUtil.Apply(_mesh, _v, _c, _t);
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
