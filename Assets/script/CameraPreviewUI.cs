using System.Collections;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.Networking;
using UnityEngine.UI;

public class CameraPreviewUI : MonoBehaviour
{
    public static CameraPreviewUI Instance { get; private set; }

    [Header("Preview Source")]
    [SerializeField] private RawImage previewImage;
    [SerializeField] private string previewUrl = "http://127.0.0.1:5054/frame.jpg";
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.12f;

    private Coroutine refreshCoroutine;
    private bool isPreviewVisible;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (previewImage == null) previewImage = GetComponent<RawImage>();
        if (previewImage != null) previewImage.enabled = false;
    }

    private void OnDestroy()
    {
        if (refreshCoroutine != null) StopCoroutine(refreshCoroutine);
        ClearPreviewTexture();
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (isPreviewVisible && !CanShowPreview()) SetPreviewVisible(false);
    }

    private bool CanShowPreview()
    {
        return NetworkManager.Singleton != null &&
               NetworkManager.Singleton.IsConnectedClient &&
               GameManager.Instance != null && GameManager.Instance.IsSpawned &&
               !GameManager.Instance.IsInLobbyView &&
               GameManager.Instance.currentGameState.Value == GameManager.GameState.Playing &&
               GameManager.Instance.currentTurnPlayerId.Value == NetworkManager.Singleton.LocalClientId;
    }

    public void SetPreviewVisible(bool visible)
    {
        visible = visible && CanShowPreview();
        if (isPreviewVisible == visible) return;

        isPreviewVisible = visible;
        if (previewImage != null) previewImage.enabled = visible;

        if (visible)
        {
            refreshCoroutine = StartCoroutine(RefreshPreview());
        }
        else
        {
            if (refreshCoroutine != null) StopCoroutine(refreshCoroutine);
            refreshCoroutine = null;
            ClearPreviewTexture();
        }
    }

    private IEnumerator RefreshPreview()
    {
        while (isPreviewVisible)
        {
            using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(previewUrl, true))
            {
                yield return request.SendWebRequest();

                if (request.result == UnityWebRequest.Result.Success && previewImage != null)
                {
                    Texture previousTexture = previewImage.texture;
                    previewImage.texture = DownloadHandlerTexture.GetContent(request);
                    if (previousTexture != null) Destroy(previousTexture);
                }
            }

            yield return new WaitForSecondsRealtime(refreshInterval);
        }
    }

    private void ClearPreviewTexture()
    {
        if (previewImage == null || previewImage.texture == null) return;

        Destroy(previewImage.texture);
        previewImage.texture = null;
    }
}
