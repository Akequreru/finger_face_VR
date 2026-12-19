using UnityEngine;

/// <summary>隠れられる遮蔽物。当たり判定のある物に付けると、移動の行き先になる。</summary>
[RequireComponent(typeof(Collider))]
public class Cover : MonoBehaviour
{
    [Tooltip("手の側の弾を止める。オフなら弾はすり抜ける(だるまモード)")]
    [SerializeField] bool blocksBullets;

    public bool BlocksBullets => blocksBullets;

    [Tooltip("何発当たると壊れるか。0なら壊れない。だるまさんがころんだでは、VRの弾で壊れる")]
    [SerializeField] int durability;
    int damage;
    GameObject cracks; // ひびをまとめる入れ物

    /// <summary>弾で壊れるか。</summary>
    public bool IsBreakable => durability > 0;

    /// <summary>あと何発で壊れるか。壊れない・もう壊れたときは0。</summary>
    public int Remaining => IsBreakable && gameObject.activeSelf ? durability - damage : 0;

    /// <summary>隠れきったキャラ(足元がfeet)の前にある遮蔽物の、そのキャラの前の部分。なければaimをそのまま返す。だるまの強化弾が向かう所。</summary>
    public static Vector3 InFrontOf(Vector3 feet, Vector3 aim)
    {
        Cover nearest = null;
        float best = ConcealReach;
        foreach (var cover in FindObjectsByType<Cover>()) // 壊れた遮蔽物(非アクティブ)は入らない
        {
            float distance = Vector3.Distance(cover.Bounds.ClosestPoint(feet), feet);
            if (distance > best) continue;
            nearest = cover;
            best = distance;
        }
        if (nearest == null) return aim;
        var bounds = nearest.Bounds;
        var point = bounds.ClosestPoint(feet);
        point.y = bounds.center.y;
        return point;
    }

    /// <summary>この距離(m)以内の遮蔽物の裏で、隠れきれる(DisplayCharacter.IsConcealed)。</summary>
    public const float ConcealReach = 2.5f;

    /// <summary>pointに弾が1発当たった。耐久がなくなると壊れて消え、前にいたキャラはよろける(ガンファイトは隠れていたキャラだけ、だるまさんがころんだは全員)。</summary>
    public void TakeHit(Vector3 point)
    {
        if (durability <= 0 || !gameObject.activeSelf) return; // 壊れた後に届いた知らせは無視する
        damage++;
        if (damage < durability)
        {
            Tint(Mathf.Lerp(1f, 0.55f, (float)damage / durability)); // 傷むほど暗くする
            AddCracks(point);
            return;
        }
        foreach (var character in FindObjectsByType<DisplayCharacter>())
            if (character.IsStaggeredBy(this)) character.Stagger();
        ClearCracks();
        gameObject.SetActive(false);
    }

    /// <summary>壊れる前の状態に戻す。</summary>
    public void Restore()
    {
        damage = 0;
        ClearCracks();
        gameObject.SetActive(true);
        Tint(1f);
    }

    /// <summary>当たった所から、両面にひびを走らせる。傷むほど本数が増えて太く長くなる。</summary>
    void AddCracks(Vector3 point)
    {
        if (cracks == null) cracks = new GameObject($"{name} Cracks");
        var (center, rotation, size) = Footprint;
        var half = size / 2f;
        var local = Quaternion.Inverse(rotation) * (point - center);
        var limit = new Vector2(half.x - 0.03f, half.y - 0.03f);
        var start = new Vector2(Mathf.Clamp(local.x, -limit.x, limit.x), Mathf.Clamp(local.y, -limit.y, limit.y));

        int branches = 3 + damage;
        float width = 0.025f + 0.006f * damage;
        for (int i = 0; i < branches; i++)
        {
            float angle = (360f * i / branches + Random.Range(-25f, 25f)) * Mathf.Deg2Rad;
            var from = start;
            for (int step = 0; step < 3; step++)
            {
                angle += Random.Range(-0.7f, 0.7f); // ぎざぎざに折る
                var to = from + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(0.12f, 0.16f + 0.05f * damage);
                to = new Vector2(Mathf.Clamp(to.x, -limit.x, limit.x), Mathf.Clamp(to.y, -limit.y, limit.y));
                foreach (float side in new[] { -1f, 1f }) // 表と裏
                    Line(center, rotation, from, to, side * (half.z + 0.005f), width * (1f - step * 0.25f));
                from = to;
            }
        }
    }

    void Line(Vector3 center, Quaternion rotation, Vector2 from, Vector2 to, float depth, float width)
    {
        var delta = to - from;
        if (delta.sqrMagnitude < 1e-6f) return;
        var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var collider = line.GetComponent<Collider>(); // ひびは見た目だけ。弾や視線を止めない
        collider.enabled = false;
        Destroy(collider);
        line.transform.SetParent(cracks.transform, false);
        var middle = (from + to) / 2f;
        line.transform.SetPositionAndRotation(center + rotation * new Vector3(middle.x, middle.y, depth),
            rotation * Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg));
        line.transform.localScale = new Vector3(delta.magnitude + width / 2f, width, 0.01f);

        var renderer = line.GetComponent<Renderer>();
        renderer.sharedMaterial = GetComponent<Renderer>().sharedMaterial;
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", new Color(0.05f, 0.03f, 0.02f));
        renderer.SetPropertyBlock(block);
    }

    void ClearCracks()
    {
        if (cracks != null) Destroy(cracks);
        cracks = null;
    }

    void Tint(float brightness)
    {
        var body = GetComponent<Renderer>();
        if (body == null) return;
        var block = new MaterialPropertyBlock();
        var color = body.sharedMaterial.color * brightness;
        color.a = 1f;
        block.SetColor("_BaseColor", color);
        body.SetPropertyBlock(block);
    }

    public Bounds Bounds => GetComponent<Collider>().bounds;

    /// <summary>
    /// 上から見た四角形(中心・向き・大きさ)。
    /// 箱で、縦にまっすぐ立っている(横向きに回しただけ)なら、その向きの四角形。
    /// それ以外(傾いている・箱でない)は、ワールドの軸に沿った範囲。向きや大きさを取り違えて、避け損ねないように。
    /// </summary>
    public (Vector3 center, Quaternion rotation, Vector3 size) Footprint
    {
        get
        {
            if (TryGetComponent<BoxCollider>(out var box) && Vector3.Dot(transform.up, Vector3.up) > 0.999f)
                return (transform.TransformPoint(box.center), Quaternion.Euler(0f, transform.eulerAngles.y, 0f),
                    Vector3.Scale(box.size, transform.lossyScale));
            return (Bounds.center, Quaternion.identity, Bounds.size);
        }
    }

    /// <summary>forwardの向きに進んできたときに隠れる場所(手前側)。standoffは面からの距離。</summary>
    public Vector3 HidePoint(Vector3 forward, float standoff)
    {
        var bounds = Bounds;
        var f = new Vector3(forward.x, 0f, forward.z).normalized;
        // 手前から中心へ線を飛ばして、手前の面を探す(斜めに置いた遮蔽物でも面からの距離が揃う)
        float reach = bounds.extents.magnitude + 1f;
        var face = GetComponent<Collider>().Raycast(new Ray(bounds.center - f * reach, f), out var hit, reach * 2f)
            ? hit.point : bounds.center;
        var point = face - f * standoff;
        point.y = 0f;
        return point;
    }
}
