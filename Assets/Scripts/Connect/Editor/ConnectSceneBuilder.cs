using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 手の側とVR側をつないだテストシーンを作る。メニュー: Tools/Connect/Create Connect Test Scene
/// 手の側のテストシーンに、扇の中心に立つVRを足す。大きさは手の側に合わせる。
/// </summary>
public static class ConnectSceneBuilder
{
    const string ScenePath = "Assets/Scenes/Test/ConnectTest.unity";
    // 高いほど遮蔽物の裏が見える。今のフィールドの広さと遮蔽物の高さなら、しゃがめば隠れられる
    const float EyeHeight = 10f;
    const float BodyRadius = 3.5f;

    [MenuItem("Tools/Connect/Create Connect Test Scene")]
    public static void Create() => Create(ScenePath);

    /// <summary>baseSceneがあれば、そのステージの上にダルマを組む(中心はステージのVRObjects)。</summary>
    public static void Create(string scenePath, string baseScene = null, System.Action buildStage = null)
    {
        if (!DisplayPlayerSceneBuilder.CreateScene(scenePath, null, baseScene, buildStage)) return;

        // 的はVRの視線を遮るので外す
        foreach (var target in Object.FindObjectsByType<ShotTarget>()) Object.DestroyImmediate(target.gameObject);
        foreach (var player in Object.FindObjectsByType<PlayerScreen>(FindObjectsInactive.Include)) Link(player.gameObject);

        var center = Object.FindAnyObjectByType<FieldCenter>().transform.position;
        var head = BuildVR(center);
        BuildFigure(center, head);

        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        Debug.Log($"Created {scenePath}");
    }

    static void Link(GameObject player)
    {
        var aimPoint = new GameObject("AimPoint").transform; // しゃがむと一緒に下がる
        aimPoint.SetParent(player.transform, false);
        aimPoint.localPosition = new Vector3(0f, 1.6f, 0f); // 頭の高さ。頭が見えていれば狙える

        var body = player.transform.Find("Body").GetComponent<Renderer>();
        var target = player.AddComponent<VRTarget>();
        target.aimPoint = aimPoint;
        target.renderers = new[] { body, player.transform.Find("Head").GetComponent<Renderer>() };
        target.normalColor = body.sharedMaterial.color;
        player.AddComponent<DisplayVRLink>();

        var eye = player.GetComponentInChildren<Camera>(true);
        eye.cullingMask &= ~(1 << PCVRControl.VROnlyLayer);
        PrefabUtility.RecordPrefabInstancePropertyModifications(eye);
    }

    static Transform BuildVR(Vector3 center)
    {
        // 手の側は中心から-Z方向にいる
        var anchor = new GameObject("FieldAnchor").transform;
        anchor.SetPositionAndRotation(center, Quaternion.Euler(0f, 180f, 0f));

        var go = new GameObject("VRPlayer");
        go.transform.position = center + Vector3.up * EyeHeight;
        go.transform.rotation = Quaternion.Euler(20f, 0f, 0f); // 最初は背中を向けている
        var camera = go.AddComponent<Camera>();
        camera.nearClipPlane = 0.05f;
        camera.fieldOfView = 75f;
        camera.cullingMask = ~(1 << PCVRControl.HandOnlyLayer);
        camera.stereoTargetEye = StereoTargetEyeMask.None;

        var aimer = go.AddComponent<GazeAimer>();
        aimer.head = go.transform;
        var attack = go.AddComponent<VRAttackController>();
        attack.aimer = aimer;
        attack.maxAmmo = 5;
        var turn = go.AddComponent<DarumaTurnController>();
        turn.aimer = aimer;
        turn.attack = attack;
        turn.fieldAnchor = anchor;
        var reticle = go.AddComponent<GazeReticle>();
        reticle.aimer = aimer;
        reticle.attack = attack;
        var hud = go.AddComponent<DarumaHud>();
        hud.turn = turn;
        hud.attack = attack;
        go.AddComponent<OffscreenTargetIndicator>().aimer = aimer;
        go.AddComponent<PCVRControl>();
        return go.transform;
    }

    /// <summary>だるま風の仮の姿。顔の白い板が向いている方が正面。当たり判定は付けない。</summary>
    static void BuildFigure(Vector3 center, Transform head)
    {
        var root = new GameObject("VRFigure");
        root.transform.position = center;
        var so = new SerializedObject(root.AddComponent<VRFigure>());
        so.FindProperty("head").objectReferenceValue = head;
        so.ApplyModifiedPropertiesWithoutUndo();

        // 手の側の弾が当たる判定。VRの目も中に入る大きさにする(中から出る視線はさえぎらない)
        var hitbox = root.AddComponent<CapsuleCollider>();
        float top = EyeHeight + 2f;
        hitbox.center = new Vector3(0f, top / 2f, 0f);
        hitbox.height = top;
        hitbox.radius = BodyRadius;
        root.AddComponent<VRHealth>();

        var red = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Display/Target.mat");
        var face = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Display/Glow.mat");
        float neck = EyeHeight - 2f;
        Part(PrimitiveType.Sphere, root.transform, new Vector3(0f, neck / 2f, 0f), new Vector3(BodyRadius * 2f, neck, BodyRadius * 2f), red);
        Part(PrimitiveType.Sphere, root.transform, new Vector3(0f, EyeHeight, 0f), Vector3.one * 4.5f, red);
        Part(PrimitiveType.Cube, root.transform, new Vector3(0f, EyeHeight, 2.2f), new Vector3(2.4f, 1.6f, 0.3f), face);
    }

    static void Part(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        var part = GameObject.CreatePrimitive(type);
        part.layer = PCVRControl.HandOnlyLayer; // VR本人の画面には映さない
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }
}
