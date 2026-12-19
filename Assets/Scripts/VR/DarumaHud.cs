using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// だるまさんがころんだ用のHUD。
/// ・視界の下：残りの弾（■）と、背中を向けている間は次の1発までのバー
/// ・その下：見張りの持ち時間のバー。使い切ると灰色になる（目が疲れて、手側がほとんど見えない）
/// 見張りの円は出さない。バレるかは人ごとに視界に入ったときに決まるので、猶予の残り時間を1つの円では示せないため。
/// バレた人は、矢印で示す（OffscreenTargetIndicator）
/// </summary>
public class DarumaHud : MonoBehaviour
{
    public DarumaTurnController turn;
    public VRAttackController attack;

    [Header("配置（頭のローカル座標。XR Originの拡大率は自動で反映される）")]
    public float distance = 1f;
    [Tooltip("弾の表示の高さ（視界の中央から。マイナスで下）")]
    public float ammoY = -0.3f;
    public float pipSize = 0.03f;
    public float pipSpacing = 0.045f;
    public float lineThickness = 0.006f;

    [Header("色")]
    public Color ammoColor = new Color(1f, 0.6f, 0.1f, 1f);
    public Color emptyAmmoColor = new Color(1f, 1f, 1f, 0.2f);
    public Color chargeColor = new Color(0.4f, 0.8f, 1f, 0.9f);
    [Tooltip("見張りの持ち時間のバーの色")]
    public Color watchColor = new Color(1f, 0.9f, 0.3f, 0.8f);
    [Tooltip("持ち時間を使い切って、目が疲れている間の色")]
    public Color tiredColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);

    Transform _hud;
    Mesh _mesh;
    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Color32> _c = new List<Color32>();
    readonly List<int> _t = new List<int>();

    void Reset()
    {
        turn = GetComponent<DarumaTurnController>();
        attack = GetComponent<VRAttackController>();
    }

    void LateUpdate()
    {
        if (_hud == null && !CreateHud()) return;

        _v.Clear(); _c.Clear(); _t.Clear();

        bool turnActive = turn != null && turn.isActiveAndEnabled;

        // 残りの弾
        if (attack != null && attack.UsesAmmo)
        {
            int max = attack.maxAmmo;
            float width = (max - 1) * pipSpacing;
            for (int i = 0; i < max; i++)
            {
                var center = new Vector2(-width * 0.5f + i * pipSpacing, ammoY);
                VRHudUtil.AddQuad(_v, _c, _t, center, Vector2.one * pipSize, i < attack.Ammo ? ammoColor : emptyAmmoColor);
            }

            // 次の1発までのバー（背中を向けている間だけ）
            if (turnActive && turn.State == DarumaTurnController.TurnState.Back && !attack.IsAmmoFull)
            {
                float barWidth = width + pipSize;
                float fill = barWidth * turn.ChargeProgress;
                float y = ammoY - pipSize;
                if (fill > 0f)
                    VRHudUtil.AddQuad(_v, _c, _t, new Vector2(-barWidth * 0.5f + fill * 0.5f, y), new Vector2(fill, lineThickness), chargeColor);
            }

            // 見張りの持ち時間のバー。満タンで背中を向けている間は出さない
            if (turnActive && turn.watchAllowance > 0f && (turn.IsFacingField || turn.WatchTimeLeft01 < 1f))
            {
                float barWidth = width + pipSize;
                float y = ammoY - pipSize * 1.6f;
                float left = turn.WatchTimeLeft01;
                if (left > 0f)
                {
                    float fill = barWidth * left;
                    VRHudUtil.AddQuad(_v, _c, _t, new Vector2(-barWidth * 0.5f + fill * 0.5f, y), new Vector2(fill, lineThickness), watchColor);
                }
                else if (turn.IsTired)
                {
                    VRHudUtil.AddQuad(_v, _c, _t, new Vector2(0f, y), new Vector2(barWidth, lineThickness), tiredColor);
                }
            }
        }

        VRHudUtil.Apply(_mesh, _v, _c, _t);
    }

    bool CreateHud()
    {
        Transform head = turn != null && turn.aimer != null ? turn.aimer.Head : null;
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (head == null) return false;

        var mf = VRHudUtil.CreateHudObject("Daruma HUD", head, VRHudUtil.CreateOverlayMaterial(), out _mesh);
        _hud = mf.transform;
        _hud.localPosition = new Vector3(0f, 0f, distance);
        return true;
    }

    void OnDestroy()
    {
        if (_hud != null) Destroy(_hud.gameObject);
        if (_mesh != null) Destroy(_mesh);
    }
}
