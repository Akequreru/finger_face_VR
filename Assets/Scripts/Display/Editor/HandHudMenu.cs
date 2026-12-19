using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 手側の画面のHUD(HandHud)を、エディタで調整する。
/// ・Tools/Display/手側HUDの設定: 設定のファイル(Assets/Resources/HandHudSettings.asset)を選ぶ。なければ作る。インスペクターで変える
/// ・Tools/Display/手側HUDの見本: 再生しなくても、見本の値でHUDを描く窓。設定を変えると、すぐ描き直す。見本の値も窓で動かせる
/// </summary>
public static class HandHudMenu
{
    const string AssetPath = "Assets/Resources/HandHudSettings.asset";

    [MenuItem("Tools/Display/手側HUDの設定")]
    public static void Select()
    {
        var settings = AssetDatabase.LoadAssetAtPath<HandHudSettings>(AssetPath);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<HandHudSettings>();
            settings.iconFront = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/HandHud/DarumaFront.jpeg");
            settings.iconBack = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/HandHud/DarumaBack.jpeg");
            AssetDatabase.CreateAsset(settings, AssetPath);
            AssetDatabase.SaveAssets();
            HandHudSettings.Forget();
        }
        Selection.activeObject = settings;
        EditorGUIUtility.PingObject(settings);
    }

    [MenuItem("Tools/Display/手側HUDの見本")]
    static void Preview() => EditorWindow.GetWindow<HandHudPreview>("手側HUDの見本");
}

/// <summary>手側のHUDを、見本の値で描く窓。画面の比率は16:9(2人プレイなら、その半分)。</summary>
public class HandHudPreview : EditorWindow
{
    bool facing = true, tired, split, hiding, fist = true, concealed;
    float watch = 0.6f, progress = 0.5f, stagger;
    DisplayVRLink.Sight sight = DisplayVRLink.Sight.Watched;
    static readonly string[] SightNames = { "端の赤: なし", "端の赤: 見られている(点滅)", "端の赤: 見えている(赤いまま)" };
    int ammo = 3, maxAmmo = 5, hp = 20, maxHp = 30, lives = 2, allies = 2, maxLives = 3;
    static readonly Color[] Colors = { new Color(0.2f, 0.45f, 0.9f), new Color(0.2f, 0.75f, 0.35f), new Color(0.95f, 0.45f, 0.7f), new Color(0.9f, 0.9f, 0.85f) };

    void OnGUI()
    {
        var settings = HandHudSettings.Current;
        if (Event.current.type == EventType.Layout) HandHud.Prepare(settings);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("設定を選ぶ", GUILayout.Width(100))) HandHudMenu.Select();
            split = GUILayout.Toggle(split, "2人プレイ(画面の半分)", GUILayout.Width(150));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            facing = GUILayout.Toggle(facing, "こちらを向く", GUILayout.Width(100));
            tired = GUILayout.Toggle(tired, "目が疲れた", GUILayout.Width(90));
            GUILayout.Label("視界", GUILayout.Width(30));
            watch = GUILayout.HorizontalSlider(watch, 0f, 1f, GUILayout.MinWidth(80));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            hp = Field("体力", hp, 0, maxHp);
            ammo = Field("弾", ammo, 0, maxAmmo);
            lives = Field("残機", lives, 0, maxLives);
            allies = Field("味方", allies, 0, 3);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            sight = (DisplayVRLink.Sight)EditorGUILayout.Popup((int)sight, SightNames, GUILayout.Width(200));
            hiding = GUILayout.Toggle(hiding, "グー", GUILayout.Width(50));
            GUILayout.Label(sight == DisplayVRLink.Sight.Seen ? "残り" : "猶予", GUILayout.Width(30));
            progress = GUILayout.HorizontalSlider(progress, 0f, 1f, GUILayout.MinWidth(80));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            fist = GUILayout.Toggle(fist, "グーのマーク", GUILayout.Width(100));
            concealed = GUILayout.Toggle(concealed, "隠れきり", GUILayout.Width(80));
            GUILayout.Label("動けない残り", GUILayout.Width(75));
            stagger = GUILayout.HorizontalSlider(stagger, 0f, 1f, GUILayout.MinWidth(80));
        }

        // 画面の見本。窓に収まる16:9
        var rest = GUILayoutUtility.GetRect(10f, 10000f, 10f, 10000f);
        float width = Mathf.Min(rest.width, rest.height * 16f / 9f), height = width * 9f / 16f;
        var screen = new Rect(rest.x + (rest.width - width) / 2f, rest.y + (rest.height - height) / 2f, width, height);
        EditorGUI.DrawRect(screen, new Color(0.35f, 0.45f, 0.35f));
        if (Event.current.type != EventType.Repaint) return;

        var area = split ? new Rect(screen.x, screen.y, screen.width / 2f, screen.height) : screen;
        GUI.BeginGroup(area);
        var me = new HandHud.Self
        {
            Sight = sight, Progress = progress, SeenLeft = progress, Hiding = hiding, NeedsHide = fist,
            Stagger = stagger, Concealed = concealed, Aim = new Vector2(0.62f, 0.45f),
        };
        HandHud.DrawEdge(area.size, me, settings);
        var daruma = new HandHud.Daruma { Facing = facing, Tired = tired, Watch = watch, Ammo = ammo, MaxAmmo = maxAmmo, Hp = hp, MaxHp = maxHp };
        HandHud.DrawDaruma(area.size, daruma, settings);
        var self = new HandHud.Member { Label = "P1", Color = Colors[0], Lives = lives, MaxLives = maxLives };
        var others = new List<HandHud.Member>();
        for (int i = 0; i < allies; i++)
            others.Add(new HandHud.Member { Label = $"P{i + 2}", Color = Colors[i + 1], Lives = i == 1 ? 0 : maxLives - i, MaxLives = maxLives });
        HandHud.DrawLives(area.size, others, self, settings, me);
        HandHud.DrawFist(area.size, me, settings);
        HandHud.DrawStagger(area.size, me, settings);
        HandAimDebugView.DrawReticle(area.size, me.Aim.Value, stagger > 0f ? settings.staggerReticle : (Color?)null);
        // 右上の照準合わせ(試合中と同じ位置。2秒狙う途中の見本)
        float h = area.height;
        HandHud.Button(new Rect(area.width - h * 0.215f, h * 0.015f, h * 0.2f, h * 0.05f),
            $"照準合わせ <size={Mathf.RoundToInt(h * 0.016f)}>1</size>", true, 0.4f, h * 0.022f, settings);
        GUI.EndGroup();
        // 左上のメニュー(画面全体の左上)
        HandHud.Button(new Rect(screen.x + screen.width * 0.008f, screen.y + screen.height * 0.015f, screen.width * 0.11f, screen.height * 0.05f),
            $"メニュー <size={Mathf.RoundToInt(screen.height * 0.016f)}>Tab</size>", false, 0f, screen.height * 0.022f, settings);
        if (split) EditorGUI.DrawRect(new Rect(screen.center.x - 1f, screen.y, 2f, screen.height), Color.white);
    }

    static int Field(string label, int value, int min, int max)
    {
        GUILayout.Label(label, GUILayout.Width(30));
        return Mathf.Clamp(EditorGUILayout.IntField(value, GUILayout.Width(36)), min, max);
    }

    // 設定を変えたら描き直す(HandHudSettings.OnValidateがすべての窓を描き直す)
    void OnInspectorUpdate() => Repaint();

    // 点滅を見せるため、なめらかに描き直す
    void Update()
    {
        if (sight == DisplayVRLink.Sight.Watched || fist) Repaint();
    }
}
