using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// オンラインの試合で、だるま(スマホVR)の目に映っているものを、このPCのDisplay 2に出す(デモの撮影用)。
/// だるまの目のカメラを、届いた頭の向きで回し、だるまと同じHUD(体力・視界・弾・残機・照準・方向の三角・視界の端の色)を重ねる。
/// だるまの画面と同じく、隠れている人と、目が疲れて見えていない人は映さない。
/// エディタでは自動で出る(Gameビューを1つ増やして Display 2 にする)。ビルドでは -vrview を付けて起動したときだけ。
/// 片目分の映像で、スマホの左右2画面とは視野の広さが少し違う。
/// </summary>
public class VRMirrorView : MonoBehaviour
{
    /// <summary>このPCで、だるまの目の映像を出すか。</summary>
    public static bool Enabled => Application.isEditor || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-vrview") >= 0;

    DarumaTurnController vr;
    Camera view;
    DarumaHud hud;
    System.Func<VRState?> latest;
    System.Func<IEnumerable<(RemoteHand remote, Color color)>> remotes;
    System.Func<IEnumerable<DisplayCharacter>> locals;
    VRHealth health;
    readonly List<Renderer> hidden = new List<Renderer>();

    public DarumaHud Hud => hud;

    /// <summary>
    /// vrは、この端末では動いていない(届いた向きで回るだけの)だるま。latestは最後に届いただるまの状態。
    /// remotesはほかの端末の手側の人とその色、localsはこの端末の手側のキャラ。
    /// </summary>
    public static VRMirrorView Create(DarumaTurnController vr, System.Func<VRState?> latest,
        System.Func<IEnumerable<(RemoteHand remote, Color color)>> remotes, System.Func<IEnumerable<DisplayCharacter>> locals)
    {
        var source = vr.GetComponentInChildren<Camera>(true);
        var go = new GameObject("VR View (Display 2)");
        go.SetActive(false); // 設定し終わってから動かす
        var mirror = go.AddComponent<VRMirrorView>();
        (mirror.vr, mirror.latest, mirror.remotes, mirror.locals) = (vr, latest, remotes, locals);
        mirror.health = FindAnyObjectByType<VRHealth>();

        var view = mirror.view = go.AddComponent<Camera>();
        if (source != null) view.CopyFrom(source); // 映す物(隠れた手側を映さない層など)も、だるまのカメラと同じにする
        view.targetDisplay = 1;
        view.rect = new Rect(0f, 0f, 1f, 1f);
        view.stereoTargetEye = StereoTargetEyeMask.None;
        if (Display.displays.Length > 1 && !Application.isEditor) Display.displays[1].Activate();

        var head = source != null ? source.transform : vr.transform;
        var aimer = vr.GetComponentInChildren<GazeAimer>(true);
        float aimAngle = aimer != null ? aimer.aimAngle : 5f;

        // だるまのHUDの設定(位置の目印も)を写す
        var layout = head.Find("HUD Layout");
        if (layout != null) Instantiate(layout, go.transform, false).name = "HUD Layout";

        var vignette = go.AddComponent<VRVignette>();
        Copy(vr.GetComponentInChildren<VRVignette>(true), vignette);
        (vignette.turn, vignette.health, vignette.head) = (null, mirror.health, go.transform);
        vignette.stateSource = () =>
        {
            var s = mirror.latest();
            if (s == null) return (false, false, 1f);
            return (s.Value.Turn != DarumaTurnController.TurnState.Back, s.Value.Tired, VRState.FromByte(s.Value.Watch));
        };

        mirror.hud = go.AddComponent<DarumaHud>();
        Copy(vr.GetComponentInChildren<DarumaHud>(true), mirror.hud);
        (mirror.hud.turn, mirror.hud.attack, mirror.hud.bindGame, mirror.hud.aimAngle) = (null, null, false, aimAngle);
        var attack = vr.GetComponent<VRAttackController>();
        if (attack != null) mirror.hud.maxAmmo = attack.maxAmmo;

        var reticle = go.AddComponent<GazeReticle>();
        Copy(vr.GetComponentInChildren<GazeReticle>(true), reticle);
        (reticle.aimer, reticle.attack, reticle.head, reticle.rangeAngle) = (null, null, go.transform, aimAngle);
        reticle.gaugeSource = () =>
        {
            var s = mirror.latest();
            return s == null ? (0f, 0f) : (VRState.FromByte(s.Value.Aim), VRState.FromByte(s.Value.Power));
        };

        var arrows = go.AddComponent<OffscreenTargetIndicator>();
        Copy(vr.GetComponentInChildren<OffscreenTargetIndicator>(true), arrows);
        (arrows.aimer, arrows.head, arrows.sourceViewAngle) = (null, go.transform, vr.viewAngle);
        arrows.targetSource = mirror.RevealedTargets;

        go.SetActive(true);
        return mirror;
    }

    /// <summary>部品の設定を写す。だるまの部品が見つからなければ、そのまま(初期値)。</summary>
    static void Copy<T>(T from, T to) where T : MonoBehaviour
    {
        if (from != null) JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(from), to);
    }

    void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += HideUnseen;
        RenderPipelineManager.endCameraRendering += Restore;
    }

    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HideUnseen;
        RenderPipelineManager.endCameraRendering -= Restore;
    }

    void LateUpdate()
    {
        // だるまの位置と、届いた頭の向き(OnlineMatchが、なめらかにつないでvrに入れている)
        transform.SetPositionAndRotation(vr.transform.position, vr.transform.rotation);
        // HUDは、だるまの頭の前に浮いているので、手側のカメラには映さない(手側のカメラはVRだけの層を映さない)
        foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = PCVRControl.VROnlyLayer;

        var s = latest();
        if (s == null) return;
        var state = s.Value;
        if (health != null)
        {
            hud.Health = health.MaxHp > 0 ? (float)health.Hp / health.MaxHp : 0f;
            (hud.HealthValue, hud.MaxHealth) = (health.Hp, health.MaxHp);
        }
        hud.Watch = VRState.FromByte(state.Watch);
        hud.Tired = state.Tired;
        hud.Ammo = state.Ammo;
        hud.Reload = VRState.FromByte(state.Reload);
        hud.Kind = state.Power >= 255 ? BulletKind.Power : BulletKind.Normal;
    }

    /// <summary>バレた人の位置と色(方向の三角に使う)。</summary>
    IEnumerable<(Vector3, Color)> RevealedTargets()
    {
        var s = latest();
        if (s == null) yield break;
        foreach (var (remote, color) in remotes())
            if (remote.IsAlive && s.Value.IsRevealed(remote.Id)) yield return (remote.AimPosition, color);
        foreach (var character in locals())
        {
            if (character == null || !character.IsAlive || !character.TryGetComponent<VRTarget>(out var target)) continue;
            if (target.IsRevealed) yield return (target.AimPosition, new Color(target.normalColor.r, target.normalColor.g, target.normalColor.b, 1f));
        }
    }

    // だるまの画面と同じく、隠れている人と、目が疲れて見えていない人を、このカメラにだけ映さない
    void HideUnseen(ScriptableRenderContext context, Camera camera)
    {
        if (camera != view) return;
        var s = latest();
        bool tired = s != null && s.Value.Tired;
        foreach (var (remote, _) in remotes())
            if (remote.HiddenFromVR(tired)) Hide(remote.Renderers);
        if (!tired) return; // 隠れているこの端末のキャラは、層でもう映らない
        foreach (var character in locals())
        {
            if (character == null || !character.TryGetComponent<VRTarget>(out var target)) continue;
            if (!target.IsSeenWhileTired(character.IsExposed)) Hide(character.GetComponentsInChildren<Renderer>());
        }
    }

    void Hide(IEnumerable<Renderer> renderers)
    {
        foreach (var r in renderers)
        {
            if (r == null || r.forceRenderingOff) continue;
            r.forceRenderingOff = true;
            hidden.Add(r);
        }
    }

    void Restore(ScriptableRenderContext context, Camera camera)
    {
        if (camera != view) return;
        foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
        hidden.Clear();
    }
}
