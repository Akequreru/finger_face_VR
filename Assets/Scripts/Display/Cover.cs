using UnityEngine;

/// <summary>隠れられる遮蔽物。当たり判定のある物に付けると、移動の行き先になる。</summary>
[RequireComponent(typeof(Collider))]
public class Cover : MonoBehaviour
{
    public Bounds Bounds => GetComponent<Collider>().bounds;

    /// <summary>forwardの向きに進んできたときに隠れる場所(手前側)。standoffは面からの距離。</summary>
    public Vector3 HidePoint(Vector3 forward, float standoff)
    {
        var bounds = Bounds;
        var f = new Vector3(forward.x, 0f, forward.z).normalized;
        float depth = Mathf.Abs(f.x) * bounds.extents.x + Mathf.Abs(f.z) * bounds.extents.z;
        var point = bounds.center - f * (depth + standoff);
        point.y = 0f;
        return point;
    }
}
