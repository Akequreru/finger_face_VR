#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// PC1台で遊ぶときに、だるまと手の側の音を分ける。
/// Unityは音を聞く耳も出力先も1つなので、耳はだるまの頭に置いて銃声を3Dで鳴らし(既定の出力先=ゴーグル)、
/// 手の側には、ここで選んだスピーカーから一定の音量で鳴らす。
/// スピーカーを選んでいない間は分けずに、全員に同じ音を鳴らす。Oキーで選ぶ(選んだものは覚えておく)。
/// 通信対戦で端末が分かれたら要らなくなる。
/// </summary>
public class HandSpeaker : MonoBehaviour
{
    const string SaveKey = "HandSpeaker";

    static HandSpeaker instance;

    /// <summary>だるまと手の側の音を分けているか。分けている間、Unityの音はだるまだけに聞こえる。</summary>
    public static bool IsSplit => instance != null && instance.player != null && instance.ear != null;

    WaveOutPlayer player;
    string device; // 選んだスピーカーの名前。空なら分けない
    string message;
    float messageUntil;
    AudioListener ear; // だるまの耳
    AudioClip clip;
    short[] samples;   // 左右交互に並べた銃声
    short[] output;    // 設定の音量を掛けたもの
    int outputVolume = -1;

    /// <summary>まだなければ作る。</summary>
    public static void Ensure()
    {
        if (instance == null) instance = new GameObject("HandSpeaker").AddComponent<HandSpeaker>();
    }

    /// <summary>手の側のスピーカーに銃声を鳴らす。</summary>
    public static void PlayShot()
    {
        if (IsSplit) instance.Play();
    }

    void OnEnable()
    {
        instance = this;
        LoadClip();
        Open(PlayerPrefs.GetString(SaveKey, ""));
    }

    void OnDisable()
    {
        player?.Dispose();
        player = null;
        MoveEar();
    }

    void LoadClip()
    {
        clip = Resources.Load<AudioClip>("Sounds/gun_fire");
        float[] source = null;
        if (clip != null)
        {
            clip.LoadAudioData();
            source = new float[clip.samples * clip.channels];
            if (!clip.GetData(source, 0)) clip = null;
        }
        if (clip == null)
        {
            Debug.LogWarning("手の側のスピーカー用の銃声を読み込めません");
            return;
        }
        samples = new short[clip.samples * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            float value = source[i / 2 * clip.channels + (clip.channels > 1 ? i % 2 : 0)];
            samples[i] = (short)(Mathf.Clamp(value, -1f, 1f) * short.MaxValue);
        }
    }

    void Open(string name)
    {
        player?.Dispose();
        player = null;
        device = name;
        string state = name == "" ? "なし(全員に同じ音)" : name;
        if (name != "" && clip != null)
        {
            int index = WaveOutPlayer.DeviceNames().IndexOf(name);
            if (index < 0) state += "(見つからない)";
            else
            {
                try { player = new WaveOutPlayer(index, clip.frequency, samples.Length); }
                catch (InvalidOperationException e)
                {
                    state += "(開けない)";
                    Debug.LogWarning(e.Message);
                }
            }
        }
        MoveEar();
        message = $"手の側のスピーカー: {state}   Oで切り替え";
        messageUntil = Time.unscaledTime + 5f;
    }

    /// <summary>分けている間は、音を聞く耳をだるまの頭に移す。耳は同時に1つしか使えない。</summary>
    void MoveEar()
    {
        if (ear == null)
        {
            var aimer = FindAnyObjectByType<GazeAimer>();
            if (aimer == null) return;
            var head = aimer.head != null ? aimer.head.gameObject : aimer.gameObject;
            if (!head.TryGetComponent(out ear)) ear = head.AddComponent<AudioListener>();
        }
        bool split = player != null;
        bool hasOther = false;
        foreach (var other in FindObjectsByType<AudioListener>(FindObjectsInactive.Include))
        {
            if (other == ear) continue;
            other.enabled = !split;
            hasOther = true;
        }
        ear.enabled = split || !hasOther;
    }

    void Play()
    {
        if (outputVolume != Config.Volume.Percent)
        {
            outputVolume = Config.Volume.Percent;
            output = Array.ConvertAll(samples, value => (short)(value * outputVolume / 100));
        }
        player.Play(output);
    }

    void Update()
    {
        if (ear == null) MoveEar(); // だるまが後から出てきたとき
        if (player != null && player.Failed) Open(device); // 抜き差しした後など。次の音から鳴るように開き直す
        if (Keyboard.current != null && Keyboard.current.oKey.wasPressedThisFrame) Switch();
    }

    /// <summary>選んであるスピーカーの名前。</summary>
    public static string DeviceName
    {
        get
        {
            var name = PlayerPrefs.GetString(SaveKey, "");
            return name == "" ? "なし(全員に同じ音)" : name;
        }
    }

    /// <summary>次のスピーカーに切り替える。</summary>
    public static void Next()
    {
        Ensure();
        instance.Switch();
    }

    void Switch()
    {
        // なし → 1つ目 → 2つ目 → … → なし
        var names = WaveOutPlayer.DeviceNames();
        int next = (device == "" ? -1 : names.IndexOf(device)) + 1;
        Open(next < names.Count ? names[next] : "");
        PlayerPrefs.SetString(SaveKey, device);
        if (player != null) Play(); // どこから鳴るか分かるように試しに鳴らす
    }

    void OnGUI()
    {
        if (Time.unscaledTime > messageUntil) return;
        GUI.depth = -3;
        float line = Screen.height / 24f;
        var style = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.RoundToInt(line * 0.55f),
        };
        style.normal.textColor = Color.white;
        GUI.Box(new Rect(Screen.width * 0.25f, line, Screen.width * 0.5f, line), message, style);
    }
}
#else
/// <summary>Windows以外では出力先を分けられないので、全員に同じ音を鳴らす。</summary>
public static class HandSpeaker
{
    public static bool IsSplit => false;
    public static string DeviceName => null;
    public static void Next() { }
    public static void Ensure() { }
    public static void PlayShot() { }
}
#endif
