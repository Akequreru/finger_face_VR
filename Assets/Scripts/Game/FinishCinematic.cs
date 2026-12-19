using UnityEngine;

/// <summary>勝敗が決まったときに映すもの。</summary>
public struct FinishShot
{
    public enum Kind
    {
        /// <summary>映さない(時間切れ・接続が切れた)。</summary>
        None,
        /// <summary>倒されただるまに寄る。</summary>
        Daruma,
        /// <summary>ゴールした人を前から映す。</summary>
        Goal,
        /// <summary>最後に脱落した人が飛ばされるのを、横から追う。</summary>
        Eliminated,
    }

    public Kind Type;
    /// <summary>映す相手。Eliminatedでは、やられた所(体は消えているので、見た目を写して飛ばす)。</summary>
    public Transform Target;
    /// <summary>映す相手の見た目。nullなら、Targetの子のRendererすべて。</summary>
    public Renderer[] Body;

    public FinishShot(Kind type, Transform target, Renderer[] body = null) => (Type, Target, Body) = (type, target, body);
}

/// <summary>
/// 勝敗が決まった瞬間の演出のカメラ(手側の端末だけ)。2人プレイでも、画面全体を1つのカメラで映す。
/// 今の画面の位置から、映す相手までなめらかに寄り、少し回り込む。時間はスローになる(止めるのはMatchJudge)。
/// 大きさ・速さ・距離は HandHudSettings の「勝敗の演出」で変える。
/// </summary>
public class FinishCinematic : MonoBehaviour
{
    Camera view;
    FinishShot shot;
    Vector3 fromPosition;
    Quaternion fromRotation;
    float startTime;
    Vector3 center;    // 寄る先(相手の真ん中)。飛ばされる人では、やられた所
    Vector3 direction; // 相手から見たカメラの向き(水平)
    float distance;
    float fromFov;
    Vector3 smoothedLook;
    Vector3? lookAt; // 見る所(寄る先と違うとき)

    // 飛ばされる人の写し
    Transform body;
    Vector3 velocity, spinAxis;
    float groundY;

    static HandHudSettings S => HandHudSettings.Current;

    /// <summary>shotを映し始める。映せなければ(Noneなど)null。</summary>
    public static FinishCinematic Play(FinishShot shot)
    {
        if (shot.Type == FinishShot.Kind.None || shot.Target == null) return null;
        var source = CurrentView();
        if (source == null) return null;
        var cinematic = new GameObject("Finish Cinematic").AddComponent<FinishCinematic>();
        cinematic.Begin(shot, source);
        return cinematic;
    }

    /// <summary>今いちばん大きく映っているカメラ(2人プレイなら1Pの側。出撃を選ぶ上からの画面も含む)。</summary>
    static Camera CurrentView()
    {
        Camera best = null;
        foreach (var camera in Camera.allCameras)
        {
            if (camera.targetTexture != null || camera.targetDisplay != 0) continue;
            if (best == null || camera.rect.width * camera.rect.height > best.rect.width * best.rect.height
                || (Mathf.Approximately(camera.rect.width * camera.rect.height, best.rect.width * best.rect.height) && camera.rect.x < best.rect.x))
                best = camera;
        }
        return best;
    }

    void Begin(FinishShot shot, Camera source)
    {
        this.shot = shot;
        startTime = Time.unscaledTime;
        fromPosition = source.transform.position;
        fromRotation = source.transform.rotation;

        view = new GameObject("Finish Camera").AddComponent<Camera>();
        view.transform.SetParent(transform, false);
        view.CopyFrom(source);
        view.rect = new Rect(0f, 0f, 1f, 1f);
        view.depth = 100f; // どの画面よりも手前に、画面全体で
        view.cullingMask = ~(1 << PCVRControl.VROnlyLayer);
        view.transform.SetPositionAndRotation(fromPosition, fromRotation);
        // やられた人の画面は、出撃を選ぶ真上からの画面(正射影で、フィールド全体が入る大きさ)になっている。
        // それを写すと、寄っても画角を変えても大きさが変わらないので、必ず目のカメラと同じ普通の(遠近のある)カメラにする
        if (view.orthographic)
        {
            view.orthographic = false;
            var eye = FindAnyObjectByType<DisplayCharacter>()?.GetComponentInChildren<Camera>(true);
            view.fieldOfView = eye != null && !eye.orthographic ? eye.fieldOfView : 60f;
        }
        view.nearClipPlane = Mathf.Min(view.nearClipPlane, 0.05f); // 近くに寄っても体が欠けないように
        fromFov = view.fieldOfView;

        var renderers = shot.Body ?? shot.Target.GetComponentsInChildren<Renderer>(true);
        var daruma = DarumaPosition();
        switch (shot.Type)
        {
            case FinishShot.Kind.Daruma:
            {
                var bounds = BoundsOf(renderers, shot.Target.position);
                if (shot.Target.TryGetComponent<VRFigure>(out var figure))
                    figure.Topple(S.finishToppleDelay, S.finishToppleSeconds, S.finishToppleAngle); // コロンと後ろに倒れる
                center = bounds.center;
                direction = Flat(fromPosition - center, -shot.Target.forward); // 手側から見ていた向きのまま寄る
                distance = Mathf.Max(bounds.extents.magnitude, 0.5f) * S.finishDarumaDistance;
                break;
            }
            case FinishShot.Kind.Goal:
            {
                var bounds = BoundsOf(renderers, shot.Target.position);
                center = bounds.center;
                direction = Flat(shot.Target.forward, daruma - center); // 顔の前から
                distance = S.finishGoalDistance;
                break;
            }
            case FinishShot.Kind.Eliminated:
            {
                var pivot = AimPoint(shot.Target);
                body = CopyBody(renderers, pivot, shot.Target.rotation);
                center = pivot;
                var away = Flat(pivot - daruma, -shot.Target.forward); // だるまから遠ざかる向きに飛ぶ
                velocity = away * S.finishFlySpeed + Vector3.up * S.finishFlyUp;
                spinAxis = Vector3.Cross(Vector3.up, away);
                groundY = shot.Target.position.y + (pivot.y - shot.Target.position.y) * 0.5f;
                // 撃たれた人を横から近くで映し、飛ばされたらついていく
                direction = Flat(spinAxis, Vector3.right);
                distance = S.finishEliminatedDistance;
                break;
            }
        }
        smoothedLook = body != null ? body.position : center;
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime - startTime;
        // 撃たれた瞬間を少し見せてから飛ばす。映し終わって時間を止めたら、飛んでいるのも止める
        if (body != null && t >= S.finishFlyDelay && t < S.finishSeconds) Fly(dt);
        if (body != null) center = Vector3.Lerp(center, body.position, 1f - Mathf.Exp(-dt * 12f)); // カメラも飛ぶ体にぴったりついていく
        else if (shot.Type == FinishShot.Kind.Daruma && shot.Target != null)
            lookAt = BoundsOf(shot.Body ?? shot.Target.GetComponentsInChildren<Renderer>(), shot.Target.position).center; // 倒れていくだるまを見続ける

        float k = Mathf.SmoothStep(0f, 1f, S.finishMoveSeconds > 0f ? t / S.finishMoveSeconds : 1f);
        // 寄りながら、少しずつ回り込む
        float orbit = S.finishOrbit * (S.finishSeconds > 0f ? Mathf.Clamp01(t / S.finishSeconds) : 1f);
        float height = body != null ? S.finishEliminatedHeight : S.finishHeight;
        var offset = Quaternion.AngleAxis(orbit, Vector3.up) * direction * distance + Vector3.up * (distance * height);
        if (body != null) view.fieldOfView = Mathf.Lerp(fromFov, S.finishEliminatedFov, k); // 飛ばされる人だけを大きく
        var look = body != null ? body.position : lookAt ?? center;
        var target = AvoidWalls(look, center + offset, dt);
        var position = AboveTheGround(Vector3.Lerp(fromPosition, target, k)); // 寄っていく途中で丘を突き抜けないように

        smoothedLook = Vector3.Lerp(smoothedLook, look, 1f - Mathf.Exp(-dt * 10f));
        var toward = smoothedLook - position;
        var rotation = toward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(toward) : fromRotation;
        view.transform.SetPositionAndRotation(position, Quaternion.Slerp(fromRotation, rotation, k));
    }

    const float CameraRadius = 0.25f, AboveGround = 0.4f;
    float reach = float.PositiveInfinity; // 地形や遮蔽物にふさがれずに引ける距離(なめらかにした値)

    /// <summary>
    /// 見る所からカメラの位置までに地形や遮蔽物があれば、その手前まで寄せる。地面より少し上に保つ。
    /// ふさがれたらすぐ寄せ、空いたらゆっくり戻す(がたつかないように)。
    /// </summary>
    Vector3 AvoidWalls(Vector3 look, Vector3 wanted, float dt)
    {
        var toward = wanted - look;
        float full = toward.magnitude;
        if (full < 1e-3f) return wanted;
        var direction = toward / full;
        float free = full;
        foreach (var hit in Physics.SphereCastAll(look, CameraRadius, direction, full, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (IsSubject(hit.collider.transform)) continue; // 映している人やだるま自身
            if (hit.distance > 0f) free = Mathf.Min(free, hit.distance);
        }
        reach = free < reach ? free : Mathf.Lerp(reach, free, 1f - Mathf.Exp(-dt * 2f));
        return AboveTheGround(look + direction * Mathf.Min(reach, full));
    }

    /// <summary>
    /// 足もとの地面より、少し上に保つ。カメラが丘に埋まっていても(地面が少し上にあっても)見つかるよう、少し上から下を調べる。
    /// 遮蔽物は、AvoidWallsで手前に寄せるので、ここでは見ない(傘の下にいて、傘の上まで持ち上げないように)。
    /// </summary>
    Vector3 AboveTheGround(Vector3 position)
    {
        const float probe = 3f;
        float highest = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(position + Vector3.up * probe, Vector3.down, probe + AboveGround, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!IsSubject(hit.collider.transform) && hit.collider.GetComponentInParent<Cover>() == null)
                highest = Mathf.Max(highest, hit.point.y);
        if (highest > position.y - AboveGround) position.y = highest + AboveGround;
        return position;
    }

    bool IsSubject(Transform t) => shot.Target != null && t.IsChildOf(shot.Target) || t.GetComponentInParent<DisplayCharacter>() != null;

    /// <summary>飛ばされる人の写しを、回しながら放物線で飛ばす。地面で弾んで止まる。</summary>
    void Fly(float dt)
    {
        velocity += Vector3.down * (S.finishFlyGravity * dt);
        var position = body.position + velocity * dt;
        if (position.y < groundY && velocity.y < 0f)
        {
            position.y = groundY;
            velocity = new Vector3(velocity.x * 0.5f, -velocity.y * 0.35f, velocity.z * 0.5f);
            if (velocity.y < 1f) velocity.y = 0f;
        }
        body.position = position;
        float spin = S.finishFlySpin * Mathf.Clamp01(velocity.magnitude / Mathf.Max(0.1f, S.finishFlySpeed));
        body.rotation = Quaternion.AngleAxis(spin * dt, spinAxis) * body.rotation;
    }

    /// <summary>体の見た目を写す。元の体は消えている(やられたとき)ので、写しは別に作って見せる。</summary>
    static Transform CopyBody(Renderer[] renderers, Vector3 pivot, Quaternion rotation)
    {
        var root = new GameObject("Finish Body").transform;
        root.SetPositionAndRotation(pivot, rotation);
        foreach (var r in renderers)
        {
            if (r == null || r.gameObject.layer == PCVRControl.VROnlyLayer) continue; // だるまにだけ見える影など
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer skinned)
            {
                mesh = new Mesh();
                skinned.BakeMesh(mesh);
            }
            else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter)) mesh = filter.sharedMesh;
            if (mesh == null) continue;
            var part = new GameObject(r.name);
            part.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
            part.transform.localScale = r.transform.lossyScale;
            part.transform.SetParent(root, true);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
        }
        root.SetParent(null, true);
        return root;
    }

    /// <summary>体の真ん中あたり。AimPointがあればそこ。</summary>
    static Vector3 AimPoint(Transform target)
    {
        var aim = target.Find("AimPoint");
        return aim != null ? aim.position : target.position + Vector3.up;
    }

    static Vector3 DarumaPosition()
    {
        var figure = FindAnyObjectByType<VRFigure>();
        if (figure != null) return figure.transform.position;
        var field = FindAnyObjectByType<FieldCenter>();
        return field != null ? field.transform.position : Vector3.zero;
    }

    /// <summary>見えている見た目を囲む箱。なければ、positionの1m上を中心に。</summary>
    static Bounds BoundsOf(Renderer[] renderers, Vector3 position)
    {
        Bounds? bounds = null;
        foreach (var r in renderers)
        {
            if (r == null || !r.enabled || r.gameObject.layer == PCVRControl.VROnlyLayer || r.bounds.size == Vector3.zero) continue;
            if (bounds == null) bounds = r.bounds;
            else
            {
                var b = bounds.Value;
                b.Encapsulate(r.bounds);
                bounds = b;
            }
        }
        return bounds ?? new Bounds(position + Vector3.up, Vector3.one);
    }

    /// <summary>水平にした向き。ほぼ真上・真下なら fallback を水平にした向き。</summary>
    static Vector3 Flat(Vector3 v, Vector3 fallback)
    {
        v.y = 0f;
        if (v.sqrMagnitude > 1e-4f) return v.normalized;
        fallback.y = 0f;
        return fallback.sqrMagnitude > 1e-4f ? fallback.normalized : Vector3.forward;
    }
}
