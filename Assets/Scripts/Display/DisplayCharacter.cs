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
    [SerializeField] float walkSpeed = 2.5f;
    [Tooltip("遮蔽物の面からこの距離に隠れる。近すぎると銃口が壁の向こうに出る")]
    [SerializeField] float coverStandoff = 1f;
    [SerializeField] float bodyRadius = 0.45f;
    [Tooltip("しゃがんだときの背の高さ(立っているときを1とした比率)。遮蔽物より低くする")]
    [SerializeField] float crouchHeight = 0.5f;
    [SerializeField] float crouchSeconds = 0.15f;

    /// <summary>撃ったとき。引数は飛び始めた弾。後でGameManagerが受け取る。</summary>
    public event Action<Bullet> Shot;

    Vector3 gunRest;
    float recoil; // 1=反動の直後、0=元の位置
    readonly Queue<Vector3> path = new Queue<Vector3>();

    public bool IsMoving => heading.HasValue || path.Count > 0;
    public bool IsHiding { get; private set; }

    Vector3? heading; // 歩き続ける向き。nullなら歩き続けていない
    Vector3? dodge;   // 遮蔽物をよけている間の、ずれる向き
    float crouch; // 0=立っている、1=しゃがんでいる
    readonly List<(Transform part, Vector3 position, Vector3 scale)> parts = new List<(Transform, Vector3, Vector3)>();
    CapsuleCollider hitbox;
    Vector3 hitboxCenter;
    float hitboxHeight;

    void Awake()
    {
        gunRest = gun.localPosition;
        foreach (Transform child in transform) parts.Add((child, child.localPosition, child.localScale));
        hitbox = GetComponent<CapsuleCollider>();
        if (hitbox != null) (hitboxCenter, hitboxHeight) = (hitbox.center, hitbox.height);
    }

    /// <summary>銃を画面上の指定位置(ビューポート座標)へ向ける。</summary>
    public void AimAt(Vector2 viewportPoint)
    {
        gun.rotation = Quaternion.LookRotation(TargetPoint(viewportPoint) - gun.position);
    }

    /// <summary>指定位置へ弾を撃つ。弾は銃口から、画面で狙った所へ飛ぶ。</summary>
    public void Shoot(Vector2 viewportPoint)
    {
        AimAt(viewportPoint);
        var direction = TargetPoint(viewportPoint) - muzzle.position;
        var bullet = Instantiate(bulletPrefab, muzzle.position, Quaternion.LookRotation(direction));
        bullet.Launch(direction, transform);
        Instantiate(muzzleFlashPrefab, muzzle.position, Quaternion.identity);
        recoil = 1f;
        Shot?.Invoke(bullet);
    }

    /// <summary>
    /// その方向へ、止められるまで歩き続ける。sideは-1=左、0=前、1=右。左右は真横に進む。
    /// 遮蔽物があれば横にずれてから、そのまま進む。移動中も撃てる。
    /// 左右は、その方向の最後の遮蔽物の裏で止まる。前は、床の端まで来たら止まる。
    /// </summary>
    public void Walk(int side)
    {
        if (IsHiding) return;
        heading = side == 0 ? transform.forward : transform.right * side;
        dodge = null;
        path.Clear();
    }

    /// <summary>
    /// trueの間はしゃがんで隠れる。始めた瞬間に今の移動をやめて、一番近い遮蔽物の裏へ向かう。
    /// 後ろの遮蔽物には戻らない。行ける遮蔽物がなければ、その場でしゃがむ。
    /// </summary>
    public void SetHiding(bool hiding)
    {
        if (hiding == IsHiding) return;
        IsHiding = hiding;
        if (!hiding) return;
        heading = null;
        path.Clear();
        var cover = NearestCover();
        if (cover != null) WalkTo(cover);
    }

    Cover NearestCover()
    {
        Cover best = null;
        float bestDistance = float.MaxValue;
        foreach (var cover in FindObjectsByType<Cover>())
        {
            var local = transform.InverseTransformPoint(cover.HidePoint(transform.forward, coverStandoff));
            if (local.z < -0.5f) continue; // 後ろ
            float distance = new Vector2(local.x, local.z).magnitude;
            if (distance >= bestDistance) continue;
            (best, bestDistance) = (cover, distance);
        }
        return best;
    }

    void WalkTo(Cover cover)
    {
        var obstacles = new List<Bounds>();
        foreach (var c in FindObjectsByType<Cover>()) obstacles.Add(c.Bounds);
        var goal = cover.HidePoint(transform.forward, coverStandoff);
        goal.y = transform.position.y;
        path.Clear();
        foreach (var point in CoverPath.Find(transform.position, goal, obstacles, bodyRadius))
            path.Enqueue(new Vector3(point.x, transform.position.y, point.z));
    }

    /// <summary>向いた方へ進む。進む先に遮蔽物があれば、抜けられるまで横にずれる。床の端に着いたら止まる。</summary>
    void ContinueWalking()
    {
        if (!heading.HasValue) return;
        var direction = heading.Value;
        float step = walkSpeed * Time.deltaTime;
        var cover = CoverAhead(direction, step + bodyRadius);
        if (cover == null) dodge = null;
        else if (!dodge.HasValue) dodge = DodgeDirection(direction, cover);

        var move = dodge ?? direction;
        if (!dodge.HasValue && IsSideways(direction))
        {
            float remaining = DistanceToLastCover(direction);
            if (remaining <= 0.01f)
            {
                heading = null;
                return;
            }
            step = Mathf.Min(step, remaining);
        }
        var next = transform.position + move * step;
        if (!Physics.Raycast(next + move * bodyRadius + Vector3.up, Vector3.down, 2f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            heading = null;
            return;
        }
        transform.position = next;
    }

    /// <summary>前へ進むときは、遮蔽物の端が近い側へ。横へ進むときは、後ろには戻れないので前へ。</summary>
    Vector3 DodgeDirection(Vector3 direction, Cover cover)
    {
        if (IsSideways(direction)) return transform.forward;
        bool left = Vector3.Dot(transform.position - cover.Bounds.center, transform.right) < 0f;
        return left ? -transform.right : transform.right;
    }

    bool IsSideways(Vector3 direction) => Mathf.Abs(Vector3.Dot(direction, transform.forward)) < 0.5f;

    /// <summary>
    /// 横のdirectionにある最後の遮蔽物の真後ろまで、あと何mか。もう無ければ0以下。
    /// 見るのは一番手前の列(後ろを除いて一番近い遮蔽物と、奥行きが2m以内のもの)。
    /// </summary>
    float DistanceToLastCover(Vector3 direction)
    {
        var offsets = new List<(float depth, float along)>();
        float rowDepth = float.MaxValue;
        foreach (var cover in FindObjectsByType<Cover>())
        {
            var offset = cover.HidePoint(transform.forward, coverStandoff) - transform.position;
            float depth = Vector3.Dot(offset, transform.forward);
            if (depth < -0.5f) continue; // 後ろ
            offsets.Add((depth, Vector3.Dot(offset, direction)));
            rowDepth = Mathf.Min(rowDepth, depth);
        }
        float farthest = 0f;
        foreach (var (depth, along) in offsets)
            if (depth <= rowDepth + 2f) farthest = Mathf.Max(farthest, along);
        return farthest;
    }

    Cover CoverAhead(Vector3 direction, float distance)
    {
        // 体より少し太い球を、腰の高さで進む先へ飛ばして調べる
        foreach (var hit in Physics.SphereCastAll(transform.position + Vector3.up * 0.6f, bodyRadius + 0.05f, direction, distance))
            if (hit.collider.TryGetComponent<Cover>(out var cover)) return cover;
        return null;
    }

    void FollowPath()
    {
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
    }

    /// <summary>画面のその位置に見えている場所。</summary>
    Vector3 TargetPoint(Vector2 viewportPoint)
    {
        var ray = eyeCamera.ViewportPointToRay(viewportPoint);
        return Physics.Raycast(ray, out var hit, maxDistance) ? hit.point : ray.GetPoint(maxDistance);
    }

    void Update()
    {
        ContinueWalking();
        FollowPath();
        recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime / recoilRecoverSeconds);
        Crouch();
        gun.localPosition = Lowered(gunRest) + Vector3.back * (recoilDistance * recoil);
    }

    /// <summary>目・銃・体と当たり判定を、まとめて低くする。</summary>
    void Crouch()
    {
        crouch = Mathf.MoveTowards(crouch, IsHiding ? 1f : 0f, Time.deltaTime / crouchSeconds);
        float height = Mathf.Lerp(1f, crouchHeight, crouch);
        foreach (var (part, position, scale) in parts)
        {
            part.localPosition = Lowered(position);
            if (part.name == "Body") part.localScale = new Vector3(scale.x, scale.y * height, scale.z);
        }
        if (hitbox == null) return;
        hitbox.center = Lowered(hitboxCenter);
        hitbox.height = hitboxHeight * height;
    }

    Vector3 Lowered(Vector3 position) =>
        new Vector3(position.x, position.y * Mathf.Lerp(1f, crouchHeight, crouch), position.z);
}
