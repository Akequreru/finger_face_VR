using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using Debug = UnityEngine.Debug;

/// <summary>
/// 手の認識(Tools/hand_tracking)の、初回のセットアップ。メニュー: Tools/Hand Tracking/Setup
/// Pythonの仮想環境(.venv)を作って、必要なパッケージを入れる。.venvはgitに入らないので、
/// プロジェクトを取ってきた人は、最初に1回やる。数分かかる。
/// </summary>
[InitializeOnLoad]
public static class HandTrackingSetup
{
    static bool running, asked;

    static HandTrackingSetup() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

    /// <summary>再生を始めるとき、まだセットアップされていなければ、やるか聞く(1回のエディター起動につき1回)。</summary>
    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.ExitingEditMode || asked || running) return;
        var folder = Path.GetFullPath("Tools/hand_tracking");
        bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        if (!File.Exists(Path.Combine(folder, "hand_aim.py"))) return;
        if (File.Exists(Path.Combine(folder, ".venv", windows ? "Scripts/python.exe" : "bin/python"))) return;
        asked = true;
        if (EditorUtility.DisplayDialog("手の認識のセットアップ",
                "手の認識(カメラ)に必要なPythonの環境がまだありません。\n今セットアップしますか?(数分かかります。今回の再生では、手の認識は動きません)",
                "セットアップする", "あとで"))
            Setup();
    }

    [MenuItem("Tools/Hand Tracking/Setup")]
    public static void Setup()
    {
        if (running)
        {
            Debug.Log("手の認識のセットアップは、実行中です");
            return;
        }
        var folder = Path.GetFullPath("Tools/hand_tracking");
        if (!File.Exists(Path.Combine(folder, "requirements.txt")))
        {
            Debug.LogError($"{folder} が見つかりません");
            return;
        }
        running = true;
        Debug.Log("手の認識のセットアップを始めます。数分かかります(Console に経過が出ます)");
        Task.Run(() =>
        {
            try { Run(folder); }
            catch (Exception e) { Debug.LogError($"手の認識のセットアップに失敗しました: {e.Message}"); }
            finally { running = false; }
        });
    }

    static void Run(string folder)
    {
        bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        var venv = Path.Combine(folder, ".venv");
        var python = Path.Combine(venv, windows ? "Scripts/python.exe" : "bin/python");

        if (!File.Exists(python))
        {
            // 3.11を優先する(mediapipeが対応している版)。なければ、あるものを順に試す
            var candidates = windows
                ? new[] { ("py", "-3.11 -m venv .venv"), ("py", "-3.12 -m venv .venv"), ("python", "-m venv .venv") }
                : new[] { ("python3.11", "-m venv .venv"), ("python3.12", "-m venv .venv"), ("python3", "-m venv .venv") };
            bool made = false;
            foreach (var (command, args) in candidates)
            {
                if (Execute(command, args, folder, quiet: true) == 0)
                {
                    made = true;
                    Debug.Log($"仮想環境を作りました({command})");
                    break;
                }
            }
            if (!made)
            {
                Debug.LogError("Pythonが見つかりません。Python 3.11 を入れてから、もう一度実行してください(https://www.python.org/)");
                return;
            }
        }

        Debug.Log("パッケージを入れています(mediapipe などは大きいので、時間がかかります)");
        if (Execute(python, "-m pip install --upgrade pip", folder, quiet: true) != 0) Debug.LogWarning("pipの更新に失敗しました(続けます)");
        if (Execute(python, "-m pip install -r requirements.txt", folder, quiet: false) != 0)
        {
            Debug.LogError("パッケージを入れられませんでした。Console の上のエラーを見てください(Pythonの版が新しすぎる場合は 3.11 を入れてください)");
            return;
        }
        Debug.Log("手の認識のセットアップが終わりました。再生すると、自動で起動します(初回は、モデルのダウンロードがあります)");
    }

    static int Execute(string command, string args, string folder, bool quiet)
    {
        var info = new ProcessStartInfo(command, args)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        try
        {
            using var process = Process.Start(info);
            string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (!quiet || process.ExitCode != 0) Debug.Log($"{command} {args}\n{Tail(output)}");
            return process.ExitCode;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is IOException)
        {
            return -1; // そのコマンドがない
        }
    }

    static string Tail(string text) => text.Length <= 1500 ? text : "..." + text.Substring(text.Length - 1500);
}
