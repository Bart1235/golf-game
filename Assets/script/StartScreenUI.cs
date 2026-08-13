using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using System.Threading.Tasks;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using Unity.Networking.Transport.Relay;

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

    async void Start()
    {
        if (hostButton != null) hostButton.interactable = false;
        if (joinButton != null) joinButton.interactable = false;

        SetStatus("Initializing Cloud Services...");
        await InitializeUnityServices();

        hostButton.onClick.AddListener(OnHostClicked);
        joinButton.onClick.AddListener(OnJoinClicked);

        if (ipInputField != null) ipInputField.text = "";
    }

    private async Task InitializeUnityServices()
    {
        try
        {
            await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
            if (hostButton != null) hostButton.interactable = true;
            if (joinButton != null) joinButton.interactable = true;
            SetStatus("Cloud Services Ready!");
        }
        catch (System.Exception e)
        {
            SetStatus($"Init Failed: {e.Message}");
            Debug.LogError(e);
        }
    }

    private async void OnHostClicked()
    {
        SetStatus("Creating Room...");
        hostButton.interactable = false;
        joinButton.interactable = false;

        try
        {
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(3);
            string joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

            RelayServerData relayServerData = new RelayServerData(allocation, "dtls");
            NetworkManager.Singleton.GetComponent<UnityTransport>().SetRelayServerData(relayServerData);

            bool success = NetworkManager.Singleton.StartHost();
            if (success)
            {
                StartSwingDetector();
                GUIUtility.systemCopyBuffer = joinCode; // 自動複製邀請碼

                // 隱藏開始畫面，並通知 GameManager 開啟大廳介面
                HideStartScreen();
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.OpenLobby(joinCode);
                }
            }
            else
            {
                SetStatus("Host Start Failed.");
                hostButton.interactable = true;
                joinButton.interactable = true;
            }
        }
        catch (RelayServiceException e)
        {
            SetStatus($"Relay Error: {e.Message}");
            hostButton.interactable = true;
            joinButton.interactable = true;
        }
    }

    private async void OnJoinClicked()
    {
        string joinCode = ipInputField != null ? ipInputField.text.Trim() : "";
        if (string.IsNullOrEmpty(joinCode))
        {
            SetStatus("Please enter a Join Code!");
            return;
        }

        SetStatus($"Joining Room {joinCode}...");
        hostButton.interactable = false;
        joinButton.interactable = false;

        try
        {
            JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(joinCode);
            RelayServerData relayServerData = new RelayServerData(joinAllocation, "dtls");
            NetworkManager.Singleton.GetComponent<UnityTransport>().SetRelayServerData(relayServerData);

            bool success = NetworkManager.Singleton.StartClient();
            if (success)
            {
                StartSwingDetector();
                HideStartScreen();
                // Client 端的大廳開啟會由 GameManager 透過網路同步處理
            }
            else
            {
                SetStatus("Connection Failed. Check Code.");
                hostButton.interactable = true;
                joinButton.interactable = true;
            }
        }
        catch (RelayServiceException e)
        {
            SetStatus($"Join Failed: {e.Message}");
            hostButton.interactable = true;
            joinButton.interactable = true;
        }
    }

    public void ShowStartScreen()
    {
        if (startScreenPanel != null) startScreenPanel.SetActive(true);
        if (hostButton != null) hostButton.interactable = true;
        if (joinButton != null) joinButton.interactable = true;
        SetStatus("Cloud Services Ready!");
    }

    private void HideStartScreen()
    {
        if (startScreenPanel != null) startScreenPanel.SetActive(false);
    }

    private void StartSwingDetector()
    {
        if (!autoStartSwingDetector) return;
        if (swingDetectorProcess != null && !swingDetectorProcess.HasExited) return;
        string detectorPath = System.IO.Path.Combine(Application.streamingAssetsPath, "SwingDetector", "SwingDetector.exe");
        if (!System.IO.File.Exists(detectorPath)) return;
        try
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo { FileName = detectorPath, WorkingDirectory = System.IO.Path.GetDirectoryName(detectorPath), UseShellExecute = true };
            swingDetectorProcess = System.Diagnostics.Process.Start(startInfo);
        }
        catch (System.Exception) { }
    }

    private void OnApplicationQuit()
    {
        if (swingDetectorProcess == null || swingDetectorProcess.HasExited) return;
        try { swingDetectorProcess.Kill(); } catch (System.Exception) { }
    }

    private void SetStatus(string message)
    {
        if (statusText != null) statusText.text = message;
    }
}
