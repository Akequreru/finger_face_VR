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
    const int CoverDurability = 2; // VRの弾が何発当たると遮蔽物が壊れるか
    const string BaseScene = "Assets/Scenes/Stages/TestStage.unity";
    const string ScenePath = "Assets/Scenes/Stages/TestStageDaruma.unity";

    /// <summary>一番遠い遮蔽物から、この距離(m)以内のものを同じ列として出撃位置にする。</summary>
    const float RowDepth = 3f;

    /// <summary>ダルマのモデルの高さのうち、目がある所(0が足元、1が頭のてっぺん)。</summary>
    const float EyeRatio = 0.6f;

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
            }

            // 下に積んである塔は、VR本人の画面には映さない(手の側からは見える)
            foreach (var renderer in body.GetComponentsInChildren<Renderer>()) renderer.gameObject.layer = PCVRControl.HandOnlyLayer;
            // 塔の当たり判定は、弾をVRの体として受けられないので外し、カプセルに任せる
            foreach (var collider in avatar.GetComponentsInChildren<Collider>()) collider.enabled = false;
        }
        else Debug.LogWarning("VRObjects/VRAvatarが見つからないので、VRはステージの原点に置きます");
        new GameObject("FieldCenter").AddComponent<FieldCenter>().transform.position = center;

        // 遮蔽物
        int covers = 0;
        var colliders = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None) // 開閉で隠れている側の傘も
            .Where(c => !c.isTrigger && !(c is TerrainCollider) && IsObstacle(c.transform) && !IsUnder(c.transform, avatar));
        foreach (var collider in colliders)
        {
            if (collider.GetComponent<Cover>() != null) continue;
            collider.gameObject.AddComponent<Cover>();
            covers++;
        }

        // 手の側の出撃位置: 中心から一番遠い列(最遠からRowDepth以内)の遮蔽物だけ
        // 傘(Umbrellas)は視界をふさぐだけで、出撃位置にはしない
        var all = Object.FindObjectsByType<Cover>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(c => !IsUnder(c.transform, FindDeep("Umbrellas"))).ToArray();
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
        // だるまさんがころんだでは、遮蔽物はVRの弾で壊れる(ConnectTestと同じく2発)
        foreach (var cover in Object.FindObjectsByType<Cover>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var breakable = new SerializedObject(cover);
            breakable.FindProperty("durability").intValue = CoverDurability;
            breakable.ApplyModifiedPropertiesWithoutUndo();
        }
        // 手の側の最初の位置はSpawnPoint。そこから中心を見る
        var spawn = spawnPoint;
        if (spawn != null)
        {
            // SpawnPointは扇の右端にあるので、向きは出撃位置全体の真ん中から決める
            var marks = Object.FindObjectsByType<StartCover>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var middle = marks.Length == 0 ? spawn.position
                : marks.Aggregate(Vector3.zero, (sum, m) => sum + m.transform.position) / marks.Length;
            var toHand = Vector3.ProjectOnPlane(middle - center, Vector3.up);
            placement.toHand = toHand;
            var rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(center - spawn.position, Vector3.up)); // 中心(ダルマ)が奥になる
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

    static Transform FindDeep(string name) =>
        Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == name);

    static bool IsUnder(Transform t, Transform ancestor) => ancestor != null && t.IsChildOf(ancestor);

    static Transform Find(string name) =>
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()
            .Select(g => g.transform).FirstOrDefault(t => t.name == name);
}
