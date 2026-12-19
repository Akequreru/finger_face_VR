using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

/// <summary>
/// GazeAimer で狙っている相手か遮蔽物に、トリガーで弾を撃つ。
/// ・照準に chargeTime 秒とらえ続けると撃てるようになる。とらえている間は、その状態が続く
/// ・撃てるようになる前に引いても撃たない。引いたまま待てば、撃てるようになった瞬間に撃ち、引いている間は連射する
/// ・トリガーは、リモコン（スマホにはマウスとしてつながる）とPCの左クリック、ゲームパッドの右トリガー、attackAction のどれか
/// ・相手を撃てるようになってから、さらに powerChargeTime 秒とらえ続けると、強化弾を撃てる（弾を powerAmmoCost 発使う）。
///   強化弾は、貯まってから引いた瞬間だけ。引いたまま待っていると、先に通常弾が出る。遮蔽物には通常弾だけ
/// 弾（VRBullet）は、撃った瞬間の相手の位置へまっすぐ飛ぶ。遠くで横に動いている相手には外れる。
/// 強化弾は遅いが、相手を追いかける。隠れきった相手は、その前の遮蔽物を追う。遮蔽物に当たると、1発で壊す。
/// 遮蔽物に当たると傷が付き、何発かで壊れる（Cover.TakeHit）。
/// だるまさんがころんだで背中を向けている間は撃たない（トリガーは光の玉を押すのに使う。ChargeOrbs）。
/// 振り向いたあとは、トリガーを一度離すまで撃たない（押したまま振り向いて、すぐ撃ってしまわないように）。
/// </summary>
public class VRAttackController : MonoBehaviour
{
    public GazeAimer aimer;

    [Header("撃つ")]
    [Tooltip("照準にとらえてから、撃てるようになるまでの秒数")]
    [FormerlySerializedAs("dwellTime")]
    public float chargeTime = 1.0f;

    [Tooltip("トリガーの入力（任意）。例: XRI Right Interaction/Activate（右トリガー）。左クリックとゲームパッドの右トリガーは、設定しなくても使える")]
    public InputActionReference attackAction;

    [Tooltip("エディタでのデバッグ用キー。トリガーと同じ扱い（実機ビルドでは無効）")]
    public Key debugKey = Key.Enter;

    [Tooltip("撃ったあと、次に貯め始められるまでの秒数")]
    public float cooldown = 0.5f;

    [Header("強化弾")]
    [Tooltip("撃てるようになってから、さらにこの秒数、相手をとらえ続けると強化弾を撃てる。遮蔽物では貯まらない")]
    public float powerChargeTime = 1.0f;
    [Tooltip("強化弾で使う弾の数。これより少ないと貯まらない")]
    [Min(1)] public int powerAmmoCost = 3;
    [Tooltip("強化弾の速さ（m/s）。遅いほど、遠くの相手は遮蔽物に逃げ込める")]
    public float powerSpeed = 20f;
    [Tooltip("強化弾が曲がれる速さ（度/秒）。小さいほど曲がりにくい")]
    public float powerTurnRate = 60f;
    [Tooltip("強化弾の見た目の直径（m）。bulletPrefab がないときだけ使う")]
    public float powerSize = 1f;
    [Tooltip("強化弾の色。照準の「＋」も、強化弾を撃てるときはこの色になる")]
    public Color powerColor = new Color(1f, 0.1f, 0.4f);

    [Header("弾数")]
    [Tooltip("持てる弾の最大数。0 なら制限なし（撃ち放題）")]
    [Min(0)] public int maxAmmo = 0;
    [Tooltip("開始時の弾数")]
    [Min(0)] public int startAmmo = 0;

    [Header("弾")]
    // 目の高さ10m・手側の歩く速さ3m/sで、70m/s・半径0.35mなら、横に歩く相手に当たるのは約17mまで。
    // それより遠いと、届くまでに相手が体の幅より動くので外れる（止まっている相手には当たる）
    [Tooltip("弾の速さ（m/s）。遅いほど、遠くで横に動いている相手に当たりにくい")]
    public float bulletSpeed = 70f;
    [Tooltip("弾の当たり判定の半径（m）。相手の体の半径（VRTarget.bodyRadius）と足した距離まで近づけば当たる")]
    public float bulletRadius = 0.35f;
    [Tooltip("弾が飛ぶ最大の距離（m）")]
    public float bulletRange = 150f;
    [Tooltip("弾の見た目（任意）。未設定なら bulletColor の球を作る")]
    public GameObject bulletPrefab;
    [Tooltip("弾の見た目の直径（m）。bulletPrefab がないときだけ使う")]
    public float bulletSize = 0.7f;
    public Color bulletColor = new Color(1f, 0.35f, 0.1f);
    [Tooltip("弾が出る位置。目からこれだけ下（m）")]
    public float muzzleDrop = 0.5f;
    [Tooltip("弾が出る位置。目から相手の方へこれだけ前（m）")]
    public float muzzleForward = 1f;

    [Header("演出")]
    [Tooltip("弾が当たった・止まった位置に出すエフェクト（任意）")]
    public GameObject hitEffectPrefab;
    public float hitEffectLifetime = 2f;

    [Tooltip("撃ったとき。引数は狙った相手（当たるとは限らない。遮蔽物を狙ったときはnull）。ネットワーク送信などをここに繋ぐ")]
    public UnityEvent<VRTarget> onAttack = new UnityEvent<VRTarget>();
    [Tooltip("弾が相手に当たったとき")]
    public UnityEvent<VRTarget> onBulletHit = new UnityEvent<VRTarget>();

    /// <summary>弾を撃ったとき。引数は、弾が出た位置と飛ぶ向き、強化弾が追いかける相手（通常弾はnull）。オンラインで、手側の画面にも弾を出すために送る</summary>
    public event Action<Vector3, Vector3, VRTarget> Fired;

    /// <summary>弾が、壊れる遮蔽物に当たったとき。引数は、遮蔽物と当たった所、何発分の傷か（強化弾は残り全部）。オンラインで、ほかの端末でも傷を付けるために送る</summary>
    public event Action<Cover, Vector3, int> CoverStruck;

    float _chargeTimer;
    UnityEngine.Object _chargeOn; // とらえている相手か遮蔽物
    float _nextAttackTime;
    DarumaTurnController _turn;   // だるまさんがころんだでないときはnull
    bool _waitRelease;            // トリガーを離すまで撃たない

    /// <summary>撃てるようになるまでの進み具合 0〜1（照準の円ゲージ表示用）</summary>
    public float ChargeProgress { get; private set; }

    /// <summary>撃てるようになっているか（トリガーを引けば撃つ）</summary>
    public bool IsReady => ChargeProgress >= 1f;

    /// <summary>強化弾を撃てるようになるまでの進み具合 0〜1。相手をとらえていて、弾が足りるときだけ進む</summary>
    public float PowerProgress { get; private set; }

    /// <summary>強化弾を撃てるようになっているか（引いた瞬間に強化弾を撃つ）</summary>
    public bool IsPowerReady => PowerProgress >= 1f;

    /// <summary>強化弾に必要な弾があるか</summary>
    public bool HasPowerAmmo => !UsesAmmo || Ammo >= powerAmmoCost;

    public bool IsCoolingDown => Time.time < _nextAttackTime;

    /// <summary>今の弾数（maxAmmo が 0 のときは使わない）</summary>
    public int Ammo { get; private set; }
    public bool UsesAmmo => maxAmmo > 0;
    public bool HasAmmo => !UsesAmmo || Ammo > 0;
    public bool IsAmmoFull => UsesAmmo && Ammo >= maxAmmo;

    void Reset()
    {
        aimer = GetComponent<GazeAimer>();
    }

    void Awake()
    {
        Ammo = Mathf.Clamp(startAmmo, 0, maxAmmo);
    }

    /// <summary>弾を増やす（最大数まで）。増えたら true</summary>
    public bool AddAmmo(int amount = 1)
    {
        if (!UsesAmmo || amount <= 0 || Ammo >= maxAmmo) return false;
        Ammo = Mathf.Min(Ammo + amount, maxAmmo);
        return true;
    }

    void OnEnable()
    {
        if (aimer == null) aimer = GetComponent<GazeAimer>();
        _turn = GetComponent<DarumaTurnController>();
        if (attackAction != null && attackAction.action != null)
            attackAction.action.Enable();
    }

    void Update()
    {
        VRTarget target = aimer != null ? aimer.CurrentTarget : null;
        Cover cover = aimer != null && target == null ? aimer.CurrentCover : null;
        UnityEngine.Object aimed = target != null ? (UnityEngine.Object)target : cover;

        bool pulled = IsTriggerPulled(out bool pressed);
        if (_turn != null && _turn.isActiveAndEnabled && !_turn.IsFacingField)
        {
            _waitRelease = true; // 背中を向けている間は撃たず、振り向いたら一度離すまで待つ
            aimed = null;
        }
        else if (_waitRelease)
        {
            if (pulled) pulled = pressed = false;
            else _waitRelease = false;
        }

        // とらえる相手が変わったら、はじめから貯め直す
        if (aimed != _chargeOn)
        {
            _chargeOn = aimed;
            _chargeTimer = 0f;
        }

        // 弾切れのときは、とらえても貯まらない
        if (aimed == null || IsCoolingDown || !HasAmmo)
        {
            _chargeTimer = 0f;
            ChargeProgress = 0f;
            PowerProgress = 0f;
            return;
        }

        // 強化弾は、相手をとらえていて、弾が足りるときだけ貯まる。貯まらないときは、通常弾のところで止める
        bool canPower = target != null && HasPowerAmmo;
        _chargeTimer += Time.deltaTime;
        if (!canPower) _chargeTimer = Mathf.Min(_chargeTimer, chargeTime);
        ChargeProgress = chargeTime > 0f ? Mathf.Clamp01(_chargeTimer / chargeTime) : 1f;
        PowerProgress = !canPower || !IsReady ? 0f
            : powerChargeTime > 0f ? Mathf.Clamp01((_chargeTimer - chargeTime) / powerChargeTime) : 1f;

        // 強化弾は、貯まってから引いた瞬間だけ撃つ。
        // 通常弾は、撃てるようになっていれば引いた瞬間に、引いたまま待っていれば撃てるようになった瞬間に撃つ
        if (IsPowerReady && pressed) Attack(target, true);
        else if (IsReady && pulled) Attack(target, false);
    }

    /// <summary>トリガーを引いているか。pressedは、このコマで引き始めたか。押してすぐ離したコマも数える。光の玉を押すのにも使う</summary>
    public bool IsTriggerPulled(out bool pressed)
    {
        bool held = false;
        pressed = false;

        var action = attackAction != null ? attackAction.action : null;
        if (action != null)
        {
            held |= action.IsPressed();
            pressed |= action.WasPressedThisFrame();
        }

        var mouse = Mouse.current; // スマホでは、リモコンがマウスとしてつながる
        if (mouse != null)
        {
            held |= mouse.leftButton.isPressed;
            pressed |= mouse.leftButton.wasPressedThisFrame;
        }

        var pad = Gamepad.current;
        if (pad != null)
        {
            held |= pad.rightTrigger.isPressed;
            pressed |= pad.rightTrigger.wasPressedThisFrame;
        }

#if UNITY_EDITOR
        var kb = Keyboard.current;
        if (debugKey != Key.None && kb != null)
        {
            held |= kb[debugKey].isPressed;
            pressed |= kb[debugKey].wasPressedThisFrame;
        }
#endif
        return held || pressed;
    }

    /// <summary>狙っている所（相手か遮蔽物）へ撃つ。遮蔽物を狙っているときは target が null。powerなら強化弾</summary>
    void Attack(VRTarget target, bool power)
    {
        _nextAttackTime = Time.time + cooldown;
        _chargeTimer = 0f;
        ChargeProgress = 0f;
        PowerProgress = 0f;
        if (UsesAmmo) Ammo = Mathf.Max(0, Ammo - (power ? powerAmmoCost : 1));

        Fire(target != null ? target.AimPosition : aimer.AimPoint, power ? target : null);
        onAttack.Invoke(target);
    }

    /// <summary>aimの位置へ弾を撃つ。弾は目の少し下・少し前から出て、aimを通って飛ぶ。chaseがあれば、それを追いかける強化弾。</summary>
    void Fire(Vector3 aim, VRTarget chase)
    {
        Vector3 eye = aimer != null && aimer.Head != null ? aimer.Head.position : transform.position;
        Vector3 origin = eye + Vector3.down * muzzleDrop + (aim - eye).normalized * muzzleForward;
        Vector3 direction = (aim - origin).normalized;
        bool power = chase != null;
        Launch(origin, direction, power, power ? Chase(chase) : null, (struck, blocker, point) => OnBulletImpact(struck, blocker, point, power));
        Fired?.Invoke(origin, direction, chase);
    }

    /// <summary>
    /// ほかの端末のVRが撃った弾を、見た目だけ出す。この端末のキャラには当たらない（当たったかはVRの端末が決める）。
    /// powerなら強化弾で、homingが返す所を追いかける。このコンポーネントが無効（VRがほかの端末）でも使える。
    /// </summary>
    public void ShowBullet(Vector3 origin, Vector3 direction, bool power = false, Func<Vector3?> homing = null) =>
        Launch(origin, direction, power, homing, null);

    /// <summary>
    /// 強化弾が追いかける所。隠れきった相手は弾が当たらないので、その前の遮蔽物を追う（すり抜けないように）。
    /// 相手がやられた（VRTarget が無効で、隠れきってもいない）ら null を返し、弾は見失う
    /// </summary>
    public static Func<Vector3?> Chase(VRTarget target) => () =>
        target == null ? null
        : target.isActiveAndEnabled ? target.AimPosition
        : target.IsConcealed ? Cover.InFrontOf(target.transform.position, target.AimPosition)
        : (Vector3?)null;

    void Launch(Vector3 origin, Vector3 direction, bool power, Func<Vector3?> homing, Action<VRTarget, Collider, Vector3> impacted)
    {
        var bullet = VRBullet.Create(bulletPrefab, power ? powerSize : bulletSize, power ? powerColor : bulletColor);
        bullet.Launch(origin, direction, power ? powerSpeed : bulletSpeed, bulletRadius, bulletRange, impacted);
        if (power && homing != null) bullet.Homing(homing, powerTurnRate);
    }

    void OnBulletImpact(VRTarget struck, Collider blocker, Vector3 point, bool power)
    {
        if (hitEffectPrefab != null)
        {
            var fx = Instantiate(hitEffectPrefab, point, Quaternion.identity);
            Destroy(fx, hitEffectLifetime);
        }
        if (blocker != null && blocker.TryGetComponent<Cover>(out var cover) && cover.Remaining > 0)
        {
            // ほかの端末にも知らせて、この端末でも傷を付ける。壊れると、裏に隠れていた人がよろける。強化弾は1発で壊す
            int hits = power ? cover.Remaining : 1;
            CoverStruck?.Invoke(cover, point, hits);
            for (int i = 0; i < hits; i++) cover.TakeHit(point);
        }
        if (struck == null) return;
        struck.ReceiveHit();
        onBulletHit.Invoke(struck);
    }
}
