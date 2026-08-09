using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

public class StartScreenUI : MonoBehaviour
{
    [Header("UI 元件參照")]
    public GameObject startScreenPanel;
    public TMP_InputField ipInputField;
    public Button hostButton;
    public Button joinButton;
    public TMP_Text statusText;

    [Header("Swing Detector")]
    [SerializeField] private bool autoStartSwingDetector = true;

    private System.Diagnostics.Process swingDetectorProcess;

    void Start()
    {
        hostButton.onClick.AddListener(OnHostClicked);
        joinButton.onClick.AddListener(OnJoinClicked);

        // 預設顯示本機測試用 IP
        if (ipInputField != null)
        {
            ipInputField.text = "127.0.0.1";
        }
    }

    private void OnHostClicked()
    {
        SetStatus("正在啟動主機...");

        bool success = NetworkManager.Singleton.StartHost();

        if (success)
        {
            StartSwingDetector();
            HideStartScreen();
        }
        else
        {
            SetStatus("啟動主機失敗，請檢查 Console。");
        }
    }

    private void OnJoinClicked()
    {
        string ip = ipInputField != null ? ipInputField.text.Trim() : "127.0.0.1";

        if (string.IsNullOrEmpty(ip))
        {
            SetStatus("請輸入有效的 IP 位址。");
            return;
        }

        // 設定連線目標 IP
        var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
        if (transport != null)
        {
            transport.ConnectionData.Address = ip;
        }

        SetStatus($"正在連線到 {ip} ...");

        bool success = NetworkManager.Singleton.StartClient();

        if (success)
        {
            HideStartScreen();
        }
        else
        {
            SetStatus("連線失敗，請確認 IP 或主機是否已啟動。");
        }
    }

    private void HideStartScreen()
    {
        if (startScreenPanel != null)
        {
            startScreenPanel.SetActive(false);
        }
    }

    private void StartSwingDetector()
    {
        if (!autoStartSwingDetector)
        {
            return;
        }

        if (swingDetectorProcess != null && !swingDetectorProcess.HasExited)
        {
            return;
        }

        string detectorPath =
            System.IO.Path.Combine(
                Application.streamingAssetsPath,
                "SwingDetector",
                "SwingDetector.exe"
            );

        if (!System.IO.File.Exists(detectorPath))
        {
            Debug.LogError(
                $"[Swing Detector] Cannot find SwingDetector.exe: {detectorPath}"
            );
            return;
        }

        try
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = detectorPath,
                WorkingDirectory = System.IO.Path.GetDirectoryName(detectorPath),
                UseShellExecute = true
            };

            swingDetectorProcess =
                System.Diagnostics.Process.Start(startInfo);

            Debug.Log("[Swing Detector] Started automatically.");
        }
        catch (System.Exception exception)
        {
            Debug.LogError(
                $"[Swing Detector] Unable to start detector: {exception.Message}"
            );
        }
    }

    private void OnApplicationQuit()
    {
        if (swingDetectorProcess == null || swingDetectorProcess.HasExited)
        {
            return;
        }

        try
        {
            swingDetectorProcess.Kill();
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning(
                $"[Swing Detector] Unable to close detector: {exception.Message}"
            );
        }
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }

        Debug.Log($"[開始畫面] {message}");
    }
}
