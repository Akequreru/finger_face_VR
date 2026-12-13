using UnityEngine;

/// <summary>銃の音を鳴らすスピーカーを作る。音の素材はAssets/Resources/Sounds/に置く。</summary>
public static class GunSound
{
    const float Volume3D = 0.6f; // 3Dで鳴らすとき(だるまに聞こえる音)の大きさ。1が元の音

    /// <summary>ownerに、nameの音を鳴らすAudioSourceを足す。初めは、どこにいても同じ大きさで聞こえる。</summary>
    public static AudioSource AddSource(GameObject owner, string name)
    {
        var source = owner.AddComponent<AudioSource>();
        source.playOnAwake = false;
        // 3Dにしたときの聞こえ方。10mまでは最大で、50mで2割になる
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 10f;
        source.maxDistance = 200f;
        source.spread = 60f;      // 真横の音でも、反対の耳に少し聞こえるようにする
        source.dopplerLevel = 0f;
        Set3D(source, false);
        source.clip = Resources.Load<AudioClip>("Sounds/" + name);
        if (source.clip != null) source.clip.LoadAudioData(); // 最初の1発で読み込んで引っかからないように
        else Debug.LogWarning($"音が見つかりません: Resources/Sounds/{name}");
        return source;
    }

    /// <summary>trueなら、ownerの位置から聞こえる(距離で大きさが変わり、左右の方向が付く)。</summary>
    public static void Set3D(AudioSource source, bool on)
    {
        source.spatialBlend = on ? 1f : 0f;
        source.volume = on ? Volume3D : 1f;
    }
}
