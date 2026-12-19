using UnityEditor;
using UnityEngine;

/// <summary>メニュー Tools/VR/HUDの色: だるまの視界の色をまとめたファイルを選ぶ。インスペクターで色を変えられる。</summary>
public static class VRHudColorsMenu
{
    const string AssetPath = "Assets/Resources/VRHudColors.asset";

    [MenuItem("Tools/VR/HUDの色")]
    static void Select()
    {
        var colors = AssetDatabase.LoadAssetAtPath<VRHudColors>(AssetPath);
        if (colors == null)
        {
            colors = ScriptableObject.CreateInstance<VRHudColors>();
            AssetDatabase.CreateAsset(colors, AssetPath);
        }
        Selection.activeObject = colors;
        EditorGUIUtility.PingObject(colors);
    }
}
