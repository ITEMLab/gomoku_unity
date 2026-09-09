using UnityEngine;

/// <summary>
/// Transient experiment logging state shown only after a session-start attempt.
/// A compact green strip confirms participant/session/run type; any missing or
/// unhealthy logger becomes a large red DO NOT START warning.
/// </summary>
public sealed class ExperimentLoggingHealthBanner : MonoBehaviour
{
    private bool visible;
    private bool healthy;
    private string message = string.Empty;
    private string lastConsoleMessage = string.Empty;
    private GUIStyle labelStyle;
    private float nextHealthEvaluationTime;
    private float visibleUntil;

    private bool loggingFeatureEnabled;
    private bool sessionInitialized;
    private GomokuExperimentLogger logger;
    private string experimentId;
    private string participantId;
    private int sessionNo;
    private string runType;

    public void ShowForSeconds(
        bool loggingFeatureEnabled,
        bool sessionInitialized,
        GomokuExperimentLogger logger,
        string experimentId,
        string participantId,
        int sessionNo,
        string runType,
        float durationSeconds = 3f)
    {
        this.loggingFeatureEnabled = loggingFeatureEnabled;
        this.sessionInitialized = sessionInitialized;
        this.logger = logger;
        this.experimentId = experimentId;
        this.participantId = participantId;
        this.sessionNo = sessionNo;
        this.runType = runType;

        visible = true;
        visibleUntil = Time.unscaledTime + Mathf.Max(0.1f, durationSeconds);
        nextHealthEvaluationTime = 0f;
        lastConsoleMessage = string.Empty;
        EvaluateState();
    }

    private void Update()
    {
        if (!visible)
            return;

        if (Time.unscaledTime >= visibleUntil)
        {
            visible = false;
            return;
        }

        if (Time.unscaledTime >= nextHealthEvaluationTime)
            EvaluateState();
    }

    private void EvaluateState()
    {
        nextHealthEvaluationTime = Time.unscaledTime + 0.25f;

        string detail = "logger component is missing";
        bool loggerHealthy = logger != null && logger.TryGetHealth(out detail);

        healthy = loggingFeatureEnabled && sessionInitialized && loggerHealthy;
        string identity = (string.IsNullOrWhiteSpace(experimentId) ? "Exp?" : experimentId) +
                          " | participant " + (string.IsNullOrWhiteSpace(participantId) ? "?" : participantId) +
                          " | S" + Mathf.Max(0, sessionNo) +
                          " | " + (string.IsNullOrWhiteSpace(runType) ? "UNKNOWN RUN" : runType.ToUpperInvariant());

        if (healthy)
        {
            message = "LOGGING OK | " + identity + " | " + detail;
        }
        else
        {
            if (!loggingFeatureEnabled)
                detail = "experimentLoggingEnabled is OFF";
            else if (!sessionInitialized)
                detail = "session logger was not started; complete the participant/session setup";

            message = "LOGGING NOT ACTIVE - DO NOT START / STOP THE SESSION\n" + identity + " | " + detail;
        }

        if (message == lastConsoleMessage)
            return;

        if (healthy)
            Debug.Log("[Gomoku][LoggingHealth] " + message);
        else
            Debug.LogError("[Gomoku][LoggingHealth] " + message.Replace('\n', ' '));
        lastConsoleMessage = message;
    }

    private void OnGUI()
    {
        if (!visible)
            return;

        if (labelStyle == null)
        {
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                wordWrap = true,
                richText = false
            };
        }

        GUI.depth = -10000;
        float height = healthy ? 38f : 82f;
        Rect area = new Rect(0f, 0f, Screen.width, height);
        Color previousColor = GUI.color;

        GUI.color = healthy
            ? new Color(0.02f, 0.42f, 0.12f, 0.94f)
            : new Color(0.78f, 0.02f, 0.02f, 0.97f);
        GUI.DrawTexture(area, Texture2D.whiteTexture);

        GUI.color = Color.white;
        labelStyle.fontSize = healthy ? 17 : 22;
        GUI.Label(new Rect(12f, 0f, Mathf.Max(0f, Screen.width - 24f), height), message, labelStyle);
        GUI.color = previousColor;
    }
}
