using TMPro;
using UnityEngine;

public class SwingStatusUI : MonoBehaviour
{
    public static SwingStatusUI Instance { get; private set; }

    [Header("Text References")]
    [SerializeField] private TMP_Text stateText;
    [SerializeField] private TMP_Text targetText;
    [SerializeField] private TMP_Text lastShotText;

    [Header("State Colors")]
    [SerializeField] private Color readyColor = new Color(0.35f, 1f, 0.55f);
    [SerializeField] private Color warningColor = new Color(1f, 0.70f, 0.20f);
    [SerializeField] private Color errorColor = new Color(1f, 0.35f, 0.35f);
    [SerializeField] private Color inactiveColor = new Color(0.70f, 0.70f, 0.70f);

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        SetTextsVisible(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!IsGamePlaying()) SetTextsVisible(false);
    }

    public void ShowStatus(string state, string message, int targetId, float power, float angle)
    {
        if (!IsGamePlaying())
        {
            SetTextsVisible(false);
            return;
        }

        SetTextsVisible(true);
        string displayMessage = string.IsNullOrWhiteSpace(message) ? state : message;

        if (stateText != null)
        {
            stateText.text = $"SENSOR: {displayMessage}";
            stateText.color = GetStatusColor(state);
        }

        if (targetText != null)
        {
            targetText.text = $"Target: Player {targetId + 1}";
        }

        if (lastShotText != null)
        {
            lastShotText.text = power > 0f
                ? $"Last Power: {power:0}   Angle: {angle:0} deg"
                : "Last Power: --   Angle: --";
        }
    }

    private void SetTextsVisible(bool visible)
    {
        if (stateText != null) stateText.gameObject.SetActive(visible);
        if (targetText != null) targetText.gameObject.SetActive(visible);
    }

    private bool IsGamePlaying()
    {
        return GameManager.Instance != null &&
               GameManager.Instance.currentGameState.Value == GameManager.GameState.Playing;
    }

    private Color GetStatusColor(string state)
    {
        switch (state)
        {
            case "READY":
                return readyColor;
            case "STEP_BACK":
            case "NO_POSE":
                return errorColor;
            case "SLEEPING":
                return inactiveColor;
            default:
                return warningColor;
        }
    }
}
