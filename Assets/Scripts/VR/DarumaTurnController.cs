using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// だるまさんがころんだの「振り向き」。
/// ・フィールドに背中を向けている間は、弾が貯まる
/// ・頭がフィールドの方を向いたら「振り向いた」。猶予のあと見張りを始める
/// ・見られただけではやられない。手側がやられるのは、VRの弾に当たったときだけ
/// ・振り向いたときに場にいた人は、猶予の間にグー（隠れる動作）を出さないと「バレる」
/// ・見張り中に、グーを出さずに動いた（歩いた・撃った）人も「バレる」
/// ・バレた人は、VRが背中を向けるまで、VRの画面に壁越しに映る（VRTarget.SetRevealed）。壁越しには撃てない
/// バレるかは、VRの視界に入っているかに関係なく、場にいる全員について決める。
/// </summary>
public class DarumaTurnController : MonoBehaviour
{
    public enum TurnState
    {
        /// <summary>フィールドに背中を向けている（弾が貯まる）</summary>
        Back,
        /// <summary>振り向いた直後の猶予（この間にグーを出せばバレない）</summary>
        Grace,
        /// <summary>見張り中（グーを出していない人が動いたらバレる）</summary>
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
    [Tooltip("振り向いてから見張りが始まるまでの猶予（秒）。この間にグーを出さなかった人はバレる")]
    public float graceTime = 1f;

    [Tooltip("HUDに出す見張りの円の大きさ（視界の中央からの角度）。バレるかの判定には使わない")]
    [Range(5f, 60f)]
    public float spotAngle = 35f;

    [Tooltip("この速さ（m/s）より速く動いていたら「動いている」とみなす")]
    public float moveSpeedThreshold = 0.5f;

    [Tooltip("撃つなどの動作（VRTarget.ReportAction）を、何秒間「動いている」とみなすか")]
    public float actionMoveWindow = 0.3f;

    [Header("弾のチャージ（背中を向けている間）")]
    [Tooltip("背中を向けている間、何秒ごとに1発貯まるか。0 なら貯まらない。振り向くと途中までの分は消える")]
    public float chargeInterval = 1.5f;

    [Header("イベント（ネットワーク送信などをここに繋ぐ）")]
    public UnityEvent onTurnToField = new UnityEvent();
    public UnityEvent onTurnAway = new UnityEvent();
    public UnityEvent<VRTarget> onRevealed = new UnityEvent<VRTarget>();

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

    /// <summary>最後に誰かがバレた時刻（HUDの演出用）</summary>
    public float LastRevealTime { get; private set; } = float.NegativeInfinity;

    /// <summary>今回の振り向きでバレた相手。倒されてバレなくなった人や、消えた人も残っているので、IsRevealed を確かめて使う</summary>
    public IReadOnlyList<VRTarget> Revealed => _revealed;

    float _stateStartTime;
    float _chargeTimer;
    bool _initialized;

    readonly List<VRTarget> _revealed = new List<VRTarget>();
    // 振り向いたときに場にいて、まだ「グーが間に合ったか」を確かめていない相手
    readonly List<VRTarget> _unchecked = new List<VRTarget>();
    readonly List<VRTarget> _found = new List<VRTarget>();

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
        _unchecked.Clear();
        ClearRevealed();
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
                UpdateReveal();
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
            // 隠れきっている人（狙えない人）は、グーを出しているので確かめなくてよい
            _unchecked.Clear();
            _unchecked.AddRange(VRTarget.Active);
            onTurnToField.Invoke();
        }
        else if (!IsFacingField && wasFacing)
        {
            _unchecked.Clear();
            ClearRevealed();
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

    void UpdateReveal()
    {
        // 通信の遅れの分（ExtraGrace）だけ、相手ごとに確かめるのを遅らせる
        float watched = Time.time - _stateStartTime;
        _found.Clear();

        // 振り向いたときに場にいた人は、猶予が終わったときに一度だけ、グーを出しているかを見る。
        // そのとき隠れきっている（狙えない）人や、場からいなくなった人はバレない
        for (int i = _unchecked.Count - 1; i >= 0; i--)
        {
            var t = _unchecked[i];
            if (t != null && watched < t.ExtraGrace) continue;
            _unchecked.RemoveAt(i);
            if (t != null && t.isActiveAndEnabled && !t.IsHiding && !t.IsRevealed) _found.Add(t);
        }

        // 見張り中に、グーを出さずに動いた人。あとから出撃した人も、動かなければバレない
        var targets = VRTarget.Active;
        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            if (t.IsRevealed || t.IsHiding || watched < t.ExtraGrace || !IsMoving(t) || _found.Contains(t)) continue;
            _found.Add(t);
        }

        // SetRevealed の中で相手の状態が変わることがあるので、ループの外で知らせる
        foreach (var t in _found) Reveal(t);
    }

    /// <summary>相手が「動いている」か（移動中、または撃つなどの動作をした直後）</summary>
    public bool IsMoving(VRTarget t)
    {
        return (t.ReportedMoving ?? t.Speed > moveSpeedThreshold) || Time.time - t.LastActionTime < actionMoveWindow;
    }

    void Reveal(VRTarget t)
    {
        LastRevealTime = Time.time;
        Debug.Log($"[Daruma] バレた！ {t.name}");
        if (!_revealed.Contains(t)) _revealed.Add(t);
        t.SetRevealed(true);
        onRevealed.Invoke(t);
    }

    void ClearRevealed()
    {
        foreach (var t in _revealed)
            if (t != null) t.SetRevealed(false);
        _revealed.Clear();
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
