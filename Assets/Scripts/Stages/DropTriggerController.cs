using UnityEngine;

public class DropTriggerController : MonoBehaviour
{
    [Header("落下オブジェクト設定")]
    [SerializeField] private GameObject fallingPrefab;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private float fallSpeed = 8f;

    [Header("状態（確認用）")]
    [SerializeField] private bool isDropActive;

    private GameObject _currentFallingInstance;

    public bool IsDropActive => isDropActive;

    /// <summary>
    /// ヒット時に呼ばれる：まだ落ちていない状態ならフラグを立てて出現・落下させる
    /// </summary>
    public void RaiseFlagAndDrop()
    {
        if (isDropActive)
        {
            return;
        }

        if (fallingPrefab == null)
        {
            Debug.LogWarning($"{nameof(DropTriggerController)}: fallingPrefab が設定されていません。", this);
            return;
        }

        isDropActive = true;

        Vector3 startPos = spawnPoint != null
            ? spawnPoint.position
            : transform.position + Vector3.up * 10f;

        _currentFallingInstance = Instantiate(fallingPrefab, startPos, Quaternion.identity);

        FallingObjectBehavior behavior = _currentFallingInstance.GetComponent<FallingObjectBehavior>();
        if (behavior == null)
        {
            behavior = _currentFallingInstance.AddComponent<FallingObjectBehavior>();
        }

        behavior.Initialize(this, fallSpeed);
    }

    /// <summary>
    /// 落下オブジェクトが壊れたときに呼ばれる：フラグを下ろして再ヒット待ちに戻す
    /// </summary>
    public void NotifyFallingDestroyed()
    {
        _currentFallingInstance = null;
        isDropActive = false;
    }
}
