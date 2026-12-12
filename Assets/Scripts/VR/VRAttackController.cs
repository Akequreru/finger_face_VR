using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// GazeAimer で狙っている相手に攻撃する。
/// ・Dwell : 一定時間見つめ続けると攻撃（頭の動きだけで遊べる）
/// ・Button: コントローラーのトリガー等で攻撃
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

    [Header("演出")]
    [Tooltip("命中時に相手の位置に出すエフェクト（任意）")]
    public GameObject hitEffectPrefab;
    public float hitEffectLifetime = 2f;

    [Tooltip("攻撃したとき（ネットワーク送信などをここに繋ぐ）")]
    public UnityEvent<VRTarget> onAttack = new UnityEvent<VRTarget>();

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

        target.ReceiveHit();

        if (hitEffectPrefab != null)
        {
            var fx = Instantiate(hitEffectPrefab, target.AimPosition, Quaternion.identity);
            Destroy(fx, hitEffectLifetime);
        }

        onAttack.Invoke(target);
    }
}
