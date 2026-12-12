using System;
using UnityEngine;

/// <summary>
/// 頭の向き（視界の中央）で相手を狙う。
/// 視界中央から aimAngle 度以内にいて、壁に遮られていない VRTarget のうち
/// 一番中央に近いものを CurrentTarget にする。
/// 角度で判定するので、遠くの小さい相手でも狙いやすさが変わらない。
/// </summary>
public class GazeAimer : MonoBehaviour
{
    [Tooltip("頭（XR OriginのMain Camera）。未設定なら Camera.main")]
    public Transform head;

    [Tooltip("視界中央から何度以内なら狙えているとみなすか")]
    [Range(0.5f, 30f)]
    public float aimAngle = 5f;

    [Tooltip("一度狙った相手は aimAngle × この倍率 の範囲を出るまで外さない（頭の細かい揺れ対策）")]
    [Range(1f, 2f)]
    public float keepAngleMultiplier = 1.3f;

    [Tooltip("狙える最大距離（ワールド座標の距離）")]
    public float maxDistance = 1000f;

    [Tooltip("壁などで遮られている相手は狙えないようにする")]
    public bool requireLineOfSight = true;

    [Tooltip("視線を遮るものとして扱うレイヤー")]
    public LayerMask obstacleMask = ~0;

    public VRTarget CurrentTarget { get; private set; }
    public Transform Head => head;

    /// <summary>狙っている相手が変わったとき（外れたときは null）</summary>
    public event Action<VRTarget> TargetChanged;

    void Awake()
    {
        ResolveHead();
    }

    void OnDisable()
    {
        SetTarget(null);
    }

    void Update()
    {
        if (!ResolveHead()) return;

        Vector3 origin = head.position;
        Vector3 forward = head.forward;

        // 今狙っている相手は、少し広い範囲を出るまでそのまま狙い続ける
        if (IsStillAimable(CurrentTarget, origin, forward, aimAngle * keepAngleMultiplier))
            return;

        VRTarget best = null;
        float bestAngle = aimAngle;

        var targets = VRTarget.Active;
        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            Vector3 to = t.AimPosition - origin;
            float dist = to.magnitude;
            if (dist < 0.001f || dist > maxDistance) continue;

            float angle = Vector3.Angle(forward, to);
            if (angle > bestAngle) continue;
            if (requireLineOfSight && !HasLineOfSight(origin, to / dist, dist, t)) continue;

            best = t;
            bestAngle = angle;
        }

        SetTarget(best);
    }

    bool IsStillAimable(VRTarget t, Vector3 origin, Vector3 forward, float maxAngle)
    {
        if (t == null || !t.isActiveAndEnabled) return false;

        Vector3 to = t.AimPosition - origin;
        float dist = to.magnitude;
        if (dist < 0.001f || dist > maxDistance) return false;
        if (Vector3.Angle(forward, to) > maxAngle) return false;
        return !requireLineOfSight || HasLineOfSight(origin, to / dist, dist, t);
    }

    /// <summary>頭から相手まで、間に別のものがないか</summary>
    public bool HasLineOfSight(Vector3 origin, Vector3 dir, float dist, VRTarget target)
    {
        if (!Physics.Raycast(origin, dir, out var hit, dist + 0.1f, obstacleMask, QueryTriggerInteraction.Ignore))
            return true; // 何にも当たらない＝遮るものなし
        return hit.collider.GetComponentInParent<VRTarget>() == target;
    }

    void SetTarget(VRTarget target)
    {
        if (target == CurrentTarget) return;

        // Destroy済みのオブジェクトに ?. は使えないので明示的に判定する
        if (CurrentTarget != null) CurrentTarget.SetAimed(false);
        CurrentTarget = target;
        if (CurrentTarget != null) CurrentTarget.SetAimed(true);

        TargetChanged?.Invoke(CurrentTarget);
    }

    bool ResolveHead()
    {
        if (head != null) return true;
        var cam = Camera.main;
        if (cam == null) return false;
        head = cam.transform;
        return true;
    }
}
