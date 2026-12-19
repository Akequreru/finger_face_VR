using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// VR機器なしで、PCでVR側を操作する(接続テスト用)。
/// 右ドラッグで見回す / Tで後ろを向く / Vで小窓とDisplay 2を切り替え。相手か遮蔽物を1秒とらえてから、左クリックで撃つ。
/// </summary>
[RequireComponent(typeof(Camera))]
public class PCVRControl : MonoBehaviour
{
    /// <summary>VRの画面にだけ映す物のレイヤー(Unity標準のTransparentFXを借りる)。</summary>
    public const int VROnlyLayer = 1;
    /// <summary>手の側の画面にだけ映す物のレイヤー(Unity標準のIgnore Raycastを借りる)。</summary>
    public const int HandOnlyLayer = 2;

    [SerializeField] float degreesPerPixel = 0.2f;
    [Tooltip("手の側の画面に重ねる小窓の位置と大きさ(画面を1とした比率)")]
    [SerializeField] Rect inset = new Rect(0.35f, 0f, 0.3f, 0.3f);

    Camera view;
    float yaw, pitch;
    DarumaTurnController turn;
    VRAttackController attack;
    GazeAimer aimer;
    float hitTime = float.NegativeInfinity;

    void Awake()
    {
        view = GetComponent<Camera>();
        yaw = transform.eulerAngles.y;
        pitch = Mathf.DeltaAngle(0f, transform.eulerAngles.x);
        ShowInset(true);
        turn = GetComponent<DarumaTurnController>();
        attack = GetComponent<VRAttackController>();
        aimer = GetComponent<GazeAimer>();
        attack.onBulletHit.AddListener(_ => hitTime = Time.time); // 撃ったときではなく、弾が当たったとき
    }

    /// <summary>小窓の上に、VRの状態と、撃つために次に何をするかを出す。VRをDisplay 2に移しても同じ場所に出す。</summary>
    void OnGUI()
    {
        GUI.depth = -2;
        var area = new Rect(inset.x * Screen.width, (1f - inset.y - inset.height) * Screen.height,
            inset.width * Screen.width, inset.height * Screen.height);
        float line = Screen.height / 32f;
        if (whole) area.y = Screen.height; // 上に余地がないので、画面の下に出す
        var style = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(line * 0.7f),
            fontStyle = FontStyle.Bold,
        };
        style.normal.textColor = Color.white;

        string state = turn.State == DarumaTurnController.TurnState.Back ? "背中を向けている(弾を貯める)"
            : turn.State == DarumaTurnController.TurnState.Grace ? "振り向いた" : "見張り中";
        var ammo = new string('●', attack.Ammo) + new string('○', attack.maxAmmo - attack.Ammo);
        string watch = turn.watchAllowance <= 0f ? ""
            : turn.IsTired ? "  目が疲れた(手側が見えない)" : $"  持ち時間 {turn.WatchTimeLeft:0.0}秒";
        GUI.Box(new Rect(area.x, area.y - line * 2f, area.width, line), $"VR: {state}  弾 {ammo}{watch}", style);

        string next;
        if (Time.time - hitTime < 1.5f) next = "命中！";
        else if (!turn.IsFacingField)
            next = attack.IsAmmoFull ? "弾が満タン(Tで振り向いて撃つ)" : "光の玉を中心に合わせて押す(左クリック)。同じ色を近くで続けて押すと多く貯まる";
        else if (!attack.HasAmmo) next = "弾がない(Tで背中を向けて貯める)";
        else if (!aimer.HasAim) next = "相手か遮蔽物を中心に合わせる(右ドラッグ)";
        else
        {
            string aimed = aimer.CurrentTarget != null ? "相手" : "遮蔽物";
            next = attack.IsPowerReady ? $"{aimed}に強化弾を撃てる(左クリック)"
                : attack.PowerProgress > 0f ? $"{aimed}を撃てる(左クリック)。強化弾 {Mathf.RoundToInt(attack.PowerProgress * 100)}%"
                : attack.IsReady ? $"{aimed}を撃てる(左クリック。押したままなら連射)"
                : $"{aimed}をとらえている {Mathf.RoundToInt(attack.ChargeProgress * 100)}%";
        }
        GUI.Box(new Rect(area.x, area.y - line, area.width, line), next, style);
    }

    /// <summary>小窓にせず、画面全体をVRの画面にする。オンラインで、このPCがVR役のとき。</summary>
    public void UseWholeScreen()
    {
        inset = new Rect(0f, 0f, 1f, 1f);
        whole = true;
        ShowInset(true);
    }
    bool whole;

    void ShowInset(bool shown)
    {
        view.targetDisplay = shown ? 0 : 1;
        view.rect = shown ? inset : new Rect(0f, 0f, 1f, 1f);
        view.depth = 10; // 手の側の画面より手前
    }

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.tKey.wasPressedThisFrame) yaw += 180f;
            if (!whole && keyboard.vKey.wasPressedThisFrame) ShowInset(view.targetDisplay != 0);
        }
        var mouse = Mouse.current;
        if (mouse != null && mouse.rightButton.isPressed)
        {
            var delta = mouse.delta.ReadValue() * degreesPerPixel;
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y, -60f, 70f);
        }
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    // 照準や弾の表示は後から作られるので、毎コマVR専用のレイヤーにする
    void LateUpdate()
    {
        foreach (Transform child in transform) child.gameObject.layer = VROnlyLayer;
    }
}
