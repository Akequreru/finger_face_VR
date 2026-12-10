using UnityEngine;

/// <summary>
/// 動作確認用。発射されたら、カメラから着弾点の方向へRayを飛ばし、当たった物の色を変える。
/// ゲームではこの部分を「GameManagerへ発射を伝える」処理に置き換える。
/// </summary>
public class HandAimShootTest : MonoBehaviour
{
    [SerializeField] HandAimReceiver receiver;
    [SerializeField] Camera targetCamera;
    [SerializeField] float maxDistance = 100f;

    void OnEnable() => receiver.Fired += OnFired;
    void OnDisable() => receiver.Fired -= OnFired;

    void OnFired(Vector2 viewportPoint)
    {
        var ray = targetCamera.ViewportPointToRay(viewportPoint);
        Debug.DrawRay(ray.origin, ray.direction * maxDistance, Color.red, 1f);
        if (Physics.Raycast(ray, out var hit, maxDistance) && hit.collider.TryGetComponent<Renderer>(out var r))
        {
            r.material.color = Random.ColorHSV(0f, 1f, 0.7f, 1f, 0.8f, 1f);
            Debug.Log($"Hit {hit.collider.name}");
        }
    }
}
