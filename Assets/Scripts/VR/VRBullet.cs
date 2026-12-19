using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// VRが撃つ弾。撃った瞬間に狙った位置へ、まっすぐ飛ぶ（相手を追いかけない）。
/// 遠くで横に動いている相手は、届くまでの間に動くので外れる。近いと早く届くので、ほぼ当たる。
/// ・強化弾（Homing）は、相手を追いかける。曲がれる速さに限りがあり、相手を見失うか通り過ぎると、まっすぐ飛ぶ
/// ・手側のキャラ（VRTarget）に当たったかは、体を縦の線とみなし、弾の通り道との距離で決める。
///   オンラインでは、ほかの端末のキャラに当たり判定（Collider）が付いていないため
/// ・遮蔽物や地面など、ほかの物には当たり判定で止まる
/// ・VR本人の体（VRHealth）と、撃った瞬間に弾と重なっていた物（VRのリグなど）はすり抜ける
/// ・ほかの端末のVRが撃った弾は見た目だけ（impactedがnull）。手側のキャラはすり抜け、物に当たると止まる
/// </summary>
public class VRBullet : MonoBehaviour
{
    Vector3 direction;
    float speed, radius, range, traveled;
    Func<Vector3?> homing; // 追いかける所。nullを返したら見失う
    float turnRate;
    Action<VRTarget, Collider, Vector3> impacted;
    bool harmless;
    readonly HashSet<Collider> ignored = new HashSet<Collider>();

    /// <summary>
    /// 弾を作る。prefabがあればそれを、なければsize（直径）とcolorの球を作る。
    /// 見た目だけなので、見た目の当たり判定は切る（当たったかは自分で調べる）。
    /// </summary>
    public static VRBullet Create(GameObject prefab, float size, Color color)
    {
        GameObject go;
        if (prefab != null) go = Instantiate(prefab);
        else
        {
            go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.transform.localScale = Vector3.one * size;
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", color); // URP Lit
            block.SetColor("_Color", color);     // Built-in / Unlit
            go.GetComponent<Renderer>().SetPropertyBlock(block);
        }
        go.name = "VRBullet";
        foreach (var c in go.GetComponentsInChildren<Collider>())
        {
            c.enabled = false; // Destroyは次のコマまで残るので、先に切る
            Destroy(c);
        }
        return go.AddComponent<VRBullet>();
    }

    /// <summary>
    /// originからdirectionへ、毎秒speedで飛ばす。radiusは当たり判定の半径、rangeは飛ぶ最大の距離。
    /// 何かに当たるか届かなくなったら、impacted(当たった相手、当たった物、止まった位置)を呼んで消える。
    /// 相手に当たったときは物がnull、物に当たったときは相手がnull、届かなかったときはどちらもnull。
    /// impactedがnullなら見た目だけの弾で、手側のキャラには当たらない（当たったかは撃った端末が決める）。
    /// </summary>
    public void Launch(Vector3 origin, Vector3 direction, float speed, float radius, float range, Action<VRTarget, Collider, Vector3> impacted)
    {
        transform.SetPositionAndRotation(origin, Quaternion.LookRotation(direction));
        this.direction = direction.normalized;
        this.speed = speed;
        this.radius = radius;
        this.range = range;
        this.impacted = impacted;
        harmless = impacted == null;
        // 撃った瞬間に重なっている物は、VR自身の体なので、すり抜ける
        foreach (var c in Physics.OverlapSphere(origin, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            ignored.Add(c);
    }

    /// <summary>
    /// target が返す所を追いかける（強化弾）。曲がれるのは毎秒 turnRate 度まで。
    /// target が null を返す（相手がやられた・隠れきった）か、相手を通り過ぎたら、追うのをやめてまっすぐ飛ぶ。
    /// </summary>
    public VRBullet Homing(Func<Vector3?> target, float turnRate)
    {
        homing = target;
        this.turnRate = turnRate;
        return this;
    }

    void Update()
    {
        float step = Mathf.Min(speed * Time.deltaTime, range - traveled);
        if (step <= 0f)
        {
            if (traveled >= range) Finish(null, null);
            return; // 時間が止まっている(勝敗が決まった後など)
        }
        Steer();

        Vector3 from = transform.position;
        float nearest = step;
        Collider blocker = null;
        VRTarget struck = null;

        // 遮蔽物・地面など。1コマで進む区間を調べる(速いので、位置だけ見ると壁をすり抜ける)
        foreach (var hit in Physics.SphereCastAll(from, radius, direction, step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= nearest || PassesThrough(hit.collider)) continue;
            nearest = hit.distance;
            blocker = hit.collider;
        }

        // 手側のキャラ。遮蔽物より手前で当たったときだけ
        Vector3 to = from + direction * step;
        var targets = VRTarget.Active;
        for (int i = 0; i < targets.Count && !harmless; i++)
        {
            var target = targets[i];
            if (target.HitAlong(from, to, radius, out float along) && along < nearest)
            {
                nearest = along;
                struck = target;
                blocker = null;
            }
        }

        transform.position = from + direction * nearest;
        traveled += nearest;
        if (struck != null || blocker != null || traveled >= range) Finish(struck, blocker);
    }

    void Steer()
    {
        if (homing == null) return;
        Vector3? point = homing();
        Vector3 desired = point.HasValue ? point.Value - transform.position : Vector3.zero;
        // 見失った、または通り過ぎた（相手が後ろにいる）ら、もう追わない
        if (!point.HasValue || Vector3.Dot(desired, direction) <= 0f)
        {
            homing = null;
            return;
        }
        direction = Vector3.RotateTowards(direction, desired.normalized, turnRate * Mathf.Deg2Rad * Time.deltaTime, 0f);
        transform.rotation = Quaternion.LookRotation(direction);
    }

    bool PassesThrough(Collider collider) =>
        ignored.Contains(collider)
        || collider.transform.IsChildOf(transform)
        || collider.GetComponentInParent<VRHealth>() != null  // VR本人の体
        || collider.GetComponentInParent<VRTarget>() != null; // 手側のキャラは HitAlong で調べる

    void Finish(VRTarget struck, Collider blocker)
    {
        var callback = impacted;
        impacted = null;
        Destroy(gameObject);
        callback?.Invoke(struck, blocker, transform.position);
    }
}
