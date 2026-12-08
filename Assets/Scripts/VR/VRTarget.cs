using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// VRプレイヤーが狙える相手（Displayプレイヤー）に付ける目印。
/// 視線判定に使うので、本体か子にColliderが必要。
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
    public float hitFlashTime = 0.2f;

    [Header("イベント")]
    public UnityEvent onHit = new UnityEvent();

    static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor"); // URP Lit
    static readonly int s_ColorId = Shader.PropertyToID("_Color");         // Built-in / Unlit

    MaterialPropertyBlock _block;
    float _hitFlashEndTime;

    public Vector3 AimPosition => aimPoint != null ? aimPoint.position : transform.position;
    public bool IsAimed { get; private set; }
    public int HitCount { get; private set; }

    void Awake()
    {
        if (renderers == null || renderers.Length == 0)
            renderers = GetComponentsInChildren<Renderer>();
        _block = new MaterialPropertyBlock();
    }

    void OnEnable()
    {
        s_Active.Add(this);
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
        if (_hitFlashEndTime > 0f && Time.time >= _hitFlashEndTime)
        {
            _hitFlashEndTime = 0f;
            ApplyColor();
        }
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
        _hitFlashEndTime = Time.time + hitFlashTime;
        ApplyColor();
        onHit.Invoke();
    }

    void ApplyColor()
    {
        if (renderers == null || _block == null) return;

        Color c = _hitFlashEndTime > 0f ? hitColor : IsAimed ? aimedColor : normalColor;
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
