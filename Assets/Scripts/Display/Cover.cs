using UnityEngine;

/// <summary>隠れられる遮蔽物。当たり判定のある物に付けると、移動の行き先になる。</summary>
[RequireComponent(typeof(Collider))]
public class Cover : MonoBehaviour
{
    public Bounds Bounds => GetComponent<Collider>().bounds;

    /// <summary>上から見た四角形(中心・向き・大きさ)。箱でなければ、ワールドの軸に沿った範囲。</summary>
    public (Vector3 center, Quaternion rotation, Vector3 size) Footprint =>
        TryGetComponent<BoxCollider>(out var box)
            ? (transform.TransformPoint(box.center), transform.rotation, Vector3.Scale(box.size, transform.lossyScale))
            : (Bounds.center, Quaternion.identity, Bounds.size);

    /// <summary>forwardの向きに進んできたときに隠れる場所(手前側)。standoffは面からの距離。</summary>
    public Vector3 HidePoint(Vector3 forward, float standoff)
    {
        var bounds = Bounds;
        var f = new Vector3(forward.x, 0f, forward.z).normalized;
        // 手前から中心へ線を飛ばして、手前の面を探す(斜めに置いた遮蔽物でも面からの距離が揃う)
        float reach = bounds.extents.magnitude + 1f;
        var face = GetComponent<Collider>().Raycast(new Ray(bounds.center - f * reach, f), out var hit, reach * 2f)
            ? hit.point : bounds.center;
        var point = face - f * standoff;
        point.y = 0f;
        return point;
    }
}
