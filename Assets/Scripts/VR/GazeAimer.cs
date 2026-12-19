using System;
using UnityEngine;

/// <summary>
/// 頭の向き（視界の中央）で相手を狙う。
/// 視界中央から aimAngle 度以内にいて、壁に遮られていない VRTarget のうち
/// 一番中央に近いものを CurrentTarget にする。
/// 角度で判定するので、遠くの小さい相手でも狙いやすさが変わらない。
/// 狙える相手がいなければ、視線がその形を通っている遮蔽物を CurrentCover にする（壊すため）。
/// 裏に誰が隠れているかでは変えない（狙えるかどうかで居場所が分からないように）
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

    [Tooltip("遮蔽物は、視線がその形からこの角度（度）以内を通れば狙える。遠くの小さな遮蔽物も、頭の細かい揺れで外れないように")]
    [Range(0f, 5f)]
    public float coverMargin = 1f;

    public VRTarget CurrentTarget { get; private set; }

    /// <summary>狙っている遮蔽物。相手（CurrentTarget）を狙っている間はnull</summary>
    public Cover CurrentCover { get; private set; }

    /// <summary>相手か遮蔽物を狙っているか</summary>
    public bool HasAim => CurrentTarget != null || CurrentCover != null;

    /// <summary>撃つ所。相手の狙う点か、遮蔽物の真ん中</summary>
    public Vector3 AimPoint => CurrentTarget != null ? CurrentTarget.AimPosition
        : CurrentCover != null ? CurrentCover.Bounds.center : Vector3.zero;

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
        CurrentCover = null;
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
            if (t.IsUnseen) continue; // 目が疲れて見えていない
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
        if (best != null)
        {
            CurrentCover = null;
            return;
        }

        // 狙える相手がいなければ遮蔽物。今狙っている遮蔽物は、少し広い範囲を出るまでそのまま
        _covers = FindObjectsByType<Cover>(); // 壊れた遮蔽物（非アクティブ）は入らない
        if (IsCoverAimable(CurrentCover, origin, forward, keepAngleMultiplier)) return;
        CurrentCover = FindGazedCover(origin, forward);
    }

    Cover[] _covers = Array.Empty<Cover>();

    /// <summary>視線が形を通っている遮蔽物のうち、一番手前のもの</summary>
    Cover FindGazedCover(Vector3 origin, Vector3 forward)
    {
        Cover best = null;
        float bestDistance = float.MaxValue;
        foreach (var cover in _covers)
        {
            if (!IsBreakable(cover) || !IsGazed(cover, origin, forward, coverMargin, out float distance)) continue;
            if (distance >= bestDistance || !CanSeeCover(origin, cover)) continue;
            best = cover;
            bestDistance = distance;
        }
        return best;
    }

    /// <summary>視線が遮蔽物の形を通っているか。形は margin 度ぶん広げて考える。distance は視線が形に入るまでの距離</summary>
    bool IsGazed(Cover cover, Vector3 origin, Vector3 forward, float margin, out float distance)
    {
        distance = 0f;
        var bounds = cover.Bounds;
        float far = Vector3.Distance(origin, bounds.center);
        if (far > maxDistance) return false;
        bounds.Expand(2f * far * Mathf.Tan(margin * Mathf.Deg2Rad)); // 遠いほど広げて、見た目の角度で同じ余裕にする
        return bounds.IntersectRay(new Ray(origin, forward), out distance);
    }

    static bool IsBreakable(Cover cover) => cover != null && cover.isActiveAndEnabled && cover.IsBreakable;

    /// <summary>今狙っている遮蔽物を、まだ狙えるか。視線の余裕を、狙い始めるときの keep 倍まで広げる</summary>
    bool IsCoverAimable(Cover cover, Vector3 origin, Vector3 forward, float keep) =>
        IsBreakable(cover) && IsGazed(cover, origin, forward, coverMargin * keep, out _) && CanSeeCover(origin, cover);

    /// <summary>
    /// 頭から遮蔽物の真ん中まで、手前にほかの物がないか（弾がその遮蔽物に届くか）。
    /// 手側の体は遮る物に数えない。隠れている人がいるかどうかで、狙えるかが変わらないように。
    /// </summary>
    bool CanSeeCover(Vector3 origin, Cover cover)
    {
        Vector3 to = cover.Bounds.center - origin;
        var hits = Physics.RaycastAll(origin, to.normalized, to.magnitude + 0.1f, obstacleMask, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            if (hit.collider.GetComponentInParent<VRTarget>() != null) continue;
            return hit.collider.GetComponentInParent<Cover>() == cover;
        }
        return true;
    }

    bool IsStillAimable(VRTarget t, Vector3 origin, Vector3 forward, float maxAngle)
    {
        if (t == null || !t.isActiveAndEnabled || t.IsUnseen) return false;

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
