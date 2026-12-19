using System;
using UnityEngine;

/// <summary>まっすぐ飛ぶ弾。何かに当たると着弾の演出を出して消える。弾を止めない遮蔽物はすり抜ける。</summary>
public class Bullet : MonoBehaviour
{
    [SerializeField] float speed = 40f;
    [SerializeField] float radius = 0.05f;
    [SerializeField] float lifeSeconds = 3f;
    [SerializeField] Flash impactPrefab;

    /// <summary>当たったとき。後でGameManagerがダメージの処理に使う。</summary>
    public event Action<RaycastHit> Impacted;

    Transform owner;
    float age;

    bool harmless;

    /// <summary>今の位置から飛び始める。ownerには当たらない。harmlessなら見た目だけで、当たっても何も起きない。</summary>
    public void Launch(Vector3 direction, Transform owner, bool harmless = false)
    {
        this.harmless = harmless;
        this.owner = owner;
        transform.rotation = Quaternion.LookRotation(direction);
    }

    void Update()
    {
        float distance = speed * Time.deltaTime;
        // 1コマで進む区間を調べる(速いので、位置だけ見ると壁をすり抜ける)
        if (FindHit(distance, out var hit))
        {
            Impact(hit);
            return;
        }
        transform.position += transform.forward * distance;
        age += Time.deltaTime;
        if (age > lifeSeconds) Destroy(gameObject);
    }

    bool FindHit(float distance, out RaycastHit nearest)
    {
        nearest = default;
        bool found = false;
        var hits = Physics.SphereCastAll(transform.position, radius, transform.forward, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (var hit in hits)
        {
            if (owner != null && hit.collider.transform.IsChildOf(owner)) continue;
            if (hit.collider.TryGetComponent<Cover>(out var cover) && !cover.BlocksBullets) continue;
            if (found && hit.distance >= nearest.distance) continue;
            nearest = hit;
            found = true;
        }
        return found;
    }

    void Impact(RaycastHit hit)
    {
        // 最初から重なっていた場合は着弾点が入らないので、今の位置を使う
        var point = hit.distance > 0f ? hit.point : transform.position;
        if (impactPrefab != null) Instantiate(impactPrefab, point, Quaternion.identity);
        // 撃たれた向きは、見た目だけの弾でも覚える(オンラインのだるまの端末では、届いた弾は見た目だけ)
        if (hit.collider.TryGetComponent<VRHealth>(out var struck)) struck.Struck(transform.forward);
        if (!harmless)
        {
            if (hit.collider.TryGetComponent<Cover>(out var cover)) cover.TakeHit(point);
            if (hit.collider.TryGetComponent<ShotTarget>(out var target)) target.Hit();
            if (hit.collider.TryGetComponent<VRHealth>(out var vr)) vr.Hit();
            if (hit.collider.TryGetComponent<Duelist>(out var duelist)) duelist.Hit(transform.position, transform.forward);
            Impacted?.Invoke(hit);
        }
        Destroy(gameObject);
    }
}
