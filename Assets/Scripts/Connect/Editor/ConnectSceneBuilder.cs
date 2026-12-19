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

    /// <summary>ステージ側で決めるVRの置き方。</summary>
    public class Placement
    {
        public float eyeHeight = EyeHeight;
        public float bodyRadius = BodyRadius;
        /// <summary>手の側がいる向き(中心から見て)。</summary>
        public Vector3 toHand = Vector3.back;
        /// <summary>falseなら、ステージにあるモデルを体として使い、仮の姿の見た目は作らない。</summary>
        public bool drawBody = true;
        /// <summary>仮の姿の代わりに、VRの向き(左右)に合わせて回すステージのモデル。顔が+Zを向くとして置き直す。</summary>
        public Transform follower;
    }

    [MenuItem("Tools/Connect/Create Connect Test Scene")]
    public static void Create() => Create(ScenePath);

    /// <summary>baseSceneがあれば、そのステージの上にダルマを組む。VRの置き方はplacement()で、ステージを作った後に決める。</summary>
    public static void Create(string scenePath, string baseScene = null, System.Action buildStage = null,
        System.Func<Placement> placement = null)
    {
        if (!DisplayPlayerSceneBuilder.CreateScene(scenePath, null, baseScene, buildStage)) return;
        var place = placement?.Invoke() ?? new Placement();

        // 的はVRの視線を遮るので外す
        foreach (var target in Object.FindObjectsByType<ShotTarget>()) Object.DestroyImmediate(target.gameObject);
        foreach (var player in Object.FindObjectsByType<PlayerScreen>(FindObjectsInactive.Include)) Link(player.gameObject);

        var center = Object.FindAnyObjectByType<FieldCenter>().transform.position;
        var head = BuildVR(center, place);
        BuildFigure(center, head, place);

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

    static Transform BuildVR(Vector3 center, Placement place)
    {
        // 手の側は中心から、toHandの方向にいる(ConnectTestでは-Z)
        var anchor = new GameObject("FieldAnchor").transform;
        var toHand = Vector3.ProjectOnPlane(place.toHand, Vector3.up).normalized;
        anchor.SetPositionAndRotation(center, Quaternion.LookRotation(toHand));

        var go = new GameObject("VRPlayer");
        go.transform.position = center + Vector3.up * place.eyeHeight;
        go.transform.rotation = Quaternion.LookRotation(-toHand) * Quaternion.Euler(20f, 0f, 0f); // 最初は背中を向けている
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
        go.AddComponent<ChargeOrbs>(); // 背中を向けている間に押して弾を貯める光の玉
        go.AddComponent<DropWarning>(); // だるま落としの段が壊れてから落ちるまでの警告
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
    static void BuildFigure(Vector3 center, Transform head, Placement place)
    {
        var root = new GameObject("VRFigure");
        root.transform.position = center;
        var so = new SerializedObject(root.AddComponent<VRFigure>());
        so.FindProperty("head").objectReferenceValue = head;
        so.ApplyModifiedPropertiesWithoutUndo();

        // 手の側の弾が当たる判定。VRの目も中に入る大きさにする(中から出る視線はさえぎらない)
        var hitbox = root.AddComponent<CapsuleCollider>();
        float top = place.eyeHeight + 2f;
        hitbox.center = new Vector3(0f, top / 2f, 0f);
        hitbox.height = top;
        hitbox.radius = place.bodyRadius;
        root.AddComponent<VRHealth>();
        root.AddComponent<DarumaStack>(); // ステージに段があれば、HPが減るごとに下から抜ける

        if (place.follower != null)
        {
            // 中心の真上にあるので、VRFigureの回転で、その場で向きが変わる
            place.follower.SetParent(root.transform, true);
            place.follower.localRotation = Quaternion.identity;
        }
        if (!place.drawBody) return;
        float eyeHeight = place.eyeHeight, radius = place.bodyRadius;
        var red = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Display/Target.mat");
        var face = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Display/Glow.mat");
        float neck = eyeHeight - 2f;
        Part(PrimitiveType.Sphere, root.transform, new Vector3(0f, neck / 2f, 0f), new Vector3(radius * 2f, neck, radius * 2f), red);
        Part(PrimitiveType.Sphere, root.transform, new Vector3(0f, eyeHeight, 0f), Vector3.one * 4.5f, red);
        Part(PrimitiveType.Cube, root.transform, new Vector3(0f, eyeHeight, 2.2f), new Vector3(2.4f, 1.6f, 0.3f), face);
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
