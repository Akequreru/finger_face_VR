using System;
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

    /// <summary>撃ったとき。引数は飛び始めた弾。後でGameManagerが受け取る。</summary>
    public event Action<Bullet> Shot;

    Vector3 gunRest;
    float recoil; // 1=反動の直後、0=元の位置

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

    /// <summary>画面のその位置に見えている場所。</summary>
    Vector3 TargetPoint(Vector2 viewportPoint)
    {
        var ray = eyeCamera.ViewportPointToRay(viewportPoint);
        return Physics.Raycast(ray, out var hit, maxDistance) ? hit.point : ray.GetPoint(maxDistance);
    }

    void Update()
    {
        recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime / recoilRecoverSeconds);
        gun.localPosition = gunRest + Vector3.back * (recoilDistance * recoil);
    }
}
