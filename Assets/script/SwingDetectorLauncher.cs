using System.Diagnostics;
using System.IO;
using UnityEngine;

public class SwingDetectorLauncher : MonoBehaviour
{
    // 編輯器內使用:你打包好的 swing_detector 資料夾(桌面那份)
    [SerializeField] string editorExePath = @"C:\Users\USER\Desktop\swing_detector\swing_detector.exe";

    Process proc;

    void Start()
    {
        UnityEngine.Debug.Log("[Launcher] Start 被呼叫了");
        string exe;
#if UNITY_EDITOR
        exe = editorExePath;
#else
        exe = Path.GetFullPath(Path.Combine(
            Application.dataPath, "..", "swing_detector", "swing_detector.exe"));
#endif
        if (!File.Exists(exe))
        {
            UnityEngine.Debug.LogError("找不到 " + exe);
            return;
        }

        // 清掉上次沒關乾淨的舊行程,避免佔住 port
        foreach (var old in Process.GetProcessesByName("swing_detector"))
        {
            try { old.Kill(); } catch { }
        }

        proc = Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = Path.GetDirectoryName(exe),
            UseShellExecute = false,
            CreateNoWindow = false   // false = 會跳出 console 視窗,看得到 py 的輸出
        });
    }

    void OnApplicationQuit() { Stop(); }
    void OnDestroy() { Stop(); }

    void Stop()
    {
        try { if (proc != null && !proc.HasExited) proc.Kill(); } catch { }
    }
}