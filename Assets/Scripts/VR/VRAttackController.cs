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
/// 弾（VRBullet）は、撃った瞬間の相手の位置へまっすぐ飛ぶ。遠くで横に動いている相手には外れる。
/// 遮蔽物に当たると傷が付き、何発かで壊れる（Cover.TakeHit）。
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

    /// <summary>弾を撃ったとき。引数は、弾が出た位置と飛ぶ向き。オンラインで、手側の画面にも弾を出すために送る</summary>
    public event Action<Vector3, Vector3> Fired;

    /// <summary>弾が、壊れる遮蔽物に当たったとき。引数は、遮蔽物と当たった所。オンラインで、ほかの端末でも傷を付けるために送る</summary>
    public event Action<Cover, Vector3> CoverStruck;

    float _chargeTimer;
    UnityEngine.Object _chargeOn; // とらえている相手か遮蔽物
    float _nextAttackTime;

    /// <summary>撃てるようになるまでの進み具合 0〜1（照準の円ゲージ表示用）</summary>
    public float ChargeProgress { get; private set; }

    /// <summary>撃てるようになっているか（トリガーを引けば撃つ）</summary>
    public bool IsReady => ChargeProgress >= 1f;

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
        if (attackAction != null && attackAction.action != null)
            attackAction.action.Enable();
    }

    void Update()
    {
        VRTarget target = aimer != null ? aimer.CurrentTarget : null;
        Cover cover = aimer != null && target == null ? aimer.CurrentCover : null;
        UnityEngine.Object aimed = target != null ? (UnityEngine.Object)target : cover;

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
            return;
        }

        _chargeTimer += Time.deltaTime;
        ChargeProgress = chargeTime > 0f ? Mathf.Clamp01(_chargeTimer / chargeTime) : 1f;

        // 撃てるようになっていれば、引いた瞬間に撃つ。引いたまま待っていれば、撃てるようになった瞬間に撃つ
        if (IsReady && IsTriggerPulled())
            Attack(target);
    }

    /// <summary>トリガーを引いているか。押してすぐ離したコマも数える</summary>
    bool IsTriggerPulled()
    {
        var action = attackAction != null ? attackAction.action : null;
        if (action != null && (action.IsPressed() || action.WasPressedThisFrame()))
            return true;

        var mouse = Mouse.current; // スマホでは、リモコンがマウスとしてつながる
        if (mouse != null && (mouse.leftButton.isPressed || mouse.leftButton.wasPressedThisFrame))
            return true;

        var pad = Gamepad.current;
        if (pad != null && (pad.rightTrigger.isPressed || pad.rightTrigger.wasPressedThisFrame))
            return true;

#if UNITY_EDITOR
        var kb = Keyboard.current;
        if (debugKey != Key.None && kb != null && (kb[debugKey].isPressed || kb[debugKey].wasPressedThisFrame))
            return true;
#endif
        return false;
    }

    /// <summary>狙っている所（相手か遮蔽物）へ撃つ。遮蔽物を狙っているときは target が null</summary>
    void Attack(VRTarget target)
    {
        _nextAttackTime = Time.time + cooldown;
        _chargeTimer = 0f;
        ChargeProgress = 0f;
        if (UsesAmmo) Ammo--;

        Fire(target != null ? target.AimPosition : aimer.AimPoint);
        onAttack.Invoke(target);
    }

    /// <summary>aimの位置へ弾を撃つ。弾は目の少し下・少し前から出て、aimを通ってまっすぐ飛ぶ。</summary>
    void Fire(Vector3 aim)
    {
        Vector3 eye = aimer != null && aimer.Head != null ? aimer.Head.position : transform.position;
        Vector3 origin = eye + Vector3.down * muzzleDrop + (aim - eye).normalized * muzzleForward;
        Vector3 direction = (aim - origin).normalized;
        VRBullet.Create(bulletPrefab, bulletSize, bulletColor)
            .Launch(origin, direction, bulletSpeed, bulletRadius, bulletRange, OnBulletImpact);
        Fired?.Invoke(origin, direction);
    }

    /// <summary>
    /// ほかの端末のVRが撃った弾を、見た目だけ出す。この端末のキャラには当たらない（当たったかはVRの端末が決める）。
    /// このコンポーネントが無効（VRがほかの端末）でも使える。
    /// </summary>
    public void ShowBullet(Vector3 origin, Vector3 direction) =>
        VRBullet.Create(bulletPrefab, bulletSize, bulletColor)
            .Launch(origin, direction, bulletSpeed, bulletRadius, bulletRange, null);

    void OnBulletImpact(VRTarget struck, Collider blocker, Vector3 point)
    {
        if (hitEffectPrefab != null)
        {
            var fx = Instantiate(hitEffectPrefab, point, Quaternion.identity);
            Destroy(fx, hitEffectLifetime);
        }
        if (blocker != null && blocker.TryGetComponent<Cover>(out var cover) && cover.IsBreakable)
        {
            // ほかの端末にも知らせて、この端末でも傷を付ける。壊れると、裏に隠れていた人がよろける
            CoverStruck?.Invoke(cover, point);
            cover.TakeHit(point);
        }
        if (struck == null) return;
        struck.ReceiveHit();
        onBulletHit.Invoke(struck);
    }
}
