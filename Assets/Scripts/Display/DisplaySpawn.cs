using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// 出る場所を、上から見た画面で選ぶ。候補は一番後ろの列の遮蔽物の裏。
/// 「後ろ」はFieldCenter(VRの位置)から遠い方。出たキャラはFieldCenterの方を向く。
/// 指で狙って撃つと、そこにキャラが出て一人称の画面になる。
/// 他のキャラがいる場所は赤くなって選べない(早い者勝ち)。そのキャラが離れるか倒されると、また選べる。
/// 倒されたときは、少し待ってから選べるようになり、時間内に選ばなければランダムな位置に出る。
/// 動作確認用に、Kキーで選び直せる(待ち時間も制限時間もなし)。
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
    [Tooltip("倒されてから、出撃位置を選べるようになるまでの秒数")]
    [SerializeField] float respawnWait = 3f;
    [Tooltip("倒された後、この秒数以内に選ばなければランダムな位置に出る")]
    [SerializeField] float selectLimit = 5f;
    [SerializeField] float markerSize = 5f;
    [Tooltip("上から見た画面で、遮蔽物の外側に空ける余白(m)")]
    [SerializeField] float viewMargin = 2f;
    [SerializeField] Color markerColor = new Color(0.2f, 0.6f, 1f);
    [SerializeField] Color selectedColor = new Color(1f, 0.85f, 0.1f);
    [SerializeField] Color takenColor = new Color(0.9f, 0.15f, 0.15f);
    [Tooltip("出撃位置からこの距離以内に他のキャラがいたら、そこは選べない(m)")]
    [SerializeField] float takenRadius = 1.5f;

    /// <summary>上から見た画面を出している間はtrue(脱落した後も含む)。</summary>
    public bool IsSelecting { get; private set; }
    bool eliminated;
    float selectableAt;                    // これより前は選べない
    float deadline = float.PositiveInfinity; // これを過ぎたら自動で出る
    bool IsWaiting => Time.time < selectableAt;
    /// <summary>選ぶのに制限時間があるか。倒された後はある。試合の最初はない(まだ試合時間も進んでいない)。</summary>
    public bool HasTimeLimit => !float.IsPositiveInfinity(deadline);

    DisplayCharacter character;
    PlayerScreen screen;
    Camera overhead;
    Vector3 forward; // 手の側が攻めていく向き。FieldCenterがなければ、上から見た画面の上になる
    Vector3 viewUp;  // 上から見た画面の上の向き。FieldCenterがあれば、出撃位置から中心(VR)を見る向き
    Vector3 center;  // 扇の中心
    Material normal, selected, taken;
    readonly List<(Vector3 point, Renderer marker, Cover cover)> spots = new List<(Vector3, Renderer, Cover)>();

    public float TakenRadius => takenRadius;
    /// <summary>オンラインで、ホストに出撃を頼む。空いていれば、ホストからSpawnAtが届く。</summary>
    public System.Action<Cover> Request { private get; set; }
    float nextRequest;

    void Awake()
    {
        character = GetComponent<DisplayCharacter>();
        screen = GetComponent<PlayerScreen>();
        forward = viewUp = transform.forward;
        normal = new Material(markerMaterial) { color = markerColor };
        selected = new Material(markerMaterial) { color = selectedColor };
        taken = new Material(markerMaterial) { color = takenColor };
    }

    void Start() => BeginSelection();

    void OnEnable() => RenderPipelineManager.beginCameraRendering += ShowOwnMarkersOnly;
    void OnDisable() => RenderPipelineManager.beginCameraRendering -= ShowOwnMarkersOnly;

    /// <summary>マーカーは自分の上からの画面にだけ映す(2人のとき、相手の画面に出ないように)。</summary>
    void ShowOwnMarkersOnly(ScriptableRenderContext context, Camera camera)
    {
        foreach (var (_, marker, _) in spots) marker.forceRenderingOff = camera != overhead;
    }

    /// <summary>キャラを消して、出る場所を選ぶ画面にする。すぐ選べて、制限時間はない。</summary>
    public void BeginSelection() => Open(0f, float.PositiveInfinity);

    /// <summary>倒されたとき。少し待ってから選べるようになり、時間切れならランダムな位置に出る。</summary>
    public void BeginRespawn() => Open(respawnWait, selectLimit);

    void Open(float wait, float limit)
    {
        if (IsSelecting) return;
        var covers = FindObjectsByType<Cover>();
        if (covers.Length == 0) return; // 選ぶ場所がないので、そのまま
        IsSelecting = true;
        selectableAt = Time.time + wait;
        deadline = selectableAt + limit;
        character.Despawn();

        center = FindCenter();
        float rearmost = 0f;
        foreach (var cover in covers) rearmost = Mathf.Max(rearmost, DistanceFromCenter(cover));
        bool hasStarts = false; // ステージが出撃位置を決めているなら、そこだけ
        foreach (var cover in covers) hasStarts |= cover.GetComponent<StartCover>() != null;
        foreach (var cover in covers)
        {
            if (hasStarts ? cover.GetComponent<StartCover>() == null : DistanceFromCenter(cover) < rearmost - rowDepth) continue;
            var point = PointBehind(cover);
            var marker = MakeMarker(point);
            marker.enabled = wait <= 0f; // 待っている間は見せない
            spots.Add((point, marker, cover));
        }
        viewUp = ViewUp();
        ShowOverhead(covers);
    }

    /// <summary>
    /// 上から見た画面の上の向き。中心(VR)があれば、出撃位置の真ん中から中心を見る向きにして、VRが奥(上)に来るようにする。
    /// </summary>
    Vector3 ViewUp()
    {
        if (spots.Count == 0 || FindAnyObjectByType<FieldCenter>() == null) return forward;
        var mean = Vector3.zero;
        foreach (var (point, _, _) in spots) mean += point;
        var toCenter = Flat(center - mean / spots.Count);
        return toCenter.sqrMagnitude > 0.01f ? toCenter.normalized : forward;
    }

    /// <summary>その遮蔽物から出撃する位置。中心から見て、遮蔽物の向こう側。</summary>
    public Vector3 PointBehind(Cover cover)
    {
        var point = cover.HidePoint(Flat(FindCenter() - cover.Bounds.center), standoff);
        point.y = transform.position.y;
        return point;
    }

    /// <summary>キャラを消して、もう出られない画面にする。</summary>
    public void ShowEliminated()
    {
        eliminated = true;
        IsSelecting = true;
        ClearMarkers();
        character.Despawn();
        ShowOverhead(FindObjectsByType<Cover>());
    }

    void ClearMarkers()
    {
        foreach (var (_, marker, _) in spots) Destroy(marker.gameObject);
        spots.Clear();
    }

    /// <summary>狙っているマーカーを目立たせる。</summary>
    public void Highlight(Vector2 viewportPoint)
    {
        if (IsWaiting) return;
        int index = Pick(viewportPoint);
        for (int i = 0; i < spots.Count; i++)
            spots[i].marker.sharedMaterial = IsTaken(spots[i].point) ? taken : i == index ? selected : normal;
    }

    /// <summary>狙った所のマーカーに出る。マーカーを外したときや、待ち時間の間は何もしない。</summary>
    public void Select(Vector2 viewportPoint)
    {
        if (!IsSelecting || IsWaiting) return;
        int index = Pick(viewportPoint);
        if (index >= 0) Choose(index);
    }

    void Choose(int index)
    {
        if (Request == null) SpawnAt(spots[index].cover);
        else if (Time.time >= nextRequest) // 返事を待つ間に、何度も頼まない
        {
            nextRequest = Time.time + 0.5f;
            Request(spots[index].cover);
        }
    }

    /// <summary>その遮蔽物の裏に出る。</summary>
    public void SpawnAt(Cover cover)
    {
        var point = PointBehind(cover);
        var facing = Quaternion.LookRotation(Flat(center - point));

        ClearMarkers();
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

    /// <summary>他のキャラがそこにいるか。</summary>
    bool IsTaken(Vector3 point)
    {
        foreach (var other in FindObjectsByType<DisplayCharacter>())
            if (other != character && other.IsAlive && Flat(other.transform.position - point).magnitude < takenRadius)
                return true;
        foreach (var other in FindObjectsByType<RemoteHand>())
            if (other.IsAlive && Flat(other.transform.position - point).magnitude < takenRadius) return true;
        return false;
    }

    /// <summary>手が映っていなくても、埋まった場所はすぐ赤くし、空いたら戻す。</summary>
    void UpdateMarkers()
    {
        foreach (var (point, marker, _) in spots)
        {
            marker.enabled = true;
            if (IsTaken(point)) marker.sharedMaterial = taken;
            else if (marker.sharedMaterial == taken) marker.sharedMaterial = normal;
        }
    }

    void SpawnAtRandom()
    {
        var free = new List<int>();
        for (int i = 0; i < spots.Count; i++)
            if (!IsTaken(spots[i].point)) free.Add(i);
        if (free.Count > 0) Choose(free[Random.Range(0, free.Count)]); // 全部埋まっていたら、空くまで待つ
    }

    /// <summary>画面上で一番近い、空いているマーカー。pickRadiusより遠ければ-1。</summary>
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
        return best >= 0 && IsTaken(spots[best].point) ? -1 : best;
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
            overhead.cullingMask = GetComponentInChildren<Camera>(true).cullingMask; // 映す物は目のカメラと同じ
        }
        if (screen != null) overhead.rect = screen.Viewport;
        var rotation = Quaternion.LookRotation(Vector3.down, viewUp);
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
        foreach (var (point, _, _) in spots) Include(point);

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
        if (keyboard != null && !OnlineSession.InMatch && keyboard.kKey.wasPressedThisFrame) BeginSelection();

        if (!IsSelecting || eliminated || IsWaiting) return;
        UpdateMarkers();
        if (Time.time >= deadline) SpawnAtRandom();
    }

    string Title()
    {
        if (eliminated) return "脱落";
        if (IsWaiting) return $"復活まで {Mathf.CeilToInt(selectableAt - Time.time)}";
        if (float.IsPositiveInfinity(deadline)) return "出撃位置を選ぶ";
        return $"出撃位置を選ぶ  {Mathf.CeilToInt(deadline - Time.time)}";
    }

    void OnGUI()
    {
        if (!IsSelecting || MatchJudge.HidesOverlays) return; // 勝敗の演出は画面全体で出す
        var area = PlayerScreen.AreaOf(screen);
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Screen.height / 20,
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(area.x, area.height * 0.04f, area.width, area.height * 0.1f), Title(), style);
    }
}
