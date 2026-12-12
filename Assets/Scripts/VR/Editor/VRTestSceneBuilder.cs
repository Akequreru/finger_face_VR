using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// メニュー「Tools/VR/テストシーンをセットアップ」で、今開いているシーンに
/// VRリグ・攻撃まわりのコンポーネント・XR Device Simulator・テスト用の地面/壁/ダミー敵を追加する。
/// 何度実行しても、既にあるものは作り直さない。
/// </summary>
public static class VRTestSceneBuilder
{
    const float GiantScale = 10f; // VRプレイヤーの大きさ（人の何倍か）

    const string RigPrefabName = "XR Origin (XR Rig)";
    const string SimulatorPrefabName = "XR Device Simulator";
    const string InputActionsName = "XRI Default Input Actions";
    const string CombatObjectName = "VR Combat";
    const string EnvironmentName = "VR Test Environment";

    [MenuItem("Tools/VR/テストシーンをセットアップ")]
    static void Setup()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path))
        {
            EditorUtility.DisplayDialog("VRテストシーン", "先にシーンを保存してください。", "OK");
            return;
        }
        if (scene.name == "SampleScene")
        {
            EditorUtility.DisplayDialog("VRテストシーン", "SampleScene は共有シーンなので実行できません。\n自分用のテストシーンを開いてから実行してください。", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("VRテストシーン",
                $"シーン「{scene.name}」に VRリグとテスト用の地面・壁・ダミー敵を追加します。\n（共有シーンでは実行しないでください）",
                "追加する", "キャンセル"))
            return;

        Undo.SetCurrentGroupName("VRテストシーンのセットアップ");
        int undoGroup = Undo.GetCurrentGroup();

        var rig = SetupRig();
        if (rig == null) return;

        var cam = rig.Camera != null ? rig.Camera : rig.GetComponentInChildren<Camera>(true);
        ConfigureHeadTracking(cam);
        SetupCombat(rig, cam);
        SetupSimulator();
        DisableOtherCameras(cam);
        BuildEnvironment();

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = rig.gameObject;
        Debug.Log("[VRTestSceneBuilder] セットアップ完了。シーンを保存（⌘S）してから Play してください。");
    }

    // ---------------------------------------------------------------- VRリグ

    static XROrigin SetupRig()
    {
        var existing = Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include);
        if (existing != null) return existing;

        var prefab = FindSampleAsset<GameObject>(RigPrefabName, ".prefab");
        if (prefab == null)
        {
            EditorUtility.DisplayDialog("VRテストシーン",
                $"「{RigPrefabName}」プレハブが見つかりません。\nPackage Manager で XR Interaction Toolkit の Starter Assets をインポートしてください。", "OK");
            return null;
        }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Create XR Origin");
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        go.transform.localScale = Vector3.one * GiantScale; // 巨人の目線にする

        // 頭の動きだけで遊ぶので、スティック移動・テレポートなどは止めておく
        var locomotion = FindChildRecursive(go.transform, "Locomotion");
        if (locomotion != null) locomotion.gameObject.SetActive(false);

        return go.GetComponent<XROrigin>();
    }

    // ---------------------------------------------------------------- 頭のトラッキング

    /// <summary>
    /// Cardboard は頭の位置と回転だけを送り、「トラッキング状態」は送らない。
    /// TrackedPoseDriver がその値（ずっと0＝トラッキングしていない）を見るとカメラを動かさないので、
    /// トラッキング状態を見ずに、届いた頭の向きをそのまま反映するようにする。
    /// </summary>
    static void ConfigureHeadTracking(Camera cam)
    {
        if (cam == null) return;
        var tpd = cam.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
        if (tpd == null || tpd.ignoreTrackingState) return;

        Undo.RecordObject(tpd, "Ignore Tracking State");
        tpd.ignoreTrackingState = true;
        PrefabUtility.RecordPrefabInstancePropertyModifications(tpd);
        Debug.Log("[VRTestSceneBuilder] カメラの TrackedPoseDriver を Ignore Tracking State にしました（Cardboard 対策）。");
    }

    // ---------------------------------------------------------------- 攻撃まわり

    static void SetupCombat(XROrigin rig, Camera cam)
    {
        // 既にあれば使い回し、足りないコンポーネントだけ追加する（後からスクリプトが増えても再実行で反映できる）
        var existingAimer = Object.FindAnyObjectByType<GazeAimer>(FindObjectsInactive.Include);
        GameObject go;
        if (existingAimer != null)
        {
            go = existingAimer.gameObject;
        }
        else
        {
            go = new GameObject(CombatObjectName);
            Undo.RegisterCreatedObjectUndo(go, "Create VR Combat");
            go.transform.SetParent(rig.transform, false);
        }

        var aimer = GetOrAdd<GazeAimer>(go, out bool added);
        if (added) aimer.head = cam != null ? cam.transform : null;

        var attack = GetOrAdd<VRAttackController>(go, out added);
        if (added)
        {
            attack.aimer = aimer;
            attack.attackAction = FindActionReference("XRI Right Interaction", "Activate");
            if (attack.attackAction == null)
                Debug.LogWarning("[VRTestSceneBuilder] 右トリガーの入力（XRI Right Interaction/Activate）が見つからないため、ボタン攻撃は未設定です。");
        }

        var reticle = GetOrAdd<GazeReticle>(go, out added);
        if (added)
        {
            reticle.aimer = aimer;
            reticle.attack = attack;
        }

        var indicator = GetOrAdd<OffscreenTargetIndicator>(go, out added);
        if (added) indicator.aimer = aimer;

        var recenter = GetOrAdd<VRRecenter>(go, out added);
        if (added) recenter.origin = rig;

        // だるまさんがころんだ（振り向き・見張り・弾のチャージ）
        var turn = GetOrAdd<DarumaTurnController>(go, out added);
        if (added)
        {
            turn.aimer = aimer;
            turn.attack = attack;
            // 弾は背中を向けている間に貯める（Max Ammo を 0 に戻すと撃ち放題）
            Undo.RecordObject(attack, "Enable Ammo");
            attack.maxAmmo = 5;
        }

        var darumaHud = GetOrAdd<DarumaHud>(go, out added);
        if (added)
        {
            darumaHud.turn = turn;
            darumaHud.attack = attack;
        }
    }

    static T GetOrAdd<T>(GameObject go, out bool added) where T : Component
    {
        var c = go.GetComponent<T>();
        added = c == null;
        if (added)
        {
            c = Undo.AddComponent<T>(go);
            Debug.Log($"[VRTestSceneBuilder] {typeof(T).Name} を追加しました。");
        }
        return c;
    }

    static InputActionReference FindActionReference(string mapName, string actionName)
    {
        string path = FindSampleAssetPath(InputActionsName, ".inputactions");
        if (path == null) return null;

        return AssetDatabase.LoadAllAssetsAtPath(path)
            .OfType<InputActionReference>()
            .FirstOrDefault(r => r.action != null
                                 && r.action.name == actionName
                                 && r.action.actionMap != null
                                 && r.action.actionMap.name == mapName);
    }

    // ---------------------------------------------------------------- シミュレーター

    static void SetupSimulator()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.GetRootGameObjects().Any(g => g.name.StartsWith(SimulatorPrefabName))) return;

        var prefab = FindSampleAsset<GameObject>(SimulatorPrefabName, ".prefab");
        if (prefab == null)
        {
            Debug.LogWarning("[VRTestSceneBuilder] XR Device Simulator が見つかりません。Package Manager の XR Interaction Toolkit > Samples からインポートしてください。");
            return;
        }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(go, "Create XR Device Simulator");
        // EditorOnly タグのオブジェクトはビルドに含まれない（実機でシミュレーターが動かないように）
        go.tag = "EditorOnly";
    }

    // ---------------------------------------------------------------- 既存カメラ

    static void DisableOtherCameras(Camera xrCamera)
    {
        foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            foreach (var c in root.GetComponentsInChildren<Camera>(true))
            {
                if (c == xrCamera || !c.gameObject.activeSelf) continue;
                // SampleScene から複製したときの通常カメラ。XRのカメラと競合するので無効化する
                Undo.RecordObject(c.gameObject, "Disable Camera");
                c.gameObject.SetActive(false);
                Debug.Log($"[VRTestSceneBuilder] 既存のカメラ「{c.name}」を無効にしました。");
            }
        }
    }

    // ---------------------------------------------------------------- テスト環境

    static void BuildEnvironment()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.GetRootGameObjects().Any(g => g.name == EnvironmentName)) return;

        var root = new GameObject(EnvironmentName);
        Undo.RegisterCreatedObjectUndo(root, "Create VR Test Environment");

        // 地面（200m四方）
        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.SetParent(root.transform, false);
        ground.transform.localScale = new Vector3(20f, 1f, 20f);

        // フィールドは前方（+Z）の180°の扇形。VRは原点にいて、後ろ（-Z）を向くと弾が貯まる
        // 壁（Displayプレイヤーが隠れる遮蔽物）
        CreateWall(root.transform, "Wall A", new Vector3(-12f, 0f, 25f), 0f);
        CreateWall(root.transform, "Wall B", new Vector3(15f, 0f, 30f), 20f);
        CreateWall(root.transform, "Wall C", new Vector3(30f, 0f, 12f), 70f);   // 右寄り
        CreateWall(root.transform, "Wall D", new Vector3(-30f, 0f, 14f), -60f); // 左寄り

        // ダミー敵（人間サイズ）。壁の裏を通るように往復させる
        CreateTarget(root.transform, "Dummy 1", new Vector3(-20f, 0f, 28f), new Vector3(16f, 0f, 0f));
        CreateTarget(root.transform, "Dummy 2", new Vector3(8f, 0f, 34f), new Vector3(14f, 0f, 5f));
        CreateTarget(root.transform, "Dummy 3", new Vector3(42f, 0f, 4f), new Vector3(-6f, 0f, 14f));
        CreateTarget(root.transform, "Dummy 4", new Vector3(-38f, 0f, 10f), Vector3.zero);           // 開けた場所で止まっている
        CreateTarget(root.transform, "Dummy 5", new Vector3(4f, 0f, 44f), new Vector3(-8f, 0f, -10f)); // 正面の開けた場所を行き来
    }

    [MenuItem("Tools/VR/テスト環境（壁・ダミー）を作り直す")]
    static void RebuildEnvironment()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.name == "SampleScene")
        {
            EditorUtility.DisplayDialog("VRテストシーン", "SampleScene は共有シーンなので実行できません。", "OK");
            return;
        }
        if (!EditorUtility.DisplayDialog("VRテストシーン",
                $"シーン「{scene.name}」の「{EnvironmentName}」を削除して、今の配置で作り直します。",
                "作り直す", "キャンセル"))
            return;

        Undo.SetCurrentGroupName("VRテスト環境を作り直す");
        int undoGroup = Undo.GetCurrentGroup();

        foreach (var g in scene.GetRootGameObjects().Where(r => r.name == EnvironmentName).ToArray())
            Undo.DestroyObjectImmediate(g);
        BuildEnvironment();

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    static void CreateWall(Transform parent, string name, Vector3 pos, float yaw)
    {
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = name;
        wall.transform.SetParent(parent, false);
        wall.transform.localScale = new Vector3(8f, 3f, 1f);
        wall.transform.SetLocalPositionAndRotation(pos + Vector3.up * 1.5f, Quaternion.Euler(0f, yaw, 0f));
    }

    static void CreateTarget(Transform parent, string name, Vector3 feetPos, Vector3 moveOffset)
    {
        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule); // 高さ2m
        body.name = name;
        body.transform.SetParent(parent, false);
        body.transform.localPosition = feetPos + Vector3.up;

        body.AddComponent<VRTarget>();

        // 止まっているダミーにも付ける（振り向きへの反応と、倒されたときの復活のため）
        var mover = body.AddComponent<DummyTargetMover>();
        mover.moveOffset = moveOffset;
    }

    // ---------------------------------------------------------------- ユーティリティ

    /// <summary>Assets/Samples 以下から名前でアセットを探す（XRIのバージョンが変わっても動くように）</summary>
    static string FindSampleAssetPath(string fileName, string extension)
    {
        if (!Directory.Exists("Assets/Samples")) return null;
        return Directory.GetFiles("Assets/Samples", fileName + extension, SearchOption.AllDirectories)
            .Select(p => p.Replace('\\', '/'))
            .OrderByDescending(p => p) // 複数バージョンある場合は新しい方
            .FirstOrDefault();
    }

    static T FindSampleAsset<T>(string fileName, string extension) where T : Object
    {
        string path = FindSampleAssetPath(fileName, extension);
        return path != null ? AssetDatabase.LoadAssetAtPath<T>(path) : null;
    }

    static Transform FindChildRecursive(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            var found = FindChildRecursive(child, name);
            if (found != null) return found;
        }
        return null;
    }
}
