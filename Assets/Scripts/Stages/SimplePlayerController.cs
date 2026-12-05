using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class SimplePlayerController : MonoBehaviour
{
    [Header("Mode")]
    public bool isVrMode = false;
    public GameObject pcCameraObject;
    public GameObject vrRigRoot;

    [Header("Input Actions")]
    public InputActionReference moveAction;
    public InputActionReference lookAction;

    [Header("Settings")]
    public Transform cameraPivot;
    public float moveSpeed = 4.0f;
    public float lookSensitivity = 0.15f;

    private CharacterController _controller;
    private float _pitch;
    private float _verticalVelocity;

    private void Awake()
    {
        _controller = GetComponent<CharacterController>();
        ApplyMode();
    }

    private void OnEnable()
    {
        moveAction?.action.Enable();
        lookAction?.action.Enable();

        if (!isVrMode)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void OnDisable()
    {
        moveAction?.action.Disable();
        lookAction?.action.Disable();
    }

    public void ApplyMode()
    {
        if (pcCameraObject != null) pcCameraObject.SetActive(!isVrMode);
        if (vrRigRoot != null) vrRigRoot.SetActive(isVrMode);
    }

    private void Update()
    {
        HandleMove();

        if (!isVrMode)
        {
            HandlePcLook();
        }
    }

    private void HandleMove()
    {
        Vector2 input = moveAction != null ? moveAction.action.ReadValue<Vector2>() : Vector2.zero;

        // PC時は自分の正面、VR時はHMDの向きを基準に移動方向を決める
        Transform forwardRef = (!isVrMode && pcCameraObject != null) ? pcCameraObject.transform : transform;
        Vector3 forward = Vector3.ProjectOnPlane(forwardRef.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(forwardRef.right, Vector3.up).normalized;

        Vector3 move = (forward * input.y + right * input.x) * moveSpeed;

        // 重力処理
        if (_controller.isGrounded && _verticalVelocity < 0f)
        {
            _verticalVelocity = -2f;
        }
        _verticalVelocity += Physics.gravity.y * Time.deltaTime;
        move.y = _verticalVelocity;

        _controller.Move(move * Time.deltaTime);
    }

    private void HandlePcLook()
    {
        if (lookAction == null || cameraPivot == null) return;

        Vector2 lookDelta = lookAction.action.ReadValue<Vector2>() * lookSensitivity;

        // 左右回転はPlayerRoot全体、上下回転はCameraPivotのみで行う
        transform.Rotate(Vector3.up * lookDelta.x);

        _pitch = Mathf.Clamp(_pitch - lookDelta.y, -80f, 80f);
        cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
    }
}
