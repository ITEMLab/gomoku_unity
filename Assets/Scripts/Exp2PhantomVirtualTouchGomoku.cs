using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System.Collections;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class Exp2PhantomVirtualTouchToGomoku : MonoBehaviour
{
    private enum CalibrationCorner
    {
        BottomLeft = 0,
        BottomRight = 1,
        TopRight = 2,
        TopLeft = 3
    }

    private struct XaiForceState
    {
        public Vector3 anchorWorld;
        public float magnitude;
        public float referenceMagnitude;
        public Vector2 fieldCenterCell;
        public float fieldRadiusCells;
        public Color fieldColor;
        public Color vectorColor;
        public Vector2 vectorStartCell;
        public Vector2 vectorEndCell;
    }

    [Header("Haptic Stylus")]
    public Transform stylusTip;
    public HapticPlugin hapticPlugin;
    public bool useHapticButton = true;
    public int hapticButtonIndex = 0;
    public bool stylusLowerButtonTouchEnabled = false;
    public int stylusLowerButtonIndex = 1;
    public bool hideHapticVisuals = true;

    [Header("Gomoku Board")]
    public UnityGomokuBoard unityBoard;

    [Header("Keyboard Fallback")]
    public KeyCode baselineModeKey = KeyCode.Alpha0;
    public KeyCode remoteModeKey = KeyCode.Alpha1;
    public KeyCode asymmetricBimanualModeKey = KeyCode.Alpha2;
    public KeyCode virtualTouchKey = KeyCode.T;
    public KeyCode shadowToggleKey = KeyCode.S;
    public KeyCode resetCalibrationKey = KeyCode.R;
    public KeyCode resetCalibrationAltKey = KeyCode.Backspace;
    public KeyCode newGameKey = KeyCode.N;

    [Header("Calibration")]
    public bool autoStartCalibration = true;
    public float markerSize = 0.02f;
    public bool showCalibrationMarkers = false;

    [Header("Debug")]
    public bool showDebugUI = true;
    public bool showStatusText = true;
    public bool logStatusToConsole = false;
    public float consoleStatusLogInterval = 2f;
    public Text statusText;
    public Button popupNewGameButton;

    [Header("Tip Offset Calibration (Developer Only)")]
    public bool enableTipOffsetCorrection = true;
    public KeyCode tipCalibrationKey = KeyCode.F9;
    public KeyCode tipResidualCheckKey = KeyCode.F10;
    public TipOffsetCalibrationRuntime tipCalibrationRuntime;

    [Header("Experiment Logging")]
    public bool experimentLoggingEnabled = true;
    public bool promptExperimentSessionOnStart = true;
    public GomokuExperimentLogger experimentLogger;
    public string experimentParticipantId = "000";
    public int experimentSessionNo = 1;
    public string experimentId = "Exp2";
    public string experimentOrderPos = string.Empty;
    public int experimentRandomSeed;
    public string experimentLogDirectory = @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data";
    public int hapticStreamHz = 100;

    [Header("Screen Controls")]
    public bool showScreenControlButtons = false;
    public RectTransform controlButtonsPanel;

    [Header("Stylus Shadow")]
    public bool stylusShadowVisible = true;
    public Color stylusShadowColor = new Color(0.45f, 0.45f, 0.45f, 0.55f);
    public float stylusShadowSize = 42f;

    [Header("AI Server")]
    public string aiServerUrl = "http://127.0.0.1:5000";
    public float aiStatusCheckInterval = 2f;
    public string calibrationPrefsKey = "PhantomTouchGomokuCalibration";
    private const string TipCorrectedBoardCalibrationSuffix = ".TipOffsetV1";
    private const string SharedCalibrationSavedAtSuffix = ".savedAtUtc";

    [Header("Input Safety")]
    public bool enableScreenTouchInput = true;
    public float startupInputDelay = 1.0f;
    public float touchDebounceSeconds = 0.45f;
    public float undoDebounceSeconds = 0.30f;
    public bool usePressPositionStabilization = true;
    public float pressSampleWindowSeconds = 0.22f;
    public int pressMinimumSamples = 3;
    public float pressOutlierDistance = 0.006f;
    public bool allowMouseFingerFallback = true;
    public Color humanFingerIntentColor = new Color(1f, 0.72f, 0.16f, 0.72f);
    public float humanFingerIntentMarkerSize = 74f;

    [Header("AI Assist Mode")]
    public float assistSnapDistance = 0.012f;
    public float assistSpringMagnitude = 0.008f;

    [Header("Remote Control Mode")]
    public float remoteSpringMagnitude = 0.035f;
    public bool remoteDirectPull = false;
    public float remoteAnchorSpeed = 0.18f;
    public float remoteBrakeDistance = 0.018f;
    public float remoteMinSpringMultiplier = 0.9f;
    public float remoteMinAnchorSpeedMultiplier = 0.8f;
    public float remoteLeadDistance = 0.012f;
    public float remoteLeadStopDistance = 0.008f;
    [Tooltip("Keeps the remote-control spring anchor slightly below the calibrated board surface so the stylus reliably descends along the board normal.")]
    [Range(0f, 0.015f)] public float remoteSurfacePressDepth = 0.006f;
    public float remotePlaceDistance = 0.006f;
    public float remoteAnchorArrivalDistance = 0.002f;
    public float remoteStableSeconds = 0.65f;
    public float remoteMaxMoveSeconds = 8.0f;
    public bool lockRemoteStylusVisualRotation = true;
    public Vector3 remoteStylusEulerAngles = new Vector3(0f, 0f, 0f);

    [Header("Shared XAI Mode")]
    public float xaiGuideBaseForce = 0.004f;
    public float xaiGuideMaxForce = 0.018f;
    public float xaiGuideRangeCells = 3.0f;
    public float xaiGuideStopCells = 0.3f;
    public float xaiGuideSmoothingSeconds = 0.18f;
    public float xaiAiMarkerSize = 74f;
    public float xaiUserMarkerSize = 74f;
    public int xaiMarkerStatsFontSize = 16;
    public Color xaiAiColor = new Color(0.1f, 0.5f, 1f, 0.75f);
    public Color xaiUserIntentColor = new Color(1f, 0.72f, 0.16f, 0.72f);
    public float xaiBlockMaxForce = 0.032f;
    public float xaiBlockRangeCells = 1.8f;
    public float xaiBlockAnchorLeadCells = 1.5f;
    public float xaiConfidenceMinForceMultiplier = 0.45f;
    public float xaiConfidenceMaxForceMultiplier = 1f;
    public float xaiAttractMaxForce = 0.032f;
    public float xaiAttractMinForce = 0f;
    public float xaiAttractRangeCells = 8.0f;
    public float xaiAttractCaptureCells = 8.0f;
    public float xaiAttractNonlinearGain = 1f;
    public float xaiAttractStopCells = 0.04f;
    public float xaiAttractAnchorLeadCells = 0.85f;
    public float xaiAttractStabilityCells = 0.18f;
    public float xaiForceVectorThickness = 7f;
    public Color xaiBlockFieldColor = new Color(1f, 0.12f, 0.08f, 0.18f);
    public Color xaiBlockVectorColor = new Color(1f, 0.08f, 0.04f, 0.9f);
    public Color xaiAttractFieldColor = new Color(0.1f, 0.8f, 1f, 0.08f);
    public Color xaiAttractVectorColor = new Color(0.1f, 0.8f, 1f, 0.9f);
    public Color xaiGuideFieldColor = new Color(0.1f, 0.5f, 1f, 0.12f);
    public Color xaiGuideVectorColor = new Color(0.1f, 0.5f, 1f, 0.78f);
    public GameObject xaiWinRatePanel;
    public Text xaiWinRateText;
    public GameObject xaiPanel;
    public Text xaiPanelText;
    public GameObject xaiLegendPanel;

    private readonly Vector3[] corners = new Vector3[4];
    private readonly bool[] hasCorner = new bool[4];
    private readonly GameObject[] markers = new GameObject[4];
    private readonly Color[] markerColors = { Color.red, Color.green, Color.yellow, Color.blue };
    private const int PressSampleCapacity = 64;
    private readonly Vector3[] pressSamplePositions = new Vector3[PressSampleCapacity];
    private readonly float[] pressSampleTimes = new float[PressSampleCapacity];

    private int calibrationIndex;
    private int pressSampleWriteIndex;
    private int pressSampleCount;
    private Vector2 currentUV;
    private Vector2Int currentCell;
    private bool aiServerConnected;
    private string aiServerStatus = "CHECKING";
    private string aiEngineStatus = "CHECKING";
    private bool loadedSavedCalibration;
    private float inputReadyTime;
    private float lastTouchTime = -99f;
    private float lastUndoTime = -999f;
    private int lastScreenTouchFrame = -1;
    private bool calibrationHapticButtonArmed = true;
    private float nextConsoleStatusLogTime;
    private string lastConsoleStatusText = string.Empty;
    private int inputMode;
    private bool assistMovePending;
    private bool assistSuggestionRequesting;
    private bool waitingForOpponentAi;
    private Vector2Int assistTargetCell;
    private Vector3 assistTargetWorld;
    private GameObject assistSpringAnchor;
    private bool remoteControlActive;
    private float remoteControlStartedAt;
    private float remoteStableTimer;
    private Vector3 remoteAnchorWorld;
    private Vector3 remoteSpringTargetWorld;
    private Vector3 remoteBoardNormalWorld = Vector3.forward;
    private GomokuApiClient.SuggestionResponse xaiSuggestion;
    private bool xaiSuggestionReady;
    private bool xaiIntentReady;
    private bool xaiConflictActive;
    private bool xaiTextShown;
    private Vector2Int xaiAiCell = new Vector2Int(-1, -1);
    private Vector2Int xaiUserIntentCell = new Vector2Int(-1, -1);
    private GomokuApiClient.SuggestionResponse xaiTextResponse;
    private Vector2Int xaiTextCell = new Vector2Int(-1, -1);
    private GomokuApiClient.SuggestionResponse xaiAiRecommendationEvaluation;
    private bool xaiAiRecommendationEvaluationRequesting;
    private GomokuApiClient.SuggestionResponse xaiUserIntentEvaluation;
    private bool xaiUserIntentEvaluationRequesting;
    private bool xaiForceVisualizationVisible = true;
    private bool xaiMoveMarkersVisibleInHapticOnly;
    private float xaiConflictStartedAt;
    private float xaiForcePeak;
    private float xaiCurrentSpringMagnitude;
    private int xaiTurn = 1;
    private GameObject xaiAiMarker;
    private GameObject xaiUserIntentMarker;
    private GameObject xaiForceFieldMarker;
    private GameObject xaiForceVectorMarker;
    private GomokuExperimentSessionPrompt experimentSessionPrompt;
    private bool experimentSessionInitialized;
    private int experimentGameNo = 1;
    private int experimentMoveNo;
    private float nextHapticSampleTime;
    private float lastHapticSampleTime = -1f;
    private Vector3 lastHapticSamplePosition;
    private string pendingTipCalibrationEventPayload;

    private bool IsCalibrated => hasCorner[0] && hasCorner[1] && hasCorner[2] && hasCorner[3];

#pragma warning disable 0649
    [System.Serializable]
    private class AiStatusResponse
    {
        public string engine;
        public bool engine_alive;
        public bool mock_mode;
        public string model;
        public string model_type;
        public string ai_label;
    }
#pragma warning restore 0649

    private void OnEnable()
    {
        if (hapticPlugin != null && hapticPlugin.Events == null)
            hapticPlugin.Events = new HapticEvents();

        if (hapticPlugin != null && hapticPlugin.Events != null)
        {
            hapticPlugin.Events.OnClickButton1.AddListener(OnHapticButton1Click);
            hapticPlugin.Events.OnReleaseButton1.AddListener(OnHapticButtonRelease);
            hapticPlugin.Events.OnClickButton2.AddListener(OnHapticButton2Click);
            hapticPlugin.Events.OnReleaseButton2.AddListener(OnHapticButtonRelease);
        }

        HideHapticVisualRenderers();

        if (unityBoard != null && unityBoard.api != null)
        {
            unityBoard.api.OnSuggestionReceived += OnAssistSuggestionReceived;
            unityBoard.api.OnHumanMoveUpdated += OnHumanMoveUpdated;
            unityBoard.api.OnAiMoveUpdated += OnOpponentAiMoveUpdated;
            unityBoard.api.OnError += OnApiError;
        }
    }

    private void OnDisable()
    {
        if (hapticPlugin != null && hapticPlugin.Events != null)
        {
            hapticPlugin.Events.OnClickButton1.RemoveListener(OnHapticButton1Click);
            hapticPlugin.Events.OnReleaseButton1.RemoveListener(OnHapticButtonRelease);
            hapticPlugin.Events.OnClickButton2.RemoveListener(OnHapticButton2Click);
            hapticPlugin.Events.OnReleaseButton2.RemoveListener(OnHapticButtonRelease);
        }

        if (unityBoard != null && unityBoard.api != null)
        {
            unityBoard.api.OnSuggestionReceived -= OnAssistSuggestionReceived;
            unityBoard.api.OnHumanMoveUpdated -= OnHumanMoveUpdated;
            unityBoard.api.OnAiMoveUpdated -= OnOpponentAiMoveUpdated;
            unityBoard.api.OnError -= OnApiError;
        }

        if (popupNewGameButton != null)
            popupNewGameButton.onClick.RemoveListener(OnNewGameClicked);

        if (tipCalibrationRuntime != null)
            tipCalibrationRuntime.CalibrationFinished -= OnTipCalibrationFinished;
    }

    private void Start()
    {
        EnsureUiInputModule();
        inputReadyTime = Time.time + startupInputDelay;

        if (unityBoard != null && unityBoard.api != null)
            aiServerUrl = unityBoard.api.serverUrl;

        HideHapticVisualRenderers();
        ApplyStylusShadowVisual();
        xaiUserIntentColor = humanFingerIntentColor;
        xaiUserMarkerSize = humanFingerIntentMarkerSize;
        UpdateStylusShadow(false);
        UpdateUnityBoardSuggestionVisibility();

        if (popupNewGameButton != null)
        {
            popupNewGameButton.onClick.RemoveListener(OnNewGameClicked);
            popupNewGameButton.onClick.AddListener(OnNewGameClicked);
        }

        EnsureXaiInfoUi();
        SetXaiInfoUiVisible(false);
        ConfigureTipOffsetCalibration();

        if (!TryLoadCalibration() && autoStartCalibration)
            ResetCalibration(false);

        ConfigureExperimentSession();
        StartCoroutine(CheckAiServerLoop());
        UpdateStatusText();
    }

    private void Update()
    {
        FlushPendingTipCalibrationEvent();

        if (experimentSessionPrompt != null)
            return;

        if (unityBoard == null)
            return;

        ProcessScreenBoardInput();

        if (stylusTip != null)
            RecordPressPositionSample();

        if (WasKeyPressed(baselineModeKey))
            SetInputMode(0);

        if (WasKeyPressed(remoteModeKey))
            SetInputMode(1);

        if (WasKeyPressed(asymmetricBimanualModeKey))
            SetInputMode(2);

        if (WasKeyPressed(resetCalibrationKey) || WasKeyPressed(resetCalibrationAltKey))
            ResetCalibration();

        if (WasKeyPressed(newGameKey))
            OnNewGameClicked();

        if (WasKeyPressed(shadowToggleKey))
            TriggerToggleStylusShadow();

        if (WasKeyPressed(virtualTouchKey))
            TriggerToggleStylusLowerButtonTouch();

        if (stylusTip == null)
        {
            UpdateStatusText();
            return;
        }

        if (!IsCalibrated)
        {
            UpdateStatusText();
            return;
        }

        UpdateCurrentCellFromPosition(GetHapticTipWorldPosition());
        UpdateStylusShadow(IsCalibrated);
        EnsureAssistTarget();
        UpdateSharedXaiMode();
        SampleHapticStream();
        UpdateStatusText();

        DrawCalibrationFrame();
    }

    private void LateUpdate()
    {
        if (inputMode != 1 || !lockRemoteStylusVisualRotation || stylusTip == null)
            return;

        stylusTip.rotation = Quaternion.Euler(remoteStylusEulerAngles);
    }

    private void ConfigureTipOffsetCalibration()
    {
        if (hapticPlugin == null)
            return;

        if (!enableTipOffsetCorrection)
        {
            hapticPlugin.SetTipOffsetDeviceMm(Vector3.zero, false);
            return;
        }

        if (tipCalibrationRuntime == null)
            tipCalibrationRuntime = hapticPlugin.GetComponent<TipOffsetCalibrationRuntime>();

        if (tipCalibrationRuntime == null)
            tipCalibrationRuntime = hapticPlugin.gameObject.AddComponent<TipOffsetCalibrationRuntime>();

        tipCalibrationRuntime.CalibrationFinished -= OnTipCalibrationFinished;
        tipCalibrationRuntime.CalibrationFinished += OnTipCalibrationFinished;
        tipCalibrationRuntime.Configure(hapticPlugin, tipCalibrationKey, tipResidualCheckKey);
    }

    private Vector3 GetHapticTipWorldPosition()
    {
        if (enableTipOffsetCorrection && hapticPlugin != null && hapticPlugin.TipOffsetCorrectionEnabled)
            return hapticPlugin.GetTipPositionWorld();

        return stylusTip != null ? stylusTip.position : Vector3.zero;
    }

    private void OnTipCalibrationFinished(TipCalibrationResult result)
    {
        if (result == null)
            return;

        pendingTipCalibrationEventPayload =
            "{\"success\":" + (result.success ? "true" : "false") +
            ",\"d_mm\":{" +
                "\"x\":" + result.tipOffsetMm.x.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"y\":" + result.tipOffsetMm.y.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"z\":" + result.tipOffsetMm.z.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + "}" +
            ",\"rms_mm\":" + result.rmsMm.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"sample_count\":" + result.sampleCount +
            ",\"cone_half_angle_deg\":" + result.coneHalfAngleDegrees.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"timestamp_utc\":\"" + EscapeLogString(result.timestampUtc) + "\"" +
            ",\"message\":\"" + EscapeLogString(result.message) + "\"}";

        if (result.success)
        {
            // Board targets and attractive force must share the corrected tip
            // origin. Corners captured before this solve use the legacy origin.
            ResetCalibration(true);
            Debug.LogWarning("[Calibration] Tip offset changed. Recalibrate the four board corners using the corrected stylus tip.");
        }

        FlushPendingTipCalibrationEvent();
    }

    private void FlushPendingTipCalibrationEvent()
    {
        if (string.IsNullOrEmpty(pendingTipCalibrationEventPayload) ||
            !experimentLoggingEnabled || !experimentSessionInitialized || experimentLogger == null)
            return;

        string payload = pendingTipCalibrationEventPayload;
        pendingTipCalibrationEventPayload = null;
        LogExperimentEvent("TIP_CALIBRATION", payload);
    }

    private void ConfigureExperimentSession()
    {
        if (!experimentLoggingEnabled)
        {
            experimentSessionInitialized = false;
            return;
        }

        if (!promptExperimentSessionOnStart)
        {
            BeginExperimentSession(experimentParticipantId, experimentSessionNo);
            return;
        }

        Canvas canvas = GetMainCanvas();
        if (canvas == null)
        {
            BeginExperimentSession(experimentParticipantId, experimentSessionNo);
            return;
        }

        experimentSessionPrompt = GomokuExperimentSessionPrompt.Show(canvas, "Exp2", BeginExperimentSessionFromPrompt);
        if (experimentSessionPrompt == null)
            BeginExperimentSession(experimentParticipantId, experimentSessionNo);
    }

    private void BeginExperimentSessionFromPrompt(string participantId, int sessionNo)
    {
        BeginExperimentSession(participantId, sessionNo);
        experimentSessionPrompt = null;
        inputReadyTime = Time.time + startupInputDelay;
    }

    private void BeginExperimentSession(string participantId, int sessionNo)
    {
        experimentParticipantId = string.IsNullOrWhiteSpace(participantId) ? "000" : participantId.Trim();
        experimentId = "Exp2";

        string logDirectory = string.IsNullOrWhiteSpace(experimentLogDirectory)
            ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data"
            : experimentLogDirectory;
        experimentSessionNo = GomokuExperimentLogger.IsAutomaticTestParticipant(experimentParticipantId)
            ? GomokuExperimentLogger.FindNextSessionNumber(logDirectory, experimentId, experimentParticipantId)
            : Mathf.Max(1, sessionNo);

        if (unityBoard != null && unityBoard.api != null)
            unityBoard.api.SetExperimentSession(experimentParticipantId, experimentSessionNo);

        if (experimentLogger == null)
            experimentLogger = FindFirstObjectByType<GomokuExperimentLogger>();

        if (experimentLogger == null)
        {
            GameObject loggerObject = new GameObject("Exp2GomokuExperimentLogger");
            experimentLogger = loggerObject.AddComponent<GomokuExperimentLogger>();
        }

        experimentLogger.loggingEnabled = experimentLoggingEnabled;
        experimentLogger.initializeOnAwake = false;
        experimentLogger.experimentId = "Exp2";
        experimentLogger.participantId = experimentParticipantId;
        experimentLogger.sessionNo = experimentSessionNo;
        experimentLogger.orderPos = experimentOrderPos;
        experimentLogger.randomSeed = experimentRandomSeed;
        experimentLogger.logDirectory = string.IsNullOrWhiteSpace(experimentLogDirectory)
            ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data"
            : experimentLogDirectory;
        experimentLogger.CurrentGameNo = experimentGameNo;
        experimentLogger.CurrentMoveNo = experimentMoveNo;
        UpdateExperimentLoggerConditions();
        experimentLogger.InitializeIfNeeded();

        experimentSessionInitialized = true;
        LogExperimentEvent("session_start",
            "{\"experiment_id\":\"Exp2\"" +
            ",\"participant_id\":\"" + EscapeLogString(GomokuExperimentLogger.BuildParticipantCode(experimentParticipantId)) + "\"" +
            ",\"session_no\":" + experimentSessionNo +
            ",\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"}");

        Debug.Log($"[Gomoku][Exp2] Logging to {experimentLogger.SessionLogDirectory}");
    }

    private void UpdateExperimentLoggerConditions()
    {
        if (experimentLogger == null)
            return;

        experimentLogger.SetConditions(GetXaiCondition(), GetHapticCondition());
        experimentLogger.CurrentGameNo = experimentGameNo;
        experimentLogger.CurrentMoveNo = experimentMoveNo;
    }

    private void LogExperimentEvent(string eventType, string payloadJson)
    {
        if (!experimentLoggingEnabled || !experimentSessionInitialized || experimentLogger == null)
            return;

        UpdateExperimentLoggerConditions();
        experimentLogger.LogEvent(eventType, payloadJson, experimentGameNo, experimentMoveNo);
    }

    private void LogHumanMoveEvent(string sourceLabel, int row, int col, string outcome)
    {
        experimentMoveNo++;
        LogExperimentEvent("human_move",
            "{\"source\":\"" + EscapeLogString(sourceLabel) +
            "\",\"row\":" + row +
            ",\"col\":" + col +
            ",\"outcome\":\"" + EscapeLogString(outcome) +
            "\",\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"}");
    }

    private void SampleHapticStream()
    {
        if (!experimentLoggingEnabled || !experimentSessionInitialized || experimentLogger == null || stylusTip == null || hapticStreamHz <= 0)
            return;

        float period = 1f / Mathf.Max(1, hapticStreamHz);
        if (Time.time < nextHapticSampleTime)
            return;

        Vector3 position = GetHapticTipWorldPosition();
        Vector3 velocity = Vector3.zero;
        if (lastHapticSampleTime >= 0f && Time.time > lastHapticSampleTime)
            velocity = (position - lastHapticSamplePosition) / Mathf.Max(0.0001f, Time.time - lastHapticSampleTime);

        Vector3 commandedForce = Vector3.zero;
        bool forceActive = false;
        if (hapticPlugin != null && hapticPlugin.SpringAnchorObj != null)
        {
            Vector3 delta = hapticPlugin.SpringAnchorObj.transform.position - position;
            commandedForce = delta.sqrMagnitude > 0.00000001f ? delta.normalized * hapticPlugin.SpringGMag : Vector3.zero;
            forceActive = hapticPlugin.SpringGMag > 0f;
        }

        Vector3 tipDeviceMm = hapticPlugin != null ? hapticPlugin.TipPositionDeviceMm : Vector3.zero;
        Vector3 actualForceNewtons = hapticPlugin != null ? hapticPlugin.CurrentForce : Vector3.zero;
        experimentLogger.LogHapticSample(position, velocity, commandedForce, forceActive,
            assistTargetCell.x, assistTargetCell.y, experimentMoveNo, tipDeviceMm, actualForceNewtons);

        lastHapticSamplePosition = position;
        lastHapticSampleTime = Time.time;
        nextHapticSampleTime = Time.time + period;
    }

    private string GetXaiCondition()
    {
        return inputMode == 0 ? "off" : "conflict_only";
    }

    private string GetHapticCondition()
    {
        switch (inputMode)
        {
            case 1:
                return "remote_control";
            case 2:
                return "asymmetric_bimanual";
            default:
                return "none";
        }
    }

    public void HandleTouchDown()
    {
        if (stylusTip == null || unityBoard == null)
            return;

        if (!CanAcceptTouch())
            return;

        if (!IsCalibrated)
        {
            CaptureNextCalibrationCorner();
            return;
        }

        if (unityBoard.gameStatus != "Playing")
        {
            OnNewGameClicked();
            return;
        }

        if (!unityBoard.IsHumanTurn)
        {
            Debug.Log("[Gomoku] Human move ignored because the board is currently at the AI-turn state. Press Undo to undo the previous user move.");
            return;
        }

        if (IsSharedXaiMode())
        {
            Debug.Log($"[Gomoku][Exp2] {GetInputModeLabel()} accepts move intent from the separate screen hand touch only; stylus button ignored.");
            return;
        }

        UpdateCurrentCellFromPosition(GetStabilizedPressPosition());

        PlaceCurrentCell("PhantomVirtualTouch");
    }

    public void TriggerTouchPlacement()
    {
        TriggerToggleStylusLowerButtonTouch();
    }

    public void TriggerToggleStylusLowerButtonTouch()
    {
        stylusLowerButtonTouchEnabled = !stylusLowerButtonTouchEnabled;
        Debug.Log("[Gomoku] Stylus lower-button touch placement " + (stylusLowerButtonTouchEnabled ? "enabled." : "disabled."));
        UpdateStatusText();
    }

    public void SetInputModeFromButton(int mode)
    {
        SetInputMode(mode);
    }

    public void TriggerNewGame()
    {
        OnNewGameClicked();
    }

    public void TriggerUndo()
    {
        HandleUndoLastMove();
    }

    public void TriggerSuggestion()
    {
        TriggerToggleStylusShadow();
    }

    public void TriggerToggleStylusShadow()
    {
        stylusShadowVisible = !stylusShadowVisible;
        UpdateStylusShadow(IsCalibrated);
        Debug.Log("[Gomoku] Stylus shadow " + (stylusShadowVisible ? "enabled." : "disabled."));
        UpdateStatusText();
    }

    public void TriggerResetCalibration()
    {
        ResetCalibration();
    }

    public void TriggerToggleXaiForceVisualization()
    {
        ToggleXaiForceVisualization();
    }

    public void TriggerToggleHapticOnlyXaiMoveMarkers()
    {
        ToggleHapticOnlyXaiMoveMarkers();
    }

    private void EnsureScreenControlButtons()
    {
        if (!showScreenControlButtons || unityBoard == null || unityBoard.boardRect == null)
            return;

        Canvas canvas = unityBoard.boardRect.GetComponentInParent<Canvas>();
        if (canvas == null)
            return;

        if (controlButtonsPanel != null)
            return;

        GameObject panel = new GameObject("GomokuControlButtons", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(canvas.transform, false);
        controlButtonsPanel = panel.GetComponent<RectTransform>();
        controlButtonsPanel.anchorMin = new Vector2(0f, 0f);
        controlButtonsPanel.anchorMax = new Vector2(0f, 0f);
        controlButtonsPanel.pivot = new Vector2(0f, 0f);
        controlButtonsPanel.anchoredPosition = new Vector2(24f, 24f);
        controlButtonsPanel.sizeDelta = new Vector2(430f, 104f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.025f, 0.028f, 0.032f, 0.86f);
        panelImage.raycastTarget = true;

        Vector2 modeSize = new Vector2(124f, 34f);
        Vector2 actionSize = new Vector2(86f, 32f);
        float left = 14f;
        float top = -14f;
        float gap = 6f;
        string[] modeLabels = { "0 Baseline", "1 Remote", "2 Asymmetric" };

        for (int i = 0; i < modeLabels.Length; i++)
        {
            int mode = i;
            Button button = CreateRuntimeControlButton("Mode" + mode, modeLabels[i], new Vector2(left + i * (modeSize.x + gap), top), modeSize);
            button.onClick.AddListener(() => SetInputModeFromButton(mode));
        }

        CreateRuntimeControlButton("StylusLowerButton", "T Stylus", new Vector2(left, -54f), actionSize).onClick.AddListener(TriggerToggleStylusLowerButtonTouch);
        CreateRuntimeControlButton("Undo", "Undo", new Vector2(left + 1f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerUndo);
        CreateRuntimeControlButton("Suggest", "S Shadow", new Vector2(left + 2f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerToggleStylusShadow);
        CreateRuntimeControlButton("NewGame", "N New", new Vector2(left + 3f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerNewGame);
        CreateRuntimeControlButton("ResetCalibration", "R Calib", new Vector2(left + 4f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerResetCalibration);
    }

    private Button CreateRuntimeControlButton(string name, string label, Vector2 anchoredPosition, Vector2 size)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(controlButtonsPanel, false);

        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = new Vector2(0f, 1f);
        buttonRect.anchorMax = new Vector2(0f, 1f);
        buttonRect.pivot = new Vector2(0f, 1f);
        buttonRect.anchoredPosition = anchoredPosition;
        buttonRect.sizeDelta = size;

        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color(0.9f, 0.9f, 0.9f, 0.96f);

        Button button = buttonObject.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
        colors.pressedColor = new Color(0.7f, 0.78f, 0.9f, 1f);
        button.colors = colors;

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(buttonRect, false);
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        textRect.pivot = new Vector2(0.5f, 0.5f);

        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 15;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.black;
        text.raycastTarget = false;
        text.text = label;

        return button;
    }

    private void SetRuntimeControlButtonLabel(string buttonName, string label)
    {
        if (controlButtonsPanel == null)
            return;

        Transform button = controlButtonsPanel.Find(buttonName);
        if (button == null)
            return;

        Transform textTransform = button.Find("Text");
        if (textTransform == null)
            return;

        Text text = textTransform.GetComponent<Text>();
        if (text != null)
            text.text = label;
    }

    private void ProcessScreenBoardInput()
    {
        if (!enableScreenTouchInput || unityBoard == null || unityBoard.boardRect == null)
            return;

        bool handled = false;

#if ENABLE_INPUT_SYSTEM
        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            foreach (var touch in touchscreen.touches)
            {
                if (!touch.press.wasPressedThisFrame)
                    continue;

                handled = TryHandleScreenBoardTouch(touch.position.ReadValue(), null, "FingerTouch");
                if (handled)
                    break;
            }
        }

        if (handled)
            return;

        Mouse mouse = Mouse.current;
        Pen pen = Pen.current;
        bool penIsTouching = pen != null && pen.tip.isPressed;
        if (allowMouseFingerFallback && !penIsTouching && mouse != null && mouse.leftButton.wasPressedThisFrame)
            TryHandleScreenBoardTouch(mouse.position.ReadValue(), null, "MouseFallback");
#else
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began)
                    continue;

                handled = TryHandleScreenBoardTouch(touch.position, null, "FingerTouch");
                if (handled)
                    break;
            }
        }

        if (allowMouseFingerFallback && !handled && Input.GetMouseButtonDown(0))
            TryHandleScreenBoardTouch(Input.mousePosition, null, "MouseFallback");
#endif
    }

    private bool TryHandleScreenBoardTouch(Vector2 screenPosition, Camera eventCamera, string sourceLabel)
    {
        if (lastScreenTouchFrame == Time.frameCount)
            return false;

        if (unityBoard == null || !unityBoard.TryScreenPointToCell(screenPosition, eventCamera, out Vector2Int cell, out Vector2 uv))
            return false;

        lastScreenTouchFrame = Time.frameCount;
        HandleBoardCellTouch(cell, uv, sourceLabel);
        return true;
    }

    private void HandleBoardCellTouch(Vector2Int cell, Vector2 uv, string sourceLabel)
    {
        if (unityBoard == null)
            return;

        currentCell = cell;
        currentUV = uv;

        if (!IsCalibrated)
        {
            Debug.Log("[Calibration] Screen board touch ignored during calibration. Use the stylus lower button to save each corner.");
            return;
        }

        if (unityBoard.gameStatus != "Playing")
        {
            OnNewGameClicked();
            return;
        }

        if (!CanAcceptTouch())
            return;

        if (!unityBoard.IsHumanTurn)
        {
            Debug.Log("[Gomoku] Screen touch ignored because the board is currently at the AI-turn state.");
            return;
        }

        if (IsSharedXaiMode())
        {
            PlaceSharedXaiOrCurrentCell();
            return;
        }

        PlaceCurrentCell(sourceLabel);
    }

    private void PlaceCurrentCell(string sourceLabel)
    {
        int col = currentCell.x;
        int row = currentCell.y;
        Debug.Log($"[{sourceLabel}] Place move at row={row}, col={col}, uv={currentUV}");
        LogHumanMoveEvent(sourceLabel, row, col, "baseline_touch");
        unityBoard.PlaceHumanStoneByCell(row, col);
    }

    private void ApplyStylusShadowVisual()
    {
        if (unityBoard == null || unityBoard.previewStone == null)
            return;

        unityBoard.previewStone.sizeDelta = new Vector2(stylusShadowSize, stylusShadowSize);

        Graphic graphic = unityBoard.previewStone.GetComponent<Graphic>();
        if (graphic != null)
            graphic.color = stylusShadowColor;
    }

    private void UpdateStylusShadow(bool valid)
    {
        if (unityBoard == null)
            return;

        ApplyStylusShadowVisual();

        if (!stylusShadowVisible || !valid)
        {
            unityBoard.ShowPreviewByCell(0, 0, false);
            return;
        }

        unityBoard.ShowPreviewByCell(currentCell.y, currentCell.x, true);
    }

    public void ResetCalibration()
    {
        // Keep the last complete shared Exp1/Exp2 calibration available until
        // all four replacement corners have been captured and saved.
        ResetCalibration(false);
    }

    public void ResetCalibration(bool clearSavedCalibration)
    {
        calibrationIndex = 0;
        loadedSavedCalibration = false;
        calibrationHapticButtonArmed = true;
        ClearAssistMove();
        for (int i = 0; i < hasCorner.Length; i++)
            hasCorner[i] = false;

        if (clearSavedCalibration)
        {
            string storageKey = GetCalibrationStorageKey();
            PlayerPrefs.DeleteKey(storageKey);
            PlayerPrefs.DeleteKey(storageKey + ".valid");
            PlayerPrefs.DeleteKey(storageKey + SharedCalibrationSavedAtSuffix);
            for (int i = 0; i < 4; i++)
            {
                string prefix = storageKey + "." + i;
                PlayerPrefs.DeleteKey(prefix + ".x");
                PlayerPrefs.DeleteKey(prefix + ".y");
                PlayerPrefs.DeleteKey(prefix + ".z");
            }

            PlayerPrefs.Save();
        }

        if (unityBoard != null)
            UpdateStylusShadow(false);

        UpdateStatusText();
        Debug.Log("[Calibration] Touch four board corners in order: bottom-left, bottom-right, top-right, top-left.");
    }

    private void OnHapticButton1Click()
    {
        if (!IsCalibrated)
        {
            CaptureCalibrationFromHapticButton("Haptic Button 1");
            return;
        }

        if (ShouldStylusButtonPlaceMove(0))
            HandleTouchDown();
    }

    private void OnHapticButton2Click()
    {
        if (!IsCalibrated)
        {
            CaptureCalibrationFromHapticButton("Haptic Button 2");
            return;
        }

        if (!useHapticButton)
            return;

        if (ShouldStylusButtonPlaceMove(1))
        {
            HandleTouchDown();
            return;
        }

        HandleUndoLastMove();
    }

    private void OnHapticButtonRelease()
    {
        if (!calibrationHapticButtonArmed)
            Debug.LogWarning("[Calibration] Haptic button released. Ready for the next corner.");

        calibrationHapticButtonArmed = true;
    }

    private void CaptureCalibrationFromHapticButton(string buttonLabel)
    {
        if (!calibrationHapticButtonArmed)
        {
            Debug.LogWarning($"[Calibration] {buttonLabel} ignored because the previous calibration press has not been released yet.");
            return;
        }

        if (stylusTip == null)
        {
            Debug.LogWarning($"[Calibration] {buttonLabel} pressed, but stylusTip is not assigned. Corner was not saved.");
            return;
        }

        if (unityBoard == null)
        {
            Debug.LogWarning($"[Calibration] {buttonLabel} pressed, but unityBoard is not assigned. Corner was not saved.");
            return;
        }

        if (!CanAcceptTouch())
        {
            Debug.LogWarning($"[Calibration] {buttonLabel} pressed, but input was ignored by startup/debounce timing. Try the same corner again.");
            return;
        }

        Debug.LogWarning($"[Calibration] {buttonLabel} accepted for corner {Mathf.Clamp(calibrationIndex, 0, 3) + 1}/4.");
        calibrationHapticButtonArmed = false;
        CaptureNextCalibrationCorner();
    }

    private bool ShouldStylusButtonPlaceMove(int buttonIndex)
    {
        return useHapticButton &&
               stylusLowerButtonTouchEnabled &&
               buttonIndex == Mathf.Max(0, stylusLowerButtonIndex);
    }

    private void HideHapticVisualRenderers()
    {
        if (!hideHapticVisuals || hapticPlugin == null)
            return;

        if (hapticPlugin.VisualizationMesh != null)
            DisableRenderersUnder(hapticPlugin.VisualizationMesh.transform.root);

        if (hapticPlugin.CollisionMesh != null)
            DisableRenderersUnder(hapticPlugin.CollisionMesh.transform);
    }

    private void DisableRenderersUnder(Transform root)
    {
        if (root == null)
            return;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].enabled = false;
    }

    private void OnNewGameClicked()
    {
        if (unityBoard == null)
            return;

        ClearAssistMove();
        waitingForOpponentAi = false;
        experimentGameNo++;
        experimentMoveNo = 0;
        unityBoard.NewGame();
        LogExperimentEvent("new_game", "{\"mode\":" + inputMode + "}");
        if (IsSharedXaiMode())
            RequestAssistTarget();

        UpdateStatusText();
    }

    private void HandleUndoLastMove()
    {
        if (unityBoard == null)
            return;

        if (!CanAcceptUndo())
            return;

        if (!IsCalibrated)
        {
            Debug.Log("[Gomoku] Undo ignored until calibration is complete.");
            return;
        }

        ClearAssistMove();
        waitingForOpponentAi = false;

        if (!unityBoard.TryUndoLastMove())
        {
            Debug.Log("[Gomoku] No move to undo.");
            UpdateStatusText();
            return;
        }

        if (stylusTip != null)
            UpdateCurrentCellFromPosition(GetHapticTipWorldPosition());

        LogExperimentEvent("undo", "{\"success\":true}");

        if (unityBoard.gameStatus == "Playing" && unityBoard.IsHumanTurn && IsSharedXaiMode())
            RequestAssistTarget();
        else if (unityBoard.gameStatus == "Playing" && !unityBoard.IsHumanTurn)
            Debug.Log("[Gomoku] Last move undone. Board is now at the AI-turn state; press Undo again to undo the previous user move.");

        UpdateStatusText();
    }

    private void RecordPressPositionSample()
    {
        pressSamplePositions[pressSampleWriteIndex] = stylusTip.position;
        pressSampleTimes[pressSampleWriteIndex] = Time.time;
        pressSampleWriteIndex = (pressSampleWriteIndex + 1) % PressSampleCapacity;
        pressSampleCount = Mathf.Min(pressSampleCount + 1, PressSampleCapacity);
    }

    private Vector3 GetStabilizedPressPosition()
    {
        if (!usePressPositionStabilization || stylusTip == null || pressSampleCount == 0)
            return stylusTip != null ? stylusTip.position : Vector3.zero;

        float now = Time.time;
        float window = Mathf.Max(0.02f, pressSampleWindowSeconds);
        Vector3 sum = Vector3.zero;
        int count = 0;

        for (int i = 0; i < pressSampleCount; i++)
        {
            int index = (pressSampleWriteIndex - 1 - i + PressSampleCapacity) % PressSampleCapacity;
            if (now - pressSampleTimes[index] > window)
                break;

            sum += pressSamplePositions[index];
            count++;
        }

        if (count == 0)
            return stylusTip.position;

        Vector3 mean = sum / count;
        if (count < Mathf.Max(1, pressMinimumSamples) || pressOutlierDistance <= 0f)
            return mean;

        Vector3 filteredSum = Vector3.zero;
        int filteredCount = 0;
        float maxDistance = Mathf.Max(0.001f, pressOutlierDistance);
        for (int i = 0; i < count; i++)
        {
            int index = (pressSampleWriteIndex - 1 - i + PressSampleCapacity) % PressSampleCapacity;
            Vector3 sample = pressSamplePositions[index];
            if (Vector3.Distance(sample, mean) > maxDistance)
                continue;

            filteredSum += sample;
            filteredCount++;
        }

        return filteredCount >= Mathf.Max(1, pressMinimumSamples) ? filteredSum / filteredCount : mean;
    }

    private Vector3 GetBoardCalibrationCapturePosition()
    {
        Vector3 stabilizedLegacyPosition = GetStabilizedPressPosition();
        if (!enableTipOffsetCorrection || hapticPlugin == null ||
            !hapticPlugin.TipOffsetCorrectionEnabled || stylusTip == null)
        {
            return stabilizedLegacyPosition;
        }

        // Preserve the existing stabilized/button input path, but translate the
        // calibration sample from its legacy transform origin to the FK tip.
        Vector3 currentTipCorrectionWorld = GetHapticTipWorldPosition() - stylusTip.position;
        return stabilizedLegacyPosition + currentTipCorrectionWorld;
    }

    private void UpdateCurrentCellFromPosition(Vector3 position)
    {
        currentUV = StylusPositionToBoardUV(position);
        currentUV.x = Mathf.Clamp01(currentUV.x);
        currentUV.y = Mathf.Clamp01(currentUV.y);
        currentCell = unityBoard.UVToCell(currentUV);
    }

    private void CaptureNextCalibrationCorner()
    {
        int index = Mathf.Clamp(calibrationIndex, 0, 3);
        corners[index] = GetBoardCalibrationCapturePosition();
        hasCorner[index] = true;

        CreateOrMoveMarker(index);
        Debug.LogWarning($"[Calibration] Corner {index + 1}/4 ({(CalibrationCorner)index}) touched and saved at {corners[index]}.");

        calibrationIndex++;
        if (IsCalibrated)
        {
            calibrationIndex = 4;
            SaveCalibration();
            Debug.LogWarning("[Calibration] Complete. All four corners are saved.");
        }
        else
        {
            Debug.LogWarning($"[Calibration] Next corner {calibrationIndex + 1}/4: {(CalibrationCorner)calibrationIndex}.");
        }

        UpdateStatusText();
    }

    private void UpdateStatusText()
    {
        string status = BuildStatusText();

        if (statusText != null)
        {
            statusText.gameObject.SetActive(showStatusText);
            if (showStatusText)
            {
                statusText.horizontalOverflow = HorizontalWrapMode.Overflow;
                statusText.verticalOverflow = VerticalWrapMode.Overflow;
                statusText.text = status;
            }
        }

        if (logStatusToConsole && Time.time >= nextConsoleStatusLogTime && status != lastConsoleStatusText)
        {
            Debug.Log("[Gomoku Pilot Status]\n" + status);
            lastConsoleStatusText = status;
            nextConsoleStatusLogTime = Time.time + Mathf.Max(0.25f, consoleStatusLogInterval);
        }
    }

    private string BuildStatusText()
    {
        bool deviceConnected = hapticPlugin != null &&
                               hapticPlugin.isActiveAndEnabled &&
                               (hapticPlugin.DeviceHHD >= 0 || hapticPlugin.ModelType != "Not Connected");

        string next = IsCalibrated ? "DONE" : (calibrationIndex + 1).ToString();
        string game = unityBoard != null ? unityBoard.gameStatus : "Unknown";
        string mode = GetInputModeLabel();
        bool waitingForUndoToUserTurn = unityBoard != null &&
                                        unityBoard.gameStatus == "Playing" &&
                                        IsCalibrated &&
                                        !waitingForOpponentAi &&
                                        !unityBoard.IsHumanTurn;
        string assist = waitingForOpponentAi
            ? "Waiting for AI move"
            : waitingForUndoToUserTurn
                ? "AI turn after undo; Undo again"
            : xaiConflictActive
                ? $"Conflict: AI row={xaiAiCell.y}, col={xaiAiCell.x}; touch final move"
                : IsSharedXaiMode() && xaiIntentReady
                    ? $"User intent row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}; comparing"
                : remoteControlActive
                ? $"Remote moving row={assistTargetCell.y}, col={assistTargetCell.x}"
                : assistMovePending
                    ? $"Guiding row={assistTargetCell.y}, col={assistTargetCell.x}"
                : IsSharedXaiMode() && xaiSuggestionReady
                        ? "AI cached (hidden); waiting for hand intent"
                    : "--";

        return
            "Phantom Touch: " + (deviceConnected ? "CONNECTED" : "NOT CONNECTED") + "\n" +
            "Gomoku AI: " + aiServerStatus + "\n" +
            "AI Engine: " + aiEngineStatus + "\n" +
            "AI URL: " + aiServerUrl + "\n" +
            "Game: " + game + "\n" +
            "Mode: " + mode + "\n" +
            "Assist: " + assist + "\n" +
            "Calibration saved: " + (loadedSavedCalibration ? "LOADED" : PlayerPrefs.HasKey(GetCalibrationStorageKey() + ".valid") ? "YES" : "--") + "\n" +
            "Calibration 1 bottom-left: " + (hasCorner[0] ? "OK" : "--") + "\n" +
            "Calibration 2 bottom-right: " + (hasCorner[1] ? "OK" : "--") + "\n" +
            "Calibration 3 top-right: " + (hasCorner[2] ? "OK" : "--") + "\n" +
            "Calibration 4 top-left: " + (hasCorner[3] ? "OK" : "--") + "\n" +
            "Stylus lower button: " + (stylusLowerButtonTouchEnabled ? "PLACE ON" : "PLACE OFF") + "\n" +
            "Stylus shadow: " + (stylusShadowVisible ? "ON" : "OFF") + "\n" +
            "Next: " + next + "   Hand touch/click: intent   Modes: 0/1/2";
    }

    private bool IsSharedXaiMode()
    {
        return inputMode == 1 || inputMode == 2;
    }

    private bool IsHapticOnlyXaiMode()
    {
        return false;
    }

    private bool ShouldShowExplicitXaiFeedback()
    {
        return IsSharedXaiMode();
    }

    private bool ShouldShowXaiMoveMarkers()
    {
        return IsSharedXaiMode() && xaiConflictActive;
    }

    private bool IsXaiForceFeedbackMode()
    {
        return false;
    }

    private bool ShouldShowXaiForceVisualization()
    {
        return false;
    }

    private bool IsXaiBlockForceMode()
    {
        return false;
    }

    private bool IsXaiAttractForceMode()
    {
        return false;
    }

    private string GetInputModeLabel()
    {
        switch (inputMode)
        {
            case 0:
                return "0 Baseline Touch";
            case 1:
                return "1 Remote Control";
            case 2:
                return "2 Asymmetric Bimanual";
            default:
                return inputMode.ToString();
        }
    }

    private void SetInputMode(int mode)
    {
        int nextMode = Mathf.Clamp(mode, 0, 2);
        if (nextMode == inputMode)
            return;

        inputMode = nextMode;
        ClearAssistMove();
        waitingForOpponentAi = false;
        UpdateUnityBoardSuggestionVisibility();
        if (unityBoard != null && unityBoard.IsHumanTurn && IsSharedXaiMode())
            RequestAssistTarget();

        UpdateStatusText();
        Debug.Log($"[Gomoku][Exp2] {GetInputModeLabel()}");
        LogExperimentEvent("mode_changed",
            "{\"mode\":" + inputMode + ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"}");
    }

    private void ToggleXaiForceVisualization()
    {
        if (!IsXaiForceFeedbackMode())
            return;

        xaiForceVisualizationVisible = !xaiForceVisualizationVisible;
        if (!xaiForceVisualizationVisible)
            ClearXaiForceVisualization();

        Debug.Log("[Gomoku] XAI force field/vector visualization " + (xaiForceVisualizationVisible ? "shown." : "hidden."));
    }

    private void ToggleHapticOnlyXaiMoveMarkers()
    {
        if (!IsHapticOnlyXaiMode())
            return;

        xaiMoveMarkersVisibleInHapticOnly = !xaiMoveMarkersVisibleInHapticOnly;
        if (xaiMoveMarkersVisibleInHapticOnly)
            RefreshXaiMoveMarkers();
        else
            ClearXaiMoveMarkers();

        Debug.Log("[Gomoku] Haptic-only XAI recommendation/intent markers " + (xaiMoveMarkersVisibleInHapticOnly ? "shown." : "hidden."));
    }

    private void RefreshXaiMoveMarkers()
    {
        if (!ShouldShowXaiMoveMarkers())
        {
            ClearXaiMoveMarkers();
            return;
        }

        if (xaiSuggestionReady && IsValidXaiCell(xaiAiCell) && (xaiConflictActive || xaiIntentReady))
            CreateOrUpdateXaiMarker(ref xaiAiMarker, "SharedXAI_AIRecommendation", xaiAiCell.y, xaiAiCell.x, GetAiMarkerColor(), xaiAiMarkerSize, BuildAiMarkerDisplayText());

        if (xaiIntentReady && IsValidXaiCell(xaiUserIntentCell))
            CreateOrUpdateXaiMarker(ref xaiUserIntentMarker, "SharedXAI_UserIntent", xaiUserIntentCell.y, xaiUserIntentCell.x, xaiUserIntentColor, GetUserIntentMarkerSize(), BuildUserIntentMarkerDisplayText());
    }

    private void ClearXaiMoveMarkers()
    {
        if (xaiAiMarker != null)
            Destroy(xaiAiMarker);
        if (xaiUserIntentMarker != null)
            Destroy(xaiUserIntentMarker);

        xaiAiMarker = null;
        xaiUserIntentMarker = null;
    }

    private void EnsureAssistTarget()
    {
        if (!IsSharedXaiMode() ||
            assistMovePending ||
            assistSuggestionRequesting ||
            waitingForOpponentAi ||
            remoteControlActive ||
            xaiConflictActive ||
            !unityBoard.IsHumanTurn ||
            (IsSharedXaiMode() && xaiSuggestionReady))
        {
            return;
        }

        RequestAssistTarget();
    }

    private void RequestAssistTarget()
    {
        if (unityBoard == null || unityBoard.api == null)
            return;

        if (unityBoard.gameStatus != "Playing" || waitingForOpponentAi || !unityBoard.IsHumanTurn)
            return;

        assistSuggestionRequesting = true;
        Debug.Log($"[Gomoku][Exp2] Caching AI recommendation for {GetInputModeLabel()}; it remains hidden until a touch conflict.");
        unityBoard.RequestSuggestion();
    }

    private void OnAssistSuggestionReceived(GomokuApiClient.SuggestionResponse res)
    {
        assistSuggestionRequesting = false;

        if (!IsSharedXaiMode() || unityBoard == null || unityBoard.gameStatus != "Playing")
            return;

        StoreSharedXaiSuggestion(res);
    }

    private void OnApiError(string error)
    {
        ClearAssistMove();
        waitingForOpponentAi = false;
    }

    private void OnHumanMoveUpdated(GomokuApiClient.BoardResponse res)
    {
        if (waitingForOpponentAi && res.game_over)
        {
            waitingForOpponentAi = false;
            UpdateStatusText();
        }
    }

    private void OnOpponentAiMoveUpdated(GomokuApiClient.BoardResponse res)
    {
        if (!waitingForOpponentAi)
            return;

        waitingForOpponentAi = false;

        if (IsSharedXaiMode() && unityBoard != null && unityBoard.gameStatus == "Playing")
            RequestAssistTarget();

        UpdateStatusText();
    }

    private void PlaceAssistOrCurrentMove()
    {
        if (stylusTip == null || unityBoard == null)
            return;

        Vector3 pressPosition = GetStabilizedPressPosition();
        int row;
        int col;

        if (assistMovePending && Vector3.Distance(pressPosition, assistTargetWorld) <= assistSnapDistance)
        {
            row = assistTargetCell.y;
            col = assistTargetCell.x;
            Debug.Log($"[Gomoku] AI assist target accepted at row={row}, col={col}.");
        }
        else
        {
            UpdateCurrentCellFromPosition(pressPosition);
            row = currentCell.y;
            col = currentCell.x;
            Debug.Log($"[Gomoku] AI assist overridden. Place current stylus move at row={row}, col={col}.");
        }

        ClearAssistMove();
        waitingForOpponentAi = true;
        unityBoard.PlaceHumanStoneByCell(row, col);

        Debug.Log($"[Gomoku] Mode 2 placed move at row={row}, col={col}.");
    }

    private void PlaceAssistOrCurrentCell(string sourceLabel)
    {
        if (unityBoard == null)
            return;

        int row;
        int col;

        if (assistMovePending && SameCell(currentCell, assistTargetCell))
        {
            row = assistTargetCell.y;
            col = assistTargetCell.x;
            Debug.Log($"[Gomoku] AI assist target accepted by {sourceLabel} at row={row}, col={col}.");
        }
        else
        {
            row = currentCell.y;
            col = currentCell.x;
            Debug.Log($"[Gomoku] AI assist overridden by {sourceLabel}. Place selected move at row={row}, col={col}.");
        }

        ClearAssistMove();
        waitingForOpponentAi = true;
        unityBoard.PlaceHumanStoneByCell(row, col);

        Debug.Log($"[Gomoku] Mode 2 placed move at row={row}, col={col}.");
    }

    private void StoreSharedXaiSuggestion(GomokuApiClient.SuggestionResponse res)
    {
        if (res == null)
            return;

        bool hasPendingUserIntent = xaiIntentReady && IsValidXaiCell(xaiUserIntentCell);
        xaiSuggestion = res;
        xaiAiCell = new Vector2Int(res.col, res.row);
        xaiTextResponse = res;
        xaiTextCell = xaiAiCell;
        xaiSuggestionReady = true;
        xaiIntentReady = hasPendingUserIntent;
        xaiAiRecommendationEvaluation = null;
        xaiAiRecommendationEvaluationRequesting = false;

        assistTargetCell = xaiAiCell;
        assistTargetWorld = CellToWorldPosition(res.row, res.col);
        assistMovePending = false;
        xaiAiRecommendationEvaluation = null;
        xaiAiRecommendationEvaluationRequesting = false;

        if (ShouldShowExplicitXaiFeedback() && string.IsNullOrWhiteSpace(res.xai_text))
            Debug.LogWarning("[Gomoku] Shared XAI suggestion has no xai_text. Start the server with text/XAI enabled for full explanations.");

        Debug.Log($"[Gomoku] {GetInputModeLabel()} AI recommendation cached at row={res.row}, col={res.col}, confidence={Normalize01(res.top1_prob):P0}.");

        if (hasPendingUserIntent)
        {
            if (SameCell(xaiUserIntentCell, xaiAiCell))
                PlaceSharedXaiFinalMove(xaiUserIntentCell.y, xaiUserIntentCell.x, "agreement_no_conflict");
            else
                StartSharedXaiConflict();
        }

        UpdateStatusText();
    }

    private void UpdateSharedXaiMode()
    {
        if (!IsSharedXaiMode() || unityBoard == null || stylusTip == null)
            return;

        if (unityBoard.gameStatus != "Playing" || waitingForOpponentAi || !unityBoard.IsHumanTurn)
        {
            ClearSharedXaiState(false, true);
            return;
        }

        if (xaiConflictActive)
        {
            if (inputMode == 1)
                UpdateRemoteControlMode();
            else if (inputMode == 2)
                UpdateAsymmetricBimanualGuidance();
            return;
        }

        if (!xaiSuggestionReady)
        {
            if (!assistSuggestionRequesting)
                RequestAssistTarget();
        }
    }

    private void StartSharedXaiConflict()
    {
        if (!xaiSuggestionReady)
            return;

        xaiConflictActive = true;
        xaiConflictStartedAt = Time.time;
        xaiForcePeak = 0f;
        xaiCurrentSpringMagnitude = 0f;
        xaiTextShown = false;
        assistTargetCell = xaiAiCell;
        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        assistMovePending = true;

        ShowSharedXaiPresentation();
        if (ShouldShowExplicitXaiFeedback())
            RequestSharedXaiAiEvaluation();

        if (inputMode == 1)
            StartRemoteControlMove();
        else if (inputMode == 2)
            StartAsymmetricBimanualGuidance();

        Debug.Log($"[Gomoku] {GetInputModeLabel()} conflict: user intent row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}; AI row={xaiAiCell.y}, col={xaiAiCell.x}.");
    }

    private void UpdateSharedXaiGuiding()
    {
        if (!xaiConflictActive)
            return;

        if (!TryBuildSharedXaiForceState(out XaiForceState forceState))
        {
            ClearXaiForceVisualization();
            if (hapticPlugin != null)
                hapticPlugin.DisableSpring();
            return;
        }

        if (assistSpringAnchor == null)
            assistSpringAnchor = new GameObject("GomokuAssistSpringAnchor");

        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        assistSpringAnchor.transform.position = forceState.anchorWorld;
        if (ShouldShowXaiForceVisualization())
            UpdateXaiForceVisualization(forceState);
        else
            ClearXaiForceVisualization();

        if (hapticPlugin == null)
            return;

        float targetMagnitude = forceState.magnitude;
        if (hapticPlugin.MaxForce > 0)
            targetMagnitude = Mathf.Min(targetMagnitude, (float)hapticPlugin.MaxForce);

        float smoothingSeconds = Mathf.Max(0.001f, xaiGuideSmoothingSeconds);
        float smoothing = 1f - Mathf.Exp(-Time.deltaTime / smoothingSeconds);
        xaiCurrentSpringMagnitude = Mathf.Lerp(xaiCurrentSpringMagnitude, targetMagnitude, smoothing);
        if (targetMagnitude <= 0.00001f && xaiCurrentSpringMagnitude <= 0.00001f)
            xaiCurrentSpringMagnitude = 0f;

        xaiForcePeak = Mathf.Max(xaiForcePeak, xaiCurrentSpringMagnitude);
        if (xaiCurrentSpringMagnitude <= 0.00001f)
        {
            hapticPlugin.DisableSpring();
            return;
        }

        hapticPlugin.SpringAnchorObj = assistSpringAnchor;
        hapticPlugin.SpringGMag = xaiCurrentSpringMagnitude;
        hapticPlugin.EnableSpring();
    }

    private bool TryBuildSharedXaiForceState(out XaiForceState forceState)
    {
        forceState = new XaiForceState();
        if (unityBoard == null || xaiAiCell.x < 0 || xaiAiCell.y < 0)
            return false;

        Vector2 stylusCell = GetContinuousStylusCell();
        Vector2 aiCell = new Vector2(xaiAiCell.x, xaiAiCell.y);
        Vector2 intentCell = new Vector2(xaiUserIntentCell.x, xaiUserIntentCell.y);
        Vector3 stylusWorld = stylusTip != null ? GetHapticTipWorldPosition() : CellToWorldPosition(stylusCell);
        Vector3 stylusBoardWorld = CellToWorldPosition(stylusCell);
        Vector3 aiWorld = CellToWorldPosition(aiCell);
        Vector3 intentWorld = CellToWorldPosition(intentCell);
        float cellWorldSize = GetCalibratedCellWorldSize();

        forceState.vectorStartCell = stylusCell;

        float confidenceForceMultiplier = GetXaiConfidenceForceMultiplier();
        float dynamicBlockMaxForce = Mathf.Max(0f, xaiBlockMaxForce) * confidenceForceMultiplier;

        if (IsXaiBlockForceMode())
        {
            float rangeCells = Mathf.Max(0.1f, xaiBlockRangeCells);
            Vector3 awayFromIntent = stylusBoardWorld - intentWorld;
            float distance = WorldDistanceToCellDistance(awayFromIntent.magnitude, cellWorldSize);
            Vector3 direction = awayFromIntent.sqrMagnitude > 0.00000001f ? awayFromIntent.normalized : GetFallbackBlockDirection(intentWorld, aiWorld);
            float proximity01 = Smooth01(1f - Mathf.Clamp01(distance / rangeCells));
            Vector2 awayFromIntentCell = stylusCell - intentCell;
            Vector2 directionCell = awayFromIntentCell.sqrMagnitude > 0.0001f ? awayFromIntentCell.normalized : GetFallbackBlockDirection(intentCell, aiCell);
            Vector2 vectorEndCell = intentCell + directionCell * Mathf.Max(0f, xaiBlockAnchorLeadCells);
            Vector3 anchorWorld = stylusWorld + direction * Mathf.Max(0f, xaiBlockAnchorLeadCells) * cellWorldSize;

            forceState.anchorWorld = anchorWorld;
            forceState.magnitude = dynamicBlockMaxForce * proximity01;
            forceState.referenceMagnitude = Mathf.Max(0.0001f, xaiBlockMaxForce);
            forceState.fieldCenterCell = intentCell;
            forceState.fieldRadiusCells = rangeCells;
            forceState.fieldColor = xaiBlockFieldColor;
            forceState.vectorColor = xaiBlockVectorColor;
            forceState.vectorStartCell = intentCell;
            forceState.vectorEndCell = vectorEndCell;
            return true;
        }

        if (IsXaiAttractForceMode())
        {
            float rangeCells = Mathf.Max(0.1f, xaiAttractRangeCells);
            float distance = WorldDistanceToCellDistance(Vector3.Distance(stylusWorld, aiWorld), cellWorldSize);
            float dynamicAttractMaxForce = Mathf.Max(0f, xaiAttractMaxForce) * confidenceForceMultiplier;

            forceState.anchorWorld = aiWorld;
            forceState.magnitude = dynamicAttractMaxForce * CalculateAttractSpringScale(distance);
            forceState.referenceMagnitude = Mathf.Max(0.0001f, xaiAttractMaxForce);
            forceState.fieldCenterCell = aiCell;
            forceState.fieldRadiusCells = rangeCells;
            forceState.fieldColor = xaiAttractFieldColor;
            forceState.vectorColor = xaiAttractVectorColor;
            forceState.vectorEndCell = aiCell;
            return true;
        }

        float cellDistance = WorldDistanceToCellDistance(Vector3.Distance(stylusWorld, aiWorld), cellWorldSize);
        forceState.anchorWorld = aiWorld;
        forceState.magnitude = CalculateSharedXaiForce(cellDistance);
        forceState.referenceMagnitude = Mathf.Max(0.0001f, xaiGuideMaxForce);
        forceState.fieldCenterCell = aiCell;
        forceState.fieldRadiusCells = Mathf.Max(0.1f, xaiGuideRangeCells);
        forceState.fieldColor = xaiGuideFieldColor;
        forceState.vectorColor = xaiGuideVectorColor;
        forceState.vectorEndCell = aiCell;
        return true;
    }

    private float GetContinuousCellDistanceToXaiTarget()
    {
        if (unityBoard == null)
            return Vector2.Distance(new Vector2(currentCell.x, currentCell.y), new Vector2(xaiAiCell.x, xaiAiCell.y));

        Vector2 stylusCell = GetContinuousStylusCell();
        Vector2 aiCell = new Vector2(xaiAiCell.x, xaiAiCell.y);
        return Vector2.Distance(stylusCell, aiCell);
    }

    private Vector2 GetContinuousStylusCell()
    {
        if (unityBoard == null)
            return new Vector2(currentCell.x, currentCell.y);

        float scale = Mathf.Max(1f, unityBoard.boardSize - 1f);
        return new Vector2(currentUV.x * scale, currentUV.y * scale);
    }

    private Vector2 GetFallbackBlockDirection(Vector2 intentCell, Vector2 aiCell)
    {
        Vector2 direction = intentCell - aiCell;
        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector2.right;

        return direction.normalized;
    }

    private Vector3 GetFallbackBlockDirection(Vector3 intentWorld, Vector3 aiWorld)
    {
        Vector3 direction = intentWorld - aiWorld;
        if (direction.sqrMagnitude < 0.00000001f)
            direction = GetCalibratedBoardRight();

        return direction.normalized;
    }

    private Vector3 GetCalibratedBoardRight()
    {
        Vector3 bottom = corners[(int)CalibrationCorner.BottomRight] - corners[(int)CalibrationCorner.BottomLeft];
        Vector3 top = corners[(int)CalibrationCorner.TopRight] - corners[(int)CalibrationCorner.TopLeft];
        Vector3 right = bottom + top;
        return right.sqrMagnitude > 0.00000001f ? right.normalized : Vector3.right;
    }

    private float GetCalibratedCellWorldSize()
    {
        if (unityBoard == null || unityBoard.boardSize <= 1)
            return 1f;

        float bottom = Vector3.Distance(corners[(int)CalibrationCorner.BottomLeft], corners[(int)CalibrationCorner.BottomRight]);
        float top = Vector3.Distance(corners[(int)CalibrationCorner.TopLeft], corners[(int)CalibrationCorner.TopRight]);
        float left = Vector3.Distance(corners[(int)CalibrationCorner.BottomLeft], corners[(int)CalibrationCorner.TopLeft]);
        float right = Vector3.Distance(corners[(int)CalibrationCorner.BottomRight], corners[(int)CalibrationCorner.TopRight]);
        float boardWorldSize = Mathf.Max(0.0001f, (bottom + top + left + right) * 0.25f);
        return boardWorldSize / Mathf.Max(1f, unityBoard.boardSize - 1f);
    }

    private float WorldDistanceToCellDistance(float worldDistance, float cellWorldSize)
    {
        return worldDistance / Mathf.Max(0.0001f, cellWorldSize);
    }

    private float GetXaiConfidenceForceMultiplier()
    {
        float confidence = xaiSuggestion != null ? Normalize01(xaiSuggestion.top1_prob) : 0.65f;
        float confidence01 = Mathf.Clamp01((confidence - 0.45f) / (0.98f - 0.45f));
        float minMultiplier = Mathf.Max(0f, xaiConfidenceMinForceMultiplier);
        float maxMultiplier = Mathf.Max(minMultiplier, xaiConfidenceMaxForceMultiplier);
        return Mathf.Lerp(minMultiplier, maxMultiplier, confidence01);
    }

    private float CalculateAttractSpringScale(float distanceCells)
    {
        float stopCells = Mathf.Max(0f, xaiAttractStopCells);
        if (distanceCells <= stopCells)
            return 0f;

        // SpringGMag is stiffness; the spring displacement to the target supplies distance-proportional force.
        float stabilityCells = Mathf.Max(0.0001f, xaiAttractStabilityCells);
        float settle01 = Smooth01(Mathf.Clamp01((distanceCells - stopCells) / stabilityCells));
        float nonlinearGain = Mathf.Max(0.0001f, xaiAttractNonlinearGain);
        float attractiveScale = Mathf.Pow(settle01, nonlinearGain);
        float minScale = Mathf.Clamp01(xaiAttractMinForce / Mathf.Max(0.0001f, xaiAttractMaxForce));
        return Mathf.Lerp(minScale, 1f, attractiveScale);
    }

    private float Smooth01(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * (3f - 2f * value);
    }

    private float CalculateSharedXaiForce(float cellDistance)
    {
        float confidence = xaiSuggestion != null ? Normalize01(xaiSuggestion.top1_prob) : 0.65f;
        float confidence01 = Mathf.Clamp01((confidence - 0.45f) / (0.98f - 0.45f));
        float force = Mathf.Lerp(Mathf.Max(0f, xaiGuideBaseForce), Mathf.Max(xaiGuideBaseForce, xaiGuideMaxForce), confidence01);
        float stopCells = Mathf.Max(0f, xaiGuideStopCells);
        float rangeCells = Mathf.Max(stopCells + 0.01f, xaiGuideRangeCells);
        float distance01 = cellDistance <= stopCells ? 0f : Mathf.Clamp01((cellDistance - stopCells) / (rangeCells - stopCells));
        return force * distance01;
    }

    private void PlaceSharedXaiOrCurrentMove()
    {
        if (stylusTip == null || unityBoard == null)
            return;

        UpdateCurrentCellFromPosition(GetStabilizedPressPosition());
        PlaceSharedXaiOrCurrentCell();
    }

    private void PlaceSharedXaiOrCurrentCell()
    {
        if (unityBoard == null)
            return;

        if (!xaiSuggestionReady)
        {
            xaiUserIntentCell = currentCell;
            xaiIntentReady = true;
            xaiConflictStartedAt = Time.time;
            LogExperimentEvent("user_intent",
                "{\"row\":" + currentCell.y + ",\"col\":" + currentCell.x +
                ",\"source\":\"hand_touch\",\"comparison\":\"pending_ai\"}");

            if (!assistSuggestionRequesting)
                RequestAssistTarget();

            Debug.Log($"[Gomoku][Exp2] User intent stored first at row={currentCell.y}, col={currentCell.x}; waiting for hidden AI recommendation.");
            return;
        }

        if (!xaiIntentReady && !xaiConflictActive)
        {
            MarkSharedXaiIntent();
            return;
        }

        int row = currentCell.y;
        int col = currentCell.x;
        string outcome = "quick_place_no_intent";

        if (xaiConflictActive)
        {
            if (SameCell(currentCell, xaiAiCell))
                outcome = "agreement_after_xai";
            else if (SameCell(currentCell, xaiUserIntentCell))
                outcome = "override_original_intent";
            else
                outcome = "override_changed";
        }
        else if (xaiIntentReady && SameCell(xaiUserIntentCell, xaiAiCell))
        {
            outcome = SameCell(currentCell, xaiAiCell) ? "agreement_no_conflict" : "changed_after_agreement";
        }
        else if (xaiSuggestionReady && SameCell(currentCell, xaiAiCell))
        {
            outcome = "agreement_quick";
        }

        PlaceSharedXaiFinalMove(row, col, outcome);
    }

    private void MarkSharedXaiIntent()
    {
        xaiUserIntentCell = currentCell;
        xaiIntentReady = true;
        xaiConflictStartedAt = Time.time;
        xaiForcePeak = 0f;
        xaiUserIntentEvaluation = null;
        LogExperimentEvent("user_intent",
            "{\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x +
            ",\"source\":\"hand_touch\",\"comparison\":\"ai_cached\"}");

        if (SameCell(xaiUserIntentCell, xaiAiCell))
        {
            PlaceSharedXaiFinalMove(xaiUserIntentCell.y, xaiUserIntentCell.x, "agreement_no_conflict");
            return;
        }

        if (ShouldShowXaiMoveMarkers())
            CreateOrUpdateXaiMarker(ref xaiUserIntentMarker, "SharedXAI_UserIntent", xaiUserIntentCell.y, xaiUserIntentCell.x, xaiUserIntentColor, GetUserIntentMarkerSize(), BuildUserIntentMarkerDisplayText());

        if (ShouldShowExplicitXaiFeedback())
        {
            RequestSharedXaiIntentEvaluation();
        }

        StartSharedXaiConflict();
    }

    private void PlaceSharedXaiFinalMove(int row, int col, string outcome)
    {
        LogSharedXaiDecision(row, col, outcome);
        LogHumanMoveEvent("FingerTouch", row, col, outcome);
        ClearAssistMove();
        waitingForOpponentAi = true;
        unityBoard.PlaceHumanStoneByCell(row, col);
        Debug.Log($"[Gomoku] {GetInputModeLabel()} placed move at row={row}, col={col}, outcome={outcome}.");
    }

    private void RequestSharedXaiAiEvaluation()
    {
        if (unityBoard == null || !xaiSuggestionReady)
            return;

        if (xaiAiRecommendationEvaluationRequesting)
            return;

        int row = xaiAiCell.y;
        int col = xaiAiCell.x;
        xaiAiRecommendationEvaluationRequesting = true;

        unityBoard.RequestMoveEvaluation(row, col, res =>
        {
            xaiAiRecommendationEvaluationRequesting = false;

            if (!IsSharedXaiMode() || waitingForOpponentAi || !xaiSuggestionReady)
                return;

            if (xaiAiCell.y != row || xaiAiCell.x != col)
                return;

            xaiAiRecommendationEvaluation = res;
            if ((res.row != row || res.col != col) && !string.IsNullOrWhiteSpace(res.xai_text))
                Debug.Log($"[Gomoku] AI text evaluation returned top1 row={res.row}, col={res.col}, but text is mapped to requested AI cell row={row}, col={col}.");

            if (!string.IsNullOrWhiteSpace(res.xai_text))
            {
                xaiTextResponse = res;
                xaiTextCell = new Vector2Int(col, row);
            }

            if (ShouldShowXaiMoveMarkers() && (xaiConflictActive || xaiAiMarker != null))
                CreateOrUpdateXaiMarker(ref xaiAiMarker, "SharedXAI_AIRecommendation", xaiAiCell.y, xaiAiCell.x, GetAiMarkerColor(), xaiAiMarkerSize, BuildAiMarkerDisplayText());

            if (ShouldShowExplicitXaiFeedback() && xaiPanelText != null && xaiPanel != null && xaiPanel.activeSelf)
            {
                string text = BuildSharedXaiText();
                SetXaiPanelText(text);
                xaiTextShown = !string.IsNullOrWhiteSpace(text);
            }

            UpdateStatusText();
        }, -1f, true);
    }

    private void RequestSharedXaiIntentEvaluation()
    {
        if (unityBoard == null)
            return;

        int row = xaiUserIntentCell.y;
        int col = xaiUserIntentCell.x;
        xaiUserIntentEvaluationRequesting = true;

        unityBoard.RequestMoveEvaluation(row, col, res =>
        {
            xaiUserIntentEvaluationRequesting = false;

            if (!IsSharedXaiMode() || waitingForOpponentAi || !xaiIntentReady)
                return;

            if (xaiUserIntentCell.y != row || xaiUserIntentCell.x != col)
                return;

            xaiUserIntentEvaluation = res;

            if (!ShouldShowExplicitXaiFeedback())
                return;

            CreateOrUpdateXaiMarker(ref xaiUserIntentMarker, "SharedXAI_UserIntent", row, col, xaiUserIntentColor, GetUserIntentMarkerSize(), BuildUserIntentMarkerDisplayText());
            if (xaiAiMarker != null)
                CreateOrUpdateXaiMarker(ref xaiAiMarker, "SharedXAI_AIRecommendation", xaiAiCell.y, xaiAiCell.x, GetAiMarkerColor(), xaiAiMarkerSize, BuildAiMarkerDisplayText());

            if (xaiPanelText != null && xaiPanel != null && xaiPanel.activeSelf)
            {
                string text = BuildSharedXaiText();
                SetXaiPanelText(text);
                xaiTextShown = !string.IsNullOrWhiteSpace(text);
            }

            UpdateStatusText();
        });
    }

    private void ShowSharedXaiPresentation()
    {
        if (!ShouldShowXaiMoveMarkers())
        {
            ClearXaiMoveMarkers();

            SetXaiInfoUiVisible(false);

            return;
        }

        CreateOrUpdateXaiMarker(ref xaiAiMarker, "SharedXAI_AIRecommendation", xaiAiCell.y, xaiAiCell.x, GetAiMarkerColor(), xaiAiMarkerSize, BuildAiMarkerDisplayText());
        CreateOrUpdateXaiMarker(ref xaiUserIntentMarker, "SharedXAI_UserIntent", xaiUserIntentCell.y, xaiUserIntentCell.x, xaiUserIntentColor, GetUserIntentMarkerSize(), BuildUserIntentMarkerDisplayText());

        if (!ShouldShowExplicitXaiFeedback())
        {
            SetXaiInfoUiVisible(false);

            return;
        }

        EnsureXaiPanel();
        if (xaiPanelText != null)
        {
            string text = BuildSharedXaiText();
            SetXaiPanelText(text);
            xaiTextShown = !string.IsNullOrWhiteSpace(text);
        }

        UpdateXaiInfoUi();
    }

    private void UpdateXaiForceVisualization(XaiForceState forceState)
    {
        if (unityBoard == null || unityBoard.stonesParent == null)
            return;

        EnsureXaiForceFieldMarker();
        EnsureXaiForceVectorMarker();

        float strength01 = Mathf.Clamp01(forceState.magnitude / Mathf.Max(0.0001f, forceState.referenceMagnitude));
        float pixelsPerCell = GetBoardPixelsPerCell();

        if (xaiForceFieldMarker != null)
        {
            RectTransform fieldRect = xaiForceFieldMarker.GetComponent<RectTransform>();
            fieldRect.anchorMin = new Vector2(0.5f, 0.5f);
            fieldRect.anchorMax = new Vector2(0.5f, 0.5f);
            fieldRect.pivot = new Vector2(0.5f, 0.5f);
            fieldRect.anchoredPosition = CellToAnchoredPosition(forceState.fieldCenterCell);
            float diameter = Mathf.Max(4f, forceState.fieldRadiusCells * 2f * pixelsPerCell);
            fieldRect.sizeDelta = new Vector2(diameter, diameter);

            CircleGraphic fieldGraphic = xaiForceFieldMarker.GetComponent<CircleGraphic>();
            fieldGraphic.raycastTarget = false;
            Color fieldColor = forceState.fieldColor;
            fieldColor.a = Mathf.Lerp(forceState.fieldColor.a * 0.45f, forceState.fieldColor.a, strength01);
            fieldGraphic.color = fieldColor;
            xaiForceFieldMarker.transform.SetAsFirstSibling();
            xaiForceFieldMarker.SetActive(true);
        }

        if (xaiForceVectorMarker == null)
            return;

        Vector2 start = CellToAnchoredPosition(forceState.vectorStartCell);
        Vector2 end = CellToAnchoredPosition(forceState.vectorEndCell);
        Vector2 delta = end - start;
        float length = delta.magnitude;
        if (forceState.magnitude <= 0.00001f || length < 1f)
        {
            xaiForceVectorMarker.SetActive(false);
            return;
        }

        RectTransform vectorRect = xaiForceVectorMarker.GetComponent<RectTransform>();
        vectorRect.anchorMin = new Vector2(0.5f, 0.5f);
        vectorRect.anchorMax = new Vector2(0.5f, 0.5f);
        vectorRect.pivot = new Vector2(0.5f, 0.5f);
        vectorRect.anchoredPosition = (start + end) * 0.5f;
        vectorRect.sizeDelta = new Vector2(length, Mathf.Max(2f, xaiForceVectorThickness));
        vectorRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);

        Color vectorColor = forceState.vectorColor;
        vectorColor.a = Mathf.Lerp(forceState.vectorColor.a * 0.35f, forceState.vectorColor.a, strength01);

        Image vectorImage = xaiForceVectorMarker.GetComponent<Image>();
        vectorImage.color = vectorColor;
        vectorImage.raycastTarget = false;

        Transform head = xaiForceVectorMarker.transform.Find("Head");
        if (head != null)
        {
            RectTransform headRect = head.GetComponent<RectTransform>();
            float headSize = Mathf.Max(10f, xaiForceVectorThickness * 2.2f);
            headRect.anchorMin = new Vector2(1f, 0.5f);
            headRect.anchorMax = new Vector2(1f, 0.5f);
            headRect.pivot = new Vector2(0.5f, 0.5f);
            headRect.anchoredPosition = Vector2.zero;
            headRect.sizeDelta = new Vector2(headSize, headSize);
            headRect.localRotation = Quaternion.Euler(0f, 0f, 45f);

            Image headImage = head.GetComponent<Image>();
            headImage.color = vectorColor;
            headImage.raycastTarget = false;
        }

        xaiForceVectorMarker.transform.SetAsLastSibling();
        xaiForceVectorMarker.SetActive(true);
    }

    private void EnsureXaiForceFieldMarker()
    {
        if (xaiForceFieldMarker != null || unityBoard == null || unityBoard.stonesParent == null)
            return;

        xaiForceFieldMarker = new GameObject("SharedXAI_ForceField", typeof(RectTransform), typeof(CanvasRenderer), typeof(CircleGraphic));
        xaiForceFieldMarker.transform.SetParent(unityBoard.stonesParent, false);
    }

    private void EnsureXaiForceVectorMarker()
    {
        if (xaiForceVectorMarker != null || unityBoard == null || unityBoard.stonesParent == null)
            return;

        xaiForceVectorMarker = new GameObject("SharedXAI_ForceVector", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        xaiForceVectorMarker.transform.SetParent(unityBoard.stonesParent, false);

        GameObject head = new GameObject("Head", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        head.transform.SetParent(xaiForceVectorMarker.transform, false);
    }

    private void ClearXaiForceVisualization()
    {
        if (xaiForceFieldMarker != null)
            Destroy(xaiForceFieldMarker);

        if (xaiForceVectorMarker != null)
            Destroy(xaiForceVectorMarker);

        xaiForceFieldMarker = null;
        xaiForceVectorMarker = null;
    }

    private void CreateOrUpdateXaiMarker(ref GameObject marker, string name, int row, int col, Color color, float size, string labelText)
    {
        if (unityBoard == null || unityBoard.stonesParent == null)
            return;

        if (marker == null)
        {
            marker = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(CircleGraphic));
            marker.transform.SetParent(unityBoard.stonesParent, false);
        }

        RectTransform rect = marker.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(size, size);
        rect.anchoredPosition = unityBoard.CellToAnchoredPosition(row, col);

        CircleGraphic graphic = marker.GetComponent<CircleGraphic>();
        graphic.raycastTarget = false;
        graphic.color = color;
        SetXaiMarkerLabel(marker, labelText);
        marker.SetActive(true);
    }

    private void SetXaiMarkerLabel(GameObject marker, string labelText)
    {
        if (marker == null)
            return;

        Transform existing = marker.transform.Find("StatsText");
        if (string.IsNullOrWhiteSpace(labelText))
        {
            if (existing != null)
                Destroy(existing.gameObject);
            return;
        }

        GameObject textObject;
        if (existing == null)
        {
            textObject = new GameObject("StatsText", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(marker.transform, false);
        }
        else
        {
            textObject = existing.gameObject;
        }

        RectTransform markerRect = marker.GetComponent<RectTransform>();
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0.5f, 0.5f);
        textRect.anchorMax = new Vector2(0.5f, 0.5f);
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.anchoredPosition = Vector2.zero;
        textRect.sizeDelta = new Vector2(Mathf.Max(64f, markerRect.rect.width), Mathf.Max(28f, markerRect.rect.height));

        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = xaiMarkerStatsFontSize;
        text.fontStyle = FontStyle.Bold;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.resizeTextForBestFit = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.text = labelText;

        Outline outline = textObject.GetComponent<Outline>();
        if (outline == null)
            outline = textObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(1f, -1f);
    }

    private string BuildAiMarkerText()
    {
        GomokuApiClient.SuggestionResponse aiStats = GetAiRecommendationStats();

        if (aiStats != null)
            return FormatMarkerPercent(Normalize01(aiStats.top1_prob));

        if (xaiAiRecommendationEvaluationRequesting)
            return "...";

        return "--";
    }

    private string BuildAiMarkerDisplayText()
    {
        return BuildAiMarkerText();
    }

    private string BuildUserIntentMarkerDisplayText()
    {
        return string.Empty;
    }

    private float GetXaiWinRate(GomokuApiClient.SuggestionResponse suggestion, bool useAiWinRate)
    {
        if (suggestion == null)
            return 0f;

        if (useAiWinRate)
        {
            if (suggestion.has_ai_win_rate)
                return Normalize01(suggestion.ai_win_rate);

            if (suggestion.has_current_player_win_rate)
                return Normalize01(suggestion.current_player_win_rate);

            return Normalize01(suggestion.win_rate);
        }

        return GetCandidateWinRate(suggestion);
    }

    private float GetCandidateWinRate(GomokuApiClient.SuggestionResponse suggestion)
    {
        if (suggestion == null)
            return 0f;

        if (suggestion.has_candidate_win_rate)
            return Normalize01(suggestion.candidate_win_rate);

        return Normalize01(suggestion.win_rate);
    }

    private string FormatMarkerPercent(float value)
    {
        return $"{Mathf.RoundToInt(Normalize01(value) * 100f)}%";
    }

    private float GetUserIntentMarkerSize()
    {
        return Mathf.Max(xaiUserMarkerSize, xaiAiMarkerSize);
    }

    private Color GetAiMarkerColor()
    {
        if (!ShouldShowExplicitXaiFeedback())
            return xaiAiColor;

        GomokuApiClient.SuggestionResponse displayStats = GetAiRecommendationStats();
        float confidence01 = Mathf.Clamp01((Normalize01(displayStats != null ? displayStats.top1_prob : 0f) - 0.45f) / (0.98f - 0.45f));
        Color aiColor = xaiAiColor;
        aiColor.a = Mathf.Lerp(0.35f, Mathf.Clamp01(xaiAiColor.a), confidence01);
        return aiColor;
    }

    private GomokuApiClient.SuggestionResponse GetAiRecommendationStats()
    {
        return xaiSuggestion ?? xaiAiRecommendationEvaluation;
    }

    private bool IsValidXaiCell(Vector2Int cell)
    {
        if (unityBoard == null)
            return false;

        return cell.x >= 0 && cell.x < unityBoard.boardSize &&
               cell.y >= 0 && cell.y < unityBoard.boardSize;
    }

    private bool ResponseMatchesCell(GomokuApiClient.SuggestionResponse response, Vector2Int cell)
    {
        return response != null &&
               response.row == cell.y &&
               response.col == cell.x &&
               IsValidXaiCell(cell);
    }

    private void EnsureXaiPanel()
    {
        EnsureXaiWinRatePanel();
        EnsureXaiLegendPanel();

        if (xaiPanelText != null)
        {
            xaiPanelText.supportRichText = true;
            xaiPanelText.fontStyle = FontStyle.Bold;
            xaiPanelText.fontSize = 22;
            if (xaiPanel == null)
            {
                Transform parent = xaiPanelText.transform.parent;
                xaiPanel = parent != null && parent.GetComponent<Image>() != null
                    ? parent.gameObject
                    : xaiPanelText.gameObject;
            }

            PositionXaiPanelLeftOfBoard();
            return;
        }

        if (unityBoard == null || unityBoard.boardRect == null)
            return;

        Canvas canvas = unityBoard.boardRect.GetComponentInParent<Canvas>();
        if (canvas == null)
            return;

        xaiPanel = new GameObject("SharedXAITextPanel", typeof(RectTransform), typeof(Image));
        xaiPanel.transform.SetParent(canvas.transform, false);

        Image panelImage = xaiPanel.GetComponent<Image>();
        panelImage.color = new Color(0.02f, 0.025f, 0.03f, 0.9f);
        panelImage.raycastTarget = false;

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(xaiPanel.transform, false);
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(16f, 14f);
        textRect.offsetMax = new Vector2(-16f, -14f);

        xaiPanelText = textObject.GetComponent<Text>();
        xaiPanelText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        xaiPanelText.fontSize = 22;
        xaiPanelText.fontStyle = FontStyle.Bold;
        xaiPanelText.lineSpacing = 1.08f;
        xaiPanelText.alignment = TextAnchor.UpperLeft;
        xaiPanelText.color = Color.white;
        xaiPanelText.supportRichText = true;
        xaiPanelText.horizontalOverflow = HorizontalWrapMode.Wrap;
        xaiPanelText.verticalOverflow = VerticalWrapMode.Truncate;
        xaiPanelText.raycastTarget = false;
        PositionXaiPanelLeftOfBoard();
        xaiPanel.SetActive(false);
    }

    private void EnsureXaiInfoUi()
    {
        EnsureXaiWinRatePanel();
        EnsureXaiLegendPanel();
        EnsureXaiPanel();
        PositionXaiInfoUi();
    }

    private void EnsureXaiWinRatePanel()
    {
        if (xaiWinRatePanel != null && xaiWinRateText != null)
        {
            PositionXaiWinRatePanelLeftOfBoard();
            return;
        }

        Canvas canvas = GetMainCanvas();
        if (canvas == null)
            return;

        xaiWinRatePanel = new GameObject("SharedXAIWinRatePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        xaiWinRatePanel.transform.SetParent(canvas.transform, false);

        Image panelImage = xaiWinRatePanel.GetComponent<Image>();
        panelImage.color = new Color(0.02f, 0.025f, 0.03f, 0.92f);
        panelImage.raycastTarget = false;

        xaiWinRateText = CreateXaiPanelText(xaiWinRatePanel.transform, "Text", 24, FontStyle.Bold, TextAnchor.MiddleCenter);
        xaiWinRateText.supportRichText = true;
        PositionXaiWinRatePanelLeftOfBoard();
        xaiWinRatePanel.SetActive(false);
    }

    private void EnsureXaiLegendPanel()
    {
        if (xaiLegendPanel != null)
        {
            UpdateXaiLegendText();
            PositionXaiLegendPanelLeftOfBoard();
            return;
        }

        Canvas canvas = GetMainCanvas();
        if (canvas == null)
            return;

        xaiLegendPanel = new GameObject("SharedXAILegendPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        xaiLegendPanel.transform.SetParent(canvas.transform, false);

        Image panelImage = xaiLegendPanel.GetComponent<Image>();
        panelImage.color = new Color(0.02f, 0.025f, 0.03f, 0.92f);
        panelImage.raycastTarget = false;

        Text legendText = CreateXaiPanelText(xaiLegendPanel.transform, "Text", 18, FontStyle.Bold, TextAnchor.MiddleLeft);
        legendText.supportRichText = true;
        legendText.verticalOverflow = VerticalWrapMode.Overflow;
        legendText.lineSpacing = 0.85f;
        legendText.rectTransform.offsetMin = new Vector2(16f, 4f);
        legendText.rectTransform.offsetMax = new Vector2(-16f, -4f);
        UpdateXaiLegendText();

        PositionXaiLegendPanelLeftOfBoard();
        xaiLegendPanel.SetActive(false);
    }

    private void UpdateXaiLegendText()
    {
        if (xaiLegendPanel == null)
            return;

        Text legendText = xaiLegendPanel.GetComponentInChildren<Text>(true);
        if (legendText == null)
            return;

        legendText.text =
            "<b>화면 안내</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiUserIntentColor)}>●</color></size> <b>내가 선택한 수</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiAiColor)}>●</color></size> <b>AI 추천 수 + 신뢰도 (%)</b>";
    }

    private Text CreateXaiPanelText(Transform parent, string name, int fontSize, FontStyle fontStyle, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(16f, 12f);
        textRect.offsetMax = new Vector2(-16f, -12f);

        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = fontStyle;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    private void UpdateXaiInfoUi()
    {
        if (!ShouldShowExplicitXaiFeedback() || !xaiSuggestionReady || !xaiConflictActive)
        {
            SetXaiInfoUiVisible(false);
            return;
        }

        EnsureXaiInfoUi();

        GomokuApiClient.SuggestionResponse stats = GetAiRecommendationStats();
        float winRate = GetXaiWinRate(stats, true);
        if (xaiWinRateText != null)
            xaiWinRateText.text = "<b>현재 예상 승률</b>\n<size=34><b>" + FormatMarkerPercent(winRate) + "</b></size>";

        PositionXaiInfoUi();
        SetXaiInfoUiVisible(true);
    }

    private void SetXaiInfoUiVisible(bool visible)
    {
        if (xaiWinRatePanel != null)
            xaiWinRatePanel.SetActive(visible);

        if (xaiPanel != null)
            xaiPanel.SetActive(visible && ShouldShowExplicitXaiFeedback());

        if (xaiLegendPanel != null)
            xaiLegendPanel.SetActive(visible);
    }

    private void PositionXaiInfoUi()
    {
        PositionXaiWinRatePanelLeftOfBoard();
        PositionXaiPanelLeftOfBoard();
        PositionXaiLegendPanelLeftOfBoard();
    }

    private Canvas GetMainCanvas()
    {
        if (unityBoard != null && unityBoard.boardRect != null)
        {
            Canvas boardCanvas = unityBoard.boardRect.GetComponentInParent<Canvas>();
            if (boardCanvas != null)
                return boardCanvas;
        }

        return FindFirstObjectByType<Canvas>();
    }

    private float GetXaiSidebarWidth()
    {
        if (unityBoard == null || unityBoard.boardRect == null)
            return 496f;

        RectTransform boardRect = unityBoard.boardRect;
        Canvas canvas = boardRect.GetComponentInParent<Canvas>();
        RectTransform canvasRect = canvas != null ? canvas.transform as RectTransform : null;

        float width = 496f;
        if (canvasRect != null)
        {
            float boardLeft = boardRect.anchoredPosition.x - boardRect.rect.width * 0.5f;
            float availableLeft = boardLeft + canvasRect.rect.width * 0.5f - 40f;
            width = Mathf.Clamp(availableLeft, 300f, 496f);
        }

        return width;
    }

    private Vector2 GetXaiSidebarTopRight()
    {
        if (unityBoard == null || unityBoard.boardRect == null)
            return Vector2.zero;

        RectTransform boardRect = unityBoard.boardRect;
        return boardRect.anchoredPosition + new Vector2(-boardRect.rect.width * 0.5f - 24f, boardRect.rect.height * 0.5f);
    }

    private void PositionXaiWinRatePanelLeftOfBoard()
    {
        if (xaiWinRatePanel == null || unityBoard == null || unityBoard.boardRect == null)
            return;

        RectTransform rect = xaiWinRatePanel.GetComponent<RectTransform>();
        if (rect == null)
            return;

        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(1f, 1f);
        rect.sizeDelta = new Vector2(GetXaiSidebarWidth(), 96f);
        rect.anchoredPosition = GetXaiSidebarTopRight();
    }

    private void PositionXaiLegendPanelLeftOfBoard()
    {
        if (xaiLegendPanel == null || unityBoard == null || unityBoard.boardRect == null)
            return;

        RectTransform rect = xaiLegendPanel.GetComponent<RectTransform>();
        if (rect == null)
            return;

        RectTransform boardRect = unityBoard.boardRect;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(1f, 0f);
        rect.sizeDelta = new Vector2(GetXaiSidebarWidth(), 116f);
        rect.anchoredPosition = boardRect.anchoredPosition + new Vector2(-boardRect.rect.width * 0.5f - 24f, -boardRect.rect.height * 0.5f);
    }

    private void SetXaiPanelText(string text)
    {
        if (xaiPanelText == null)
            return;

        xaiPanelText.text = text;
        PositionXaiPanelLeftOfBoard();
    }

    private void PositionXaiPanelLeftOfBoard()
    {
        if (xaiPanel == null || unityBoard == null || unityBoard.boardRect == null)
            return;

        RectTransform panelRect = xaiPanel.GetComponent<RectTransform>();
        if (panelRect == null)
            return;

        RectTransform boardRect = unityBoard.boardRect;
        RectTransform canvasRect = panelRect.parent as RectTransform;

        float gap = 24f;
        float screenMargin = 16f;
        float horizontalPadding = 20f;
        float verticalPadding = 18f;
        float minWidth = 220f;
        float minHeight = 100f;
        float maxWidth = GetXaiSidebarWidth();
        float maxHeight = Mathf.Max(120f, Mathf.Min(boardRect.rect.height - 204f, 420f));

        if (canvasRect != null)
        {
            float boardLeft = boardRect.anchoredPosition.x - boardRect.rect.width * 0.5f;
            float availableLeft = boardLeft + canvasRect.rect.width * 0.5f - gap - screenMargin;
            maxWidth = Mathf.Clamp(availableLeft, minWidth, maxWidth);
        }

        // Keep the explanation card aligned with the win-rate card instead of
        // shrinking it to the natural width of a short explanation.
        float panelWidth = maxWidth;
        float panelHeight = minHeight;

        if (xaiPanelText != null)
        {
            string text = xaiPanelText.text ?? string.Empty;
            float textWidth = Mathf.Max(10f, panelWidth - horizontalPadding * 2f);
            TextGenerationSettings heightSettings = xaiPanelText.GetGenerationSettings(new Vector2(textWidth, 10000f));
            float preferredTextHeight = xaiPanelText.cachedTextGeneratorForLayout.GetPreferredHeight(text, heightSettings) / xaiPanelText.pixelsPerUnit;
            panelHeight = Mathf.Clamp(Mathf.Ceil(preferredTextHeight + verticalPadding * 2f), minHeight, maxHeight);

            RectTransform textRect = xaiPanelText.rectTransform;
            if (textRect != null && textRect.parent == panelRect)
            {
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = new Vector2(horizontalPadding, verticalPadding);
                textRect.offsetMax = new Vector2(-horizontalPadding, -verticalPadding);
            }
        }

        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(1f, 1f);
        panelRect.sizeDelta = new Vector2(panelWidth, panelHeight);
        panelRect.anchoredPosition = boardRect.anchoredPosition + new Vector2(-boardRect.rect.width * 0.5f - gap, boardRect.rect.height * 0.5f - 104f);
    }

    private string BuildSharedXaiText()
    {
        string explanation = GetMappedSharedXaiText();

        if (string.IsNullOrWhiteSpace(explanation))
        {
            explanation = xaiAiRecommendationEvaluationRequesting
                ? "AI 추천 수 설명을 불러오는 중입니다."
                : "서버에서 현재 AI 추천 수에 맞는 xai_text를 받지 못했습니다.";
        }

        return explanation;
    }

    private string GetMappedSharedXaiText()
    {
        if (xaiTextResponse != null && SameCell(xaiTextCell, xaiAiCell) && !string.IsNullOrWhiteSpace(xaiTextResponse.xai_text))
            return xaiTextResponse.xai_text;

        if (ResponseMatchesCell(xaiSuggestion, xaiAiCell) && !string.IsNullOrWhiteSpace(xaiSuggestion.xai_text))
            return xaiSuggestion.xai_text;

        return string.Empty;
    }

    private string ColorizeXaiPanelLine(string text, Color color)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";
    }

    private void ClearSharedXaiState(bool clearSuggestion, bool disableSpring)
    {
        xaiConflictActive = false;
        xaiIntentReady = false;
        xaiTextShown = false;
        xaiUserIntentCell = new Vector2Int(-1, -1);
        xaiAiRecommendationEvaluation = null;
        xaiAiRecommendationEvaluationRequesting = false;
        xaiUserIntentEvaluation = null;
        xaiUserIntentEvaluationRequesting = false;
        xaiConflictStartedAt = 0f;
        xaiForcePeak = 0f;
        xaiCurrentSpringMagnitude = 0f;
        if (clearSuggestion)
        {
            xaiSuggestion = null;
            xaiTextResponse = null;
            xaiTextCell = new Vector2Int(-1, -1);
            xaiSuggestionReady = false;
            xaiAiCell = new Vector2Int(-1, -1);
        }
        else if (!SameCell(xaiTextCell, xaiAiCell))
        {
            xaiTextResponse = null;
            xaiTextCell = new Vector2Int(-1, -1);
        }

        ClearXaiMoveMarkers();

        SetXaiInfoUiVisible(false);

        ClearXaiForceVisualization();

        if (disableSpring && hapticPlugin != null)
            hapticPlugin.DisableSpring();
    }

    private void LogSharedXaiDecision(int finalRow, int finalCol, string outcome)
    {
        float deliberationMs = xaiConflictStartedAt > 0f ? (Time.time - xaiConflictStartedAt) * 1000f : 0f;
        GomokuApiClient.SuggestionResponse aiStats = GetAiRecommendationStats();
        float confidence = aiStats != null ? Normalize01(aiStats.top1_prob) : 0f;
        float aiWinRate = GetXaiWinRate(aiStats, true);
        float userIntentWinRate = GetXaiWinRate(xaiUserIntentEvaluation, false);
        string xaiText = GetMappedSharedXaiText();

        string log =
            "{\"turn\":" + xaiTurn +
            ",\"ai_recommend\":{\"row\":" + xaiAiCell.y + ",\"col\":" + xaiAiCell.x + "}" +
            ",\"user_intent\":{\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x + "}" +
            ",\"user_final\":{\"row\":" + finalRow + ",\"col\":" + finalCol + "}" +
            ",\"outcome\":\"" + EscapeLogString(outcome) + "\"" +
            ",\"confidence\":" + confidence.ToString("0.###") +
            ",\"win_rate\":" + aiWinRate.ToString("0.###") +
            ",\"ai_win_rate\":" + aiWinRate.ToString("0.###") +
            ",\"user_intent_win_rate\":" + userIntentWinRate.ToString("0.###") +
            ",\"deliberation_time_ms\":" + Mathf.RoundToInt(deliberationMs) +
            ",\"override_force_peak\":" + xaiForcePeak.ToString("0.###") +
            ",\"xai_text_shown\":" + (xaiTextShown ? "true" : "false") +
            ",\"xai_text\":\"" + EscapeLogString(xaiText) + "\"}";

        Debug.Log($"[Gomoku][Mode{inputMode}XAI] " + log);
        LogExperimentEvent("shared_xai_decision", log);
        xaiTurn++;
    }

    private bool SameCell(Vector2Int a, Vector2Int b)
    {
        return a.x == b.x && a.y == b.y;
    }

    private float Normalize01(float value)
    {
        if (value > 1.001f)
            value /= 100f;

        return Mathf.Clamp01(value);
    }

    private string EscapeLogString(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
    }

    private Vector3 CellToWorldPosition(int row, int col)
    {
        float u = col / (float)(unityBoard.boardSize - 1);
        float v = row / (float)(unityBoard.boardSize - 1);
        return Bilinear(corners[0], corners[1], corners[2], corners[3], u, v);
    }

    private Vector3 CellToWorldPosition(Vector2 cell)
    {
        if (unityBoard == null)
            return Vector3.zero;

        float scale = Mathf.Max(1f, unityBoard.boardSize - 1f);
        float u = Mathf.Clamp01(cell.x / scale);
        float v = Mathf.Clamp01(cell.y / scale);
        return Bilinear(corners[0], corners[1], corners[2], corners[3], u, v);
    }

    private Vector2 CellToAnchoredPosition(Vector2 cell)
    {
        if (unityBoard == null || unityBoard.boardRect == null)
            return Vector2.zero;

        Rect rect = unityBoard.boardRect.rect;
        float scale = Mathf.Max(1f, unityBoard.boardSize - 1f);
        float u = Mathf.Clamp01(cell.x / scale);
        float v = Mathf.Clamp01(cell.y / scale);
        return new Vector2(
            Mathf.Lerp(-rect.width * 0.5f, rect.width * 0.5f, u),
            Mathf.Lerp(-rect.height * 0.5f, rect.height * 0.5f, v));
    }

    private float GetBoardPixelsPerCell()
    {
        if (unityBoard == null || unityBoard.boardRect == null)
            return 1f;

        Rect rect = unityBoard.boardRect.rect;
        float boardPixels = Mathf.Min(rect.width, rect.height);
        return boardPixels / Mathf.Max(1f, unityBoard.boardSize - 1f);
    }

    private void StartRemoteControlMove()
    {
        if (hapticPlugin == null)
        {
            Debug.LogWarning("[Gomoku][Exp2] Remote Control conflict is visible, but no HapticPlugin is assigned.");
            return;
        }

        remoteControlActive = true;
        remoteControlStartedAt = Time.time;
        remoteStableTimer = 0f;
        remoteAnchorWorld = stylusTip != null ? GetHapticTipWorldPosition() : assistTargetWorld;
        remoteBoardNormalWorld = GetBoardNormalFacingStylus(assistTargetCell, assistTargetWorld);
        remoteSpringTargetWorld = assistTargetWorld - remoteBoardNormalWorld * Mathf.Max(0f, remoteSurfacePressDepth);
        EnableAssistSpring(remoteAnchorWorld, remoteSpringMagnitude);
        Debug.Log($"[Gomoku][Exp2] Mode 1 Remote Control started after conflict. Surface={assistTargetWorld}, spring target={remoteSpringTargetWorld}, press depth={remoteSurfacePressDepth * 1000f:0.0} mm. Leave the stylus free while it moves to the AI recommendation.");
    }

    private void UpdateRemoteControlMode()
    {
        if (inputMode != 1 || !xaiConflictActive || !remoteControlActive || stylusTip == null || unityBoard == null)
            return;

        if (unityBoard.gameStatus != "Playing")
        {
            ClearAssistMove();
            return;
        }

        UpdateRemoteSpringAnchor();

        Vector3 stylusOffsetFromSurface = GetHapticTipWorldPosition() - assistTargetWorld;
        float signedNormalDistance = Vector3.Dot(stylusOffsetFromSurface, remoteBoardNormalWorld);
        Vector3 planarOffset = stylusOffsetFromSurface - remoteBoardNormalWorld * signedNormalDistance;
        float anchorDistance = Vector3.Distance(remoteAnchorWorld, remoteSpringTargetWorld);
        bool stylusAtSurface = planarOffset.magnitude <= remotePlaceDistance &&
                               Mathf.Abs(signedNormalDistance) <= remotePlaceDistance;
        bool targetReached = anchorDistance <= remoteAnchorArrivalDistance && stylusAtSurface;

        if (targetReached)
            remoteStableTimer += Time.deltaTime;
        else
            remoteStableTimer = 0f;

        if (remoteStableTimer >= remoteStableSeconds)
        {
            remoteControlActive = false;
            remoteAnchorWorld = remoteSpringTargetWorld;
            if (assistSpringAnchor != null)
                assistSpringAnchor.transform.position = remoteSpringTargetWorld;
            Debug.Log($"[Gomoku][Exp2] Mode 1 stylus reached AI row={assistTargetCell.y}, col={assistTargetCell.x}; waiting for the user's final hand touch.");
            return;
        }

        if (Time.time - remoteControlStartedAt > remoteMaxMoveSeconds)
        {
            remoteControlActive = false;
            remoteAnchorWorld = remoteSpringTargetWorld;
            if (assistSpringAnchor != null)
                assistSpringAnchor.transform.position = remoteSpringTargetWorld;
            Debug.LogWarning($"[Gomoku][Exp2] Mode 1 stylus did not settle within {remoteMaxMoveSeconds:F1}s; remaining board-normal distance={Mathf.Abs(signedNormalDistance) * 1000f:0.0} mm. AI target remains shown and final hand touch is still accepted.");
        }
    }

    private void StartAsymmetricBimanualGuidance()
    {
        remoteControlActive = false;
        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        EnableAssistSpring(assistTargetWorld, assistSpringMagnitude);
        Debug.Log("[Gomoku][Exp2] Mode 2 Asymmetric Bimanual guidance started after conflict: hold the stylus with the left hand and use the right-hand touch for the final intent.");
    }

    private void UpdateAsymmetricBimanualGuidance()
    {
        if (inputMode != 2 || !xaiConflictActive || hapticPlugin == null)
            return;

        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        if (assistSpringAnchor == null)
            assistSpringAnchor = new GameObject("GomokuAssistSpringAnchor");

        assistSpringAnchor.transform.position = assistTargetWorld;
        hapticPlugin.SpringAnchorObj = assistSpringAnchor;
        hapticPlugin.SpringGMag = assistSpringMagnitude;
        hapticPlugin.EnableSpring();
    }

    private void UpdateRemoteSpringAnchor()
    {
        if (assistSpringAnchor == null || hapticPlugin == null)
            return;

        float distanceToTarget = Vector3.Distance(GetHapticTipWorldPosition(), remoteSpringTargetWorld);
        Vector3 pullTarget = GetRemotePullTarget(distanceToTarget);
        float brake = remoteBrakeDistance > 0f ? Mathf.Clamp01(distanceToTarget / remoteBrakeDistance) : 1f;
        if (remoteDirectPull)
        {
            remoteAnchorWorld = pullTarget;
        }
        else
        {
            float step = remoteAnchorSpeed * Mathf.Lerp(remoteMinAnchorSpeedMultiplier, 1f, brake) * Time.deltaTime;
            remoteAnchorWorld = Vector3.MoveTowards(remoteAnchorWorld, pullTarget, step);
        }

        assistSpringAnchor.transform.position = remoteAnchorWorld;

        hapticPlugin.SpringGMag = remoteSpringMagnitude * Mathf.Lerp(remoteMinSpringMultiplier, 1f, brake);
        hapticPlugin.SpringAnchorObj = assistSpringAnchor;
        hapticPlugin.EnableSpring();
    }

    private Vector3 GetRemotePullTarget(float distanceToTarget)
    {
        if (stylusTip == null || remoteLeadDistance <= 0f || distanceToTarget <= remoteLeadStopDistance)
            return remoteSpringTargetWorld;

        Vector3 direction = remoteSpringTargetWorld - GetHapticTipWorldPosition();
        if (direction.sqrMagnitude < 0.000001f)
            return remoteSpringTargetWorld;

        return remoteSpringTargetWorld + direction.normalized * remoteLeadDistance;
    }

    private Vector3 GetBoardNormalFacingStylus(Vector2Int cell, Vector3 surfacePoint)
    {
        if (!IsCalibrated || unityBoard == null)
            return Vector3.forward;

        float scale = Mathf.Max(1f, unityBoard.boardSize - 1f);
        float u = Mathf.Clamp01(cell.x / scale);
        float v = Mathf.Clamp01(cell.y / scale);
        Vector3 tangentU = BilinearDerivativeU(corners[0], corners[1], corners[2], corners[3], v);
        Vector3 tangentV = BilinearDerivativeV(corners[0], corners[1], corners[2], corners[3], u);
        Vector3 normal = Vector3.Cross(tangentU, tangentV);
        if (normal.sqrMagnitude <= 0.00000001f)
            return Vector3.forward;

        normal.Normalize();
        Vector3 stylusSide = GetHapticTipWorldPosition() - surfacePoint;
        if (Vector3.Dot(stylusSide, normal) < 0f)
            normal = -normal;

        return normal;
    }

    private void EnableAssistSpring(Vector3 target, float magnitude)
    {
        if (assistSpringAnchor == null)
            assistSpringAnchor = new GameObject("GomokuAssistSpringAnchor");

        assistSpringAnchor.transform.position = target;

        if (hapticPlugin == null)
            return;

        hapticPlugin.SpringAnchorObj = assistSpringAnchor;
        hapticPlugin.SpringGMag = magnitude;
        hapticPlugin.EnableSpring();
    }

    private void ClearAssistMove()
    {
        assistMovePending = false;
        assistSuggestionRequesting = false;
        remoteControlActive = false;
        remoteStableTimer = 0f;
        remoteAnchorWorld = Vector3.zero;
        remoteSpringTargetWorld = Vector3.zero;
        remoteBoardNormalWorld = Vector3.forward;
        ClearSharedXaiState(true, false);

        if (hapticPlugin != null)
            hapticPlugin.DisableSpring();
    }

    private void UpdateUnityBoardSuggestionVisibility()
    {
        if (unityBoard == null)
            return;

        unityBoard.showApiSuggestionMarker = !IsSharedXaiMode();
        if (!unityBoard.showApiSuggestionMarker)
            unityBoard.ClearSuggestionMarker();
    }

    private bool CanAcceptTouch()
    {
        if (Time.time < inputReadyTime)
            return false;

        if (Time.time - lastTouchTime < touchDebounceSeconds)
            return false;

        lastTouchTime = Time.time;
        return true;
    }

    private bool CanAcceptUndo()
    {
        if (Time.time < inputReadyTime)
            return false;

        if (Time.time - lastUndoTime < undoDebounceSeconds)
            return false;

        lastUndoTime = Time.time;
        return true;
    }

    private bool WasKeyPressed(KeyCode key)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return false;

        switch (key)
        {
            case KeyCode.Space:
                return keyboard.spaceKey.wasPressedThisFrame;
            case KeyCode.R:
                return keyboard.rKey.wasPressedThisFrame;
            case KeyCode.S:
                return keyboard.sKey.wasPressedThisFrame;
            case KeyCode.T:
                return keyboard.tKey.wasPressedThisFrame;
            case KeyCode.N:
                return keyboard.nKey.wasPressedThisFrame;
            case KeyCode.F:
                return keyboard.fKey.wasPressedThisFrame;
            case KeyCode.C:
                return keyboard.cKey.wasPressedThisFrame;
            case KeyCode.Backspace:
                return keyboard.backspaceKey.wasPressedThisFrame;
            case KeyCode.Alpha0:
                return keyboard.digit0Key.wasPressedThisFrame || keyboard.numpad0Key.wasPressedThisFrame;
            case KeyCode.Alpha1:
                return keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame;
            case KeyCode.Alpha2:
                return keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame;
            case KeyCode.Alpha3:
                return keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame;
            case KeyCode.Alpha4:
                return keyboard.digit4Key.wasPressedThisFrame || keyboard.numpad4Key.wasPressedThisFrame;
            case KeyCode.Alpha5:
                return keyboard.digit5Key.wasPressedThisFrame || keyboard.numpad5Key.wasPressedThisFrame;
            case KeyCode.Alpha6:
                return keyboard.digit6Key.wasPressedThisFrame || keyboard.numpad6Key.wasPressedThisFrame;
            case KeyCode.Alpha7:
                return keyboard.digit7Key.wasPressedThisFrame || keyboard.numpad7Key.wasPressedThisFrame;
            case KeyCode.Alpha8:
                return keyboard.digit8Key.wasPressedThisFrame || keyboard.numpad8Key.wasPressedThisFrame;
            default:
                return false;
        }
#else
        return Input.GetKeyDown(key);
#endif
    }

    private string GetCalibrationStorageKey()
    {
        return enableTipOffsetCorrection
            ? calibrationPrefsKey + TipCorrectedBoardCalibrationSuffix
            : calibrationPrefsKey;
    }

    private bool TryLoadCalibration()
    {
        string storageKey = GetCalibrationStorageKey();
        if (!PlayerPrefs.HasKey(storageKey + ".valid"))
        {
            if (TryLoadLegacyCalibration())
            {
                SaveCalibration();
                return true;
            }

            return false;
        }

        for (int i = 0; i < 4; i++)
        {
            string prefix = storageKey + "." + i;
            if (!PlayerPrefs.HasKey(prefix + ".x") ||
                !PlayerPrefs.HasKey(prefix + ".y") ||
                !PlayerPrefs.HasKey(prefix + ".z"))
            {
                return false;
            }

            corners[i] = new Vector3(
                PlayerPrefs.GetFloat(prefix + ".x"),
                PlayerPrefs.GetFloat(prefix + ".y"),
                PlayerPrefs.GetFloat(prefix + ".z"));
            hasCorner[i] = true;
            CreateOrMoveMarker(i);
        }

        calibrationIndex = 4;
        loadedSavedCalibration = true;
        string savedAtUtc = PlayerPrefs.GetString(storageKey + SharedCalibrationSavedAtSuffix, "unknown");
        Debug.Log("[Calibration] Loaded latest shared Exp1/Exp2 board calibration. saved_at_utc=" + savedAtUtc);
        return true;
    }

    private void SaveCalibration()
    {
        if (!IsCalibrated)
            return;

        string storageKey = GetCalibrationStorageKey();
        for (int i = 0; i < 4; i++)
        {
            string prefix = storageKey + "." + i;
            PlayerPrefs.SetFloat(prefix + ".x", corners[i].x);
            PlayerPrefs.SetFloat(prefix + ".y", corners[i].y);
            PlayerPrefs.SetFloat(prefix + ".z", corners[i].z);
        }

        PlayerPrefs.SetInt(storageKey + ".valid", 1);
        PlayerPrefs.SetString(storageKey + SharedCalibrationSavedAtSuffix, System.DateTime.UtcNow.ToString("o"));
        PlayerPrefs.Save();
        loadedSavedCalibration = true;
        Debug.Log("[Calibration] Saved latest shared Exp1/Exp2 board calibration.");
    }

    private bool TryLoadLegacyCalibration()
    {
        string storageKey = GetCalibrationStorageKey();
        if (!PlayerPrefs.HasKey(storageKey))
            return false;

        string value = PlayerPrefs.GetString(storageKey, string.Empty);
        string[] parts = value.Split(',');
        if (parts.Length != 12)
            return false;

        for (int i = 0; i < 4; i++)
        {
            if (!float.TryParse(parts[i * 3], out corners[i].x) ||
                !float.TryParse(parts[i * 3 + 1], out corners[i].y) ||
                !float.TryParse(parts[i * 3 + 2], out corners[i].z))
            {
                return false;
            }

            hasCorner[i] = true;
            CreateOrMoveMarker(i);
        }

        calibrationIndex = 4;
        loadedSavedCalibration = true;
        Debug.Log("[Calibration] Loaded legacy saved calibration.");
        return true;
    }

    private IEnumerator CheckAiServerLoop()
    {
        WaitForSeconds wait = new WaitForSeconds(Mathf.Max(0.5f, aiStatusCheckInterval));

        while (true)
        {
            yield return CheckAiServerOnce();
            UpdateStatusText();
            yield return wait;
        }
    }

    private IEnumerator CheckAiServerOnce()
    {
        string url;
        if (unityBoard != null && unityBoard.api != null)
        {
            aiServerUrl = NormalizeAiServerUrl(unityBoard.api.serverUrl);
            url = unityBoard.api.GetStatusUrl();
        }
        else
        {
            aiServerUrl = NormalizeAiServerUrl(aiServerUrl);
            url = aiServerUrl;
        }

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 3;
            yield return request.SendWebRequest();

            aiServerConnected = request.result == UnityWebRequest.Result.Success;
            aiServerStatus = aiServerConnected
                ? "CONNECTED"
                : "NOT CONNECTED (" + request.responseCode + " " + request.error + ")";
            aiEngineStatus = aiServerConnected
                ? BuildAiEngineStatus(request.downloadHandler.text)
                : "UNKNOWN";
        }
    }

    private string BuildAiEngineStatus(string responseText)
    {
        string fallback = GetConfiguredAiModeLabel();
        if (string.IsNullOrWhiteSpace(responseText))
            return fallback;

        responseText = responseText.Trim();
        if (!responseText.StartsWith("{"))
            return fallback;

        try
        {
            AiStatusResponse response = JsonUtility.FromJson<AiStatusResponse>(responseText);
            if (response == null)
                return fallback;

            string engine = FirstNonEmpty(response.engine, response.model_type, response.model, response.ai_label);
            if (response.mock_mode || string.Equals(engine, "mock", System.StringComparison.OrdinalIgnoreCase))
                return "MOCK";

            if (string.Equals(engine, "rapfi", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(engine, "rapfi_stateless", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(engine, "Rapfi", System.StringComparison.OrdinalIgnoreCase))
            {
                return response.engine_alive ? "RAPFI (alive)" : "RAPFI";
            }

            if (!string.IsNullOrWhiteSpace(engine))
                return engine.ToUpperInvariant();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[Gomoku] Could not parse AI status response: " + ex.Message);
        }

        return fallback;
    }

    private string GetConfiguredAiModeLabel()
    {
        if (unityBoard == null || unityBoard.api == null)
            return "UNKNOWN";

        switch (unityBoard.api.apiMode)
        {
            case GomokuApiClient.ApiMode.RapfiStateless:
                return "RAPFI API";
            case GomokuApiClient.ApiMode.LegacyStateful:
                return "LEGACY API";
            default:
                return unityBoard.api.apiMode.ToString().ToUpperInvariant();
        }
    }

    private string FirstNonEmpty(params string[] values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(values[i]))
                return values[i].Trim();
        }

        return string.Empty;
    }

    private string NormalizeAiServerUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            url = "http://127.0.0.1:5000";

        url = url.Trim().TrimEnd('/');

        return url;
    }

    private void EnsureUiInputModule()
    {
#if ENABLE_INPUT_SYSTEM
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            eventSystem = FindFirstObjectByType<EventSystem>();

        if (eventSystem == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
            eventSystem = eventSystemObject.GetComponent<EventSystem>();
        }

        UnityEngine.InputSystem.UI.InputSystemUIInputModule inputSystemModule =
            eventSystem.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        if (inputSystemModule == null)
            inputSystemModule = eventSystem.gameObject.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        inputSystemModule.enabled = true;

        StandaloneInputModule[] modules = FindObjectsByType<StandaloneInputModule>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (StandaloneInputModule module in modules)
        {
            if (module != null && module.enabled)
            {
                module.enabled = false;
                Debug.Log("[Gomoku] Disabled StandaloneInputModule because this project uses the Input System package.");
            }
        }
#else
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            eventSystem = FindFirstObjectByType<EventSystem>();

        if (eventSystem == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
            eventSystem = eventSystemObject.GetComponent<EventSystem>();
        }

        StandaloneInputModule standaloneModule = eventSystem.GetComponent<StandaloneInputModule>();
        if (standaloneModule == null)
            standaloneModule = eventSystem.gameObject.AddComponent<StandaloneInputModule>();
        standaloneModule.enabled = true;
#endif
    }

    private Vector2 StylusPositionToBoardUV(Vector3 stylusPosition)
    {
        Vector3 bottomLeft = corners[(int)CalibrationCorner.BottomLeft];
        Vector3 bottomRight = corners[(int)CalibrationCorner.BottomRight];
        Vector3 topRight = corners[(int)CalibrationCorner.TopRight];
        Vector3 topLeft = corners[(int)CalibrationCorner.TopLeft];

        Vector2 uv = new Vector2(0.5f, 0.5f);

        for (int i = 0; i < 8; i++)
        {
            Vector3 point = Bilinear(bottomLeft, bottomRight, topRight, topLeft, uv.x, uv.y);
            Vector3 error = stylusPosition - point;
            Vector3 du = BilinearDerivativeU(bottomLeft, bottomRight, topRight, topLeft, uv.y);
            Vector3 dv = BilinearDerivativeV(bottomLeft, bottomRight, topRight, topLeft, uv.x);

            float a = Vector3.Dot(du, du);
            float b = Vector3.Dot(du, dv);
            float c = Vector3.Dot(dv, dv);
            float e = Vector3.Dot(du, error);
            float f = Vector3.Dot(dv, error);
            float det = a * c - b * b;

            if (Mathf.Abs(det) < 0.000001f)
                break;

            uv.x += (c * e - b * f) / det;
            uv.y += (a * f - b * e) / det;
            uv.x = Mathf.Clamp01(uv.x);
            uv.y = Mathf.Clamp01(uv.y);
        }

        return uv;
    }

    private static Vector3 Bilinear(Vector3 bottomLeft, Vector3 bottomRight, Vector3 topRight, Vector3 topLeft, float u, float v)
    {
        Vector3 bottom = Vector3.Lerp(bottomLeft, bottomRight, u);
        Vector3 top = Vector3.Lerp(topLeft, topRight, u);
        return Vector3.Lerp(bottom, top, v);
    }

    private static Vector3 BilinearDerivativeU(Vector3 bottomLeft, Vector3 bottomRight, Vector3 topRight, Vector3 topLeft, float v)
    {
        return Vector3.Lerp(bottomRight - bottomLeft, topRight - topLeft, v);
    }

    private static Vector3 BilinearDerivativeV(Vector3 bottomLeft, Vector3 bottomRight, Vector3 topRight, Vector3 topLeft, float u)
    {
        return Vector3.Lerp(topLeft - bottomLeft, topRight - bottomRight, u);
    }

    private void CreateOrMoveMarker(int index)
    {
        if (!showCalibrationMarkers)
        {
            DestroyCalibrationMarker(index);
            return;
        }

        if (markers[index] == null)
        {
            markers[index] = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            markers[index].name = "Calibration_" + (CalibrationCorner)index;
            markers[index].transform.localScale = Vector3.one * markerSize;

            Renderer renderer = markers[index].GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material = new Material(Shader.Find("Standard"));
                renderer.material.color = markerColors[index];
            }

            Collider collider = markers[index].GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
        }

        markers[index].transform.position = corners[index];
    }

    private void DestroyCalibrationMarker(int index)
    {
        if (markers[index] == null)
            return;

        Destroy(markers[index]);
        markers[index] = null;
    }

    private void DrawCalibrationFrame()
    {
        Debug.DrawLine(corners[0], corners[1], Color.green);
        Debug.DrawLine(corners[1], corners[2], Color.green);
        Debug.DrawLine(corners[2], corners[3], Color.green);
        Debug.DrawLine(corners[3], corners[0], Color.green);
    }

    private void OnGUI()
    {
        if (!showDebugUI)
            return;

        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.fontSize = 22;
        style.normal.textColor = Color.white;

        string nextCorner = IsCalibrated ? "DONE" : ((CalibrationCorner)calibrationIndex).ToString();
        string text =
            "[Phantom Virtual Touch Gomoku]\n" +
            $"Stylus: {(stylusTip != null ? "YES" : "NO")}\n" +
            $"Board: {(unityBoard != null ? "YES" : "NO")}\n" +
            $"Next calibration corner: {nextCorner}\n" +
            $"Calibrated: {(IsCalibrated ? "YES" : "NO")}\n";

        if (IsCalibrated)
        {
            text += $"UV: {currentUV}\n";
            text += $"Cell: col={currentCell.x}, row={currentCell.y}\n";
            text += "Modes: 0 baseline touch, 1 remote control, 2 asymmetric bimanual. N starts a new game. R recalibrates.\n";
        }
        else
        {
            text += "Touch corners: bottom-left, bottom-right, top-right, top-left.\n";
        }

        GUI.Label(new Rect(30, 30, 760, 260), text, style);
    }
}
