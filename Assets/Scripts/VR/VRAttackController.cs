using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// GazeAimer で狙っている相手に弾を撃つ。
/// ・Dwell : 一定時間見つめ続けると撃つ（頭の動きだけで遊べる）
/// ・Button: コントローラーのトリガー等で撃つ
/// 弾（VRBullet）は、撃った瞬間の相手の位置へまっすぐ飛ぶ。遠くで横に動いている相手には外れる。
/// </summary>
public class VRAttackController : MonoBehaviour
{
    public enum TriggerMode
    {
        Dwell,
        Button,
        DwellOrButton,
    }

    public GazeAimer aimer;
    public TriggerMode mode = TriggerMode.DwellOrButton;

    [Header("Dwell（見つめ続けて攻撃）")]
    [Tooltip("攻撃までに見つめ続ける秒数")]
    public float dwellTime = 1.0f;

    [Header("Button（ボタンで攻撃）")]
    [Tooltip("攻撃ボタン。例: XRI Right Interaction/Activate（右トリガー）")]
    public InputActionReference attackAction;

    [Tooltip("エディタでのデバッグ用キー（実機ビルドでは無効）")]
    public Key debugKey = Key.Enter;

    [Header("共通")]
    [Tooltip("攻撃後、次に攻撃できるまでの秒数")]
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

    [Tooltip("撃ったとき。引数は狙った相手（当たるとは限らない）。ネットワーク送信などをここに繋ぐ")]
    public UnityEvent<VRTarget> onAttack = new UnityEvent<VRTarget>();
    [Tooltip("弾が相手に当たったとき")]
    public UnityEvent<VRTarget> onBulletHit = new UnityEvent<VRTarget>();

    /// <summary>弾を撃ったとき。引数は、弾が出た位置と飛ぶ向き。オンラインで、手側の画面にも弾を出すために送る</summary>
    public event Action<Vector3, Vector3> Fired;

    float _dwellTimer;
    VRTarget _dwellTarget;
    float _nextAttackTime;

    /// <summary>見つめている時間の進み具合 0〜1（照準の円ゲージ表示用）</summary>
    public float DwellProgress { get; private set; }

    public bool IsCoolingDown => Time.time < _nextAttackTime;

    /// <summary>今の弾数（maxAmmo が 0 のときは使わない）</summary>
    public int Ammo { get; private set; }
    public bool UsesAmmo => maxAmmo > 0;
    public bool HasAmmo => !UsesAmmo || Ammo > 0;
    public bool IsAmmoFull => UsesAmmo && Ammo >= maxAmmo;

    bool UsesDwell => mode != TriggerMode.Button;
    bool UsesButton => mode != TriggerMode.Dwell;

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

        // 狙う相手が変わったら見つめ時間をリセット
        if (target != _dwellTarget)
        {
            _dwellTarget = target;
            _dwellTimer = 0f;
        }

        // 弾切れのときは見つめても溜まらない
        if (target == null || IsCoolingDown || !HasAmmo)
        {
            _dwellTimer = 0f;
            DwellProgress = 0f;
            return;
        }

        if (UsesButton && WasButtonPressed())
        {
            Attack(target);
            return;
        }

        if (UsesDwell)
        {
            _dwellTimer += Time.deltaTime;
            DwellProgress = dwellTime > 0f ? Mathf.Clamp01(_dwellTimer / dwellTime) : 1f;
            if (_dwellTimer >= dwellTime)
                Attack(target);
        }
        else
        {
            DwellProgress = 0f;
        }
    }

    bool WasButtonPressed()
    {
        if (attackAction != null && attackAction.action != null && attackAction.action.WasPressedThisFrame())
            return true;

#if UNITY_EDITOR
        var kb = Keyboard.current;
        if (debugKey != Key.None && kb != null && kb[debugKey].wasPressedThisFrame)
            return true;
#endif
        return false;
    }

    void Attack(VRTarget target)
    {
        _nextAttackTime = Time.time + cooldown;
        _dwellTimer = 0f;
        DwellProgress = 0f;
        if (UsesAmmo) Ammo--;

        Fire(target.AimPosition);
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

    void OnBulletImpact(VRTarget struck, Vector3 point)
    {
        if (hitEffectPrefab != null)
        {
            var fx = Instantiate(hitEffectPrefab, point, Quaternion.identity);
            Destroy(fx, hitEffectLifetime);
        }
        if (struck == null) return;
        struck.ReceiveHit();
        onBulletHit.Invoke(struck);
    }
}
