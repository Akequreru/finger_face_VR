using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 出る場所を、上から見た画面で選ぶ。候補は一番後ろの列の遮蔽物の裏。
/// 「後ろ」はFieldCenter(VRの位置)から遠い方。出たキャラはFieldCenterの方を向く。
/// 指で狙って撃つと、そこにキャラが出て一人称の画面になる。
/// 動作確認用に、Kキーで選び直せる。
/// </summary>
[RequireComponent(typeof(DisplayCharacter))]
public class DisplaySpawn : MonoBehaviour
{
    [SerializeField] Material markerMaterial;
    [Tooltip("一番後ろの遮蔽物と、中心からの距離の差がこれ以内のものを同じ列とみなす")]
    [SerializeField] float rowDepth = 2f;
    [Tooltip("遮蔽物の面からこの距離に出る")]
    [SerializeField] float standoff = 1f;
    [Tooltip("狙いがマーカーからこれ以上離れていたら選ばない(画面の高さを1とした比率)")]
    [SerializeField] float pickRadius = 0.15f;
    [SerializeField] float markerSize = 1.2f;
    [Tooltip("上から見た画面で、遮蔽物の外側に空ける余白(m)")]
    [SerializeField] float viewMargin = 2f;
    [SerializeField] Color markerColor = new Color(0.2f, 0.6f, 1f);
    [SerializeField] Color selectedColor = new Color(1f, 0.85f, 0.1f);

    public bool IsSelecting { get; private set; }

    DisplayCharacter character;
    Camera overhead;
    Vector3 forward; // 手の側が攻めていく向き。上から見た画面の上になる
    Vector3 center;  // 扇の中心
    Material normal, selected;
    readonly List<(Vector3 point, Renderer marker)> spots = new List<(Vector3, Renderer)>();

    void Awake()
    {
        character = GetComponent<DisplayCharacter>();
        forward = transform.forward;
        normal = new Material(markerMaterial) { color = markerColor };
        selected = new Material(markerMaterial) { color = selectedColor };
    }

    void Start() => BeginSelection();

    /// <summary>キャラを消して、出る場所を選ぶ画面にする。</summary>
    public void BeginSelection()
    {
        if (IsSelecting) return;
        var covers = FindObjectsByType<Cover>();
        if (covers.Length == 0) return; // 選ぶ場所がないので、そのまま
        IsSelecting = true;
        character.Despawn();

        center = FindCenter();
        float rearmost = 0f;
        foreach (var cover in covers) rearmost = Mathf.Max(rearmost, DistanceFromCenter(cover));
        foreach (var cover in covers)
        {
            if (DistanceFromCenter(cover) < rearmost - rowDepth) continue;
            // 中心から見て、遮蔽物の向こう側
            var point = cover.HidePoint(Flat(center - cover.Bounds.center), standoff);
            point.y = transform.position.y;
            spots.Add((point, MakeMarker(point)));
        }
        ShowOverhead(covers);
    }

    /// <summary>狙っているマーカーを目立たせる。</summary>
    public void Highlight(Vector2 viewportPoint)
    {
        int index = Pick(viewportPoint);
        for (int i = 0; i < spots.Count; i++) spots[i].marker.sharedMaterial = i == index ? selected : normal;
    }

    /// <summary>狙った所のマーカーに出る。マーカーを外したら何もしない。</summary>
    public void Select(Vector2 viewportPoint)
    {
        if (!IsSelecting) return;
        int index = Pick(viewportPoint);
        if (index < 0) return;
        var point = spots[index].point;
        var facing = Quaternion.LookRotation(Flat(center - point));

        foreach (var (_, marker) in spots) Destroy(marker.gameObject);
        spots.Clear();
        overhead.enabled = false;
        IsSelecting = false;
        character.Spawn(point, facing);
    }

    /// <summary>FieldCenterがなければ、ずっと前方を中心にする(まっすぐ並んだ列になる)。</summary>
    Vector3 FindCenter()
    {
        var field = FindAnyObjectByType<FieldCenter>();
        return field != null ? field.transform.position : transform.position + forward * 1000f;
    }

    float DistanceFromCenter(Cover cover) => Flat(cover.Bounds.center - center).magnitude;

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>画面上で一番近いマーカー。pickRadiusより遠ければ-1。</summary>
    int Pick(Vector2 viewportPoint)
    {
        int best = -1;
        float bestDistance = pickRadius;
        for (int i = 0; i < spots.Count; i++)
        {
            var offset = (Vector2)overhead.WorldToViewportPoint(spots[i].point) - viewportPoint;
            offset.x *= overhead.aspect;
            if (offset.magnitude >= bestDistance) continue;
            (best, bestDistance) = (i, offset.magnitude);
        }
        return best;
    }

    Renderer MakeMarker(Vector3 point)
    {
        var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = "SpawnMarker";
        Destroy(marker.GetComponent<Collider>());
        marker.transform.position = point + Vector3.up * 0.05f;
        marker.transform.localScale = new Vector3(markerSize, 0.03f, markerSize);
        var renderer = marker.GetComponent<Renderer>();
        renderer.sharedMaterial = normal;
        return renderer;
    }

    /// <summary>遮蔽物と出る場所が全部入るように、真上から見下ろす。画面の上が前。</summary>
    void ShowOverhead(Cover[] covers)
    {
        if (overhead == null)
        {
            overhead = new GameObject("OverheadCamera").AddComponent<Camera>();
            overhead.orthographic = true;
            overhead.stereoTargetEye = StereoTargetEyeMask.None; // VRには映さない
        }
        var rotation = Quaternion.LookRotation(Vector3.down, forward);
        var toView = Quaternion.Inverse(rotation);
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        void Include(Vector3 world)
        {
            var p = toView * world;
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        foreach (var cover in covers)
        {
            Include(cover.Bounds.min);
            Include(cover.Bounds.max);
        }
        foreach (var (point, _) in spots) Include(point);

        var position = rotation * ((min + max) / 2f);
        position.y = 30f;
        overhead.transform.SetPositionAndRotation(position, rotation);
        var half = (max - min) / 2f;
        overhead.orthographicSize = Mathf.Max(half.y, half.x / overhead.aspect) + viewMargin;
        overhead.enabled = true;
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.kKey.wasPressedThisFrame) BeginSelection();
    }

    void OnGUI()
    {
        if (!IsSelecting) return;
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Screen.height / 20,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(0, Screen.height * 0.04f, Screen.width, Screen.height * 0.1f),
            "出撃位置を選ぶ", style);
    }
}
