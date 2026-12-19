using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// 手の認識(Tools/hand_tracking)の、初回のセットアップ。メニュー: Tools/Hand Tracking/Setup
/// Pythonの仮想環境(.venv)を作って、必要なパッケージを入れる。.venvはgitに入らないので、
/// プロジェクトを取ってきた人は、最初に1回要る。再生したときに無ければ聞いて、終わったら自動で再生し直す。
/// </summary>
[InitializeOnLoad]
public static class HandTrackingSetup
{
    static Task<bool> task;
    static bool declined, playAfter;

    static bool Windows => Application.platform == RuntimePlatform.WindowsEditor;
    static string Folder => Path.GetFullPath("Tools/hand_tracking");

    static HandTrackingSetup() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.ExitingEditMode || declined) return;
        if (!File.Exists(Path.Combine(Folder, "hand_aim.py"))) return;
        if (task == null)
        {
            if (IsReady(Folder, Windows)) return;
            if (!EditorUtility.DisplayDialog("手の認識のセットアップ",
                    "手の認識(カメラ)に必要なPythonの環境がまだありません。\n今セットアップしますか?\n\n数分かかります。終わったら、自動で再生を始めます。",
                    "セットアップする", "手の認識なしで再生"))
            {
                declined = true; // Unityを開き直すか、スクリプトが再読み込みされるまで聞かない
                return;
            }
        }
        EditorApplication.isPlaying = false; // 終わってから再生し直す
        playAfter = true;
        Setup();
    }

    [MenuItem("Tools/Hand Tracking/Setup")]
    public static void Setup()
    {
        if (task != null)
        {
            Debug.Log("手の認識のセットアップは、実行中です");
            return;
        }
        string folder = Folder;
        bool windows = Windows;
        if (!File.Exists(Path.Combine(folder, "requirements.txt")))
        {
            Debug.LogError($"{folder} が見つかりません");
            return;
        }
        Debug.Log("手の認識のセットアップを始めます。数分かかります(Consoleに経過が出ます)");
        EditorApplication.LockReloadAssemblies(); // スクリプトの再読み込みで、途中で止まらないように
        task = Task.Run(() => Run(folder, windows));
        EditorApplication.update += WaitForEnd;
    }

    static void WaitForEnd()
    {
        if (!task.IsCompleted) return;
        EditorApplication.update -= WaitForEnd;
        EditorApplication.UnlockReloadAssemblies();
        bool ok = !task.IsFaulted && task.Result;
        if (task.IsFaulted) Debug.LogError($"手の認識のセットアップに失敗しました: {task.Exception.GetBaseException().Message}");
        task = null;
        bool play = playAfter;
        playAfter = false;
        if (!ok) return;
        Debug.Log("手の認識のセットアップが終わりました");
        if (play) EditorApplication.isPlaying = true;
    }

    static string PythonIn(string folder, bool windows) =>
        Path.Combine(folder, ".venv", windows ? "Scripts/python.exe" : "bin/python");

    /// <summary>仮想環境があり、パッケージまで入っているか(途中で失敗したものは、まだとみなす)。</summary>
    static bool IsReady(string folder, bool windows)
    {
        if (!File.Exists(PythonIn(folder, windows))) return false;
        var lib = Path.Combine(folder, ".venv", windows ? "Lib" : "lib");
        if (!Directory.Exists(lib)) return false;
        var roots = windows ? new[] { lib } : Directory.GetDirectories(lib, "python3*");
        return roots.Select(r => Path.Combine(r, "site-packages"))
            .Any(p => Directory.Exists(Path.Combine(p, "mediapipe")) && Directory.Exists(Path.Combine(p, "cv2")));
    }

    static bool Run(string folder, bool windows)
    {
        var python = PythonIn(folder, windows);
        if (!File.Exists(python))
        {
            var made = Candidates(windows).FirstOrDefault(c => Execute(c.command, c.args + "-m venv .venv", folder) == 0);
            if (made.command == null)
            {
                Debug.LogError("Python 3.11 が見つかりません。https://www.python.org/downloads/ から入れて、もう一度再生してください");
                return false;
            }
            Debug.Log($"仮想環境を作りました({made.command} {made.args})");
        }
        Debug.Log("パッケージを入れています(mediapipeなどは大きいので、時間がかかります)");
        if (Execute(python, "-m pip install -r requirements.txt", folder) == 0) return true;
        Debug.LogError("パッケージを入れられませんでした。すぐ上のログを見てください");
        return false;
    }

    /// <summary>使うPythonの候補。3.11を優先する。MacのUnityはターミナルのPATHを引き継がないので、よくある場所も見る。</summary>
    static IEnumerable<(string command, string args)> Candidates(bool windows)
    {
        foreach (var version in new[] { "3.11", "3.12" })
        {
            if (windows)
            {
                yield return ("py", $"-{version} ");
                continue;
            }
            yield return ($"python{version}", "");
            foreach (var bin in new[] { "/opt/homebrew/bin", "/usr/local/bin", $"/Library/Frameworks/Python.framework/Versions/{version}/bin" })
                if (File.Exists($"{bin}/python{version}")) yield return ($"{bin}/python{version}", "");
            var pyenv = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".pyenv/versions");
            if (!Directory.Exists(pyenv)) continue;
            foreach (var installed in Directory.GetDirectories(pyenv, version + ".*"))
                yield return (Path.Combine(installed, "bin/python3"), "");
        }
    }

    /// <summary>終了コードを返す。コマンドがなければ-1。失敗したときは出力をConsoleに出す。</summary>
    static int Execute(string command, string args, string folder)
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
            var error = process.StandardError.ReadToEndAsync(); // 片方ずつ読むと、もう片方が詰まって止まることがある
            string output = process.StandardOutput.ReadToEnd() + error.Result;
            process.WaitForExit();
            if (process.ExitCode != 0)
                Debug.LogWarning($"{command} {args}\n{(output.Length <= 1500 ? output : "..." + output.Substring(output.Length - 1500))}");
            return process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return -1;
        }
    }
}
