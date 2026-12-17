using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// TestStageでダルマを遊ぶシーンを作る。メニュー: Tools/Connect/Create TestStage Daruma Scene
/// TestStageを複製して、操作用のキャラ(PlayerRoot)とVRの仮の姿(VRObjects)を外し、
/// VRObjectsのあった場所を扇の中心にして、ダルマの部品を足す。TestStage自体は変えない。
/// 遮蔽物は、Obstacles以下の当たり判定のある物と、SushiWallに付ける。
/// </summary>
public static class StageDarumaSceneBuilder
{
    const string BaseScene = "Assets/Scenes/Stages/TestStage.unity";
    const string ScenePath = "Assets/Scenes/Stages/TestStageDaruma.unity";

    [MenuItem("Tools/Connect/Create TestStage Daruma Scene")]
    public static void Create() => ConnectSceneBuilder.Create(ScenePath, BaseScene, BuildStage);

    static void BuildStage()
    {
        var center = Find("VRObjects") is { } vr ? vr.position : Vector3.zero;
        foreach (var name in new[] { "PlayerRoot", "VRObjects" })
            if (Find(name) is { } old) Object.DestroyImmediate(old.gameObject);

        new GameObject("FieldCenter").AddComponent<FieldCenter>().transform.position = center;

        int covers = 0;
        var colliders = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None)
            .Where(c => !c.isTrigger && !(c is TerrainCollider) && IsObstacle(c.transform));
        foreach (var collider in colliders)
        {
            if (collider.GetComponent<Cover>() != null) continue;
            collider.gameObject.AddComponent<Cover>();
            covers++;
        }
        DisplayPlayerSceneBuilder.BuildGoal();
        Debug.Log($"TestStageのダルマ: 中心 {center}、遮蔽物 {covers}個");
    }

    static bool IsObstacle(Transform t)
    {
        for (; t != null; t = t.parent)
            if (t.name == "Obstacles" || t.name.StartsWith("SushiWall")) return true;
        return false;
    }

    static Transform Find(string name) =>
        UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects()
            .Select(g => g.transform).FirstOrDefault(t => t.name == name);
}
