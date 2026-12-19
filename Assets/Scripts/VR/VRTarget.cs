using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

/// <summary>
/// VRプレイヤーが狙える相手（Displayプレイヤー）に付ける目印。
/// 視線判定に使うので、本体か子にColliderが必要。
/// だるまさんがころんだ用に、動いている速さも測る。
/// グー（隠れる動作）が遅れて「バレた」相手は、VRの画面にだけ壁越しに映す。
/// </summary>
public class VRTarget : MonoBehaviour
{
    static readonly List<VRTarget> s_Active = new List<VRTarget>();

    /// <summary>シーン上で有効なターゲット一覧</summary>
    public static IReadOnlyList<VRTarget> Active => s_Active;

    [Tooltip("狙う基準点（体の中心など）。未設定なら自分の位置")]
    public Transform aimPoint;

    [Header("見た目の反応")]
    [Tooltip("色を変えるRenderer。未設定なら子から自動取得")]
    public Renderer[] renderers;
    public Color normalColor = new Color(0.2f, 0.6f, 1f);
    public Color aimedColor = new Color(1f, 0.6f, 0.1f);
    public Color hitColor = Color.red;
    [Tooltip("バレたとき（グーが遅れた・見張り中にグーを出さずに動いた）の色。半透明にして、VRの画面に壁越しに映す")]
    [FormerlySerializedAs("spottedColor")]
    public Color revealedColor = new Color(0.8f, 0.2f, 1f, 0.5f);
    public float hitFlashTime = 0.2f;

    [Header("VRの弾の当たり判定")]
    [Tooltip("体の半径（m）。VRの弾の通り道が、この半径と弾の半径を足した距離まで近づくと当たる。体は足元（この物の位置）から狙う基準点までの縦の線とみなす")]
    public float bodyRadius = 0.45f;

    [Header("動きの判定（だるまさんがころんだ）")]
    [Tooltip("速さの平滑化の強さ（大きいほど今の速さにすぐ追従する）")]
    public float speedSmoothing = 20f;

    [Header("イベント")]
    public UnityEvent onHit = new UnityEvent();
    [Tooltip("バレたとき")]
    public UnityEvent onRevealed = new UnityEvent();

    static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor"); // URP Lit
    static readonly int s_ColorId = Shader.PropertyToID("_Color");         // Built-in / Unlit

    static Material s_SilhouetteMaterial;

    MaterialPropertyBlock _block;
    readonly List<GameObject> _silhouette = new List<GameObject>();
    readonly List<Mesh> _tinted = new List<Mesh>(); // 壁越しの姿のために作った写し
    float _flashEndTime;
    Color _flashColor;
    Vector3 _lastPosition;
    bool _hasLastPosition;

    public Vector3 AimPosition => aimPoint != null ? aimPoint.position : transform.position;
    public bool IsAimed { get; private set; }
    public int HitCount { get; private set; }
    public int RevealedCount { get; private set; }

    /// <summary>グー（隠れる動作）を出しているか。手側のキャラか、通信で届いた状態が毎コマ入れる</summary>
    public bool IsHiding { get; set; }

    /// <summary>遮蔽物の裏で隠れきっているか（このときは無効になり、狙えず弾も当たらない）。手側のキャラか、通信で届いた状態が毎コマ入れる</summary>
    public bool IsConcealed { get; set; }

    /// <summary>VRの目が疲れて、VRの画面に映らず狙えないか。弾は当たる（隠れているのではなく、見えていないだけ）。VRの画面を出す端末で毎コマ入れる</summary>
    public bool IsUnseen { get; set; }

    /// <summary>撃ってから、目が疲れたVRにも見えている秒数</summary>
    public const float ShotVisibleSeconds = 3f;

    /// <summary>
    /// 目が疲れたVRにも見えるか。遮蔽物を壊されて隠れきれない間（exposed）か、
    /// グーを出さずに、撃った直後か照準でとらえられている間（狙っている途中で消えないように）
    /// </summary>
    public bool IsSeenWhileTired(bool exposed) =>
        exposed || (!IsHiding && (IsAimed || Time.time - LastActionTime < ShotVisibleSeconds));

    /// <summary>バレているか。VRが背中を向けるまで続く。倒されたら消える</summary>
    public bool IsRevealed { get; private set; }

    /// <summary>水平方向に動いている速さ（m/s、平滑化済み）</summary>
    public float Speed { get; private set; }

    /// <summary>通信で届いた「動いているか」。あれば、速さを測る代わりに使う（届く位置はとびとびで、速さを正しく測れないため）</summary>
    public bool? ReportedMoving { get; set; }

    /// <summary>この相手だけ、見張りの猶予に足す秒数（通信の遅れの分）</summary>
    public float ExtraGrace { get; set; }

    /// <summary>最後に ReportAction が呼ばれた時刻（撃つなど、移動以外の「動き」）</summary>
    public float LastActionTime { get; private set; } = float.NegativeInfinity;

    void Awake()
    {
        if (renderers == null || renderers.Length == 0)
            renderers = GetComponentsInChildren<Renderer>();
        _block = new MaterialPropertyBlock();
    }

    void OnEnable()
    {
        s_Active.Add(this);
        ResetMotion();
        ApplyColor();
    }

    void OnDisable()
    {
        s_Active.Remove(this);
        IsAimed = false;
    }

    void Update()
    {
        // 被弾フラッシュが終わったら色を戻す
        if (_flashEndTime > 0f && Time.time >= _flashEndTime)
        {
            _flashEndTime = 0f;
            ApplyColor();
        }
    }

    void LateUpdate()
    {
        // 移動はUpdateで行われるので、LateUpdateで1フレーム分の移動量を測る
        Vector3 pos = transform.position;
        float dt = Time.deltaTime;
        if (_hasLastPosition && dt > 0f)
        {
            Vector3 delta = pos - _lastPosition;
            delta.y = 0f;
            float raw = delta.magnitude / dt;
            Speed = Mathf.Lerp(Speed, raw, 1f - Mathf.Exp(-speedSmoothing * dt));
        }
        _lastPosition = pos;
        _hasLastPosition = true;
    }

    /// <summary>
    /// 速さの記録を消す。リスポーンなどで瞬間移動させたときに呼ぶ
    /// （呼ばないと、ワープが「速く動いた」と判定される）
    /// </summary>
    public void ResetMotion()
    {
        Speed = 0f;
        _hasLastPosition = false;
    }

    /// <summary>
    /// 移動以外の「動き」（撃つなど）をしたことを知らせる。
    /// 見張り中のVRには、動いたのと同じ扱いになる（グーを出していなければバレる）。
    /// </summary>
    public void ReportAction()
    {
        LastActionTime = Time.time;
    }

    /// <summary>
    /// VRの弾の通り道（fromからtoへ）が体に当たるか。alongは、当たったときのfromからの距離。
    /// 体は、足元（この物の位置）から狙う基準点までの縦の線に、太さ bodyRadius を付けたものとみなす。
    /// 狙う基準点が足元より高くなければ（基準点を付けていない的など）、基準点を中心にした球とみなす。
    /// </summary>
    public bool HitAlong(Vector3 from, Vector3 to, float bulletRadius, out float along)
    {
        Vector3 top = AimPosition;
        Vector3 bottom = transform.position;
        if (top.y - bottom.y < 0.05f) bottom = top;

        float reach = bodyRadius + bulletRadius;
        float distance = ClosestOnSegments(from, to, bottom, top, out float s);
        float length = Vector3.Distance(from, to);
        // 一番近づく所より、体の表面に入った所の方が手前なので、その分だけ戻す
        along = Mathf.Max(0f, s * length - Mathf.Sqrt(Mathf.Max(0f, reach * reach - distance * distance)));
        return distance <= reach;
    }

    /// <summary>線分p1-q1と線分p2-q2の一番近い距離。sは、一番近い点が線分p1-q1のどこにあるか(0〜1)。</summary>
    static float ClosestOnSegments(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        const float Epsilon = 1e-6f;
        float t;
        if (a <= Epsilon && e <= Epsilon)
        {
            s = 0f;
            t = 0f;
        }
        else if (a <= Epsilon)
        {
            s = 0f;
            t = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= Epsilon)
            {
                t = 0f;
                s = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                s = denom > Epsilon ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                t = (b * s + f) / e;
                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp01((b - c) / a);
                }
            }
        }
        return Vector3.Distance(p1 + d1 * s, p2 + d2 * t);
    }

    /// <summary>GazeAimerから呼ばれる：視界中央に捉えられているか</summary>
    public void SetAimed(bool aimed)
    {
        if (IsAimed == aimed) return;
        IsAimed = aimed;
        ApplyColor();
    }

    /// <summary>VRAttackControllerから呼ばれる：攻撃を受けた</summary>
    public void ReceiveHit()
    {
        HitCount++;
        Flash(hitColor);
        onHit.Invoke();
    }

    /// <summary>
    /// バレた・バレなくなった。DarumaTurnControllerと、手側では通信で届いた状態から呼ばれる。
    /// この端末がVRのとき（DarumaTurnControllerが動いているとき）は、VRの画面にだけ壁越しに映す。
    /// 視界の外にいるときは、方向が矢印で出る（OffscreenTargetIndicator）。
    /// 当たり判定は変わらない。隠れきっている間は、バレていても狙えず、弾も当たらない
    /// </summary>
    public void SetRevealed(bool revealed)
    {
        if (IsRevealed == revealed) return;
        IsRevealed = revealed;
        if (revealed)
        {
            RevealedCount++;
            Flash(revealedColor);
            onRevealed.Invoke();
        }
        ShowSilhouette(revealed && DarumaTurnController.Current != null);
    }

    // 体の形をそのまま写し、壁があっても手前に描く。VR専用のレイヤーなので、手側の画面には映らない。
    // 色を変えるRendererごとに子として作るので、しゃがむと一緒に低くなる。
    // 体を隠すとき(隠れきった・目が疲れた)に切り替えるRendererには入らないので、壁の裏でも映る
    void ShowSilhouette(bool shown)
    {
        if (shown && _silhouette.Count == 0) BuildSilhouette();
        foreach (var part in _silhouette)
            if (part != null) part.SetActive(shown);
    }

    void BuildSilhouette()
    {
        if (s_SilhouetteMaterial == null) s_SilhouetteMaterial = VRHudUtil.CreateOverlayMaterial();
        Color32 color = revealedColor;
        foreach (var r in renderers)
        {
            if (!(r is MeshRenderer) || !r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
            var part = new GameObject("Revealed Silhouette") { layer = PCVRControl.VROnlyLayer };
            part.transform.SetParent(r.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = Tinted(filter.sharedMesh, color, _tinted);
            var mr = part.AddComponent<MeshRenderer>();
            mr.sharedMaterial = s_SilhouetteMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _silhouette.Add(part);
        }
    }

    // 重ねて描くマテリアル（UI/Default）は頂点の色を使うので、色を付けた写しを作る
    static Mesh Tinted(Mesh mesh, Color32 color, List<Mesh> made)
    {
        if (!mesh.isReadable) return mesh;
        var copy = Instantiate(mesh);
        made.Add(copy);
        var colors = new Color32[copy.vertexCount];
        for (int i = 0; i < colors.Length; i++) colors[i] = color;
        copy.colors32 = colors;
        return copy;
    }

    void OnDestroy()
    {
        foreach (var mesh in _tinted) Destroy(mesh);
    }

    void Flash(Color color)
    {
        _flashColor = color;
        _flashEndTime = Time.time + hitFlashTime;
        ApplyColor();
    }

    void ApplyColor()
    {
        if (renderers == null || _block == null) return;

        Color c = _flashEndTime > 0f ? _flashColor : IsAimed ? aimedColor : normalColor;
        foreach (var r in renderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(_block);
            _block.SetColor(s_BaseColorId, c);
            _block.SetColor(s_ColorId, c);
            r.SetPropertyBlock(_block);
        }
    }
}
