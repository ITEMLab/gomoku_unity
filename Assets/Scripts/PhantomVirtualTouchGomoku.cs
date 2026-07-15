using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System.Collections;
using System;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class PhantomVirtualTouchToGomoku : MonoBehaviour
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

    private enum ForceTestDirection
    {
        Attractive = 0,
        Repulsive = 1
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
    public KeyCode practiceModeKey = KeyCode.Alpha0;
    public KeyCode manualModeKey = KeyCode.Alpha1;
    public KeyCode aiAssistModeKey = KeyCode.Alpha2;
    public KeyCode remoteControlModeKey = KeyCode.Alpha3;
    public KeyCode sharedXaiModeKey = KeyCode.Alpha4;
    public KeyCode xaiBlockModeKey = KeyCode.Alpha5;
    public KeyCode xaiAttractModeKey = KeyCode.Alpha6;
    public KeyCode xaiHapticBlockModeKey = KeyCode.Alpha7;
    public KeyCode xaiHapticAttractModeKey = KeyCode.Alpha8;
    public KeyCode explicitXaiOnlyModeKey = KeyCode.Alpha9;
    public KeyCode forceTestModeKey = KeyCode.F11;
    public KeyCode forceTestAttractiveKey = KeyCode.A;
    public KeyCode forceTestRepulsiveKey = KeyCode.R;
    public KeyCode xaiForceVisualizationToggleKey = KeyCode.F;
    public KeyCode xaiMoveMarkerToggleKey = KeyCode.C;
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
    public string experimentParticipantId = "001";
    public int experimentSessionNo = 1;
    public string experimentId = "Exp1";
    public string experimentOrderPos = string.Empty;
    public int experimentRandomSeed;
    public string experimentLogDirectory = @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data";
    public int hapticStreamHz = 100;

    [Header("Screen Controls")]
    public bool showScreenControlButtons = true;
    public RectTransform controlButtonsPanel;

    [Header("Stylus Shadow")]
    public bool stylusShadowVisible = true;
    public Color stylusShadowColor = new Color(0.45f, 0.45f, 0.45f, 0.55f);
    public float stylusShadowSize = 42f;

    [Header("AI Server")]
    public string aiServerUrl = "http://127.0.0.1:5000";
    public float aiStatusCheckInterval = 2f;
    public string calibrationPrefsKey = "PhantomTouchGomokuCalibration";

    [Header("Input Safety")]
    public bool enableScreenTouchInput = true;
    public float startupInputDelay = 1.0f;
    public float touchDebounceSeconds = 0.45f;
    public float undoDebounceSeconds = 0.30f;
    public bool usePressPositionStabilization = true;
    public float pressSampleWindowSeconds = 0.22f;
    public int pressMinimumSamples = 3;
    public float pressOutlierDistance = 0.006f;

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
    public float xaiBlockMaxForce = 0.065f;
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
    public float xaiConflictTimeoutSeconds = 60f;
    public float xaiTimeoutWarningSeconds = 15f;
    public GameObject xaiWinRatePanel;
    public Text xaiWinRateText;
    public GameObject xaiPanel;
    public Text xaiPanelText;
    public GameObject xaiLegendPanel;
    public GameObject xaiTimeoutPanel;
    public Text xaiTimeoutText;

    [Header("Mode 10 Force Test (Developer Only)")]
    [Tooltip("Geomagic Touch continuous-force ceiling. Runtime code hard-caps this at 0.88 N.")]
    [Range(0f, 0.88f)] public float forceTestMaxNewtons = 0.88f;
    public float forceTestRampSeconds = 0.25f;
    [Tooltip("Attractive force is completely disabled inside this radius to prevent direction-flip vibration at the AI target.")]
    [Range(0.05f, 1f)] public float forceTestAttractiveDeadZoneCells = 0.25f;
    [Tooltip("Extra distance required before attractive force re-enables after entering the dead zone.")]
    [Range(0f, 1f)] public float forceTestAttractiveHysteresisCells = 0.15f;
    [Tooltip("Smooths Mode 10 force direction changes without changing the requested force magnitude.")]
    [Range(0.01f, 0.25f)] public float forceTestDirectionSmoothingSeconds = 0.06f;
    [Tooltip("A measured-force excess lasting this long disables Mode 10 until A/R is selected again or a new conflict begins.")]
    [Range(0.02f, 0.5f)] public float forceTestOverLimitGraceSeconds = 0.10f;
    [Tooltip("Optional measured-force tolerance. Keep at zero when 0.88 N must be treated as the sustained upper bound.")]
    [Range(0f, 0.2f)] public float forceTestOverLimitToleranceNewtons = 0f;
    public GameObject forceTestOutputPanel;
    public Text forceTestOutputText;
    public Image forceTestOutputFill;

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
    private int inputMode = 0;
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
    private bool xaiForceMonitorVisible;
    private bool xaiMoveMarkersVisibleInHapticOnly;
    private float xaiConflictStartedAt;
    private float xaiForcePeak;
    private float xaiCurrentSpringMagnitude;
    private ForceTestDirection forceTestDirection = ForceTestDirection.Attractive;
    private float forceTestCurrentNewtons;
    private Vector3 forceTestCommandWorldNewtons;
    private Vector3 forceTestSmoothedWorldDirection;
    private bool forceTestAttractiveSettled;
    private float forceTestOverLimitDuration;
    private bool forceTestSafetyTripped;
    private int xaiTurn = 1;
    private GameObject xaiAiMarker;
    private GameObject xaiUserIntentMarker;
    private GameObject xaiForceFieldMarker;
    private GameObject xaiForceVectorMarker;
    private GameObject experimentSessionPrompt;
    private InputField experimentParticipantInput;
    private InputField experimentSessionInput;
    private RectTransform experimentStartButtonRect;
    private Canvas experimentPromptCanvas;
    private bool experimentPromptActive;
    private bool experimentPromptSubmitting;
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
        ClearForceTestOutput();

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
        UpdateStylusShadow(false);
        UpdateUnityBoardSuggestionVisibility();

        if (popupNewGameButton != null)
        {
            popupNewGameButton.onClick.RemoveListener(OnNewGameClicked);
            popupNewGameButton.onClick.AddListener(OnNewGameClicked);
        }

        EnsureScreenControlButtons();
        EnsureXaiInfoUi();
        SetXaiInfoUiVisible(false);
        ConfigureTipOffsetCalibration();
        ApplyHapticForceOutputForCurrentMode();

        if (!TryLoadCalibration() && autoStartCalibration)
            ResetCalibration(false);

        ConfigureExperimentSession();
        StartCoroutine(CheckAiServerLoop());
        UpdateStatusText();
    }

    private void Update()
    {
        FlushPendingTipCalibrationEvent();

        if (experimentPromptActive)
        {
            ProcessExperimentPromptInput();
            return;
        }

        if (unityBoard == null)
            return;

        ProcessScreenBoardInput();

        if (stylusTip != null)
            RecordPressPositionSample();

        bool forceTestModeShortcutPressed = WasForceTestModeShortcutPressed();

        if (WasKeyPressed(practiceModeKey) && !forceTestModeShortcutPressed)
            SetInputMode(0);

        if (WasKeyPressed(manualModeKey))
            SetInputMode(1);

        if (WasKeyPressed(aiAssistModeKey))
            SetInputMode(2);

        if (WasKeyPressed(remoteControlModeKey))
            SetInputMode(3);

        if (WasKeyPressed(sharedXaiModeKey))
            SetInputMode(4);

        if (WasKeyPressed(xaiBlockModeKey))
            SetInputMode(5);

        if (WasKeyPressed(xaiAttractModeKey))
            SetInputMode(6);

        if (WasKeyPressed(xaiHapticBlockModeKey))
            SetInputMode(7);

        if (WasKeyPressed(xaiHapticAttractModeKey))
            SetInputMode(8);

        if (WasKeyPressed(explicitXaiOnlyModeKey))
            SetInputMode(9);

        if (forceTestModeShortcutPressed || WasKeyPressed(forceTestModeKey))
            SetInputMode(10);

        if (inputMode == 10)
        {
            if (WasKeyPressed(forceTestAttractiveKey))
                SetForceTestDirection(ForceTestDirection.Attractive);
            else if (WasKeyPressed(forceTestRepulsiveKey))
                SetForceTestDirection(ForceTestDirection.Repulsive);
        }

        if (WasKeyPressed(xaiForceVisualizationToggleKey))
            ToggleXaiForceVisualization();

        if (WasKeyPressed(xaiMoveMarkerToggleKey))
            ToggleHapticOnlyXaiMoveMarkers();

        if ((inputMode != 10 && WasKeyPressed(resetCalibrationKey)) || WasKeyPressed(resetCalibrationAltKey))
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
        UpdateRemoteControlMode();
        UpdateForceTestOutputUi();
        SampleHapticStream();
        UpdateStatusText();

        DrawCalibrationFrame();
    }

    private void LateUpdate()
    {
        if (inputMode != 3 || !lockRemoteStylusVisualRotation || stylusTip == null)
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

    private Vector3 GetHapticTipWorldPosition()
    {
        if (enableTipOffsetCorrection && hapticPlugin != null && hapticPlugin.TipOffsetCorrectionEnabled)
            return hapticPlugin.GetTipPositionWorld();

        return stylusTip != null ? stylusTip.position : Vector3.zero;
    }

    private void ConfigureExperimentSession()
    {
        if (!experimentLoggingEnabled)
        {
            experimentSessionInitialized = false;
            return;
        }

        if (promptExperimentSessionOnStart)
            ShowExperimentSessionPrompt();
        else
            BeginExperimentSession(experimentParticipantId, experimentSessionNo);
    }

    private void ShowExperimentSessionPrompt()
    {
        Canvas canvas = GetMainCanvas();
        if (canvas == null)
        {
            BeginExperimentSession(experimentParticipantId, experimentSessionNo);
            return;
        }

        EnsureUiInputModule();
        experimentPromptActive = true;
        experimentPromptSubmitting = false;
        experimentPromptCanvas = canvas;

        experimentSessionPrompt = new GameObject("Exp1ExperimentSessionPrompt", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        experimentSessionPrompt.transform.SetParent(canvas.transform, false);
        experimentSessionPrompt.transform.SetAsLastSibling();

        RectTransform overlayRect = experimentSessionPrompt.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;

        Image overlayImage = experimentSessionPrompt.GetComponent<Image>();
        overlayImage.color = new Color(0f, 0f, 0f, 0.58f);
        overlayImage.raycastTarget = true;

        GameObject panel = new GameObject("PromptPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(experimentSessionPrompt.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        panelRect.sizeDelta = new Vector2(460f, 310f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.96f, 0.96f, 0.98f, 0.98f);
        panelImage.raycastTarget = false;

        CreatePromptText(panelRect, "Title", "Exp1 로그 정보 입력", new Vector2(0f, -28f), new Vector2(400f, 42f), 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.black);
        CreatePromptText(panelRect, "ParticipantLabel", "피험자 번호", new Vector2(-110f, -88f), new Vector2(160f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleRight, Color.black);
        CreatePromptText(panelRect, "SessionLabel", "세션 번호", new Vector2(-110f, -144f), new Vector2(160f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleRight, Color.black);

        experimentParticipantInput = CreatePromptInput(panelRect, "ParticipantInput", "001", new Vector2(88f, -88f));
        experimentSessionInput = CreatePromptInput(panelRect, "SessionInput", "1", new Vector2(88f, -144f));

        Button startButton = CreatePromptButton(panelRect, "StartButton", "시작", new Vector2(0f, -218f), new Vector2(160f, 44f));
        startButton.onClick.AddListener(ConfirmExperimentSessionPrompt);
        experimentStartButtonRect = startButton.transform as RectTransform;

        CreatePromptText(panelRect, "Hint", "비워두면 기본값 001 / 1로 저장됩니다.", new Vector2(0f, -270f), new Vector2(410f, 28f), 15, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.25f, 0.25f, 0.25f, 1f));
    }

    private void ConfirmExperimentSessionPrompt()
    {
        if (!experimentPromptActive || experimentPromptSubmitting)
            return;

        experimentPromptSubmitting = true;
        string participant = experimentParticipantInput != null ? experimentParticipantInput.text : string.Empty;
        string sessionText = experimentSessionInput != null ? experimentSessionInput.text : string.Empty;
        int sessionNo;
        if (!int.TryParse(string.IsNullOrWhiteSpace(sessionText) ? "1" : sessionText.Trim(), out sessionNo))
            sessionNo = 1;

        BeginExperimentSession(participant, sessionNo);

        if (experimentSessionPrompt != null)
            Destroy(experimentSessionPrompt);

        experimentSessionPrompt = null;
        experimentParticipantInput = null;
        experimentSessionInput = null;
        experimentStartButtonRect = null;
        experimentPromptCanvas = null;
        experimentPromptActive = false;
        inputReadyTime = Time.time + startupInputDelay;
    }

    private void ProcessExperimentPromptInput()
    {
        if (experimentPromptSubmitting || experimentStartButtonRect == null)
            return;

#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null &&
            (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
        {
            ConfirmExperimentSessionPrompt();
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame &&
            IsScreenPointInsideExperimentStartButton(mouse.position.ReadValue()))
        {
            ConfirmExperimentSessionPrompt();
            return;
        }

        Pen pen = Pen.current;
        if (pen != null && pen.tip.wasPressedThisFrame &&
            IsScreenPointInsideExperimentStartButton(pen.position.ReadValue()))
        {
            ConfirmExperimentSessionPrompt();
            return;
        }

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            foreach (UnityEngine.InputSystem.Controls.TouchControl touch in touchscreen.touches)
            {
                if (touch.press.wasPressedThisFrame &&
                    IsScreenPointInsideExperimentStartButton(touch.position.ReadValue()))
                {
                    ConfirmExperimentSessionPrompt();
                    return;
                }
            }
        }
#else
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            ConfirmExperimentSessionPrompt();
            return;
        }

        if (Input.GetMouseButtonDown(0) && IsScreenPointInsideExperimentStartButton(Input.mousePosition))
        {
            ConfirmExperimentSessionPrompt();
            return;
        }

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            if (touch.phase == TouchPhase.Began && IsScreenPointInsideExperimentStartButton(touch.position))
            {
                ConfirmExperimentSessionPrompt();
                return;
            }
        }
#endif
    }

    private bool IsScreenPointInsideExperimentStartButton(Vector2 screenPoint)
    {
        Camera eventCamera = null;
        if (experimentPromptCanvas != null && experimentPromptCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            eventCamera = experimentPromptCanvas.worldCamera;

        return experimentStartButtonRect != null &&
               RectTransformUtility.RectangleContainsScreenPoint(experimentStartButtonRect, screenPoint, eventCamera);
    }

    private Text CreatePromptText(RectTransform parent, string name, string value, Vector2 position, Vector2 size, int fontSize, FontStyle style, TextAnchor alignment, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Text text = obj.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = color;
        text.text = value;
        text.raycastTarget = false;
        return text;
    }

    private InputField CreatePromptInput(RectTransform parent, string name, string placeholderText, Vector2 position)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(190f, 38f);

        Image image = obj.GetComponent<Image>();
        image.color = Color.white;
        image.raycastTarget = true;

        GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(obj.transform, false);
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(12f, 4f);
        textRect.offsetMax = new Vector2(-12f, -4f);

        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 20;
        text.alignment = TextAnchor.MiddleLeft;
        text.color = Color.black;
        text.supportRichText = false;

        GameObject placeholderObject = new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        placeholderObject.transform.SetParent(obj.transform, false);
        RectTransform placeholderRect = placeholderObject.GetComponent<RectTransform>();
        placeholderRect.anchorMin = Vector2.zero;
        placeholderRect.anchorMax = Vector2.one;
        placeholderRect.offsetMin = new Vector2(12f, 4f);
        placeholderRect.offsetMax = new Vector2(-12f, -4f);

        Text placeholder = placeholderObject.GetComponent<Text>();
        placeholder.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        placeholder.fontSize = 20;
        placeholder.alignment = TextAnchor.MiddleLeft;
        placeholder.color = new Color(0.55f, 0.55f, 0.55f, 0.8f);
        placeholder.text = placeholderText;
        placeholder.raycastTarget = false;

        InputField input = obj.GetComponent<InputField>();
        input.textComponent = text;
        input.placeholder = placeholder;
        input.text = string.Empty;
        input.lineType = InputField.LineType.SingleLine;
        return input;
    }

    private Button CreatePromptButton(RectTransform parent, string name, string label, Vector2 position, Vector2 size)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Image image = obj.GetComponent<Image>();
        image.color = new Color(0.12f, 0.28f, 0.62f, 1f);

        Button button = obj.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(0.18f, 0.38f, 0.78f, 1f);
        colors.pressedColor = new Color(0.07f, 0.18f, 0.46f, 1f);
        button.colors = colors;

        Text buttonText = CreatePromptText(rect, "Text", label, Vector2.zero, size, 21, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        RectTransform textRect = buttonText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.anchoredPosition = Vector2.zero;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        return button;
    }

    private void BeginExperimentSession(string participantId, int sessionNo)
    {
        experimentParticipantId = string.IsNullOrWhiteSpace(participantId) ? "001" : participantId.Trim();
        experimentSessionNo = Mathf.Max(1, sessionNo);
        if (string.IsNullOrWhiteSpace(experimentId))
            experimentId = "Exp1";

        if (unityBoard != null && unityBoard.api != null)
            unityBoard.api.SetExperimentSession(experimentParticipantId, experimentSessionNo);

        if (experimentLogger == null)
            experimentLogger = FindFirstObjectByType<GomokuExperimentLogger>();

        if (experimentLogger == null)
        {
            GameObject loggerObject = new GameObject("GomokuExperimentLogger");
            experimentLogger = loggerObject.AddComponent<GomokuExperimentLogger>();
        }

        experimentLogger.loggingEnabled = experimentLoggingEnabled;
        experimentLogger.initializeOnAwake = false;
        experimentLogger.experimentId = experimentId;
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
            "{\"experiment_id\":\"" + EscapeLogString(experimentId) +
            "\",\"participant_id\":\"" + EscapeLogString(GomokuExperimentLogger.BuildParticipantCode(experimentParticipantId)) +
            "\",\"session_no\":" + experimentSessionNo +
            ",\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"}");

        Debug.Log($"[Gomoku][Exp1] Logging to {experimentLogger.SessionLogDirectory}");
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

        Vector3 position = stylusTip.position;
        Vector3 velocity = Vector3.zero;
        if (lastHapticSampleTime >= 0f && Time.time > lastHapticSampleTime)
            velocity = (position - lastHapticSamplePosition) / Mathf.Max(0.0001f, Time.time - lastHapticSampleTime);

        Vector3 commandedForce = Vector3.zero;
        bool forceActive = false;
        if (IsForceTestMode())
        {
            commandedForce = forceTestCommandWorldNewtons;
            forceActive = commandedForce.sqrMagnitude > 0.00000001f;
        }
        else if (hapticPlugin != null && hapticPlugin.ForceOutputEnabled && hapticPlugin.SpringAnchorObj != null)
        {
            Vector3 delta = hapticPlugin.SpringAnchorObj.transform.position - GetHapticTipWorldPosition();
            commandedForce = delta.normalized * hapticPlugin.SpringGMag;
            forceActive = hapticPlugin.SpringGMag > 0f;
        }

        int targetX = assistTargetCell.x;
        int targetY = assistTargetCell.y;
        Vector3 tipDeviceMm = hapticPlugin != null ? hapticPlugin.TipPositionDeviceMm : Vector3.zero;
        Vector3 actualForceNewtons = hapticPlugin != null ? hapticPlugin.CurrentForce : Vector3.zero;
        experimentLogger.LogHapticSample(position, velocity, commandedForce, forceActive, targetX, targetY,
            experimentMoveNo, tipDeviceMm, actualForceNewtons);

        lastHapticSamplePosition = position;
        lastHapticSampleTime = Time.time;
        nextHapticSampleTime = Time.time + period;
    }

    private string GetXaiCondition()
    {
        return IsSharedXaiMode() ? "on" : "off";
    }

    private string GetHapticCondition()
    {
        switch (inputMode)
        {
            case 2:
                return "assist";
            case 3:
                return "remote";
            case 5:
            case 7:
                return "block";
            case 6:
            case 8:
                return "attract";
            case 10:
                return forceTestDirection == ForceTestDirection.Attractive
                    ? "force_test_attractive_0.88N"
                    : "force_test_repulsive_0.88N";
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
            PlaceSharedXaiOrCurrentMove();
            return;
        }

        if (inputMode == 3)
        {
            Debug.Log("[Gomoku] Button 1 ignored in Mode 3 Remote Control. The AI move is placed automatically after the device reaches the target.");
            return;
        }

        if (inputMode == 2)
        {
            PlaceAssistOrCurrentMove();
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

    public void TriggerForceTestAttractive()
    {
        SetForceTestDirection(ForceTestDirection.Attractive);
    }

    public void TriggerForceTestRepulsive()
    {
        SetForceTestDirection(ForceTestDirection.Repulsive);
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

        Transform existing = canvas.transform.Find("GomokuControlButtons");
        if (existing != null)
        {
            controlButtonsPanel = existing as RectTransform;
            SetRuntimeControlButtonLabel("TouchPlace", "T Stylus");
            SetRuntimeControlButtonLabel("Suggest", "S Shadow");
            return;
        }

        GameObject panel = new GameObject("GomokuControlButtons", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(canvas.transform, false);
        controlButtonsPanel = panel.GetComponent<RectTransform>();
        controlButtonsPanel.anchorMin = new Vector2(0f, 0f);
        controlButtonsPanel.anchorMax = new Vector2(0f, 0f);
        controlButtonsPanel.pivot = new Vector2(0f, 0f);
        controlButtonsPanel.anchoredPosition = new Vector2(24f, 24f);
        controlButtonsPanel.sizeDelta = new Vector2(850f, 150f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.025f, 0.028f, 0.032f, 0.86f);
        panelImage.raycastTarget = true;

        Vector2 modeSize = new Vector2(68f, 30f);
        Vector2 actionSize = new Vector2(86f, 32f);
        float left = 14f;
        float top = -14f;
        float gap = 6f;
        int[] modeValues = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
        string[] modeLabels = { "0 Practice", "1 Manual", "2 Assist", "3 Remote", "4 XAI", "5 Block", "6 Attract", "7 H-Block", "8 H-Attr", "9 XAI", "10 Force" };

        for (int i = 0; i < modeValues.Length; i++)
        {
            int mode = modeValues[i];
            Button button = CreateRuntimeControlButton("Mode" + mode, modeLabels[i], new Vector2(left + i * (modeSize.x + gap), top), modeSize);
            button.onClick.AddListener(() => SetInputModeFromButton(mode));
        }

        CreateRuntimeControlButton("StylusLowerButton", "T Stylus", new Vector2(left, -54f), actionSize).onClick.AddListener(TriggerToggleStylusLowerButtonTouch);
        CreateRuntimeControlButton("Undo", "Undo", new Vector2(left + 1f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerUndo);
        CreateRuntimeControlButton("Suggest", "S Shadow", new Vector2(left + 2f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerToggleStylusShadow);
        CreateRuntimeControlButton("NewGame", "N New", new Vector2(left + 3f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerNewGame);
        CreateRuntimeControlButton("ResetCalibration", "R Calib", new Vector2(left + 4f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerResetCalibration);
        CreateRuntimeControlButton("ForceVisualization", "F Force", new Vector2(left, -94f), actionSize).onClick.AddListener(TriggerToggleXaiForceVisualization);
        CreateRuntimeControlButton("MoveMarkers", "C Marks", new Vector2(left + 1f * (actionSize.x + gap), -94f), actionSize).onClick.AddListener(TriggerToggleHapticOnlyXaiMoveMarkers);
        CreateRuntimeControlButton("ForceTestAttractive", "A Attr", new Vector2(left + 2f * (actionSize.x + gap), -94f), actionSize).onClick.AddListener(TriggerForceTestAttractive);
        CreateRuntimeControlButton("ForceTestRepulsive", "R Rep", new Vector2(left + 3f * (actionSize.x + gap), -94f), actionSize).onClick.AddListener(TriggerForceTestRepulsive);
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

                handled = TryHandleScreenBoardTouch(touch.position.ReadValue(), null);
                if (handled)
                    break;
            }
        }

        if (handled)
            return;

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            TryHandleScreenBoardTouch(mouse.position.ReadValue(), null);
#else
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began)
                    continue;

                handled = TryHandleScreenBoardTouch(touch.position, null);
                if (handled)
                    break;
            }
        }

        if (!handled && Input.GetMouseButtonDown(0))
            TryHandleScreenBoardTouch(Input.mousePosition, null);
#endif
    }

    private bool TryHandleScreenBoardTouch(Vector2 screenPosition, Camera eventCamera)
    {
        if (lastScreenTouchFrame == Time.frameCount)
            return false;

        if (unityBoard == null || !unityBoard.TryScreenPointToCell(screenPosition, eventCamera, out Vector2Int cell, out Vector2 uv))
            return false;

        lastScreenTouchFrame = Time.frameCount;
        HandleBoardCellTouch(cell, uv, "ScreenTouch");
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

        if (inputMode == 2)
        {
            PlaceAssistOrCurrentCell(sourceLabel);
            return;
        }

        if (inputMode == 3)
        {
            ClearAssistMove();
            waitingForOpponentAi = unityBoard.useApi;
        }

        PlaceCurrentCell(sourceLabel);
    }

    private void PlaceCurrentCell(string sourceLabel)
    {
        int col = currentCell.x;
        int row = currentCell.y;
        Debug.Log($"[{sourceLabel}] Place move at row={row}, col={col}, uv={currentUV}");
        LogHumanMoveEvent(sourceLabel, row, col, "manual");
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
        ResetCalibration(true);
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
            PlayerPrefs.DeleteKey(calibrationPrefsKey);
            PlayerPrefs.DeleteKey(calibrationPrefsKey + ".valid");
            for (int i = 0; i < 4; i++)
            {
                string prefix = calibrationPrefsKey + "." + i;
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
        if (experimentPromptActive)
            return;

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
        if (experimentPromptActive)
            return;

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
        unityBoard.NewGame();
        experimentGameNo++;
        experimentMoveNo = 0;
        LogExperimentEvent("new_game", "{\"game_no\":" + experimentGameNo + ",\"mode\":" + inputMode + "}");
        if (inputMode == 2 || inputMode == 3 || IsSharedXaiMode())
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

        experimentMoveNo = Mathf.Max(0, experimentMoveNo - 1);
        LogExperimentEvent("undo", "{\"mode\":" + inputMode + ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"}");

        if (stylusTip != null)
            UpdateCurrentCellFromPosition(GetHapticTipWorldPosition());

        if (unityBoard.gameStatus == "Playing" && unityBoard.IsHumanTurn && (inputMode == 2 || inputMode == 3 || IsSharedXaiMode()))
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
        corners[index] = GetStabilizedPressPosition();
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
        bool hapticOnlyXai = IsHapticOnlyXaiMode();
        string forceTestStatus = IsForceTestMode()
            ? "\nForce test: " + forceTestDirection.ToString().ToUpperInvariant() +
              "   continuous cap=" + GetForceTestMaxNewtons().ToString("0.00") + " N"
            : string.Empty;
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
                ? (hapticOnlyXai ? "Haptic conflict active" : $"XAI conflict AI row={xaiAiCell.y}, col={xaiAiCell.x}")
                : IsSharedXaiMode() && xaiIntentReady
                    ? (hapticOnlyXai ? "Intent marked; press to place" : $"Intent row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}; press to place")
                : remoteControlActive
                ? $"Remote moving row={assistTargetCell.y}, col={assistTargetCell.x}"
                : assistMovePending
                    ? $"Guiding row={assistTargetCell.y}, col={assistTargetCell.x}"
                : IsSharedXaiMode() && xaiSuggestionReady
                        ? (hapticOnlyXai ? "Haptic ready; press intent" : $"AI ready row={xaiAiCell.y}, col={xaiAiCell.x}")
                    : "--";

        return
            "Phantom Touch: " + (deviceConnected ? "CONNECTED" : "NOT CONNECTED") + "\n" +
            "Gomoku AI: " + aiServerStatus + "\n" +
            "AI Engine: " + aiEngineStatus + "\n" +
            "AI URL: " + aiServerUrl + "\n" +
            "Game: " + game + "\n" +
            "Mode: " + mode + "\n" +
            "Assist: " + assist + forceTestStatus + "\n" +
            "Calibration saved: " + (loadedSavedCalibration ? "LOADED" : PlayerPrefs.HasKey(calibrationPrefsKey + ".valid") ? "YES" : "--") + "\n" +
            "Calibration 1 bottom-left: " + (hasCorner[0] ? "OK" : "--") + "\n" +
            "Calibration 2 bottom-right: " + (hasCorner[1] ? "OK" : "--") + "\n" +
            "Calibration 3 top-right: " + (hasCorner[2] ? "OK" : "--") + "\n" +
            "Calibration 4 top-left: " + (hasCorner[3] ? "OK" : "--") + "\n" +
            "Stylus lower button: " + (stylusLowerButtonTouchEnabled ? "PLACE ON" : "PLACE OFF") + "\n" +
            "Stylus shadow: " + (stylusShadowVisible ? "ON" : "OFF") + "\n" +
            "Next: " + next + "   Board touch/click: place   T: stylus option   S: shadow   Modes: 0/1/2/3/4/5/6/7/8/9, Shift+0/F11=10   Mode 10: A/R";
    }

    private bool IsSharedXaiMode()
    {
        return inputMode == 0 || (inputMode >= 4 && inputMode <= 10);
    }

    private bool IsForceTestMode()
    {
        return inputMode == 10;
    }

    private bool IsHapticOnlyXaiMode()
    {
        return inputMode == 7 || inputMode == 8;
    }

    private bool ShouldShowExplicitXaiFeedback()
    {
        return IsSharedXaiMode() && !IsHapticOnlyXaiMode();
    }

    private bool ShouldShowXaiMoveMarkers()
    {
        if (!IsSharedXaiMode())
            return false;

        if (ShouldShowExplicitXaiFeedback())
            return true;

        return xaiMoveMarkersVisibleInHapticOnly;
    }

    private bool IsXaiForceFeedbackMode()
    {
        return (inputMode >= 5 && inputMode <= 8) || IsForceTestMode();
    }

    private bool ShouldShowXaiForceVisualization()
    {
        if (IsXaiForceFeedbackMode())
            return xaiForceVisualizationVisible;

        if (inputMode == 0 || inputMode == 9)
            return false;

        return ShouldShowExplicitXaiFeedback();
    }

    private bool IsXaiBlockForceMode()
    {
        return inputMode == 5 || inputMode == 7 ||
               (IsForceTestMode() && forceTestDirection == ForceTestDirection.Repulsive);
    }

    private bool IsXaiAttractForceMode()
    {
        return inputMode == 6 || inputMode == 8 ||
               (IsForceTestMode() && forceTestDirection == ForceTestDirection.Attractive);
    }

    private string GetInputModeLabel()
    {
        switch (inputMode)
        {
            case 0:
                return "0 Practice (No Haptics)";
            case 1:
                return "1 Manual";
            case 2:
                return "2 AI Assist";
            case 3:
                return "3 Remote Control";
            case 4:
                return "4 Shared XAI";
            case 5:
                return "5 XAI Block";
            case 6:
                return "6 XAI Attract";
            case 7:
                return "7 Haptic Block";
            case 8:
                return "8 Haptic Attract";
            case 9:
                return "9 XAI Only";
            case 10:
                return forceTestDirection == ForceTestDirection.Attractive
                    ? "10 Force Test (Attractive, 0.88 N max)"
                    : "10 Force Test (Repulsive, 0.88 N max)";
            default:
                return inputMode.ToString();
        }
    }

    private void SetInputMode(int mode)
    {
        inputMode = Mathf.Clamp(mode, 0, 10);
        ResetForceTestRuntimeState();
        ClearAssistMove();
        ApplyHapticForceOutputForCurrentMode();
        waitingForOpponentAi = false;
        UpdateUnityBoardSuggestionVisibility();
        if (unityBoard != null && unityBoard.IsHumanTurn && (inputMode == 2 || inputMode == 3 || IsSharedXaiMode()))
            RequestAssistTarget();

        LogExperimentEvent("mode_change",
            "{\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) +
            "\",\"xai_cond\":\"" + EscapeLogString(GetXaiCondition()) +
            "\",\"haptic_cond\":\"" + EscapeLogString(GetHapticCondition()) + "\"}");
        UpdateForceTestOutputUi();
        UpdateStatusText();
        Debug.Log($"[Gomoku] Mode {GetInputModeLabel()}.");
    }

    private void ApplyHapticForceOutputForCurrentMode()
    {
        if (hapticPlugin == null)
            return;

        bool forceEnabled = inputMode != 0;
        hapticPlugin.SetForceOutputEnabled(forceEnabled);
        if (!forceEnabled)
            Debug.Log("[Gomoku] Mode 0 Practice: all haptic force output disabled; tracking and touch input remain active.");
    }

    private void SetForceTestDirection(ForceTestDirection direction)
    {
        if (!IsForceTestMode())
            return;

        ResetForceTestRuntimeState();
        ClearForceTestOutput();
        forceTestDirection = direction;
        UpdateExperimentLoggerConditions();

        string directionLabel = direction == ForceTestDirection.Attractive ? "attractive" : "repulsive";
        LogExperimentEvent("force_test_change",
            "{\"mode\":10" +
            ",\"direction\":\"" + directionLabel + "\"" +
            ",\"continuous_force_cap_n\":" + GetForceTestMaxNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");

        Debug.Log($"[Gomoku] Mode 10 {directionLabel.ToUpperInvariant()} selected; continuous force cap={GetForceTestMaxNewtons():0.00} N.");
        if (xaiConflictActive)
            UpdateSharedXaiGuiding();

        UpdateStatusText();
    }

    private void EnsureForceTestOutputUi()
    {
        if (forceTestOutputPanel != null && forceTestOutputText != null && forceTestOutputFill != null)
        {
            PositionForceTestOutputPanelLeftOfBoard();
            return;
        }

        Canvas canvas = GetMainCanvas();
        if (canvas == null)
            return;

        forceTestOutputPanel = new GameObject("ForceTestOutputPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        forceTestOutputPanel.transform.SetParent(canvas.transform, false);

        Image panelImage = forceTestOutputPanel.GetComponent<Image>();
        panelImage.color = new Color(0.02f, 0.025f, 0.03f, 0.94f);
        panelImage.raycastTarget = false;

        forceTestOutputText = CreateXaiPanelText(forceTestOutputPanel.transform, "Text", 24, FontStyle.Bold, TextAnchor.MiddleCenter);
        forceTestOutputText.supportRichText = true;
        forceTestOutputText.horizontalOverflow = HorizontalWrapMode.Wrap;
        forceTestOutputText.verticalOverflow = VerticalWrapMode.Overflow;
        forceTestOutputText.rectTransform.offsetMin = new Vector2(16f, 40f);
        forceTestOutputText.rectTransform.offsetMax = new Vector2(-16f, -8f);

        GameObject barBackground = new GameObject("ForceBarBackground", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        barBackground.transform.SetParent(forceTestOutputPanel.transform, false);
        RectTransform backgroundRect = barBackground.GetComponent<RectTransform>();
        backgroundRect.anchorMin = new Vector2(0f, 0f);
        backgroundRect.anchorMax = new Vector2(1f, 0f);
        backgroundRect.pivot = new Vector2(0.5f, 0f);
        backgroundRect.offsetMin = new Vector2(20f, 14f);
        backgroundRect.offsetMax = new Vector2(-20f, 34f);
        Image backgroundImage = barBackground.GetComponent<Image>();
        backgroundImage.color = new Color(1f, 1f, 1f, 0.16f);
        backgroundImage.raycastTarget = false;

        GameObject fillObject = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillObject.transform.SetParent(barBackground.transform, false);
        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        forceTestOutputFill = fillObject.GetComponent<Image>();
        forceTestOutputFill.color = new Color(0.15f, 0.65f, 1f, 1f);
        forceTestOutputFill.raycastTarget = false;

        PositionForceTestOutputPanelLeftOfBoard();
        forceTestOutputPanel.SetActive(false);
    }

    private void UpdateForceTestOutputUi()
    {
        bool showForceTestDetails = IsForceTestMode();
        bool showExistingModeOutput = inputMode >= 5 && inputMode <= 8 && xaiForceMonitorVisible;
        if (!showForceTestDetails && !showExistingModeOutput)
        {
            if (forceTestOutputPanel != null)
                forceTestOutputPanel.SetActive(false);
            return;
        }

        EnsureForceTestOutputUi();
        if (forceTestOutputPanel == null || forceTestOutputText == null || forceTestOutputFill == null)
            return;

        float actualNewtons = hapticPlugin != null ? Mathf.Max(0f, hapticPlugin.MagForce) : 0f;
        float maxNewtons = GetForceTestMaxNewtons();
        float force01 = maxNewtons > 0.0001f ? Mathf.Clamp01(actualNewtons / maxNewtons) : 0f;
        if (showForceTestDetails)
        {
            float commandedNewtons = forceTestCommandWorldNewtons.magnitude;
            float driverMagnitude = NewtonsToConstantForceMagnitude(commandedNewtons);
            string directionLabel = forceTestDirection == ForceTestDirection.Attractive ? "Attractive" : "Repulsive";
            string safetyText = forceTestSafetyTripped
                ? "\n<size=15><color=#FF6048><b>연속 힘 상한 초과로 안전 정지 · A/R로 재설정</b></color></size>"
                : string.Empty;

            forceTestOutputText.text =
                "<b>현재 디바이스 총 출력 힘</b>\n" +
                "<size=42><b>" + actualNewtons.ToString("0.00") + " N</b></size>\n" +
                "<size=15>" + directionLabel + " · 명령 " + commandedNewtons.ToString("0.00") +
                " N · 드라이버 " + driverMagnitude.ToString("0.000") +
                " · 상한 " + maxNewtons.ToString("0.00") + " N</size>" + safetyText;
        }
        else
        {
            forceTestOutputText.text =
                "<b>현재 디바이스 총 출력 힘</b>\n" +
                "<size=42><b>" + actualNewtons.ToString("0.00") + " N</b></size>\n" +
                "<size=15>" + GetInputModeLabel() + " · 연속 출력 기준 " +
                maxNewtons.ToString("0.00") + " N · F: 숨기기</size>";
        }

        RectTransform fillRect = forceTestOutputFill.rectTransform;
        fillRect.anchorMax = new Vector2(force01, 1f);
        forceTestOutputFill.color = Color.Lerp(
            new Color(0.15f, 0.65f, 1f, 1f),
            new Color(1f, 0.28f, 0.12f, 1f),
            force01);

        PositionForceTestOutputPanelLeftOfBoard();
        forceTestOutputPanel.SetActive(true);
    }

    private void ToggleXaiForceVisualization()
    {
        if (!IsXaiForceFeedbackMode())
            return;

        if (inputMode >= 5 && inputMode <= 8)
        {
            xaiForceMonitorVisible = !xaiForceMonitorVisible;
            xaiForceVisualizationVisible = xaiForceMonitorVisible;
            if (!xaiForceVisualizationVisible)
                ClearXaiForceVisualization();

            UpdateForceTestOutputUi();
            Debug.Log("[Gomoku] Mode " + inputMode + " force visualization and device output monitor " +
                      (xaiForceMonitorVisible ? "shown." : "hidden."));
            return;
        }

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
        if ((inputMode != 2 && inputMode != 3 && !IsSharedXaiMode()) ||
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
        Debug.Log(inputMode == 3 ? "[Gomoku] Requesting remote-control top1 move." : IsSharedXaiMode() ? "[Gomoku] Requesting shared-XAI top1 move." : "[Gomoku] Requesting AI assist top1 move.");
        unityBoard.RequestSuggestion();
    }

    private void OnAssistSuggestionReceived(GomokuApiClient.SuggestionResponse res)
    {
        assistSuggestionRequesting = false;

        if ((inputMode != 2 && inputMode != 3 && !IsSharedXaiMode()) || unityBoard == null || unityBoard.gameStatus != "Playing")
            return;

        if (IsSharedXaiMode())
        {
            StoreSharedXaiSuggestion(res);
            return;
        }

        assistTargetCell = new Vector2Int(res.col, res.row);
        assistTargetWorld = CellToWorldPosition(res.row, res.col);
        assistMovePending = true;

        if (inputMode == 3)
            StartRemoteControlMove();
        else
            EnableAssistSpring(assistTargetWorld, assistSpringMagnitude);

        Debug.Log(inputMode == 3 ? $"[Gomoku] Remote-control target row={res.row}, col={res.col}." : $"[Gomoku] AI assist target row={res.row}, col={res.col}.");
        UpdateStatusText();
    }

    private void OnApiError(string error)
    {
        LogExperimentEvent("api_error", "{\"message\":\"" + EscapeLogString(error) + "\"}");
        ClearAssistMove();
        waitingForOpponentAi = false;
    }

    private void OnHumanMoveUpdated(GomokuApiClient.BoardResponse res)
    {
        if (res != null && res.game_over)
            LogExperimentEvent("game_over", "{\"winner\":" + res.winner + ",\"source\":\"human_move\"}");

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
        if (res != null && res.game_over)
            LogExperimentEvent("game_over", "{\"winner\":" + res.winner + ",\"source\":\"ai_move\"}");

        if ((inputMode == 2 || inputMode == 3 || IsSharedXaiMode()) && unityBoard != null && unityBoard.gameStatus == "Playing")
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
        string outcome;

        if (assistMovePending && Vector3.Distance(pressPosition, assistTargetWorld) <= assistSnapDistance)
        {
            row = assistTargetCell.y;
            col = assistTargetCell.x;
            outcome = "assist_accept";
            Debug.Log($"[Gomoku] AI assist target accepted at row={row}, col={col}.");
        }
        else
        {
            UpdateCurrentCellFromPosition(pressPosition);
            row = currentCell.y;
            col = currentCell.x;
            outcome = "assist_override";
            Debug.Log($"[Gomoku] AI assist overridden. Place current stylus move at row={row}, col={col}.");
        }

        ClearAssistMove();
        waitingForOpponentAi = true;
        LogHumanMoveEvent("Stylus", row, col, outcome);
        unityBoard.PlaceHumanStoneByCell(row, col);

        Debug.Log($"[Gomoku] Mode 2 placed move at row={row}, col={col}.");
    }

    private void PlaceAssistOrCurrentCell(string sourceLabel)
    {
        if (unityBoard == null)
            return;

        int row;
        int col;
        string outcome;

        if (assistMovePending && SameCell(currentCell, assistTargetCell))
        {
            row = assistTargetCell.y;
            col = assistTargetCell.x;
            outcome = "assist_accept";
            Debug.Log($"[Gomoku] AI assist target accepted by {sourceLabel} at row={row}, col={col}.");
        }
        else
        {
            row = currentCell.y;
            col = currentCell.x;
            outcome = "assist_override";
            Debug.Log($"[Gomoku] AI assist overridden by {sourceLabel}. Place selected move at row={row}, col={col}.");
        }

        ClearAssistMove();
        waitingForOpponentAi = true;
        LogHumanMoveEvent(sourceLabel, row, col, outcome);
        unityBoard.PlaceHumanStoneByCell(row, col);

        Debug.Log($"[Gomoku] Mode 2 placed move at row={row}, col={col}.");
    }

    private void StoreSharedXaiSuggestion(GomokuApiClient.SuggestionResponse res)
    {
        if (res == null)
            return;

        xaiSuggestion = res;
        xaiAiCell = new Vector2Int(res.col, res.row);
        xaiTextResponse = res;
        xaiTextCell = xaiAiCell;
        xaiSuggestionReady = true;
        xaiIntentReady = false;
        xaiAiRecommendationEvaluation = null;
        xaiAiRecommendationEvaluationRequesting = false;

        assistTargetCell = xaiAiCell;
        assistTargetWorld = CellToWorldPosition(res.row, res.col);
        assistMovePending = false;
        xaiAiRecommendationEvaluation = null;
        xaiAiRecommendationEvaluationRequesting = false;

        if (ShouldShowExplicitXaiFeedback() && string.IsNullOrWhiteSpace(res.xai_text))
            Debug.LogWarning("[Gomoku] Shared XAI suggestion has no xai_text. Start the server with text/XAI enabled for full explanations.");

        LogExperimentEvent("ai_recommendation",
            "{\"row\":" + res.row +
            ",\"col\":" + res.col +
            ",\"confidence\":" + Normalize01(res.top1_prob).ToString("0.###") +
            ",\"win_rate\":" + Normalize01(res.win_rate).ToString("0.###") +
            ",\"mode\":" + inputMode + "}");
        Debug.Log($"[Gomoku] {GetInputModeLabel()} AI recommendation cached at row={res.row}, col={res.col}, confidence={Normalize01(res.top1_prob):P0}.");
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
            UpdateSharedXaiGuiding();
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
        ResetForceTestRuntimeState();
        xaiTextShown = false;
        assistTargetCell = xaiAiCell;
        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        assistMovePending = true;

        ShowSharedXaiPresentation();
        if (ShouldShowExplicitXaiFeedback())
            RequestSharedXaiAiEvaluation();

        UpdateSharedXaiGuiding();

        Debug.Log($"[Gomoku] {GetInputModeLabel()} conflict: user intent row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}; AI row={xaiAiCell.y}, col={xaiAiCell.x}.");
    }

    private void UpdateSharedXaiGuiding()
    {
        if (!xaiConflictActive)
            return;

        if (!TryBuildSharedXaiForceState(out XaiForceState forceState))
        {
            ClearXaiForceVisualization();
            if (IsForceTestMode())
                ClearForceTestOutput();
            else if (hapticPlugin != null)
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

        if (IsForceTestMode())
        {
            UpdateForceTestOutput(forceState);
            return;
        }

        float targetMagnitude = forceState.magnitude;
        if (hapticPlugin.MaxStiffness > 0)
            targetMagnitude = Mathf.Min(targetMagnitude, (float)hapticPlugin.MaxStiffness);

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

    private float GetForceTestMaxNewtons()
    {
        const float geomagicTouchContinuousLimitNewtons = 0.88f;
        return Mathf.Clamp(forceTestMaxNewtons, 0f, geomagicTouchContinuousLimitNewtons);
    }

    private float GetDevicePeakForceNewtons()
    {
        const float geomagicTouchPeakForceNewtons = 3.3f;
        if (hapticPlugin != null && hapticPlugin.MaxForce > 0.01)
            return (float)hapticPlugin.MaxForce;

        return geomagicTouchPeakForceNewtons;
    }

    private float NewtonsToConstantForceMagnitude(float newtons)
    {
        // Haptics Direct's constant-force magnitude is a normalized 0..1 value,
        // not Newtons. Passing 0.88 directly requests 88% of the 3.3 N peak
        // capability (about 2.9 N) on a Geomagic Touch.
        return Mathf.Clamp01(Mathf.Max(0f, newtons) / Mathf.Max(0.01f, GetDevicePeakForceNewtons()));
    }

    private void ResetForceTestRuntimeState()
    {
        forceTestCurrentNewtons = 0f;
        forceTestCommandWorldNewtons = Vector3.zero;
        forceTestSmoothedWorldDirection = Vector3.zero;
        forceTestAttractiveSettled = false;
        forceTestOverLimitDuration = 0f;
        forceTestSafetyTripped = false;
    }

    private bool ShouldSuppressForceTestAttractive(Vector3 worldDirection)
    {
        if (forceTestDirection != ForceTestDirection.Attractive)
        {
            forceTestAttractiveSettled = false;
            return false;
        }

        float distanceCells = WorldDistanceToCellDistance(worldDirection.magnitude, GetCalibratedCellWorldSize());
        float enterDeadZoneCells = Mathf.Max(xaiAttractStopCells, forceTestAttractiveDeadZoneCells);
        float exitDeadZoneCells = enterDeadZoneCells + Mathf.Max(0f, forceTestAttractiveHysteresisCells);

        if (forceTestAttractiveSettled)
        {
            if (distanceCells >= exitDeadZoneCells)
                forceTestAttractiveSettled = false;
        }
        else if (distanceCells <= enterDeadZoneCells)
        {
            forceTestAttractiveSettled = true;
        }

        return forceTestAttractiveSettled;
    }

    private void UpdateForceTestOutput(XaiForceState forceState)
    {
        if (hapticPlugin == null || stylusTip == null)
        {
            ClearForceTestOutput();
            return;
        }

        float maxNewtons = GetForceTestMaxNewtons();
        if (forceTestSafetyTripped)
        {
            ClearForceTestOutput();
            return;
        }

        float measuredNewtons = Mathf.Max(0f, hapticPlugin.MagForce);
        float measuredLimit = maxNewtons + Mathf.Max(0f, forceTestOverLimitToleranceNewtons);
        if (measuredNewtons > measuredLimit)
        {
            forceTestOverLimitDuration += Time.deltaTime;
            if (forceTestOverLimitDuration >= Mathf.Max(0.02f, forceTestOverLimitGraceSeconds))
            {
                forceTestSafetyTripped = true;
                Debug.LogError($"[Gomoku] Mode 10 safety stop: measured force {measuredNewtons:0.00} N exceeded the {maxNewtons:0.00} N continuous limit. Select A/R again to reset.");
                ClearForceTestOutput();
                return;
            }
        }
        else
        {
            forceTestOverLimitDuration = Mathf.Max(0f, forceTestOverLimitDuration - Time.deltaTime);
        }

        Vector3 worldDirection = forceState.anchorWorld - GetHapticTipWorldPosition();
        if (ShouldSuppressForceTestAttractive(worldDirection))
        {
            // Stop immediately rather than ramping a residual force through the
            // target, where its direction would reverse and cause oscillation.
            ClearForceTestOutput();
            return;
        }

        float targetNewtons = Mathf.Clamp(forceState.magnitude, 0f, maxNewtons);
        float rampSeconds = Mathf.Max(0.01f, forceTestRampSeconds);
        forceTestCurrentNewtons = Mathf.MoveTowards(
            forceTestCurrentNewtons,
            targetNewtons,
            maxNewtons / rampSeconds * Time.deltaTime);

        if (forceTestCurrentNewtons <= 0.0001f || worldDirection.sqrMagnitude <= 0.00000001f)
        {
            forceTestCommandWorldNewtons = Vector3.zero;
            hapticPlugin.ConstForceGMag = 0f;
            hapticPlugin.DisableContantForce();
            return;
        }

        Vector3 requestedWorldDirection = worldDirection.normalized;
        if (forceTestSmoothedWorldDirection.sqrMagnitude <= 0.00000001f)
        {
            forceTestSmoothedWorldDirection = requestedWorldDirection;
        }
        else
        {
            float directionSmoothing = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.01f, forceTestDirectionSmoothingSeconds));
            Vector3 filteredDirection = Vector3.Lerp(forceTestSmoothedWorldDirection, requestedWorldDirection, directionSmoothing);
            forceTestSmoothedWorldDirection = filteredDirection.sqrMagnitude > 0.00000001f
                ? filteredDirection.normalized
                : requestedWorldDirection;
        }

        Vector3 worldForce = forceTestSmoothedWorldDirection * forceTestCurrentNewtons;
        Vector3 deviceDirection = hapticPlugin.transform.InverseTransformDirection(worldForce.normalized);
        if (deviceDirection.sqrMagnitude <= 0.00000001f)
        {
            ClearForceTestOutput();
            return;
        }

        hapticPlugin.DisableSpring();
        hapticPlugin.ConstForceGDir = deviceDirection.normalized;
        hapticPlugin.ConstForceGMag = NewtonsToConstantForceMagnitude(Mathf.Min(forceTestCurrentNewtons, maxNewtons));
        hapticPlugin.EnableConstantForce();
        forceTestCommandWorldNewtons = worldForce;
        xaiForcePeak = Mathf.Max(xaiForcePeak, forceTestCurrentNewtons);
    }

    private void ClearForceTestOutput()
    {
        forceTestCurrentNewtons = 0f;
        forceTestCommandWorldNewtons = Vector3.zero;
        forceTestSmoothedWorldDirection = Vector3.zero;

        if (hapticPlugin == null)
            return;

        hapticPlugin.ConstForceGMag = 0f;
        hapticPlugin.DisableContantForce();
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
        float blockForceLimit = IsForceTestMode() ? GetForceTestMaxNewtons() : Mathf.Max(0f, xaiBlockMaxForce);
        // Mode 10 always uses a static 0.88 N ceiling. Only position changes
        // the requested magnitude; AI confidence is intentionally ignored.
        float dynamicBlockMaxForce = IsForceTestMode()
            ? blockForceLimit
            : blockForceLimit * confidenceForceMultiplier;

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
            forceState.referenceMagnitude = Mathf.Max(0.0001f, blockForceLimit);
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
            float attractForceLimit = IsForceTestMode() ? GetForceTestMaxNewtons() : Mathf.Max(0f, xaiAttractMaxForce);
            float dynamicAttractMaxForce = IsForceTestMode()
                ? attractForceLimit
                : attractForceLimit * confidenceForceMultiplier;

            forceState.anchorWorld = aiWorld;
            float positionScale = IsForceTestMode()
                ? CalculateForceTestAttractScale(distance)
                : CalculateAttractSpringScale(distance);
            forceState.magnitude = dynamicAttractMaxForce * positionScale;
            forceState.referenceMagnitude = Mathf.Max(0.0001f, attractForceLimit);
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
        // Apply the AI confidence directly as the force multiplier at every
        // confidence level (for example, 30% confidence -> 0.30x force).
        return xaiSuggestion != null ? Normalize01(xaiSuggestion.top1_prob) : 0.65f;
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

    private float CalculateForceTestAttractScale(float distanceCells)
    {
        float stopCells = Mathf.Max(xaiAttractStopCells, forceTestAttractiveDeadZoneCells);
        if (distanceCells <= stopCells)
            return 0f;

        // Unlike the normal spring setting, Mode 10 applies a force in Newtons.
        // Scale over the full configured attraction range so the command grows
        // continuously with distance instead of saturating almost immediately.
        float rangeCells = Mathf.Max(stopCells + 0.01f, xaiAttractRangeCells);
        float distance01 = Mathf.Clamp01((distanceCells - stopCells) / (rangeCells - stopCells));
        return Smooth01(distance01);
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
            if (!assistSuggestionRequesting)
                RequestAssistTarget();

            Debug.Log($"[Gomoku] {GetInputModeLabel()} is waiting for the AI recommendation before marking user intent.");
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
        LogHumanMoveEvent("SharedXAI", row, col, outcome);
        LogSharedXaiDecision(row, col, outcome);
        ClearSharedXaiState(true, true);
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
                UpdateXaiInfoUi();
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
                UpdateXaiInfoUi();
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

        if (xaiPanel != null)
            xaiPanel.SetActive(true);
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
        xaiPanelText.fontSize = 20;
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
        legendText.text =
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiUserIntentColor)}>●</color></size> <b>사용자 추천 수</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiAiColor)}>●</color></size> <b>AI 추천 수 위치 + AI 신뢰도</b>";

        PositionXaiLegendPanelLeftOfBoard();
        xaiLegendPanel.SetActive(false);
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
        if (!ShouldShowExplicitXaiFeedback() || !xaiSuggestionReady)
        {
            SetXaiInfoUiVisible(false);
            return;
        }

        EnsureXaiInfoUi();

        GomokuApiClient.SuggestionResponse stats = GetAiRecommendationStats();
        float winRate = GetXaiWinRate(stats, true);
        if (xaiWinRateText != null)
            xaiWinRateText.text = "<b>현재 나의 승률</b>\n<size=34><b>" + FormatMarkerPercent(winRate) + "</b></size>";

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

        if (xaiTimeoutPanel != null)
            xaiTimeoutPanel.SetActive(false);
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

    private void SetXaiPanelText(string text)
    {
        if (xaiPanelText == null)
            return;

        xaiPanelText.text = text;
        PositionXaiPanelLeftOfBoard();
    }

    private float GetXaiSidebarWidth()
    {
        if (unityBoard == null || unityBoard.boardRect == null)
            return 496f;

        RectTransform boardRect = unityBoard.boardRect;
        RectTransform canvasRect = boardRect.GetComponentInParent<Canvas>() != null
            ? boardRect.GetComponentInParent<Canvas>().transform as RectTransform
            : null;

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

    private void PositionForceTestOutputPanelLeftOfBoard()
    {
        if (forceTestOutputPanel == null || unityBoard == null || unityBoard.boardRect == null)
            return;

        RectTransform rect = forceTestOutputPanel.GetComponent<RectTransform>();
        if (rect == null)
            return;

        RectTransform boardRect = unityBoard.boardRect;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.sizeDelta = new Vector2(GetXaiSidebarWidth(), 156f);
        rect.anchoredPosition = boardRect.anchoredPosition +
                                new Vector2(-boardRect.rect.width * 0.5f - 24f, -40f);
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
        rect.sizeDelta = new Vector2(GetXaiSidebarWidth(), 86f);
        rect.anchoredPosition = boardRect.anchoredPosition + new Vector2(-boardRect.rect.width * 0.5f - 24f, -boardRect.rect.height * 0.5f);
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

        float panelWidth = minWidth;
        float panelHeight = minHeight;

        if (xaiPanelText != null)
        {
            string text = xaiPanelText.text ?? string.Empty;
            TextGenerationSettings widthSettings = xaiPanelText.GetGenerationSettings(new Vector2(10000f, 10000f));
            float naturalTextWidth = xaiPanelText.cachedTextGeneratorForLayout.GetPreferredWidth(text, widthSettings) / xaiPanelText.pixelsPerUnit;
            panelWidth = Mathf.Clamp(Mathf.Ceil(naturalTextWidth + horizontalPadding * 2f), minWidth, maxWidth);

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

        if (disableSpring)
        {
            ClearForceTestOutput();
            if (hapticPlugin != null)
                hapticPlugin.DisableSpring();
        }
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
            Debug.LogWarning("[Gomoku] Remote Control requested, but no HapticPlugin is assigned.");
            ClearAssistMove();
            return;
        }

        remoteControlActive = true;
        remoteControlStartedAt = Time.time;
        remoteStableTimer = 0f;
        remoteAnchorWorld = stylusTip != null ? GetHapticTipWorldPosition() : assistTargetWorld;
        EnableAssistSpring(remoteAnchorWorld, remoteSpringMagnitude);
        Debug.Log("[Gomoku] Mode 3 Remote Control started. Do not hold the stylus while it moves.");
    }

    private void UpdateRemoteControlMode()
    {
        if (inputMode != 3 || !remoteControlActive || stylusTip == null || unityBoard == null)
            return;

        if (unityBoard.gameStatus != "Playing")
        {
            ClearAssistMove();
            return;
        }

        UpdateRemoteSpringAnchor();

        float stylusDistance = Vector3.Distance(GetHapticTipWorldPosition(), assistTargetWorld);
        float anchorDistance = Vector3.Distance(remoteAnchorWorld, assistTargetWorld);
        bool targetReached = anchorDistance <= remoteAnchorArrivalDistance && stylusDistance <= remotePlaceDistance;

        if (targetReached)
            remoteStableTimer += Time.deltaTime;
        else
            remoteStableTimer = 0f;

        if (remoteStableTimer >= remoteStableSeconds)
        {
            PlaceRemoteControlMove();
            return;
        }

        if (Time.time - remoteControlStartedAt > remoteMaxMoveSeconds)
        {
            Debug.LogWarning($"[Gomoku] Remote Control did not reach target within {remoteMaxMoveSeconds:F1}s. Waiting for next suggestion request.");
            ClearAssistMove();
        }
    }

    private void UpdateRemoteSpringAnchor()
    {
        if (assistSpringAnchor == null || hapticPlugin == null)
            return;

        float distanceToTarget = Vector3.Distance(GetHapticTipWorldPosition(), assistTargetWorld);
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
            return assistTargetWorld;

        Vector3 direction = assistTargetWorld - GetHapticTipWorldPosition();
        if (direction.sqrMagnitude < 0.000001f)
            return assistTargetWorld;

        return assistTargetWorld + direction.normalized * remoteLeadDistance;
    }

    private void PlaceRemoteControlMove()
    {
        if (!remoteControlActive || unityBoard == null)
            return;

        int row = assistTargetCell.y;
        int col = assistTargetCell.x;
        ClearAssistMove();
        waitingForOpponentAi = true;
        LogHumanMoveEvent("RemoteControl", row, col, "remote_control");
        unityBoard.PlaceHumanStoneByCell(row, col);
        Debug.Log($"[Gomoku] Mode 3 Remote Control placed move at row={row}, col={col}.");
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
        ClearSharedXaiState(true, false);
        ClearForceTestOutput();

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

    private bool WasForceTestModeShortcutPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        return keyboard != null &&
               (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed) &&
               keyboard.digit0Key.wasPressedThisFrame;
#else
        return (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) &&
               Input.GetKeyDown(KeyCode.Alpha0);
#endif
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
            case KeyCode.A:
                return keyboard.aKey.wasPressedThisFrame;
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
            case KeyCode.F11:
                return keyboard.f11Key.wasPressedThisFrame;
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
            case KeyCode.Alpha9:
                return keyboard.digit9Key.wasPressedThisFrame || keyboard.numpad9Key.wasPressedThisFrame;
            default:
                return false;
        }
#else
        return Input.GetKeyDown(key);
#endif
    }

    private bool TryLoadCalibration()
    {
        if (!PlayerPrefs.HasKey(calibrationPrefsKey + ".valid"))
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
            string prefix = calibrationPrefsKey + "." + i;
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
        Debug.Log("[Calibration] Loaded saved calibration.");
        return true;
    }

    private void SaveCalibration()
    {
        if (!IsCalibrated)
            return;

        for (int i = 0; i < 4; i++)
        {
            string prefix = calibrationPrefsKey + "." + i;
            PlayerPrefs.SetFloat(prefix + ".x", corners[i].x);
            PlayerPrefs.SetFloat(prefix + ".y", corners[i].y);
            PlayerPrefs.SetFloat(prefix + ".z", corners[i].z);
        }

        PlayerPrefs.SetInt(calibrationPrefsKey + ".valid", 1);
        PlayerPrefs.Save();
        loadedSavedCalibration = true;
        Debug.Log("[Calibration] Saved calibration.");
    }

    private bool TryLoadLegacyCalibration()
    {
        if (!PlayerPrefs.HasKey(calibrationPrefsKey))
            return false;

        string value = PlayerPrefs.GetString(calibrationPrefsKey, string.Empty);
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
            text += "Modes: 1 manual, 2 assist, 3 remote control. N starts a new game. R recalibrates.\n";
        }
        else
        {
            text += "Touch corners: bottom-left, bottom-right, top-right, top-left.\n";
        }

        GUI.Label(new Rect(30, 30, 760, 260), text, style);
    }
}
