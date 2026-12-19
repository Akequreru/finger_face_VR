using UnityEngine;

/// <summary>
/// 手の側から見える、VRプレイヤーの仮の姿。VRの頭と同じ方を向くので、振り向いたのが分かる。
/// 見張りの持ち時間を使い切って目が疲れている間は、光っている顔を暗くする(今は見えていない、という合図)。
/// </summary>
public class VRFigure : MonoBehaviour
{
    [SerializeField] Transform head;
    [Tooltip("目が疲れている間の顔の色")]
    [SerializeField] Color tiredFaceColor = new Color(0.25f, 0.25f, 0.28f, 1f);

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    static readonly int ColorId = Shader.PropertyToID("_Color");

    DarumaTurnController turn; // オンラインでVRがほかの端末のときは無効で、届いた状態が入る
    Renderer face;
    MaterialPropertyBlock block;
    bool shownTired;

    void Start()
    {
        turn = FindAnyObjectByType<DarumaTurnController>(FindObjectsInactive.Include);
        face = FindFace();
    }

    void LateUpdate()
    {
        transform.rotation = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
        bool tired = turn != null && turn.IsTired;
        if (tired != shownTired) ShowTired(tired);
    }

    /// <summary>顔の板。光る材質(Glow)のもの。なければ一番前にあるもの</summary>
    Renderer FindFace()
    {
        Renderer front = null;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("Glow")) return r;
            if (front == null || r.transform.localPosition.z > front.transform.localPosition.z) front = r;
        }
        return front;
    }

    void ShowTired(bool tired)
    {
        shownTired = tired;
        if (face == null) return;
        block ??= new MaterialPropertyBlock();
        block.Clear(); // 空にすると、材質の色に戻る
        if (tired)
        {
            block.SetColor(BaseColorId, tiredFaceColor);
            block.SetColor(ColorId, tiredFaceColor);
        }
        face.SetPropertyBlock(block);
    }
}
