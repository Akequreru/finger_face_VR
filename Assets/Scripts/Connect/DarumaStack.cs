using UnityEngine;

/// <summary>
/// だるま落としの段。VRのHPが tierHpRatio(20%) 減るごとに、一番下の段が壊れる。
/// 壊れてから warnSeconds の間は、VRに「落ちる」と警告を出し(DropWarning)、壊れた段は手の側から見て揺れる。
/// そのあと段が横に抜けて、上に乗っているもの(残りの段、だるまのモデル、VRの目、手の側の弾が当たる判定)が1段分落ちる。
/// 次に壊れる段(一番下)には、削れ具合に合わせてヒビが入り、暗くなる。壊れたら全面にヒビが入る。
/// HPは全端末でそろっている(オンラインではホストから届く)ので、各端末がHPから決める。通信は増やさない。
/// 段は、指定がなければステージの VRObjects/VRAvatar/Body の下から探す。見つからなければ何もしない。
/// VRFigureと同じ物に付ける(なければVRFigureが付ける)。段もヒビも、VR本人の画面には映らない(段のレイヤーのまま)。
/// </summary>
public class DarumaStack : MonoBehaviour
{
    [Tooltip("下から順の段。空なら VRObjects/VRAvatar/Body の下から探す")]
    [SerializeField] Transform[] tiers;
    [Tooltip("HPがこの割合減るごとに、一番下の段が1つ抜ける")]
    [Range(0.05f, 0.5f)]
    [SerializeField] float tierHpRatio = 0.2f;

    [Header("抜けるときの動き")]
    [Tooltip("段が壊れてから、抜けて落ち始めるまでの秒数。この間、VRに警告を出す")]
    [SerializeField] float warnSeconds = 1.5f;
    [Tooltip("警告の間、壊れた段が左右に揺れる幅(m)。0なら揺れない")]
    [SerializeField] float shakeWidth = 0.06f;
    [Tooltip("抜けた段が横に飛んでいって消えるまでの秒数")]
    [SerializeField] float knockSeconds = 0.35f;
    [Tooltip("段が抜け始めてから、上が落ち始めるまでの秒数")]
    [SerializeField] float dropDelay = 0.08f;
    [Tooltip("上が1段分落ちる秒数。VRの目も同じように下がる(だんだん速くなって、着いたら止まる)")]
    [SerializeField] float dropSeconds = 0.3f;

    [Header("ヒビ")]
    [Tooltip("1段が抜けるまでに入るヒビの数。その段の削れ具合に合わせて、1つずつ増える")]
    [SerializeField] int crackSteps = 6;
    [SerializeField] Color crackColor = new Color(0.05f, 0.03f, 0.02f);
    [Tooltip("抜ける直前の段の明るさ(削れるほど、ここまで暗くなる)")]
    [Range(0f, 1f)]
    [SerializeField] float damagedBrightness = 0.6f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    static readonly int ColorId = Shader.PropertyToID("_Color");

    /// <summary>VRの目(カメラ)。段と一緒に下がる。VRFigureが入れる</summary>
    public Transform Head { get; set; }

    /// <summary>壊れた段の数(警告中・抜けている途中も含む)</summary>
    public int Removed => removed;

    /// <summary>壊れた段が抜けて落ち始めるまでの秒数。警告中でなければ -1</summary>
    public float DropIn
    {
        get
        {
            if (!enabled || removed == 0) return -1f;
            float left = KnockTime(removed - 1) - Time.time;
            return left > 0f ? left : -1f;
        }
    }

    /// <summary>抜けた段の分、VRの目が元の高さから下がっている量(m)。落ちている途中は途中の量</summary>
    public float Fallen => FallenBelow(removed);

    VRHealth health;
    CapsuleCollider hitbox;
    float hitboxHeight;
    Vector3 hitboxCenter;
    Renderer[] renderers;     // 段ごとの見た目
    Vector3[] tierBase;       // 段の元の位置
    float[] bottoms;          // 段の下の高さ。最後は一番上の段に乗っているもの(だるま)の下
    Transform[] riders;       // 一番上に乗っているもの(VRFigureの子。だるまのモデル)
    Vector3[] riderBase;
    Vector3 headBase;
    Vector3 side;             // 段が飛んでいく向き(手の側から見て横)

    int removed;
    float[] brokeAt;          // 壊れた時刻。最初から抜けていた段は -∞
    float applied = -1f;      // 最後に動かした下がり量

    Transform[] crackRoots;   // 段ごとのヒビの入れ物
    int[] crackCounts;
    float[] tint;             // 段ごとの今の明るさ
    MaterialPropertyBlock block;

    void Start()
    {
        health = GetComponent<VRHealth>();
        if (tiers == null || tiers.Length == 0) tiers = FindTiers();
        if (health == null || tiers.Length == 0)
        {
            enabled = false; // 段のないステージ(仮の姿のだるま)
            return;
        }

        int n = tiers.Length;
        renderers = new Renderer[n];
        for (int i = 0; i < n; i++) renderers[i] = tiers[i].GetComponentInChildren<Renderer>();
        System.Array.Sort(renderers, tiers, new BottomOrder()); // 下から順
        tierBase = System.Array.ConvertAll(tiers, t => t.position);
        bottoms = new float[n + 1];
        for (int i = 0; i < n; i++) bottoms[i] = Bottom(i);
        bottoms[n] = TopOfStack();

        riders = new Transform[transform.childCount];
        riderBase = new Vector3[riders.Length];
        for (int i = 0; i < riders.Length; i++)
        {
            riders[i] = transform.GetChild(i);
            riderBase[i] = riders[i].localPosition;
        }
        if (TryGetComponent(out hitbox))
        {
            hitboxHeight = hitbox.height;
            hitboxCenter = hitbox.center;
        }
        if (Head != null) headBase = Head.position;

        var turn = FindAnyObjectByType<DarumaTurnController>(FindObjectsInactive.Include);
        var toHand = turn != null && turn.fieldAnchor != null ? turn.fieldAnchor.forward : Vector3.back;
        toHand = Vector3.ProjectOnPlane(toHand, Vector3.up).normalized;
        if (toHand.sqrMagnitude < 0.5f) toHand = Vector3.back;
        side = Vector3.Cross(Vector3.up, toHand);

        brokeAt = new float[n];
        crackRoots = new Transform[n];
        crackCounts = new int[n];
        tint = new float[n];
        for (int i = 0; i < n; i++) tint[i] = 1f;
        block = new MaterialPropertyBlock();

        // 途中から入ったときなどは、もう抜けている段を、警告も動きもなしで消しておく
        for (int target = Target(out _); removed < target; removed++) brokeAt[removed] = float.NegativeInfinity;
        Apply();
    }

    void Update()
    {
        int target = Target(out float progress);
        if (target < removed) Restore(target);
        // 1段ずつ順に壊す。前の段の上が落ちきってから、次の段が壊れる(警告を重ねない)
        if (removed < target && (removed == 0 || Time.time >= KnockTime(removed - 1) + Mathf.Max(knockSeconds, dropDelay + dropSeconds)))
            brokeAt[removed++] = Time.time;
        UpdateCracks(target, progress);
        Apply();
    }

    /// <summary>段iが抜け始める時刻(壊れて、警告が終わったとき)</summary>
    float KnockTime(int i) => brokeAt[i] + warnSeconds;

    /// <summary>今のHPなら何段壊れているか。progressは、次に壊れる段の削れ具合(0〜1)</summary>
    int Target(out float progress)
    {
        progress = 0f;
        if (health.MaxHp <= 0) return 0;
        float lost = Mathf.Clamp01((health.MaxHp - health.Hp) / (float)health.MaxHp) / tierHpRatio;
        int count = Mathf.Min(tiers.Length, Mathf.FloorToInt(lost + 1e-4f));
        if (count < tiers.Length) progress = Mathf.Clamp01(lost - count);
        return count;
    }

    /// <summary>HPが戻った(次の試合など)。抜けた段を、動きなしで戻す</summary>
    void Restore(int target)
    {
        for (int i = target; i < removed; i++)
        {
            tiers[i].gameObject.SetActive(true);
            tiers[i].position = tierBase[i];
        }
        removed = target;
        applied = -1f;
    }

    void Apply()
    {
        float now = Time.time;
        for (int i = 0; i < tiers.Length; i++)
        {
            if (i >= removed)
            {
                tiers[i].position = tierBase[i] + Vector3.down * FallenBelow(removed);
                continue;
            }
            var below = tierBase[i] + Vector3.down * FallenBelow(i);
            float knock = KnockTime(i);
            if (now < knock)
            {
                // 警告中: 壊れた段が揺れる。落ちる直前ほど大きく
                float rate = 1f - (knock - now) / Mathf.Max(warnSeconds, 1e-3f);
                tiers[i].position = below + side * (Mathf.Sin(now * 2f * Mathf.PI * 14f) * shakeWidth * Mathf.Lerp(0.4f, 1f, rate));
                continue;
            }
            // 抜けた段: 横に飛んでいって消える
            float t = (now - knock) / Mathf.Max(knockSeconds, 1e-3f);
            if (t >= 1f)
            {
                if (tiers[i].gameObject.activeSelf) tiers[i].gameObject.SetActive(false);
                continue;
            }
            float away = 1f - (1f - t) * (1f - t); // はじめが速い
            float radius = renderers[i] != null ? Mathf.Max(renderers[i].bounds.extents.x, renderers[i].bounds.extents.z) : 2f;
            var direction = i % 2 == 0 ? side : -side; // 左右交互
            tiers[i].position = below + direction * (radius * 2.5f * away);
        }
        for (int i = 0; i < tiers.Length; i++)
            if (crackRoots[i] != null)
            {
                if (!tiers[i].gameObject.activeSelf) ClearCracks(i);
                else crackRoots[i].position = tiers[i].position;
            }

        float fallen = FallenBelow(removed);
        if (Mathf.Approximately(fallen, applied)) return;
        applied = fallen;
        for (int i = 0; i < riders.Length; i++)
            if (riders[i] != null) riders[i].localPosition = riderBase[i] + Vector3.down * fallen; // VRFigureは左右に回るだけなので、上下はそのまま
        if (hitbox != null)
        {
            // 手の側の弾が当たる判定も低くする。VRの目は中に入ったまま(中から出る視線はさえぎらない)
            hitbox.height = Mathf.Max(hitbox.radius * 2f, hitboxHeight - fallen);
            hitbox.center = hitboxCenter + Vector3.down * (fallen / 2f);
        }
        if (Head != null) Head.position = headBase + Vector3.down * fallen;
    }

    /// <summary>段countより下の段が抜けた分、上のものが下がった量。落ちている途中なら途中の量</summary>
    float FallenBelow(int count)
    {
        float fallen = 0f;
        for (int i = 0; i < count && i < removed; i++)
        {
            float t = Mathf.Clamp01((Time.time - KnockTime(i) - dropDelay) / Mathf.Max(dropSeconds, 1e-3f));
            fallen += (bottoms[i + 1] - bottoms[i]) * t * t; // だんだん速く落ちる
        }
        return fallen;
    }

    void UpdateCracks(int target, float progress)
    {
        int want = progress > 0f ? Mathf.Clamp(Mathf.CeilToInt(progress * crackSteps - 1e-3f), 0, crackSteps) : 0;
        for (int i = 0; i < tiers.Length; i++)
        {
            if (i < target)
            {
                // 壊れた段(消えるまで): 全面にヒビが入る
                if (tiers[i].gameObject.activeSelf)
                    while (crackCounts[i] < crackSteps) AddCrack(i, crackCounts[i]++);
                SetTint(i, damagedBrightness);
                continue;
            }
            if (i > target) { ClearCracks(i); SetTint(i, 1f); continue; }
            if (crackCounts[i] > want) ClearCracks(i); // HPが戻った
            while (crackCounts[i] < want) AddCrack(i, crackCounts[i]++);
            SetTint(i, Mathf.Lerp(1f, damagedBrightness, progress));
        }
    }

    void SetTint(int i, float brightness)
    {
        var r = renderers[i];
        if (r == null || Mathf.Approximately(tint[i], brightness)) return;
        tint[i] = brightness;
        block.Clear(); // 空にすると、材質の色に戻る
        if (brightness < 1f && r.sharedMaterial != null)
        {
            var color = r.sharedMaterial.color * brightness;
            color.a = 1f;
            block.SetColor(BaseColorId, color);
            block.SetColor(ColorId, color);
        }
        r.SetPropertyBlock(block);
    }

    /// <summary>段の側面の、手の側から見える方に、ひびを1つ走らせる。同じ段の同じ番号なら、どの端末でも同じ形になる</summary>
    void AddCrack(int tier, int index)
    {
        var r = renderers[tier];
        if (r == null) return;
        if (crackRoots[tier] == null)
        {
            crackRoots[tier] = new GameObject($"{tiers[tier].name} Cracks").transform;
            crackRoots[tier].position = tiers[tier].position;
        }
        var bounds = r.bounds;
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.02f; // 角ばった円柱でも埋まらないように、少し外に
        float low = bounds.min.y + 0.05f, high = bounds.max.y - 0.05f;
        var random = new System.Random(tier * 7919 + index * 104729 + 17);
        float Next() => (float)random.NextDouble();

        // 位置は(側面に沿った長さ, 高さ)で考える。手の側を向いた面の左右65°以内から始める
        var toHand = Vector3.Cross(side, Vector3.up);
        float front = Mathf.Atan2(toHand.x, toHand.z);
        var start = new Vector2((front + Mathf.Lerp(-65f, 65f, Next()) * Mathf.Deg2Rad) * radius,
            Mathf.Lerp(Mathf.Lerp(low, high, 0.25f), Mathf.Lerp(low, high, 0.75f), Next()));
        int branches = 3 + Mathf.Min(index, 2);
        float width = 0.07f + 0.01f * index;
        for (int b = 0; b < branches; b++)
        {
            float angle = 2f * Mathf.PI * b / branches + (Next() - 0.5f) * 0.9f;
            var from = start;
            for (int step = 0; step < 3; step++)
            {
                angle += (Next() - 0.5f) * 1.4f; // ぎざぎざに折る
                var to = from + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Mathf.Lerp(0.25f, 0.45f, Next());
                to.y = Mathf.Clamp(to.y, low, high);
                Line(tier, bounds.center, radius, from, to, width * (1f - step * 0.25f));
                from = to;
            }
        }
    }

    void Line(int tier, Vector3 center, float radius, Vector2 from, Vector2 to, float width)
    {
        Vector3 Point(Vector2 p) => new Vector3(center.x + Mathf.Sin(p.x / radius) * radius, p.y, center.z + Mathf.Cos(p.x / radius) * radius);
        var delta = Point(to) - Point(from);
        if (delta.sqrMagnitude < 1e-6f) return;
        var middle = (from + to) / 2f;
        var normal = new Vector3(Mathf.Sin(middle.x / radius), 0f, Mathf.Cos(middle.x / radius));

        var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var collider = line.GetComponent<Collider>(); // ひびは見た目だけ。弾や視線を止めない
        collider.enabled = false;
        Destroy(collider);
        line.layer = renderers[tier].gameObject.layer; // 段と同じく、VR本人の画面には映さない
        line.transform.SetPositionAndRotation(Point(middle), Quaternion.LookRotation(normal, Vector3.Cross(normal, delta.normalized)));
        line.transform.localScale = new Vector3(delta.magnitude + width / 2f, width, 0.02f);
        line.transform.SetParent(crackRoots[tier], true);

        var lineRenderer = line.GetComponent<Renderer>();
        lineRenderer.sharedMaterial = renderers[tier].sharedMaterial;
        lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var lineBlock = new MaterialPropertyBlock();
        lineBlock.SetColor(BaseColorId, crackColor);
        lineBlock.SetColor(ColorId, crackColor);
        lineRenderer.SetPropertyBlock(lineBlock);
    }

    void ClearCracks(int tier)
    {
        if (crackRoots[tier] != null) Destroy(crackRoots[tier].gameObject);
        crackRoots[tier] = null;
        crackCounts[tier] = 0;
    }

    void OnDestroy()
    {
        if (crackRoots == null) return;
        for (int i = 0; i < crackRoots.Length; i++)
            if (crackRoots[i] != null) Destroy(crackRoots[i].gameObject);
    }

    float Bottom(int i) => renderers[i] != null ? renderers[i].bounds.min.y : tiers[i].position.y;

    /// <summary>一番上の段に乗っているもの(だるまのモデル)の下の高さ。なければ段の間隔から決める</summary>
    float TopOfStack()
    {
        int last = tiers.Length - 1;
        float spacing = last > 0 ? (bottoms[last] - bottoms[0]) / last
            : renderers[0] != null ? renderers[0].bounds.size.y : 1f;
        float top = float.PositiveInfinity;
        for (int i = 0; i < transform.childCount; i++)
            foreach (var r in transform.GetChild(i).GetComponentsInChildren<Renderer>())
                top = Mathf.Min(top, r.bounds.min.y);
        return top > bottoms[last] + spacing * 0.5f && top < bottoms[last] + spacing * 2f ? top : bottoms[last] + spacing;
    }

    static Transform[] FindTiers()
    {
        var avatar = GameObject.Find("VRAvatar");
        var body = avatar != null ? avatar.transform.Find("Body") : null;
        if (body == null) return new Transform[0];
        var found = new System.Collections.Generic.List<Transform>();
        foreach (Transform child in body)
            if (child.GetComponentInChildren<Renderer>() != null) found.Add(child);
        return found.ToArray();
    }

    class BottomOrder : System.Collections.Generic.IComparer<Renderer>
    {
        public int Compare(Renderer a, Renderer b) =>
            (a != null ? a.bounds.min.y : 0f).CompareTo(b != null ? b.bounds.min.y : 0f);
    }
}
