using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 相手の方向を、照準の周りの三角で知らせる。見やすいように大きめで、黒い縁を付ける。
/// 三角は相手1人に1つで、その人のプレイヤーの色(残機と同じ色。VRTarget.normalColor)で塗る。
/// ・だるまさんがころんだ：バレた人のうち、VRの視界（DarumaTurnController.viewAngle）の外にいる人それぞれの方向を示す
///   （隠れきっていても示す）。視界に入れば、壁越しに姿が映るので矢印は消える（VRTarget.SetRevealed）
/// ・それ以外：視界の中央から visibleAngle より外にいる相手を、全員示す
/// 再生していないときは、位置や大きさを確かめられるように、右に1つ見本を出す。
/// </summary>
[ExecuteAlways]
public class OffscreenTargetIndicator : MonoBehaviour
{
    public GazeAimer aimer;
    [Tooltip("aimerがないときに使う頭(だるまの目の映像をほかのPCで出すとき)")]
    public Transform head;
    /// <summary>示す相手をほかから入れる(だるまの目の映像をほかのPCで出すとき)。位置と色。nullならこの端末のVRTargetから決める。</summary>
    public System.Func<IEnumerable<(Vector3 position, Color color)>> targetSource;
    [Tooltip("targetSourceのとき、視界の中央からこの角度以内の相手には出さない(DarumaTurnController.viewAngle)")]
    public float sourceViewAngle = 60f;

    [Tooltip("だるまさんがころんだ以外で、視界中央からこの角度以内にいる相手は「見えている」として矢印を出さない")]
    [Range(5f, 60f)]
    public float visibleAngle = 30f;

    [Tooltip("壁に隠れている相手も矢印で示すか（ゲームバランスに合わせて調整）。だるまさんがころんだでは使わない（バレた人は壁越しでも示す）")]
    public bool includeHiddenTargets = true;

    [Header("配置（頭のローカル座標）")]
    public float distance = 1f;
    [Tooltip("中央から矢印までの距離")]
    public float radius = 0.25f;
    [Tooltip("オンなら三角をその人のプレイヤーの色に、オフならVRHudColorsのmarkerの色にする")]
    public bool usePlayerColor = true;
    [Tooltip("三角の大きさ")]
    public float markerSize = 0.06f;
    [Tooltip("黒い縁の太さ")]
    public float outline = 0.007f;

    // 色は VRHudColors にまとめてある
    static VRHudColors C => VRHudColors.Current;

    Transform _hud;
    Mesh _mesh;
    readonly List<Vector3> _v = new List<Vector3>();
    readonly List<Color32> _c = new List<Color32>();
    readonly List<int> _t = new List<int>();

    void Reset()
    {
        aimer = GetComponent<GazeAimer>();
    }

    void LateUpdate()
    {
        if (_hud == null && !CreateHud()) return;

        Transform head = aimer != null ? aimer.Head : this.head;
        _v.Clear(); _c.Clear(); _t.Clear();

        var turn = DarumaTurnController.Current;
        if (!Application.isPlaying)
        {
            // 見本(1Pが右、2Pが左下にいるとき)
            AddArrow(Vector3.right, new Color(0.2f, 0.45f, 0.9f));
            AddArrow(new Vector3(-1f, -0.6f, 0f), new Color(0.2f, 0.75f, 0.35f));
        }
        else if (targetSource != null)
        {
            foreach (var (position, color) in targetSource())
            {
                Vector3 to = position - head.position;
                if (to.sqrMagnitude < 1e-6f || Vector3.Angle(head.forward, to) <= sourceViewAngle) continue;
                AddArrow(head.InverseTransformDirection(to), color);
            }
        }
        else if (turn != null)
        {
            // だるまさんがころんだ：バレた人それぞれ。背中を向けている間はバレた人もいない
            var revealed = turn.Revealed;
            for (int i = 0; i < revealed.Count; i++)
            {
                var t = revealed[i];
                if (t == null || !t.IsRevealed) continue;
                Vector3 to = t.AimPosition - head.position;
                if (to.sqrMagnitude < 1e-6f || Vector3.Angle(head.forward, to) <= turn.viewAngle) continue;
                AddArrow(head.InverseTransformDirection(to), ColorOf(t));
            }
        }
        else
        {
            AddOffscreenTargets(head, VRTarget.Active);
        }

        _hud.gameObject.SetActive(_v.Count > 0);
        VRHudUtil.Apply(_mesh, _v, _c, _t);
    }

    /// <summary>視界の中央から visibleAngle より外にいる相手それぞれに、三角を足す。</summary>
    void AddOffscreenTargets(Transform head, IReadOnlyList<VRTarget> targets)
    {
        for (int i = 0; i < targets.Count; i++)
        {
            var t = targets[i];
            Vector3 to = t.AimPosition - head.position;
            float dist = to.magnitude;
            if (dist < 0.001f || Vector3.Angle(head.forward, to) <= visibleAngle) continue;
            if (!includeHiddenTargets && !aimer.HasLineOfSight(head.position, to / dist, dist, t)) continue;
            AddArrow(head.InverseTransformDirection(to), ColorOf(t));
        }
    }

    /// <summary>三角の色。その人のプレイヤーの色(透けないようにする)。</summary>
    Color ColorOf(VRTarget target)
    {
        if (!usePlayerColor || target == null) return C.marker;
        var color = target.normalColor;
        color.a = 1f;
        return color;
    }

    /// <summary>頭から見た相手の方向（localDir）を視界の平面（上下左右）に投影し、照準の周りに、その方向を指す三角形を足す</summary>
    void AddArrow(Vector3 localDir, Color color)
    {
        Vector2 dir = new Vector2(localDir.x, localDir.y);
        if (dir.sqrMagnitude < 1e-6f) dir = Vector2.down; // 真後ろなど方向が決まらないときは下向き
        dir.Normalize();
        Vector2 side = new Vector2(-dir.y, dir.x);
        Vector2 center = dir * radius;

        AddTriangle(center, dir, side, markerSize + outline * 3f, C.outline); // 縁
        AddTriangle(center, dir, side, markerSize, color);
    }

    void AddTriangle(Vector2 center, Vector2 dir, Vector2 side, float s, Color color)
    {
        int i = _v.Count;
        _v.Add(center + dir * (s * 0.6f));
        _v.Add(center - dir * (s * 0.4f) - side * (s * 0.45f));
        _v.Add(center - dir * (s * 0.4f) + side * (s * 0.45f));
        Color32 col = color;
        _c.Add(col); _c.Add(col); _c.Add(col);
        _t.Add(i); _t.Add(i + 1); _t.Add(i + 2);
    }

    bool CreateHud()
    {
        Transform head = aimer != null ? aimer.Head : this.head;
        if (head == null) return false;

        VRHudUtil.RemoveOld(head, "Offscreen Indicator");
        var material = VRHudUtil.CreateOverlayMaterial();
        var mf = VRHudUtil.CreateHudObject("Offscreen Indicator", head, material, out _mesh);
        _hud = mf.transform;
        VRHudUtil.MarkPreview(_hud.gameObject, _mesh, material);
        _hud.localPosition = new Vector3(0f, 0f, distance); // 矢印は、この平面の上で照準の周りに描く
        return true;
    }

    void OnDisable()
    {
        if (!Application.isPlaying) Cleanup();
    }

    void OnDestroy() => Cleanup();

    void Cleanup()
    {
        VRHudUtil.Dispose(_hud, _mesh);
        _hud = null;
        _mesh = null;
    }
}
