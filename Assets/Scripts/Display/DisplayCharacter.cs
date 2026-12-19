using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// モニター側のキャラ。「ここを撃つ」という命令だけを受け取り、入力元(手・通信など)は知らない。
/// </summary>
public class DisplayCharacter : MonoBehaviour
{
    [SerializeField] Camera eyeCamera;
    [SerializeField] Transform gun;
    [SerializeField] Transform muzzle;
    [SerializeField] Bullet bulletPrefab;
    [SerializeField] Flash muzzleFlashPrefab;
    [SerializeField] float maxDistance = 100f;
    [SerializeField] float recoilDistance = 0.12f;
    [SerializeField] float recoilRecoverSeconds = 0.12f;
    [SerializeField] float walkSpeed = 3f;
    [Tooltip("遮蔽物の面からこの距離に隠れる。近すぎると銃口が壁の向こうに出る")]
    [SerializeField] float coverStandoff = 1f;
    [SerializeField] float bodyRadius = 0.45f;
    [Tooltip("しゃがんだときの背の高さ(立っているときを1とした比率)。遮蔽物より低くする")]
    [SerializeField] float crouchHeight = 0.5f;
    [SerializeField] float crouchSeconds = 0.15f;

    /// <summary>撃ったとき。引数は飛び始めた弾。後でGameManagerが受け取る。</summary>
    public event Action<Bullet> Shot;

    /// <summary>遮蔽物の裏でしゃがみきって、止まっている。VRからは見えない扱いにする。遮蔽物を壊された後しばらくは、隠れきれない。</summary>
    public bool IsConcealed => IsAlive && IsHiding && !IsMoving && !IsExposed && crouch >= 1f && CoverAhead(transform.forward, Cover.ConcealReach) != null
        && !IsBehindClosedUmbrella;

    /// <summary>グーを出していて、だるまから見逃してもらえるか。閉じている傘の裏では、グーを出していても見つかる。</summary>
    public bool IsHidingFromVR => IsHiding && !IsBehindClosedUmbrella;

    /// <summary>前の近く(隠れきれる距離)に、閉じている傘がある。閉じた傘は隠れる場所にならない。</summary>
    public bool IsBehindClosedUmbrella
    {
        get
        {
            foreach (var umbrella in AlternateObjectVisibility.All)
            {
                if (!umbrella.ShowsClosed) continue;
                var to = Flat(umbrella.Shown.transform.position - transform.position);
                if (to.magnitude <= Cover.ConcealReach && Vector3.Angle(transform.forward, to) < ClosedUmbrellaAngle) return true;
            }
            return false;
        }
    }
    const float ClosedUmbrellaAngle = 60f; // 前のこの角度以内にある傘を、裏に隠れている傘とみなす

    /// <summary>ガンファイトモードか。移動は隣の遮蔽物まで、隠れるのはその場で、弾は目の高さから飛ぶ。</summary>
    public bool IsDuel => duelist != null;
    Duelist duelist;

    /// <summary>遮蔽物が壊れて棒立ちになっている。移動も隠れることもできない。</summary>
    public bool IsStaggered => Time.time < staggerUntil;
    /// <summary>よろけが終わるまでの秒数と、よろける長さ。</summary>
    public float StaggerLeft => Mathf.Max(0f, staggerUntil - Time.time);
    public float StaggerSeconds => IsDuel ? staggerSeconds : darumaStaggerSeconds;
    [Tooltip("遮蔽物が壊れたときに棒立ちになる秒数(ガンファイト)")]
    [SerializeField] float staggerSeconds = 1f;
    [Tooltip("だるまさんがころんだで、VRの弾で遮蔽物が壊れたときに棒立ちになる秒数。VRは壊したあと、次に撃てるまでに1.5秒ほどかかるので、それより長くする")]
    [SerializeField] float darumaStaggerSeconds = 2f;
    float staggerUntil;

    /// <summary>だるまさんがころんだで、遮蔽物を壊されてから、隠れきれずVRから必ず見える間。よろけている間も含む。</summary>
    public bool IsExposed => Time.time < exposedUntil;
    /// <summary>IsExposedが終わるまでの秒数と、その長さ。</summary>
    public float ExposedLeft => Mathf.Max(0f, exposedUntil - Time.time);
    public float ExposedSeconds => Mathf.Max(darumaExposedSeconds, darumaStaggerSeconds);
    [Tooltip("だるまさんがころんだで、遮蔽物を壊されてよろけ始めてから、この秒数は隠れきれず、VRから必ず見える(目が疲れていても)。よろける秒数より長くする")]
    [SerializeField] float darumaExposedSeconds = 5f;
    float exposedUntil;
    float staggerStart = float.NegativeInfinity;

    /// <summary>coverが壊れたら、よろけるか。ガンファイトは裏に隠れている人だけ、だるまさんがころんだは、グーに関係なく前にいる人全員</summary>
    public bool IsStaggeredBy(Cover cover) =>
        IsAlive && (IsHiding || !IsDuel) && CoverAhead(transform.forward, Cover.ConcealReach) == cover;

    public bool IsHidingBehind(Cover cover) => IsAlive && IsHiding && CoverAhead(transform.forward, Cover.ConcealReach) == cover;

    public void Stagger()
    {
        staggerUntil = Time.time + StaggerSeconds;
        if (!IsDuel)
        {
            exposedUntil = Time.time + ExposedSeconds;
            staggerStart = Time.time; // 画面を揺らす(だるまさんがころんだのみ)
        }
        IsHiding = false;
        heading = null;
        path.Clear();
    }

    [Tooltip("照準が画面の左右の端からこの幅に入ると、視点が回る(画面の幅を1とした比率)。ガンファイトのみ")]
    [SerializeField] float panEdge = 0.15f;
    [SerializeField] float panSpeed = 90f; // 度/秒(端まで寄せたとき)
    float pan;

    /// <summary>照準を端に寄せている間、視点と銃を左右に回す。体の向き(移動の前後左右)は変えない。</summary>
    public void Pan(float aimX)
    {
        if (!IsAlive || !IsDuel) return;
        float into = (Mathf.Abs(aimX - 0.5f) - (0.5f - panEdge)) / panEdge; // 端の範囲にどれだけ入ったか
        if (into <= 0f) return;
        float step = Mathf.Sign(aimX - 0.5f) * Mathf.Clamp01(into) * panSpeed * Config.PanSpeed.Rate * Time.deltaTime;
        pan = Mathf.Repeat(pan + step, 360f); // 何周でも回れる
    }

    [Tooltip("撃った所が敵の頭か体にこの距離より近ければ、吸い寄せる(画面の高さを1とした比率)。ガンファイトのみ")]
    [SerializeField] float assistRadius = 0.06f;
    [Tooltip("どれだけ吸い寄せるか。0なら補正なし、1なら中心に合わせる")]
    [SerializeField, Range(0f, 1f)] float assistStrength = 0.5f;

    [Tooltip("左右に遮蔽物がないときに、一度の指示で動く距離(m)。ガンファイトのみ")]
    [SerializeField] float sideStep = 3f;

    [Header("段差")]
    [Tooltip("階段などで、一度に上れる段差の高さ(m)。これより高い所へは、足元の床とはみなさない")]
    [SerializeField] float stepHeight = 1.0f;
    [Tooltip("足元の床が下がったとき、この距離(m)までは降りる。それより深い所は床がないとみなす")]
    [SerializeField] float dropHeight = 1.5f;
    [SerializeField] float groundSpeed = 8f; // m/秒。足元の床の高さへ合わせる速さ

    [Header("覗く")]
    [Tooltip("立っていて、目の前に目より高い遮蔽物があるとき、体を横に傾けられる最大の角度(度)")]
    [SerializeField] float leanAngle = 35f;
    [SerializeField] float leanSpeed = 150f; // 度/秒
    [Tooltip("遮蔽物の端から、さらにこれだけ離れるまで頭を出す(m)")]
    [SerializeField] float leanMargin = 0.3f;
    [Tooltip("この距離(m)以内の遮蔽物を、目の前にあるとみなす")]
    [SerializeField] float leanReach = 4f;
    [Tooltip("傾けるだけでは足りない広い遮蔽物のために、体ごと横へずらせる最大の距離(m)")]
    [SerializeField] float leanShift = 2.5f;
    [SerializeField] float shiftSpeed = 3f; // m/秒
    bool wasHiding;
    float hideLean, hideShift; // 隠れ始めたときの傾き・ずれ(大きさ)
    float lean;  // 今、右へ何度傾いているか(左は負)
    float shift; // 今、右へ何mずれているか(左は負)。位置そのものは動かさず、姿勢として見た目と当たり判定をずらす

    bool reloadPose; // 銃をリロードの形にしている
    Vector3 gunRest;
    AudioSource fireSound;
    float recoil; // 1=反動の直後、0=元の位置
    readonly Queue<Vector3> path = new Queue<Vector3>();

    public bool IsMoving => heading.HasValue || path.Count > 0;
    public bool IsHiding { get; private set; }
    /// <summary>場に出ている間はtrue。出ていない間は、見えず、当たらず、命令も受け付けない。</summary>
    public bool IsAlive { get; private set; } = true;

    int? heading;     // 歩き続ける向き(-1=左、0=前、1=右)。nullなら歩き続けていない
    Vector3? center;  // 扇の中心。あれば常にそこを向き、左右はその周りを回る
    Vector3? dodge;   // 遮蔽物をよけている間の、ずれる向き
    float crouch; // 0=立っている、1=しゃがんでいる
    BodyPose pose;
    CapsuleCollider hitbox;

    /// <summary>今の背の高さ。立っているときを1とした比率。</summary>
    public float Height => Mathf.Lerp(1f, crouchHeight, crouch);
    public Quaternion GunRotation => gun.rotation;

    void Awake()
    {
        gunRest = gun.localPosition;
        fireSound = GunSound.AddSource(gameObject, "gun_fire");
        pose = new BodyPose(transform);
        hitbox = GetComponent<CapsuleCollider>();
    }

    void Start()
    {
        duelist = GetComponent<Duelist>(); // シーンで後から付くので、ここで調べる
        var field = FindAnyObjectByType<FieldCenter>();
        if (field != null) center = field.transform.position;
    }

    /// <summary>銃声を、このキャラの位置から聞こえる音にする。falseなら、どこにいても同じ大きさ。</summary>
    public void SetSound3D(bool on) => GunSound.Set3D(fireSound, on);

    /// <summary>場から消えて、一人称の画面も止める。</summary>
    public void Despawn()
    {
        IsAlive = false;
        StopAll();
        SetPresent(false);
    }

    /// <summary>指定の場所に、立った状態で出る。</summary>
    public void Spawn(Vector3 position, Quaternion rotation)
    {
        StopAll();
        transform.SetPositionAndRotation(position, rotation);
        gun.localRotation = Quaternion.identity;
        IsAlive = true;
        SetPresent(true);
    }

    void StopAll()
    {
        heading = null;
        dodge = null;
        path.Clear();
        IsHiding = false;
        staggerUntil = 0f;
        exposedUntil = 0f;
        staggerStart = float.NegativeInfinity;
        pan = 0f;
        lean = 0f;
        shift = 0f;
        crouch = 0f;
        recoil = 0f;
        Crouch();
        gun.localPosition = gunRest;
        eyeCamera.transform.localRotation = Quaternion.identity;
    }

    void SetPresent(bool present)
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = present;
        if (hitbox != null) hitbox.enabled = present;
        eyeCamera.enabled = present;
    }

    /// <summary>銃を画面上の指定位置(ビューポート座標)へ向ける。</summary>
    public void AimAt(Vector2 viewportPoint)
    {
        if (!IsAlive) return;
        gun.rotation = Quaternion.LookRotation(TargetPoint(viewportPoint) - gun.position);
    }

    /// <summary>指定位置へ弾を撃つ。弾は銃口から、画面で狙った所へ飛ぶ。</summary>
    public void Shoot(Vector2 viewportPoint)
    {
        if (!IsAlive || (IsDuel && IsMoving)) return; // ガンファイトは走っている間は撃てない
        if (IsDuel && !duelist.TryUseAmmo()) return;  // リロード中
        if (IsDuel) viewportPoint = Assist(viewportPoint);
        AimAt(viewportPoint);
        // ガンファイトは見えている所にそのまま当たるように、目の位置から飛ばす
        var origin = IsDuel
            ? eyeCamera.transform.position + eyeCamera.ViewportPointToRay(viewportPoint).direction * 0.5f
            : muzzle.position;
        var direction = TargetPoint(viewportPoint) - origin;
        var bullet = Instantiate(bulletPrefab, origin, Quaternion.LookRotation(direction));
        bullet.Launch(direction, transform);
        Instantiate(muzzleFlashPrefab, muzzle.position, Quaternion.identity);
        recoil = 1f;
        fireSound.PlayOneShot(fireSound.clip); // 連射しても前の音を切らない
        Shot?.Invoke(bullet);
    }

    /// <summary>ほかの端末の人が撃った弾を、見た目だけ出す。muzzleAtは、火花を出す所。</summary>
    public void ShowShot(Vector3 origin, Vector3 direction, Vector3 muzzleAt)
    {
        Instantiate(bulletPrefab, origin, Quaternion.LookRotation(direction)).Launch(direction, null, harmless: true);
        Instantiate(muzzleFlashPrefab, muzzleAt, Quaternion.identity);
    }

    /// <summary>撃つ瞬間だけの軽い照準補正。近くに見えている敵の頭か体があれば、少し寄せる。</summary>
    Vector2 Assist(Vector2 aim)
    {
        Vector2 best = aim;
        float bestDistance = assistRadius;
        foreach (var enemy in FindObjectsByType<Duelist>())
        {
            if (enemy.gameObject == gameObject || !enemy.IsTargetable) continue; // オンラインの相手はDisplayCharacterを持たない
            foreach (var name in new[] { "Head", "Body" })
            {
                var point = enemy.transform.Find(name).position;
                var seen = eyeCamera.WorldToViewportPoint(point);
                var offset = (Vector2)seen - aim;
                offset.x *= eyeCamera.aspect;
                if (seen.z <= 0f || offset.magnitude >= bestDistance || !CanSee(point, enemy.transform)) continue;
                (best, bestDistance) = (seen, offset.magnitude);
            }
        }
        return Vector2.Lerp(aim, best, assistStrength * Config.AimAssist.Rate);
    }

    /// <summary>目からその点まで、遮蔽物などに遮られていないか。</summary>
    bool CanSee(Vector3 point, Transform target)
    {
        var from = eyeCamera.transform.position;
        foreach (var hit in Physics.RaycastAll(from, point - from, Vector3.Distance(from, point)))
        {
            if (hit.collider.transform.IsChildOf(transform) || hit.collider.transform.IsChildOf(target)) continue;
            if (hit.collider.TryGetComponent<Cover>(out var cover) && !cover.BlocksBullets) continue;
            return false;
        }
        return true;
    }

    /// <summary>
    /// その方向へ、止められるまで歩き続ける。sideは-1=左、0=前、1=右。
    /// 扇の中心があれば、前は中心へ向かい、左右は中心からの距離を保って弧を描く。
    /// 遮蔽物があれば横にずれてから、そのまま進む。移動中も撃てる。
    /// 左右は、その方向の最後の遮蔽物の裏で止まる。前は、床の端か中心の手前で止まる。
    /// </summary>
    public void Walk(int side)
    {
        if (!IsAlive || IsHiding) return;
        heading = side;
        dodge = null;
        path.Clear();
    }

    /// <summary>
    /// trueの間はしゃがんで隠れる。始めた瞬間に今の移動をやめて、一番近い遮蔽物の裏へ向かう。
    /// 後ろの遮蔽物には戻らない。行ける遮蔽物がなければ、その場でしゃがむ。
    /// </summary>
    public void SetHiding(bool hiding)
    {
        if (!IsAlive || hiding == IsHiding || (hiding && IsStaggered)) return;
        IsHiding = hiding;
        if (!hiding) return;
        heading = null;
        path.Clear();
        if (IsDuel) return; // その場でしゃがむ
        var cover = NearestCover();
        // すでにその遮蔽物の裏にいるなら、歩かずにその場でしゃがむ(体を出していても、傾きとずれが戻るだけ)
        if (cover == null || Flat(HidePoint(cover) - transform.position).magnitude < 0.5f) return;
        CommitShift(); // 離れた遮蔽物へ行くなら、出ている位置から歩き出す
        WalkTo(cover);
    }

    /// <summary>
    /// directionの方向(自分から見た前後左右)で一番近い遮蔽物の裏まで走る。
    /// その方向に遮蔽物がないとき、左右ならsideStepだけ動く(床の端まで)。前後は動かない。
    /// </summary>
    public void RunToCover(Vector3 direction)
    {
        if (!IsAlive || IsHiding || IsStaggered) return;
        var world = transform.TransformDirection(direction).normalized;
        // 左右は真横に近いものだけ。前後は斜めも選ぶ
        float minCos = Mathf.Abs(direction.x) > 0.5f ? 0.85f : 0.5f;
        Cover best = null;
        float bestDistance = float.MaxValue;
        foreach (var cover in FindObjectsByType<Cover>())
        {
            var offset = Flat(HidePoint(cover) - transform.position);
            float distance = offset.magnitude;
            if (distance < 0.5f || distance >= bestDistance || Vector3.Dot(offset / distance, world) < minCos) continue;
            (best, bestDistance) = (cover, distance);
        }
        if (best != null) WalkTo(best);
        else if (Mathf.Abs(direction.x) > 0.5f) StepSideways(world);
    }

    void StepSideways(Vector3 direction)
    {
        for (float distance = sideStep; distance > 0.3f; distance -= 0.25f)
        {
            var goal = transform.position + direction * distance;
            if (!HasFloor(goal + direction * bodyRadius)) continue; // 床の外
            path.Clear();
            path.Enqueue(goal);
            return;
        }
    }

    Cover NearestCover()
    {
        Cover best = null;
        float bestDistance = float.MaxValue;
        foreach (var cover in FindObjectsByType<Cover>())
        {
            var local = transform.InverseTransformPoint(HidePoint(cover));
            if (local.z < -0.5f) continue; // 後ろ
            float distance = new Vector2(local.x, local.z).magnitude;
            if (distance >= bestDistance) continue;
            (best, bestDistance) = (cover, distance);
        }
        return best;
    }

    /// <summary>その遮蔽物に隠れる場所。扇の中心があれば、中心から見て向こう側。</summary>
    Vector3 HidePoint(Cover cover) =>
        cover.HidePoint(center.HasValue ? Flat(center.Value - cover.Bounds.center) : transform.forward, coverStandoff);

    void WalkTo(Cover cover)
    {
        var obstacles = new List<(Vector3, Quaternion, Vector3)>();
        foreach (var c in FindObjectsByType<Cover>()) obstacles.Add(c.Footprint);
        var goal = HidePoint(cover);
        goal.y = transform.position.y;
        path.Clear();
        foreach (var point in CoverPath.Find(transform.position, goal, obstacles, bodyRadius))
            path.Enqueue(new Vector3(point.x, transform.position.y, point.z));
    }

    /// <summary>向いた方へ進む。進む先に遮蔽物があれば、抜けられるまで横にずれる。床の端に着いたら止まる。</summary>
    void ContinueWalking()
    {
        if (!heading.HasValue) return;
        FaceCenter();
        int side = heading.Value;
        var direction = side == 0 ? transform.forward : transform.right * side;
        float step = walkSpeed * Time.deltaTime;
        // 避けている間は、余裕を持って抜けるまで続ける(形が不規則な遮蔽物で、避ける・進むを繰り返してガタつかないように)
        var cover = CoverAhead(direction, step + bodyRadius, dodge.HasValue ? DodgeClearance : 0f);
        if (cover == null) dodge = null;
        else if (!dodge.HasValue) dodge = DodgeDirection(side, cover);

        var move = dodge ?? direction;
        bool sideways = side != 0 && !dodge.HasValue;
        if (sideways)
        {
            float remaining = DistanceToLastCover(side);
            if (remaining <= 0.01f)
            {
                heading = null;
                return;
            }
            step = Mathf.Min(step, remaining);
        }
        var next = transform.position + move * step;
        bool reachedCenter = side == 0 && center.HasValue && Flat(center.Value - next).magnitude < 1.5f;
        if (reachedCenter || !HasFloor(next + move * bodyRadius))
        {
            heading = null;
            return;
        }
        if (sideways && center.HasValue)
        {
            // 中心の周りを回る。右へ進むのは、上から見て反時計回り
            float radius = Flat(transform.position - center.Value).magnitude;
            transform.RotateAround(center.Value, Vector3.up, -side * step / radius * Mathf.Rad2Deg);
        }
        else transform.position = next;
    }

    /// <summary>
    /// 体をずらした状態から歩き出すとき、ずれた分を実際の位置にする。
    /// そうしないと、見た目が一度中心へ戻ってから進むことになる。
    /// 遮蔽物の裏でしゃがむだけのときは、遮蔽物の裏に戻るので、位置にはしない(呼ばない)。
    /// </summary>
    void CommitShift()
    {
        if (Mathf.Approximately(shift, 0f)) return;
        var moved = transform.position + transform.right * shift;
        if (!HasFloor(moved)) return; // 床の外
        transform.position = moved;
        shift = 0f; // 見た目の位置は変わらない(位置に移した分、ずれを0にする)
        pose.Apply(Height, lean, 0f);
    }

    /// <summary>
    /// 立っていて、目の前に目より高い遮蔽物があるとき、遮蔽物の端が近い側へ体を傾けて、視界を確保する。
    /// しゃがんでいるとき、動いているときは傾けない(傾いていれば戻る)。
    /// 位置は動かさず、立つ・しゃがむと同じ姿勢の変化(BodyPose)なので、移動や隠れる動きと重ならない。
    /// </summary>
    void UpdateLean()
    {
        var target = IsHiding || IsMoving || IsStaggered ? Vector2.zero : LeanTarget();
        // 隠れ始めたときの傾き・ずれを覚え、しゃがむのと同じ時間でちょうど0になるように戻す
        if (IsHiding && !wasHiding) (hideLean, hideShift) = (Mathf.Abs(lean), Mathf.Abs(shift));
        wasHiding = IsHiding;
        // 走り出すときは、視点が急に動かないように、出るときの1.5倍で戻す
        float leanStep = (IsHiding ? hideLean / crouchSeconds : Mathf.Abs(target.x) < Mathf.Abs(lean) ? 1.5f * leanSpeed : leanSpeed) * Time.deltaTime;
        float shiftStep = (IsHiding ? hideShift / crouchSeconds : Mathf.Abs(target.y) < Mathf.Abs(shift) ? 1.5f * shiftSpeed : shiftSpeed) * Time.deltaTime;
        lean = Mathf.MoveTowards(lean, target.x, leanStep);
        float next = Mathf.MoveTowards(shift, target.y, shiftStep);
        if (Mathf.Abs(next) > Mathf.Abs(shift)) // ずれていく向きだけ、横が空いているか調べる
        {
            var direction = transform.right * Mathf.Sign(next);
            // 体は見た目だけずれるので、横にすぐ遮蔽物があるときだけ止める(細めの球で調べる)
            if (Physics.SphereCast(transform.position + Vector3.up * 0.6f, 0.2f, direction, out var side, Mathf.Abs(next) + 0.2f)
                && side.collider.TryGetComponent<Cover>(out _))
                return;
        }
        shift = next;
    }

    /// <summary>
    /// 傾けない姿勢から前を見て、目の高さより高い遮蔽物にふさがれていたら、その端を越えるための(傾き(度), ずらす距離(m))。
    /// 端が近い側へ。まず傾け、傾きの最大で足りない分を体ごとずらす。ふさがれていなければ(0, 0)。
    /// 傾けている間も元の姿勢で調べるので、出たとたんに戻ることはない。
    /// </summary>
    Vector2 LeanTarget()
    {
        var eye = eyeCamera.transform;
        var origin = transform.position + Vector3.up * (eye.position.y - transform.position.y); // 体の真上
        Cover blocker = null;
        float nearest = float.MaxValue;
        foreach (var hit in Physics.RaycastAll(origin, eye.forward, leanReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(transform) || !hit.collider.TryGetComponent<Cover>(out var cover)) continue;
            if (cover.Bounds.max.y <= origin.y || hit.distance >= nearest) continue;
            (blocker, nearest) = (cover, hit.distance);
        }
        if (blocker == null) return Vector2.zero;

        // 遮蔽物を横(自分の右向き)に見た広がり。中心は体から見てどれだけ右か
        var bounds = blocker.Bounds;
        var right = transform.right;
        float half = Mathf.Abs(right.x) * bounds.extents.x + Mathf.Abs(right.z) * bounds.extents.z;
        float middle = Vector3.Dot(bounds.center - origin, right);
        float toRight = middle + half + leanMargin; // 右の端を越えるまで
        float toLeft = half - middle + leanMargin;  // 左の端を越えるまで
        float arm = Mathf.Max(Vector3.Distance(eye.position, transform.position), 0.5f); // 足元から頭までの長さ
        float reach = arm * Mathf.Sin(leanAngle * Mathf.Deg2Rad); // 最大まで傾けたとき、頭が出る距離
        Vector2 Lean(float distance) => new Vector2(
            Mathf.Min(Mathf.Asin(Mathf.Clamp01(distance / arm)) * Mathf.Rad2Deg, leanAngle),
            Mathf.Clamp(distance - reach, 0f, leanShift));
        return toRight < toLeft ? Lean(toRight) : -Lean(toLeft);
    }

    /// <summary>
    /// 足元の床の高さに合わせる。階段などを上り下りできる。
    /// 遮蔽物の上は床とみなさない。見つからなければ今の高さのまま。
    /// </summary>
    void FollowGround()
    {
        var from = transform.position + Vector3.up * stepHeight;
        float groundY = float.NegativeInfinity;
        foreach (var hit in Physics.RaycastAll(from, Vector3.down, stepHeight + dropHeight, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<Cover>() != null) continue;
            if (hit.point.y > groundY) groundY = hit.point.y;
        }
        if (float.IsNegativeInfinity(groundY)) return;
        var position = transform.position;
        position.y = Mathf.MoveTowards(position.y, groundY, groundSpeed * Time.deltaTime);
        transform.position = position;
    }

    /// <summary>そこに足を置ける床があるか。上り段差の上と、下り段差の下まで調べる(階段で、床がないと間違えて止まらないように)。</summary>
    bool HasFloor(Vector3 point) =>
        Physics.Raycast(point + Vector3.up * (stepHeight + 0.3f), Vector3.down, stepHeight + 0.3f + dropHeight,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

    void FaceCenter()
    {
        if (!center.HasValue) return;
        var toCenter = Flat(center.Value - transform.position);
        if (toCenter.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toCenter);
    }

    /// <summary>前へ進むときは、遮蔽物の端が近い側へ。横へ進むときは、後ろには戻れないので前へ。</summary>
    Vector3 DodgeDirection(int side, Cover cover)
    {
        if (side != 0) return transform.forward;
        bool left = Vector3.Dot(transform.position - cover.Bounds.center, transform.right) < 0f;
        return left ? -transform.right : transform.right;
    }

    /// <summary>
    /// 横(side)にある最後の遮蔽物の真後ろまで、あと何mか。もう無ければ0以下。
    /// 見るのは一番手前の列(後ろを除いて一番近い遮蔽物と、奥行きが2m以内のもの)。
    /// 扇の中心があれば、奥行きは中心からの距離で、横の距離は弧の長さで測る。
    /// </summary>
    float DistanceToLastCover(int side)
    {
        var offsets = new List<(float depth, float along)>();
        float rowDepth = float.MaxValue;
        foreach (var cover in FindObjectsByType<Cover>())
        {
            var hide = HidePoint(cover);
            float depth, along;
            if (center.HasValue)
            {
                var mine = Flat(transform.position - center.Value);
                var theirs = Flat(hide - center.Value);
                depth = mine.magnitude - theirs.magnitude;
                along = -side * Vector3.SignedAngle(mine, theirs, Vector3.up) * Mathf.Deg2Rad * mine.magnitude;
            }
            else
            {
                var offset = hide - transform.position;
                depth = Vector3.Dot(offset, transform.forward);
                along = Vector3.Dot(offset, transform.right * side);
            }
            if (depth < -0.5f) continue; // 後ろ
            offsets.Add((depth, along));
            rowDepth = Mathf.Min(rowDepth, depth);
        }
        float farthest = 0f;
        foreach (var (depth, along) in offsets)
            if (depth <= rowDepth + 2f) farthest = Mathf.Max(farthest, along);
        return farthest;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>避けている間、遮蔽物からさらに離れて抜けるまでの余裕(m)。</summary>
    const float DodgeClearance = 0.3f;

    Cover CoverAhead(Vector3 direction, float distance, float extra = 0f)
    {
        // 体より少し太い球を、腰の高さで進む先へ飛ばして調べる
        foreach (var hit in Physics.SphereCastAll(transform.position + Vector3.up * 0.6f, bodyRadius + 0.05f + extra, direction, distance))
            if (hit.collider.TryGetComponent<Cover>(out var cover)) return cover;
        return null;
    }

    void FollowPath()
    {
        if (path.Count == 0) return;
        float remaining = walkSpeed * Time.deltaTime;
        while (path.Count > 0 && remaining > 0f)
        {
            var next = path.Peek();
            float distance = Vector3.Distance(transform.position, next);
            transform.position = Vector3.MoveTowards(transform.position, next, remaining);
            if (distance > remaining) break;
            remaining -= distance;
            path.Dequeue();
        }
        FaceCenter();
    }

    /// <summary>画面のその位置にある場所。弾がすり抜ける遮蔽物は飛ばして、その奥を狙う。</summary>
    Vector3 TargetPoint(Vector2 viewportPoint)
    {
        var ray = eyeCamera.ViewportPointToRay(viewportPoint);
        float distance = maxDistance;
        foreach (var hit in Physics.RaycastAll(ray, maxDistance))
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.TryGetComponent<Cover>(out var cover) && !cover.BlocksBullets) continue;
            distance = Mathf.Min(distance, hit.distance);
        }
        return ray.GetPoint(distance);
    }

    void Update()
    {
        if (!IsAlive) return;
        if (IsMoving && !IsHiding) CommitShift(); // 隠れる動きは、SetHidingで必要なときだけ
        ContinueWalking();
        FollowPath();
        FollowGround();
        UpdateLean();
        recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime / recoilRecoverSeconds);
        Crouch();
        var turn = Quaternion.Euler(0f, pan, 0f);
        var slide = Vector3.right * shift; // ずれは、視点が回っても横のまま
        gun.localPosition = turn * (BodyPose.Tilt(lean) * BodyPose.Lowered(gunRest, Height) + Vector3.back * (recoilDistance * recoil)) + slide;
        var eye = eyeCamera.transform; // 位置はCrouchが毎コマ戻すので、ここで回した位置にする
        eye.localPosition = turn * (eye.localPosition - slide) + slide;
        eye.localRotation = turn * StaggerShake();
    }

    /// <summary>遮蔽物を壊された直後の、視点の揺れ。大きさと長さは HandHudSettings で変える。</summary>
    Quaternion StaggerShake()
    {
        var settings = HandHudSettings.Current;
        float since = Time.time - staggerStart;
        if (since >= settings.shakeSeconds || settings.shakeSeconds <= 0f) return Quaternion.identity;
        float amount = settings.shakeDegrees * (1f - since / settings.shakeSeconds);
        float t = Time.time * 25f;
        return Quaternion.Euler((Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f * amount, (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * amount, 0f);
    }

    // リロード音の山に合わせた時点(秒)
    const float ReleaseAt = 0.21f;  // 弾倉を外す
    const float InsertAt = 1.38f;   // 弾倉を入れる
    const float ChamberAt = 3.03f;  // 最後のカシャ。ここで前を向く

    // 仮のリロードモーション。銃口を上げて傾け、音に合わせて外す・入れる動きをする。
    // 最後は構えたまま溜めてから、パッと前に向ける。
    // 狙う向き(AimAt)より後に上書きしたいので、LateUpdateで行う
    void LateUpdate()
    {
        bool reloading = IsAlive && IsDuel && duelist.IsReloading;
        if (!reloading && !reloadPose) return;
        reloadPose = reloading;

        float weight = 0f, release = 0f, insert = 0f, chamber = 0f;
        if (reloading)
        {
            float elapsed = duelist.ReloadElapsed;
            float raise = Mathf.SmoothStep(0f, 1f, elapsed / 0.18f);
            float back = Mathf.Clamp01((elapsed - (ChamberAt - 0.3f)) / 0.3f); // 前に戻す進み具合
            weight = raise * (1f - back * back * back * back);  // 起こりはゆっくりで、最後に一気に戻る
            release = Knock(elapsed, ReleaseAt);
            insert = Knock(elapsed, InsertAt);
            chamber = Knock(elapsed, ChamberAt);
        }
        var turn = Quaternion.Euler(0f, pan, 0f);
        var pose = Vector3.Lerp(Vector3.zero, new Vector3(-40f, -15f, 35f), weight)
            + new Vector3(12f, 0f, 10f) * release + new Vector3(-10f, 0f, -6f) * insert + new Vector3(-6f, 0f, 0f) * chamber;
        gun.localRotation = turn * Quaternion.Euler(pose);
        gun.localPosition += turn * (Vector3.down * (0.05f * weight + 0.035f * release)
            + Vector3.up * (0.045f * insert) + Vector3.back * (0.05f * chamber));
    }

    /// <summary>atの瞬間に一度だけ突く動きの強さ(0〜1)。直前に素早く立ち上がって、少しかけて戻る。</summary>
    static float Knock(float time, float at) =>
        time < at ? Mathf.Clamp01(1f - (at - time) / 0.05f) : Mathf.SmoothStep(1f, 0f, (time - at) / 0.16f);

    /// <summary>目・銃・体と当たり判定を、まとめて低くする。</summary>
    void Crouch()
    {
        crouch = Mathf.MoveTowards(crouch, IsHiding ? 1f : 0f, Time.deltaTime / crouchSeconds);
        pose.Apply(Height, lean, shift);
    }
}
