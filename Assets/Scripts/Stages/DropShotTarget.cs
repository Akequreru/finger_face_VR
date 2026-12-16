using UnityEngine;

[RequireComponent(typeof(Renderer))]
public class DropShotTarget : MonoBehaviour
{
    [Header("ヒット時の演出")]
    [SerializeField] private Material hitMaterial;
    [SerializeField] private float hitFlashSeconds = 0.5f;

    [Header("落下制御の連携")]
    [Tooltip("未指定の場合は、親階層または子階層から DropTriggerController を自動検索します")]
    [SerializeField] private DropTriggerController dropController;

    private Renderer _body;
    private Material _originalMaterial;
    private float _revertAtTime;

    public int HitCount { get; private set; }

    private void Awake()
    {
        _body = GetComponent<Renderer>();
        _originalMaterial = _body.material;

        if (dropController == null)
        {
            dropController = GetComponentInParent<DropTriggerController>();
        }

        if (dropController == null)
        {
            dropController = GetComponentInChildren<DropTriggerController>();
        }
    }

    public void Hit()
    {
        HitCount++;
        if (hitMaterial == null)
        {
            _body.material = _originalMaterial;
        }
        else
        {
            _body.material = hitMaterial;
        }
        _revertAtTime = Time.time + hitFlashSeconds;
        Debug.Log($"Hit {name} ({HitCount})");

        if (dropController != null)
        {
            dropController.RaiseFlagAndDrop();
        }
        else
        {
            Debug.LogWarning($"{nameof(DropShotTarget)}: dropController が見つかりません。", this);
        }
    }

    private void Update()
    {
        if (_revertAtTime > 0f && Time.time > _revertAtTime)
        {
            _body.material = _originalMaterial;
            _revertAtTime = 0f;
        }
    }
}
