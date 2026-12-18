using UnityEngine;

/// <summary>
/// テスト用：ダミーの相手を2点間で往復させる（端で少し止まる）。
/// 片方の端を壁の裏に置けば「隠れる→出てくる」を再現できる。
/// だるまさんがころんだ用に、
/// ・VRが振り向いたら少し遅れて止まり、背中を向けたら少し遅れて動き出す
/// ・止まるのを、グー（隠れる動作）を出したことにする。止まるのが猶予より遅いとバレる
/// ・撃たれると、しばらく消えてから開始位置に戻る
/// moveOffset がゼロなら、その場で止まったまま（倒されたときの復活だけ使う）。
/// </summary>
public class DummyTargetMover : MonoBehaviour
{
    [Tooltip("開始位置からの移動量（ワールド座標）")]
    public Vector3 moveOffset = new Vector3(10f, 0f, 0f);
    public float speed = 3f;
    [Tooltip("端に着いたら止まる秒数")]
    public float waitTime = 1.5f;

    [Header("だるまさんがころんだ")]
    [Tooltip("VRの振り向き（DarumaTurnController）に反応して止まる")]
    public bool reactToTurn = true;
    [Tooltip("VRが振り向いてから止まるまでの秒数（この範囲でランダム）。猶予より遅いとバレる")]
    public Vector2 stopReactionTime = new Vector2(0.3f, 1.2f);
    [Tooltip("VRが背中を向けてから動き出すまでの秒数（この範囲でランダム）")]
    public Vector2 resumeReactionTime = new Vector2(0.2f, 0.8f);

    [Header("倒されたとき")]
    [Tooltip("撃たれたら、この秒数だけ消えてから開始位置に戻る。0 なら消えない")]
    public float knockOutTime = 3f;
    [Tooltip("倒されてから消えるまでの秒数（色が変わるのを見せるため）")]
    public float knockOutDelay = 0.3f;

    Vector3 _start;
    float _t;          // 0 = 開始位置, 1 = 移動先
    int _dir = 1;
    float _waitUntil;

    VRTarget _target;
    bool _vrFacing;      // VRが振り向いているか（最後に見た状態）
    bool _wantFrozen;    // 反応したあとの状態（止まる／動く）
    bool _frozen;
    float _reactAt;

    float _knockOutAt = -1f; // 倒されて消えるまでの待ち（-1 = 倒されていない）
    bool _hidden;
    float _respawnAt;

    void Awake()
    {
        _target = GetComponent<VRTarget>();
    }

    void OnEnable()
    {
        if (_target == null) return;
        _target.onHit.AddListener(OnKnocked);
    }

    void OnDisable()
    {
        if (_target == null) return;
        _target.onHit.RemoveListener(OnKnocked);
    }

    void Start()
    {
        _start = transform.position;
    }

    void Update()
    {
        if (UpdateKnockOut()) return;
        UpdateTurnReaction();
        if (_frozen || Time.time < _waitUntil) return;

        float length = moveOffset.magnitude;
        if (length < 0.001f) return;

        _t += _dir * speed * Time.deltaTime / length;
        if (_t >= 1f || _t <= 0f)
        {
            _t = Mathf.Clamp01(_t);
            _dir = -_dir;
            _waitUntil = Time.time + waitTime;
        }

        transform.position = _start + moveOffset * Mathf.SmoothStep(0f, 1f, _t);
    }

    // ---------------------------------------------------------------- 振り向きへの反応

    static bool IsVRFacing()
    {
        var turn = DarumaTurnController.Current;
        return turn != null && turn.IsFacingField;
    }

    void UpdateTurnReaction()
    {
        bool facing = reactToTurn && IsVRFacing();
        if (facing != _vrFacing)
        {
            // 人間の反応のように、少し遅れて止まる／動き出す
            _vrFacing = facing;
            _wantFrozen = facing;
            Vector2 range = facing ? stopReactionTime : resumeReactionTime;
            _reactAt = Time.time + Random.Range(range.x, range.y);
        }

        if (_frozen != _wantFrozen && Time.time >= _reactAt)
            _frozen = _wantFrozen;
        if (_target != null) _target.IsHiding = _frozen;
    }

    // ---------------------------------------------------------------- 倒されたとき

    void OnKnocked()
    {
        if (knockOutTime <= 0f || _hidden || _knockOutAt >= 0f) return;
        _knockOutAt = Time.time + knockOutDelay;
    }

    /// <summary>倒されている間は true（動かない）</summary>
    bool UpdateKnockOut()
    {
        if (_hidden)
        {
            if (Time.time < _respawnAt) return true;
            Respawn();
            return false;
        }

        if (_knockOutAt >= 0f)
        {
            if (Time.time >= _knockOutAt)
            {
                _knockOutAt = -1f;
                _hidden = true;
                _respawnAt = Time.time + knockOutTime;
                SetVisible(false);
            }
            return true; // 倒された直後はその場で止まる
        }

        return false;
    }

    void Respawn()
    {
        _hidden = false;
        _t = 0f;
        _dir = 1;
        _waitUntil = Time.time + waitTime;
        transform.position = _start;

        // VRが見張っている最中に戻ってきたら、止まった状態で出てくる
        _vrFacing = reactToTurn && IsVRFacing();
        _wantFrozen = _frozen = _vrFacing;

        SetVisible(true); // VRTarget の有効化で速さの記録もリセットされる
    }

    void SetVisible(bool visible)
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = visible;
        if (_target == null) return;
        _target.enabled = visible;
        if (!visible) _target.SetRevealed(false);
    }

    void OnDrawGizmosSelected()
    {
        Vector3 from = Application.isPlaying ? _start : transform.position;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(from, from + moveOffset);
        Gizmos.DrawWireSphere(from + moveOffset, 0.5f);
    }
}
