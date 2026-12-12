using UnityEngine;

/// <summary>手の側から見える、VRプレイヤーの仮の姿。VRの頭と同じ方を向くので、振り向いたのが分かる。</summary>
public class VRFigure : MonoBehaviour
{
    [SerializeField] Transform head;

    void LateUpdate() => transform.rotation = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
}
