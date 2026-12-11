using UnityEngine;

/// <summary>
/// 扇形のフィールドの中心(VRプレイヤーがいる場所)。シーンに1つ置く。
/// ここから遠いほど「後ろ」になる。
/// </summary>
public class FieldCenter : MonoBehaviour
{
    void OnDrawGizmos()
    {
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, 0.5f);
    }
}
