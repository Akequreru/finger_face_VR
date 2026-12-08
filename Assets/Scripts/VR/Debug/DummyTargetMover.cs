using UnityEngine;

/// <summary>
/// テスト用：ダミーの相手を2点間で往復させる（端で少し止まる）。
/// 片方の端を壁の裏に置けば「隠れる→出てくる」を再現できる。
/// </summary>
public class DummyTargetMover : MonoBehaviour
{
    [Tooltip("開始位置からの移動量（ワールド座標）")]
    public Vector3 moveOffset = new Vector3(10f, 0f, 0f);
    public float speed = 3f;
    [Tooltip("端に着いたら止まる秒数")]
    public float waitTime = 1.5f;

    Vector3 _start;
    float _t;          // 0 = 開始位置, 1 = 移動先
    int _dir = 1;
    float _waitUntil;

    void Start()
    {
        _start = transform.position;
    }

    void Update()
    {
        if (Time.time < _waitUntil) return;

        float length = moveOffset.magnitude;
        if (length < 0.001f) return;

        _t += _dir * speed * Time.deltaTime / length;
        if (_t >= 1f || _t <= 0f)
        {
            _t = Mathf.Clamp01(_t);
            _dir = -_dir;
            _waitUntil = Time.time + waitTime;
        }

        transform.position = _start + moveOffset * Mathf.SmoothStep(0f, 1f, _t);
    }

    void OnDrawGizmosSelected()
    {
        Vector3 from = Application.isPlaying ? _start : transform.position;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(from, from + moveOffset);
        Gizmos.DrawWireSphere(from + moveOffset, 0.5f);
    }
}
