using UnityEngine;

public class FallingObjectBehavior : MonoBehaviour
{
    private DropTriggerController _controller;
    private float _fallSpeed = 8f;
    private bool _isBroken;

    public void Initialize(DropTriggerController controller, float fallSpeed)
    {
        _controller = controller;
        _fallSpeed = Mathf.Max(0.01f, fallSpeed);
    }

    private void Update()
    {
        if (_isBroken)
        {
            return;
        }

        transform.position += Vector3.down * (_fallSpeed * Time.deltaTime);
    }

    /// <summary>
    /// 外部（弾・攻撃・地面接触など）から壊すときに呼ぶ
    /// </summary>
    public void BreakObject()
    {
        if (_isBroken)
        {
            return;
        }

        _isBroken = true;

        if (_controller != null)
        {
            _controller.NotifyFallingDestroyed();
        }

        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        // BreakObject() 経由ではなく直接 Destroy された場合の保険
        if (!_isBroken && _controller != null)
        {
            _controller.NotifyFallingDestroyed();
        }
    }
}
