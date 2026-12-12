using UnityEngine;

/// <summary>手の側のゴール。この円の中に1人でも入ったら、手の側の勝ち。位置と大きさは仮。</summary>
public class Goal : MonoBehaviour
{
    [SerializeField] float radius = 2.5f;

    public bool Contains(Vector3 point)
    {
        var offset = point - transform.position;
        offset.y = 0f;
        return offset.magnitude <= radius;
    }

    public float Radius => radius;

    void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, radius);
    }
}
