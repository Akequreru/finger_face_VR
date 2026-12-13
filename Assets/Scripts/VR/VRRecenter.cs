using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// リセンター：正面の向きと立ち位置（＋目の高さ）を基準に合わせ直す。
/// ・開始直後に自動で1回
/// ・ボタン（初期設定は左コントローラーのメニューボタン）を押したとき
/// 目の高さを固定すると、座っていても立っていても同じ巨人目線になる。
/// </summary>
public class VRRecenter : MonoBehaviour
{
    public XROrigin origin;

    [Tooltip("正面と立ち位置の基準。未設定なら開始時の XR Origin の位置と向き")]
    public Transform anchor;

    [Header("目の高さ")]
    [Tooltip("リセンター時に目の高さを eyeHeight に合わせる（オフなら高さはプレイヤーの実際の姿勢のまま）")]
    public bool fixEyeHeight = true;
    [Tooltip("目の高さ（等身大のときのm。XR Originの拡大率が掛かる。例: 1.4 × 10倍 = 14m）")]
    public float eyeHeight = 1.4f;

    [Header("タイミング")]
    public bool recenterOnStart = true;
    [Tooltip("開始から何秒後にリセンターするか（トラッキングが安定するのを待つ）")]
    public float startDelay = 0.5f;

    [Header("入力")]
    [Tooltip("リセンターのボタン。未設定なら左コントローラーのメニューボタンを使う")]
    public InputActionReference recenterAction;
    [Tooltip("エディタでのデバッグ用キー（実機ビルドでは無効）")]
    public Key debugKey = Key.Backspace;

    InputAction _defaultAction;
    Vector3 _homePosition;
    Vector3 _homeForward;

    void Awake()
    {
        if (origin == null) origin = GetComponentInParent<XROrigin>();
        if (origin == null) origin = FindAnyObjectByType<XROrigin>();

        if (origin != null)
        {
            _homePosition = origin.transform.position;
            _homeForward = origin.transform.forward;
        }
    }

    void OnEnable()
    {
        if (recenterAction != null && recenterAction.action != null)
        {
            recenterAction.action.Enable();
        }
        else
        {
            _defaultAction ??= CreateDefaultAction();
            _defaultAction.Enable();
        }
    }

    void OnDisable()
    {
        _defaultAction?.Disable();
    }

    void OnDestroy()
    {
        _defaultAction?.Dispose();
    }

    IEnumerator Start()
    {
        if (!recenterOnStart) yield break;
        yield return new WaitForSeconds(startDelay);
        Recenter();
    }

    void Update()
    {
        if (WasRecenterPressed())
            Recenter();
    }

    /// <summary>正面の向き・立ち位置・目の高さを基準に合わせる</summary>
    public void Recenter()
    {
        if (origin == null || origin.Camera == null) return;

        Vector3 homePos = anchor != null ? anchor.position : _homePosition;
        Vector3 homeForward = anchor != null ? anchor.forward : _homeForward;
        homeForward = Vector3.ProjectOnPlane(homeForward, Vector3.up);
        if (homeForward.sqrMagnitude < 1e-6f) homeForward = Vector3.forward;

        // 1) 今見ている方向が基準の正面になるように XR Origin を回す
        origin.MatchOriginUpCameraForward(Vector3.up, homeForward.normalized);

        // 2) 頭の位置を基準の立ち位置へ。高さは固定するか、今の高さのままにする
        float scale = origin.transform.lossyScale.y;
        float y = fixEyeHeight
            ? homePos.y + eyeHeight * scale
            : origin.Camera.transform.position.y;
        origin.MoveCameraToWorldLocation(new Vector3(homePos.x, y, homePos.z));
    }

    bool WasRecenterPressed()
    {
        var action = recenterAction != null && recenterAction.action != null ? recenterAction.action : _defaultAction;
        if (action != null && action.WasPressedThisFrame())
            return true;

#if UNITY_EDITOR
        var kb = Keyboard.current;
        if (debugKey != Key.None && kb != null && kb[debugKey].wasPressedThisFrame)
            return true;
#endif
        return false;
    }

    static InputAction CreateDefaultAction()
    {
        var action = new InputAction("Recenter", InputActionType.Button);
        action.AddBinding("<XRController>{LeftHand}/{MenuButton}"); // Questの左コントローラーの≡ボタンなど
        return action;
    }
}
