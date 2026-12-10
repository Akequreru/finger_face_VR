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

    /// <summary>撃ったとき。引数は飛び始めた弾。後でGameManagerが受け取る。</summary>
    public event Action<Bullet> Shot;

    Vector3 gunRest;
    float recoil; // 1=反動の直後、0=元の位置
    readonly Queue<Vector3> path = new Queue<Vector3>();

    public bool IsMoving => path.Count > 0;

    void Awake() => gunRest = gun.localPosition;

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

    /// <summary>その方向に、次の遮蔽物があるか。sideは-1=左、0=前、1=右。</summary>
    public bool HasCover(int side) => NextCover(side) != null;

    /// <summary>その方向の次の遮蔽物まで、自動で歩き始める。移動中も撃てる。</summary>
    public bool MoveToCover(int side)
    {
        var cover = NextCover(side);
        if (cover == null) return false;
        var obstacles = new List<Bounds>();
        foreach (var c in FindObjectsByType<Cover>()) obstacles.Add(c.Bounds);
        var goal = cover.HidePoint(transform.forward, coverStandoff);
        goal.y = transform.position.y;
        path.Clear();
        foreach (var point in CoverPath.Find(transform.position, goal, obstacles, bodyRadius))
            path.Enqueue(new Vector3(point.x, transform.position.y, point.z));
        return true;
    }

    /// <summary>その方向で一番近い遮蔽物。斜め45度より横にあれば左右、それ以外は前。後ろには戻らない。</summary>
    Cover NextCover(int side)
    {
        Cover best = null;
        float bestDistance = float.MaxValue;
        foreach (var cover in FindObjectsByType<Cover>())
        {
            var local = transform.InverseTransformPoint(cover.HidePoint(transform.forward, coverStandoff));
            if (local.z < -0.5f) continue; // 後ろ
            bool sideways = Mathf.Abs(local.x) > Mathf.Max(local.z, 0.5f);
            if (!sideways && local.z < 0.5f) continue; // 今いる場所
            int coverSide = !sideways ? 0 : local.x < 0f ? -1 : 1;
            float distance = new Vector2(local.x, local.z).magnitude;
            if (coverSide != side || distance >= bestDistance) continue;
            (best, bestDistance) = (cover, distance);
        }
        return best;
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
        FollowPath();
        recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime / recoilRecoverSeconds);
        gun.localPosition = gunRest + Vector3.back * (recoilDistance * recoil);
    }
}
