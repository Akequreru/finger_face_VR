using UnityEngine;

/// <summary>
/// 手の側のキャラと、VR側の仕組み(VRTarget)をつなぐ。仮の接続で、通信対戦では差し替える。
/// ・VRに撃たれる・見られると、残機が減る
/// ・撃つと「動いた」扱いになる
/// ・場に出ていない間は、VRから狙えない
/// </summary>
[RequireComponent(typeof(VRTarget), typeof(DisplayCharacter), typeof(DisplayLives))]
public class DisplayVRLink : MonoBehaviour
{
    VRTarget target;
    DisplayCharacter character;
    DisplayLives lives;

    void Awake()
    {
        target = GetComponent<VRTarget>();
        character = GetComponent<DisplayCharacter>();
        lives = GetComponent<DisplayLives>();
        target.onHit.AddListener(lives.Hit);
        target.onSpotted.AddListener(lives.Hit);
        character.Shot += OnShot;
    }

    void OnDestroy() => character.Shot -= OnShot;

    void OnShot(Bullet bullet) => target.ReportAction();

    // 有効にし直すと速さの記録も消えるので、出撃の瞬間移動は「動いた」にならない
    void Update() => target.enabled = character.IsAlive;
}
