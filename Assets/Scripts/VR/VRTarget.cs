using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// VRプレイヤーが狙える相手（Displayプレイヤー）に付ける目印。
/// 視線判定に使うので、本体か子にColliderが必要。
/// だるまさんがころんだ用に、動いている速さも測る。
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
    [Tooltip("振り向いたVRに動いているところを見られたときの色")]
    public Color spottedColor = new Color(0.8f, 0.2f, 1f);
    public float hitFlashTime = 0.2f;

    [Header("動きの判定（だるまさんがころんだ）")]
    [Tooltip("速さの平滑化の強さ（大きいほど今の速さにすぐ追従する）")]
    public float speedSmoothing = 20f;

    [Header("イベント")]
    public UnityEvent onHit = new UnityEvent();
    [Tooltip("振り向いたVRに動いているところを見られたとき")]
    public UnityEvent onSpotted = new UnityEvent();

    static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor"); // URP Lit
    static readonly int s_ColorId = Shader.PropertyToID("_Color");         // Built-in / Unlit

    MaterialPropertyBlock _block;
    float _flashEndTime;
    Color _flashColor;
    Vector3 _lastPosition;
    bool _hasLastPosition;

    public Vector3 AimPosition => aimPoint != null ? aimPoint.position : transform.position;
    public bool IsAimed { get; private set; }
    public int HitCount { get; private set; }
    public int SpottedCount { get; private set; }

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
    /// 見張り中のVRに見られると、動いていたのと同じ扱いになる。
    /// </summary>
    public void ReportAction()
    {
        LastActionTime = Time.time;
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

    /// <summary>DarumaTurnControllerから呼ばれる：動いているところを見られた</summary>
    public void ReceiveSpotted()
    {
        SpottedCount++;
        Flash(spottedColor);
        onSpotted.Invoke();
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
