using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// モニター側キャラのPrefabと、それを試すシーンを作る。メニュー: Tools/Display Player/
/// Create Prefab And Test Scene で作るシーンは、再生すると1人プレイか2人プレイかを選べる。
/// 実行するとPrefabとシーンは作り直される。
/// </summary>
public static class DisplayPlayerSceneBuilder
{
    const string PrefabPath = "Assets/Prefabs/DisplayPlayer.prefab";
    const string BulletPath = "Assets/Prefabs/Bullet.prefab";
    const string MuzzleFlashPath = "Assets/Prefabs/MuzzleFlash.prefab";
    const string ImpactPath = "Assets/Prefabs/Impact.prefab";
    const string ScenePath = "Assets/Scenes/Test/DisplayPlayerTest.unity";
    const string MaterialFolder = "Assets/Materials/Display";
    const string FloorMeshPath = "Assets/Materials/Display/FanFloor.asset";

    // フィールドは180度の扇形。扇の中心にVRが立ち、手の側は外周から-Z側を進んでくる
    static readonly Vector3 Center = new Vector3(0f, 0f, 15f);
    const float FloorRadius = 52f;
    const float FloorHalfAngle = 95f;

    [MenuItem("Tools/Display Player/Create Prefab And Test Scene")]
    public static void Create() => CreateScene(ScenePath);

    /// <summary>指定の場所にテストシーンを作る。保存の確認でやめたらfalse。</summary>
    /// <summary>buildを渡すと、人数の選択とステージの代わりに、2人分のキャラを受け取って作る。</summary>
    /// <summary>baseSceneを渡すと、新しい空のシーンの代わりにそのシーンの複製を土台にし、ステージはbuildStageで足す。</summary>
    public static bool CreateScene(string scenePath, System.Action<GameObject, GameObject> build = null,
        string baseScene = null, System.Action buildStage = null)
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

        System.IO.Directory.CreateDirectory("Assets/Prefabs");
        System.IO.Directory.CreateDirectory(MaterialFolder);
        System.IO.Directory.CreateDirectory("Assets/Scenes/Test");
        AssetDatabase.Refresh();

        UnityEngine.SceneManagement.Scene scene;
        if (baseScene == null)
        {
            scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Object.DestroyImmediate(Camera.main.gameObject); // キャラの目のカメラを使う
        }
        else
        {
            // 消して複製すると、シーンのIDが変わってビルドの一覧とずれるので、上書き保存にする
            scene = EditorSceneManager.OpenScene(baseScene, OpenSceneMode.Single);
            EditorSceneManager.SaveScene(scene, scenePath);
            // 土台のカメラと耳は、キャラのものと重ならないように外す
            foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                camera.enabled = false;
            foreach (var listener in Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                listener.enabled = false;
        }

        var player = BuildPlayer();
        PrefabUtility.SaveAsPrefabAssetAndConnect(player, PrefabPath, InteractionMode.AutomatedAction);
        player.transform.position = new Vector3(0, 0, -8);
        var second = AddSecondPlayer(player);
        if (build == null)
        {
            BuildPlayerCountMenu(player, second);
            if (buildStage != null) buildStage();
            else BuildStage();
        }
        else build(player, second);
        // 音を聞く役は全体で1つなので、Prefabではなくシーン側で付ける
        player.GetComponentInChildren<Camera>().gameObject.AddComponent<AudioListener>();

        EditorSceneManager.SaveScene(scene, scenePath);
        AssetDatabase.SaveAssets();
        Debug.Log($"Created {PrefabPath} and {scenePath}");
        return true;
    }

    /// <summary>2人目を置く。色と受信ポートを変える。2人プレイを選んだときだけ使う。</summary>
    static GameObject AddSecondPlayer(GameObject first)
    {
        var second = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
        second.name = "DisplayPlayer2";
        second.transform.position = first.transform.position + Vector3.right * 1.5f;
        first.name = "DisplayPlayer1";

        // hand_aim.py --players 2 の2Pは、5007番に送って5008番で命令を受ける
        SetInts(second.GetComponent<HandAimReceiver>(), ("port", 5007), ("commandPort", 5008));

        var material = MakeMaterial("Body2", new Color(0.2f, 0.75f, 0.35f));
        foreach (var name in new[] { "Body", "Head" })
            second.transform.Find(name).GetComponent<Renderer>().sharedMaterial = material;
        return second;
    }

    /// <summary>人数を選ぶ画面。選ぶまで、キャラは非アクティブにしておく。</summary>
    static void BuildPlayerCountMenu(GameObject first, GameObject second)
    {
        var camera = new GameObject("MenuCamera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.08f, 0.1f, 0.15f);
        camera.cullingMask = 0;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.gameObject.AddComponent<AudioListener>();

        var menu = new GameObject("PlayerCountMenu").AddComponent<PlayerCountMenu>();
        var so = new SerializedObject(menu);
        var players = so.FindProperty("players");
        players.arraySize = 2;
        players.GetArrayElementAtIndex(0).objectReferenceValue = first;
        players.GetArrayElementAtIndex(1).objectReferenceValue = second;
        so.FindProperty("menuCamera").objectReferenceValue = camera.gameObject;
        so.ApplyModifiedPropertiesWithoutUndo();
        first.SetActive(false);
        second.SetActive(false);
    }

    static void SetInts(Object component, params (string name, int value)[] fields)
    {
        var so = new SerializedObject(component);
        foreach (var (name, value) in fields) so.FindProperty(name).intValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static GameObject BuildPlayer()
    {
        var bodyMaterial = MakeMaterial("Body", new Color(0.2f, 0.45f, 0.9f));
        var gunMaterial = MakeMaterial("Gun", new Color(0.12f, 0.12f, 0.14f));
        var glowMaterial = MakeMaterial("Glow", new Color(1f, 0.8f, 0.2f), "Universal Render Pipeline/Unlit");
        var muzzleFlash = BuildFlash(MuzzleFlashPath, 0.16f, 0.06f, glowMaterial);
        var impact = BuildFlash(ImpactPath, 0.35f, 0.15f, glowMaterial);
        var bullet = BuildBullet(glowMaterial, impact);

        var root = new GameObject("DisplayPlayer");
        var hitbox = root.AddComponent<CapsuleCollider>(); // 後でVR側の攻撃が当たる判定
        hitbox.center = new Vector3(0, 0.9f, 0);
        hitbox.height = 1.8f;
        hitbox.radius = 0.35f;

        Part(PrimitiveType.Capsule, "Body", root.transform, new Vector3(0, 0.7f, 0), new Vector3(0.6f, 0.7f, 0.4f), bodyMaterial);
        Part(PrimitiveType.Sphere, "Head", root.transform, new Vector3(0, 1.6f, 0), Vector3.one * 0.4f, bodyMaterial);

        var eye = new GameObject("EyeCamera") { tag = "MainCamera" };
        eye.transform.SetParent(root.transform, false);
        eye.transform.localPosition = new Vector3(0, 1.65f, 0.25f);
        var camera = eye.AddComponent<Camera>();
        camera.nearClipPlane = 0.05f;
        camera.fieldOfView = 60f;
        camera.stereoTargetEye = StereoTargetEyeMask.None; // VRには映さない

        // 銃は画面の右下に見える位置
        var gun = new GameObject("Gun").transform;
        gun.SetParent(root.transform, false);
        gun.localPosition = new Vector3(0.25f, 1.42f, 0.55f);
        Part(PrimitiveType.Cube, "Barrel", gun, new Vector3(0, 0, 0.12f), new Vector3(0.07f, 0.09f, 0.4f), gunMaterial);
        Part(PrimitiveType.Cube, "Grip", gun, new Vector3(0, -0.1f, -0.02f), new Vector3(0.06f, 0.14f, 0.08f), gunMaterial);
        var muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(gun, false);
        muzzle.localPosition = new Vector3(0, 0, 0.33f);

        Assign(root.AddComponent<PlayerScreen>(), ("eyeCamera", camera));
        var receiver = root.AddComponent<HandAimReceiver>();
        root.AddComponent<HandAimDebugView>(); // 照準の表示と、Cキーのキャリブレーション
        var character = root.AddComponent<DisplayCharacter>();
        Assign(character, ("eyeCamera", camera), ("gun", gun), ("muzzle", muzzle),
            ("bulletPrefab", bullet), ("muzzleFlashPrefab", muzzleFlash));
        var spawn = root.AddComponent<DisplaySpawn>();
        Assign(spawn, ("markerMaterial", glowMaterial));
        root.AddComponent<DisplayLives>();
        var input = root.AddComponent<DisplayHandInput>();
        Assign(input, ("receiver", receiver), ("character", character), ("spawn", spawn));
        return root;
    }

    static Bullet BuildBullet(Material material, Flash impact)
    {
        var root = new GameObject("Bullet");
        Part(PrimitiveType.Sphere, "Shape", root.transform, Vector3.zero, new Vector3(0.08f, 0.08f, 0.2f), material);
        var trail = root.AddComponent<TrailRenderer>(); // 飛ぶ向きが分かる短い尾
        trail.time = 0.03f;
        trail.startWidth = 0.05f;
        trail.endWidth = 0f;
        trail.sharedMaterial = material;
        Assign(root.AddComponent<Bullet>(), ("impactPrefab", impact));
        return SaveAsPrefab(root, BulletPath).GetComponent<Bullet>();
    }

    static Flash BuildFlash(string path, float size, float seconds, Material material)
    {
        var root = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        root.name = System.IO.Path.GetFileNameWithoutExtension(path);
        Object.DestroyImmediate(root.GetComponent<Collider>());
        root.transform.localScale = Vector3.one * size;
        root.GetComponent<Renderer>().sharedMaterial = material;
        var so = new SerializedObject(root.AddComponent<Flash>());
        so.FindProperty("seconds").floatValue = seconds;
        so.ApplyModifiedPropertiesWithoutUndo();
        return SaveAsPrefab(root, path).GetComponent<Flash>();
    }

    static GameObject SaveAsPrefab(GameObject temporary, string path)
    {
        var prefab = PrefabUtility.SaveAsPrefabAsset(temporary, path);
        Object.DestroyImmediate(temporary);
        return prefab;
    }

    static void BuildStage()
    {
        var floorMaterial = MakeMaterial("Floor", new Color(0.55f, 0.57f, 0.6f));
        var targetMaterial = MakeMaterial("Target", new Color(0.85f, 0.2f, 0.2f));

        BuildFloor(floorMaterial);

        BuildCovers();
        BuildGoal();

        // 近い・遠い・高い・物陰から少し出ている的
        var positions = new[]
        {
            new Vector3(-4f, 1.2f, -6), new Vector3(4.5f, 2.2f, -4), new Vector3(-10, 2f, 4),
            new Vector3(0, 1.4f, 6), new Vector3(11.5f, 1f, 6), new Vector3(0, 3.2f, 14),
        };
        for (int i = 0; i < positions.Length; i++)
        {
            Box($"Target_{i}", positions[i], Vector3.one * 0.8f, targetMaterial).AddComponent<ShotTarget>();
        }
    }

    /// <summary>扇形の床と、中心のVRの足元の丸い床。床がない所へは歩けない。</summary>
    static void BuildFloor(Material material)
    {
        const int steps = 48;
        var vertices = new Vector3[steps + 2]; // 0番が扇の中心
        var triangles = new int[steps * 3];
        for (int i = 0; i <= steps; i++)
        {
            float angle = Mathf.Lerp(-FloorHalfAngle, FloorHalfAngle, (float)i / steps) * Mathf.Deg2Rad;
            vertices[i + 1] = new Vector3(Mathf.Sin(angle), 0f, -Mathf.Cos(angle)) * FloorRadius;
        }
        for (int i = 0; i < steps; i++)
            (triangles[i * 3], triangles[i * 3 + 1], triangles[i * 3 + 2]) = (0, i + 2, i + 1); // 上が表

        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(FloorMeshPath);
        if (mesh == null)
        {
            mesh = new Mesh { name = "FanFloor" };
            AssetDatabase.CreateAsset(mesh, FloorMeshPath);
        }
        mesh.Clear();
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);

        var floor = new GameObject("Floor");
        floor.transform.position = Center;
        floor.AddComponent<MeshFilter>().sharedMesh = mesh;
        floor.AddComponent<MeshRenderer>().sharedMaterial = material;
        floor.AddComponent<MeshCollider>().sharedMesh = mesh;

        var stand = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stand.name = "VRStand";
        Object.DestroyImmediate(stand.GetComponent<Collider>());
        stand.transform.position = Center + Vector3.down * 0.02f;
        stand.transform.localScale = new Vector3(12f, 0.01f, 12f);
        stand.GetComponent<Renderer>().sharedMaterial = material;
    }

    /// <summary>
    /// 扇の中心(VRの位置)を置き、その周りに弧を描いて6列の遮蔽物を並べる。
    /// 高さは、後ろから銃で上を越えて撃てる程度。
    /// </summary>
    public static void BuildCovers()
    {
        var material = MakeMaterial("Cover", new Color(0.45f, 0.35f, 0.25f));
        new GameObject("FieldCenter").AddComponent<FieldCenter>().transform.position = Center;

        // 中心からの距離と、置く角度(0が手の側の正面)。奥の列(中心から遠い列)が出撃位置になる
        var rows = new[]
        {
            // 列ごとに角度をずらして、まっすぐ見通せないようにする
            (radius: 45f, angles: new[] { -75f, -60f, -45f, -30f, -15f, 0f, 15f, 30f, 45f, 60f, 75f }, height: 1.4f),
            (radius: 37.5f, angles: new[] { -67.5f, -52.5f, -37.5f, -22.5f, -7.5f, 7.5f, 22.5f, 37.5f, 52.5f, 67.5f }, height: 1.4f),
            (radius: 31f, angles: new[] { -72f, -54f, -36f, -18f, 0f, 18f, 36f, 54f, 72f }, height: 1.4f),
            (radius: 24f, angles: new[] { -63f, -42f, -21f, 0f, 21f, 42f, 63f }, height: 1.4f),
            (radius: 17f, angles: new[] { -60f, -30f, 0f, 30f, 60f }, height: 1.4f),
            (radius: 12f, angles: new[] { -48f, -16f, 16f, 48f }, height: 1.4f),
        };
        for (int row = 0; row < rows.Length; row++)
        {
            for (int i = 0; i < rows[row].angles.Length; i++)
            {
                var rotation = Quaternion.Euler(0f, -rows[row].angles[i], 0f);
                var position = Center + rotation * Vector3.back * rows[row].radius + Vector3.up * (rows[row].height / 2f);
                var cover = Box($"Cover_{row}_{i}", position, new Vector3(2.5f, rows[row].height, 0.6f), material);
                cover.transform.rotation = rotation; // 面を中心に向ける
                var breakable = new SerializedObject(cover.AddComponent<Cover>());
                breakable.FindProperty("durability").intValue = 2; // VRの弾2発で壊れる
                breakable.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    /// <summary>扇の中心の手前にゴールの円を置き、勝敗を決める役も置く。</summary>
    public static void BuildGoal()
    {
        var goal = new GameObject("Goal").AddComponent<Goal>();
        goal.transform.position = Object.FindAnyObjectByType<FieldCenter>().transform.position;

        var mark = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // 床の目印。当たり判定は付けない
        mark.name = "GoalMark";
        Object.DestroyImmediate(mark.GetComponent<Collider>());
        mark.transform.SetParent(goal.transform, false);
        mark.transform.localPosition = new Vector3(0f, 0.01f, 0f);
        mark.transform.localScale = new Vector3(goal.Radius * 2f, 0.005f, goal.Radius * 2f);
        mark.GetComponent<Renderer>().sharedMaterial = MakeMaterial("Goal", new Color(0.95f, 0.8f, 0.2f));

        new GameObject("MatchJudge").AddComponent<MatchJudge>();
    }

    public static GameObject Box(string name, Vector3 position, Vector3 scale, Material material)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.position = position;
        box.transform.localScale = scale;
        box.GetComponent<Renderer>().sharedMaterial = material;
        return box;
    }

    /// <summary>見た目だけの部品。当たり判定は付けない(自分の弾が当たらないように)。</summary>
    static void Part(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = name;
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }

    public static Material MakeMaterial(string name, Color color, string shader = "Universal Render Pipeline/Lit")
    {
        var path = $"{MaterialFolder}/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(material, path);
        }
        material.color = color;
        EditorUtility.SetDirty(material);
        return material;
    }

    static void Assign(Object component, params (string name, Object value)[] fields)
    {
        var so = new SerializedObject(component);
        foreach (var (name, value) in fields) so.FindProperty(name).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
