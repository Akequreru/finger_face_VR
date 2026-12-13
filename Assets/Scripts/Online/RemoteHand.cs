using UnityEngine;

/// <summary>ほかの端末の手側のキャラ。届いた状態のとおりに見せるだけで、自分では動かない。</summary>
public class RemoteHand : MonoBehaviour
{
    const float JumpDistance = 2f; // これ以上離れていたら、歩いたのではなく出直したとみなす

    readonly StateBuffer<HandState> states = new StateBuffer<HandState>();
    BodyPose pose;
    Transform gun;
    Renderer[] renderers;
    bool seenByVR;

    /// <summary>見た目をtemplateから写して作る。seenByVRは、この端末がVRか(隠れている相手を映さない)。</summary>
    public static RemoteHand Create(byte id, GameObject template, Color color, bool seenByVR)
    {
        var remote = new GameObject($"RemoteHand{id + 1}").AddComponent<RemoteHand>();
        foreach (var name in new[] { "Body", "Head", "Gun" })
        {
            var part = Instantiate(template.transform.Find(name), remote.transform, false);
            part.name = name;
            if (name != "Gun") part.GetComponent<Renderer>().material.color = color;
        }
        remote.seenByVR = seenByVR;
        remote.gun = remote.transform.Find("Gun");
        remote.pose = new BodyPose(remote.transform);
        remote.renderers = remote.GetComponentsInChildren<Renderer>();
        remote.Show(false);
        return remote;
    }

    public void Receive(HandState state) => states.Add(state.Time, state, Time.realtimeSinceStartupAsDouble);

    void Update()
    {
        if (states.IsEmpty) return;
        var (from, to, rate) = states.Sample(Time.realtimeSinceStartupAsDouble);
        // 出撃の瞬間移動は、間をつながない
        if (!from.Alive || !to.Alive || Vector3.Distance(from.Position, to.Position) > JumpDistance) to = from;

        transform.SetPositionAndRotation(Vector3.Lerp(from.Position, to.Position, rate),
            Quaternion.Euler(0f, Mathf.LerpAngle(from.Yaw, to.Yaw, rate), 0f));
        pose.Apply(Mathf.Lerp(from.Height, to.Height, rate));
        gun.rotation = Quaternion.Slerp(from.Gun, to.Gun, rate);
        Show(from.Alive && !(seenByVR && from.Concealed));
    }

    void Show(bool shown)
    {
        foreach (var r in renderers) r.enabled = shown;
    }
}
