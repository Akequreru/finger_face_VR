using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 相手の方向を、照準の周りの矢印で知らせる。
/// ・だるまさんがころんだ：バレた人のうち、VRの視界（DarumaTurnController.viewAngle）の外にいる人それぞれの方向を示す
///   （隠れきっていても示す）。視界に入れば、壁越しに姿が映るので矢印は消える（VRTarget.SetRevealed）
/// ・それ以外：視界の外にいる相手のうち、視界の中央に一番近い1人を示す
/// </summary>
public class OffscreenTargetIndicator : MonoBehaviour
{
    public GazeAimer aimer;

    [Tooltip("だるまさんがころんだ以外で、視界中央からこの角度以内にいる相手は「見えている」として矢印を出さない")]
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
        _v.Clear(); _c.Clear(); _t.Clear();

        var turn = DarumaTurnController.Current;
        if (turn != null)
        {
            // だるまさんがころんだ：バレた人それぞれ。背中を向けている間はバレた人もいない
            var revealed = turn.Revealed;
            for (int i = 0; i < revealed.Count; i++)
            {
                var t = revealed[i];
                if (t == null || !t.IsRevealed) continue;
                Vector3 to = t.AimPosition - head.position;
                if (to.sqrMagnitude < 1e-6f || Vector3.Angle(head.forward, to) <= turn.viewAngle) continue;
                AddArrow(head.InverseTransformDirection(to));
            }
        }
        else if (FindClosestOffscreenTarget(head, VRTarget.Active, out Vector3 localDir) != null)
        {
            AddArrow(localDir);
        }

        _hud.gameObject.SetActive(_v.Count > 0);
        VRHudUtil.Apply(_mesh, _v, _c, _t);
    }

    VRTarget FindClosestOffscreenTarget(Transform head, IReadOnlyList<VRTarget> targets, out Vector3 localDir)
    {
        localDir = Vector3.forward;
        VRTarget best = null;
        float bestAngle = float.MaxValue;

        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            Vector3 to = t.AimPosition - head.position;
            float dist = to.magnitude;
            if (dist < 0.001f) continue;

            float angle = Vector3.Angle(head.forward, to);
            if (angle <= visibleAngle) return null; // 誰かが見えているなら矢印は不要
            if (angle >= bestAngle) continue;
            if (!includeHiddenTargets && !aimer.HasLineOfSight(head.position, to / dist, dist, t)) continue;

            best = t;
            bestAngle = angle;
            localDir = head.InverseTransformDirection(to);
        }
        return best;
    }

    /// <summary>頭から見た相手の方向（localDir）を視界の平面（上下左右）に投影し、照準の周りに、その方向を指す三角形を足す</summary>
    void AddArrow(Vector3 localDir)
    {
        Vector2 dir = new Vector2(localDir.x, localDir.y);
        if (dir.sqrMagnitude < 1e-6f) dir = Vector2.down; // 真後ろなど方向が決まらないときは下向き
        dir.Normalize();
        Vector2 side = new Vector2(-dir.y, dir.x);
        Vector2 center = dir * radius;

        float s = arrowSize;
        int i = _v.Count;
        _v.Add(center + dir * (s * 0.6f));
        _v.Add(center - dir * (s * 0.4f) - side * (s * 0.45f));
        _v.Add(center - dir * (s * 0.4f) + side * (s * 0.45f));
        Color32 col = arrowColor;
        _c.Add(col); _c.Add(col); _c.Add(col);
        _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
    }

    bool CreateHud()
    {
        Transform head = aimer != null ? aimer.Head : null;
        if (head == null) return false;

        var mf = VRHudUtil.CreateHudObject("Offscreen Indicator", head, VRHudUtil.CreateOverlayMaterial(), out _mesh);
        _hud = mf.transform;
        _hud.localPosition = new Vector3(0f, 0f, distance); // 矢印は、この平面の上で照準の周りに描く
        return true;
    }

    void OnDestroy()
    {
        if (_hud != null) Destroy(_hud.gameObject);
        if (_mesh != null) Destroy(_mesh);
    }
}
