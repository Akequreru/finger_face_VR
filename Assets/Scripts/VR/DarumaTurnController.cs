using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// だるまさんがころんだの「振り向き」。
/// ・フィールドに背中を向けている間は、弾が貯まる
/// ・頭がフィールドの方を向いたら「振り向いた」。猶予のあと見張りを始める
/// ・見張り中、視界の中央付近で隠れずに動いている相手は「見られた」になる（弾を使わずに倒せる）
/// 止まっている相手・隠れている相手は、今までどおり撃って倒す（弾が要る）。
/// </summary>
public class DarumaTurnController : MonoBehaviour
{
    public enum TurnState
    {
        /// <summary>フィールドに背中を向けている（弾が貯まる）</summary>
        Back,
        /// <summary>振り向いた直後の猶予（まだ見られない）</summary>
        Grace,
        /// <summary>見張り中（動いている相手を見つけたら倒せる）</summary>
        Watching,
    }

    public GazeAimer aimer;
    public VRAttackController attack;

    [Header("フィールドの向き")]
    [Tooltip("フィールドの中心方向の基準（このTransformの前方向）。未設定ならワールドの+Z方向")]
    public Transform fieldAnchor;

    [Tooltip("フィールドの中心方向からこの角度以内に頭が入ったら「振り向いた」")]
    [Range(10f, 170f)]
    public float turnEnterAngle = 80f;

    [Tooltip("フィールドの中心方向からこの角度より外に頭が出たら「背中を向けた」（境目でばたつかないよう、入る角度より大きくする）")]
    [Range(10f, 179f)]
    public float turnExitAngle = 110f;

    [Header("見張り")]
    [Tooltip("振り向いてから見張りが始まるまでの猶予（秒）。手側が止まる・隠れるための時間")]
    public float graceTime = 0.7f;

    [Tooltip("視界の中央からこの角度以内にいる相手を見張れる")]
    [Range(5f, 60f)]
    public float spotAngle = 35f;

    [Tooltip("この速さ（m/s）より速く動いていたら「動いている」とみなす")]
    public float moveSpeedThreshold = 0.5f;

    [Tooltip("撃つなどの動作（VRTarget.ReportAction）を、何秒間「動いている」とみなすか")]
    public float actionMoveWindow = 0.3f;

    [Tooltip("動いているのが見え続けてから「見られた」になるまでの秒数（一瞬の揺れで捕まらないように）")]
    public float spotConfirmTime = 0.15f;

    [Header("弾のチャージ（背中を向けている間）")]
    [Tooltip("背中を向けている間、何秒ごとに1発貯まるか。0 なら貯まらない。振り向くと途中までの分は消える")]
    public float chargeInterval = 1.5f;

    [Header("イベント（ネットワーク送信などをここに繋ぐ）")]
    public UnityEvent onTurnToField = new UnityEvent();
    public UnityEvent onTurnAway = new UnityEvent();
    public UnityEvent<VRTarget> onSpotted = new UnityEvent<VRTarget>();

    /// <summary>シーンで有効な振り向き判定（ダミーなどが参照する）</summary>
    public static DarumaTurnController Current { get; private set; }

    public TurnState State { get; private set; } = TurnState.Back;

    /// <summary>フィールドの方を向いているか（猶予中も含む）</summary>
    public bool IsFacingField => State != TurnState.Back;

    /// <summary>フィールドの中心方向と頭の向きの水平の角度（0 = 正面、180 = 真後ろ）</summary>
    public float HeadAngleFromField { get; private set; }

    /// <summary>猶予の残り 0〜1（1 = 振り向いた直後）</summary>
    public float GraceRemaining01 =>
        State == TurnState.Grace && graceTime > 0f
            ? Mathf.Clamp01(1f - (Time.time - _stateStartTime) / graceTime)
            : 0f;

    /// <summary>次の1発が貯まるまでの進み具合 0〜1</summary>
    public float ChargeProgress { get; private set; }

    /// <summary>最後に誰かを見つけた時刻（HUDの演出用）</summary>
    public float LastSpotTime { get; private set; } = float.NegativeInfinity;

    float _stateStartTime;
    float _chargeTimer;
    bool _initialized;

    // 相手ごとに「動いているのが見え続けている秒数」
    readonly Dictionary<VRTarget, float> _seenMoving = new Dictionary<VRTarget, float>();
    readonly List<VRTarget> _spotted = new List<VRTarget>();
    readonly List<VRTarget> _stale = new List<VRTarget>();

    void Reset()
    {
        aimer = GetComponent<GazeAimer>();
        attack = GetComponent<VRAttackController>();
    }

    void OnValidate()
    {
        turnExitAngle = Mathf.Max(turnExitAngle, turnEnterAngle);
    }

    void OnEnable()
    {
        if (aimer == null) aimer = GetComponent<GazeAimer>();
        if (attack == null) attack = GetComponent<VRAttackController>();
        Current = this;
        _initialized = false;
    }

    void OnDisable()
    {
        if (Current == this) Current = null;
        State = TurnState.Back;
        ChargeProgress = 0f;
        _chargeTimer = 0f;
        _seenMoving.Clear();
    }

    void Update()
    {
        Transform head = aimer != null ? aimer.Head : null;
        if (head == null) return;

        HeadAngleFromField = ComputeHeadAngle(head);

        if (!_initialized)
        {
            // 開始時にフィールドを向いていたら、振り向いた直後として扱う
            _initialized = true;
            SetState(HeadAngleFromField <= turnEnterAngle ? TurnState.Grace : TurnState.Back);
        }

        switch (State)
        {
            case TurnState.Back:
                if (HeadAngleFromField <= turnEnterAngle)
                {
                    SetState(TurnState.Grace);
                    break;
                }
                UpdateCharge();
                break;

            case TurnState.Grace:
                if (HeadAngleFromField >= turnExitAngle)
                {
                    SetState(TurnState.Back);
                    break;
                }
                if (Time.time - _stateStartTime >= graceTime)
                    SetState(TurnState.Watching);
                break;

            case TurnState.Watching:
                if (HeadAngleFromField >= turnExitAngle)
                {
                    SetState(TurnState.Back);
                    break;
                }
                UpdateSpotting(head);
                break;
        }
    }

    void SetState(TurnState next)
    {
        bool wasFacing = IsFacingField;
        State = next;
        _stateStartTime = Time.time;

        if (IsFacingField && !wasFacing)
        {
            // 途中まで貯めた分は消える（こまめに振り向くほど弾が貯まりにくい）
            _chargeTimer = 0f;
            ChargeProgress = 0f;
            onTurnToField.Invoke();
        }
        else if (!IsFacingField && wasFacing)
        {
            _seenMoving.Clear();
            onTurnAway.Invoke();
        }
    }

    // ---------------------------------------------------------------- 背中を向けている間

    void UpdateCharge()
    {
        if (attack == null || !attack.UsesAmmo || chargeInterval <= 0f || attack.IsAmmoFull)
        {
            _chargeTimer = 0f;
            ChargeProgress = 0f;
            return;
        }

        _chargeTimer += Time.deltaTime;
        if (_chargeTimer >= chargeInterval)
        {
            _chargeTimer -= chargeInterval;
            attack.AddAmmo(1);
        }
        ChargeProgress = Mathf.Clamp01(_chargeTimer / chargeInterval);
    }

    // ---------------------------------------------------------------- 見張り

    void UpdateSpotting(Transform head)
    {
        Vector3 origin = head.position;
        Vector3 forward = head.forward;
        float dt = Time.deltaTime;

        _spotted.Clear();
        var targets = VRTarget.Active;
        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            if (Time.time - _stateStartTime < t.ExtraGrace || !IsMoving(t) || !IsInSight(t, origin, forward))
            {
                _seenMoving.Remove(t);
                continue;
            }

            _seenMoving.TryGetValue(t, out float seen);
            seen += dt;
            if (seen >= spotConfirmTime)
            {
                _seenMoving.Remove(t);
                _spotted.Add(t);
            }
            else
            {
                _seenMoving[t] = seen;
            }
        }

        // 消えた・無効になった相手の記録を掃除
        _stale.Clear();
        foreach (var t in _seenMoving.Keys)
            if (t == null || !t.isActiveAndEnabled) _stale.Add(t);
        foreach (var t in _stale) _seenMoving.Remove(t);

        // ReceiveSpotted の中で相手が無効になることがあるので、ループの外で通知する
        foreach (var t in _spotted) Spot(t);
    }

    /// <summary>相手が「動いている」か（移動中、または撃つなどの動作をした直後）</summary>
    public bool IsMoving(VRTarget t)
    {
        return (t.ReportedMoving ?? t.Speed > moveSpeedThreshold) || Time.time - t.LastActionTime < actionMoveWindow;
    }

    /// <summary>相手が見張りの範囲に入っていて、壁に隠れていないか</summary>
    public bool IsInSight(VRTarget t, Vector3 origin, Vector3 forward)
    {
        Vector3 to = t.AimPosition - origin;
        float dist = to.magnitude;
        if (dist < 0.001f) return false;
        if (aimer != null && dist > aimer.maxDistance) return false;
        if (Vector3.Angle(forward, to) > spotAngle) return false;
        return aimer == null || aimer.HasLineOfSight(origin, to / dist, dist, t);
    }

    void Spot(VRTarget t)
    {
        LastSpotTime = Time.time;
        Debug.Log($"[Daruma] 見られた！ {t.name}");
        t.ReceiveSpotted();
        onSpotted.Invoke(t);
    }

    // ---------------------------------------------------------------- ユーティリティ

    float ComputeHeadAngle(Transform head)
    {
        Vector3 fieldForward = fieldAnchor != null ? fieldAnchor.forward : Vector3.forward;
        fieldForward = Vector3.ProjectOnPlane(fieldForward, Vector3.up);
        if (fieldForward.sqrMagnitude < 1e-6f) fieldForward = Vector3.forward;

        Vector3 look = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (look.sqrMagnitude < 1e-6f) return HeadAngleFromField; // 真上・真下を向いているときは前の値のまま

        return Vector3.Angle(fieldForward, look);
    }
}
