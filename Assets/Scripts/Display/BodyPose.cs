using System.Collections.Generic;
using UnityEngine;

/// <summary>目・銃・体と当たり判定を、まとめて低くする。作ったときの姿を、立っている姿とする。</summary>
public class BodyPose
{
    readonly List<(Transform part, Vector3 position, Vector3 scale)> parts = new List<(Transform, Vector3, Vector3)>();
    readonly CapsuleCollider hitbox;
    readonly Vector3 hitboxCenter;
    readonly float hitboxHeight;

    public BodyPose(Transform root)
    {
        foreach (Transform child in root) parts.Add((child, child.localPosition, child.localScale));
        hitbox = root.GetComponent<CapsuleCollider>();
        if (hitbox != null) (hitboxCenter, hitboxHeight) = (hitbox.center, hitbox.height);
    }

    /// <summary>heightは背の高さ。立っているときを1とした比率。</summary>
    public void Apply(float height)
    {
        foreach (var (part, position, scale) in parts)
        {
            part.localPosition = Lowered(position, height);
            if (part.name == "Body") part.localScale = new Vector3(scale.x, scale.y * height, scale.z);
        }
        if (hitbox == null) return;
        hitbox.center = Lowered(hitboxCenter, height);
        hitbox.height = hitboxHeight * height;
    }

    public static Vector3 Lowered(Vector3 position, float height) =>
        new Vector3(position.x, position.y * height, position.z);
}
