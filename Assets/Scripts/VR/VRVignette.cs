using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// だるまの視界の端の色。真ん中は透明で、外へ行くほど濃くなる。
/// ・見張りの持ち時間が減ると端が暗くなりはじめ、使い切る(目が疲れて手側が見えなくなる)と大きく暗くなる
/// ・撃たれてHPが減ると、撃たれた方の端が赤く光ってすぐ消える。右から撃たれたら右、正面(や真後ろ)からなら両側
///   (向きが分からないときは、まわり全部)
/// VRでは画面に重ねるUIが使えないので、DarumaHudと同じく頭の子に置いたメッシュで描く。
/// DarumaHudが自分で付けるので、シーンに置かなくてよい。
/// </summary>
public class VRVignette : MonoBehaviour
{
    public DarumaTurnController turn;
    [Tooltip("turnの頭の代わりに使う頭(だるまの目の映像をほかのPCで出すとき)")]
    public Transform head;
    /// <summary>目の疲れぐあいをほかから入れる(だるまの目の映像をほかのPCで出すとき)。watchは持ち時間の残り0〜1。nullならturnから読む。</summary>
    public System.Func<(bool facing, bool tired, float watch)> stateSource;
    public VRHealth health;

    [Header("形（頭のローカル座標。distanceの所に描く）")]
    public float distance = 1f;
    [Tooltip("ここより内側は透明")]
    public float innerRadius = 0.45f;
    [Tooltip("ここから外は一番濃い")]
    public float outerRadius = 0.95f;

    [Header("目が疲れる")]
    [Tooltip("持ち時間の残りがこの割合を切ると、端が暗くなりはじめる")]
    [Range(0f, 1f)] public float warnFrom = 0.4f;
    [Tooltip("目が疲れる直前の暗さ（VRHudColors.vignetteTiredの濃さに対する割合）")]
    [Range(0f, 1f)] public float warnStrength = 0.35f;
    [Tooltip("暗さが変わる速さ（1秒あたり）")]
    public float fadeSpeed = 4f;

    [Header("撃たれた")]
    [Tooltip("赤が消えるまでの秒数")]
    public float damageSeconds = 0.8f;
    [Tooltip("HPが減る何秒前までにぶつかった弾を、撃たれた向きとみなすか(オンラインではHPが少し遅れて届く)")]
    public float directionWindow = 1.5f;

    // 色は VRHudColors にまとめてある
    static VRHudColors C => VRHudColors.Current;

    const int Segments = 48;
    const float FarRadius = 6f; // 視野の外まで塗る

    Transform hud;
    Mesh mesh;
    Camera headCamera;
    float dark;      // 今の暗さ 0〜1
    float damageAt = float.NegativeInfinity;
    float redLeft = 1f, redRight = 1f; // 撃たれた向きから決まる、左右の赤の強さ
    readonly List<Vector3> v = new List<Vector3>();
    readonly List<Color32> c = new List<Color32>();
    readonly List<int> t = new List<int>();

    void OnEnable() => RenderPipelineManager.beginCameraRendering += ShowToHeadOnly;
    void OnDisable() => RenderPipelineManager.beginCameraRendering -= ShowToHeadOnly;

    void Start()
    {
        if (turn == null) turn = GetComponent<DarumaTurnController>();
        if (health == null) health = FindAnyObjectByType<VRHealth>();
        if (health != null) health.Damaged += OnDamaged;
    }

    void OnDestroy()
    {
        if (health != null) health.Damaged -= OnDamaged;
        if (hud != null) Destroy(hud.gameObject);
        if (mesh != null) Destroy(mesh);
    }

    void OnDamaged()
    {
        damageAt = Time.time;
        (redLeft, redRight) = (1f, 1f);
        if (hud == null || Time.time - health.LastStruckTime > directionWindow) return;
        // 弾が来た方(進む向きの逆)を、頭から見た左右に直す。右が+1、正面と真後ろは0
        var from = hud.parent.InverseTransformDirection(-health.LastStruckDirection);
        from.y = 0f;
        if (from.sqrMagnitude < 1e-6f) return;
        float side = from.normalized.x;
        (redLeft, redRight) = (Mathf.Clamp01(1f - side), Mathf.Clamp01(1f + side));
    }

    void LateUpdate()
    {
        if (hud == null && !Create()) return;

        dark = Mathf.MoveTowards(dark, TargetDark(), fadeSpeed * Time.deltaTime);
        float red = 1f - Mathf.Clamp01((Time.time - damageAt) / damageSeconds);
        red *= red; // 光った直後が強く、すっと消える

        // 暗さも赤もなければ描かない
        bool show = C.vignetteTired.a * dark > 0.001f || C.vignetteDamage.a * red > 0.001f;
        hud.gameObject.SetActive(show);
        if (!show) return;

        v.Clear(); c.Clear(); t.Clear();
        for (int i = 0; i < Segments; i++)
        {
            Vector3 d0 = Direction(i), d1 = Direction(i + 1);
            Color32 full0 = Mix(red, d0.x), full1 = Mix(red, d1.x);
            Color32 clear0 = Transparent(full0), clear1 = Transparent(full1);
            // 内側(透明)から外側(濃い)へのぼかしと、その外の塗りつぶし
            Band(d0 * innerRadius, d0 * outerRadius, d1 * outerRadius, d1 * innerRadius, clear0, full0, full1, clear1);
            Band(d0 * outerRadius, d0 * FarRadius, d1 * FarRadius, d1 * outerRadius, full0, full0, full1, full1);
        }
        VRHudUtil.Apply(mesh, v, c, t);
    }

    /// <summary>横の位置x(左-1〜右+1)の端の色。暗さの上に、撃たれた方ほど強い赤を重ねる。</summary>
    Color Mix(float red, float x)
    {
        var color = C.vignetteTired;
        color.a *= dark;
        float a = C.vignetteDamage.a * red * Mathf.Lerp(redLeft, redRight, (x + 1f) * 0.5f);
        if (a <= 0f) return color;
        float outA = a + color.a * (1f - a);
        return new Color(
            (C.vignetteDamage.r * a + color.r * color.a * (1f - a)) / outA,
            (C.vignetteDamage.g * a + color.g * color.a * (1f - a)) / outA,
            (C.vignetteDamage.b * a + color.b * color.a * (1f - a)) / outA,
            outA);
    }

    static Color32 Transparent(Color32 color)
    {
        color.a = 0;
        return color;
    }

    /// <summary>目の疲れぐあいから決まる暗さ。疲れたら1、持ち時間が減ってきたら少し。</summary>
    float TargetDark()
    {
        if (MatchJudge.IsOver) return 0f;
        if (stateSource != null)
        {
            var (facing, tired, watch) = stateSource();
            if (tired) return 1f;
            if (!facing || warnFrom <= 0f) return 0f;
            return warnStrength * Mathf.Clamp01(1f - watch / warnFrom);
        }
        if (turn == null || !turn.isActiveAndEnabled) return 0f;
        if (turn.IsTired) return 1f;
        if (!turn.IsFacingField || turn.watchAllowance <= 0f || warnFrom <= 0f) return 0f;
        return warnStrength * Mathf.Clamp01(1f - turn.WatchTimeLeft01 / warnFrom);
    }

    static Vector3 Direction(int i)
    {
        float a = Mathf.PI * 2f * i / Segments;
        return new Vector3(Mathf.Cos(a), Mathf.Sin(a));
    }

    void Band(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Color32 ca, Color32 cb, Color32 cd, Color32 ce)
    {
        int i = v.Count;
        v.Add(a); v.Add(b); v.Add(d); v.Add(e);
        c.Add(ca); c.Add(cb); c.Add(cd); c.Add(ce);
        t.Add(i); t.Add(i + 1); t.Add(i + 2);
        t.Add(i); t.Add(i + 2); t.Add(i + 3);
    }

    bool Create()
    {
        Transform head = turn != null && turn.aimer != null ? turn.aimer.Head : this.head;
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (head == null) return false;

        var material = VRHudUtil.CreateOverlayMaterial();
        material.renderQueue = (int)RenderQueue.Overlay - 1; // 弾の数などのHUDより奥
        hud = VRHudUtil.CreateHudObject("Daruma Vignette", head, material, out mesh).transform;
        hud.localPosition = new Vector3(0f, 0f, distance);
        headCamera = head.GetComponentInParent<Camera>();
        return true;
    }

    // だるまの頭の前に大きく置くので、手の側のカメラ(PC1台で遊ぶとき)には映さない
    void ShowToHeadOnly(ScriptableRenderContext context, Camera camera)
    {
        if (hud == null) return;
        var renderer = hud.GetComponent<MeshRenderer>();
        renderer.forceRenderingOff = headCamera != null && camera != headCamera;
    }
}
