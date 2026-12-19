using UnityEngine;

/// <summary>
/// 手の側から見える、VRプレイヤーの仮の姿。VRの頭と同じ方を向くので、振り向いたのが分かる。
/// 見張りの持ち時間を使い切って目が疲れている間は、光っている顔を暗くする(今は見えていない、という合図)。
/// HPが減ると、だるま落としの段が抜けて低くなる(DarumaStack。ステージに段があるときだけ)。
/// だるまを倒したときは、Toppleでその場でポテっと後ろに倒れる(勝敗の演出。時間を止めていても動く)。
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

    void Awake()
    {
        if (!TryGetComponent<DarumaStack>(out var stack)) stack = gameObject.AddComponent<DarumaStack>(); // 前に作ったシーンにはないので
        stack.Head = head;
    }

    void Start()
    {
        turn = FindAnyObjectByType<DarumaTurnController>(FindObjectsInactive.Include);
        face = FindFace();
    }

    // 倒れる演出
    float toppleStart = float.PositiveInfinity, toppleSeconds, toppleAngle;
    Quaternion toppleYaw;
    Vector3 basePosition, pivot, boxCenter;

    /// <summary>delay秒後から、seconds秒でその場で後ろにangle度倒れる。最後に一度だけ小さく弾む。向きはそのときのまま止める。</summary>
    public void Topple(float delay, float seconds, float angle)
    {
        toppleYaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
        transform.rotation = toppleYaw;
        basePosition = transform.position;
        // 背中側の下の端を軸に倒し(地面にめり込まないように)、横にずれた分は戻す(その場で倒れる)
        Bounds? bounds = null;
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            if (bounds == null) bounds = r.bounds;
            else { var b = bounds.Value; b.Encapsulate(r.bounds); bounds = b; }
        }
        var box = bounds ?? new Bounds(basePosition, Vector3.one);
        var forward = toppleYaw * Vector3.forward;
        float depth = Mathf.Abs(forward.x) * box.extents.x + Mathf.Abs(forward.z) * box.extents.z;
        pivot = new Vector3(box.center.x, box.min.y, box.center.z) - forward * depth;
        boxCenter = box.center;
        (toppleStart, toppleSeconds, toppleAngle) = (Time.unscaledTime + delay, Mathf.Max(0.01f, seconds), angle);
    }

    void LateUpdate()
    {
        if (!float.IsPositiveInfinity(toppleStart))
        {
            float fall = toppleAngle * Flop(Mathf.Clamp01((Time.unscaledTime - toppleStart) / toppleSeconds));
            var tilt = Quaternion.AngleAxis(-fall, toppleYaw * Vector3.right); // 上が後ろへ
            var moved = pivot + tilt * (boxCenter - pivot) - boxCenter;
            moved.y = 0f; // 横にずれた分だけ戻す
            transform.SetPositionAndRotation(pivot + tilt * (basePosition - pivot) - moved, tilt * toppleYaw);
            return;
        }
        transform.rotation = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
        bool tired = turn != null && turn.IsTired;
        if (tired != shownTired) ShowTired(tired);
    }

    /// <summary>だんだん速く倒れて(最初の7割)、地面で一度だけ小さく弾んで止まる(0〜1)。</summary>
    static float Flop(float x)
    {
        const float fall = 0.7f, bounce = 0.08f;
        if (x < fall) { x /= fall; return x * x; }
        return 1f - bounce * Mathf.Sin(Mathf.PI * (x - fall) / (1f - fall));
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
