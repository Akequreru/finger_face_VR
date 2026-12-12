using UnityEngine;

/// <summary>銃の音を鳴らすスピーカーを作る。音の素材はAssets/Resources/Sounds/に置く。</summary>
public static class GunSound
{
    /// <summary>ownerに、nameの音を鳴らすAudioSourceを足す。どこにいても同じ大きさで聞こえる。</summary>
    public static AudioSource AddSource(GameObject owner, string name)
    {
        var source = owner.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.clip = Resources.Load<AudioClip>("Sounds/" + name);
        if (source.clip == null) Debug.LogWarning($"音が見つかりません: Resources/Sounds/{name}");
        return source;
    }
}
