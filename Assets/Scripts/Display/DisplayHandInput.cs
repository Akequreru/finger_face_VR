using UnityEngine;

/// <summary>手の照準と発射を、キャラへの命令に変える。通信対戦にするときはここを差し替える。</summary>
public class DisplayHandInput : MonoBehaviour
{
    [SerializeField] HandAimReceiver receiver;
    [SerializeField] DisplayCharacter character;

    void OnEnable() => receiver.Fired += character.Shoot;
    void OnDisable() => receiver.Fired -= character.Shoot;

    void Update()
    {
        if (receiver.HasHand && !receiver.IsCalibrating) character.AimAt(receiver.Aim);
    }
}
