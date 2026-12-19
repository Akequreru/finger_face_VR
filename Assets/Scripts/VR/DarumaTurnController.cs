using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

/// <summary>
/// だるまさんがころんだの「振り向き」。
/// ・フィールドに背中を向けている間は、弾と見張りの持ち時間が貯まる。弾は、背中側に出る光の玉を押して貯める（ChargeOrbs）。
///   押さなくても、とてもゆっくり貯まる。貯めている途中のゲージは、振り向くと消える
/// ・頭がフィールドの方を向いたら「振り向いた」
/// ・見られただけではやられない。手側がやられるのは、VRの弾に当たったときだけ
/// ・VRの視界（中央から viewAngle 度以内）に入った人は、人ごとに graceTime 秒の猶予のあと、
///   視界から外れるまでグー（隠れる動作）を出し続けないと「バレる」。猶予の途中で視界から外れたら、次に入ったときに数え直す
/// ・バレた人は、revealDuration 秒の間、VRの画面に壁越しに姿が映り、視界の外にいれば方向が矢印で出る（OffscreenTargetIndicator）。
///   バレている間もグーを出さずに視界にいると延びる。VRが背中を向けると消える
/// ・振り向いている間は、見張りの持ち時間が減る。使い切ると「目が疲れる」（居座って見張り続けられないように）。
///   疲れている間は、誰もバレず、手側はVRの画面にほとんど映らず狙えない（VRTarget.IsUnseen）。弾は当たる。
///   撃った直後の人、照準でとらえている人、遮蔽物を壊されて隠れきれない人だけは見える（VRTarget.IsSeenWhileTired）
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
    [Tooltip("視界に入ってから、グーを出すまでの猶予（秒）。人ごとに数える。振り向いた直後の「振り向いた！」の表示の長さにも使う")]
    public float graceTime = 1f;

    [Tooltip("バレてから、方向の矢印が消えるまでの秒数。バレている間もグーを出さずに視界にいると延びる")]
    public float revealDuration = 3f;

    [Tooltip("視界の中央からこの角度以内にいる人だけがバレる。だいたい画面に映る範囲（Cardboardの標準は上下左右40度）より少し内側")]
    [Range(5f, 60f)]
    [FormerlySerializedAs("spotAngle")]
    public float viewAngle = 35f;

    [Tooltip("この速さ（m/s）より速く動いていたら「動いている」とみなす")]
    public float moveSpeedThreshold = 0.5f;

    [Tooltip("撃つなどの動作（VRTarget.ReportAction）を、何秒間「動いている」とみなすか")]
    public float actionMoveWindow = 0.3f;

    [Header("弾のチャージ（背中を向けている間）")]
    [Tooltip("背中を向けている間、光の玉を押さなくても、何秒ごとに1発貯まるか。0 なら自動では貯まらない。振り向くと途中までの分は消える")]
    public float autoChargeInterval = 8f; // 前の chargeInterval(1.5秒)はシーンに残っていても使わない

    [Header("見張りの持ち時間（振り向いている間）")]
    [Tooltip("振り向いてから目が疲れるまでの秒数。疲れると誰もバレず、手側がほとんど見えなくなる。0 なら疲れない")]
    public float watchTime = 10f; // 前の watchAllowance(5秒)・watchSeconds(8秒)はシーンに残っていても使わない
    [Tooltip("使い切った持ち時間が、背中を向けて満タンに戻るまでの秒数（持ち時間の長さによらない）")]
    public float watchRefillSeconds = 5f;

    /// <summary>見張りの持ち時間の長さ（秒）。0 なら疲れない</summary>
    public float watchAllowance => watchTime;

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

    /// <summary>次の1発が貯まるまでのゲージ 0〜1</summary>
    public float ChargeProgress { get; private set; }

    /// <summary>背中を向けている間に、ゲージを貯める（1で1発。光の玉を押したとき）。あふれた分は次の1発に持ち越す。弾が上限なら捨てる</summary>
    public void AddCharge(float bullets)
    {
        if (State != TurnState.Back || attack == null || !attack.UsesAmmo || bullets <= 0f) return;
        _charge += bullets;
        ConvertCharge();
    }

    /// <summary>見張りの持ち時間の残り（秒）。振り向いている間に0になると、目が疲れる</summary>
    public float WatchTimeLeft { get; private set; } = float.MaxValue;

    /// <summary>見張りの持ち時間を満タンにする（金の玉を押したとき）</summary>
    public void RefillWatch()
    {
        if (watchAllowance > 0f) WatchTimeLeft = watchAllowance;
    }

    /// <summary>振り向いていて、持ち時間を使い切った（目が疲れた）か。手側の端末では、届いた状態が入る</summary>
    public bool IsTired { get; private set; }

    /// <summary>見張りの持ち時間の残り 0〜1（HUD用）</summary>
    public float WatchTimeLeft01 => watchAllowance > 0f ? Mathf.Clamp01(WatchTimeLeft / watchAllowance) : 1f;

    /// <summary>最後に誰かがバレた時刻（演出用）</summary>
    public float LastRevealTime { get; private set; } = float.NegativeInfinity;

    /// <summary>pointが、VRの視界（中央から viewAngle 度以内）に入っているか。手側の端末でも、届いたVRの向きで使える</summary>
    public bool InView(Vector3 point)
    {
        Transform head = aimer != null && aimer.Head != null ? aimer.Head : transform;
        Vector3 to = point - head.position;
        return to.sqrMagnitude > 1e-6f && Vector3.Angle(head.forward, to) <= viewAngle;
    }

    /// <summary>ほかの端末のVRの状態を写す。この端末ではVRを動かさない（無効の）ときに、手側の表示のために使う</summary>
    public void Mirror(TurnState state, bool tired)
    {
        if (isActiveAndEnabled) return;
        State = state;
        IsTired = tired;
    }

    /// <summary>今バレている相手。倒されてバレなくなった人や、消えた人も残っていることがあるので、IsRevealed を確かめて使う</summary>
    public IReadOnlyList<VRTarget> Revealed => _revealed;

    float _stateStartTime;
    float _charge; // ゲージ（1で1発）
    bool _initialized;

    readonly List<VRTarget> _revealed = new List<VRTarget>();
    readonly Dictionary<VRTarget, float> _revealUntil = new Dictionary<VRTarget, float>();
    // 視界に入っている相手と、入った時刻。隠れきっている人も数え続ける（立ち上がったら、すぐ確かめる）
    readonly Dictionary<VRTarget, float> _inViewSince = new Dictionary<VRTarget, float>();
    readonly List<VRTarget> _found = new List<VRTarget>();
    readonly List<VRTarget> _scratch = new List<VRTarget>();

    void Reset()
    {
        aimer = GetComponent<GazeAimer>();
        attack = GetComponent<VRAttackController>();
    }

    void Awake()
    {
        // 前に作ったシーンにはないので
        if (!TryGetComponent<ChargeOrbs>(out _)) gameObject.AddComponent<ChargeOrbs>();
        if (!TryGetComponent<DropWarning>(out _)) gameObject.AddComponent<DropWarning>();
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
        IsTired = false;
        ChargeProgress = 0f;
        _charge = 0f;
        _inViewSince.Clear();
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
            case TurnState.Watching:
                if (HeadAngleFromField >= turnExitAngle)
                {
                    SetState(TurnState.Back);
                    break;
                }
                if (State == TurnState.Grace && Time.time - _stateStartTime >= graceTime)
                    SetState(TurnState.Watching);
                UpdateReveal();
                break;
        }
        UpdateWatchTime();
        IsTired = IsFacingField && watchAllowance > 0f && WatchTimeLeft <= 0f;
    }

    void SetState(TurnState next)
    {
        bool wasFacing = IsFacingField;
        State = next;
        _stateStartTime = Time.time;

        if (IsFacingField && !wasFacing)
        {
            // 途中まで貯めた分は消える（こまめに振り向くほど弾が貯まりにくい）
            _charge = 0f;
            ChargeProgress = 0f;
            _inViewSince.Clear();
            onTurnToField.Invoke();
        }
        else if (!IsFacingField && wasFacing)
        {
            _inViewSince.Clear();
            ClearRevealed();
            onTurnAway.Invoke();
        }
    }

    // ---------------------------------------------------------------- 背中を向けている間

    void UpdateCharge()
    {
        if (attack == null || !attack.UsesAmmo || attack.IsAmmoFull)
        {
            _charge = 0f;
            ChargeProgress = 0f;
            return;
        }
        if (autoChargeInterval > 0f) _charge += Time.deltaTime / autoChargeInterval;
        ConvertCharge();
    }

    /// <summary>ゲージが1を超えた分だけ弾にする</summary>
    void ConvertCharge()
    {
        while (_charge >= 1f && attack.AddAmmo(1)) _charge -= 1f;
        if (attack.IsAmmoFull) _charge = 0f;
        ChargeProgress = Mathf.Clamp01(_charge);
    }

    /// <summary>見張りの持ち時間。振り向いている間は1秒に1秒減り、背中を向けている間は watchRefillSeconds で満タンになる速さで戻る（一瞬だけ背中を向けても、ほとんど戻らない）</summary>
    void UpdateWatchTime()
    {
        if (watchAllowance <= 0f)
        {
            WatchTimeLeft = 0f;
            return;
        }
        if (WatchTimeLeft > watchAllowance) WatchTimeLeft = watchAllowance; // 初めの1コマ
        float refill = watchRefillSeconds > 0f ? watchAllowance / watchRefillSeconds : float.PositiveInfinity;
        float change = IsFacingField ? -Time.deltaTime : Time.deltaTime * refill;
        WatchTimeLeft = Mathf.Clamp(WatchTimeLeft + change, 0f, watchAllowance);
    }

    // ---------------------------------------------------------------- 見張り

    void UpdateReveal()
    {
        // 目が疲れている間は、誰もバレない。バレていた人の矢印も消える
        if (IsTired)
        {
            _inViewSince.Clear();
            ClearRevealed();
            return;
        }

        float now = Time.time;
        _found.Clear();

        // 視界に入っている人を数える。隠れきっている人（無効）も、すでに数えていれば続ける
        _scratch.Clear();
        _scratch.AddRange(VRTarget.Active);
        foreach (var t in _inViewSince.Keys)
            if (t != null && !t.isActiveAndEnabled && t.IsConcealed) _scratch.Add(t);

        for (int i = 0; i < _scratch.Count; i++)
        {
            var t = _scratch[i];
            if (!InView(t.AimPosition))
            {
                _inViewSince.Remove(t); // 視界から外れたら、次に入ったときに数え直す
                continue;
            }
            if (!_inViewSince.TryGetValue(t, out float since))
            {
                _inViewSince[t] = now;
                continue;
            }
            // 猶予（通信の遅れの分も足す）のあと、グーを出していなければバレる。バレている間なら延びる
            if (now - since >= graceTime + t.ExtraGrace && t.isActiveAndEnabled && !t.IsHiding) _found.Add(t);
        }

        // やられた人・消えた人は、数えるのをやめる
        _scratch.Clear();
        foreach (var t in _inViewSince.Keys)
            if (t == null || (!t.isActiveAndEnabled && !t.IsConcealed)) _scratch.Add(t);
        foreach (var t in _scratch) _inViewSince.Remove(t);

        // SetRevealed の中で相手の状態が変わることがあるので、ループの外で知らせる
        foreach (var t in _found) Reveal(t, now + revealDuration);

        // 時間が過ぎたら、バレていたのが消える
        for (int i = _revealed.Count - 1; i >= 0; i--)
        {
            var t = _revealed[i];
            if (t != null && t.IsRevealed && _revealUntil.TryGetValue(t, out float until) && now < until) continue;
            _revealed.RemoveAt(i);
            if (t == null) continue;
            _revealUntil.Remove(t);
            t.SetRevealed(false);
        }
    }

    /// <summary>相手が「動いている」か（移動中、または撃つなどの動作をした直後）</summary>
    public bool IsMoving(VRTarget t)
    {
        return (t.ReportedMoving ?? t.Speed > moveSpeedThreshold) || Time.time - t.LastActionTime < actionMoveWindow;
    }

    void Reveal(VRTarget t, float until)
    {
        _revealUntil[t] = until;
        if (t.IsRevealed && _revealed.Contains(t)) return; // バレている間は、時間を延ばすだけ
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
        _revealUntil.Clear();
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
