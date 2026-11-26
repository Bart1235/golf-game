using UnityEngine;
using UnityEngine.UI;

public class EscMenu : MonoBehaviour
{
    [SerializeField] Button leaveButton;        // LobbyPanel > LeaveButton(沿用原本離開房間邏輯)
    [SerializeField] GameObject menuPanel;      // LeaveConfirmPanel
    [SerializeField] Button leaveRoomButton;
    [SerializeField] Button quitGameButton;
    [SerializeField] Button cancelButton;

    void Awake()
    {
        leaveRoomButton.onClick.AddListener(OnLeaveRoom);
        quitGameButton.onClick.AddListener(OnQuitGame);
        cancelButton.onClick.AddListener(Close);
        menuPanel.SetActive(false);
    }

    void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;

        if (menuPanel.activeSelf) Close();
        else menuPanel.SetActive(true);
    }

    void OnLeaveRoom()
    {
        Close();
        if (leaveButton != null && leaveButton.gameObject.activeInHierarchy)
            leaveButton.onClick.Invoke();
    }

    void OnQuitGame()
    {
        // 這裡之後可以先呼叫離開房間/關閉連線,再退出
        if (leaveButton != null && leaveButton.gameObject.activeInHierarchy)
            leaveButton.onClick.Invoke();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void Close() => menuPanel.SetActive(false);
}