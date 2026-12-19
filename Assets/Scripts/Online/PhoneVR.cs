using System;
using System.Collections;
using Google.XR.Cardboard;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Management;

/// <summary>
/// スマホVR(Cardboard)の、試合中の画面。PCでVR役をする部品(PCVRControl)の代わりに、頭の向きで見回せるようにする。
/// 画面に触るのは、左上の×(部屋を出る)、歯車(ゴーグルのQRコードを読む)、3秒以上の長押し(正面を合わせ直す)。
/// </summary>
public class PhoneVR : MonoBehaviour
{
    const float Scale = 7f; // 目の高さ10mを、身長1.4m分の高さに感じる大きさ。左右の目の間隔も同じ倍率になる
    const float RecenterDelay = 0.5f; // 頭の向きが安定するまで待つ

    /// <summary>この端末はスマホか。PCでも、起動するときに -phonevr を付けると画面の確認ができる。</summary>
    public static bool IsDevice =>
        Application.isMobilePlatform || CommandLine
#if UNITY_EDITOR
        || UnityEditor.EditorPrefs.GetBool(EditorKey) // エディタでは、メニュー Tools/Online/Phone VR Mode で切り替える
        || IsPlayModeClone
#endif
        ;

#if UNITY_EDITOR
    /// <summary>
    /// Multiplayer Play Modeの、複製エディタ(バーチャルプレイヤー)か。複製ならスマホVR役にする。
    /// パッケージの有無に左右されないように、反射で調べる。パッケージがなければfalse。
    /// </summary>
    static bool IsPlayModeClone
    {
        get
        {
            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var type = assembly.GetType("Unity.Multiplayer.Playmode.CurrentPlayer");
                    if (type == null) continue;
                    if (type.GetProperty("IsMainEditor")?.GetValue(null) is bool main && !main) return true;
                    if (type.GetMethod("ReadOnlyTags", Type.EmptyTypes)?.Invoke(null, null) is string[] tags
                        && Array.IndexOf(tags, "phonevr") >= 0) return true;
                    return false;
                }
            }
            catch (Exception) { }
            return false;
        }
    }
#endif

    static readonly bool CommandLine = Array.IndexOf(Environment.GetCommandLineArgs(), "-phonevr") >= 0;
#if UNITY_EDITOR
    public const string EditorKey = "FingerFaceVR.PhoneVRMode";
#endif

    Transform rig;
    TextMesh info, notice;
    Func<(string info, string notice)> texts;

    static XRManagerSettings Manager =>
        Application.isMobilePlatform && XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
    static bool IsCardboard => Manager != null && Manager.isInitializationComplete && Manager.activeLoader is Google.XR.Cardboard.XRLoader;

    /// <summary>headはVRのカメラ。textsは、視界の上に出す文字と、真ん中に大きく出す文字を返す。</summary>
    public static void Begin(GameObject head, Func<(string info, string notice)> texts)
    {
        head.GetComponent<PCVRControl>().enabled = false;
        var phone = head.AddComponent<PhoneVR>();
        phone.texts = texts;

        // カメラを入れ物に入れる。入れ物の向きで正面を合わせ、大きさで巨人の目線にする
        phone.rig = new GameObject("PhoneVRRig").transform;
        phone.rig.position = head.transform.position;
        phone.rig.localScale = Vector3.one * Scale;
        head.transform.SetParent(phone.rig, false);
        head.transform.localPosition = Vector3.zero;
        head.transform.localRotation = Quaternion.identity;

        var camera = head.GetComponent<Camera>();
        camera.targetDisplay = 0;
        camera.rect = new Rect(0f, 0f, 1f, 1f);
        camera.stereoTargetEye = StereoTargetEyeMask.Both;

        TrackHead(head);

        phone.info = MakeText(head.transform, 0.85f, 0.16f);
        phone.notice = MakeText(head.transform, 0.45f, 0.36f);
    }

    /// <summary>頭に付いて動く文字。heightは視界の中央からの高さ、sizeは文字の大きさ(どちらも3m先での値)。</summary>
    public static TextMesh MakeText(Transform head, float height, float size)
    {
        var text = new GameObject("PhoneVRText").AddComponent<TextMesh>();
        text.transform.SetParent(head, false);
        text.transform.localPosition = new Vector3(0f, height, 3f);
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
        text.fontSize = 64;
        text.characterSize = size * 10f / 64f;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        return text;
    }

    /// <summary>カメラが頭の向きで回るようにする。</summary>
    public static void TrackHead(GameObject head)
    {
        var driver = head.AddComponent<TrackedPoseDriver>();
        driver.trackingType = TrackedPoseDriver.TrackingType.RotationOnly;
        driver.ignoreTrackingState = true; // Cardboardは、追跡できているかどうかを送ってこない
        driver.rotationInput = new InputActionProperty(
            new InputAction("HeadRotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
    }

    /// <summary>左右2つの画面(Cardboard)を始める。もう始まっていれば何もしない。</summary>
    public static IEnumerator StartXR()
    {
        if (Manager == null || Manager.isInitializationComplete) yield break;
        yield return Manager.InitializeLoader();
        if (Manager.activeLoader == null) Debug.LogError("VRの表示を始められません");
        else Manager.StartSubsystems();
    }

    /// <summary>
    /// 毎フレーム呼ぶ。Cardboardの画面の歯車(ゴーグルのQRコードを読む)を扱い、
    /// 左上の×かAndroidの「戻る」が押されたらtrue。recenterは3秒以上の長押しで呼ぶ。
    /// </summary>
    public static bool UpdateCardboard(Action recenter = null)
    {
        bool close = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame; // Androidの「戻る」
        if (!IsCardboard) return close;
        Api.UpdateScreenParams();
        if (Api.HasNewDeviceParams()) Api.ReloadDeviceParams();
        if (Api.IsGearButtonPressed) Api.ScanDeviceParams();
        if (Api.IsTriggerHeldPressed) recenter?.Invoke();
        return close || Api.IsCloseButtonPressed;
    }

    IEnumerator Start()
    {
        yield return StartXR();
        yield return new WaitForSecondsRealtime(RecenterDelay);
        Recenter();
    }

    /// <summary>今向いている方を、フィールドに背中を向けた向きにする。</summary>
    void Recenter()
    {
        var anchor = GetComponent<DarumaTurnController>()?.fieldAnchor; // フィールドの方を向いている
        float away = anchor != null ? anchor.eulerAngles.y + 180f : 0f;
        rig.rotation = Quaternion.Euler(0f, away - transform.localEulerAngles.y, 0f);
    }

    void Update()
    {
        (info.text, notice.text) = texts();
        if (UpdateCardboard(Recenter)) OnlineSession.Leave();
    }
}
