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

    /// <summary>
    /// heightは背の高さ。立っているときを1とした比率。
    /// leanは足元を軸に、体を右へ傾ける角度(度。左は負)。頭と目と銃は傾いた位置に動く。
    /// 目のカメラと銃の向きは傾けない(視界を水平に保つ)。
    /// shiftは、さらに体全体を右へずらす距離(m。左は負)。キャラの位置そのものは動かさない。
    /// </summary>
    public void Apply(float height, float lean = 0f, float shift = 0f)
    {
        var tilt = Tilt(lean);
        var slide = Vector3.right * shift;
        foreach (var (part, position, scale) in parts)
        {
            part.localPosition = tilt * Lowered(position, height) + slide;
            if (part.name == "Body") part.localScale = new Vector3(scale.x, scale.y * height, scale.z);
            if (part.name == "Body" || part.name == "Head") part.localRotation = tilt;
        }
        if (hitbox == null) return;
        hitbox.center = tilt * Lowered(hitboxCenter, height) + slide;
        hitbox.height = hitboxHeight * height;
    }

    /// <summary>右へleanだけ傾ける回転(体の前向きの軸まわり)。</summary>
    public static Quaternion Tilt(float lean) => Quaternion.AngleAxis(-lean, Vector3.forward);

    public static Vector3 Lowered(Vector3 position, float height) =>
        new Vector3(position.x, position.y * height, position.z);
}
