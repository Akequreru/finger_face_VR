using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 視界の外にいる相手の方向を、視界の端の矢印で知らせる。
/// 視界の中央から一番近い（向きを変える量が少ない）相手を1人だけ示す。
/// だるまさんがころんだでは、バレた人だけを示す（隠れきっていても示す）。
/// </summary>
public class OffscreenTargetIndicator : MonoBehaviour
{
    public GazeAimer aimer;

    [Tooltip("視界中央からこの角度以内にいる相手は「見えている」として矢印を出さない")]
    [Range(5f, 60f)]
    public float visibleAngle = 30f;

    [Tooltip("壁に隠れている相手も矢印で示すか（ゲームバランスに合わせて調整）。だるまさんがころんだでは使わない（バレた人は壁越しでも示す）")]
    public bool includeHiddenTargets = true;

    [Header("配置（頭のローカル座標）")]
    public float distance = 1f;
    [Tooltip("中央から矢印までの距離")]
    public float radius = 0.25f;
    public float arrowSize = 0.04f;
    public Color arrowColor = new Color(1f, 0.85f, 0.1f, 0.9f);

    Transform _hud;
    Mesh _mesh;
    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Color32> _c = new List<Color32>();
    readonly List<int> _t = new List<int>();

    void Reset()
    {
        aimer = GetComponent<GazeAimer>();
    }

    void LateUpdate()
    {
        if (_hud == null && !CreateHud()) return;

        Transform head = aimer.Head;
        // だるまさんがころんだ：バレた人だけを示す。背中を向けている間はバレた人もいない
        var turn = DarumaTurnController.Current;
        VRTarget target = turn != null
            ? FindClosestOffscreenTarget(head, turn.Revealed, true, out Vector3 localDir)
            : FindClosestOffscreenTarget(head, VRTarget.Active, false, out localDir);

        if (target == null)
        {
            _hud.gameObject.SetActive(false);
            return;
        }
        _hud.gameObject.SetActive(true);

        // 頭から見た相手の方向を、視界の平面（上下左右）に投影する
        Vector2 dir2 = new Vector2(localDir.x, localDir.y);
        if (dir2.sqrMagnitude < 1e-6f)
            dir2 = Vector2.down; // 真後ろなど方向が決まらないときは下向き
        dir2.Normalize();

        float angle = Mathf.Atan2(dir2.y, dir2.x) * Mathf.Rad2Deg;
        _hud.localPosition = new Vector3(dir2.x * radius, dir2.y * radius, distance);
        _hud.localRotation = Quaternion.Euler(0f, 0f, angle);

        BuildArrow();
    }

    VRTarget FindClosestOffscreenTarget(Transform head, IReadOnlyList<VRTarget> targets, bool revealedOnly, out Vector3 localDir)
    {
        localDir = Vector3.forward;
        VRTarget best = null;
        float bestAngle = float.MaxValue;

        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            if (revealedOnly && (t == null || !t.IsRevealed)) continue;
            Vector3 to = t.AimPosition - head.position;
            float dist = to.magnitude;
            if (dist < 0.001f) continue;

            float angle = Vector3.Angle(head.forward, to);
            if (angle <= visibleAngle) return null; // 誰かが見えているなら矢印は不要
            if (angle >= bestAngle) continue;
            if (!revealedOnly && !includeHiddenTargets && !aimer.HasLineOfSight(head.position, to / dist, dist, t)) continue;

            best = t;
            bestAngle = angle;
            localDir = head.InverseTransformDirection(to);
        }
        return best;
    }

    void BuildArrow()
    {
        _v.Clear(); _c.Clear(); _t.Clear();

        // +X 方向を指す三角形（回転で向きを合わせる）
        float s = arrowSize;
        int i = _v.Count;
        _v.Add(new Vector3(s * 0.6f, 0f));
        _v.Add(new Vector3(-s * 0.4f, -s * 0.45f));
        _v.Add(new Vector3(-s * 0.4f, s * 0.45f));
        Color32 col = arrowColor;
        _c.Add(col); _c.Add(col); _c.Add(col);
        _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);

        VRHudUtil.Apply(_mesh, _v, _c, _t);
    }

    bool CreateHud()
    {
        Transform head = aimer != null ? aimer.Head : null;
        if (head == null) return false;

        var mf = VRHudUtil.CreateHudObject("Offscreen Indicator", head, VRHudUtil.CreateOverlayMaterial(), out _mesh);
        _hud = mf.transform;
        return true;
    }

    void OnDestroy()
    {
        if (_hud != null) Destroy(_hud.gameObject);
        if (_mesh != null) Destroy(_mesh);
    }
}
