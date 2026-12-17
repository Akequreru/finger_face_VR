using UnityEngine;

/// <summary>
/// ダルマの黒目。VRの視線の上下に合わせて、目の中で上下に動く。
/// 左右はダルマ本体がVRの向きに合わせて回るので、動かさない。
/// </summary>
public class DarumaEyes : MonoBehaviour
{
    [Tooltip("視線の向きを決めるVRの頭")]
    public Transform head;
    [Tooltip("動かす黒目")]
    public Transform[] pupils;
    [Tooltip("真上・真下を見たとき、黒目が中心から動く距離(m)")]
    public float range = 0.15f;
    [Tooltip("この角度(度)見上げる・見下ろすと、黒目が端まで動く")]
    public float fullAngle = 40f;

    Vector3[] home;

    void Start()
    {
        home = new Vector3[pupils.Length];
        for (int i = 0; i < pupils.Length; i++) home[i] = pupils[i].localPosition;
    }

    void LateUpdate()
    {
        if (head == null || home == null) return;
        float pitch = Mathf.Asin(Mathf.Clamp(head.forward.y, -1f, 1f)) * Mathf.Rad2Deg; // 上を見ると正
        float t = Mathf.Clamp(pitch / fullAngle, -1f, 1f);
        for (int i = 0; i < pupils.Length; i++)
            pupils[i].localPosition = home[i] + transform.InverseTransformVector(Vector3.up * (range * t));
    }
}
