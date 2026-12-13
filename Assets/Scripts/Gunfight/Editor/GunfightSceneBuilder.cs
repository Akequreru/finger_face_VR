using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>ガンファイトモードのテストシーンを作る。メニュー: Tools/Gunfight/Create Gunfight Test Scene</summary>
public static class GunfightSceneBuilder
{
    const string ScenePath = "Assets/Scenes/Test/GunfightTest.unity";
    const float BaseZ = 16f; // 出撃前のキャラを置く位置

    [MenuItem("Tools/Gunfight/Create Gunfight Test Scene")]
    public static void Create() => DisplayPlayerSceneBuilder.CreateScene(ScenePath, Build);

    static void Build(GameObject first, GameObject second)
    {
        // 両端から向かい合う
        first.transform.SetPositionAndRotation(new Vector3(0f, 0f, -BaseZ), Quaternion.identity);
        second.transform.SetPositionAndRotation(new Vector3(0f, 0f, BaseZ), Quaternion.Euler(0f, 180f, 0f));

        var players = new[] { first, second };
        var judge = new SerializedObject(new GameObject("GunfightJudge").AddComponent<GunfightJudge>());
        var list = judge.FindProperty("players");
        list.arraySize = 2;
        for (int i = 0; i < 2; i++)
        {
            var screen = new SerializedObject(players[i].GetComponent<PlayerScreen>());
            screen.FindProperty("index").intValue = i;
            screen.FindProperty("count").intValue = 2;
            screen.ApplyModifiedPropertiesWithoutUndo();
            players[i].GetComponent<DisplayLives>().enabled = false; // 残機はなく、体力で決まる
            var spawn = new SerializedObject(players[i].GetComponent<DisplaySpawn>());
            spawn.FindProperty("markerSize").floatValue = 2.2f; // 遮蔽物の間隔が狭いので小さめ
            spawn.ApplyModifiedPropertiesWithoutUndo();
            list.GetArrayElementAtIndex(i).objectReferenceValue = players[i].AddComponent<Duelist>();
        }
        judge.ApplyModifiedPropertiesWithoutUndo();

        BuildStage();
    }

    static void BuildStage()
    {
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(2.4f, 1f, 3.6f); // 幅24m、奥行き36m
        floor.GetComponent<Renderer>().sharedMaterial =
            DisplayPlayerSceneBuilder.MakeMaterial("Floor", new Color(0.55f, 0.57f, 0.6f));

        // 5列を互い違いに並べる。180度回しても同じ形なので、どちらも同じ条件
        var material = DisplayPlayerSceneBuilder.MakeMaterial("Cover", new Color(0.45f, 0.35f, 0.25f));
        var rows = new[]
        {
            (z: -12f, xs: new[] { -6f, 0f, 6f }),
            (z: -6f, xs: new[] { -3f, 3f }),
            (z: 0f, xs: new[] { -6f, 0f, 6f }),
            (z: 6f, xs: new[] { -3f, 3f }),
            (z: 12f, xs: new[] { -6f, 0f, 6f }),
        };
        for (int row = 0; row < rows.Length; row++)
        {
            for (int i = 0; i < rows[row].xs.Length; i++)
            {
                var box = DisplayPlayerSceneBuilder.Box($"Cover_{row}_{i}",
                    new Vector3(rows[row].xs[i], 0.675f, rows[row].z), new Vector3(2.2f, 1.35f, 0.6f), material);
                var cover = new SerializedObject(box.AddComponent<Cover>());
                cover.FindProperty("blocksBullets").boolValue = true;
                cover.FindProperty("durability").intValue = 4;
                cover.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
