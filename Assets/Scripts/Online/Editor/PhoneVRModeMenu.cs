using UnityEditor;

/// <summary>エディタの再生を、スマホVRの画面確認用にする。メニュー: Tools/Online/Phone VR Mode(チェックが付いている間)</summary>
public static class PhoneVRModeMenu
{
    const string Path = "Tools/Online/Phone VR Mode";

    [MenuItem(Path)]
    static void Toggle() => EditorPrefs.SetBool(PhoneVR.EditorKey, !EditorPrefs.GetBool(PhoneVR.EditorKey));

    [MenuItem(Path, true)]
    static bool Check()
    {
        Menu.SetChecked(Path, EditorPrefs.GetBool(PhoneVR.EditorKey));
        return true;
    }
}
