using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// だるまさんがころんだで、背中を向けている間に押して弾を貯める光の玉。VR本人の画面にだけ映る(手側には見えない)。
/// ・背中を向けるたびに、背中側に新しい玉のセット(count個。色はcolorsからランダム)が出る。振り向くと消える
/// ・照準を玉に合わせてトリガーを押すと、玉は暗くなり、ゲージが baseCharge 発分貯まる(DarumaTurnController.AddCharge)。
///   ボーナスがなくても、全部押せば上限まで貯まる量にしてある
/// ・同じ色を続けて押すと chainBonus 倍、さらに前の玉が近いほど nearBonus 倍。上手いほど、少ない数で貯まる
/// ・続けて押した同じ色の玉どうしは線で結ぶ。線は近いほど太く、続くほど明るい。違う色を押してつながりが切れても、
///   それまでの線は振り向くまで残る(脈打つのは、今つながっている線だけ)
/// ・弾が上限のときは、玉は暗くなって押せない(押した玉と同じ見た目)
/// ・見た目は「光の玉」。白く光る芯、色の光、まわりに広がる光、光の筋、昇っていく光の粒。枠線は付けない。
///   押した玉は、ぱっと広がって消え、小さな残り火になる。照準やHUDより先に描いて、照準を隠さない
/// ・玉は、照準(GazeReticle)と同じやり方で測った、背中側の物(障子など)までの距離に置く。玉に照準を合わせたとき、
///   玉と照準と後ろの物が同じ奥行きになり、スマホVRで二重に見えない
/// ・金の玉(押すと、弾も見張りの持ち時間も満タンになる): HPが半分未満のときに弾が当たるたびに goldenChance で抽選し、当たると次のセットに1個混ざる(1試合1回だけ)。
///   押すと弾が上限まで貯まる。押さずに振り向くと、もう出ない
/// </summary>
[RequireComponent(typeof(DarumaTurnController))]
public class ChargeOrbs : MonoBehaviour
{
    [Header("玉の出方")]
    [Tooltip("1セットの玉の数")]
    [Min(1)] public int count = 8;
    [Tooltip("玉の光の色(朱・青・翠)。インスペクターで見たままの濃さで出る")]
    public Color[] colors =
    {
        new Color(1f, 0.36f, 0.16f),   // 朱
        new Color(0.2f, 0.45f, 1f),    // 青
        new Color(0.16f, 0.78f, 0.4f), // 翠
    };
    [Tooltip("真後ろから左右に何度までに出すか(振り向いた判定の角度より内側にする)")]
    public float spreadYaw = 60f;
    [Tooltip("出す高さの範囲(度。水平が0、上がプラス)")]
    public Vector2 pitchRange = new Vector2(-10f, 30f);
    [Tooltip("玉どうしを最低何度離すか")]
    public float minSeparation = 12f;
    [Tooltip("玉の大きさ(半径。度)")]
    public float orbRadius = 3.5f;
    [Tooltip("照準がこの角度(度)以内なら押せる")]
    public float pressRadius = 4.5f;
    [Tooltip("照準(GazeReticle)が見つからないときの、頭から玉までの距離(頭のローカル座標)。ふだんは照準と同じやり方で、背中側の物までの距離に置く")]
    public float distance = 3f;

    [Header("貯まる量(1で1発)")]
    [Tooltip("1個押したときの量。ボーナスなしで全部押すと、弾が0から上限まで貯まる量(上限÷個数)")]
    public float baseCharge = 0.625f;
    [Tooltip("同じ色を続けて押したときの倍率。2個目、3個目、4個目以降")]
    public float[] chainBonus = { 1.3f, 1.6f, 2f };
    [Tooltip("同じ色を続けて押したとき、前の玉がこの角度(度)以内なら、同じ番号の nearBonus を掛ける。近い順")]
    public float[] nearAngles = { 20f, 35f };
    public float[] nearBonus = { 1.5f, 1.25f };

    [Header("金の玉")]
    [Tooltip("HPが半分未満のときに弾が当たるたびに、金の玉が出る確率")]
    [Range(0f, 1f)] public float goldenChance = 0.1f;
    [Tooltip("金の玉の光の色")]
    public Color goldenColor = new Color(1f, 0.74f, 0.08f);

    [Header("線")]
    [Tooltip("線の太さ(度)。遠い、やや近い、近いの順(nearAngles の段階に合わせる)")]
    public float[] lineWidths = { 0.25f, 0.5f, 0.8f };

    [Header("光")]
    [Tooltip("玉のまわりに広がる光の濃さ")]
    [Range(0f, 1f)] public float glowAlpha = 0.65f;
    [Tooltip("真ん中の光の筋(十字)の濃さ")]
    [Range(0f, 1f)] public float flareAlpha = 0.5f;
    [Tooltip("光の粒が昇って消えるまでの秒数")]
    public float moteSeconds = 1.6f;

    [Header("押した玉と、弾が上限のときの玉")]
    [Tooltip("暗くするときに寄せる色(墨)")]
    public Color inkColor = new Color(0.1f, 0.08f, 0.07f);
    [Tooltip("元の色を墨の色にどれだけ寄せるか(0で元の色のまま)")]
    [Range(0f, 1f)] public float spentDarken = 0.3f;
    [Tooltip("残り火の大きさ(元の何倍か)")]
    public float spentScale = 0.75f;

    struct Orb
    {
        public Vector3 dir;      // 頭から見た向き(ワールド)
        public int color;        // colors の番号。-1 は金の玉
        public bool spent;       // もう押した
        public float pressedAt;
        public float depth;      // 頭から玉までの距離(頭のローカル座標。拡大率を掛けるとm)
    }

    struct Segment
    {
        public int from, to;
        public int level;        // 近さ。0が遠い、大きいほど近い
        public float glow;       // 明るさ 0〜1(つながるほど明るい)
        public bool active;      // 今つながっている。つながりが切れても線は残るが、明るさは変わらず、脈打たない
    }

    DarumaTurnController turn;
    VRAttackController attack;
    VRHealth health;

    readonly List<Orb> orbs = new List<Orb>();
    readonly List<int> chain = new List<int>();          // 今つながっている玉(押した順)
    readonly List<Segment> segments = new List<Segment>();
    bool shown;
    int lastHp = -1;
    bool goldenUsed;    // この試合ではもう当たった
    bool goldenPending; // 次のセットに混ぜる
    int setSeed;        // 光の粒の場所とタイミングを、セットごとに変える
    GazeReticle reticle;

    Transform root;
    Mesh mesh;
    Material material;
    readonly List<Vector3> v = new List<Vector3>();
    readonly List<Color32> c = new List<Color32>();
    readonly List<Vector2> uv = new List<Vector2>();
    readonly List<int> t = new List<int>();
    static Texture2D s_Atlas;

    /// <summary>1個の玉の、このコマの見た目</summary>
    struct Look
    {
        public Vector3 center;
        public float radius;   // 玉の半径(m)
        public Color color;    // 光の色
        public Color ember;    // 残り火の色
        public float lit;      // 光っている度合い 0〜1。押すと、ぱっと広がりながら0になる
        public float litScale; // 光の大きさの倍率
        public float embers;   // 残り火の濃さ 0〜1
        public float flare;    // 光の筋の濃さ
        public int motes;      // 昇っていく光の粒の数
        public float breath;   // ゆっくり明るくなったり暗くなったりする -1〜1
    }
    readonly List<Look> looks = new List<Look>();

    void Awake()
    {
        turn = GetComponent<DarumaTurnController>();
        attack = GetComponent<VRAttackController>();
        reticle = GetComponent<GazeReticle>();
        if (reticle == null) reticle = GetComponentInChildren<GazeReticle>();
    }

    void Start()
    {
        health = FindAnyObjectByType<VRHealth>();
        if (health != null) lastHp = health.Hp;
    }

    void Update()
    {
        TrackHp();
        bool back = turn.isActiveAndEnabled && turn.State == DarumaTurnController.TurnState.Back
            && attack != null && attack.UsesAmmo;
        if (back != shown)
        {
            if (back) NewSet();
            else Clear();
        }
        var head = Head;
        if (!shown || head == null)
        {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            return;
        }

        int hovered = Hovered(head);
        attack.IsTriggerPulled(out bool pressed);
        if (pressed && hovered >= 0) Press(hovered);
        Draw(head, hovered);
    }

    Transform Head => turn.aimer != null && turn.aimer.Head != null ? turn.aimer.Head : transform;

    /// <summary>HPが減ったら、金の玉を抽選する。当たった弾1発(HP1)ごとに1回。HPが戻ったら(次の試合)、また出るようにする</summary>
    void TrackHp()
    {
        if (health == null) return;
        int hp = health.Hp;
        if (hp > lastHp) goldenUsed = goldenPending = false;
        else if (!goldenUsed)
            for (int after = hp; after < lastHp; after++)
                if (after * 2 < health.MaxHp && Random.value < goldenChance)
                {
                    goldenUsed = goldenPending = true;
                    break;
                }
        lastHp = hp;
    }

    void NewSet()
    {
        Clear();
        shown = true;
        setSeed = Random.Range(0, 100000);
        var fieldForward = turn.fieldAnchor != null ? turn.fieldAnchor.forward : Vector3.forward;
        var back = Vector3.ProjectOnPlane(-fieldForward, Vector3.up);
        float backYaw = back.sqrMagnitude > 1e-6f ? Mathf.Atan2(back.x, back.z) * Mathf.Rad2Deg : 180f;

        for (int i = 0; i < count; i++)
        {
            Vector3 dir = Vector3.forward;
            for (int attempt = 0; attempt < 50; attempt++)
            {
                float yaw = backYaw + Random.Range(-spreadYaw, spreadYaw);
                float pitch = Random.Range(pitchRange.x, pitchRange.y);
                dir = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
                if (IsApart(dir)) break; // 離せないときは、最後に選んだ所に置く
            }
            orbs.Add(new Orb { dir = dir, color = Random.Range(0, colors.Length), pressedAt = -1f, depth = DepthAlong(dir) });
        }
        if (goldenPending && orbs.Count > 0)
        {
            int golden = Random.Range(0, orbs.Count);
            var orb = orbs[golden];
            orb.color = -1;
            orbs[golden] = orb;
            goldenPending = false; // 押さずに振り向いたら、もう出ない
        }
    }

    /// <summary>
    /// 頭からdirの向きにある物までの距離(頭のローカル座標)。照準(GazeReticle.UpdateDepth)と同じやり方
    /// (同じ物を見て、同じ上限と下限)で測るので、玉に照準を合わせると、玉と照準が同じ奥行きになる
    /// </summary>
    float DepthAlong(Vector3 dir)
    {
        if (reticle == null) return distance;
        if (!reticle.matchDepth) return reticle.distance;
        var head = Head;
        float scale = Mathf.Max(head.lossyScale.z, 0.0001f);
        var aimer = reticle.aimer != null ? reticle.aimer : turn.aimer;
        LayerMask mask = aimer != null ? aimer.obstacleMask : (LayerMask)~0;
        float world = Physics.Raycast(head.position, dir, out var hit, reticle.maxDepth * scale, mask, QueryTriggerInteraction.Ignore)
            ? hit.distance
            : reticle.maxDepth * scale; // 空など何もない方向
        return Mathf.Clamp(world / scale, reticle.minDepth, reticle.maxDepth);
    }

    bool IsApart(Vector3 dir)
    {
        foreach (var orb in orbs)
            if (Vector3.Angle(orb.dir, dir) < minSeparation) return false;
        return true;
    }

    void Clear()
    {
        shown = false;
        orbs.Clear();
        chain.Clear();
        segments.Clear();
    }

    /// <summary>照準が合っていて押せる玉。なければ -1</summary>
    int Hovered(Transform head)
    {
        if (attack.IsAmmoFull) return -1;
        int best = -1;
        float bestAngle = pressRadius;
        for (int i = 0; i < orbs.Count; i++)
        {
            if (orbs[i].spent) continue;
            float angle = Vector3.Angle(head.forward, orbs[i].dir);
            if (angle > bestAngle) continue;
            best = i;
            bestAngle = angle;
        }
        return best;
    }

    void Press(int index)
    {
        var orb = orbs[index];
        orb.spent = true;
        orb.pressedAt = Time.time;
        orbs[index] = orb;

        if (orb.color < 0)
        {
            BreakChain();
            attack.AddAmmo(attack.maxAmmo); // 上限まで
            turn.RefillWatch();             // 見張りの持ち時間も満タンにする
            return;
        }

        float amount = baseCharge;
        int last = chain.Count > 0 ? chain[chain.Count - 1] : -1;
        if (last >= 0 && orbs[last].color == orb.color)
        {
            int nth = chain.Count + 1; // 同じ色の何個目か
            if (chainBonus.Length > 0) amount *= chainBonus[Mathf.Min(nth - 2, chainBonus.Length - 1)];
            int level = NearLevel(Vector3.Angle(orbs[last].dir, orb.dir), out float bonus);
            amount *= bonus;
            chain.Add(index);
            segments.Add(new Segment { from = last, to = index, level = level, active = true });
            // つながっている線を、つながった数に合わせて明るくする
            float glow = Mathf.Clamp01((chain.Count - 2) / 2f);
            for (int i = 0; i < segments.Count; i++)
                if (segments[i].active)
                {
                    var segment = segments[i];
                    segment.glow = glow;
                    segments[i] = segment;
                }
        }
        else
        {
            BreakChain();
            chain.Add(index);
        }
        turn.AddCharge(amount);
    }

    /// <summary>前の玉からの角度の近さの段階(0が遠い、大きいほど近い)と、そのボーナス</summary>
    int NearLevel(float angle, out float bonus)
    {
        bonus = 1f;
        int steps = Mathf.Min(nearAngles.Length, nearBonus.Length);
        for (int k = 0; k < steps; k++)
            if (angle <= nearAngles[k])
            {
                bonus = nearBonus[k];
                return steps - k;
            }
        return 0;
    }

    /// <summary>つながりを切る。線は振り向くまで残す</summary>
    void BreakChain()
    {
        chain.Clear();
        for (int i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            segment.active = false;
            segments[i] = segment;
        }
    }

    Color ColorOf(int color) => color < 0 ? goldenColor : colors[color];

    void Draw(Transform head, int hovered)
    {
        if (root == null) CreateRenderer();
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        root.SetPositionAndRotation(head.position, Quaternion.identity); // 向きは世界に固定。頭の位置にだけついてくる

        float scale = head.lossyScale.x;
        float tan = Mathf.Tan(orbRadius * Mathf.Deg2Rad);
        float now = Time.time;
        v.Clear(); c.Clear(); uv.Clear(); t.Clear();

        // 玉ごとの見た目を決める
        looks.Clear();
        bool full = attack.IsAmmoFull;
        for (int i = 0; i < orbs.Count; i++)
        {
            var orb = orbs[i];
            float reach = orb.depth * scale;
            var color = ColorOf(orb.color);
            float breath = Mathf.Sin(now * 2.2f + Hash(setSeed + i * 3) * Mathf.PI * 2f);
            var look = new Look
            {
                center = orb.dir * reach,
                radius = reach * tan,
                color = color,
                ember = Color.Lerp(color, inkColor, spentDarken),
                lit = 1f, litScale = 1f + 0.04f * breath, embers = 0f,
                flare = flareAlpha, motes = 2, breath = breath,
            };
            if (orb.spent)
            {
                // 押すと、光がぱっと広がって消え、残り火になる
                float s = 1f - Mathf.Pow(1f - Mathf.Clamp01((now - orb.pressedAt) / 0.3f), 2f);
                look.lit = 1f - s;
                look.litScale = Mathf.Lerp(1f, 1.7f, s);
                look.embers = s;
                look.motes = 0;
            }
            else if (full)
            {
                look.lit = 0f;
                look.embers = 1f;
            }
            else
            {
                if (orb.color < 0)
                {
                    look.litScale *= 1f + 0.08f * Mathf.Sin(now * 6f); // 金の玉は脈打って、粒が多い
                    look.flare = Mathf.Max(look.flare, 0.85f);
                    look.motes = 4;
                }
                if (i == hovered)
                {
                    look.litScale *= 1.2f;
                    look.flare = Mathf.Max(look.flare, 0.8f);
                    look.motes = Mathf.Max(look.motes, 3);
                }
            }
            looks.Add(look);
        }

        // 1. まわりに広がる光(残り火にも、うっすら)
        foreach (var look in looks)
        {
            if (look.lit > 0f)
                AddSprite(look.center, head, look.radius * look.litScale * 2.8f, GlowUV,
                    Fade(Deep(look.color), glowAlpha * (1f + 0.12f * look.breath) * look.lit));
            if (look.embers > 0f)
                AddSprite(look.center, head, look.radius * spentScale * 1.7f, GlowUV, Fade(look.ember, 0.2f * look.embers));
        }

        // 2. 線(玉より先に描いて、玉の下にする)。まわりの光と、明るい芯の2本
        for (int pass = 0; pass < 2; pass++)
            foreach (var segment in segments)
            {
                float width = lineWidths.Length == 0 ? 0.4f : lineWidths[Mathf.Clamp(segment.level, 0, lineWidths.Length - 1)];
                if (segment.active && segment.glow >= 1f) width *= 1f + 0.15f * Mathf.Sin(now * 10f); // 4個以上つながっている間は脈打つ
                var from = orbs[segment.from];
                var to = orbs[segment.to];
                var color = ColorOf(from.color);
                Color lineColor = pass == 0
                    ? Fade(Deep(color), 0.35f + 0.25f * segment.glow)
                    : Fade(Color.Lerp(color, Color.white, 0.45f + 0.35f * segment.glow), 1f);
                AddLine(from.dir, from.depth * scale, to.dir, to.depth * scale, pass == 0 ? width * 3f : width * 1.2f, lineColor);
            }

        // 3. 残り火
        foreach (var look in looks)
            if (look.embers > 0f)
                AddSprite(look.center, head, look.radius * spentScale * 1.1f, SpotUV, Fade(look.ember, 0.95f * look.embers));

        // 4. 光の玉。色の光、明るい層、白い芯の順に重ねる
        foreach (var look in looks)
        {
            if (look.lit <= 0f) continue;
            float r = look.radius * look.litScale;
            AddSprite(look.center, head, r * 1.35f, SpotUV, Fade(look.color, look.lit));
            AddSprite(look.center, head, r * 0.9f, SpotUV, Fade(Color.Lerp(look.color, Color.white, 0.55f), 0.9f * look.lit));
            AddSprite(look.center, head, r * 0.42f, SpotUV, Fade(Color.Lerp(look.color, Color.white, 0.92f), look.lit));
        }

        // 5. 光の筋(ゆっくり回る十字)
        for (int i = 0; i < looks.Count; i++)
        {
            var look = looks[i];
            if (look.lit <= 0f || look.flare <= 0f) continue;
            float angle = (15f + now * 12f + Hash(setSeed + i * 3 + 1) * 90f) * Mathf.Deg2Rad;
            AddSprite(look.center, head, look.radius * look.litScale * 1.6f * (1f + 0.08f * look.breath), StarUV,
                Fade(Color.white, look.flare * look.lit), angle);
        }

        // 6. 昇っていく光の粒
        for (int i = 0; i < looks.Count; i++)
        {
            var look = looks[i];
            if (look.lit <= 0f) continue;
            float r = look.radius;
            for (int k = 0; k < look.motes; k++)
            {
                int key = setSeed + i * 7 + k * 131;
                float time = now / Mathf.Max(moteSeconds, 0.1f) + Hash(key) + k / (float)look.motes;
                int cycle = Mathf.FloorToInt(time);
                float rise = time - cycle; // 0で出て、1で消える
                float x = (Hash(key + cycle * 17) - 0.5f) * 1.2f + 0.15f * Mathf.Sin(rise * Mathf.PI * 2f); // 少し揺れながら昇る
                var center = look.center + (head.right * x + head.up * (0.2f + 1.7f * rise)) * r;
                float size = r * 0.2f * (0.6f + 0.4f * Hash(key + cycle * 29));
                AddSprite(center, head, size, SpotUV, Fade(Color.Lerp(look.color, Color.white, 0.4f), Mathf.Sin(rise * Mathf.PI) * look.lit));
            }
        }

        mesh.Clear();
        mesh.SetVertices(v);
        mesh.SetColors(c);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
    }

    static Color Fade(Color color, float alpha)
    {
        color.a = Mathf.Clamp01(alpha);
        return color;
    }

    /// <summary>まわりの光の色。明るい障子の前でも見えるように、少し濃くする</summary>
    static Color Deep(Color color) => new Color(color.r * 0.82f, color.g * 0.82f, color.b * 0.82f, color.a);

    /// <summary>0〜1の、決まった乱数</summary>
    static float Hash(int n)
    {
        unchecked
        {
            uint x = (uint)n * 747796405u + 2891336453u;
            x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return (x & 0xFFFFFF) / (float)0x1000000;
        }
    }

    // 模様は左右に3つ並べてある。左から、広がる光(なだらかに消える)、ぼかした丸(真ん中半分はくっきり)、光の筋
    static readonly Rect GlowUV = new Rect(0f, 0f, 1f / 3f, 1f);
    static readonly Rect SpotUV = new Rect(1f / 3f, 0f, 1f / 3f, 1f);
    static readonly Rect StarUV = new Rect(2f / 3f, 0f, 1f / 3f, 1f);

    /// <summary>
    /// 頭の方を向いた四角に、模様のuvRectの所を貼る。halfは四角の半分の大きさ。angleで回す(ラジアン)。
    /// 色は、インスペクターで見たままの濃さで出す(リニアの色空間では、そのまま頂点に入れると薄く見える。DarumaHudと同じ)
    /// </summary>
    void AddSprite(Vector3 center, Transform head, float half, Rect uvRect, Color color, float angle = 0f)
    {
        float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
        var right = (head.right * cos + head.up * sin) * half;
        var up = (head.up * cos - head.right * sin) * half;
        int i = v.Count;
        v.Add(center - right - up); uv.Add(new Vector2(uvRect.xMin, uvRect.yMin));
        v.Add(center - right + up); uv.Add(new Vector2(uvRect.xMin, uvRect.yMax));
        v.Add(center + right + up); uv.Add(new Vector2(uvRect.xMax, uvRect.yMax));
        v.Add(center + right - up); uv.Add(new Vector2(uvRect.xMax, uvRect.yMin));
        var col = Shown(color);
        c.Add(col); c.Add(col); c.Add(col); c.Add(col);
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
        t.Add(i); t.Add(i + 2); t.Add(i + 3);
    }

    /// <summary>
    /// 頭から向きdirA・距離raにある玉から、向きdirB・距離rbにある玉への線。見た目の太さは、どこでも widthDeg 度にする。
    /// 玉は後ろの物までの距離に置くので、片方が障子、片方が空の方向だと、両端の距離が何十倍も違う。
    /// 1本の四角で描くと近い側が極端に太くなるので、線を細かく分け、それぞれの所の距離に合わせた太さにする。
    /// ぼかした丸の真ん中の横一列を幅の方向に貼るので、真ん中の半分はくっきり、外側はぼんやり消える
    /// </summary>
    void AddLine(Vector3 dirA, float ra, Vector3 dirB, float rb, float widthDeg, Color color)
    {
        float phi = Vector3.Angle(dirA, dirB) * Mathf.Deg2Rad;
        var normal = Vector3.Cross(dirA, dirB); // 頭と2つの玉を通る面に垂直 = 頭から見た線の幅の向き
        if (phi < 1e-4f || normal.sqrMagnitude < 1e-10f || ra <= 0f || rb <= 0f) return;
        normal.Normalize();
        // 分ける数: 隣どうしの距離の違いが1割ほどに収まるように。曲がりが大きいときも、10度ごとには分ける
        float ratio = Mathf.Max(ra, rb) / Mathf.Min(ra, rb);
        int pieces = Mathf.Clamp(Mathf.Max(Mathf.CeilToInt(Mathf.Log(ratio) / Mathf.Log(1.1f)), Mathf.CeilToInt(phi * Mathf.Rad2Deg / 10f)), 1, 40);
        float tanWidth = Mathf.Tan(widthDeg * Mathf.Deg2Rad);
        float sinPhi = Mathf.Sin(phi);
        var col = Shown(color);
        float middle = SpotUV.center.y;
        int first = v.Count;
        for (int k = 0; k <= pieces; k++)
        {
            float f = k / (float)pieces;
            float angle = phi * f;
            // 頭から見てaから angle だけ進んだ向きにある、2つの玉を結ぶまっすぐな線の上の点までの距離
            float r = ra * rb * sinPhi / (ra * Mathf.Sin(angle) + rb * Mathf.Sin(phi - angle));
            var point = Vector3.Slerp(dirA, dirB, f) * r;
            var side = normal * (r * tanWidth); // ぼかす分も入れて、幅の2倍
            v.Add(point - side); uv.Add(new Vector2(SpotUV.xMin, middle)); c.Add(col);
            v.Add(point + side); uv.Add(new Vector2(SpotUV.xMax, middle)); c.Add(col);
            if (k == 0) continue;
            int i = first + (k - 1) * 2;
            t.Add(i); t.Add(i + 1); t.Add(i + 3);
            t.Add(i); t.Add(i + 3); t.Add(i + 2);
        }
    }

    static Color32 Shown(Color color) => QualitySettings.activeColorSpace == ColorSpace.Linear ? (Color32)color.linear : (Color32)color;

    void CreateRenderer()
    {
        root = new GameObject("Charge Orbs").transform;
        root.gameObject.layer = PCVRControl.VROnlyLayer; // 手側のカメラには映さない
        mesh = new Mesh { name = "Charge Orbs" };
        mesh.MarkDynamic();
        root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        material = VRHudUtil.CreateOverlayMaterial(); // 壁などに隠れず、いつも手前に描く
        // 照準(GazeReticle)や弾の数などのHUD、視界の端(VRVignette)より先に描いて、その下にする。
        // 同じ順番だと距離で前後が決まり、照準が玉より奥になると、玉に塗りつぶされる
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Overlay - 10;
        material.mainTexture = AtlasTexture();
        var renderer = root.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    /// <summary>
    /// 白だけで描いた模様(濃さは透明度。色は頂点で付ける)。左から:
    /// 広がる光: 真ん中から外へなだらかに消える
    /// ぼかした丸: 真ん中半分はくっきり、外側でぼんやり消える
    /// 光の筋: 細い4本の光の筋と、明るい芯
    /// </summary>
    static Texture2D AtlasTexture()
    {
        if (s_Atlas != null) return s_Atlas;
        const int size = 128; // 1つ分の大きさ
        const int width = size * 3;
        s_Atlas = new Texture2D(width, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Charge Orb Atlas" };
        var pixels = new Color32[width * size];
        float half = size / 2f;
        const float k = 4.5f;
        float edge = Mathf.Exp(-k);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f - half, y + 0.5f - half) / half; // -1〜1、上がプラス
                float r = p.magnitude;
                int row = y * width;

                float glow = Mathf.Clamp01((Mathf.Exp(-k * r * r) - edge) / (1f - edge));
                pixels[row + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(glow * 255f));

                float spot = r <= 0.5f ? 1f : r >= 1f ? 0f : Mathf.Pow(1f - (r - 0.5f) / 0.5f, 2f);
                pixels[row + size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(spot * 255f));

                float ax = Mathf.Abs(p.x), ay = Mathf.Abs(p.y);
                float rays = Mathf.Max(Mathf.Exp(-ay * 24f) * Mathf.Pow(Mathf.Clamp01(1f - ax), 1.5f),
                                       Mathf.Exp(-ax * 24f) * Mathf.Pow(Mathf.Clamp01(1f - ay), 1.5f));
                float star = Mathf.Clamp01(rays + Mathf.Exp(-r * r * 30f));
                if (ax >= 0.99f || ay >= 0.99f) star = 0f; // 隣の模様ににじまないように
                pixels[row + size * 2 + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(star * 255f));
            }
        s_Atlas.SetPixels32(pixels);
        s_Atlas.Apply();
        return s_Atlas;
    }

    void OnDisable()
    {
        Clear();
        if (root != null) root.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}
