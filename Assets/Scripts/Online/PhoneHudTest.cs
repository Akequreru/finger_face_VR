using UnityEngine;

/// <summary>
/// スマホVRの「視界テスト」。手側がいないまま、だるまの視界(HUD)を確かめる。スマホのタイトルの「視界テスト」から入る。
/// 振り向き・見張りの持ち時間(視界ゲージ)・弾は本物の仕組みで動く。撃たれる(左右・正面・後ろから)と、
/// 手側の残機が減るのは、数秒ごとに自動で起こす。左上の×かAndroidの「戻る」でタイトルへ戻る。
/// エディタでは、メニュー Tools/Online/Phone HUD Test In Editor で始める(右ドラッグで見回す、Tで後ろを向く、Escでタイトルへ)。
/// </summary>
public class PhoneHudTest : MonoBehaviour
{
    /// <summary>次に読み込むダルマのシーンを、視界テストにする。</summary>
    public static bool Requested
    {
        get => requested
#if UNITY_EDITOR
            || UnityEditor.SessionState.GetBool(EditorKey, false) // 再生を始めると static は消えるので、エディタではこちらで覚える
#endif
            ;
        set
        {
            requested = value;
#if UNITY_EDITOR
            UnityEditor.SessionState.SetBool(EditorKey, value);
#endif
        }
    }
    static bool requested;
    public const string EditorKey = "FingerFaceVR.PhoneHudTest";

    const float HitInterval = 3f;   // 撃たれる間隔(秒)
    const float LivesInterval = 4f; // 残機が減る間隔(秒)
    const int TestPlayers = 3;

    static readonly (string name, Vector3 from)[] Directions =
    {
        ("右", Vector3.right), ("正面", Vector3.forward), ("左", Vector3.left), ("後ろ", Vector3.back),
        ("右前", new Vector3(1f, 0f, 1f)), ("左前", new Vector3(-1f, 0f, 1f)),
    };
    static readonly Color[] RowColors = { new Color(0.2f, 0.5f, 1f), new Color(0.2f, 0.85f, 0.3f), new Color(1f, 0.55f, 0.1f) };

    Transform head;
    VRHealth health;
    DarumaHud hud;
    int hitIndex, livesStep;
    float nextHit, nextLives;
    readonly int[] lives = new int[TestPlayers];
    string lastHit = "";

    /// <summary>ダルマのシーンで呼ぶ。だるまの目をスマホの頭の向きで動かし、HUDに試しの値を入れはじめる。</summary>
    public static void Begin(GameObject menuCamera)
    {
        Requested = false;
        var vr = FindAnyObjectByType<DarumaTurnController>(FindObjectsInactive.Include);
        if (vr == null)
        {
            Debug.LogError("視界テスト: だるまが見つかりません");
            return;
        }
        vr.gameObject.SetActive(true);
        menuCamera.SetActive(false);
        var test = vr.gameObject.AddComponent<PhoneHudTest>();
        test.head = vr.transform;
        if (PhoneVR.IsDevice) PhoneVR.Begin(vr.gameObject, test.Texts);
        else vr.GetComponent<PCVRControl>().UseWholeScreen();
        if (vr.GetComponent<AudioListener>() == null) vr.gameObject.AddComponent<AudioListener>();
    }

    void Start()
    {
        health = FindAnyObjectByType<VRHealth>();
        hud = GetComponent<DarumaHud>();
        if (hud != null)
        {
            for (int i = 0; i < TestPlayers; i++)
            {
                hud.SetPlayer(i, $"P{i + 1}", RowColors[i]);
                lives[i] = hud.maxLives;
            }
        }
        nextHit = Time.time + HitInterval;
        nextLives = Time.time + LivesInterval;
    }

    void Update()
    {
        if (Time.time >= nextHit)
        {
            nextHit = Time.time + HitInterval;
            Hit();
        }
        if (Time.time >= nextLives)
        {
            nextLives = Time.time + LivesInterval;
            LoseLife();
        }
        if (!PhoneVR.IsDevice && Keyboard.Escape) OnlineSession.Leave(); // PCで確かめるとき
    }

    /// <summary>決まった方向から順に撃たれる。HPが尽きる前に満タンに戻す(試合が終わらないように)。</summary>
    void Hit()
    {
        if (health == null) return;
        var (name, from) = Directions[hitIndex++ % Directions.Length];
        // 頭の向きを基準に、その方向から飛んできた弾にする(頭から見た向きは、そのときの顔の向きで決まる)
        var yaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
        health.Struck(-(yaw * from.normalized));
        int step = Mathf.Max(1, health.MaxHp / 6);
        if (health.Hp - step <= 0) health.SetHp(health.MaxHp);
        else health.SetHp(health.Hp - step);
        lastHit = $"{name}から撃たれた";
    }

    /// <summary>P1から順に残機を1つずつ減らし、全員なくなったら戻す。</summary>
    void LoseLife()
    {
        if (hud == null) return;
        int row = livesStep++ % TestPlayers;
        if (lives[row] <= 0)
        {
            for (int i = 0; i < TestPlayers; i++) lives[i] = hud.maxLives;
            livesStep = 0;
        }
        else lives[row]--;
        for (int i = 0; i < TestPlayers; i++) hud.SetLives(i, lives[i]);
    }

    (string info, string notice) Texts() => ($"視界テスト　{lastHit}\n左上の×で戻る", "");

    static class Keyboard
    {
        public static bool Escape =>
            UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame;
    }
}
