using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>手の照準と発射を試すテストシーンを作る。メニュー: Tools/Hand Aim/Create Test Scene</summary>
public static class HandAimTestSceneBuilder
{
    const string ScenePath = "Assets/Scenes/Test/HandAimTest.unity";

    [MenuItem("Tools/Hand Aim/Create Test Scene")]
    public static void Create()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        var camera = Camera.main;
        camera.transform.SetPositionAndRotation(new Vector3(0, 1.5f, -8), Quaternion.Euler(5, 0, 0));

        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(3, 1, 3);

        // 画面の端から端まで届くように的を並べる
        for (int x = -2; x <= 2; x++)
        {
            for (int y = 0; y < 3; y++)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"Target_{x + 2}_{y}";
                cube.transform.position = new Vector3(x * 2.2f, 0.6f + y * 1.6f, 0);
            }
        }

        var hand = new GameObject("HandAim");
        var receiver = hand.AddComponent<HandAimReceiver>();
        hand.AddComponent<HandAimDebugView>();
        var shooter = hand.AddComponent<HandAimShootTest>();
        var so = new SerializedObject(shooter);
        so.FindProperty("receiver").objectReferenceValue = receiver;
        so.FindProperty("targetCamera").objectReferenceValue = camera;
        so.ApplyModifiedPropertiesWithoutUndo();

        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScenePath));
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"Created {ScenePath}");
    }
}
