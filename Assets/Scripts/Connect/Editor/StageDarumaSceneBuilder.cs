using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// TestStageでダルマを遊ぶシーンを作る。メニュー: Tools/Connect/Create TestStage Daruma Scene
/// TestStageを複製して、そこにあるものをそのまま使う(TestStage自体は変えない)。
/// ・VR: VRObjects/VRAvatarの塔が体。その中心が扇の中心で、目は塔のてっぺんの上。当たり判定は塔を囲む1つのカプセル
/// ・手の側: SpawnPointのあるSushiWallが出撃位置。その向きが手の側
/// ・遮蔽物: Obstaclesの下とSushiWallの当たり判定
/// 試し用の操作キャラ(PlayerRoot)だけ外す。
/// </summary>
public static class StageDarumaSceneBuilder
{
    const string BaseScene = "Assets/Scenes/Stages/TestStage.unity";
    const string ScenePath = "Assets/Scenes/Stages/TestStageDaruma.unity";

    /// <summary>一番遠い遮蔽物から、この距離(m)以内のものを同じ列として出撃位置にする。</summary>
    const float RowDepth = 3f;

    /// <summary>ダルマのモデルの高さのうち、目がある所(0が足元、1が頭のてっぺん)。</summary>
    const float EyeRatio = 0.6f;

    /// <summary>ダルマのモデルの顔が+Zを向くように回す角度(度)。顔が違う向きなら変える(右に90度回すなら90)。</summary>
    const float FaceYaw = 0f;
    /// <summary>黒目の位置: 顔の幅に対する、中心からの左右の距離と、大きさ。</summary>
    const float PupilSpread = 0.17f, PupilSize = 0.09f;

    static ConnectSceneBuilder.Placement placement;

    [MenuItem("Tools/Connect/Create TestStage Daruma Scene")]
    public static void Create()
    {
        placement = new ConnectSceneBuilder.Placement { drawBody = false };
        ConnectSceneBuilder.Create(ScenePath, BaseScene, BuildStage, () => placement);
    }

    static void BuildStage()
    {
        if (Find("PlayerRoot") is { } old) Object.DestroyImmediate(old.gameObject);

        // VR: 塔の大きさから、中心と目の高さを決める
        var avatar = Find("VRObjects")?.Find("VRAvatar");
        var center = Vector3.zero;
        if (avatar != null)
        {
            // 塔の体(Body)だけで測る。ほかの飾りが混ざると、中心がずれる
            var body = avatar.Find("Body") ?? avatar;
            var bounds = new Bounds(body.position, Vector3.zero);
            bool first = true;
            foreach (var renderer in body.GetComponentsInChildren<Renderer>())
            {
                if (first) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                first = false;
            }
            center = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            placement.eyeHeight = bounds.max.y - bounds.min.y + 0.5f;
            placement.bodyRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);

            // 目はダルマのモデルの顔の高さ
            var daruma = avatar.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.Contains("daruma"));
            if (daruma != null)
            {
                daruma.rotation = Quaternion.Euler(0f, FaceYaw, 0f); // 回した後の大きさで測る
                var darumaBounds = new Bounds(daruma.position, Vector3.zero);
                bool any = false;
                foreach (var renderer in daruma.GetComponentsInChildren<Renderer>())
                {
                    if (!any) darumaBounds = renderer.bounds;
                    else darumaBounds.Encapsulate(renderer.bounds);
                    any = true;
                }
                if (any)
                {
                    placement.eyeHeight = darumaBounds.min.y + darumaBounds.size.y * EyeRatio - center.y;
                    placement.bodyRadius = Mathf.Max(placement.bodyRadius, darumaBounds.extents.x, darumaBounds.extents.z);
                }
            }
            else Debug.LogWarning("ダルマのモデル(名前にdarumaを含む)が見つからないので、目は塔の上に置きます");

            if (daruma != null)
            {
                // ダルマ本人の画面には映さない。顔も透けて見える。向きはVRに合わせて回す
                foreach (var renderer in daruma.GetComponentsInChildren<Renderer>()) renderer.gameObject.layer = PCVRControl.HandOnlyLayer;
                placement.follower = daruma;
                placement.afterBuild = head => BuildEyes(daruma, head);
            }

            // 下に積んである塔は、VR本人の画面には映さない(手の側からは見える)
            foreach (var renderer in body.GetComponentsInChildren<Renderer>()) renderer.gameObject.layer = PCVRControl.HandOnlyLayer;
            // 塔の当たり判定は、弾をVRの体として受けられないので外し、カプセルに任せる
            // (ダルマのモデルのものは、黒目の位置を測るのに使うので、後で外す)
            foreach (var collider in avatar.GetComponentsInChildren<Collider>())
                if (daruma == null || !collider.transform.IsChildOf(daruma)) collider.enabled = false;
        }
        else Debug.LogWarning("VRObjects/VRAvatarが見つからないので、VRはステージの原点に置きます");
        new GameObject("FieldCenter").AddComponent<FieldCenter>().transform.position = center;

        // 遮蔽物
        int covers = 0;
        var colliders = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
            .Where(c => !c.isTrigger && !(c is TerrainCollider) && IsObstacle(c.transform) && !IsUnder(c.transform, avatar));
        foreach (var collider in colliders)
        {
            if (collider.GetComponent<Cover>() != null) continue;
            collider.gameObject.AddComponent<Cover>();
            covers++;
        }

        // 手の側の出撃位置: 中心から一番遠い列(最遠からRowDepth以内)の遮蔽物だけ
        var all = Object.FindObjectsByType<Cover>(FindObjectsSortMode.None);
        float Distance(Cover c) => Vector3.ProjectOnPlane(c.GetComponent<Collider>().bounds.center - center, Vector3.up).magnitude;
        float farthest = all.Length == 0 ? 0f : all.Max(Distance);
        var spawnPoint = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).FirstOrDefault(t => t.name == "SpawnPoint");
        int starts = 0;
        var report = new System.Text.StringBuilder();
        foreach (var cover in all.OrderByDescending(Distance))
        {
            bool far = Distance(cover) >= farthest - RowDepth;
            if (cover.TryGetComponent<StartCover>(out var mark) && !far) Object.DestroyImmediate(mark);
            if (far && cover.GetComponent<StartCover>() == null) cover.gameObject.AddComponent<StartCover>();
            if (far) starts++;
            report.AppendLine($"  {(far ? "出撃" : "    ")} {Distance(cover):F1}m {Path(cover.transform)}");
        }
        Debug.Log($"遮蔽物の一覧(中心からの距離):\n{report}");
        // 手の側の向きと最初の位置は、SpawnPointから中心を見る向き
        var spawn = spawnPoint;
        if (spawn != null)
        {
            var toHand = Vector3.ProjectOnPlane(spawn.position - center, Vector3.up);
            placement.toHand = toHand;
            var rotation = Quaternion.LookRotation(-toHand); // 中心(ダルマ)が奥になる
            var start = new Vector3(spawn.position.x, GroundY(spawn.position), spawn.position.z);
            var players = Object.FindObjectsByType<PlayerScreen>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .OrderBy(p => p.name).ToArray();
            for (int i = 0; i < players.Length; i++)
                players[i].transform.SetPositionAndRotation(start + rotation * Vector3.right * (1.5f * i), rotation);
        }
        else Debug.LogWarning("SpawnPointが見つからないので、手の側の向きはそのままです");

        DisplayPlayerSceneBuilder.BuildGoal();
        Debug.Log($"TestStageのダルマ: 中心 {center}、遮蔽物 {covers}個(出撃位置 {starts}個)、VRの目の高さ {placement.eyeHeight:F1}m");
    }

    static bool IsObstacle(Transform t)
    {
        for (; t != null; t = t.parent)
            if (t.name == "Obstacles" || t.name.StartsWith("SushiWall")) return true;
        return false;
    }

    /// <summary>coverとpointが同じSushiWallの下にあるか。</summary>
    static bool IsSameWall(Transform cover, Transform point)
    {
        for (var wall = cover; wall != null; wall = wall.parent)
            if (wall.name.StartsWith("SushiWall")) return point.IsChildOf(wall);
        return false;
    }

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

    /// <summary>pointの真下の床の高さ。見つからなければpointの高さ。</summary>
    static float GroundY(Vector3 point)
    {
        Physics.SyncTransforms();
        float y = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(point + Vector3.up * 10f, Vector3.down, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (hit.collider.GetComponentInParent<Cover>() == null && hit.point.y > y && hit.point.y <= point.y + 1f) y = hit.point.y;
        return float.IsNegativeInfinity(y) ? point.y : y;
    }

    /// <summary>ダルマの顔に黒目を2つ置き、VRの視線の上下に合わせて動かす。</summary>
    static void BuildEyes(Transform daruma, Transform head)
    {
        Physics.SyncTransforms();
        var bounds = new Bounds(daruma.position, Vector3.zero);
        bool any = false;
        foreach (var renderer in daruma.GetComponentsInChildren<Renderer>())
        {
            if (!any) bounds = renderer.bounds;
            else bounds.Encapsulate(renderer.bounds);
            any = true;
        }
        if (!any) return;

        var black = DisplayPlayerSceneBuilder.MakeMaterial("Pupil", Color.black);
        var pupils = new System.Collections.Generic.List<Transform>();
        float eyeY = bounds.min.y + bounds.size.y * EyeRatio;
        foreach (float side in new[] { -1f, 1f })
        {
            var from = new Vector3(bounds.center.x + side * bounds.size.x * PupilSpread, eyeY, bounds.max.z + 1f);
            Vector3 point = new Vector3(from.x, eyeY, bounds.max.z - bounds.extents.z * 0.1f), normal = Vector3.forward;
            foreach (var hit in Physics.RaycastAll(from, Vector3.back, bounds.size.z + 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.collider.transform.IsChildOf(daruma) && hit.point.z > point.z - bounds.size.z) { point = hit.point; normal = hit.normal; break; }

            var pupil = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pupil.name = side < 0 ? "PupilL" : "PupilR";
            Object.DestroyImmediate(pupil.GetComponent<Collider>());
            pupil.layer = PCVRControl.HandOnlyLayer;
            pupil.GetComponent<Renderer>().sharedMaterial = black;
            pupil.transform.SetParent(daruma, true);
            pupil.transform.position = point + normal * bounds.size.x * 0.005f;
            pupil.transform.rotation = Quaternion.LookRotation(normal);
            float size = bounds.size.x * PupilSize;
            pupil.transform.localScale = new Vector3(size, size, size * 0.3f).Div(daruma.lossyScale); // 面にそった薄い円盤
            pupils.Add(pupil.transform);
        }

        var eyes = daruma.gameObject.AddComponent<DarumaEyes>();
        eyes.head = head;
        eyes.pupils = pupils.ToArray();
        eyes.range = bounds.size.y * 0.06f;

        foreach (var collider in daruma.GetComponentsInChildren<Collider>()) collider.enabled = false;
        Debug.Log($"ダルマの黒目を置きました(顔の向きは+Z、FaceYaw={FaceYaw})");
    }

    static Vector3 Div(this Vector3 a, Vector3 b) => new Vector3(a.x / b.x, a.y / b.y, a.z / b.z);

    static bool IsUnder(Transform t, Transform ancestor) => ancestor != null && t.IsChildOf(ancestor);

    static Transform Find(string name) =>
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()
            .Select(g => g.transform).FirstOrDefault(t => t.name == name);
}
