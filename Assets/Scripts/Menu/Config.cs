using UnityEngine;

/// <summary>設定。100%がもとの値で、PCに保存される。</summary>
public static class Config
{
    public static readonly Setting Volume = new Setting("音量", "Config.Volume", 0, 100, 10);
    public static readonly Setting ReticleSize = new Setting("照準の大きさ", "Config.ReticleSize", 40, 200, 20);
    public static readonly Setting PanSpeed = new Setting("視点の回る速さ", "Config.PanSpeed", 40, 200, 20);
    public static readonly Setting AimAssist = new Setting("エイム補正", "Config.AimAssist", 0, 200, 50);

    public static readonly Setting[] All = { Volume, ReticleSize, PanSpeed, AimAssist };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Apply() => AudioListener.volume = Volume.Rate;

    public class Setting
    {
        public readonly string Label;
        readonly string key;
        readonly int min, max, step;

        public Setting(string label, string key, int min, int max, int step) =>
            (Label, this.key, this.min, this.max, this.step) = (label, key, min, max, step);

        public int Percent => Mathf.Clamp(PlayerPrefs.GetInt(key, 100), min, max);
        /// <summary>もとの値に掛ける数(100%なら1)。</summary>
        public float Rate => Percent / 100f;

        /// <summary>1段階変える。directionは1か-1。</summary>
        public void Change(int direction) => Set(Mathf.Clamp(Percent + direction * step, min, max));
        public void Reset() => Set(100);

        void Set(int percent)
        {
            PlayerPrefs.SetInt(key, percent);
            Apply();
        }
    }
}
