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
            var bounds = new Bounds(avatar.position, Vector3.zero);
            foreach (var renderer in avatar.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
            center = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            placement.eyeHeight = bounds.max.y - bounds.min.y + 0.5f;
            placement.bodyRadius = Mathf.Max(bounds.extents.x, bounds.extents.z);
            // 塔の当たり判定は、弾をVRの体として受けられないので外し、カプセルに任せる
            foreach (var collider in avatar.GetComponentsInChildren<Collider>()) collider.enabled = false;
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

        // 手の側の出撃位置: SpawnPointのあるSushiWall
        var starts = new System.Collections.Generic.List<Cover>();
        foreach (var point in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "SpawnPoint"))
        {
            var collider = point.GetComponentInParent<Collider>() ?? point.parent?.GetComponentInChildren<Collider>();
            if (collider == null) continue;
            var cover = collider.GetComponent<Cover>() ?? collider.gameObject.AddComponent<Cover>();
            if (cover.GetComponent<StartCover>() == null) cover.gameObject.AddComponent<StartCover>();
            starts.Add(cover);
        }
        if (starts.Count > 0)
        {
            var mean = starts.Aggregate(Vector3.zero, (sum, c) => sum + c.transform.position) / starts.Count;
            var toHand = Vector3.ProjectOnPlane(mean - center, Vector3.up);
            placement.toHand = toHand;
            // 手の側のキャラは、出撃位置の方から中心を向いて置く(上から見た画面の向きになる)
            var rotation = Quaternion.LookRotation(-toHand);
            var players = Object.FindObjectsByType<PlayerScreen>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .OrderBy(p => p.name).ToArray();
            for (int i = 0; i < players.Length; i++)
                players[i].transform.SetPositionAndRotation(
                    new Vector3(mean.x, center.y, mean.z) + rotation * Vector3.right * (1.5f * i), rotation);
        }
        else Debug.LogWarning("SpawnPointが見つからないので、出撃位置は中心から一番遠い遮蔽物になります");

        DisplayPlayerSceneBuilder.BuildGoal();
        Debug.Log($"TestStageのダルマ: 中心 {center}、遮蔽物 {covers}個(出撃位置 {starts.Count}個)、VRの目の高さ {placement.eyeHeight:F1}m");
    }

    static bool IsObstacle(Transform t)
    {
        for (; t != null; t = t.parent)
            if (t.name == "Obstacles" || t.name.StartsWith("SushiWall")) return true;
        return false;
    }

    static bool IsUnder(Transform t, Transform ancestor) => ancestor != null && t.IsChildOf(ancestor);

    static Transform Find(string name) =>
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()
            .Select(g => g.transform).FirstOrDefault(t => t.name == name);
}
