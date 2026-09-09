using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System.Collections;
using System;
using System.Globalization;
using System.IO;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class PhantomVirtualTouchToGomoku : MonoBehaviour
{
    public enum UiLanguage
    {
        Korean = 0,
        English = 1
    }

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
        public Vector3 forceWorldNewtons;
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

    private enum PhysicalConflictPhase
    {
        None = 0,
        UserIntentShown = 1,
        ExpressingAiIntent = 2,
        FeedbackActive = 3
    }

    private enum ExperimentRunType
    {
        Experiment = 0,
        Practice3Minutes = 1,
        Practice10Minutes = 2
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

    [Header("UI Language")]
    public UiLanguage uiLanguage = UiLanguage.Korean;

    [Header("Keyboard Fallback")]
    public KeyCode practiceModeKey = KeyCode.Alpha0;
    public KeyCode manualModeKey = KeyCode.Alpha1;
    public KeyCode conflictNoneModeKey = KeyCode.Alpha2;
    public KeyCode conflictRepulsiveModeKey = KeyCode.Alpha3;
    public KeyCode conflictAttractiveModeKey = KeyCode.Alpha4;
    public KeyCode forceTestModeKey = KeyCode.F11;
    public KeyCode explicitXaiToggleKey = KeyCode.E;
    public KeyCode forceTestAttractiveKey = KeyCode.A;
    public KeyCode forceTestRepulsiveKey = KeyCode.R;
    public KeyCode forceTestDiscomfortKey = KeyCode.Z;
    public KeyCode confidenceValueToggleKey = KeyCode.X;
    public KeyCode confidenceForceMappingToggleKey = KeyCode.M;
    public KeyCode xaiForceVisualizationToggleKey = KeyCode.V;
    public KeyCode xaiForceMonitorToggleKey = KeyCode.F;
    public KeyCode xaiMoveMarkerToggleKey = KeyCode.C;
    public KeyCode virtualTouchKey = KeyCode.T;
    public KeyCode shadowToggleKey = KeyCode.S;
    public KeyCode resetCalibrationKey = KeyCode.C;
    public KeyCode newGameKey = KeyCode.N;

    [Header("Calibration")]
    public bool autoStartCalibration = true;
    public float markerSize = 0.02f;
    public bool showCalibrationMarkers = false;
    public Color centerValidationMarkerColor = new Color(0.1f, 0.85f, 1f, 0.45f);
    public float centerValidationMarkerSize = 72f;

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
    [Tooltip("Save the current tip offset, four board corners, and center validation as the preferred calibration profile.")]
    public KeyCode saveCalibrationProfileKey = KeyCode.F5;
    [Tooltip("Restore the preferred five-step calibration profile.")]
    public KeyCode loadCalibrationProfileKey = KeyCode.F6;
    public TipOffsetCalibrationRuntime tipCalibrationRuntime;

    [Header("Manual Board XY Calibration (F10)")]
    public Color manualCalibrationOverlayColor =
        new Color(0.45f, 0.45f, 0.45f, 0.24f);
    public float manualCalibrationNormalStepMm = 1f;
    public float manualCalibrationFineStepMm = 0.1f;
    public float manualCalibrationCoarseStepMm = 5f;

    [Header("Experiment Logging")]
    public bool experimentLoggingEnabled = true;
    public bool promptExperimentSessionOnStart = true;
    public GomokuExperimentLogger experimentLogger;
    public string experimentParticipantId = "000";
    public int experimentSessionNo = 1;
    public string experimentId = "Exp1";
    public string experimentOrderPos = string.Empty;
    public string experimentBlockId = "unassigned";
    public string confidenceGroup = "unassigned";
    public string hapticOrder = "unassigned";
    public string session2ModeOrder = "unassigned";
    public string aiEngineVersion = "KATAGOMO";
    public string aiModelVersion = "unknown";
    public int experimentRandomSeed;
    public string experimentLogDirectory = @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data";
    public int hapticStreamHz = 100;
    [Tooltip("Selected from the startup prompt. Practice sessions use the selected three- or ten-minute game limit.")]
    public bool practiceSession;

    [Header("Exp1 Game Time Limit")]
    public bool enableGameTimeLimit = true;
    [Min(1f)] public float practiceGameTimeLimitSeconds = 180f;
    [Min(1f)] public float extendedPracticeGameTimeLimitSeconds = 600f;
    [Tooltip("Maximum time for each Exp1 game, measured from the first accepted user-intent move. AI response time after that intent is included.")]
    [Min(1f)] public float gameTimeLimitSeconds = 420f;
    [Tooltip("The overall game countdown remains hidden until this many seconds are left.")]
    [Range(1f, 60f)] public float gameTimeWarningSeconds = 10f;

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
    [Tooltip("Delay before retrying a failed AI recommendation request. Prevents per-frame request spam while preserving the current user intent.")]
    [Range(0.25f, 5f)] public float aiSuggestionRetrySeconds = 1f;
    public string calibrationPrefsKey = "PhantomTouchGomokuCalibration";
    private const string TipCorrectedBoardCalibrationSuffix = ".TipOffsetV1";
    private const string SharedCalibrationSavedAtSuffix = ".savedAtUtc";

    [Header("Input Safety")]
    public bool enableScreenTouchInput = true;
    public float startupInputDelay = 1.0f;
    public float touchDebounceSeconds = 0.45f;
    public float undoDebounceSeconds = 0.30f;
    [Tooltip("Treat repeated pen-down events as one click until the stylus is physically lifted from the calibrated board plane.")]
    public bool requireStylusLiftBetweenTouches = false;
    [Tooltip("Board-normal (local Z) distance required to re-arm pen touch input after a press.")]
    [Range(0.001f, 0.03f)] public float stylusTouchReleaseDistance = 0.002f;
    [Tooltip("The stylus must remain beyond the board-normal release distance for this long before another pen touch is accepted.")]
    [Range(0f, 0.25f)] public float stylusTouchReleaseHoldSeconds = 0.03f;
    [Tooltip("Maximum board-surface distance used to associate a touchscreen press with the Geomagic stylus.")]
    [Range(0.002f, 0.03f)] public float stylusTouchAssociationDistance = 0.015f;
    [Tooltip("Maximum cell distance between the touchscreen press and stylus position for pen-touch association.")]
    [Range(0.25f, 3f)] public float stylusTouchAssociationCells = 1.25f;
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

    [Header("Physical Conflict Sequence")]
    [Tooltip("Seconds to show only the user's intended move before revealing and physically expressing the AI intent.")]
    [Range(0f, 2f)] public float userIntentPreviewSeconds = 0.6f;
    [Tooltip("Brief dwell at the AI-intent position before position control is released and conflict feedback begins.")]
    [Range(0f, 1f)] public float physicalConflictAiIntentDwellSeconds = 0.2f;
    [Tooltip("Legacy press-depth setting retained for scene compatibility. Held-stylus conflict motion now targets a safe clearance above the board.")]
    [Range(0f, 0.015f)] public float physicalConflictSurfacePressDepth = 0.006f;
    [Tooltip("Board-normal clearance retained while physically expressing the AI position. This prevents the position controller from pressing the stylus into the display.")]
    [Range(0.001f, 0.02f)] public float physicalConflictTargetClearance = 0.005f;
    [Tooltip("Scales only board-normal anchor motion during AI-position expression. Planar motion remains at full speed.")]
    [Range(0f, 1f)] public float physicalConflictNormalMotionScale = 0.25f;
    [Tooltip("Actual stylus-tip planar distance from the AI cell that counts as arrival. Expressed in board cells so it remains stable across display calibration scales.")]
    [Range(0.1f, 0.75f)] public float physicalConflictArrivalToleranceCells = 0.50f;
    [Tooltip("Maximum board-normal distance from the calibrated display surface that counts as arrival.")]
    [Range(0.005f, 0.03f)] public float physicalConflictArrivalNormalTolerance = 0.015f;

    [Header("Shared XAI Mode")]
    [Tooltip("Virtual spring stiffness used to convert the Attractive/Repulsive force-field profile into Newtons.")]
    [Min(0.1f)] public float xaiFeedbackSpringStiffnessNewtonsPerMeter = 50f;
    [Tooltip("Maximum magnitude of the guidance force vector. Board-contact force is handled separately by Haptics Direct.")]
    [Range(0.25f, 3.3f)] public float xaiFeedbackMaxTotalForceNewtons = 3.0f;
    [Tooltip("Minimum non-zero guidance force that is treated as reliably perceptible.")]
    [Range(0f, 1f)] public float xaiFeedbackMinForceNewtons = 0.25f;
    [Tooltip("Direction/magnitude smoothing time for Attractive/Repulsive guidance output.")]
    [Range(0.01f, 0.5f)] public float xaiFeedbackSmoothingSeconds = 0.12f;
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
    [Tooltip("Board-normal contribution to Repulsive direction. 0 keeps the force planar; 1 gives equal planar and outward-normal weights before normalization.")]
    [Range(0f, 2f)] public float xaiBlockBoardNormalWeight = 1f;
    public float xaiConfidenceMinForceMultiplier = 0.45f;
    public float xaiConfidenceMaxForceMultiplier = 1f;
    public float xaiAttractMaxForce = 0.032f;
    public float xaiAttractMinForce = 0f;
    [Tooltip("Scales only the board-normal component of Attractive guidance force. 0 keeps Attractive planar; 1 preserves the full 3D direction.")]
    [Range(0f, 1f)] public float xaiAttractBoardNormalWeight = 0.25f;
    [Tooltip("Total radius in which Attractive force is active. The on-screen force-field circle uses this full radius.")]
    public float xaiAttractRangeCells = 8.0f;
    public float xaiAttractCaptureCells = 8.0f;
    public float xaiAttractNonlinearGain = 1f;
    public float xaiAttractStopCells = 0.04f;
    public float xaiAttractAnchorLeadCells = 0.85f;
    [Tooltip("Legacy serialized setting retained for scene compatibility. Attractive now reaches maximum strength over the Repulsive field radius.")]
    public float xaiAttractStabilityCells = 0.18f;
    public float xaiForceVectorThickness = 12f;
    public Color xaiBlockFieldColor = new Color(1f, 0.12f, 0.08f, 0.18f);
    public Color xaiBlockVectorColor = new Color(1f, 0.08f, 0.04f, 0.9f);
    public Color xaiAttractFieldColor = new Color(0.1f, 0.8f, 1f, 0.08f);
    public Color xaiAttractVectorColor = new Color(0.1f, 0.8f, 1f, 0.9f);
    public Color xaiGuideFieldColor = new Color(0.1f, 0.5f, 1f, 0.12f);
    public Color xaiGuideVectorColor = new Color(0.1f, 0.5f, 1f, 0.78f);
    [Tooltip("Seconds allowed after a user/AI move conflict is confirmed.")]
    public float xaiConflictTimeoutSeconds = 30f;
    [Tooltip("Show the countdown only during the final N seconds before conflict timeout.")]
    public float xaiTimeoutWarningSeconds = 10f;
    public GameObject xaiWinRatePanel;
    public Text xaiWinRateText;
    public GameObject xaiPanel;
    public Text xaiPanelText;
    public GameObject xaiLegendPanel;
    public Text xaiLegendText;
    public GameObject xaiTimeoutPanel;
    public Text xaiTimeoutText;

    [Header("Mode 10 Force Test (Developer Only)")]
    [Tooltip("Selected Mode 10 command ceiling. Numeric keys 1..7 select 3.3, 3.0, 2.5, 2.0, 1.5, 1.0, or 0.5 N.")]
    [Range(0.5f, 3.3f)] public float forceTestMaxNewtons = 0.5f;
    [Tooltip("Minimum non-zero command while the position-based force field is active.")]
    [Range(0f, 0.5f)] public float forceTestMinNewtons = 0.248f;
    public float forceTestRampSeconds = 0.25f;
    [Tooltip("All Attractive modes completely disable force inside this radius to prevent direction-flip vibration at the target.")]
    [Range(0.05f, 1f)] public float forceTestAttractiveDeadZoneCells = 0.25f;
    [Tooltip("Extra distance required before Attractive force re-enables after entering the dead zone. Applies to Mode 4 and Mode 10 Attractive.")]
    [Range(0f, 1f)] public float forceTestAttractiveHysteresisCells = 0.15f;
    [Tooltip("Smooths Mode 10 force direction changes without changing the requested force magnitude.")]
    [Range(0.01f, 0.25f)] public float forceTestDirectionSmoothingSeconds = 0.06f;
    public GameObject forceTestOutputPanel;
    public Text forceTestOutputText;
    public Image forceTestOutputFill;

    private readonly Vector3[] corners = new Vector3[4];
    private readonly bool[] hasCorner = new bool[4];
    private readonly GameObject[] markers = new GameObject[4];
    private readonly Color[] markerColors = { Color.red, Color.green, Color.yellow, Color.blue };
    private const int CalibrationCornerCount = 4;
    private const int CalibrationStepCount = 5;
    private const int CalibrationCenterCell = 6;
    private const int PiecewiseGridPointCount = 9;
    private const string CenterValidationPrefsSuffix = ".centerValidationV1";
    private const string JointTipOffsetPrefsSuffix = ".jointTipOffsetV1";
    private const string BoardCalibrationMethodPrefsSuffix = ".boardMethodV1";
    private const string PiecewiseGridPrefsSuffix = ".piecewiseGridV1";
    private const KeyCode ModeGuideToggleKey = KeyCode.H;
    private const int PressSampleCapacity = 64;
    private readonly Vector3[] pressSamplePositions = new Vector3[PressSampleCapacity];
    private readonly float[] pressSampleTimes = new float[PressSampleCapacity];
    private bool UseEnglishUi => uiLanguage == UiLanguage.English;

    private string Ui(string korean, string english)
    {
        return UseEnglishUi ? english : korean;
    }

    private bool IsAutomaticSessionText(string text)
    {
        string value = (text ?? string.Empty).Trim();
        return string.Equals(value, "자동", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value, "Auto", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value, "Automatic", StringComparison.OrdinalIgnoreCase);
    }

    private int calibrationIndex;
    private bool centerValidationComplete;
    private Vector3 centerValidationMeasuredWorld;
    private Vector3 centerValidationPredictedWorld;
    private float centerValidationErrorMm;
    private GameObject calibrationCenterMarker;
    private ExperimentLoggingHealthBanner loggingHealthBanner;
    private bool boardCalibrationUsesJointTipOffset;
    private Vector3 boardJointTipOffsetDeviceMm;
    private string boardCalibrationMethod = "legacy_haptic_button_bilinear";
    private bool boardCalibrationUsesPiecewiseGrid;
    private readonly Vector2[] boardPiecewiseGridTouchUvs =
        new Vector2[PiecewiseGridPointCount];
    private readonly Vector3[] boardPiecewiseGridWorld =
        new Vector3[PiecewiseGridPointCount];
    private readonly Vector3[] manualCalibrationOriginalCorners =
        new Vector3[CalibrationCornerCount];
    private readonly Vector3[] manualCalibrationOriginalPiecewiseGridWorld =
        new Vector3[PiecewiseGridPointCount];
    private bool manualCalibrationOriginalUsesPiecewiseGrid;
    private bool manualBoardCalibrationActive;
    private Vector3 manualCalibrationXAxisWorld;
    private Vector3 manualCalibrationYAxisWorld;
    private Vector2 manualCalibrationCursorOffsetMm;
    private Vector3 manualOriginalCenterMeasuredWorld;
    private Vector3 manualOriginalCenterPredictedWorld;
    private float manualOriginalCenterErrorMm;
    private GameObject manualCalibrationOverlay;
    private string manualCalibrationStatusMessage = string.Empty;
    private float manualCalibrationStatusUntil;
    private GameObject modeGuidePanel;
    private bool modeGuideVisible;
    private int pressSampleWriteIndex;
    private int pressSampleCount;
    private Vector2 currentUV;
    private Vector2Int currentCell;
    private bool mouseBoardHoverValid;
    private bool aiServerConnected;
    private string aiServerStatus = "CHECKING";
    private string aiEngineStatus = "CHECKING";
    private bool loadedSavedCalibration;
    private float inputReadyTime;
    private float lastTouchTime = -99f;
    private float lastUndoTime = -999f;
    private int lastScreenTouchFrame = -1;
    private string lastClassifiedTouchSource = "Unknown";
    private string lastTouchClassificationMethod = "none";
    private bool lastTouchClassificationReliable;
    private bool stylusSurfaceTouchLatched;
    private float stylusTouchReleaseHoldElapsed;
    private bool stylusPlacementButtonArmed = true;
    private bool calibrationHapticButtonArmed = true;
    private float nextConsoleStatusLogTime;
    private string lastConsoleStatusText = string.Empty;
    private int inputMode = 0;
    private bool assistMovePending;
    private bool assistSuggestionRequesting;
    private float nextAssistSuggestionRetryAt;
    private bool waitingForOpponentAi;
    private bool newGameRestartPending;
    private bool newGameReadyCoroutineRunning;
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
    private PhysicalConflictPhase physicalConflictPhase;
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
    private bool explicitXaiDetailsVisible = true;
    private bool confidenceValueVisible = false;
    private bool confidenceForceMappingEnabled = true;
    private float xaiConflictStartedAt;
    private float xaiIntentSelectedAt;
    private float userIntentPreviewStartedAt;
    private float aiIntentMotionStartedAt;
    private float aiIntentMotionCompletedAt;
    private float aiIntentArrivalDetectedAt = -1f;
    private Vector3 aiIntentMotionTargetWorld;
    private Vector3 aiIntentBoardNormalWorld = Vector3.forward;
    private bool xaiTimeoutWarningShown;
    private bool xaiTimeoutCountdownVisible;
    private float xaiTimeoutMessageHideAt = -1f;
    private float xaiForcePeak;
    private float xaiCurrentSpringMagnitude;
    private Vector3 xaiCommandWorldNewtons;
    private Vector3 xaiEquivalentSpringAnchorWorld;
    private ForceTestDirection forceTestDirection = ForceTestDirection.Attractive;
    private float forceTestCurrentNewtons;
    private Vector3 forceTestCommandWorldNewtons;
    private Vector3 forceTestSmoothedWorldDirection;
    private bool attractiveForceSettled;
    private int forceTestOptionIndex = 6;
    private bool forceTestTargetStonePlaced;
    private Vector2Int forceTestTargetCell = new Vector2Int(-1, -1);
    private Vector2Int forceTestAiCell = new Vector2Int(-1, -1);
    private GameObject forceTestTargetMarker;
    private GomokuExperimentLogger forceTestLogger;
    private int forceTestGameNo = 1;
    private int forceTestMoveNo;
    private static readonly float[] ForceTestOptionNewtons = { 3.3f, 3.0f, 2.5f, 2.0f, 1.5f, 1.0f, 0.5f };
    private static readonly KeyCode[] ForceTestOptionKeys =
    {
        KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
        KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7
    };
    private int xaiTurn = 1;
    private GameObject xaiAiMarker;
    private GameObject xaiUserIntentMarker;
    private GameObject xaiForceFieldMarker;
    private GameObject xaiForceVectorMarker;
    private GameObject experimentSessionPrompt;
    private InputField experimentParticipantInput;
    private InputField experimentSessionInput;
    private Button experimentStartButton;
    private RectTransform experimentStartButtonRect;
    private RectTransform experimentPractice3ButtonRect;
    private RectTransform experimentPractice10ButtonRect;
    private RectTransform experimentActualButtonRect;
    private RectTransform experimentConfidenceOnButtonRect;
    private RectTransform experimentConfidenceOffButtonRect;
    private Image experimentPractice3ButtonImage;
    private Image experimentPractice10ButtonImage;
    private Image experimentActualButtonImage;
    private Image experimentConfidenceOnButtonImage;
    private Image experimentConfidenceOffButtonImage;
    private bool experimentRunTypeSelected;
    private bool experimentConfidenceSelected;
    private bool experimentConfidenceValueSelected;
    private ExperimentRunType experimentSelectedRunType = ExperimentRunType.Experiment;
    private ExperimentRunType currentRunType = ExperimentRunType.Experiment;
    private Canvas experimentPromptCanvas;
    private bool experimentPromptActive;
    private bool experimentPromptSubmitting;
    private bool experimentSessionInitialized;
    private int experimentGameNo = 1;
    private int experimentMoveNo;
    private int startedGameLogNo = -1;
    private int completedGameLogNo = -1;
    private long experimentMoveEventSequence;
    private string currentMoveEventId = string.Empty;
    private string currentMoveTrialId = string.Empty;
    private bool preparedMoveIdentity;
    private int preparedMoveNo;
    private string undoableMoveEventId = string.Empty;
    private string undoableMoveTrialId = string.Empty;
    private int undoableMoveNo;
    private int undoableMoveRow = -1;
    private int undoableMoveCol = -1;
    private bool participantUndoWindowOpen;
    private int gameTimerGameNo = -1;
    private float gameTimerElapsedSeconds;
    private float gameTimerSegmentStartedAt;
    private bool gameTimerRunning;
    private bool gameTimerStartedLogged;
    private bool gameTimedOut;
    private bool gameTimeWarningShown;
    private bool gameTimeCountdownVisible;
    private float nextHapticSampleTime;
    private float lastHapticSampleTime = -1f;
    private Vector3 lastHapticSamplePosition;
    private float lastHapticGapEventAt = -99f;
    private float lastFrameDropEventAt = -99f;
    private bool lastLoggedDeviceConnected;
    private bool deviceConnectionStateInitialized;
    private bool stylusButtonPressed;
    private bool apiLoggingHooksAttached;
    private string pendingTipCalibrationEventPayload;

    private bool HasAllCalibrationCorners => hasCorner[0] && hasCorner[1] && hasCorner[2] && hasCorner[3];
    private bool IsCalibrated => HasAllCalibrationCorners && centerValidationComplete;
    private bool IsPhantomDeviceConnected()
    {
        return hapticPlugin != null &&
               hapticPlugin.isActiveAndEnabled &&
               (hapticPlugin.DeviceHHD >= 0 ||
                (!string.IsNullOrWhiteSpace(hapticPlugin.ModelType) &&
                 !string.Equals(hapticPlugin.ModelType, "Not Connected", StringComparison.OrdinalIgnoreCase)));
    }

    private bool IsScreenOnlyFallbackActive()
    {
        return !IsPhantomDeviceConnected();
    }

    private static bool IsMouseFallbackSource(string sourceLabel)
    {
        return string.Equals(sourceLabel, "Mouse", StringComparison.Ordinal) ||
               string.Equals(sourceLabel, "MouseFallback", StringComparison.Ordinal);
    }

    private bool CanUseUncalibratedMouseFallback(string sourceLabel)
    {
        return IsScreenOnlyFallbackActive() && IsMouseFallbackSource(sourceLabel);
    }

    private bool IsTipOffsetCalibrationCollecting =>
        tipCalibrationRuntime != null &&
        tipCalibrationRuntime.IsCalibrationCollecting;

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

    [System.Serializable]
    private sealed class FullCalibrationProfile
    {
        public string formatVersion = "3.0";
        public string timestampLocal;
        public string experimentId;
        public bool tipOffsetEnabled;
        public Vector3 tipOffsetDeviceMm;
        public Vector3[] boardCorners;
        public bool centerValidationCompleted;
        public Vector3 centerValidationMeasuredWorld;
        public Vector3 centerValidationPredictedWorld;
        public float centerValidationErrorMm;
        public BoardPostCalibrationResult postCalibration;
        public string boardCalibrationMethod;
        public bool piecewiseGridEnabled;
        public Vector2[] piecewiseGridTouchUvs;
        public Vector3[] piecewiseGridWorld;
        public TouchPlaneBoardCalibrationResult touchPlaneCalibration;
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
            unityBoard.api.OnBoardUpdated += OnBoardUpdatedForNewGame;
            unityBoard.api.OnHumanMoveUpdated += OnHumanMoveUpdated;
            unityBoard.api.OnAiMoveUpdated += OnOpponentAiMoveUpdated;
            unityBoard.api.OnError += OnApiError;
        }
    }

    private void OnDisable()
    {
        if (experimentSessionInitialized && !IsForceTestMode())
            LogGameLifecycleEndOnce(
                0,
                experimentMoveNo > 0 ? "component_disabled_aborted" : "component_disabled_empty",
                "unity_component_disabled",
                false,
                false);
        CancelManualBoardCalibration(
            false,
            "Manual XY calibration stopped because Exp1 was disabled.");
        SetModeGuideVisible(false);
        DisableXaiFeedbackForce();
        ClearForceTestOutput();
        stylusSurfaceTouchLatched = false;
        stylusTouchReleaseHoldElapsed = 0f;
        stylusPlacementButtonArmed = true;
        if (hapticPlugin != null)
            hapticPlugin.SetContactForceOutputEnabled(true);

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
            unityBoard.api.OnBoardUpdated -= OnBoardUpdatedForNewGame;
            unityBoard.api.OnHumanMoveUpdated -= OnHumanMoveUpdated;
            unityBoard.api.OnAiMoveUpdated -= OnOpponentAiMoveUpdated;
            unityBoard.api.OnError -= OnApiError;
            unityBoard.api.OnRawApiRequest -= HandleRawApiRequest;
            unityBoard.api.OnRawApiResponse -= HandleRawApiResponse;
            unityBoard.api.OnClockSync -= HandleClockSync;
            unityBoard.api.OnSystemQuality -= HandleApiSystemQuality;
            apiLoggingHooksAttached = false;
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

        if (!TryLoadPreferredCalibrationProfile(false) &&
            !TryLoadCalibration() &&
            autoStartCalibration)
            ResetCalibration(false);

        ConfigureExperimentSession();
        StartCoroutine(CheckAiServerLoop());
        UpdateStatusText();
    }

    private void Update()
    {
        FlushPendingTipCalibrationEvent();
        ProcessTipOffsetCalibrationShortcuts();

        if (manualBoardCalibrationActive)
        {
            ProcessManualBoardCalibrationInput();
            if (stylusTip != null && IsCalibrated)
            {
                UpdateCurrentCellFromPosition(GetHapticTipWorldPosition());
                UpdateStylusShadow(true);
            }
            UpdateStatusText();
            return;
        }

        if (experimentPromptActive)
        {
            ProcessExperimentPromptInput();
            return;
        }

        if (unityBoard == null)
            return;

        // Mode 0 is the unconditional escape back to Practice. Handle it
        // before conflict timeout, board input, and Force Test option logic so
        // no active mode can consume or postpone the shortcut.
        if (WasKeyPressed(practiceModeKey))
        {
            SetInputMode(0);
            return;
        }

        if (WasKeyPressed(ModeGuideToggleKey))
            ToggleModeGuidePanel();

        if (WasKeyPressed(saveCalibrationProfileKey))
            SaveFullCalibrationProfile(true);

        if (WasKeyPressed(loadCalibrationProfileKey))
            TryLoadPreferredCalibrationProfile(true);

        if (UpdateGameTimeLimit())
        {
            if (WasKeyPressed(newGameKey))
                OnNewGameClicked();

            UpdateStylusShadow(IsCalibrated);
            UpdateStatusText();
            return;
        }

        UpdateStylusTouchLiftGate();
        UpdateXaiTimeoutNotification();
        if (xaiConflictActive && UpdateSharedXaiConflictTimeout())
        {
            UpdateStatusText();
            return;
        }

        ProcessScreenBoardInput();

        if (stylusTip != null)
            RecordPressPositionSample();

        bool forceTestModeShortcutPressed = WasKeyPressed(forceTestModeKey);
        bool forceTestOptionSelected = inputMode == 10 && TrySelectForceTestOptionFromKeyboard();

        if (!forceTestOptionSelected)
        {
            if (WasKeyPressed(manualModeKey))
                SetInputMode(1);

            if (WasKeyPressed(conflictNoneModeKey))
                SetInputMode(2);

            if (WasKeyPressed(conflictRepulsiveModeKey))
                SetInputMode(3);

            if (WasKeyPressed(conflictAttractiveModeKey))
                SetInputMode(4);

            if (forceTestModeShortcutPressed)
                SetInputMode(10);
        }

        if (inputMode == 10)
        {
            if (WasKeyPressed(forceTestAttractiveKey))
                SetForceTestDirection(ForceTestDirection.Attractive);
            else if (WasKeyPressed(forceTestRepulsiveKey))
                SetForceTestDirection(ForceTestDirection.Repulsive);

            if (WasKeyPressed(forceTestDiscomfortKey))
                LogForceTestDiscomfort();
        }

        if (WasKeyPressed(xaiForceVisualizationToggleKey))
            ToggleXaiForceVisualization();

        if (WasKeyPressed(xaiForceMonitorToggleKey))
            ToggleXaiForceMonitor();

        if (WasKeyPressed(explicitXaiToggleKey))
            ToggleExplicitXaiDetails();

        if (WasKeyPressed(confidenceValueToggleKey))
            ToggleConfidenceValue();

        if (WasKeyPressed(confidenceForceMappingToggleKey))
            ToggleConfidenceForceMapping();

        if (WasKeyPressed(resetCalibrationKey))
            ResetCalibration();

        if (WasKeyPressed(newGameKey))
        {
            if (IsForceTestMode())
                ResetForceTestBoard(true);
            else
                OnNewGameClicked();
        }

        if (WasKeyPressed(shadowToggleKey))
            TriggerToggleStylusShadow();

        if (WasKeyPressed(virtualTouchKey))
            TriggerToggleStylusLowerButtonTouch();

        if (IsScreenOnlyFallbackActive())
        {
            if (IsSharedXaiMode())
            {
                EnsureAssistTarget();
                UpdateSharedXaiMode();
            }
            UpdateForceTestOutputUi();
            UpdateStatusText();
            return;
        }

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
        UpdateForceTestOutputUi();
        SampleHapticStream();
        UpdateStatusText();

        DrawCalibrationFrame();
    }

    private void LateUpdate()
    {
        // Legacy Mode 3 Remote Control was removed from Exp1. Do not alter the
        // stylus rotation in the renumbered Mode 3 Repulsive condition.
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
        tipCalibrationRuntime.SetUseEnglishUi(UseEnglishUi);
        // Exp1 owns F9/F10 so the runtime cannot process the same key twice.
        // F10 is reserved for the manual board XY post correction.
        tipCalibrationRuntime.SetKeyboardShortcutInputEnabled(false);
        Debug.Log(
            "[TipCalibration][Exp1] F9 tip calibration and F10 manual board " +
            "XY correction shortcuts are ready.");
    }

    private void ProcessTipOffsetCalibrationShortcuts()
    {
        if (WasKeyPressed(KeyCode.F9))
        {
            if (manualBoardCalibrationActive)
            {
                CancelManualBoardCalibration(
                    true,
                    Ui(
                        "F9 팁 calibration을 시작하여 수동 XY 보정을 취소했습니다.",
                        "F9 tip calibration started, so manual XY calibration was cancelled."));
            }

            if (tipCalibrationRuntime != null)
                tipCalibrationRuntime.ToggleCalibrationFromExternalInput();
        }

        if (WasKeyPressed(KeyCode.F10))
            ToggleManualBoardCalibration();
    }

    private void ToggleManualBoardCalibration()
    {
        if (manualBoardCalibrationActive)
        {
            SaveManualBoardCalibration();
            return;
        }

        BeginManualBoardCalibration();
    }

    private void BeginManualBoardCalibration()
    {
        if (experimentPromptActive)
        {
            SetManualCalibrationStatus(
                Ui(
                    "실험 세션 입력창을 먼저 완료하세요.",
                    "Please complete the experiment session prompt first."),
                7f);
            return;
        }

        if (!IsCalibrated || unityBoard == null || stylusTip == null)
        {
            SetManualCalibrationStatus(
                Ui(
                    "먼저 보드 calibration을 완료하세요.",
                    "Complete board calibration first."),
                7f);
            Debug.LogWarning(
                "[ManualCalibration][Exp1] A complete board calibration and " +
                "a stylus are required.");
            return;
        }

        if (IsTipOffsetCalibrationCollecting)
        {
            SetManualCalibrationStatus(
                Ui(
                    "F9 팁 calibration을 먼저 종료하세요.",
                    "Finish F9 tip calibration first."),
                7f);
            return;
        }

        for (int i = 0; i < CalibrationCornerCount; i++)
            manualCalibrationOriginalCorners[i] = corners[i];

        manualCalibrationOriginalUsesPiecewiseGrid =
            boardCalibrationUsesPiecewiseGrid;
        if (manualCalibrationOriginalUsesPiecewiseGrid)
        {
            Array.Copy(
                boardPiecewiseGridWorld,
                manualCalibrationOriginalPiecewiseGridWorld,
                PiecewiseGridPointCount);
        }

        manualOriginalCenterMeasuredWorld = centerValidationMeasuredWorld;
        manualOriginalCenterPredictedWorld = centerValidationPredictedWorld;
        manualOriginalCenterErrorMm = centerValidationErrorMm;

        Vector3 center = BoardUvToWorld(new Vector2(0.5f, 0.5f));
        TryGetDisplayBoardCoordinatesMm(
            center,
            out _,
            out manualCalibrationXAxisWorld,
            out manualCalibrationYAxisWorld,
            out _);
        if (manualCalibrationXAxisWorld.sqrMagnitude < 0.5f ||
            manualCalibrationYAxisWorld.sqrMagnitude < 0.5f)
        {
            SetManualCalibrationStatus(
                Ui(
                    "보드 X/Y 축을 계산할 수 없습니다. calibration을 다시 확인하세요.",
                    "Could not calculate the board X/Y axes. Check calibration again."),
                8f);
            return;
        }

        manualCalibrationXAxisWorld.Normalize();
        manualCalibrationYAxisWorld = Vector3.ProjectOnPlane(
            manualCalibrationYAxisWorld,
            manualCalibrationXAxisWorld).normalized;
        manualCalibrationCursorOffsetMm = Vector2.zero;
        manualBoardCalibrationActive = true;
        ClearAssistMove();
        DisableXaiFeedbackForce();
        ShowManualCalibrationOverlay();
        SetManualCalibrationStatus(
            Ui(
                "수동 XY 보정 중",
                "Manual XY calibration in progress"),
            float.PositiveInfinity);
        Debug.LogWarning(
            "[ManualCalibration][Exp1] F10 manual XY calibration started. " +
            "Arrows move the mapped stylus cursor; Enter/F10 saves and Esc restores.");
    }

    private void ProcessManualBoardCalibrationInput()
    {
        if (!manualBoardCalibrationActive)
            return;

        if (WasKeyPressed(KeyCode.Return))
        {
            SaveManualBoardCalibration();
            return;
        }

        if (WasKeyPressed(KeyCode.Escape))
        {
            CancelManualBoardCalibration(
                true,
                Ui(
                    "수동 XY 보정을 취소하고 기존 calibration으로 복원했습니다.",
                    "Manual XY calibration was cancelled and the previous calibration was restored."));
            return;
        }

        float stepMm = GetManualCalibrationStepMm();
        Vector2 cursorDeltaMm = Vector2.zero;
        if (WasKeyPressed(KeyCode.LeftArrow))
            cursorDeltaMm.x -= stepMm;
        if (WasKeyPressed(KeyCode.RightArrow))
            cursorDeltaMm.x += stepMm;
        if (WasKeyPressed(KeyCode.DownArrow))
            cursorDeltaMm.y -= stepMm;
        if (WasKeyPressed(KeyCode.UpArrow))
            cursorDeltaMm.y += stepMm;

        if (cursorDeltaMm.sqrMagnitude <= 0f)
            return;

        // Shift the calibrated board frame opposite to the desired cursor
        // movement. The four corners and the shared 3x3 piecewise grid move
        // together, matching Exp2 exactly.
        Vector3 boardFrameDeltaWorld =
            -manualCalibrationXAxisWorld * (cursorDeltaMm.x / 1000f) -
            manualCalibrationYAxisWorld * (cursorDeltaMm.y / 1000f);
        for (int i = 0; i < CalibrationCornerCount; i++)
        {
            corners[i] += boardFrameDeltaWorld;
            CreateOrMoveMarker(i);
        }

        if (boardCalibrationUsesPiecewiseGrid)
        {
            for (int i = 0; i < PiecewiseGridPointCount; i++)
                boardPiecewiseGridWorld[i] += boardFrameDeltaWorld;
        }

        manualCalibrationCursorOffsetMm += cursorDeltaMm;
        centerValidationPredictedWorld =
            BoardUvToWorld(new Vector2(0.5f, 0.5f));
        centerValidationErrorMm = Vector3.Distance(
            centerValidationMeasuredWorld,
            centerValidationPredictedWorld) * 1000f;
        Debug.Log(
            $"[ManualCalibration][Exp1] Cursor offset " +
            $"X={manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm, " +
            $"Y={manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm; " +
            $"step={stepMm:0.0} mm.");
    }

    private float GetManualCalibrationStepMm()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.leftCtrlKey.isPressed ||
                keyboard.rightCtrlKey.isPressed)
            {
                return Mathf.Max(
                    0.01f,
                    manualCalibrationCoarseStepMm);
            }

            if (keyboard.leftShiftKey.isPressed ||
                keyboard.rightShiftKey.isPressed)
            {
                return Mathf.Max(
                    0.01f,
                    manualCalibrationFineStepMm);
            }
        }
#else
        if (Input.GetKey(KeyCode.LeftControl) ||
            Input.GetKey(KeyCode.RightControl))
        {
            return Mathf.Max(0.01f, manualCalibrationCoarseStepMm);
        }

        if (Input.GetKey(KeyCode.LeftShift) ||
            Input.GetKey(KeyCode.RightShift))
        {
            return Mathf.Max(0.01f, manualCalibrationFineStepMm);
        }
#endif
        return Mathf.Max(0.01f, manualCalibrationNormalStepMm);
    }

    private void SaveManualBoardCalibration()
    {
        if (!manualBoardCalibrationActive)
            return;

        manualBoardCalibrationActive = false;
        HideManualCalibrationOverlay();
        centerValidationPredictedWorld =
            BoardUvToWorld(new Vector2(0.5f, 0.5f));
        centerValidationErrorMm = Vector3.Distance(
            centerValidationMeasuredWorld,
            centerValidationPredictedWorld) * 1000f;

        // Persist both the shared PlayerPrefs mapping and the protected best
        // profile so Exp1 and Exp2 receive the same correction next launch.
        SaveCalibration(false);
        SaveFullCalibrationProfile(true);
        LogExperimentEvent(
            "MANUAL_XY_CALIBRATION",
            "{\"saved\":true,\"cursor_offset_x_mm\":" +
            manualCalibrationCursorOffsetMm.x.ToString(
                "0.###",
                System.Globalization.CultureInfo.InvariantCulture) +
            ",\"cursor_offset_y_mm\":" +
            manualCalibrationCursorOffsetMm.y.ToString(
                "0.###",
                System.Globalization.CultureInfo.InvariantCulture) +
            "}");
        SetManualCalibrationStatus(
            Ui(
                "저장 완료: 화면 커서 X ",
                "Saved: screen cursor X ") +
            $"{manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm, " +
            $"Y {manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm",
            12f);
        Debug.LogWarning(
            $"[ManualCalibration][Exp1] Saved shared cursor offset " +
            $"X={manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm, " +
            $"Y={manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm.");
        UpdateStatusText();
    }

    private void CancelManualBoardCalibration(
        bool showStatus,
        string reason)
    {
        if (!manualBoardCalibrationActive &&
            manualCalibrationOverlay == null)
        {
            return;
        }

        for (int i = 0; i < CalibrationCornerCount; i++)
        {
            corners[i] = manualCalibrationOriginalCorners[i];
            CreateOrMoveMarker(i);
        }

        boardCalibrationUsesPiecewiseGrid =
            manualCalibrationOriginalUsesPiecewiseGrid;
        if (boardCalibrationUsesPiecewiseGrid)
        {
            Array.Copy(
                manualCalibrationOriginalPiecewiseGridWorld,
                boardPiecewiseGridWorld,
                PiecewiseGridPointCount);
        }

        centerValidationMeasuredWorld =
            manualOriginalCenterMeasuredWorld;
        centerValidationPredictedWorld =
            manualOriginalCenterPredictedWorld;
        centerValidationErrorMm = manualOriginalCenterErrorMm;
        manualBoardCalibrationActive = false;
        HideManualCalibrationOverlay();
        if (showStatus)
        {
            SetManualCalibrationStatus(reason, 10f);
        }
        else
        {
            manualCalibrationStatusMessage = string.Empty;
            manualCalibrationStatusUntil = 0f;
        }

        Debug.LogWarning("[ManualCalibration][Exp1] " + reason);
    }

    private void ShowManualCalibrationOverlay()
    {
        if (unityBoard == null || unityBoard.boardRect == null)
            return;

        if (manualCalibrationOverlay == null)
        {
            manualCalibrationOverlay = new GameObject(
                "ManualCalibrationBoardOverlay",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            manualCalibrationOverlay.transform.SetParent(
                unityBoard.boardRect,
                false);
        }

        RectTransform rect =
            manualCalibrationOverlay.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = manualCalibrationOverlay.GetComponent<Image>();
        image.color = manualCalibrationOverlayColor;
        image.raycastTarget = false;
        manualCalibrationOverlay.transform.SetAsFirstSibling();
        manualCalibrationOverlay.SetActive(true);
    }

    private void HideManualCalibrationOverlay()
    {
        if (manualCalibrationOverlay != null)
            Destroy(manualCalibrationOverlay);
        manualCalibrationOverlay = null;
    }

    private void SetManualCalibrationStatus(
        string message,
        float durationSeconds)
    {
        manualCalibrationStatusMessage = message ?? string.Empty;
        manualCalibrationStatusUntil =
            float.IsPositiveInfinity(durationSeconds)
                ? float.PositiveInfinity
                : Time.unscaledTime + Mathf.Max(0f, durationSeconds);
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
            Debug.LogWarning("[Calibration] Tip offset changed. Repeat all five calibration steps using the corrected stylus tip.");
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

    private Vector3 GetHapticTipWorldPosition()
    {
        if ((enableTipOffsetCorrection || boardCalibrationUsesJointTipOffset) &&
            hapticPlugin != null &&
            hapticPlugin.TipOffsetCorrectionEnabled)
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
            BeginExperimentSession(
                experimentParticipantId,
                experimentSessionNo,
                ExperimentRunType.Experiment);
    }

    private void ShowExperimentSessionPrompt()
    {
        Canvas canvas = GetMainCanvas();
        if (canvas == null)
        {
            BeginExperimentSession(
                experimentParticipantId,
                experimentSessionNo,
                ExperimentRunType.Experiment);
            return;
        }

        EnsureUiInputModule();
        experimentPromptActive = true;
        experimentPromptSubmitting = false;
        experimentPromptCanvas = canvas;
        experimentRunTypeSelected = false;
        experimentConfidenceSelected = false;
        experimentConfidenceValueSelected = false;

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
        panelRect.sizeDelta = new Vector2(600f, 520f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.96f, 0.96f, 0.98f, 0.98f);
        panelImage.raycastTarget = false;

        CreatePromptText(panelRect, "Title", Ui("Exp1 로그 정보 입력", "Enter Exp1 Logging Info"), new Vector2(0f, -28f), new Vector2(540f, 42f), 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.black);
        CreatePromptText(panelRect, "ParticipantLabel", Ui("피험자 번호", "Participant ID"), new Vector2(-110f, -86f), new Vector2(160f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleRight, Color.black);
        CreatePromptText(panelRect, "SessionLabel", Ui("세션 번호", "Session No."), new Vector2(-110f, -138f), new Vector2(160f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleRight, Color.black);

        experimentParticipantInput = CreatePromptInput(panelRect, "ParticipantInput", "000", new Vector2(88f, -86f));
        experimentSessionInput = CreatePromptInput(panelRect, "SessionInput", Ui("자동", "Auto"), new Vector2(88f, -138f));

        CreatePromptText(panelRect, "RunTypeLabel", Ui("진행 유형을 먼저 선택하세요", "Select a run type first"), new Vector2(0f, -190f), new Vector2(540f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleCenter, Color.black);
        Button practice3Button = CreatePromptButton(panelRect, "Practice3Button", Ui("연습게임 (3분)", "Practice Game (3 min)"), new Vector2(-190f, -238f), new Vector2(170f, 46f));
        Button practice10Button = CreatePromptButton(panelRect, "Practice10Button", Ui("연습게임 (10분)", "Practice Game (10 min)"), new Vector2(0f, -238f), new Vector2(170f, 46f));
        Button actualButton = CreatePromptButton(panelRect, "ActualButton", Ui("실제 실험 (7분)", "Experiment (7 min)"), new Vector2(190f, -238f), new Vector2(170f, 46f));
        practice3Button.onClick.AddListener(() => SelectExperimentRunType(ExperimentRunType.Practice3Minutes));
        practice10Button.onClick.AddListener(() => SelectExperimentRunType(ExperimentRunType.Practice10Minutes));
        actualButton.onClick.AddListener(() => SelectExperimentRunType(ExperimentRunType.Experiment));
        experimentPractice3ButtonRect = practice3Button.transform as RectTransform;
        experimentPractice10ButtonRect = practice10Button.transform as RectTransform;
        experimentActualButtonRect = actualButton.transform as RectTransform;
        experimentPractice3ButtonImage = practice3Button.GetComponent<Image>();
        experimentPractice10ButtonImage = practice10Button.GetComponent<Image>();
        experimentActualButtonImage = actualButton.GetComponent<Image>();

        CreatePromptText(panelRect, "ConfidenceLabel", Ui("신뢰도 표시 여부를 선택하세요", "Select confidence display"), new Vector2(0f, -292f), new Vector2(540f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleCenter, Color.black);
        Button confidenceOnButton = CreatePromptButton(panelRect, "ConfidenceOnButton", Ui("신뢰도 O", "Confidence O"), new Vector2(-100f, -340f), new Vector2(185f, 46f));
        Button confidenceOffButton = CreatePromptButton(panelRect, "ConfidenceOffButton", Ui("신뢰도 X", "Confidence X"), new Vector2(100f, -340f), new Vector2(185f, 46f));
        confidenceOnButton.onClick.AddListener(() => SelectExperimentConfidenceVisibility(true));
        confidenceOffButton.onClick.AddListener(() => SelectExperimentConfidenceVisibility(false));
        experimentConfidenceOnButtonRect = confidenceOnButton.transform as RectTransform;
        experimentConfidenceOffButtonRect = confidenceOffButton.transform as RectTransform;
        experimentConfidenceOnButtonImage = confidenceOnButton.GetComponent<Image>();
        experimentConfidenceOffButtonImage = confidenceOffButton.GetComponent<Image>();

        experimentStartButton = CreatePromptButton(panelRect, "StartButton", Ui("옵션 선택 후 시작", "Select Options First"), new Vector2(0f, -408f), new Vector2(240f, 46f));
        experimentStartButton.onClick.AddListener(ConfirmExperimentSessionPrompt);
        experimentStartButton.interactable = false;
        experimentStartButtonRect = experimentStartButton.transform as RectTransform;

        CreatePromptText(panelRect, "Hint", Ui(
            "피험자 번호는 입력 그대로 저장 · 세션 '자동'은 다음 번호 사용",
            "Participant ID is saved as entered · session 'Auto' uses the next number"), new Vector2(0f, -468f), new Vector2(460f, 28f), 15, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.25f, 0.25f, 0.25f, 1f));
        UpdateExperimentRunTypeVisuals();
        UpdateExperimentConfidenceButtonVisuals();
        UpdateExperimentStartButtonState();
    }

    private void ConfirmExperimentSessionPrompt()
    {
        if (!experimentPromptActive || experimentPromptSubmitting)
            return;
        if (!experimentRunTypeSelected || !experimentConfidenceSelected)
            return;

        experimentPromptSubmitting = true;
        string participant = experimentParticipantInput != null ? experimentParticipantInput.text : string.Empty;
        string sessionText = experimentSessionInput != null ? experimentSessionInput.text : string.Empty;
        int sessionNo = 0;
        if (!string.IsNullOrWhiteSpace(sessionText) &&
            !IsAutomaticSessionText(sessionText) &&
            int.TryParse(sessionText.Trim(), out int parsedSessionNo))
        {
            sessionNo = Mathf.Max(1, parsedSessionNo);
        }

        confidenceValueVisible = experimentConfidenceValueSelected;
        confidenceGroup = confidenceValueVisible ? "confidence_o" : "confidence_x";
        BeginExperimentSession(participant, sessionNo, experimentSelectedRunType);

        if (experimentSessionPrompt != null)
            Destroy(experimentSessionPrompt);

        experimentSessionPrompt = null;
        experimentParticipantInput = null;
        experimentSessionInput = null;
        experimentStartButton = null;
        experimentStartButtonRect = null;
        experimentPractice3ButtonRect = null;
        experimentPractice10ButtonRect = null;
        experimentActualButtonRect = null;
        experimentConfidenceOnButtonRect = null;
        experimentConfidenceOffButtonRect = null;
        experimentPractice3ButtonImage = null;
        experimentPractice10ButtonImage = null;
        experimentActualButtonImage = null;
        experimentConfidenceOnButtonImage = null;
        experimentConfidenceOffButtonImage = null;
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
            ProcessExperimentPromptPress(mouse.position.ReadValue()))
        {
            return;
        }

        Pen pen = Pen.current;
        if (pen != null && pen.tip.wasPressedThisFrame &&
            ProcessExperimentPromptPress(pen.position.ReadValue()))
        {
            return;
        }

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            foreach (UnityEngine.InputSystem.Controls.TouchControl touch in touchscreen.touches)
            {
                if (touch.press.wasPressedThisFrame &&
                    ProcessExperimentPromptPress(touch.position.ReadValue()))
                {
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

        if (Input.GetMouseButtonDown(0) && ProcessExperimentPromptPress(Input.mousePosition))
        {
            return;
        }

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            if (touch.phase == TouchPhase.Began && ProcessExperimentPromptPress(touch.position))
            {
                return;
            }
        }
#endif
    }

    private bool ProcessExperimentPromptPress(Vector2 screenPoint)
    {
        Camera eventCamera = null;
        if (experimentPromptCanvas != null && experimentPromptCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            eventCamera = experimentPromptCanvas.worldCamera;

        if (experimentPractice3ButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(experimentPractice3ButtonRect, screenPoint, eventCamera))
        {
            SelectExperimentRunType(ExperimentRunType.Practice3Minutes);
            return true;
        }

        if (experimentPractice10ButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(experimentPractice10ButtonRect, screenPoint, eventCamera))
        {
            SelectExperimentRunType(ExperimentRunType.Practice10Minutes);
            return true;
        }

        if (experimentActualButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(experimentActualButtonRect, screenPoint, eventCamera))
        {
            SelectExperimentRunType(ExperimentRunType.Experiment);
            return true;
        }

        if (experimentConfidenceOnButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(experimentConfidenceOnButtonRect, screenPoint, eventCamera))
        {
            SelectExperimentConfidenceVisibility(true);
            return true;
        }

        if (experimentConfidenceOffButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(experimentConfidenceOffButtonRect, screenPoint, eventCamera))
        {
            SelectExperimentConfidenceVisibility(false);
            return true;
        }

        if (experimentStartButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(experimentStartButtonRect, screenPoint, eventCamera))
        {
            ConfirmExperimentSessionPrompt();
            return true;
        }

        return false;
    }

    private void SelectExperimentRunType(ExperimentRunType runType)
    {
        experimentSelectedRunType = runType;
        experimentRunTypeSelected = true;
        UpdateExperimentRunTypeVisuals();
        UpdateExperimentStartButtonState();
    }

    private void SelectExperimentConfidenceVisibility(bool visible)
    {
        experimentConfidenceValueSelected = visible;
        experimentConfidenceSelected = true;
        UpdateExperimentConfidenceButtonVisuals();
        UpdateExperimentStartButtonState();
    }

    private void UpdateExperimentStartButtonState()
    {
        if (experimentStartButton != null)
        {
            bool ready = experimentRunTypeSelected && experimentConfidenceSelected;
            experimentStartButton.interactable = ready;
            Text label = experimentStartButton.GetComponentInChildren<Text>(true);
            if (label != null)
                label.text = ready ? Ui("시작", "Start") : Ui("옵션 선택 후 시작", "Select Options First");
        }
    }

    private void UpdateExperimentRunTypeVisuals()
    {
        Color inactive = new Color(0.34f, 0.38f, 0.46f, 1f);
        Color selected = new Color(0.10f, 0.48f, 0.28f, 1f);
        if (experimentPractice3ButtonImage != null)
            experimentPractice3ButtonImage.color =
                experimentRunTypeSelected &&
                experimentSelectedRunType == ExperimentRunType.Practice3Minutes
                    ? selected
                    : inactive;
        if (experimentPractice10ButtonImage != null)
            experimentPractice10ButtonImage.color =
                experimentRunTypeSelected &&
                experimentSelectedRunType == ExperimentRunType.Practice10Minutes
                    ? selected
                    : inactive;
        if (experimentActualButtonImage != null)
            experimentActualButtonImage.color =
                experimentRunTypeSelected &&
                experimentSelectedRunType == ExperimentRunType.Experiment
                    ? selected
                    : inactive;
    }

    private void UpdateExperimentConfidenceButtonVisuals()
    {
        Color inactive = new Color(0.34f, 0.38f, 0.46f, 1f);
        Color selected = new Color(0.10f, 0.48f, 0.28f, 1f);
        if (experimentConfidenceOnButtonImage != null)
            experimentConfidenceOnButtonImage.color =
                experimentConfidenceSelected && experimentConfidenceValueSelected
                    ? selected
                    : inactive;
        if (experimentConfidenceOffButtonImage != null)
            experimentConfidenceOffButtonImage.color =
                experimentConfidenceSelected && !experimentConfidenceValueSelected
                    ? selected
                    : inactive;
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

    private void BeginExperimentSession(
        string participantId,
        int sessionNo,
        ExperimentRunType runType)
    {
        experimentParticipantId = string.IsNullOrWhiteSpace(participantId) ? "000" : participantId.Trim();
        if (string.IsNullOrWhiteSpace(experimentId))
            experimentId = "Exp1";
        currentRunType = runType;
        practiceSession = currentRunType != ExperimentRunType.Experiment;

        string logDirectory = string.IsNullOrWhiteSpace(experimentLogDirectory)
            ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data"
            : experimentLogDirectory;
        experimentSessionNo = sessionNo > 0
            ? Mathf.Max(1, sessionNo)
            : GomokuExperimentLogger.FindNextSessionNumber(logDirectory, experimentId, experimentParticipantId);
        NormalizeExperimentAssignments();

        if (unityBoard != null && unityBoard.api != null)
        {
            unityBoard.api.SetExperimentSession(experimentParticipantId, experimentSessionNo);
            ConfigureApiLogging(unityBoard.api);
        }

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
        experimentLogger.blockId = experimentBlockId;
        experimentLogger.confidenceGroup = confidenceGroup;
        experimentLogger.hapticOrder = hapticOrder;
        experimentLogger.session2ModeOrder = session2ModeOrder;
        experimentLogger.buildCommitHash = GetBuildCommitHash();
        experimentLogger.engineVersion = aiEngineVersion;
        experimentLogger.modelVersion = aiModelVersion;
        experimentLogger.randomSeed = experimentRandomSeed;
        experimentLogger.schemaVersion = GomokuExperimentLogger.CurrentSchemaVersion;
        experimentLogger.fileNameTag = practiceSession ? GetRunTypeLabel() : string.Empty;
        experimentLogger.logDirectory = string.IsNullOrWhiteSpace(experimentLogDirectory)
            ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data"
            : experimentLogDirectory;
        experimentLogger.CurrentGameNo = experimentGameNo;
        experimentLogger.CurrentMoveNo = experimentMoveNo;
        UpdateExperimentLoggerConditions();
        experimentLogger.InitializeIfNeeded();
        UpdateExperimentLoggerConditions();

        experimentSessionInitialized = experimentLogger.TryGetHealth(out string loggingHealthDetail);
        if (!experimentSessionInitialized)
        {
            Debug.LogError("[Gomoku][Exp1] Logging failed: " + loggingHealthDetail);
            ShowLoggingHealthBannerForSessionStart();
            return;
        }
        LogExperimentEvent("session_start",
            "{\"experiment_id\":\"" + EscapeLogString(experimentId) +
            "\",\"participant_id\":\"" + EscapeLogString(GomokuExperimentLogger.BuildParticipantCode(experimentParticipantId)) +
            "\",\"session_no\":" + experimentSessionNo +
            ",\"run_type\":\"" + GetRunTypeLabel() + "\"" +
            ",\"is_practice\":" + (practiceSession ? "true" : "false") +
            ",\"confidence_group\":\"" + EscapeLogString(confidenceGroup) + "\"" +
            ",\"confidence_value_visible\":" + (confidenceValueVisible ? "true" : "false") +
            ",\"practice_duration_minutes\":" + GetPracticeDurationMinutes() +
            ",\"game_time_limit_seconds\":" + GetGameTimeLimitSeconds().ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"}");
        LogSessionHeader();

        Debug.Log($"[Gomoku][Exp1] Logging to {experimentLogger.SessionLogDirectory}");
        ShowLoggingHealthBannerForSessionStart();
    }

    private void ConfigureApiLogging(GomokuApiClient api)
    {
        if (api == null)
            return;

        api.experimentId = experimentId;
        api.experimentBlockId = GetCurrentBlockId();
        api.experimentSchemaVersion = GomokuExperimentLogger.CurrentSchemaVersion;
        api.confidenceGroup = confidenceGroup;
        api.hapticOrder = hapticOrder;
        api.session2ModeOrder = session2ModeOrder;
        api.mappedForceMinNewtons = 0f;
        api.mappedForceMaxNewtons = GetNominalDeviceMaxForceNewtons();
        UpdateApiRequestContext(api);
        if (apiLoggingHooksAttached)
            return;

        api.OnClockSync += HandleClockSync;
        api.OnSystemQuality += HandleApiSystemQuality;
        api.OnRawApiRequest += HandleRawApiRequest;
        api.OnRawApiResponse += HandleRawApiResponse;
        apiLoggingHooksAttached = true;
    }

    private void HandleRawApiRequest(GomokuApiClient.ApiExchangeRecord record)
    {
        if (record == null)
            return;
        if (experimentLogger != null)
            experimentLogger.LogApiExchange("request", record);
        LogExperimentEvent("ai_api_request", GomokuExperimentLogger.JsonObject(
            GomokuExperimentLogger.JsonIntField("request_seq", record.request_seq),
            GomokuExperimentLogger.JsonStringField("request_id", record.request_id),
            GomokuExperimentLogger.JsonStringField("run_id", record.run_id),
            GomokuExperimentLogger.JsonIntField("game_no", record.game_no),
            GomokuExperimentLogger.JsonIntField("move_no", record.move_no),
            GomokuExperimentLogger.JsonStringField("move_event_id", record.move_event_id),
            GomokuExperimentLogger.JsonStringField("trial_id", record.trial_id),
            GomokuExperimentLogger.JsonStringField("endpoint", record.endpoint),
            GomokuExperimentLogger.JsonStringField("url", record.url),
            GomokuExperimentLogger.JsonStringField("board_hash", record.board_hash),
            GomokuExperimentLogger.JsonStringField("request_json", record.request_json)));
    }

    private void HandleRawApiResponse(GomokuApiClient.ApiExchangeRecord record)
    {
        if (record == null)
            return;
        if (experimentLogger != null)
            experimentLogger.LogApiExchange("response", record);
        LogExperimentEvent("ai_api_response", GomokuExperimentLogger.JsonObject(
            GomokuExperimentLogger.JsonIntField("request_seq", record.request_seq),
            GomokuExperimentLogger.JsonStringField("request_id", record.request_id),
            GomokuExperimentLogger.JsonStringField("run_id", record.run_id),
            GomokuExperimentLogger.JsonIntField("game_no", record.game_no),
            GomokuExperimentLogger.JsonIntField("move_no", record.move_no),
            GomokuExperimentLogger.JsonStringField("move_event_id", record.move_event_id),
            GomokuExperimentLogger.JsonStringField("trial_id", record.trial_id),
            GomokuExperimentLogger.JsonStringField("endpoint", record.endpoint),
            GomokuExperimentLogger.JsonStringField("board_hash", record.board_hash),
            GomokuExperimentLogger.JsonStringField("request_json", record.request_json),
            GomokuExperimentLogger.JsonStringField("response_raw", record.response_raw),
            GomokuExperimentLogger.JsonLongField("latency_ms", record.latency_ms),
            GomokuExperimentLogger.JsonLongField("http_status", record.http_status),
            GomokuExperimentLogger.JsonBoolField("success", record.success),
            GomokuExperimentLogger.JsonStringField("error", record.error),
            GomokuExperimentLogger.JsonIntField("retry_count", record.retry_count)));
    }

    private void HandleClockSync(GomokuApiClient.ClockSyncRecord record)
    {
        if (record == null)
            return;

        LogExperimentEvent("clock_sync", GomokuExperimentLogger.JsonObject(
            GomokuExperimentLogger.JsonStringField("request_id", record.request_id),
            GomokuExperimentLogger.JsonLongField("client_send_unix_ms", record.client_send_unix_ms),
            GomokuExperimentLogger.JsonLongField("client_receive_unix_ms", record.client_receive_unix_ms),
            GomokuExperimentLogger.JsonLongField("server_unix_ms", record.server_unix_ms),
            GomokuExperimentLogger.JsonLongField("round_trip_ms", record.round_trip_ms),
            GomokuExperimentLogger.JsonLongField("estimated_offset_ms", record.estimated_offset_ms),
            GomokuExperimentLogger.JsonBoolField("success", record.success),
            GomokuExperimentLogger.JsonStringField("error", record.error)));
    }

    private void HandleApiSystemQuality(GomokuApiClient.SystemQualityRecord record)
    {
        if (record == null)
            return;

        LogExperimentEvent("system_quality", GomokuExperimentLogger.JsonObject(
            GomokuExperimentLogger.JsonStringField("quality_event", record.event_type),
            GomokuExperimentLogger.JsonStringField("endpoint", record.endpoint),
            GomokuExperimentLogger.JsonLongField("http_status", record.http_status),
            GomokuExperimentLogger.JsonLongField("latency_ms", record.latency_ms),
            GomokuExperimentLogger.JsonIntField("retry_count", record.retry_count),
            GomokuExperimentLogger.JsonStringField("detail", record.detail)));
    }

    private void LogSessionHeader()
    {
        LogExperimentEvent("SESSION_HEADER", GomokuExperimentLogger.JsonObject(
            GomokuExperimentLogger.JsonStringField("log_schema_version", GomokuExperimentLogger.CurrentSchemaVersion),
            GomokuExperimentLogger.JsonStringField("block_id", GetCurrentBlockId()),
            GomokuExperimentLogger.JsonStringField("confidence_group", confidenceGroup),
            GomokuExperimentLogger.JsonStringField("haptic_order", hapticOrder),
            GomokuExperimentLogger.JsonStringField("session2_mode_order", session2ModeOrder),
            GomokuExperimentLogger.JsonStringField("run_type", GetRunTypeLabel()),
            GomokuExperimentLogger.JsonBoolField("is_practice", practiceSession),
            GomokuExperimentLogger.JsonIntField("practice_duration_minutes", GetPracticeDurationMinutes()),
            GomokuExperimentLogger.JsonStringField("unity_version", Application.unityVersion),
            GomokuExperimentLogger.JsonStringField("unity_app_version", Application.version),
            GomokuExperimentLogger.JsonStringField("unity_build_guid", Application.buildGUID),
            GomokuExperimentLogger.JsonStringField("commit_hash", GetBuildCommitHash()),
            GomokuExperimentLogger.JsonStringField("engine_version", aiEngineVersion),
            GomokuExperimentLogger.JsonStringField("model_version", aiModelVersion),
            GomokuExperimentLogger.JsonBoolField("api_log_colocated_with_session", true),
            GomokuExperimentLogger.JsonStringField("position_control_command_force_source", "native_global_spring_component_newtons"),
            GomokuExperimentLogger.JsonFloatField("f_max_n", GetXaiFeedbackMaxTotalForceNewtons()),
            GomokuExperimentLogger.JsonFloatField("f_min_n", GetXaiFeedbackMinForceNewtons()),
            GomokuExperimentLogger.JsonFloatField("spring_k_n_per_m", xaiFeedbackSpringStiffnessNewtonsPerMeter),
            GomokuExperimentLogger.JsonFloatField("spring_k_n_per_mm", xaiFeedbackSpringStiffnessNewtonsPerMeter / 1000f),
            GomokuExperimentLogger.JsonFloatField("maximum_total_guidance_force_n", GetXaiFeedbackMaxTotalForceNewtons()),
            GomokuExperimentLogger.JsonStringField("initial_confidence_force_mapping", "direct_linear"),
            GomokuExperimentLogger.JsonFloatField("repulsive_board_normal_weight", xaiBlockBoardNormalWeight),
            GomokuExperimentLogger.JsonFloatField("attractive_board_normal_weight", xaiAttractBoardNormalWeight),
            GomokuExperimentLogger.JsonFloatField("gamma", xaiAttractNonlinearGain),
            GomokuExperimentLogger.JsonFloatField("r_in_cells", xaiAttractStopCells),
            GomokuExperimentLogger.JsonFloatField("r_out_cells", xaiAttractRangeCells),
            GomokuExperimentLogger.JsonFloatField("dwell_seconds", physicalConflictAiIntentDwellSeconds),
            GomokuExperimentLogger.JsonFloatField("gap_seconds", 0f),
            GomokuExperimentLogger.JsonFloatField("timeout_seconds", xaiConflictTimeoutSeconds),
            GomokuExperimentLogger.JsonFloatField("game_time_limit_seconds", GetGameTimeLimitSeconds()),
            GomokuExperimentLogger.JsonFloatField("game_time_warning_seconds", Mathf.Clamp(gameTimeWarningSeconds, 0f, GetGameTimeLimitSeconds())),
            GomokuExperimentLogger.JsonStringField("game_time_start_anchor", "first_user_intent"),
            GomokuExperimentLogger.JsonStringField("game_timeout_result_category", "timeout_excluded_from_win_draw_loss"),
            GomokuExperimentLogger.JsonStringField("ai_strength", "server_role_configured")));
    }

    private void NormalizeExperimentAssignments()
    {
        string participantCode = GomokuExperimentLogger.BuildParticipantCode(experimentParticipantId);
        if (IsUnassignedValue(experimentBlockId))
            experimentBlockId = experimentId + "_" + participantCode + "_S" + experimentSessionNo;
        if (IsUnassignedValue(confidenceGroup))
            confidenceGroup = "per_trial_ui_visibility_logged";
        if (IsUnassignedValue(hapticOrder))
            hapticOrder = "runtime_mode_sequence_logged";
        if (IsUnassignedValue(session2ModeOrder))
            session2ModeOrder = "not_applicable_exp1";
        if (IsUnassignedValue(aiModelVersion))
            aiModelVersion = "server_model_recorded_in_api_log";
    }

    private static bool IsUnassignedValue(string value)
    {
        return string.IsNullOrWhiteSpace(value) ||
               string.Equals(value.Trim(), "unassigned", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value.Trim(), "unknown", StringComparison.OrdinalIgnoreCase);
    }

    private string GetCurrentBlockId()
    {
        string baseId = string.IsNullOrWhiteSpace(experimentBlockId) ? "unassigned" : experimentBlockId.Trim();
        return baseId + "_G" + Mathf.Max(1, experimentGameNo);
    }

    private void UpdateApiRequestContext(GomokuApiClient api)
    {
        if (api == null)
            return;

        string runId = experimentLogger != null ? experimentLogger.RunId : string.Empty;
        api.experimentBlockId = GetCurrentBlockId();
        api.SetExperimentRequestContext(
            runId,
            experimentGameNo,
            experimentMoveNo,
            preparedMoveIdentity ? currentMoveEventId : string.Empty,
            preparedMoveIdentity ? currentMoveTrialId : string.Empty);
    }

    private string GetRunTypeLabel()
    {
        switch (currentRunType)
        {
            case ExperimentRunType.Practice3Minutes:
                return "practice_3min";
            case ExperimentRunType.Practice10Minutes:
                return "practice_10min";
            default:
                return "experiment";
        }
    }

    private int GetPracticeDurationMinutes()
    {
        switch (currentRunType)
        {
            case ExperimentRunType.Practice3Minutes:
                return 3;
            case ExperimentRunType.Practice10Minutes:
                return 10;
            default:
                return 0;
        }
    }

    private static string GetBuildCommitHash()
    {
        string value = Environment.GetEnvironmentVariable("GOMOKU_GIT_COMMIT");
        if (!string.IsNullOrWhiteSpace(value))
            return value.Trim();

#if UNITY_EDITOR
        try
        {
            string projectRoot = Directory.GetParent(Application.dataPath)?.FullName;
            System.Diagnostics.ProcessStartInfo startInfo = new System.Diagnostics.ProcessStartInfo("git", "rev-parse --short HEAD")
            {
                WorkingDirectory = projectRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(startInfo))
            {
                if (process != null && process.WaitForExit(500))
                {
                    value = process.StandardOutput.ReadToEnd().Trim();
                    if (!string.IsNullOrWhiteSpace(value))
                        return value;
                }
            }
        }
        catch (Exception)
        {
            // Player builds use GOMOKU_GIT_COMMIT or the Unity build GUID.
        }
#endif
        return string.IsNullOrWhiteSpace(Application.buildGUID) ? "unknown" : "build-guid:" + Application.buildGUID;
    }

    private float GetNominalDeviceMaxForceNewtons()
    {
        return hapticPlugin != null && hapticPlugin.MaxForce > 0.0
            ? (float)hapticPlugin.MaxForce
            : 3.3f;
    }

    private void UpdateExperimentLoggerConditions()
    {
        if (experimentLogger == null)
            return;

        experimentLogger.SetConditions(GetXaiCondition(), GetHapticCondition());
        experimentLogger.blockId = GetCurrentBlockId();
        experimentLogger.CurrentGameNo = experimentGameNo;
        experimentLogger.CurrentMoveNo = experimentMoveNo;
        if (unityBoard != null && unityBoard.api != null)
            UpdateApiRequestContext(unityBoard.api);
    }

    private void EnsureForceTestLogger()
    {
        if (!experimentLoggingEnabled || !experimentSessionInitialized || forceTestLogger != null)
            return;

        GameObject loggerObject = new GameObject("GomokuForceTestLogger");
        forceTestLogger = loggerObject.AddComponent<GomokuExperimentLogger>();
        forceTestLogger.loggingEnabled = true;
        forceTestLogger.initializeOnAwake = false;
        forceTestLogger.experimentId = "test";
        forceTestLogger.participantId = experimentParticipantId;
        forceTestLogger.sessionNo = experimentSessionNo;
        forceTestLogger.orderPos = experimentOrderPos;
        forceTestLogger.blockId = experimentBlockId;
        forceTestLogger.confidenceGroup = confidenceGroup;
        forceTestLogger.hapticOrder = hapticOrder;
        forceTestLogger.session2ModeOrder = session2ModeOrder;
        forceTestLogger.buildCommitHash = GetBuildCommitHash();
        forceTestLogger.engineVersion = aiEngineVersion;
        forceTestLogger.modelVersion = aiModelVersion;
        forceTestLogger.randomSeed = experimentRandomSeed;
        forceTestLogger.logDirectory = string.IsNullOrWhiteSpace(experimentLogDirectory)
            ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data"
            : experimentLogDirectory;
        UpdateForceTestLoggerConditions();
        forceTestLogger.InitializeIfNeeded();
        forceTestLogger.LogEvent("force_test_session_start",
            "{\"mode\":10,\"storage\":\"Data/test\",\"log_schema_version\":\"" + GomokuExperimentLogger.CurrentSchemaVersion + "\"" +
            ",\"f_max_n\":" + GetForceTestMaxNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"f_min_n\":" + forceTestMinNewtons.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"block_id\":\"" + EscapeLogString(experimentBlockId) + "\"}", forceTestGameNo, forceTestMoveNo);
        Debug.Log($"[Gomoku][Mode10] Test logging to {forceTestLogger.SessionLogDirectory}");
    }

    private void UpdateForceTestLoggerConditions()
    {
        if (forceTestLogger == null)
            return;

        forceTestLogger.SetConditions("force_test", GetHapticCondition());
        forceTestLogger.CurrentGameNo = forceTestGameNo;
        forceTestLogger.CurrentMoveNo = forceTestMoveNo;
    }

    private void LogForceTestEvent(string eventType, string payloadJson)
    {
        EnsureForceTestLogger();
        if (forceTestLogger == null)
            return;

        UpdateForceTestLoggerConditions();
        forceTestLogger.LogEvent(eventType, payloadJson, forceTestGameNo, forceTestMoveNo);
    }

    private void LogExperimentEvent(string eventType, string payloadJson)
    {
        if (IsForceTestMode())
        {
            LogForceTestEvent(eventType, payloadJson);
            return;
        }

        if (!experimentLoggingEnabled || !experimentSessionInitialized || experimentLogger == null)
            return;

        UpdateExperimentLoggerConditions();
        experimentLogger.LogEvent(eventType, payloadJson, experimentGameNo, experimentMoveNo);
    }

    private void LogHumanMoveEvent(string sourceLabel, int row, int col, string outcome)
    {
        LogGameLifecycleStartOnce("first_committed_human_move");
        string touchInputType = ResolveTouchInputType(sourceLabel);
        string classificationMethod = ResolveTouchClassificationMethod(sourceLabel);
        bool classificationReliable = ResolveTouchClassificationReliable(sourceLabel);
        StartGameTimerFromFirstUserIntent(row, col, sourceLabel);
        experimentMoveNo++;
        if (!preparedMoveIdentity || preparedMoveNo != experimentMoveNo)
            PrepareUpcomingMoveIdentity(experimentMoveNo);
        preparedMoveIdentity = false;
        preparedMoveNo = 0;
        undoableMoveEventId = currentMoveEventId;
        undoableMoveTrialId = currentMoveTrialId;
        undoableMoveNo = experimentMoveNo;
        undoableMoveRow = row;
        undoableMoveCol = col;
        participantUndoWindowOpen = true;
        LogExperimentEvent("human_move",
            "{\"event_id\":\"" + EscapeLogString(currentMoveEventId) +
             "\",\"trial_id\":\"" + EscapeLogString(currentMoveTrialId) +
             "\",\"source\":\"" + EscapeLogString(sourceLabel) +
             "\",\"touch_input_type\":\"" + EscapeLogString(touchInputType) +
             "\",\"touch_classification_method\":\"" + EscapeLogString(classificationMethod) +
             "\",\"touch_classification_reliable\":" + (classificationReliable ? "true" : "false") +
             ",\"row\":" + row +
            ",\"col\":" + col +
            ",\"outcome\":\"" + EscapeLogString(outcome) +
            "\",\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"}");
    }

    private void PrepareUpcomingMoveIdentity(int moveNo)
    {
        experimentMoveEventSequence++;
        string runId = experimentLogger != null && !string.IsNullOrWhiteSpace(experimentLogger.RunId)
            ? experimentLogger.RunId
            : "uninitialized";
        currentMoveTrialId = runId + ":G" + experimentGameNo + ":M" + moveNo;
        currentMoveEventId =
            currentMoveTrialId + ":E" + experimentMoveEventSequence;
        preparedMoveIdentity = true;
        preparedMoveNo = moveNo;
    }

    private void CloseParticipantUndoWindow()
    {
        participantUndoWindowOpen = false;
        undoableMoveEventId = string.Empty;
        undoableMoveTrialId = string.Empty;
        undoableMoveNo = 0;
        undoableMoveRow = -1;
        undoableMoveCol = -1;
    }

    private void LogUndoRejected(string reason)
    {
        LogExperimentEvent("undo_rejected",
            "{\"success\":false" +
            ",\"policy\":\"latest_human_before_ai_response_only\"" +
            ",\"reason\":\"" + EscapeLogString(reason) + "\"" +
            ",\"candidate_event_id\":\"" + EscapeLogString(undoableMoveEventId) + "\"" +
            ",\"trial_id\":\"" + EscapeLogString(undoableMoveTrialId) + "\"}");
    }

    private void LogPreMoveBoardSnapshot(int row, int col, string source)
    {
        string snapshot = unityBoard != null && unityBoard.api != null
            ? unityBoard.api.GetBoardSnapshotString()
            : "unavailable";
        LogExperimentEvent("pre_move_board_snapshot", GomokuExperimentLogger.JsonObject(
            GomokuExperimentLogger.JsonStringField("board_notation", snapshot),
            GomokuExperimentLogger.JsonIntField("row", row),
            GomokuExperimentLogger.JsonIntField("col", col),
            GomokuExperimentLogger.JsonStringField("source", source)));
    }

    private void SampleHapticStream()
    {
        GomokuExperimentLogger activeLogger = IsForceTestMode() ? forceTestLogger : experimentLogger;
        if (!experimentLoggingEnabled || !experimentSessionInitialized || activeLogger == null || stylusTip == null || hapticStreamHz <= 0)
            return;

        float period = 1f / Mathf.Max(1, hapticStreamHz);
        if (Time.time < nextHapticSampleTime)
            return;

        Vector3 position = stylusTip.position;
        Vector3 velocity = Vector3.zero;
        if (lastHapticSampleTime >= 0f && Time.time > lastHapticSampleTime)
            velocity = (position - lastHapticSamplePosition) / Mathf.Max(0.0001f, Time.time - lastHapticSampleTime);

        string hapticPhase = GetHapticPhaseLabel();
        Vector3 commandedForce = Vector3.zero;
        bool forceActive = false;
        if (IsForceTestMode())
        {
            commandedForce = forceTestCommandWorldNewtons;
            forceActive = commandedForce.sqrMagnitude > 0.00000001f;
        }
        else if (xaiCommandWorldNewtons.sqrMagnitude > 0.00000001f)
        {
            commandedForce = xaiCommandWorldNewtons;
            forceActive = true;
        }
        else if (hapticPlugin != null && hapticPlugin.ForceOutputEnabled && hapticPlugin.SpringAnchorObj != null)
        {
            commandedForce = hapticPlugin.GlobalSpringForceNewtons;
            forceActive = hapticPlugin.SpringGMag > 0f &&
                          commandedForce.sqrMagnitude > 0.00000001f;
        }

        bool attributableForceActive = IsForceTestMode() ||
                                       (forceActive &&
                                        (hapticPhase == "AI-move" ||
                                         hapticPhase == "dwell" ||
                                         hapticPhase == "feedback"));
        if (!attributableForceActive && !IsForceTestMode())
            commandedForce = Vector3.zero;

        int targetX = assistTargetCell.x;
        int targetY = assistTargetCell.y;
        Vector3 tipDeviceMm = hapticPlugin != null ? hapticPlugin.TipPositionDeviceMm : Vector3.zero;
        Vector3 gimbalDeviceMm = hapticPlugin != null ? hapticPlugin.GimbalPositionDeviceMm : Vector3.zero;
        Vector3 gimbalWorld = hapticPlugin != null ? hapticPlugin.GetGimbalPositionWorld() : stylusTip.position;
        Vector3 actualForceNewtons = hapticPlugin != null ? hapticPlugin.CurrentForce : Vector3.zero;
        // Force is rendered while the participant is resolving the upcoming
        // move, before LogHumanMoveEvent increments experimentMoveNo.
        int activeMoveNo = IsForceTestMode()
            ? forceTestMoveNo
            : attributableForceActive ? experimentMoveNo + 1 : experimentMoveNo;
        float sampleDeltaMs = lastHapticSampleTime >= 0f ? (Time.time - lastHapticSampleTime) * 1000f : 0f;
        bool deviceConnected = hapticPlugin != null &&
                               !string.Equals(hapticPlugin.ModelType, "Not Connected", StringComparison.OrdinalIgnoreCase);
        bool touchContact = IsTouchContactActive();
        string touchInputType = ResolveActiveTouchInputType(touchContact);
        string touchClassificationMethod = ResolveActiveTouchClassificationMethod(touchContact);
        bool touchClassificationReliable = ResolveActiveTouchClassificationReliable(touchContact);
        Vector3 forceReference = xaiCommandWorldNewtons.sqrMagnitude > 0.00000001f
            ? xaiEquivalentSpringAnchorWorld
            : hapticPlugin != null && hapticPlugin.SpringAnchorObj != null
                ? hapticPlugin.SpringAnchorObj.transform.position
                : Vector3.zero;
        GomokuExperimentLogger.HapticSampleMetadata metadata = new GomokuExperimentLogger.HapticSampleMetadata
        {
            mode = IsForceTestMode() ? "10" : inputMode.ToString(),
            modeLabel = GetInputModeLabel(),
            phase = hapticPhase,
            forcefieldType = GetActiveForcefieldType(attributableForceActive),
            forceReferenceKind = GetForceReferenceKind(attributableForceActive),
            forceReferenceWorld = forceReference,
            touchContact = touchContact,
            stylusButtonPressed = stylusButtonPressed,
            deviceConnected = deviceConnected,
            frameDeltaMs = Time.unscaledDeltaTime * 1000f,
            sampleDeltaMs = sampleDeltaMs,
            gameNo = IsForceTestMode() ? forceTestGameNo : experimentGameNo,
            midAirTargetActive = false,
            midAirTargetWorld = Vector3.zero,
            gimbalDeviceMm = gimbalDeviceMm,
            gimbalWorld = gimbalWorld,
            moveEventId = attributableForceActive && preparedMoveIdentity ? currentMoveEventId : string.Empty,
            trialId = attributableForceActive && preparedMoveIdentity ? currentMoveTrialId : string.Empty,
            touchInputType = touchInputType,
            touchClassificationMethod = touchClassificationMethod,
            touchClassificationReliable = touchClassificationReliable
        };
        activeLogger.LogHapticSample(position, velocity, commandedForce, attributableForceActive, targetX, targetY,
            activeMoveNo, tipDeviceMm, actualForceNewtons, metadata);

        LogRuntimeQualityIfNeeded(sampleDeltaMs, period * 1000f, deviceConnected);

        lastHapticSamplePosition = position;
        lastHapticSampleTime = Time.time;
        nextHapticSampleTime = Time.time + period;
    }

    private string GetHapticPhaseLabel()
    {
        if (unityBoard != null && unityBoard.gameStatus != "Playing")
            return "post";
        if (!xaiIntentReady)
            return "idle";

        switch (physicalConflictPhase)
        {
            case PhysicalConflictPhase.UserIntentShown:
                return "intent";
            case PhysicalConflictPhase.ExpressingAiIntent:
                return aiIntentArrivalDetectedAt >= 0f ? "dwell" : "AI-move";
            case PhysicalConflictPhase.FeedbackActive:
                return "feedback";
            default:
                return "idle";
        }
    }

    private string GetActiveForcefieldType(bool forceActive)
    {
        if (!forceActive)
            return "none";
        if (physicalConflictPhase == PhysicalConflictPhase.ExpressingAiIntent)
            return "position_control_ai";
        if (IsForceTestMode())
            return forceTestDirection == ForceTestDirection.Attractive ? "attractive_ai" : "repulsive_user";

        string condition = GetHapticCondition();
        if (condition.IndexOf("attract", StringComparison.OrdinalIgnoreCase) >= 0)
            return "attractive_ai";
        if (condition.IndexOf("repuls", StringComparison.OrdinalIgnoreCase) >= 0 ||
            condition.IndexOf("block", StringComparison.OrdinalIgnoreCase) >= 0)
            return "repulsive_user";
        return "position_control";
    }

    private string GetForceReferenceKind(bool forceActive)
    {
        string fieldType = GetActiveForcefieldType(forceActive);
        if (fieldType == "attractive_ai" || fieldType.IndexOf("position_control_ai", StringComparison.Ordinal) >= 0)
            return "p_AI";
        if (fieldType == "repulsive_user")
            return "p_user";
        return fieldType == "none" ? "none" : "spring_anchor";
    }

    private bool IsTouchContactActive()
    {
#if ENABLE_INPUT_SYSTEM
        if (Pen.current != null && Pen.current.tip.isPressed)
            return true;
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            return true;
        if (Mouse.current != null && Mouse.current.leftButton.isPressed)
            return true;
        return stylusSurfaceTouchLatched;
#else
        return stylusSurfaceTouchLatched || Input.GetMouseButton(0);
#endif
    }

    private static string NormalizeTouchInputType(string sourceLabel)
    {
        string source = sourceLabel ?? string.Empty;
        if (source.IndexOf("pen", StringComparison.OrdinalIgnoreCase) >= 0 ||
            source.IndexOf("stylus", StringComparison.OrdinalIgnoreCase) >= 0 ||
            source.IndexOf("phantom", StringComparison.OrdinalIgnoreCase) >= 0)
            return "pen";
        if (source.IndexOf("finger", StringComparison.OrdinalIgnoreCase) >= 0 ||
            source.IndexOf("screen touch", StringComparison.OrdinalIgnoreCase) >= 0 ||
            source.IndexOf("screentouch", StringComparison.OrdinalIgnoreCase) >= 0 ||
            source.IndexOf("touchscreen", StringComparison.OrdinalIgnoreCase) >= 0)
            return "hand";
        if (source.IndexOf("mouse", StringComparison.OrdinalIgnoreCase) >= 0)
            return "mouse";
        return "unknown";
    }

    private string ResolveTouchInputType(string sourceLabel)
    {
        string resolved = NormalizeTouchInputType(sourceLabel);
        return resolved != "unknown" ? resolved : NormalizeTouchInputType(lastClassifiedTouchSource);
    }

    private string ResolveTouchClassificationMethod(string sourceLabel)
    {
        sourceLabel = sourceLabel ?? string.Empty;
        string resolved = NormalizeTouchInputType(sourceLabel);
        if (resolved == "pen" && sourceLabel.IndexOf("stylus", StringComparison.OrdinalIgnoreCase) >= 0)
            return "haptic_stylus_button";
        if (resolved == "mouse")
            return "mouse_fallback";
        return resolved == "unknown" ? lastTouchClassificationMethod : lastTouchClassificationMethod;
    }

    private bool ResolveTouchClassificationReliable(string sourceLabel)
    {
        sourceLabel = sourceLabel ?? string.Empty;
        string resolved = NormalizeTouchInputType(sourceLabel);
        if (resolved == "pen" && sourceLabel.IndexOf("stylus", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        return resolved == "mouse" ? false : lastTouchClassificationReliable;
    }

    private string ResolveActiveTouchInputType(bool touchContact)
    {
        if (!touchContact)
            return "none";
        if (stylusButtonPressed)
            return "pen";
#if ENABLE_INPUT_SYSTEM
        if (Pen.current != null && Pen.current.tip.isPressed)
            return "pen";
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            return ResolveTouchInputType(lastClassifiedTouchSource);
        if (Mouse.current != null && Mouse.current.leftButton.isPressed)
            return "mouse";
#endif
        return ResolveTouchInputType(lastClassifiedTouchSource);
    }

    private string ResolveActiveTouchClassificationMethod(bool touchContact)
    {
        if (!touchContact)
            return "none";
        if (stylusButtonPressed)
            return "haptic_stylus_button";
#if ENABLE_INPUT_SYSTEM
        if (Pen.current != null && Pen.current.tip.isPressed)
            return "input_system_pen_device";
        if (Mouse.current != null && Mouse.current.leftButton.isPressed &&
            (Touchscreen.current == null || !Touchscreen.current.primaryTouch.press.isPressed))
            return "mouse_fallback";
#endif
        return lastTouchClassificationMethod;
    }

    private bool ResolveActiveTouchClassificationReliable(bool touchContact)
    {
        if (!touchContact)
            return false;
        if (stylusButtonPressed)
            return true;
#if ENABLE_INPUT_SYSTEM
        if (Pen.current != null && Pen.current.tip.isPressed)
            return true;
        if (Mouse.current != null && Mouse.current.leftButton.isPressed &&
            (Touchscreen.current == null || !Touchscreen.current.primaryTouch.press.isPressed))
            return false;
#endif
        return lastTouchClassificationReliable;
    }

    private void LogRuntimeQualityIfNeeded(float sampleDeltaMs, float expectedSampleMs, bool deviceConnected)
    {
        if (Time.unscaledDeltaTime >= 0.05f && Time.unscaledTime - lastFrameDropEventAt >= 1f)
        {
            lastFrameDropEventAt = Time.unscaledTime;
            LogExperimentEvent("system_quality", "{\"quality_event\":\"frame_drop\",\"frame_delta_ms\":" +
                (Time.unscaledDeltaTime * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        }

        if (sampleDeltaMs > expectedSampleMs * 2.5f && Time.unscaledTime - lastHapticGapEventAt >= 1f)
        {
            lastHapticGapEventAt = Time.unscaledTime;
            LogExperimentEvent("system_quality", "{\"quality_event\":\"haptic_sample_period_deviation\",\"expected_ms\":" +
                expectedSampleMs.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"actual_ms\":" + sampleDeltaMs.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        }

        if (!deviceConnectionStateInitialized || deviceConnected != lastLoggedDeviceConnected)
        {
            string eventName = !deviceConnectionStateInitialized ? "device_state_initial" : (deviceConnected ? "device_reconnected" : "device_disconnected");
            LogExperimentEvent("system_quality", "{\"quality_event\":\"" + eventName + "\",\"connected\":" +
                (deviceConnected ? "true" : "false") + "}");
            deviceConnectionStateInitialized = true;
            lastLoggedDeviceConnected = deviceConnected;
        }
    }

    private string GetXaiCondition()
    {
        return IsSharedXaiMode() ? "on" : "off";
    }

    private string GetHapticCondition()
    {
        switch (inputMode)
        {
            case 3:
                return "repulsive";
            case 4:
                return "attractive";
            case 10:
                string forceTestLimitLabel = GetForceTestMaxNewtons().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "N";
                return forceTestDirection == ForceTestDirection.Attractive
                    ? "force_test_attractive_" + forceTestLimitLabel
                    : "force_test_repulsive_" + forceTestLimitLabel;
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

        if (IsForceTestMode())
        {
            UpdateCurrentCellFromPosition(GetStabilizedPressPosition());
            HandleForceTestTargetPlacement(currentCell, "Stylus");
            return;
        }

        if (unityBoard.gameStatus != "Playing")
        {
            OnNewGameClicked();
            return;
        }

        if (!unityBoard.IsHumanTurn)
        {
            Debug.Log("[Gomoku] Human move ignored because the board is currently at the AI-turn state. Participant Undo is only available before the opponent AI responds.");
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

    public void TriggerToggleXaiForceMonitor()
    {
        ToggleXaiForceMonitor();
    }

    public void TriggerToggleExplicitXaiDetails()
    {
        ToggleExplicitXaiDetails();
    }

    public void TriggerForceTestAttractive()
    {
        SetForceTestDirection(ForceTestDirection.Attractive);
    }

    public void TriggerForceTestRepulsive()
    {
        SetForceTestDirection(ForceTestDirection.Repulsive);
    }

    private void ToggleModeGuidePanel()
    {
        EnsureModeGuidePanel();
        if (modeGuidePanel != null)
            SetModeGuideVisible(!modeGuideVisible);
    }

    private void SetModeGuideVisible(bool visible)
    {
        modeGuideVisible = visible;
        if (modeGuidePanel == null)
            return;

        modeGuidePanel.SetActive(visible);
        if (visible)
            modeGuidePanel.transform.SetAsLastSibling();
    }

    private void EnsureModeGuidePanel()
    {
        if (modeGuidePanel != null)
            return;

        Canvas canvas = GetMainCanvas();
        if (canvas == null)
            return;

        Transform existing = canvas.transform.Find("Exp1ModeGuidePanel");
        if (existing != null)
        {
            modeGuidePanel = existing.gameObject;
            modeGuideVisible = modeGuidePanel.activeSelf;
            return;
        }

        modeGuidePanel = new GameObject("Exp1ModeGuidePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        modeGuidePanel.transform.SetParent(canvas.transform, false);
        RectTransform overlayRect = modeGuidePanel.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;

        Image overlayImage = modeGuidePanel.GetComponent<Image>();
        overlayImage.color = new Color(0.01f, 0.015f, 0.035f, 0.78f);
        overlayImage.raycastTarget = false;

        GameObject card = new GameObject("GuideCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        card.transform.SetParent(modeGuidePanel.transform, false);
        RectTransform cardRect = card.GetComponent<RectTransform>();
        cardRect.anchorMin = new Vector2(0.08f, 0.06f);
        cardRect.anchorMax = new Vector2(0.92f, 0.94f);
        cardRect.offsetMin = Vector2.zero;
        cardRect.offsetMax = Vector2.zero;
        Image cardImage = card.GetComponent<Image>();
        cardImage.color = new Color(0.055f, 0.07f, 0.12f, 0.97f);
        cardImage.raycastTarget = false;

        Text title = CreateModeGuideText(cardRect, "Title", 32, FontStyle.Bold, TextAnchor.MiddleCenter);
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -18f);
        titleRect.sizeDelta = new Vector2(-48f, 64f);
        title.text = Ui(
            "모드 안내 — Exp1\n<size=17><color=#9FC9FF>H 키를 다시 누르면 닫힙니다</color></size>",
            "Mode Guide — Exp1\n<size=17><color=#9FC9FF>Press H again to close</color></size>");

        Text body = CreateModeGuideText(cardRect, "ModeDescriptions", 22, FontStyle.Normal, TextAnchor.UpperLeft);
        RectTransform bodyRect = body.rectTransform;
        bodyRect.anchorMin = Vector2.zero;
        bodyRect.anchorMax = Vector2.one;
        bodyRect.offsetMin = new Vector2(38f, 26f);
        bodyRect.offsetMax = new Vector2(-38f, -94f);
        body.lineSpacing = 1.12f;
        body.resizeTextForBestFit = true;
        body.resizeTextMinSize = 14;
        body.resizeTextMaxSize = 22;
        body.text = BuildModeGuideText();

        SetModeGuideVisible(false);
    }

    private static Text CreateModeGuideText(RectTransform parent, string name, int fontSize, FontStyle style, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = Color.white;
        text.supportRichText = true;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
        return text;
    }

    private string BuildModeGuideText()
    {
        return UseEnglishUi
            ? "<size=23><b><color=#75D8FF>Game Modes</color></b></size>\n" +
              "<b>0  Practice</b>  — practice freely without haptic feedback\n" +
              "<b>1  Manual</b>  — place stones directly without physical AI intervention\n" +
              "<b>2  Conflict None</b>  — compare AI/user intent; no conflict force is provided\n" +
              "<b>3  Conflict Repulsive</b>  — on conflict, push away from the AI recommendation\n" +
              "<b>4  Conflict Attractive</b>  — on conflict, pull toward the AI recommendation\n" +
              "<b>F11  Force Test</b>  — test Attractive/Repulsive force magnitudes\n\n" +
              "<size=23><b><color=#FFD477>Force Test Controls</color></b></size>\n" +
              "<b>A</b> Attractive   <b>R</b> Repulsive   <b>1–7</b> max force   <b>Z</b> log discomfort\n\n" +
              "<size=23><b><color=#9FE3B1>Common Controls</color></b></size>\n" +
              "<b>C</b> restart 5-point calibration   <b>T</b> toggle stylus-button placement   <b>S</b> toggle shadow   <b>N</b> new game\n" +
              "<b>Undo</b> undo only the latest user move before the AI responds — for touch/device error correction\n" +
              "<b>E</b> toggle XAI info   <b>X</b> toggle confidence value   <b>M</b> toggle confidence force mapping / static 3.0 N\n" +
              "<b>V</b> toggle Force Field   <b>F</b> toggle Force output   <b>H</b> toggle this guide\n" +
              "<size=16><color=#AAB7CC>Developer Calibration: F5 save shared best · F6 load shared best · F9 tip calibration · F10 manual XY calibration</color></size>"
            : "<size=23><b><color=#75D8FF>게임 모드</color></b></size>\n" +
              "<b>0  Practice</b>  — 햅틱 피드백 없이 자유롭게 연습\n" +
              "<b>1  Manual</b>  — AI의 물리적 개입 없이 직접 착수\n" +
              "<b>2  Conflict None</b>  — AI/사용자 의도 비교, 충돌 힘은 제공하지 않음\n" +
              "<b>3  Conflict Repulsive</b>  — 충돌 시 AI 추천점에서 밀어내는 힘 제공\n" +
              "<b>4  Conflict Attractive</b>  — 충돌 시 AI 추천점으로 끌어당기는 힘 제공\n" +
              "<b>F11  Force Test</b>  — Attractive/Repulsive 힘 크기 시험 모드\n\n" +
              "<size=23><b><color=#FFD477>Force Test 조작</color></b></size>\n" +
              "<b>A</b> Attractive   <b>R</b> Repulsive   <b>1–7</b> 최대 힘 선택   <b>Z</b> 불편감 기록\n\n" +
              "<size=23><b><color=#9FE3B1>공통 조작</color></b></size>\n" +
              "<b>C</b> 5점 Calibration 재시작   <b>T</b> 스타일러스 버튼 착수 토글   <b>S</b> 그림자 토글   <b>N</b> 새 게임\n" +
              "<b>Undo</b> AI 응답 전 직전 사용자 수만 취소 — 터치·장치 오류 수정 전용\n" +
              "<b>E</b> XAI 정보 토글   <b>X</b> 신뢰도 수치 토글   <b>M</b> Confidence 힘 매핑 / Static 3.0 N 토글\n" +
              "<b>V</b> Force Field 토글   <b>F</b> Force 출력창 토글   <b>H</b> 이 안내창 토글\n" +
              "<size=16><color=#AAB7CC>개발자 Calibration: F5 공용 best 저장 · F6 공용 best 불러오기 · F9 팁 보정 · F10 수동 XY 보정</color></size>";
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
            SetRuntimeControlButtonLabel("ForceVisualization", "V Field");
            SetRuntimeControlButtonLabel("ForceMonitor", "F Output");
            SetRuntimeControlButtonLabel("ExplicitXai", "E XAI");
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
        int[] modeValues = { 0, 1, 2, 3, 4, 10 };
        string[] modeLabels = { "0 Practice", "1 Manual", "2 None", "3 Repel", "4 Attract", "10 Force" };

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
        CreateRuntimeControlButton("ResetCalibration", "C Calib", new Vector2(left + 4f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerResetCalibration);
        CreateRuntimeControlButton("ForceVisualization", "V Field", new Vector2(left, -94f), actionSize).onClick.AddListener(TriggerToggleXaiForceVisualization);
        CreateRuntimeControlButton("ForceMonitor", "F Output", new Vector2(left + 1f * (actionSize.x + gap), -94f), actionSize).onClick.AddListener(TriggerToggleXaiForceMonitor);
        CreateRuntimeControlButton("ExplicitXai", "E XAI", new Vector2(left + 2f * (actionSize.x + gap), -94f), actionSize).onClick.AddListener(TriggerToggleExplicitXaiDetails);
        CreateRuntimeControlButton("ForceTestAttractive", "A Attr", new Vector2(left + 3f * (actionSize.x + gap), -94f), actionSize).onClick.AddListener(TriggerForceTestAttractive);
        CreateRuntimeControlButton("ForceTestRepulsive", "R Block", new Vector2(left + 4f * (actionSize.x + gap), -94f), actionSize).onClick.AddListener(TriggerForceTestRepulsive);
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
        if ((!enableScreenTouchInput && !IsScreenOnlyFallbackActive()) ||
            unityBoard == null || unityBoard.boardRect == null)
            return;

        UpdateScreenOnlyMouseHover();
        bool handled = false;

#if ENABLE_INPUT_SYSTEM
        Pen pen = Pen.current;
        if (pen != null && pen.tip.wasPressedThisFrame)
            handled = TryHandleScreenBoardTouch(pen.position.ReadValue(), null, "PenTouch", true);

        if (handled)
            return;

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            foreach (var touch in touchscreen.touches)
            {
                if (!touch.press.wasPressedThisFrame)
                    continue;

                handled = TryHandleScreenBoardTouch(touch.position.ReadValue(), null, "ScreenTouch", true);
                if (handled)
                    break;
            }
        }

        if (handled)
            return;

        Mouse mouse = Mouse.current;
        bool penIsStillDown = pen != null && pen.tip.isPressed;
        if (!stylusSurfaceTouchLatched && !penIsStillDown && mouse != null && mouse.leftButton.wasPressedThisFrame)
            TryHandleScreenBoardTouch(mouse.position.ReadValue(), null, "Mouse", false);
#else
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began)
                    continue;

                handled = TryHandleScreenBoardTouch(touch.position, null, "ScreenTouch", true);
                if (handled)
                    break;
            }
        }

        if (!handled && Input.GetMouseButtonDown(0))
            TryHandleScreenBoardTouch(Input.mousePosition, null, "Mouse", false);
#endif
    }

    private void UpdateScreenOnlyMouseHover()
    {
        if (!IsScreenOnlyFallbackActive() || unityBoard == null)
        {
            mouseBoardHoverValid = false;
            return;
        }

#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        mouseBoardHoverValid = mouse != null &&
                               TryUpdateMouseBoardHover(mouse.position.ReadValue());
#else
        mouseBoardHoverValid = TryUpdateMouseBoardHover(Input.mousePosition);
#endif
    }

    private bool TryUpdateMouseBoardHover(Vector2 screenPosition)
    {
        if (!unityBoard.TryScreenPointToCell(
                screenPosition, null, out Vector2Int cell, out Vector2 uv))
            return false;

        currentCell = cell;
        currentUV = uv;
        return true;
    }

    private bool TryHandleScreenBoardTouch(Vector2 screenPosition, Camera eventCamera, string sourceLabel, bool detectStylusContact)
    {
        if (lastScreenTouchFrame == Time.frameCount)
            return false;

        if (unityBoard == null || !unityBoard.TryScreenPointToCell(screenPosition, eventCamera, out Vector2Int cell, out Vector2 uv))
            return false;

        lastScreenTouchFrame = Time.frameCount;
        if (detectStylusContact && requireStylusLiftBetweenTouches && stylusSurfaceTouchLatched)
        {
            // A single physical pen contact can be reported first as Pen and then
            // again as Touchscreen. Once a pen press is latched, consume every
            // contact-style board event until a real board-normal lift re-arms it.
            Debug.Log("[Gomoku] Contact event ignored until the stylus is lifted in the board-normal (Z) direction.");
            return true;
        }

        bool isStylusContact = detectStylusContact &&
                                (string.Equals(sourceLabel, "PenTouch", StringComparison.Ordinal) || IsLikelyStylusScreenTouch(cell));
        string classifiedSource = isStylusContact
            ? "PenTouch"
            : string.Equals(sourceLabel, "ScreenTouch", StringComparison.Ordinal)
                ? "FingerTouch"
                : "MouseFallback";
        string classificationMethod = isStylusContact
            ? string.Equals(sourceLabel, "PenTouch", StringComparison.Ordinal)
                ? "input_system_pen_device"
                : "touchscreen_phantom_tip_xy_z_match"
            : string.Equals(sourceLabel, "ScreenTouch", StringComparison.Ordinal)
                ? "touchscreen_tip_not_associated"
                : "mouse_fallback";
        bool classificationReliable = !string.Equals(classifiedSource, "MouseFallback", StringComparison.Ordinal);
        lastClassifiedTouchSource = classifiedSource;
        lastTouchClassificationMethod = classificationMethod;
        lastTouchClassificationReliable = classificationReliable;
        LogExperimentEvent("touch_source_classified",
            "{\"source\":\"" + EscapeLogString(classifiedSource) +
            "\",\"touch_input_type\":\"" + EscapeLogString(NormalizeTouchInputType(classifiedSource)) +
            "\",\"method\":\"" + EscapeLogString(classificationMethod) +
            "\",\"classification_reliable\":" + (classificationReliable ? "true" : "false") +
            ",\"row\":" + cell.y + ",\"col\":" + cell.x + "}");
        if (isStylusContact && requireStylusLiftBetweenTouches)
        {
            stylusSurfaceTouchLatched = true;
            stylusTouchReleaseHoldElapsed = 0f;
            sourceLabel = "PenTouch";
        }

        HandleBoardCellTouch(cell, uv, sourceLabel);
        return true;
    }

    private void UpdateStylusTouchLiftGate()
    {
        if (!requireStylusLiftBetweenTouches)
        {
            stylusSurfaceTouchLatched = false;
            stylusTouchReleaseHoldElapsed = 0f;
            return;
        }

        if (!stylusSurfaceTouchLatched)
        {
            stylusTouchReleaseHoldElapsed = 0f;
            return;
        }

        if (!TryGetStylusBoardSurfaceDistance(out float distance, out _) ||
            distance < Mathf.Max(0.001f, stylusTouchReleaseDistance))
        {
            stylusTouchReleaseHoldElapsed = 0f;
            return;
        }

        stylusTouchReleaseHoldElapsed += Time.unscaledDeltaTime;
        if (stylusTouchReleaseHoldElapsed < Mathf.Max(0f, stylusTouchReleaseHoldSeconds))
            return;

        stylusSurfaceTouchLatched = false;
        stylusTouchReleaseHoldElapsed = 0f;
        Debug.Log($"[Gomoku] Pen touch re-armed after a stable board-normal lift ({distance * 1000f:0.0} mm).");
    }

    private bool IsLikelyStylusScreenTouch(Vector2Int screenCell)
    {
        if (!TryGetStylusBoardSurfaceDistance(out float surfaceDistance, out Vector2Int stylusCell))
            return false;

        if (surfaceDistance > Mathf.Max(0.002f, stylusTouchAssociationDistance))
            return false;

        return Vector2.Distance(
                   new Vector2(screenCell.x, screenCell.y),
                   new Vector2(stylusCell.x, stylusCell.y)) <= Mathf.Max(0.25f, stylusTouchAssociationCells);
    }

    private bool TryGetStylusBoardSurfaceDistance(out float distance, out Vector2Int stylusCell)
    {
        distance = float.PositiveInfinity;
        stylusCell = new Vector2Int(-1, -1);
        if (!IsCalibrated || stylusTip == null || unityBoard == null)
            return false;

        Vector3 tipWorld = GetHapticTipWorldPosition();
        Vector2 uv = StylusPositionToBoardUV(tipWorld);
        uv.x = Mathf.Clamp01(uv.x);
        uv.y = Mathf.Clamp01(uv.y);
        Vector3 boardSurface = BoardUvToWorld(uv);
        Vector3 tangentU = BilinearDerivativeU(corners[0], corners[1], corners[2], corners[3], uv.y);
        Vector3 tangentV = BilinearDerivativeV(corners[0], corners[1], corners[2], corners[3], uv.x);
        Vector3 boardNormal = Vector3.Cross(tangentU, tangentV);
        if (boardNormal.sqrMagnitude < 0.00000001f)
            return false;

        // Only perpendicular lift counts. Lateral movement while the pen remains
        // pressed must never re-arm the next touch/confirmation step.
        distance = Mathf.Abs(Vector3.Dot(tipWorld - boardSurface, boardNormal.normalized));
        stylusCell = unityBoard.UVToCell(uv);
        return true;
    }

    private void HandleBoardCellTouch(Vector2Int cell, Vector2 uv, string sourceLabel)
    {
        if (unityBoard == null)
            return;

        currentCell = cell;
        currentUV = uv;

        if (!IsCalibrated && !CanUseUncalibratedMouseFallback(sourceLabel))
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

        if (IsForceTestMode())
        {
            HandleForceTestTargetPlacement(cell, sourceLabel);
            return;
        }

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
        LogPreMoveBoardSnapshot(row, col, sourceLabel);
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
        // all five replacement calibration steps have been captured and saved.
        ResetCalibration(false);
    }

    public void ResetCalibration(bool clearSavedCalibration)
    {
        CancelManualBoardCalibration(
            false,
            "Manual XY calibration cleared by board recalibration.");
        boardCalibrationUsesJointTipOffset = false;
        boardJointTipOffsetDeviceMm = Vector3.zero;
        boardCalibrationUsesPiecewiseGrid = false;
        boardCalibrationMethod = "legacy_haptic_button_bilinear";
        calibrationIndex = 0;
        loadedSavedCalibration = false;
        centerValidationComplete = false;
        centerValidationMeasuredWorld = Vector3.zero;
        centerValidationPredictedWorld = Vector3.zero;
        centerValidationErrorMm = 0f;
        HideCalibrationCenterMarker();
        calibrationHapticButtonArmed = true;
        stylusSurfaceTouchLatched = false;
        stylusTouchReleaseHoldElapsed = 0f;
        stylusPlacementButtonArmed = true;
        ClearAssistMove();
        for (int i = 0; i < hasCorner.Length; i++)
            hasCorner[i] = false;

        if (clearSavedCalibration)
        {
            string storageKey = GetCalibrationStorageKey();
            PlayerPrefs.DeleteKey(storageKey);
            PlayerPrefs.DeleteKey(storageKey + ".valid");
            PlayerPrefs.DeleteKey(storageKey + SharedCalibrationSavedAtSuffix);
            PlayerPrefs.DeleteKey(
                storageKey + BoardCalibrationMethodPrefsSuffix);
            DeleteCenterValidationPrefs(storageKey);
            DeleteJointTipOffsetPrefs(storageKey);
            DeletePiecewiseGridPrefs(storageKey);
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
        Debug.Log("[Calibration] Step 1/5: touch the four board corners in order (bottom-left, bottom-right, top-right, top-left), then validate center cell (6,6).");
    }

    private void OnHapticButton1Click()
    {
        stylusButtonPressed = true;
        lastClassifiedTouchSource = "PenTouch";
        lastTouchClassificationMethod = "haptic_stylus_button";
        lastTouchClassificationReliable = true;
        LogExperimentEvent("touch_down", "{\"source\":\"haptic_button\"}");
        if (experimentPromptActive)
            return;

        if (manualBoardCalibrationActive)
        {
            Debug.Log(
                "[ManualCalibration][Exp1] Haptic button ignored while " +
                "arrow-key XY adjustment is active.");
            return;
        }

        if (!IsCalibrated)
        {
            CaptureCalibrationFromHapticButton("Haptic Button 1");
            return;
        }

        if (ShouldStylusButtonPlaceMove(0))
            HandleStylusPlacementButtonPress();
    }

    private void OnHapticButton2Click()
    {
        stylusButtonPressed = true;
        lastClassifiedTouchSource = "PenTouch";
        lastTouchClassificationMethod = "haptic_stylus_button";
        lastTouchClassificationReliable = true;
        if (experimentPromptActive)
            return;

        if (manualBoardCalibrationActive)
        {
            Debug.Log(
                "[ManualCalibration][Exp1] Haptic button ignored while " +
                "arrow-key XY adjustment is active.");
            return;
        }

        if (!IsCalibrated)
        {
            CaptureCalibrationFromHapticButton("Haptic Button 2");
            return;
        }

        if (!useHapticButton)
            return;

        if (ShouldStylusButtonPlaceMove(1))
        {
            HandleStylusPlacementButtonPress();
            return;
        }

        HandleUndoLastMove();
    }

    private void OnHapticButtonRelease()
    {
        stylusButtonPressed = false;
        LogExperimentEvent("touch_up", "{\"source\":\"haptic_button\"}");
        if (!calibrationHapticButtonArmed)
            Debug.LogWarning("[Calibration] Haptic button released. Ready for the next calibration point.");

        calibrationHapticButtonArmed = true;
        stylusPlacementButtonArmed = true;
    }

    private void HandleStylusPlacementButtonPress()
    {
        if (!stylusPlacementButtonArmed)
        {
            Debug.Log("[Gomoku] Repeated stylus-button press ignored until button release.");
            return;
        }

        stylusPlacementButtonArmed = false;
        HandleTouchDown();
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

        string pointLabel = calibrationIndex < CalibrationCornerCount
            ? $"corner {calibrationIndex + 1}/{CalibrationCornerCount}"
            : "center validation (6,6)";
        Debug.LogWarning($"[Calibration] {buttonLabel} accepted for step {Mathf.Clamp(calibrationIndex, 0, CalibrationStepCount - 1) + 1}/{CalibrationStepCount}: {pointLabel}.");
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

    private bool UpdateGameTimeLimit()
    {
        if (!enableGameTimeLimit || unityBoard == null)
        {
            HideGameTimeLimitCountdown(false);
            return false;
        }

        if (IsForceTestMode())
        {
            PauseGameTimer();
            HideGameTimeLimitCountdown(false);
            return false;
        }

        if (gameTimerGameNo != experimentGameNo)
            ResetGameTimerForCurrentGame();

        if (gameTimedOut)
            return true;

        if (!gameTimerStartedLogged)
        {
            HideGameTimeLimitCountdown(false);
            return false;
        }

        bool playable = !newGameRestartPending &&
                        !newGameReadyCoroutineRunning &&
                        unityBoard.gameStatus == "Playing";

        if (playable && !gameTimerRunning)
        {
            gameTimerSegmentStartedAt = Time.unscaledTime;
            gameTimerRunning = true;
        }
        else if (!playable && gameTimerRunning)
        {
            PauseGameTimer();
        }

        if (!playable)
        {
            if (unityBoard != null &&
                (unityBoard.gameStatus == "Human wins" ||
                 unityBoard.gameStatus == "AI wins" ||
                 unityBoard.gameStatus == "Draw"))
            {
                int winner = ResolveCurrentWinner();
                LogGameLifecycleEndOnce(
                    winner,
                    string.IsNullOrWhiteSpace(unityBoard.gameEndReason)
                        ? (winner == 0 ? "draw" : "five_in_row")
                        : unityBoard.gameEndReason,
                    "unity_board_status",
                    false,
                    true);
            }
            HideGameTimeLimitCountdown(true);
            return false;
        }

        float remainingSeconds = GetGameTimeRemainingSeconds();
        if (remainingSeconds <= 0f)
        {
            EndCurrentGameByTimeout();
            return true;
        }

        float warningSeconds = Mathf.Clamp(gameTimeWarningSeconds, 0f, GetGameTimeLimitSeconds());
        if (warningSeconds > 0f && remainingSeconds <= warningSeconds)
        {
            int displayedSeconds = Mathf.Max(1, Mathf.CeilToInt(remainingSeconds));
            ShowGameTimeLimitCountdown(displayedSeconds);
            if (!gameTimeWarningShown)
            {
                gameTimeWarningShown = true;
                LogExperimentEvent("game_time_warning",
                    "{\"remaining_seconds\":" + displayedSeconds +
                    ",\"limit_seconds\":" + GetGameTimeLimitSeconds().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"warning_seconds\":" + warningSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
            }
        }
        else
        {
            HideGameTimeLimitCountdown(true);
        }

        return false;
    }

    private void StartGameTimerFromFirstUserIntent(int row, int col, string inputChannel)
    {
        if (!enableGameTimeLimit || IsForceTestMode() || unityBoard == null ||
            unityBoard.gameStatus != "Playing")
            return;

        if (gameTimerGameNo != experimentGameNo)
            ResetGameTimerForCurrentGame();

        if (gameTimerStartedLogged || gameTimedOut)
            return;

        LogGameLifecycleStartOnce("first_user_intent");
        gameTimerStartedLogged = true;
        gameTimerRunning = true;
        gameTimerSegmentStartedAt = Time.unscaledTime;
        LogExperimentEvent("game_timer_started",
            "{\"result_category\":\"pending\"" +
            ",\"limit_seconds\":" + GetGameTimeLimitSeconds().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"start_anchor\":\"first_user_intent\"" +
            ",\"row\":" + row +
            ",\"col\":" + col +
            ",\"input_channel\":\"" + EscapeLogString(inputChannel) + "\"}");
    }

    private void ResetGameTimerForCurrentGame()
    {
        gameTimerGameNo = experimentGameNo;
        gameTimerElapsedSeconds = 0f;
        gameTimerSegmentStartedAt = 0f;
        gameTimerRunning = false;
        gameTimerStartedLogged = false;
        gameTimedOut = false;
        gameTimeWarningShown = false;
        HideGameTimeLimitCountdown(false);
    }

    private void PauseGameTimer()
    {
        if (!gameTimerRunning)
            return;

        gameTimerElapsedSeconds += Mathf.Max(0f, Time.unscaledTime - gameTimerSegmentStartedAt);
        gameTimerSegmentStartedAt = 0f;
        gameTimerRunning = false;
    }

    private float GetCurrentGameElapsedSeconds()
    {
        return gameTimerElapsedSeconds +
               (gameTimerRunning ? Mathf.Max(0f, Time.unscaledTime - gameTimerSegmentStartedAt) : 0f);
    }

    private float GetGameTimeLimitSeconds()
    {
        float timeLimitSeconds = gameTimeLimitSeconds;
        if (currentRunType == ExperimentRunType.Practice3Minutes)
            timeLimitSeconds = practiceGameTimeLimitSeconds;
        else if (currentRunType == ExperimentRunType.Practice10Minutes)
            timeLimitSeconds = extendedPracticeGameTimeLimitSeconds;

        return Mathf.Max(
            1f,
            timeLimitSeconds);
    }

    private float GetGameTimeRemainingSeconds()
    {
        return Mathf.Max(0f, GetGameTimeLimitSeconds() - GetCurrentGameElapsedSeconds());
    }

    private string GetGameTimerStatusLabel()
    {
        if (!enableGameTimeLimit)
            return "OFF";
        if (gameTimedOut)
            return "TIMEOUT";
        if (!gameTimerStartedLogged)
            return "WAITING";

        return FormatGameClock(GetGameTimeRemainingSeconds());
    }

    private static string FormatGameClock(float seconds)
    {
        int totalSeconds = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return (totalSeconds / 60).ToString("00") + ":" + (totalSeconds % 60).ToString("00");
    }

    private void EndCurrentGameByTimeout()
    {
        if (gameTimedOut || unityBoard == null)
            return;

        gameTimerElapsedSeconds = Mathf.Max(GetGameTimeLimitSeconds(), GetCurrentGameElapsedSeconds());
        gameTimerSegmentStartedAt = 0f;
        gameTimerRunning = false;
        gameTimedOut = true;
        HideGameTimeLimitCountdown(true);

        ClearAssistMove();
        CloseParticipantUndoWindow();
        waitingForOpponentAi = false;
        assistSuggestionRequesting = false;
        ClearSharedXaiState(true, true);
        unityBoard.EndGameAsTimeout(
            Ui(
                "TIMEOUT\n" +
                Mathf.RoundToInt(GetGameTimeLimitSeconds() / 60f) +
                "분 제한시간 초과",
                "TIMEOUT\n" +
                Mathf.RoundToInt(GetGameTimeLimitSeconds() / 60f) +
                "-minute time limit exceeded"));

        string payload =
            "{\"result\":\"timeout\"" +
            ",\"result_category\":\"timeout\"" +
            ",\"winner\":null" +
            ",\"end_reason\":\"game_time_limit\"" +
            ",\"counts_toward_win_draw_loss\":false" +
            ",\"limit_seconds\":" + GetGameTimeLimitSeconds().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"elapsed_seconds\":" + gameTimerElapsedSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"source\":\"unity_unscaled_game_timer\"}";
        LogExperimentEvent("game_timeout", payload);
        LogExperimentEvent("game_over", payload);
        LogGameLifecycleEndOnce(0, "game_time_limit", "unity_unscaled_game_timer", true, false);

        Debug.LogWarning($"[Gomoku][Exp1] Game {experimentGameNo} timed out after {gameTimerElapsedSeconds:0.0} seconds. Excluded from win/draw/loss.");
    }

    private void LogGameLifecycleEndOnce(
        int winner,
        string endReason,
        string source,
        bool timedOut,
        bool countsTowardWinDrawLoss)
    {
        if (completedGameLogNo == experimentGameNo)
            return;

        string result = timedOut
            ? "timeout"
            : winner == 1 ? "human_win"
            : winner == 2 ? "ai_win"
            : countsTowardWinDrawLoss ? "draw"
            : "aborted";
        string boardSnapshot = unityBoard != null && unityBoard.api != null
            ? unityBoard.api.GetBoardSnapshotString()
            : BuildLocalBoardSnapshot();
        string boardHash = unityBoard != null && unityBoard.api != null
            ? unityBoard.api.GetBoardHashForLogging()
            : "local";

        LogExperimentEvent(
            "game_lifecycle_end",
            GomokuExperimentLogger.JsonObject(
                GomokuExperimentLogger.JsonIntField("game_no", experimentGameNo),
                GomokuExperimentLogger.JsonStringField("result", result),
                winner > 0
                    ? GomokuExperimentLogger.JsonIntField("winner", winner)
                    : "\"winner\":null",
                GomokuExperimentLogger.JsonStringField("winner_label",
                    winner == 1 ? "HUMAN" : winner == 2 ? "AI" : winner == 0 && countsTowardWinDrawLoss ? "DRAW" : "NONE"),
                GomokuExperimentLogger.JsonStringField("end_reason", endReason),
                GomokuExperimentLogger.JsonStringField("source", source),
                GomokuExperimentLogger.JsonBoolField("timed_out", timedOut),
                GomokuExperimentLogger.JsonBoolField("counts_toward_win_draw_loss", countsTowardWinDrawLoss),
                GomokuExperimentLogger.JsonIntField("completed_move_count", experimentMoveNo),
                GomokuExperimentLogger.JsonFloatField("elapsed_seconds", GetCurrentGameElapsedSeconds()),
                GomokuExperimentLogger.JsonStringField("board_hash", boardHash),
                GomokuExperimentLogger.JsonStringField("board_snapshot", boardSnapshot)));
        completedGameLogNo = experimentGameNo;
    }

    private void LogGameLifecycleStartOnce(string trigger)
    {
        if (startedGameLogNo == experimentGameNo)
            return;

        LogExperimentEvent(
            "game_lifecycle_start",
            GomokuExperimentLogger.JsonObject(
                GomokuExperimentLogger.JsonIntField("game_no", experimentGameNo),
                GomokuExperimentLogger.JsonStringField("trigger", trigger),
                GomokuExperimentLogger.JsonStringField("block_id", GetCurrentBlockId()),
                GomokuExperimentLogger.JsonStringField("run_type", GetRunTypeLabel()),
                GomokuExperimentLogger.JsonIntField("mode", inputMode),
                GomokuExperimentLogger.JsonStringField("mode_label", GetInputModeLabel()),
                GomokuExperimentLogger.JsonStringField("xai_condition", GetXaiCondition()),
                GomokuExperimentLogger.JsonStringField("haptic_condition", GetHapticCondition())));
        startedGameLogNo = experimentGameNo;
    }

    private string BuildLocalBoardSnapshot()
    {
        int[] board = unityBoard != null ? unityBoard.GetBoardCopyForAnalysis() : null;
        return board == null ? string.Empty : string.Join(",", board);
    }

    private int ResolveCurrentWinner()
    {
        if (unityBoard == null)
            return 0;
        if (unityBoard.gameStatus == "Human wins")
            return 1;
        if (unityBoard.gameStatus == "AI wins")
            return 2;
        return 0;
    }

    private void OnNewGameClicked()
    {
        if (unityBoard == null)
            return;

        if (IsForceTestMode())
        {
            ResetForceTestBoard(true);
            return;
        }

        // The API reset is asynchronous. Starting a recommendation request in
        // this window lets StartRapfiNewGame's final board reset invalidate the
        // request without delivering either a result or an error, leaving
        // assistSuggestionRequesting latched forever.
        if (newGameRestartPending || newGameReadyCoroutineRunning)
            return;

        int previousGameNo = experimentGameNo;
        bool previousGameHadMoves = experimentMoveNo > 0 || gameTimerStartedLogged;
        LogGameLifecycleEndOnce(
            0,
            previousGameHadMoves ? "manual_restart_aborted" : "manual_restart_empty",
            "manual_new_game",
            false,
            false);
        LogExperimentEvent(
            "experimenter_intervention",
            "{\"action\":\"restart\",\"reason_code\":\"manual_new_game\"" +
            ",\"previous_game_no\":" + previousGameNo +
            ",\"next_game_no\":" + (previousGameNo + 1) +
            ",\"previous_game_had_moves\":" + (previousGameHadMoves ? "true" : "false") + "}");

        ClearAssistMove();
        waitingForOpponentAi = false;
        newGameRestartPending = true;
        unityBoard.NewGame();
        experimentGameNo++;
        experimentMoveNo = 0;
        preparedMoveIdentity = false;
        preparedMoveNo = 0;
        CloseParticipantUndoWindow();
        LogExperimentEvent("new_game", "{\"game_no\":" + experimentGameNo + ",\"mode\":" + inputMode + "}");

        if (!unityBoard.useApi || unityBoard.api == null)
        {
            newGameRestartPending = false;
            StartCoroutine(CompleteNewGameRestartNextFrame("local_board_reset"));
        }

        UpdateStatusText();
    }

    private void OnBoardUpdatedForNewGame(GomokuApiClient.BoardResponse res)
    {
        if (!newGameRestartPending || res == null || res.board == null || res.game_over)
            return;

        for (int i = 0; i < res.board.Length; i++)
        {
            if (res.board[i] != 0)
                return;
        }

        newGameRestartPending = false;
        if (!newGameReadyCoroutineRunning)
            StartCoroutine(CompleteNewGameRestartNextFrame("empty_board_response"));
    }

    private IEnumerator CompleteNewGameRestartNextFrame(string readyReason)
    {
        newGameReadyCoroutineRunning = true;

        // UnityGomokuBoard consumes the same event. Wait until its rendered
        // board and gameStatus have also been updated before requesting AI.
        yield return null;

        waitingForOpponentAi = false;
        assistMovePending = false;
        assistSuggestionRequesting = false;
        ClearSharedXaiState(true, false);

        bool ready = unityBoard != null &&
                     unityBoard.gameStatus == "Playing" &&
                     unityBoard.IsHumanTurn;
        LogExperimentEvent("new_game_ready",
            "{\"reason\":\"" + EscapeLogString(readyReason) + "\"" +
            ",\"human_turn\":" + (ready ? "true" : "false") +
            ",\"mode\":" + inputMode + "}");

        newGameReadyCoroutineRunning = false;
        if (ready && (inputMode == 2 || inputMode == 3 || IsSharedXaiMode()))
            RequestAssistTarget();

        Debug.Log(ready
            ? $"[Gomoku][Exp1] New game ready; continuing automatically in {GetInputModeLabel()}."
            : "[Gomoku][Exp1] New game reset completed, but the board is not yet on the human turn.");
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

        if (!participantUndoWindowOpen || string.IsNullOrWhiteSpace(undoableMoveEventId))
        {
            LogUndoRejected("no_pending_human_move_before_ai_response");
            Debug.Log("[Gomoku] Undo is only available for the latest participant move before the opponent AI responds.");
            UpdateStatusText();
            return;
        }

        if (unityBoard.IsHumanTurn)
        {
            LogUndoRejected("board_not_waiting_for_ai");
            CloseParticipantUndoWindow();
            Debug.LogWarning("[Gomoku] Undo rejected because the board is not waiting for the opponent AI.");
            UpdateStatusText();
            return;
        }

        string undoneEventId = undoableMoveEventId;
        string undoneTrialId = undoableMoveTrialId;
        int relatedMoveNo = undoableMoveNo;
        int expectedRow = undoableMoveRow;
        int expectedCol = undoableMoveCol;
        ClearAssistMove();

        if (!unityBoard.TryUndoLastMove())
        {
            LogUndoRejected("board_undo_failed");
            Debug.Log("[Gomoku] No move to undo.");
            UpdateStatusText();
            return;
        }

        UnityGomokuBoard.UndoRecord undoRecord = unityBoard.LastUndoRecord;
        bool recordMatchesExpectedHumanMove =
            undoRecord != null &&
            undoRecord.removed_player == 1 &&
            undoRecord.removed_row == expectedRow &&
            undoRecord.removed_col == expectedCol;
        if (!recordMatchesExpectedHumanMove)
        {
            LogExperimentEvent("undo_integrity_error",
                "{\"policy\":\"latest_human_before_ai_response_only\"" +
                ",\"undone_event_id\":\"" + EscapeLogString(undoneEventId) + "\"" +
                ",\"trial_id\":\"" + EscapeLogString(undoneTrialId) + "\"" +
                ",\"expected_row\":" + expectedRow +
                ",\"expected_col\":" + expectedCol +
                ",\"removed_row\":" + (undoRecord != null ? undoRecord.removed_row : -1) +
                ",\"removed_col\":" + (undoRecord != null ? undoRecord.removed_col : -1) +
                ",\"removed_player\":" + (undoRecord != null ? undoRecord.removed_player : 0) + "}");
            CloseParticipantUndoWindow();
            waitingForOpponentAi = false;
            Debug.LogError("[Gomoku] Undo target did not match the pending participant move. The trial must be excluded from choice analyses.");
            UpdateStatusText();
            return;
        }

        if (experimentLogger != null)
            experimentLogger.DiscardHapticMoveSummary(experimentGameNo, relatedMoveNo);
        experimentMoveNo = Mathf.Max(0, experimentMoveNo - 1);
        waitingForOpponentAi = false;
        CloseParticipantUndoWindow();
        LogExperimentEvent("undo",
            "{\"success\":true" +
            ",\"undo_scope\":\"participant\"" +
            ",\"policy\":\"latest_human_before_ai_response_only\"" +
            ",\"undone_event_id\":\"" + EscapeLogString(undoneEventId) + "\"" +
            ",\"trial_id\":\"" + EscapeLogString(undoneTrialId) + "\"" +
            ",\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"" +
            ",\"related_move_no\":" + relatedMoveNo +
            ",\"removed_row\":" + (undoRecord != null ? undoRecord.removed_row : -1) +
            ",\"removed_col\":" + (undoRecord != null ? undoRecord.removed_col : -1) +
            ",\"removed_player\":" + (undoRecord != null ? undoRecord.removed_player : 0) +
            ",\"removed_ply_no\":" + (undoRecord != null ? undoRecord.removed_ply_no : -1) +
            ",\"board_hash_before\":\"" +
            EscapeLogString(undoRecord != null ? undoRecord.board_hash_before : string.Empty) + "\"" +
            ",\"board_hash_after\":\"" +
            EscapeLogString(undoRecord != null ? undoRecord.board_hash_after : string.Empty) + "\"}");
        LogExperimentEvent("participant_undo",
            "{\"reason_code\":\"touch_or_device_error_correction\"" +
            ",\"undone_event_id\":\"" + EscapeLogString(undoneEventId) + "\"" +
            ",\"trial_id\":\"" + EscapeLogString(undoneTrialId) + "\"}");

        if (stylusTip != null)
            UpdateCurrentCellFromPosition(GetHapticTipWorldPosition());

        bool restoredHumanTurn = unityBoard.gameStatus == "Playing" && unityBoard.IsHumanTurn;
        bool recommendationRestarted = false;
        if (restoredHumanTurn && (inputMode == 2 || inputMode == 3 || IsSharedXaiMode()))
        {
            RequestAssistTarget();
            recommendationRestarted = assistSuggestionRequesting;
        }

        LogExperimentEvent("undo_state_restored",
            "{\"human_turn\":" + (restoredHumanTurn ? "true" : "false") +
            ",\"recommendation_restarted\":" + (recommendationRestarted ? "true" : "false") +
            ",\"removed_player\":" + (undoRecord != null ? undoRecord.removed_player : 0) +
            ",\"remaining_stones\":" + (undoRecord != null ? undoRecord.remaining_stones : -1) +
            ",\"board_hash\":\"" +
            EscapeLogString(unityBoard.api != null ? unityBoard.api.GetBoardHashForLogging() : "local") + "\"}");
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
        if (calibrationIndex < CalibrationCornerCount)
        {
            int index = Mathf.Clamp(calibrationIndex, 0, CalibrationCornerCount - 1);
            corners[index] = GetBoardCalibrationCapturePosition();
            hasCorner[index] = true;

            CreateOrMoveMarker(index);
            Debug.LogWarning($"[Calibration] Step {index + 1}/{CalibrationStepCount}: corner {index + 1}/{CalibrationCornerCount} ({(CalibrationCorner)index}) saved at {corners[index]}.");

            calibrationIndex++;
            if (HasAllCalibrationCorners)
            {
                calibrationIndex = CalibrationCornerCount;
                ShowCalibrationCenterMarker();
                Debug.LogWarning("[Calibration] Step 5/5: touch the translucent center marker at board cell (6,6) and press the haptic button to validate.");
            }
            else
            {
                Debug.LogWarning($"[Calibration] Next step {calibrationIndex + 1}/{CalibrationStepCount}: {(CalibrationCorner)calibrationIndex}.");
            }

            UpdateStatusText();
            return;
        }

        if (!HasAllCalibrationCorners)
        {
            Debug.LogWarning("[Calibration] Center validation ignored because all four corners are not available.");
            return;
        }

        centerValidationPredictedWorld = BoardUvToWorld(new Vector2(0.5f, 0.5f));
        centerValidationMeasuredWorld = GetBoardCalibrationCapturePosition();
        centerValidationErrorMm = Vector3.Distance(centerValidationMeasuredWorld, centerValidationPredictedWorld) * 1000f;
        centerValidationComplete = true;
        calibrationIndex = CalibrationStepCount;
        HideCalibrationCenterMarker();
        SaveCalibration();

        Debug.LogWarning(
            $"[Calibration] Complete. Center cell (6,6) validation error = {centerValidationErrorMm:0.00} mm. " +
            $"predicted={centerValidationPredictedWorld}, measured={centerValidationMeasuredWorld}.");
        UpdateStatusText();
    }

    private void ShowCalibrationCenterMarker()
    {
        if (!HasAllCalibrationCorners || centerValidationComplete || unityBoard == null)
            return;

        CreateOrUpdateXaiMarker(
            ref calibrationCenterMarker,
            "CalibrationCenterValidation_6_6",
            CalibrationCenterCell,
            CalibrationCenterCell,
            centerValidationMarkerColor,
            Mathf.Max(24f, centerValidationMarkerSize),
            "CAL\n6,6");

        if (calibrationCenterMarker != null)
        {
            calibrationCenterMarker.transform.SetAsLastSibling();
            foreach (Graphic graphic in calibrationCenterMarker.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
        }
    }

    private void HideCalibrationCenterMarker()
    {
        if (calibrationCenterMarker != null)
            Destroy(calibrationCenterMarker);

        calibrationCenterMarker = null;
    }

    private string GetNextCalibrationStepLabel()
    {
        if (IsCalibrated)
            return "DONE";
        if (HasAllCalibrationCorners)
            return "5/5 center (6,6) validation";

        int cornerIndex = Mathf.Clamp(calibrationIndex, 0, CalibrationCornerCount - 1);
        return $"{cornerIndex + 1}/{CalibrationStepCount} {(CalibrationCorner)cornerIndex}";
    }

    private void UpdateStatusText()
    {
        if (HasAllCalibrationCorners && !centerValidationComplete && calibrationCenterMarker == null)
            ShowCalibrationCenterMarker();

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
        bool deviceConnected = IsPhantomDeviceConnected();

        string next = GetNextCalibrationStepLabel();
        string game = unityBoard != null ? unityBoard.gameStatus : "Unknown";
        string mode = GetInputModeLabel();
        string forceTestStatus = IsForceTestMode()
            ? "\nForce test: " + forceTestDirection.ToString().ToUpperInvariant() +
              "   selected max=" + GetForceTestMaxNewtons().ToString("0.00") + " N" +
              "   min=" + GetForceTestMinNewtons().ToString("0.000") + " N"
            : string.Empty;
        bool waitingForUndoToUserTurn = unityBoard != null &&
                                        unityBoard.gameStatus == "Playing" &&
                                        IsCalibrated &&
                                        !waitingForOpponentAi &&
                                        !unityBoard.IsHumanTurn;
        string assist = waitingForOpponentAi
            ? "Waiting for AI move"
            : waitingForUndoToUserTurn
                ? "AI turn; participant undo unavailable"
            : xaiConflictActive
                ? physicalConflictPhase == PhysicalConflictPhase.ExpressingAiIntent
                    ? $"AI intent motion row={xaiAiCell.y}, col={xaiAiCell.x}"
                    : physicalConflictPhase == PhysicalConflictPhase.FeedbackActive
                        ? $"Conflict feedback AI row={xaiAiCell.y}, col={xaiAiCell.x}; choose final move"
                        : $"Showing user intent row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}"
                : IsSharedXaiMode() && xaiIntentReady
                    ? $"Intent row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}; press to place"
                : remoteControlActive
                ? $"Remote moving row={assistTargetCell.y}, col={assistTargetCell.x}"
                : assistMovePending
                    ? $"Guiding row={assistTargetCell.y}, col={assistTargetCell.x}"
                : IsSharedXaiMode() && xaiSuggestionReady
                        ? $"AI ready row={xaiAiCell.y}, col={xaiAiCell.x}"
                    : "--";

        return
            "Phantom Touch: " + (deviceConnected ? "CONNECTED" : "NOT CONNECTED") + "\n" +
            "Gomoku AI: " + aiServerStatus + "\n" +
            "AI Engine: " + aiEngineStatus + "\n" +
            "AI URL: " + aiServerUrl + "\n" +
            "Game: " + game + "\n" +
            "Game time remaining: " + GetGameTimerStatusLabel() + " / " + FormatGameClock(GetGameTimeLimitSeconds()) + "\n" +
            "Mode: " + mode + "\n" +
            "Assist: " + assist + forceTestStatus + "\n" +
            "Calibration saved: " + (loadedSavedCalibration ? "LOADED" : PlayerPrefs.HasKey(GetCalibrationStorageKey() + ".valid") ? "YES" : "--") + "\n" +
            "Calibration 1 bottom-left: " + (hasCorner[0] ? "OK" : "--") + "\n" +
            "Calibration 2 bottom-right: " + (hasCorner[1] ? "OK" : "--") + "\n" +
            "Calibration 3 top-right: " + (hasCorner[2] ? "OK" : "--") + "\n" +
            "Calibration 4 top-left: " + (hasCorner[3] ? "OK" : "--") + "\n" +
            "Calibration 5 center (6,6): " + (centerValidationComplete ? $"OK ({centerValidationErrorMm:0.00} mm error)" : "--") + "\n" +
            "Stylus lower button: " + (stylusLowerButtonTouchEnabled ? "PLACE ON" : "PLACE OFF") + "\n" +
            "Stylus shadow: " + (stylusShadowVisible ? "ON" : "OFF") + "\n" +
            "Explicit XAI text/confidence: " + (explicitXaiDetailsVisible ? "ON" : "OFF") + "\n" +
            "Confidence numeric value: " + (confidenceValueVisible ? "ON" : "OFF") + "\n" +
            "Haptic force mapping: " + (confidenceForceMappingEnabled ? "CONFIDENCE" : "STATIC 3.0 N") + "\n" +
            "Next: " + next + "   Board touch/click: place   T: stylus option   S: shadow   Modes: 0/1/2/3/4, F11=10   E: XAI info   X: confidence value   M: force mapping   Mode 10: A/R, 1-7 force, Z log, N reset";
    }

    private bool IsSharedXaiMode()
    {
        return inputMode == 0 || (inputMode >= 2 && inputMode <= 4) || IsForceTestMode();
    }

    private void ShowLoggingHealthBannerForSessionStart()
    {
        if (loggingHealthBanner == null)
        {
            loggingHealthBanner = GetComponent<ExperimentLoggingHealthBanner>();
            if (loggingHealthBanner == null)
                loggingHealthBanner = gameObject.AddComponent<ExperimentLoggingHealthBanner>();
        }

        loggingHealthBanner.ShowForSeconds(
            experimentLoggingEnabled,
            experimentSessionInitialized,
            experimentLogger,
            experimentId,
            experimentParticipantId,
            experimentSessionNo,
            GetRunTypeLabel(),
            3f);
    }

    private bool IsForceTestMode()
    {
        return inputMode == 10;
    }

    private bool ShouldShowExplicitXaiFeedback()
    {
        return IsSharedXaiMode() && !IsForceTestMode();
    }

    private bool ShouldShowXaiMoveMarkers()
    {
        return IsSharedXaiMode();
    }

    private bool IsXaiForceFeedbackMode()
    {
        return inputMode == 3 || inputMode == 4 || IsForceTestMode();
    }

    private bool ShouldShowXaiForceVisualization()
    {
        if (IsXaiForceFeedbackMode())
            return xaiForceVisualizationVisible;

        return false;
    }

    private bool IsXaiBlockForceMode()
    {
        return inputMode == 3 ||
               (IsForceTestMode() && forceTestDirection == ForceTestDirection.Repulsive);
    }

    private bool IsXaiAttractForceMode()
    {
        return inputMode == 4 ||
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
                return "2 Conflict Feedback None";
            case 3:
                return "3 Conflict Repulsive";
            case 4:
                return "4 Conflict Attractive";
            case 10:
                string forceTestLimitLabel = GetForceTestMaxNewtons().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                return forceTestDirection == ForceTestDirection.Attractive
                    ? "10 Force Test (Attractive, " + forceTestLimitLabel + " N max)"
                    : "10 Force Test (Block/Repulsive, " + forceTestLimitLabel + " N max)";
            default:
                return inputMode.ToString();
        }
    }

    private void SetInputMode(int mode)
    {
        if ((mode < 0 || mode > 4) && mode != 10)
        {
            Debug.LogWarning($"[Gomoku] Exp1 mode {mode} was removed. Available modes are 0, 1, 2, 3, 4, and F11 Mode 10.");
            return;
        }

        int nextMode = mode;
        bool leavingForceTest = inputMode == 10 && nextMode != 10;
        if (leavingForceTest)
        {
            LogForceTestEvent("force_test_exit",
                "{\"selected_max_n\":" + GetForceTestMaxNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        }

        inputMode = nextMode;
        ResetForceTestRuntimeState();
        ClearAssistMove();
        ApplyHapticForceOutputForCurrentMode();
        waitingForOpponentAi = false;

        if (leavingForceTest && unityBoard != null && unityBoard.IsForceTestBoardActive)
        {
            // EndForceTestBoard starts an asynchronous API-board reset. Route
            // it through the same completion gate as New Game so Practice does
            // not request its first recommendation against a board that is
            // about to be reset again.
            newGameRestartPending = true;
            unityBoard.EndForceTestBoard(true);
            if (!unityBoard.useApi || unityBoard.api == null)
            {
                newGameRestartPending = false;
                StartCoroutine(CompleteNewGameRestartNextFrame("force_test_local_board_reset"));
            }
        }

        UpdateUnityBoardSuggestionVisibility();
        if (IsForceTestMode())
            BeginForceTestBoard();
        else if (!newGameRestartPending && !newGameReadyCoroutineRunning &&
                 unityBoard != null && unityBoard.IsHumanTurn && IsSharedXaiMode())
            RequestAssistTarget();

        LogExperimentEvent("mode_change",
            "{\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) +
            "\",\"xai_cond\":\"" + EscapeLogString(GetXaiCondition()) +
            "\",\"haptic_cond\":\"" + EscapeLogString(GetHapticCondition()) + "\"}");
        LogExperimentEvent("experimenter_intervention",
            "{\"action\":\"mode_change\",\"reason_code\":\"operator_mode_selection\",\"mode\":" + inputMode + "}");
        UpdateForceTestOutputUi();
        UpdateStatusText();
        Debug.Log($"[Gomoku] Mode {GetInputModeLabel()}.");
    }

    private void BeginForceTestBoard()
    {
        SyncForceTestOptionFromConfiguredValue();
        EnsureForceTestLogger();
        ResetForceTestBoard(false);
    }

    private void ResetForceTestBoard(bool advanceGameNumber)
    {
        if (!IsForceTestMode() || unityBoard == null)
            return;

        if (advanceGameNumber)
            forceTestGameNo++;

        forceTestMoveNo = 0;
        forceTestTargetStonePlaced = false;
        ResetForceTestRuntimeState();
        ClearSharedXaiState(true, true);
        unityBoard.BeginForceTestBoard();

        int maxIndex = Mathf.Max(0, unityBoard.boardSize - 1);
        int recommendationIndex = Mathf.Clamp(6, 0, maxIndex);
        forceTestAiCell = new Vector2Int(recommendationIndex, recommendationIndex);
        forceTestTargetCell = forceTestDirection == ForceTestDirection.Repulsive
            ? forceTestAiCell
            : new Vector2Int(maxIndex, 0);

        xaiAiCell = forceTestAiCell;
        xaiUserIntentCell = forceTestTargetCell;
        xaiSuggestionReady = true;
        xaiIntentReady = true;
        xaiConflictActive = true;
        xaiConflictStartedAt = 0f; // Test boards do not use the gameplay timeout.
        assistTargetCell = forceTestAiCell;
        assistTargetWorld = CellToWorldPosition(forceTestAiCell.y, forceTestAiCell.x);
        assistMovePending = true;
        xaiForceVisualizationVisible = true;
        SetXaiInfoUiVisible(false);

        if (forceTestDirection == ForceTestDirection.Attractive)
        {
            CreateOrUpdateXaiMarker(
                ref xaiAiMarker,
                "ForceTest_AIRecommendation",
                forceTestAiCell.y,
                forceTestAiCell.x,
                xaiAiColor,
                xaiAiMarkerSize,
                string.Empty);
        }

        CreateOrUpdateForceTestTargetMarker();

        UpdateForceTestLoggerConditions();
        string targetType = forceTestDirection == ForceTestDirection.Repulsive ? "repulsive_center_target" : "attractive_edge_target";
        LogForceTestEvent(advanceGameNumber ? "force_test_board_reset" : "force_test_board_start",
            "{\"target_type\":\"" + targetType +
            "\",\"target_row\":" + forceTestTargetCell.y +
            ",\"target_col\":" + forceTestTargetCell.x +
            ",\"ai_row\":" + forceTestAiCell.y +
            ",\"ai_col\":" + forceTestAiCell.x +
            ",\"target_stone_placed\":" + (forceTestTargetStonePlaced ? "true" : "false") +
            ",\"selected_max_n\":" + GetForceTestMaxNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"min_force_n\":" + GetForceTestMinNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");

        UpdateSharedXaiGuiding();
        UpdateForceTestOutputUi();
        UpdateStatusText();
        Debug.Log($"[Gomoku] Mode 10 {targetType} ready at row={forceTestTargetCell.y}, col={forceTestTargetCell.x}; touch the dashed target to place the stone, press Z to record discomfort, N to reset.");
    }

    private void HandleForceTestTargetPlacement(Vector2Int cell, string sourceLabel)
    {
        if (!IsForceTestMode() || unityBoard == null || forceTestTargetStonePlaced)
            return;

        if (!SameCell(cell, forceTestTargetCell))
        {
            Debug.Log($"[Gomoku] Mode 10 placement ignored: use target row={forceTestTargetCell.y}, col={forceTestTargetCell.x}.");
            return;
        }

        if (!unityBoard.PlaceForceTestStone(forceTestTargetCell.y, forceTestTargetCell.x))
            return;

        forceTestTargetStonePlaced = true;
        forceTestMoveNo = 1;
        xaiConflictActive = false;
        assistMovePending = false;
        ClearXaiMoveMarkers();
        ClearForceTestOutput();
        ClearXaiForceVisualization();
        LogForceTestEvent("force_test_target_placed",
            "{\"source\":\"" + EscapeLogString(sourceLabel) +
            "\",\"row\":" + forceTestTargetCell.y +
            ",\"col\":" + forceTestTargetCell.x +
            ",\"selected_max_n\":" + GetForceTestMaxNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        UpdateForceTestOutputUi();
        Debug.Log("[Gomoku] Mode 10 target stone placed. Press N for a new test board.");
    }

    private void SyncForceTestOptionFromConfiguredValue()
    {
        int nearestIndex = 0;
        float nearestDistance = float.MaxValue;
        for (int i = 0; i < ForceTestOptionNewtons.Length; i++)
        {
            float distance = Mathf.Abs(forceTestMaxNewtons - ForceTestOptionNewtons[i]);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestIndex = i;
            }
        }

        forceTestOptionIndex = nearestIndex;
        forceTestMaxNewtons = ForceTestOptionNewtons[forceTestOptionIndex];
    }

    private bool TrySelectForceTestOptionFromKeyboard()
    {
        for (int i = 0; i < ForceTestOptionKeys.Length; i++)
        {
            if (!WasKeyPressed(ForceTestOptionKeys[i]))
                continue;

            SetForceTestOption(i);
            return true;
        }

        return false;
    }

    private void SetForceTestOption(int optionIndex)
    {
        if (!IsForceTestMode() || optionIndex < 0 || optionIndex >= ForceTestOptionNewtons.Length)
            return;

        forceTestOptionIndex = optionIndex;
        forceTestMaxNewtons = ForceTestOptionNewtons[optionIndex];
        ResetForceTestRuntimeState();
        ClearForceTestOutput();
        UpdateForceTestLoggerConditions();
        LogForceTestEvent("force_test_force_option",
            "{\"option_key\":" + (optionIndex + 1) +
            ",\"selected_max_n\":" + GetForceTestMaxNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"min_force_n\":" + GetForceTestMinNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");

        if (xaiConflictActive)
            UpdateSharedXaiGuiding();

        UpdateForceTestOutputUi();
        UpdateStatusText();
        Debug.Log($"[Gomoku] Mode 10 force option {optionIndex + 1}: max {GetForceTestMaxNewtons():0.000} N, min {GetForceTestMinNewtons():0.000} N.");
    }

    private void LogForceTestDiscomfort()
    {
        if (!IsForceTestMode())
            return;

        Vector3 actual = hapticPlugin != null ? hapticPlugin.CurrentForce : Vector3.zero;
        string directionLabel = forceTestDirection == ForceTestDirection.Attractive ? "attractive" : "repulsive";
        LogForceTestEvent("force_test_discomfort",
            "{\"direction\":\"" + directionLabel +
            "\",\"target_type\":\"" + (forceTestDirection == ForceTestDirection.Repulsive ? "repulsive_center_target" : "attractive_edge_target") +
            "\",\"target_row\":" + forceTestTargetCell.y +
            ",\"target_col\":" + forceTestTargetCell.x +
            ",\"ai_row\":" + forceTestAiCell.y +
            ",\"ai_col\":" + forceTestAiCell.x +
            ",\"option_key\":" + (forceTestOptionIndex + 1) +
            ",\"selected_max_n\":" + GetForceTestMaxNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"min_force_n\":" + GetForceTestMinNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"command_force_n\":" + forceTestCommandWorldNewtons.magnitude.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"actual_force_x\":" + actual.x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"actual_force_y\":" + actual.y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"actual_force_z\":" + actual.z.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"actual_force_n\":" + actual.magnitude.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"target_stone_placed\":" + (forceTestTargetStonePlaced ? "true" : "false") + "}");
        Debug.Log($"[Gomoku] Mode 10 discomfort recorded: {directionLabel}, selected max={GetForceTestMaxNewtons():0.000} N, actual={actual.magnitude:0.000} N.");
    }

    private void ApplyHapticForceOutputForCurrentMode()
    {
        if (hapticPlugin == null)
            return;

        bool forceEnabled = inputMode != 0;
        hapticPlugin.SetForceOutputEnabled(forceEnabled);
        hapticPlugin.SetContactForceOutputEnabled(inputMode != 10);
        if (inputMode == 10)
            hapticPlugin.DisableVibration();
        if (!forceEnabled)
            Debug.Log("[Gomoku] Mode 0 Practice: all haptic force output disabled; tracking and touch input remain active.");
    }

    private void SetForceTestDirection(ForceTestDirection direction)
    {
        if (!IsForceTestMode())
            return;

        forceTestDirection = direction;
        ResetForceTestBoard(false);
        UpdateForceTestLoggerConditions();

        string directionLabel = direction == ForceTestDirection.Attractive ? "attractive" : "repulsive";
        LogExperimentEvent("force_test_change",
            "{\"mode\":10" +
            ",\"direction\":\"" + directionLabel + "\"" +
            ",\"target_type\":\"" + (direction == ForceTestDirection.Repulsive ? "repulsive_center_target" : "attractive_edge_target") + "\"" +
            ",\"target_row\":" + forceTestTargetCell.y +
            ",\"target_col\":" + forceTestTargetCell.x +
            ",\"ai_row\":" + forceTestAiCell.y +
            ",\"ai_col\":" + forceTestAiCell.x +
            ",\"selected_max_n\":" + GetForceTestMaxNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");

        Debug.Log($"[Gomoku] Mode 10 {directionLabel.ToUpperInvariant()} selected; max command={GetForceTestMaxNewtons():0.00} N.");
        UpdateForceTestOutputUi();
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
        bool showExistingModeOutput = (inputMode == 3 || inputMode == 4) && xaiForceMonitorVisible;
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
        float maxNewtons = showForceTestDetails ? GetForceTestMaxNewtons() : GetDevicePeakForceNewtons();
        float force01 = maxNewtons > 0.0001f ? Mathf.Clamp01(actualNewtons / maxNewtons) : 0f;
        if (showForceTestDetails)
        {
            float commandedNewtons = forceTestCommandWorldNewtons.magnitude;
            float driverMagnitude = NewtonsToConstantForceMagnitude(commandedNewtons);
            string directionLabel = forceTestDirection == ForceTestDirection.Attractive ? "Attractive" : "Block (Repulsive)";
            string targetLabel = forceTestDirection == ForceTestDirection.Attractive
                ? Ui("AI 추천: ", "AI recommendation: ") + "(" + forceTestAiCell.y + ", " + forceTestAiCell.x + ") · " +
                  Ui("착수 목표: ", "placement target: ") + "(" + forceTestTargetCell.y + ", " + forceTestTargetCell.x + ") " +
                  Ui("보드 끝", "board edge")
                : "Block " + Ui("착수 목표: ", "placement target: ") + "(" + forceTestTargetCell.y + ", " + forceTestTargetCell.x + ")";
            forceTestOutputText.text =
                "<b>" + Ui("현재 디바이스 총 출력 힘", "Current total device output force") + "</b>\n" +
                "<size=42><b>" + actualNewtons.ToString("0.00") + " N</b></size>\n" +
                "<size=14>" + directionLabel + " · " + Ui("명령 ", "command ") + commandedNewtons.ToString("0.00") +
                " N · " + Ui("드라이버 ", "driver ") + driverMagnitude.ToString("0.000") +
                " · " + Ui("선택 상한 ", "selected cap ") + maxNewtons.ToString("0.00") + " N</size>\n" +
                "<size=14><b>" + targetLabel + "</b> · " + Ui("불편하면 Z 기록", "press Z if uncomfortable") + "</size>\n" +
                "<size=13><b>1</b>:3.3  <b>2</b>:3.0  <b>3</b>:2.5  <b>4</b>:2.0  <b>5</b>:1.5  <b>6</b>:1.0  <b>7</b>:0.5 N\n" +
                Ui("최소 0.248 N · Z: 불쾌감 기록 · N: 새 판", "Minimum 0.248 N · Z: log discomfort · N: new board") + "</size>";
        }
        else
        {
            forceTestOutputText.text =
                "<b>" + Ui("현재 디바이스 총 출력 힘", "Current total device output force") + "</b>\n" +
                "<size=42><b>" + actualNewtons.ToString("0.00") + " N</b></size>\n" +
                "<size=15>" + GetInputModeLabel() + " · " + Ui("연속 출력 기준 ", "continuous output target ") +
                maxNewtons.ToString("0.00") + " N · " + Ui("F: 숨기기", "F: hide") + "</size>";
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

        xaiForceVisualizationVisible = !xaiForceVisualizationVisible;
        if (!xaiForceVisualizationVisible)
            ClearXaiForceVisualization();

        UpdateXaiLegendText();
        PositionXaiLegendPanelLeftOfBoard();

        Debug.Log("[Gomoku] XAI force field/vector visualization " + (xaiForceVisualizationVisible ? "shown." : "hidden."));
    }

    private void ToggleXaiForceMonitor()
    {
        if (inputMode != 3 && inputMode != 4)
            return;

        xaiForceMonitorVisible = !xaiForceMonitorVisible;
        UpdateForceTestOutputUi();
        Debug.Log("[Gomoku] Mode " + inputMode + " device output force monitor " +
                  (xaiForceMonitorVisible ? "shown." : "hidden."));
    }

    private void ToggleExplicitXaiDetails()
    {
        explicitXaiDetailsVisible = !explicitXaiDetailsVisible;
        RefreshXaiMoveMarkers();
        UpdateXaiLegendText();

        if (!explicitXaiDetailsVisible)
        {
            xaiTextShown = false;
            if (xaiPanel != null)
                xaiPanel.SetActive(false);
        }
        else if (xaiConflictActive && xaiSuggestionReady)
        {
            EnsureXaiPanel();
            if (xaiPanelText != null)
            {
                string text = BuildSharedXaiText();
                SetXaiPanelText(text);
                xaiTextShown = !string.IsNullOrWhiteSpace(text);
            }
            if (xaiPanel != null)
                xaiPanel.SetActive(true);
        }

        UpdateXaiInfoUi();
        LogExperimentEvent("explicit_xai_toggle",
            "{\"visible\":" + (explicitXaiDetailsVisible ? "true" : "false") +
            ",\"hidden_elements\":\"xai_text,ai_marker_confidence\"}");
        Debug.Log("[Gomoku] Explicit XAI text/confidence " + (explicitXaiDetailsVisible ? "shown." : "hidden."));
    }

    private void ToggleConfidenceValue()
    {
        confidenceValueVisible = !confidenceValueVisible;
        RefreshXaiMoveMarkers();
        UpdateXaiLegendText();
        PositionXaiLegendPanelLeftOfBoard();

        LogExperimentEvent("confidence_value_toggle",
            "{\"visible\":" + (confidenceValueVisible ? "true" : "false") + "}");
        Debug.Log("[Gomoku] AI confidence numeric value " +
                  (confidenceValueVisible ? "shown." : "hidden."));
    }

    private void ToggleConfidenceForceMapping()
    {
        confidenceForceMappingEnabled = !confidenceForceMappingEnabled;
        string mapping = confidenceForceMappingEnabled ? "direct_linear" : "static_3n";

        LogExperimentEvent("confidence_force_mapping_toggle",
            "{\"mapping\":\"" + mapping + "\"" +
            ",\"confidence_scaled\":" + (confidenceForceMappingEnabled ? "true" : "false") +
            ",\"static_force_n\":" + GetXaiFeedbackMaxTotalForceNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        Debug.Log("[Gomoku] Haptic force mapping changed to " +
                  (confidenceForceMappingEnabled ? "AI confidence-scaled." : "static 3.0 N while the force field is active."));
        UpdateStatusText();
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
        if (forceTestTargetMarker != null)
            Destroy(forceTestTargetMarker);

        xaiAiMarker = null;
        xaiUserIntentMarker = null;
        forceTestTargetMarker = null;
    }

    private void EnsureAssistTarget()
    {
        if ((inputMode != 2 && inputMode != 3 && !IsSharedXaiMode()) ||
            newGameRestartPending ||
            newGameReadyCoroutineRunning ||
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

        if (newGameRestartPending || newGameReadyCoroutineRunning ||
            unityBoard.gameStatus != "Playing" || waitingForOpponentAi || !unityBoard.IsHumanTurn)
            return;

        if (Time.unscaledTime < nextAssistSuggestionRetryAt)
            return;

        assistSuggestionRequesting = true;
        Debug.Log(IsSharedXaiMode() ? "[Gomoku] Requesting shared-XAI top1 move." : "[Gomoku] Requesting AI assist top1 move.");
        unityBoard.RequestSuggestion();
    }

    private void OnAssistSuggestionReceived(GomokuApiClient.SuggestionResponse res)
    {
        assistSuggestionRequesting = false;
        nextAssistSuggestionRetryAt = 0f;

        if (IsForceTestMode())
            return;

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
        if (IsForceTestMode())
            return;

        LogExperimentEvent("api_error", "{\"message\":\"" + EscapeLogString(error) + "\"}");
        assistSuggestionRequesting = false;
        nextAssistSuggestionRetryAt = Time.unscaledTime + Mathf.Max(0.25f, aiSuggestionRetrySeconds);

        if (IsSharedXaiMode())
        {
            // Evaluation/config/network errors must not erase a recommendation
            // that was already cached for this board state, nor the user's
            // first intent. Otherwise the physical-conflict sequence stalls at
            // the yellow marker and silently requests the same move again.
            if (unityBoard != null && unityBoard.IsHumanTurn)
                waitingForOpponentAi = false;

            if (xaiSuggestionReady && xaiIntentReady && !xaiConflictActive)
            {
                if (SameCell(xaiUserIntentCell, xaiAiCell))
                    PlaceSharedXaiFinalMove(xaiUserIntentCell.y, xaiUserIntentCell.x, "agreement_no_conflict");
                else
                    StartSharedXaiConflict();
            }

            Debug.LogWarning("[Gomoku] Shared-conflict API error preserved the cached AI recommendation and user intent. " +
                             "A missing recommendation will retry after " + Mathf.Max(0.25f, aiSuggestionRetrySeconds).ToString("0.##") + " s.");
            UpdateStatusText();
            return;
        }

        ClearAssistMove();
        waitingForOpponentAi = false;
    }

    private void OnHumanMoveUpdated(GomokuApiClient.BoardResponse res)
    {
        if (IsForceTestMode() || gameTimedOut)
            return;

        if (res != null && res.game_over)
        {
            LogExperimentEvent("game_over", "{\"winner\":" + res.winner + ",\"source\":\"human_move\"}");
            LogGameLifecycleEndOnce(
                res.winner,
                string.IsNullOrWhiteSpace(res.end_reason) ? (res.winner == 0 ? "draw" : "five_in_row") : res.end_reason,
                "human_move",
                false,
                true);
        }

        if (waitingForOpponentAi && res.game_over)
        {
            waitingForOpponentAi = false;
            UpdateStatusText();
        }
    }

    private void OnOpponentAiMoveUpdated(GomokuApiClient.BoardResponse res)
    {
        CloseParticipantUndoWindow();

        if (IsForceTestMode() || gameTimedOut)
            return;

        if (!waitingForOpponentAi)
            return;

        waitingForOpponentAi = false;
        if (res != null && res.game_over)
        {
            LogExperimentEvent("game_over", "{\"winner\":" + res.winner + ",\"source\":\"ai_move\"}");
            LogGameLifecycleEndOnce(
                res.winner,
                string.IsNullOrWhiteSpace(res.end_reason) ? (res.winner == 0 ? "draw" : "five_in_row") : res.end_reason,
                "ai_move",
                false,
                true);
        }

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
        LogPreMoveBoardSnapshot(row, col, "Stylus");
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
        LogPreMoveBoardSnapshot(row, col, sourceLabel);
        unityBoard.PlaceHumanStoneByCell(row, col);

        Debug.Log($"[Gomoku] Mode 2 placed move at row={row}, col={col}.");
    }

    private void StoreSharedXaiSuggestion(GomokuApiClient.SuggestionResponse res)
    {
        if (res == null)
            return;

        // The board's default API marker is a second, smaller blue circle.
        // Shared XAI already renders its own recommendation marker, so remove
        // the overlapping default marker.
        UpdateUnityBoardSuggestionVisibility();
        if (unityBoard != null && IsSharedXaiMode())
            unityBoard.ClearSuggestionMarker();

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

        LogExperimentEvent("ai_recommendation",
            "{\"row\":" + res.row +
            ",\"col\":" + res.col +
            ",\"confidence\":" + Normalize01(res.top1_prob).ToString("0.###") +
            ",\"win_rate\":" + Normalize01(res.win_rate).ToString("0.###") +
            ",\"mode\":" + inputMode + "}");
        Debug.Log($"[Gomoku] {GetInputModeLabel()} AI recommendation cached at row={res.row}, col={res.col}, confidence={Normalize01(res.top1_prob):P0}.");

        if (hasPendingUserIntent)
        {
            if (SameCell(xaiUserIntentCell, xaiAiCell))
                PlaceSharedXaiFinalMove(xaiUserIntentCell.y, xaiUserIntentCell.x, "agreement_no_conflict");
            else
            {
                if (ShouldShowExplicitXaiFeedback())
                    RequestSharedXaiIntentEvaluation();
                StartSharedXaiConflict();
            }
        }

        UpdateStatusText();
    }

    private void UpdateSharedXaiMode()
    {
        if (!IsSharedXaiMode() || unityBoard == null)
            return;

        if (stylusTip == null && !IsScreenOnlyFallbackActive())
            return;

        if (newGameRestartPending || newGameReadyCoroutineRunning)
            return;

        if (IsForceTestMode())
        {
            if (xaiConflictActive)
                UpdateSharedXaiGuiding();
            return;
        }

        if (unityBoard.gameStatus != "Playing" || waitingForOpponentAi || !unityBoard.IsHumanTurn)
        {
            ClearSharedXaiState(false, true);
            return;
        }

        if (xaiConflictActive)
        {
            if (physicalConflictPhase == PhysicalConflictPhase.UserIntentShown)
            {
                if (Time.unscaledTime - userIntentPreviewStartedAt >= Mathf.Max(0f, userIntentPreviewSeconds))
                    BeginPhysicalConflictAiIntentExpression();
            }
            else if (physicalConflictPhase == PhysicalConflictPhase.ExpressingAiIntent)
                UpdatePhysicalConflictAiIntentMotion();
            else if (physicalConflictPhase == PhysicalConflictPhase.FeedbackActive &&
                     IsXaiForceFeedbackMode())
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
        physicalConflictPhase = PhysicalConflictPhase.UserIntentShown;
        userIntentPreviewStartedAt = Time.unscaledTime;
        xaiConflictStartedAt = 0f;
        xaiTimeoutWarningShown = false;
        xaiTimeoutCountdownVisible = false;
        xaiTimeoutMessageHideAt = -1f;
        if (xaiTimeoutPanel != null && !gameTimeCountdownVisible)
            xaiTimeoutPanel.SetActive(false);
        xaiForcePeak = 0f;
        xaiCurrentSpringMagnitude = 0f;
        xaiCommandWorldNewtons = Vector3.zero;
        xaiEquivalentSpringAnchorWorld = Vector3.zero;
        ResetForceTestRuntimeState();
        xaiTextShown = false;
        assistTargetCell = xaiAiCell;
        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        assistMovePending = true;

        LogExperimentEvent("physical_conflict_detected",
            "{\"user_row\":" + xaiUserIntentCell.y + ",\"user_col\":" + xaiUserIntentCell.x +
            ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x +
            ",\"user_intent_preview_ms\":" + Mathf.RoundToInt(Mathf.Max(0f, userIntentPreviewSeconds) * 1000f) + "}");
        Debug.Log($"[Gomoku] {GetInputModeLabel()} conflict detected. Showing user intent first at row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}.");
    }

    private void BeginPhysicalConflictAiIntentExpression()
    {
        if (!xaiConflictActive || physicalConflictPhase != PhysicalConflictPhase.UserIntentShown)
            return;

        ShowSharedXaiPresentation();
        if (ShouldShowExplicitXaiFeedback())
            RequestSharedXaiAiEvaluation();

        StartPhysicalConflictAiIntentMotion();
    }

    private bool UpdateSharedXaiConflictTimeout()
    {
        if (!xaiConflictActive || physicalConflictPhase != PhysicalConflictPhase.FeedbackActive || xaiConflictStartedAt <= 0f)
            return false;

        float timeoutSeconds = Mathf.Max(0f, xaiConflictTimeoutSeconds);
        if (timeoutSeconds <= 0f)
            return false;

        // This timestamp is assigned only when the AI's physical position
        // expression (including the 200 ms dwell) has fully completed.
        float elapsedSeconds = Time.unscaledTime - xaiConflictStartedAt;
        float remainingSeconds = timeoutSeconds - elapsedSeconds;
        if (remainingSeconds <= 0f)
        {
            HandleSharedXaiConflictTimeout(elapsedSeconds);
            return true;
        }

        float warningSeconds = Mathf.Clamp(xaiTimeoutWarningSeconds, 0f, timeoutSeconds);
        if (warningSeconds > 0f && remainingSeconds <= warningSeconds)
        {
            if (!gameTimeCountdownVisible)
                ShowXaiTimeoutCountdown(Mathf.Max(1, Mathf.CeilToInt(remainingSeconds)));
            if (!xaiTimeoutWarningShown)
            {
                xaiTimeoutWarningShown = true;
                LogExperimentEvent("xai_timeout_warning",
                    "{\"remaining_seconds\":" + Mathf.CeilToInt(remainingSeconds) +
                    ",\"timeout_seconds\":" + timeoutSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
            }
        }

        return false;
    }

    private void HandleSharedXaiConflictTimeout(float elapsedSeconds)
    {
        Vector2Int timedOutIntentCell = xaiUserIntentCell;
        PlaceSharedXaiFinalMove(timedOutIntentCell.y, timedOutIntentCell.x, "timeout_original_intent");
        LogExperimentEvent("xai_timeout",
            "{\"stage\":\"conflict\"" +
            ",\"timeout_occurred\":true" +
            ",\"forced_placement\":true" +
            ",\"elapsed_ms\":" + Mathf.RoundToInt(elapsedSeconds * 1000f) +
            ",\"timeout_limit_ms\":" + Mathf.RoundToInt(Mathf.Max(0f, xaiConflictTimeoutSeconds) * 1000f) +
            ",\"action\":\"place_original_intent\"" +
            ",\"row\":" + timedOutIntentCell.y +
            ",\"col\":" + timedOutIntentCell.x + "}");

        ShowXaiTimeoutMessage(Ui(
            "시간 초과로 처음 선택하신 위치에 착수되었습니다",
            "Time expired; your first selected position was placed."));
    }

    private void StartPhysicalConflictAiIntentMotion()
    {
        physicalConflictPhase = PhysicalConflictPhase.ExpressingAiIntent;
        aiIntentMotionStartedAt = Time.unscaledTime;
        aiIntentMotionCompletedAt = 0f;
        aiIntentArrivalDetectedAt = -1f;
        xaiConflictStartedAt = 0f;
        remoteStableTimer = 0f;
        remoteControlStartedAt = Time.unscaledTime;
        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        aiIntentBoardNormalWorld = GetBoardNormalFacingStylus(xaiAiCell, assistTargetWorld);
        aiIntentMotionTargetWorld = assistTargetWorld +
                                    aiIntentBoardNormalWorld * Mathf.Max(0.001f, physicalConflictTargetClearance);
        remoteAnchorWorld = stylusTip != null ? GetHapticTipWorldPosition() : aiIntentMotionTargetWorld;
        remoteControlActive = true;

        LogExperimentEvent("ai_intent_motion_started",
            "{\"user_row\":" + xaiUserIntentCell.y + ",\"user_col\":" + xaiUserIntentCell.x +
            ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x +
            ",\"press_depth_mm\":0" +
            ",\"normal_target_clearance_mm\":" + (Mathf.Max(0.001f, physicalConflictTargetClearance) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"normal_motion_scale\":" + Mathf.Clamp01(physicalConflictNormalMotionScale).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");

        // Practice intentionally keeps every haptic output disabled. Actual
        // Exp1 conditions use Modes 4-9, where the AI-intent motion is enabled.
        if (inputMode == 0 || !IsPhantomDeviceConnected() || hapticPlugin == null || stylusTip == null)
        {
            CompletePhysicalConflictAiIntentMotion(inputMode == 0 ? "practice_no_haptics" : "screen_only_device_unavailable");
            return;
        }

        EnableAssistSpring(remoteAnchorWorld, remoteSpringMagnitude);
        Debug.Log($"[Gomoku] AI intent expression started: moving the haptic stylus to row={xaiAiCell.y}, col={xaiAiCell.x} before feedback.");
    }

    private void UpdatePhysicalConflictAiIntentMotion()
    {
        if (!xaiConflictActive || physicalConflictPhase != PhysicalConflictPhase.ExpressingAiIntent)
            return;

        if (hapticPlugin == null || stylusTip == null)
        {
            CompletePhysicalConflictAiIntentMotion("device_lost");
            return;
        }

        if (assistSpringAnchor == null)
            assistSpringAnchor = new GameObject("GomokuAssistSpringAnchor");

        Vector3 tipWorld = GetHapticTipWorldPosition();
        float distanceToTarget = Vector3.Distance(tipWorld, aiIntentMotionTargetWorld);
        Vector3 pullTarget = aiIntentMotionTargetWorld;
        Vector3 planarDirectionToTarget = Vector3.ProjectOnPlane(
            aiIntentMotionTargetWorld - tipWorld,
            aiIntentBoardNormalWorld);
        if (remoteLeadDistance > 0f && planarDirectionToTarget.magnitude > remoteLeadStopDistance)
        {
            if (planarDirectionToTarget.sqrMagnitude > 0.00000001f)
                pullTarget += planarDirectionToTarget.normalized * remoteLeadDistance;
        }

        float brake = remoteBrakeDistance > 0f ? Mathf.Clamp01(distanceToTarget / remoteBrakeDistance) : 1f;
        Vector3 previousAnchorWorld = remoteAnchorWorld;
        if (remoteDirectPull)
            remoteAnchorWorld = pullTarget;
        else
            remoteAnchorWorld = Vector3.MoveTowards(
                remoteAnchorWorld,
                pullTarget,
                remoteAnchorSpeed * Mathf.Lerp(remoteMinAnchorSpeedMultiplier, 1f, brake) * Time.unscaledDeltaTime);

        Vector3 anchorStep = remoteAnchorWorld - previousAnchorWorld;
        Vector3 normalAnchorStep = aiIntentBoardNormalWorld * Vector3.Dot(anchorStep, aiIntentBoardNormalWorld);
        remoteAnchorWorld = previousAnchorWorld +
                            (anchorStep - normalAnchorStep) +
                            normalAnchorStep * Mathf.Clamp01(physicalConflictNormalMotionScale);

        assistSpringAnchor.transform.position = remoteAnchorWorld;
        hapticPlugin.SpringAnchorObj = assistSpringAnchor;
        hapticPlugin.SpringGMag = remoteSpringMagnitude * Mathf.Lerp(remoteMinSpringMultiplier, 1f, brake);
        hapticPlugin.EnableSpring();

        Vector3 stylusOffsetFromSurface = tipWorld - assistTargetWorld;
        float signedNormalDistance = Vector3.Dot(stylusOffsetFromSurface, aiIntentBoardNormalWorld);
        Vector3 planarOffset = stylusOffsetFromSurface - aiIntentBoardNormalWorld * signedNormalDistance;
        float cellWorldSize = GetCalibratedCellWorldSize();
        float planarDistanceCells = WorldDistanceToCellDistance(planarOffset.magnitude, cellWorldSize);
        float planarToleranceCells = Mathf.Max(0.1f, physicalConflictArrivalToleranceCells);
        float targetNormalClearance = Mathf.Max(0.001f, physicalConflictTargetClearance);
        float normalError = signedNormalDistance - targetNormalClearance;
        float normalTolerance = Mathf.Max(physicalConflictArrivalNormalTolerance, remotePlaceDistance);
        bool actualTipReached = planarDistanceCells <= planarToleranceCells &&
                                Mathf.Abs(normalError) <= normalTolerance;

        // Arrival is based on the physical stylus tip, not exact equality
        // between the moving virtual anchor and its target. Once the user can
        // physically see/feel the tip enter the AI cell, latch the arrival and
        // keep position control for exactly the configured dwell duration.
        if (actualTipReached && aiIntentArrivalDetectedAt < 0f)
        {
            aiIntentArrivalDetectedAt = Time.unscaledTime;
            LogExperimentEvent("ai_intent_position_arrived",
                "{\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x +
                ",\"planar_error_cells\":" + planarDistanceCells.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"normal_error_mm\":" + (Mathf.Abs(normalError) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"dwell_ms\":" + Mathf.RoundToInt(Mathf.Max(0f, physicalConflictAiIntentDwellSeconds) * 1000f) + "}");
            Debug.Log($"[Gomoku] AI intent position reached. Holding position control for {Mathf.RoundToInt(Mathf.Max(0f, physicalConflictAiIntentDwellSeconds) * 1000f)} ms.");
        }

        remoteStableTimer = aiIntentArrivalDetectedAt >= 0f
            ? Time.unscaledTime - aiIntentArrivalDetectedAt
            : 0f;
        if (aiIntentArrivalDetectedAt >= 0f &&
            remoteStableTimer >= Mathf.Max(0f, physicalConflictAiIntentDwellSeconds))
        {
            CompletePhysicalConflictAiIntentMotion("arrival_dwell_complete");
            return;
        }

        if (Time.unscaledTime - remoteControlStartedAt >= remoteMaxMoveSeconds)
            CompletePhysicalConflictAiIntentMotion("timeout");
    }

    private void CompletePhysicalConflictAiIntentMotion(string reason)
    {
        if (!xaiConflictActive || physicalConflictPhase != PhysicalConflictPhase.ExpressingAiIntent)
            return;

        aiIntentMotionCompletedAt = Time.unscaledTime;
        remoteControlActive = false;
        remoteStableTimer = 0f;
        physicalConflictPhase = PhysicalConflictPhase.FeedbackActive;
        // The participant's 30-second final-decision window starts after the
        // AI physical expression, never at the initial user-intent touch.
        xaiConflictStartedAt = aiIntentMotionCompletedAt;
        xaiCurrentSpringMagnitude = 0f;
        DisableXaiFeedbackForce();

        if (hapticPlugin != null)
        {
            // Explicitly clear the position-controller gain before selecting
            // the experimental feedback condition. None therefore stays at
            // zero, while Attractive/Repulsive install only their own anchor
            // and magnitude below.
            hapticPlugin.SpringGMag = 0f;
            hapticPlugin.DisableSpring();
        }
        ClearXaiForceVisualization();

        float motionMs = aiIntentMotionStartedAt > 0f
            ? (aiIntentMotionCompletedAt - aiIntentMotionStartedAt) * 1000f
            : 0f;
        LogExperimentEvent("ai_intent_motion_completed",
            "{\"reason\":\"" + EscapeLogString(reason) + "\",\"duration_ms\":" + Mathf.RoundToInt(motionMs) +
            ",\"arrival_dwell_ms\":" + Mathf.RoundToInt(Mathf.Max(0f, physicalConflictAiIntentDwellSeconds) * 1000f) +
            ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");
        LogExperimentEvent("ai_intent_dwell_ended",
            "{\"position_control_released\":true,\"reason\":\"" + EscapeLogString(reason) + "\"}");
        LogExperimentEvent("feedback_gap_ended", "{\"gap_ms\":0}");
        LogExperimentEvent("conflict_feedback_started",
            "{\"haptic_condition\":\"" + EscapeLogString(GetHapticCondition()) + "\",\"mode\":" + inputMode +
            ",\"position_control_active\":false" +
            ",\"timeout_anchor\":\"ai_physical_expression_completed\"" +
            ",\"timeout_seconds\":" + Mathf.Max(0f, xaiConflictTimeoutSeconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        LogExperimentEvent("feedback_activated",
            "{\"haptic_condition\":\"" + EscapeLogString(GetHapticCondition()) + "\",\"gap_ms\":0}");
        LogExperimentEvent("xai_timeout_window_started",
            "{\"anchor\":\"ai_physical_expression_completed\"" +
            ",\"timeout_seconds\":" + Mathf.Max(0f, xaiConflictTimeoutSeconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");

        if (IsXaiForceFeedbackMode())
            UpdateSharedXaiGuiding();

        Debug.Log($"[Gomoku] AI intent position control released ({reason}). Only {GetHapticCondition()} condition feedback is now active; choose the final move.");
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
            else
                DisableXaiFeedbackForce();
            if (hapticPlugin != null)
                hapticPlugin.DisableSpring();
            return;
        }

        if (assistSpringAnchor == null)
            assistSpringAnchor = new GameObject("GomokuAssistSpringAnchor");

        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        assistSpringAnchor.transform.position = forceState.anchorWorld;

        // A point spring reverses direction as soon as the tip crosses its
        // anchor. At high gain that reversal creates a limit-cycle vibration.
        // Latch every Attractive mode off near the target and require a wider
        // exit radius before re-enabling it. Reset the smoothed command
        // immediately so no residual force survives across the target.
        Vector3 pointerWorld = IsScreenOnlyFallbackActive()
            ? CellToWorldPosition(GetContinuousStylusCell())
            : GetHapticTipWorldPosition();
        Vector3 attractiveTargetDirection = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x) - pointerWorld;
        bool suppressAttractive = IsXaiAttractForceMode() &&
                                   ShouldSuppressAttractive(attractiveTargetDirection);
        if (suppressAttractive)
        {
            forceState.magnitude = 0f;
            forceState.forceWorldNewtons = Vector3.zero;
        }

        if (ShouldShowXaiForceVisualization())
            UpdateXaiForceVisualization(forceState);
        else
            ClearXaiForceVisualization();

        if (!IsPhantomDeviceConnected())
            return;

        if (suppressAttractive)
        {
            xaiCurrentSpringMagnitude = 0f;
            if (IsForceTestMode())
                ClearForceTestOutput();
            else
                DisableXaiFeedbackForce();
            return;
        }

        if (IsForceTestMode())
        {
            UpdateForceTestOutput(forceState);
            return;
        }

        Vector3 targetWorldForce = ClampXaiGuidanceForce(forceState.forceWorldNewtons);
        float smoothingSeconds = Mathf.Max(0.001f, xaiFeedbackSmoothingSeconds);
        float smoothing = 1f - Mathf.Exp(-Time.deltaTime / smoothingSeconds);
        xaiCommandWorldNewtons = Vector3.Lerp(xaiCommandWorldNewtons, targetWorldForce, smoothing);
        if (targetWorldForce.sqrMagnitude <= 0.00000001f && xaiCommandWorldNewtons.magnitude <= 0.005f)
            xaiCommandWorldNewtons = Vector3.zero;
        else
            xaiCommandWorldNewtons = ClampXaiGuidanceForce(xaiCommandWorldNewtons);

        xaiCurrentSpringMagnitude = xaiCommandWorldNewtons.magnitude;
        xaiForcePeak = Mathf.Max(xaiForcePeak, xaiCurrentSpringMagnitude);
        if (xaiCurrentSpringMagnitude <= 0.00001f)
        {
            DisableXaiFeedbackForce();
            return;
        }

        Vector3 deviceDirection = hapticPlugin.transform.InverseTransformDirection(xaiCommandWorldNewtons.normalized);
        if (deviceDirection.sqrMagnitude <= 0.00000001f)
        {
            DisableXaiFeedbackForce();
            return;
        }

        hapticPlugin.SetForceOutputEnabled(true);
        hapticPlugin.DisableSpring();
        hapticPlugin.ConstForceGDir = deviceDirection.normalized;
        hapticPlugin.ConstForceGMag = NewtonsToConstantForceMagnitude(xaiCurrentSpringMagnitude);
        hapticPlugin.EnableConstantForce();
        xaiEquivalentSpringAnchorWorld = forceState.anchorWorld;
    }

    private float GetForceTestMaxNewtons()
    {
        const float geomagicTouchPeakForceNewtons = 3.3f;
        float devicePeak = Mathf.Min(geomagicTouchPeakForceNewtons, GetDevicePeakForceNewtons());
        return Mathf.Clamp(forceTestMaxNewtons, 0f, Mathf.Max(0.01f, devicePeak));
    }

    private float GetForceTestMinNewtons()
    {
        return Mathf.Clamp(forceTestMinNewtons, 0f, GetForceTestMaxNewtons());
    }

    private float ApplyForceTestPositionScale(float positionScale)
    {
        positionScale = Mathf.Clamp01(positionScale);
        if (positionScale <= 0.00001f)
            return 0f;

        return Mathf.Lerp(GetForceTestMinNewtons(), GetForceTestMaxNewtons(), positionScale);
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
        // not Newtons. Convert the configured Newton limit against the
        // Geomagic Touch 3.3 N peak capability before sending it to the driver.
        return Mathf.Clamp01(Mathf.Max(0f, newtons) / Mathf.Max(0.01f, GetDevicePeakForceNewtons()));
    }

    private void ResetForceTestRuntimeState()
    {
        forceTestCurrentNewtons = 0f;
        forceTestCommandWorldNewtons = Vector3.zero;
        forceTestSmoothedWorldDirection = Vector3.zero;
        attractiveForceSettled = false;
    }

    private bool ShouldSuppressAttractive(Vector3 worldDirection)
    {
        if (!IsXaiAttractForceMode())
        {
            attractiveForceSettled = false;
            return false;
        }

        float distanceCells = WorldDistanceToCellDistance(worldDirection.magnitude, GetCalibratedCellWorldSize());
        float enterDeadZoneCells = Mathf.Max(xaiAttractStopCells, forceTestAttractiveDeadZoneCells);
        float exitDeadZoneCells = enterDeadZoneCells + Mathf.Max(0f, forceTestAttractiveHysteresisCells);

        if (attractiveForceSettled)
        {
            if (distanceCells >= exitDeadZoneCells)
                attractiveForceSettled = false;
        }
        else if (distanceCells <= enterDeadZoneCells)
        {
            attractiveForceSettled = true;
        }

        return attractiveForceSettled;
    }

    private void UpdateForceTestOutput(XaiForceState forceState)
    {
        if (hapticPlugin == null || stylusTip == null)
        {
            ClearForceTestOutput();
            return;
        }

        float maxNewtons = GetForceTestMaxNewtons();

        Vector3 worldDirection = forceState.anchorWorld - GetHapticTipWorldPosition();

        float targetNewtons = Mathf.Clamp(forceState.magnitude, 0f, maxNewtons);
        float rampSeconds = Mathf.Max(0.01f, forceTestRampSeconds);
        forceTestCurrentNewtons = Mathf.MoveTowards(
            forceTestCurrentNewtons,
            targetNewtons,
            maxNewtons / rampSeconds * Time.deltaTime);

        float minimumNewtons = GetForceTestMinNewtons();
        if (targetNewtons >= minimumNewtons && forceTestCurrentNewtons > 0f)
            forceTestCurrentNewtons = Mathf.Max(minimumNewtons, forceTestCurrentNewtons);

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
        if (unityBoard == null || xaiAiCell.x < 0 || xaiAiCell.y < 0 ||
            (IsScreenOnlyFallbackActive() && !mouseBoardHoverValid))
            return false;

        Vector2 stylusCell = GetContinuousStylusCell();
        Vector2 aiCell = new Vector2(xaiAiCell.x, xaiAiCell.y);
        Vector2 intentCell = new Vector2(xaiUserIntentCell.x, xaiUserIntentCell.y);
        Vector3 stylusWorld = IsScreenOnlyFallbackActive()
            ? CellToWorldPosition(stylusCell)
            : stylusTip != null
                ? GetHapticTipWorldPosition()
                : CellToWorldPosition(stylusCell);
        Vector3 stylusBoardWorld = CellToWorldPosition(stylusCell);
        Vector3 aiWorld = CellToWorldPosition(aiCell);
        Vector3 intentWorld = CellToWorldPosition(intentCell);
        float cellWorldSize = GetCalibratedCellWorldSize();

        forceState.vectorStartCell = stylusCell;

        float confidenceForceMultiplier = GetXaiConfidenceForceMultiplier();
        float blockForceLimit = IsForceTestMode() ? GetForceTestMaxNewtons() : GetXaiFeedbackMaxTotalForceNewtons();
        // Mode 10 always uses its configured static Newton ceiling. Only position
        // changes the requested magnitude; AI confidence is intentionally ignored.
        if (IsXaiBlockForceMode())
        {
            float rangeCells = Mathf.Max(0.1f, xaiBlockRangeCells);
            Vector3 awayFromIntent = stylusBoardWorld - intentWorld;
            float distance = WorldDistanceToCellDistance(awayFromIntent.magnitude, cellWorldSize);
            Vector3 direction = GetRepulsiveWorldDirection(stylusBoardWorld, intentWorld, aiWorld);
            float proximity01 = Smooth01(1f - Mathf.Clamp01(distance / rangeCells));
            Vector2 awayFromIntentCell = stylusCell - intentCell;
            Vector2 directionCell = awayFromIntentCell.sqrMagnitude > 0.0001f ? awayFromIntentCell.normalized : GetFallbackBlockDirection(intentCell, aiCell);
            Vector2 vectorEndCell = stylusCell + directionCell * Mathf.Max(0f, xaiBlockAnchorLeadCells);
            if (IsForceTestMode())
            {
                forceState.anchorWorld = stylusWorld + direction * Mathf.Max(0f, xaiBlockAnchorLeadCells) * cellWorldSize;
                forceState.magnitude = ApplyForceTestPositionScale(proximity01);
            }
            else
            {
                float magnitudeNewtons = CalculateXaiFeedbackForceNewtons(proximity01, confidenceForceMultiplier);
                forceState.forceWorldNewtons = ClampXaiGuidanceForce(direction * magnitudeNewtons);
                forceState.magnitude = forceState.forceWorldNewtons.magnitude;
                float stiffness = Mathf.Max(0.1f, xaiFeedbackSpringStiffnessNewtonsPerMeter);
                forceState.anchorWorld = stylusWorld + forceState.forceWorldNewtons / stiffness;
            }
            forceState.referenceMagnitude = Mathf.Max(0.0001f, blockForceLimit);
            forceState.fieldCenterCell = intentCell;
            forceState.fieldRadiusCells = rangeCells;
            forceState.fieldColor = xaiBlockFieldColor;
            forceState.vectorColor = xaiBlockVectorColor;
            forceState.vectorStartCell = stylusCell;
            forceState.vectorEndCell = vectorEndCell;
            return true;
        }

        if (IsXaiAttractForceMode())
        {
            // Separate the force-profile distance from the total active field:
            // every Attractive condition reaches its maximum over the same
            // compact distance used by the Repulsive field, while the visible
            // circle shows the full area in which force can act.
            float fullForceDistanceCells = Mathf.Max(0.1f, xaiBlockRangeCells);
            float activeRangeCells = Mathf.Max(fullForceDistanceCells, xaiAttractRangeCells);
            float distance = WorldDistanceToCellDistance(Vector3.Distance(stylusWorld, aiWorld), cellWorldSize);
            float attractForceLimit = IsForceTestMode() ? GetForceTestMaxNewtons() : GetXaiFeedbackMaxTotalForceNewtons();
            float positionScale = distance <= activeRangeCells
                ? CalculateAttractPositionScale(distance, fullForceDistanceCells)
                : 0f;
            if (IsForceTestMode())
            {
                forceState.anchorWorld = aiWorld;
                forceState.magnitude = ApplyForceTestPositionScale(positionScale);
            }
            else
            {
                Vector3 attractiveOffset = aiWorld - stylusWorld;
                float magnitudeNewtons = CalculateXaiFeedbackForceNewtons(positionScale, confidenceForceMultiplier);
                Vector3 weightedDirection = GetAttractiveWorldDirectionWeighted(attractiveOffset, aiWorld);
                forceState.forceWorldNewtons = weightedDirection.sqrMagnitude > 0.00000001f
                    ? ClampXaiGuidanceForce(weightedDirection * magnitudeNewtons)
                    : Vector3.zero;
                forceState.magnitude = forceState.forceWorldNewtons.magnitude;
                float stiffness = Mathf.Max(0.1f, xaiFeedbackSpringStiffnessNewtonsPerMeter);
                forceState.anchorWorld = stylusWorld + forceState.forceWorldNewtons / stiffness;
            }
            forceState.referenceMagnitude = Mathf.Max(0.0001f, attractForceLimit);
            forceState.fieldCenterCell = aiCell;
            forceState.fieldRadiusCells = activeRangeCells;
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

    private float CalculateXaiProfileForceNewtons(float positionScale)
    {
        positionScale = Mathf.Clamp01(positionScale);
        if (positionScale <= 0.00001f)
            return 0f;

        // 60 mm is the equivalent full-scale displacement for 3 N at 50 N/m.
        // The existing position profile still decides where maximum force is
        // reached; the explicit stiffness now gives that profile Newton units.
        const float fullScaleEquivalentDisplacementMeters = 0.06f;
        float rawNewtons = Mathf.Max(0.1f, xaiFeedbackSpringStiffnessNewtonsPerMeter) *
                           fullScaleEquivalentDisplacementMeters * positionScale;
        return Mathf.Min(rawNewtons, GetXaiFeedbackMaxTotalForceNewtons());
    }

    private float CalculateXaiFeedbackForceNewtons(float positionScale, float confidenceMultiplier)
    {
        positionScale = Mathf.Clamp01(positionScale);
        if (positionScale <= 0.00001f)
            return 0f;

        if (!confidenceForceMappingEnabled)
            return GetXaiFeedbackMaxTotalForceNewtons();

        return CalculateXaiProfileForceNewtons(positionScale * Mathf.Clamp01(confidenceMultiplier));
    }

    private Vector3 ClampXaiGuidanceForce(Vector3 forceWorldNewtons)
    {
        float magnitude = forceWorldNewtons.magnitude;
        if (magnitude <= 0.00001f)
            return Vector3.zero;

        float clampedMagnitude = Mathf.Clamp(
            magnitude,
            GetXaiFeedbackMinForceNewtons(),
            GetXaiFeedbackMaxTotalForceNewtons());
        return forceWorldNewtons * (clampedMagnitude / magnitude);
    }

    private float GetXaiFeedbackMaxTotalForceNewtons()
    {
        return Mathf.Clamp(xaiFeedbackMaxTotalForceNewtons, 0f, Mathf.Max(0.01f, GetNominalDeviceMaxForceNewtons()));
    }

    private float GetXaiFeedbackMinForceNewtons()
    {
        return Mathf.Clamp(xaiFeedbackMinForceNewtons, 0f, GetXaiFeedbackMaxTotalForceNewtons());
    }

    private void DisableXaiFeedbackForce()
    {
        xaiCommandWorldNewtons = Vector3.zero;
        xaiEquivalentSpringAnchorWorld = Vector3.zero;
        xaiCurrentSpringMagnitude = 0f;
        if (hapticPlugin == null)
            return;

        hapticPlugin.ConstForceGMag = 0f;
        hapticPlugin.DisableContantForce();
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

    private Vector3 GetAttractiveWorldDirectionWeighted(Vector3 attractiveOffset, Vector3 aiWorld)
    {
        if (attractiveOffset.sqrMagnitude <= 0.00000001f)
            return Vector3.zero;

        Vector3 unitDirection = attractiveOffset.normalized;
        Vector3 boardNormal = GetBoardNormalFacingStylus(xaiAiCell, aiWorld);
        Vector3 normalComponent = boardNormal * Vector3.Dot(unitDirection, boardNormal);
        Vector3 planarComponent = unitDirection - normalComponent;
        return planarComponent + normalComponent * Mathf.Clamp01(xaiAttractBoardNormalWeight);
    }

    private Vector3 GetRepulsiveWorldDirection(Vector3 stylusBoardWorld, Vector3 intentWorld, Vector3 aiWorld)
    {
        Vector3 boardNormal = GetBoardNormalFacingStylus(xaiUserIntentCell, intentWorld);
        Vector3 planarDirection = Vector3.ProjectOnPlane(stylusBoardWorld - intentWorld, boardNormal);
        if (planarDirection.sqrMagnitude <= 0.00000001f)
            planarDirection = Vector3.ProjectOnPlane(GetFallbackBlockDirection(intentWorld, aiWorld), boardNormal);
        if (planarDirection.sqrMagnitude <= 0.00000001f)
            planarDirection = Vector3.ProjectOnPlane(GetCalibratedBoardRight(), boardNormal);

        planarDirection = planarDirection.sqrMagnitude > 0.00000001f
            ? planarDirection.normalized
            : Vector3.right;

        // Keep the anchor lead distance (and therefore the total spring demand)
        // unchanged while adding an outward component along the calibrated
        // board normal. At the default weight of 1, planar and normal components
        // contribute equally before normalization.
        Vector3 combinedDirection = planarDirection + boardNormal * Mathf.Max(0f, xaiBlockBoardNormalWeight);
        return combinedDirection.sqrMagnitude > 0.00000001f
            ? combinedDirection.normalized
            : planarDirection;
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

    private float CalculateAttractPositionScale(float distanceCells, float fullForceDistanceCells)
    {
        float stopCells = Mathf.Max(xaiAttractStopCells, forceTestAttractiveDeadZoneCells);
        if (distanceCells <= stopCells)
            return 0f;

        // Reach the Attractive ceiling over the same distance as Repulsive.
        // Excluding the dead zone from the ramp keeps activation continuous.
        fullForceDistanceCells = Mathf.Max(stopCells + 0.01f, fullForceDistanceCells);
        float settle01 = Smooth01(Mathf.Clamp01(
            (distanceCells - stopCells) / (fullForceDistanceCells - stopCells)));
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
        if (unityBoard == null || newGameRestartPending || newGameReadyCoroutineRunning)
            return;

        // Occupied intersections are invalid both as the initial intent and as
        // the final decision. Keep the existing board and conflict state intact.
        if (unityBoard.IsCellOccupied(currentCell.y, currentCell.x))
        {
            LogExperimentEvent("intent_rejected",
                "{\"reason\":\"occupied_cell\",\"row\":" + currentCell.y +
                ",\"col\":" + currentCell.x +
                ",\"phase\":\"" + EscapeLogString(physicalConflictPhase.ToString()) + "\"}");
            Debug.Log($"[Gomoku][Exp1] Intent ignored because row={currentCell.y}, col={currentCell.x} is already occupied.");
            return;
        }

        if (!xaiSuggestionReady)
        {
            bool isNewIntent = !xaiIntentReady;
            if (xaiIntentReady)
            {
                LogExperimentEvent("intent_retouch",
                    "{\"from_row\":" + xaiUserIntentCell.y + ",\"from_col\":" + xaiUserIntentCell.x +
                    ",\"to_row\":" + currentCell.y + ",\"to_col\":" + currentCell.x +
                    ",\"changed\":" + (SameCell(xaiUserIntentCell, currentCell) ? "false" : "true") +
                    ",\"stage\":\"waiting_for_ai\"}");
            }
            xaiUserIntentCell = currentCell;
            xaiIntentReady = true;
            if (isNewIntent)
                PrepareUpcomingMoveIdentity(experimentMoveNo + 1);
            physicalConflictPhase = PhysicalConflictPhase.UserIntentShown;
            xaiIntentSelectedAt = Time.unscaledTime;
            xaiConflictStartedAt = 0f;
            StartGameTimerFromFirstUserIntent(currentCell.y, currentCell.x, "SharedXAIIntent");
             LogExperimentEvent("user_intent",
                 "{\"row\":" + currentCell.y + ",\"col\":" + currentCell.x +
                 ",\"touch_input_type\":\"" + EscapeLogString(ResolveTouchInputType(lastClassifiedTouchSource)) + "\"" +
                 ",\"touch_classification_method\":\"" + EscapeLogString(lastTouchClassificationMethod) + "\"" +
                 ",\"touch_classification_reliable\":" + (lastTouchClassificationReliable ? "true" : "false") +
                 ",\"stage\":\"intent_only\",\"comparison\":\"pending_ai\",\"stone_placed\":false}");

            if (ShouldShowXaiMoveMarkers())
                CreateOrUpdateXaiMarker(ref xaiUserIntentMarker, "SharedXAI_UserIntent", xaiUserIntentCell.y, xaiUserIntentCell.x, xaiUserIntentColor, GetUserIntentMarkerSize(), BuildUserIntentMarkerDisplayText());

            if (!assistSuggestionRequesting)
                RequestAssistTarget();

            Debug.Log($"[Gomoku] {GetInputModeLabel()} stored user intent at row={currentCell.y}, col={currentCell.x}; waiting for the hidden AI recommendation.");
            return;
        }

        if (!xaiIntentReady && !xaiConflictActive)
        {
            MarkSharedXaiIntent();
            return;
        }

        if (xaiConflictActive && physicalConflictPhase != PhysicalConflictPhase.FeedbackActive)
        {
            LogExperimentEvent("intent_retouch",
                "{\"from_row\":" + xaiUserIntentCell.y + ",\"from_col\":" + xaiUserIntentCell.x +
                ",\"to_row\":" + currentCell.y + ",\"to_col\":" + currentCell.x +
                ",\"changed\":" + (SameCell(xaiUserIntentCell, currentCell) ? "false" : "true") +
                ",\"stage\":\"" + EscapeLogString(physicalConflictPhase.ToString()) + "\",\"accepted\":false}");
            LogExperimentEvent("final_decision_ignored",
                "{\"reason\":\"ai_intent_motion_not_finished\",\"phase\":\"" + physicalConflictPhase.ToString() + "\"}");
            Debug.Log("[Gomoku] Final move ignored until the AI-intent stylus motion is complete and conflict feedback begins.");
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
        PrepareUpcomingMoveIdentity(experimentMoveNo + 1);
        physicalConflictPhase = PhysicalConflictPhase.UserIntentShown;
        xaiIntentSelectedAt = Time.unscaledTime;
        xaiConflictStartedAt = 0f;
        xaiForcePeak = 0f;
        xaiUserIntentEvaluation = null;
        StartGameTimerFromFirstUserIntent(xaiUserIntentCell.y, xaiUserIntentCell.x, "SharedXAIIntent");
        LogExperimentEvent("user_intent",
            "{\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x +
            ",\"touch_input_type\":\"" + EscapeLogString(ResolveTouchInputType(lastClassifiedTouchSource)) + "\"" +
            ",\"touch_classification_method\":\"" + EscapeLogString(lastTouchClassificationMethod) + "\"" +
            ",\"touch_classification_reliable\":" + (lastTouchClassificationReliable ? "true" : "false") +
            ",\"stage\":\"intent_only\",\"stone_placed\":false}");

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
        bool timedOut = string.Equals(outcome, "timeout_original_intent", StringComparison.Ordinal);
        LogHumanMoveEvent("SharedXAI", row, col, outcome);
        LogExperimentEvent("timeout_outcome",
            "{\"timeout_occurred\":" + (timedOut ? "true" : "false") +
            ",\"forced_placement\":" + (timedOut ? "true" : "false") + "}");
        LogSharedXaiDecision(row, col, outcome);
        ClearSharedXaiState(true, true);
        waitingForOpponentAi = true;
        LogPreMoveBoardSnapshot(row, col, "SharedXAI");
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

        // This call supplies numeric data for the AI marker. Asking for text
        // here would compare the recommendation with itself and could overwrite
        // the user-intent comparison with an artificial "equal" explanation.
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
        }, -1f, false);
    }

    private void RequestSharedXaiIntentEvaluation()
    {
        if (unityBoard == null)
            return;

        int row = xaiUserIntentCell.y;
        int col = xaiUserIntentCell.x;
        int recommendationRow = xaiAiCell.y;
        int recommendationCol = xaiAiCell.x;
        float recommendationWinRate = GetXaiWinRate(xaiSuggestion, true);
        xaiUserIntentEvaluationRequesting = true;

        unityBoard.RequestMoveEvaluation(row, col, res =>
        {
            xaiUserIntentEvaluationRequesting = false;

            if (!IsSharedXaiMode() || waitingForOpponentAi || !xaiIntentReady)
                return;

            if (xaiUserIntentCell.y != row || xaiUserIntentCell.x != col)
                return;
            if (xaiAiCell.y != recommendationRow ||
                xaiAiCell.x != recommendationCol)
                return;

            xaiUserIntentEvaluation = res;

            // Candidate evaluation performs a second search. Accept its text
            // only when Flask confirms that it explained the immutable blue
            // recommendation currently shown to the participant.
            if (!string.IsNullOrWhiteSpace(res.xai_text))
            {
                if (!res.has_xai_move ||
                    res.xai_row != recommendationRow ||
                    res.xai_col != recommendationCol)
                {
                    Debug.LogWarning(
                        "[Gomoku] Rejected XAI text whose explained_move did not " +
                        $"match the visible AI recommendation. expected row={recommendationRow}, " +
                        $"col={recommendationCol}; received row={res.xai_row}, " +
                        $"col={res.xai_col}, present={res.has_xai_move}.");
                }
                else
                {
                    xaiTextResponse = res;
                    xaiTextCell = new Vector2Int(
                        recommendationCol, recommendationRow);
                }
            }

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
        },
        recommendationWinRate,
        true,
        recommendationRow,
        recommendationCol);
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

        EnsureXaiPanel();
        if (explicitXaiDetailsVisible && xaiPanelText != null)
        {
            string text = BuildSharedXaiText();
            SetXaiPanelText(text);
            xaiTextShown = !string.IsNullOrWhiteSpace(text);
        }
        else
        {
            xaiTextShown = false;
        }
        UpdateXaiInfoUi();

        if (xaiPanel != null)
            xaiPanel.SetActive(explicitXaiDetailsVisible);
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
        float shaftThickness = Mathf.Max(8f, xaiForceVectorThickness);
        float arrowHeadHeight = Mathf.Max(30f, shaftThickness * 2.8f);
        vectorRect.sizeDelta = new Vector2(length, arrowHeadHeight);
        vectorRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);

        Color vectorColor = forceState.vectorColor;
        vectorColor.a = Mathf.Lerp(forceState.vectorColor.a * 0.35f, forceState.vectorColor.a, strength01);

        ArrowGraphic arrowGraphic = xaiForceVectorMarker.GetComponent<ArrowGraphic>();
        if (arrowGraphic != null)
        {
            arrowGraphic.shaftThickness = shaftThickness;
            arrowGraphic.headLength = Mathf.Min(length * 0.45f, Mathf.Max(34f, arrowHeadHeight * 1.08f));
            arrowGraphic.color = vectorColor;
            arrowGraphic.raycastTarget = false;
            arrowGraphic.SetVerticesDirty();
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

        xaiForceVectorMarker = new GameObject("SharedXAI_ForceVector", typeof(RectTransform), typeof(CanvasRenderer), typeof(ArrowGraphic));
        xaiForceVectorMarker.transform.SetParent(unityBoard.stonesParent, false);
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

    private void CreateOrUpdateForceTestTargetMarker()
    {
        if (unityBoard == null || unityBoard.stonesParent == null || !IsValidXaiCell(forceTestTargetCell))
            return;

        if (forceTestTargetMarker == null)
        {
            forceTestTargetMarker = new GameObject(
                "ForceTest_PlacementTarget",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(DashedCircleGraphic));
            forceTestTargetMarker.transform.SetParent(unityBoard.stonesParent, false);
        }

        RectTransform rect = forceTestTargetMarker.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        float markerSize = Mathf.Max(92f, xaiAiMarkerSize * 1.25f);
        rect.sizeDelta = new Vector2(markerSize, markerSize);
        rect.anchoredPosition = unityBoard.CellToAnchoredPosition(forceTestTargetCell.y, forceTestTargetCell.x);

        DashedCircleGraphic graphic = forceTestTargetMarker.GetComponent<DashedCircleGraphic>();
        graphic.raycastTarget = false;
        graphic.color = new Color(1f, 0.48f, 0.05f, 1f);
        graphic.dashCount = 14;
        graphic.thickness = 5f;
        graphic.dashFill = 0.58f;
        SetXaiMarkerLabel(forceTestTargetMarker, Ui("목표 위치", "Target position"));
        forceTestTargetMarker.transform.SetAsLastSibling();
        forceTestTargetMarker.SetActive(true);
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
        return explicitXaiDetailsVisible && confidenceValueVisible
            ? BuildAiMarkerText()
            : string.Empty;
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
        EnsureXaiTimeoutPanel();
        PositionXaiInfoUi();
    }

    private void EnsureXaiTimeoutPanel()
    {
        if (xaiTimeoutPanel != null)
        {
            if (xaiTimeoutText == null)
                xaiTimeoutText = xaiTimeoutPanel.GetComponentInChildren<Text>(true);

            PositionXaiTimeoutPanel();
            return;
        }

        Canvas canvas = GetMainCanvas();
        if (canvas == null)
            return;

        xaiTimeoutPanel = new GameObject("SharedXAITimeoutPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        xaiTimeoutPanel.transform.SetParent(canvas.transform, false);

        Image panelImage = xaiTimeoutPanel.GetComponent<Image>();
        panelImage.color = new Color(0.72f, 0.20f, 0.06f, 0.96f);
        panelImage.raycastTarget = false;

        xaiTimeoutText = CreateXaiPanelText(xaiTimeoutPanel.transform, "Text", 30, FontStyle.Bold, TextAnchor.MiddleCenter);
        xaiTimeoutText.supportRichText = true;
        xaiTimeoutText.verticalOverflow = VerticalWrapMode.Overflow;
        PositionXaiTimeoutPanel();
        xaiTimeoutPanel.SetActive(false);
    }

    private void ShowXaiTimeoutCountdown(int remainingSeconds)
    {
        EnsureXaiTimeoutPanel();
        if (xaiTimeoutPanel == null || xaiTimeoutText == null)
            return;

        bool wasVisible = xaiTimeoutCountdownVisible;
        xaiTimeoutCountdownVisible = true;
        xaiTimeoutMessageHideAt = -1f;
        Image panelImage = xaiTimeoutPanel.GetComponent<Image>();
        if (panelImage != null)
            panelImage.color = new Color(0.72f, 0.20f, 0.06f, 0.96f);
        xaiTimeoutText.text = UseEnglishUi
            ? $"Time left  {remainingSeconds}s"
            : $"남은 시간  {remainingSeconds}초";
        PositionXaiTimeoutPanel();
        xaiTimeoutPanel.SetActive(true);
        if (!wasVisible)
            LogExperimentEvent("ui_visibility_changed", "{\"element\":\"timeout_timer\",\"visible\":true,\"remaining_seconds\":" + remainingSeconds + "}");
    }

    private void ShowGameTimeLimitCountdown(int remainingSeconds)
    {
        EnsureXaiTimeoutPanel();
        if (xaiTimeoutPanel == null || xaiTimeoutText == null)
            return;

        bool wasVisible = gameTimeCountdownVisible;
        gameTimeCountdownVisible = true;
        Image panelImage = xaiTimeoutPanel.GetComponent<Image>();
        if (panelImage != null)
            panelImage.color = new Color(0.72f, 0.20f, 0.06f, 0.96f);
        xaiTimeoutText.text = UseEnglishUi
            ? $"Total time limit  {remainingSeconds}s"
            : $"총 시간 제한  {remainingSeconds}초";
        PositionXaiTimeoutPanel();
        xaiTimeoutPanel.SetActive(true);
        if (!wasVisible)
            LogExperimentEvent("ui_visibility_changed",
                "{\"element\":\"game_time_limit_timer\",\"visible\":true,\"remaining_seconds\":" + remainingSeconds + "}");
    }

    private void HideGameTimeLimitCountdown(bool logChange)
    {
        if (!gameTimeCountdownVisible)
            return;

        gameTimeCountdownVisible = false;
        bool timeoutMessageActive = xaiTimeoutMessageHideAt > Time.unscaledTime;
        if (xaiTimeoutPanel != null && !xaiTimeoutCountdownVisible && !timeoutMessageActive)
            xaiTimeoutPanel.SetActive(false);
        if (logChange)
            LogExperimentEvent("ui_visibility_changed", "{\"element\":\"game_time_limit_timer\",\"visible\":false}");
    }

    private void ShowXaiTimeoutMessage(string message)
    {
        EnsureXaiTimeoutPanel();
        if (xaiTimeoutPanel == null || xaiTimeoutText == null)
            return;

        xaiTimeoutCountdownVisible = false;
        xaiTimeoutMessageHideAt = Time.unscaledTime + 3.5f;
        Image panelImage = xaiTimeoutPanel.GetComponent<Image>();
        if (panelImage != null)
            panelImage.color = new Color(0.08f, 0.13f, 0.20f, 0.97f);
        xaiTimeoutText.text = message;
        PositionXaiTimeoutPanel();
        xaiTimeoutPanel.SetActive(true);
        LogExperimentEvent("ui_visibility_changed", "{\"element\":\"timeout_message\",\"visible\":true,\"message\":\"" + EscapeLogString(message) + "\"}");
    }

    private void UpdateXaiTimeoutNotification()
    {
        if (xaiTimeoutMessageHideAt <= 0f)
            return;

        if (Time.unscaledTime < xaiTimeoutMessageHideAt)
        {
            PositionXaiTimeoutPanel();
            if (xaiTimeoutPanel != null)
                xaiTimeoutPanel.SetActive(true);
            return;
        }

        xaiTimeoutMessageHideAt = -1f;
        if (xaiTimeoutPanel != null && !xaiTimeoutCountdownVisible && !gameTimeCountdownVisible)
        {
            xaiTimeoutPanel.SetActive(false);
            LogExperimentEvent("ui_visibility_changed", "{\"element\":\"timeout_message\",\"visible\":false}");
        }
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
            if (xaiLegendText == null)
                xaiLegendText = xaiLegendPanel.GetComponentInChildren<Text>(true);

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

        xaiLegendText = CreateXaiPanelText(xaiLegendPanel.transform, "Text", 18, FontStyle.Bold, TextAnchor.MiddleLeft);
        xaiLegendText.supportRichText = true;
        xaiLegendText.verticalOverflow = VerticalWrapMode.Overflow;
        xaiLegendText.lineSpacing = 0.85f;
        xaiLegendText.rectTransform.offsetMin = new Vector2(16f, 4f);
        xaiLegendText.rectTransform.offsetMax = new Vector2(-16f, -4f);
        UpdateXaiLegendText();

        PositionXaiLegendPanelLeftOfBoard();
        xaiLegendPanel.SetActive(false);
    }

    private void UpdateXaiLegendText()
    {
        if (xaiLegendText == null)
            return;

        string legend =
            "<b>" + Ui("화면 안내", "Screen Guide") + "</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiUserIntentColor)}>●</color></size> <b>{Ui("내가 선택한 수", "My Initial Choice")}</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiAiColor)}>●</color></size> <b>" +
            (explicitXaiDetailsVisible && confidenceValueVisible
                ? Ui("AI 추천 수 + 신뢰도 (%)", "AI Recommendation + Confidence (%)")
                : Ui("AI 추천 수", "AI recommendation")) +
            "</b>";

        if (ShouldShowXaiForceVisualization())
        {
            Color fieldColor = GetXaiLegendFieldColor();
            Color vectorColor = GetXaiLegendVectorColor();
            // Match the filled, translucent appearance of the field drawn on the board
            // while keeping the compact legend swatch readable against its dark panel.
            fieldColor.a = Mathf.Clamp(fieldColor.a * 2f, 0.18f, 0.36f);
            legend +=
                "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(fieldColor)}>●</color></size> <b>{Ui("힘 작용 범위", "Force active range")}</b>" +
                "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(vectorColor)}>→</color></size> <b>{Ui("힘 방향", "Force direction")}</b>";
        }

        xaiLegendText.text = legend;
    }

    private Color GetXaiLegendFieldColor()
    {
        if (IsXaiBlockForceMode())
            return xaiBlockFieldColor;

        if (IsXaiAttractForceMode())
            return xaiAttractFieldColor;

        return xaiGuideFieldColor;
    }

    private Color GetXaiLegendVectorColor()
    {
        if (IsXaiBlockForceMode())
            return xaiBlockVectorColor;

        if (IsXaiAttractForceMode())
            return xaiAttractVectorColor;

        return xaiGuideVectorColor;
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
            xaiWinRateText.text = "<b>" + Ui("현재 예상 승률", "Current expected win rate") + "</b>\n<size=34><b>" + FormatMarkerPercent(winRate) + "</b></size>";

        PositionXaiInfoUi();
        SetXaiInfoUiVisible(true);
    }

    private void SetXaiInfoUiVisible(bool visible)
    {
        bool previousVisible = xaiWinRatePanel != null && xaiWinRatePanel.activeSelf;
        if (xaiWinRatePanel != null)
            xaiWinRatePanel.SetActive(visible);

        if (xaiPanel != null)
            xaiPanel.SetActive(visible && ShouldShowExplicitXaiFeedback() && explicitXaiDetailsVisible);

        if (xaiLegendPanel != null)
            xaiLegendPanel.SetActive(visible);

        bool timeoutMessageActive = xaiTimeoutMessageHideAt > Time.unscaledTime;
        if (xaiTimeoutPanel != null && !xaiTimeoutCountdownVisible && !gameTimeCountdownVisible && !timeoutMessageActive)
            xaiTimeoutPanel.SetActive(false);

        if (previousVisible != visible)
            LogExperimentEvent("ui_visibility_changed",
                "{\"element\":\"xai_information_group\",\"visible\":" + (visible ? "true" : "false") +
                ",\"confidence_card\":" + (visible && explicitXaiDetailsVisible ? "true" : "false") + "}");
    }

    private void PositionXaiInfoUi()
    {
        PositionXaiWinRatePanelLeftOfBoard();
        PositionXaiPanelLeftOfBoard();
        PositionXaiLegendPanelLeftOfBoard();
        PositionXaiTimeoutPanel();
    }

    private void PositionXaiTimeoutPanel()
    {
        if (xaiTimeoutPanel == null || unityBoard == null || unityBoard.boardRect == null)
            return;

        RectTransform rect = xaiTimeoutPanel.GetComponent<RectTransform>();
        if (rect == null)
            return;

        RectTransform boardRect = unityBoard.boardRect;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(1f, 1f);

        RectTransform explanationRect = xaiPanel != null ? xaiPanel.GetComponent<RectTransform>() : null;
        float panelWidth = explanationRect != null ? explanationRect.rect.width : GetXaiSidebarWidth();
        rect.sizeDelta = new Vector2(Mathf.Max(220f, panelWidth), 68f);

        if (explanationRect != null)
        {
            // Keep the countdown in the left information column, immediately
            // below the explanation card, so it never covers the board.
            rect.anchoredPosition = explanationRect.anchoredPosition +
                                    new Vector2(0f, -explanationRect.rect.height - 12f);
        }
        else
        {
            rect.anchoredPosition = boardRect.anchoredPosition +
                                    new Vector2(-boardRect.rect.width * 0.5f - 24f,
                                                boardRect.rect.height * 0.5f - 216f);
        }
        xaiTimeoutPanel.transform.SetAsLastSibling();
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
        rect.sizeDelta = new Vector2(GetXaiSidebarWidth(), 250f);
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
        float panelHeight = ShouldShowXaiForceVisualization() ? 190f : 116f;
        rect.sizeDelta = new Vector2(GetXaiSidebarWidth(), panelHeight);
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
                ? Ui(
                    "AI 추천 수 설명을 불러오는 중입니다.",
                    "Loading the AI recommendation explanation.")
                : Ui(
                    "서버에서 현재 AI 추천 수에 맞는 xai_text를 받지 못했습니다.",
                    "The server did not return xai_text for the current AI recommendation.");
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
        preparedMoveIdentity = false;
        preparedMoveNo = 0;
        xaiConflictActive = false;
        xaiIntentReady = false;
        physicalConflictPhase = PhysicalConflictPhase.None;
        xaiTextShown = false;
        xaiTimeoutWarningShown = false;
        xaiTimeoutCountdownVisible = false;
        xaiUserIntentCell = new Vector2Int(-1, -1);
        xaiAiRecommendationEvaluation = null;
        xaiAiRecommendationEvaluationRequesting = false;
        xaiUserIntentEvaluation = null;
        xaiUserIntentEvaluationRequesting = false;
        xaiConflictStartedAt = 0f;
        xaiIntentSelectedAt = 0f;
        userIntentPreviewStartedAt = 0f;
        aiIntentMotionStartedAt = 0f;
        aiIntentMotionCompletedAt = 0f;
        aiIntentArrivalDetectedAt = -1f;
        aiIntentMotionTargetWorld = Vector3.zero;
        aiIntentBoardNormalWorld = Vector3.forward;
        xaiForcePeak = 0f;
        xaiCurrentSpringMagnitude = 0f;
        xaiCommandWorldNewtons = Vector3.zero;
        xaiEquivalentSpringAnchorWorld = Vector3.zero;
        attractiveForceSettled = false;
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
            DisableXaiFeedbackForce();
            ClearForceTestOutput();
            if (hapticPlugin != null)
                hapticPlugin.DisableSpring();
        }
    }

    private void LogSharedXaiDecision(int finalRow, int finalCol, string outcome)
    {
        float now = Time.unscaledTime;
        float deliberationMs = xaiIntentSelectedAt > 0f ? (now - xaiIntentSelectedAt) * 1000f : 0f;
        float aiIntentMotionMs = aiIntentMotionStartedAt > 0f && aiIntentMotionCompletedAt >= aiIntentMotionStartedAt
            ? (aiIntentMotionCompletedAt - aiIntentMotionStartedAt) * 1000f
            : 0f;
        float feedbackDecisionMs = xaiConflictStartedAt > 0f ? (now - xaiConflictStartedAt) * 1000f : 0f;
        GomokuApiClient.SuggestionResponse aiStats = GetAiRecommendationStats();
        float confidence = aiStats != null ? Normalize01(aiStats.top1_prob) : 0f;
        float aiWinRate = GetXaiWinRate(aiStats, true);
        float userIntentWinRate = GetXaiWinRate(xaiUserIntentEvaluation, false);
        string xaiText = GetMappedSharedXaiText();
        GomokuExperimentLogger.HapticMoveSummary hapticSummary = experimentLogger != null
            ? experimentLogger.GetHapticMoveSummary(experimentGameNo, experimentMoveNo)
            : default(GomokuExperimentLogger.HapticMoveSummary);
        bool isConflict = !SameCell(xaiUserIntentCell, xaiAiCell);
        bool finalMatchesAi = finalRow == xaiAiCell.y && finalCol == xaiAiCell.x;
        bool initialMoveRetained =
            finalRow == xaiUserIntentCell.y && finalCol == xaiUserIntentCell.x;
        bool switchedToAi = isConflict && finalMatchesAi;
        bool alternativeChoice = isConflict && !finalMatchesAi && !initialMoveRetained;
        bool timedOut = string.Equals(outcome, "timeout_original_intent", StringComparison.Ordinal);
        string finalInputChannel = timedOut
            ? "timeout_forced_original_intent"
            : ResolveTouchInputType(lastClassifiedTouchSource);
        string conflictOutcome = !isConflict
            ? "no_conflict"
            : switchedToAi
                ? "ai_adoption"
                : initialMoveRetained ? "self_retention" : "alternative_choice";

        string log =
            "{\"move_event_id\":\"" + EscapeLogString(currentMoveEventId) +
            "\",\"trial_id\":\"" + EscapeLogString(currentMoveTrialId) +
            "\",\"turn\":" + xaiTurn +
            ",\"ai_recommend\":{\"row\":" + xaiAiCell.y + ",\"col\":" + xaiAiCell.x + "}" +
            ",\"user_intent\":{\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x + "}" +
            ",\"user_final\":{\"row\":" + finalRow + ",\"col\":" + finalCol + "}" +
            ",\"outcome\":\"" + EscapeLogString(outcome) + "\"" +
            ",\"raw_outcome_label\":\"" + EscapeLogString(outcome) + "\"" +
            ",\"is_conflict\":" + (isConflict ? "true" : "false") +
            ",\"ai_recommendation_followed\":" + (finalMatchesAi ? "true" : "false") +
            ",\"ai_recommendation_accepted\":" + (switchedToAi ? "true" : "false") +
            ",\"initial_move_retained\":" + (initialMoveRetained ? "true" : "false") +
            ",\"alternative_choice\":" + (alternativeChoice ? "true" : "false") +
            ",\"conflict_outcome\":\"" + conflictOutcome + "\"" +
            ",\"timed_out\":" + (timedOut ? "true" : "false") +
            ",\"sf_denominator_contribution\":" + (isConflict && !timedOut ? "1" : "0") +
            ",\"sf_numerator_contribution\":" + (switchedToAi && !timedOut ? "1" : "0") +
            ",\"confidence\":" + confidence.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"win_rate\":" + aiWinRate.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"ai_win_rate\":" + aiWinRate.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"user_intent_win_rate\":" + userIntentWinRate.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"deliberation_time_ms\":" + Mathf.RoundToInt(deliberationMs) +
            ",\"ai_intent_motion_ms\":" + Mathf.RoundToInt(aiIntentMotionMs) +
            ",\"feedback_decision_ms\":" + Mathf.RoundToInt(feedbackDecisionMs) +
            ",\"decision_time_ms\":" + Mathf.RoundToInt(feedbackDecisionMs) +
            ",\"final_input_channel\":\"" + EscapeLogString(finalInputChannel) + "\"" +
            ",\"final_touch_classification_method\":\"" + EscapeLogString(lastTouchClassificationMethod) + "\"" +
            ",\"final_touch_classification_reliable\":" + (lastTouchClassificationReliable ? "true" : "false") +
            ",\"override_force_peak\":" + xaiForcePeak.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"force_summary_available\":" + (hapticSummary.hasSamples ? "true" : "false") +
            ",\"force_sample_count\":" + hapticSummary.sampleCount +
            ",\"force_impulse_Ns\":" + hapticSummary.forceImpulseNs.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"actual_force_impulse_Ns\":" + hapticSummary.actualForceImpulseNs.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"force_max_N\":" + hapticSummary.maxForceN.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"force_mean_N\":" + hapticSummary.meanForceN.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"actual_force_mean_N\":" + hapticSummary.actualMeanForceN.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"force_dwell_time_ms\":" + hapticSummary.dwellTimeMs.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"force_direction_reversal_count\":" + hapticSummary.directionReversalCount +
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
        return BoardUvToWorld(new Vector2(u, v));
    }

    private Vector3 CellToWorldPosition(Vector2 cell)
    {
        if (unityBoard == null)
            return Vector3.zero;

        float scale = Mathf.Max(1f, unityBoard.boardSize - 1f);
        float u = Mathf.Clamp01(cell.x / scale);
        float v = Mathf.Clamp01(cell.y / scale);
        return BoardUvToWorld(new Vector2(u, v));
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

    private void PlaceRemoteControlMove()
    {
        if (!remoteControlActive || unityBoard == null)
            return;

        int row = assistTargetCell.y;
        int col = assistTargetCell.x;
        ClearAssistMove();
        waitingForOpponentAi = true;
        LogHumanMoveEvent("RemoteControl", row, col, "remote_control");
        LogPreMoveBoardSnapshot(row, col, "RemoteControl");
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
        nextAssistSuggestionRetryAt = 0f;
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
        if (newGameRestartPending || newGameReadyCoroutineRunning)
            return false;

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
            case KeyCode.E:
                return keyboard.eKey.wasPressedThisFrame;
            case KeyCode.X:
                return keyboard.xKey.wasPressedThisFrame;
            case KeyCode.M:
                return keyboard.mKey.wasPressedThisFrame;
            case KeyCode.V:
                return keyboard.vKey.wasPressedThisFrame;
            case KeyCode.C:
                return keyboard.cKey.wasPressedThisFrame;
            case KeyCode.H:
                return keyboard.hKey.wasPressedThisFrame;
            case KeyCode.Z:
                return keyboard.zKey.wasPressedThisFrame;
            case KeyCode.F11:
                return keyboard.f11Key.wasPressedThisFrame;
            case KeyCode.F5:
                return keyboard.f5Key.wasPressedThisFrame;
            case KeyCode.F6:
                return keyboard.f6Key.wasPressedThisFrame;
            case KeyCode.F9:
                return keyboard.f9Key.wasPressedThisFrame;
            case KeyCode.F10:
                return keyboard.f10Key.wasPressedThisFrame;
            case KeyCode.LeftArrow:
                return keyboard.leftArrowKey.wasPressedThisFrame;
            case KeyCode.RightArrow:
                return keyboard.rightArrowKey.wasPressedThisFrame;
            case KeyCode.UpArrow:
                return keyboard.upArrowKey.wasPressedThisFrame;
            case KeyCode.DownArrow:
                return keyboard.downArrowKey.wasPressedThisFrame;
            case KeyCode.Return:
                return keyboard.enterKey.wasPressedThisFrame ||
                    keyboard.numpadEnterKey.wasPressedThisFrame;
            case KeyCode.Escape:
                return keyboard.escapeKey.wasPressedThisFrame;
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

    private string GetCalibrationStorageKey()
    {
        return enableTipOffsetCorrection
            ? calibrationPrefsKey + TipCorrectedBoardCalibrationSuffix
            : calibrationPrefsKey;
    }

    private string GetCenterValidationPrefsPrefix(string storageKey)
    {
        return storageKey + CenterValidationPrefsSuffix;
    }

    private void DeleteCenterValidationPrefs(string storageKey)
    {
        string prefix = GetCenterValidationPrefsPrefix(storageKey);
        PlayerPrefs.DeleteKey(prefix + ".valid");
        PlayerPrefs.DeleteKey(prefix + ".measured.x");
        PlayerPrefs.DeleteKey(prefix + ".measured.y");
        PlayerPrefs.DeleteKey(prefix + ".measured.z");
        PlayerPrefs.DeleteKey(prefix + ".predicted.x");
        PlayerPrefs.DeleteKey(prefix + ".predicted.y");
        PlayerPrefs.DeleteKey(prefix + ".predicted.z");
        PlayerPrefs.DeleteKey(prefix + ".errorMm");
    }

    private void SaveCenterValidationPrefs(string storageKey)
    {
        string prefix = GetCenterValidationPrefsPrefix(storageKey);
        PlayerPrefs.SetInt(prefix + ".valid", centerValidationComplete ? 1 : 0);
        PlayerPrefs.SetFloat(prefix + ".measured.x", centerValidationMeasuredWorld.x);
        PlayerPrefs.SetFloat(prefix + ".measured.y", centerValidationMeasuredWorld.y);
        PlayerPrefs.SetFloat(prefix + ".measured.z", centerValidationMeasuredWorld.z);
        PlayerPrefs.SetFloat(prefix + ".predicted.x", centerValidationPredictedWorld.x);
        PlayerPrefs.SetFloat(prefix + ".predicted.y", centerValidationPredictedWorld.y);
        PlayerPrefs.SetFloat(prefix + ".predicted.z", centerValidationPredictedWorld.z);
        PlayerPrefs.SetFloat(prefix + ".errorMm", centerValidationErrorMm);
    }

    private bool TryLoadCenterValidationPrefs(string storageKey)
    {
        string prefix = GetCenterValidationPrefsPrefix(storageKey);
        if (PlayerPrefs.GetInt(prefix + ".valid", 0) != 1 ||
            !PlayerPrefs.HasKey(prefix + ".measured.x") ||
            !PlayerPrefs.HasKey(prefix + ".measured.y") ||
            !PlayerPrefs.HasKey(prefix + ".measured.z"))
        {
            return false;
        }

        centerValidationMeasuredWorld = new Vector3(
            PlayerPrefs.GetFloat(prefix + ".measured.x"),
            PlayerPrefs.GetFloat(prefix + ".measured.y"),
            PlayerPrefs.GetFloat(prefix + ".measured.z"));
        centerValidationPredictedWorld =
            PlayerPrefs.HasKey(prefix + ".predicted.x") &&
            PlayerPrefs.HasKey(prefix + ".predicted.y") &&
            PlayerPrefs.HasKey(prefix + ".predicted.z")
                ? new Vector3(
                    PlayerPrefs.GetFloat(prefix + ".predicted.x"),
                    PlayerPrefs.GetFloat(prefix + ".predicted.y"),
                    PlayerPrefs.GetFloat(prefix + ".predicted.z"))
                : BoardUvToWorld(new Vector2(0.5f, 0.5f));
        centerValidationErrorMm = PlayerPrefs.HasKey(prefix + ".errorMm")
            ? PlayerPrefs.GetFloat(prefix + ".errorMm")
            : Vector3.Distance(centerValidationMeasuredWorld, centerValidationPredictedWorld) * 1000f;
        centerValidationComplete = true;
        return true;
    }

    private string GetJointTipOffsetPrefsPrefix(string storageKey)
    {
        return storageKey + JointTipOffsetPrefsSuffix;
    }

    private string GetPiecewiseGridPrefsPrefix(string storageKey)
    {
        return storageKey + PiecewiseGridPrefsSuffix;
    }

    private void DeletePiecewiseGridPrefs(string storageKey)
    {
        string prefix = GetPiecewiseGridPrefsPrefix(storageKey);
        PlayerPrefs.DeleteKey(prefix + ".valid");
        for (int i = 0; i < PiecewiseGridPointCount; i++)
        {
            PlayerPrefs.DeleteKey(prefix + $".uv{i}.x");
            PlayerPrefs.DeleteKey(prefix + $".uv{i}.y");
            PlayerPrefs.DeleteKey(prefix + $".world{i}.x");
            PlayerPrefs.DeleteKey(prefix + $".world{i}.y");
            PlayerPrefs.DeleteKey(prefix + $".world{i}.z");
        }
    }

    private void SavePiecewiseGridPrefs(string storageKey)
    {
        if (!boardCalibrationUsesPiecewiseGrid)
        {
            DeletePiecewiseGridPrefs(storageKey);
            return;
        }

        string prefix = GetPiecewiseGridPrefsPrefix(storageKey);
        for (int i = 0; i < PiecewiseGridPointCount; i++)
        {
            PlayerPrefs.SetFloat(
                prefix + $".uv{i}.x",
                boardPiecewiseGridTouchUvs[i].x);
            PlayerPrefs.SetFloat(
                prefix + $".uv{i}.y",
                boardPiecewiseGridTouchUvs[i].y);
            PlayerPrefs.SetFloat(
                prefix + $".world{i}.x",
                boardPiecewiseGridWorld[i].x);
            PlayerPrefs.SetFloat(
                prefix + $".world{i}.y",
                boardPiecewiseGridWorld[i].y);
            PlayerPrefs.SetFloat(
                prefix + $".world{i}.z",
                boardPiecewiseGridWorld[i].z);
        }
        PlayerPrefs.SetInt(prefix + ".valid", 1);
    }

    private bool TryLoadPiecewiseGridPrefs(string storageKey)
    {
        boardCalibrationUsesPiecewiseGrid = false;
        string prefix = GetPiecewiseGridPrefsPrefix(storageKey);
        if (PlayerPrefs.GetInt(prefix + ".valid", 0) != 1)
            return false;

        Vector2[] loadedUvs = new Vector2[PiecewiseGridPointCount];
        Vector3[] loadedWorld = new Vector3[PiecewiseGridPointCount];
        for (int i = 0; i < PiecewiseGridPointCount; i++)
        {
            string uvPrefix = prefix + $".uv{i}";
            string worldPrefix = prefix + $".world{i}";
            if (!PlayerPrefs.HasKey(uvPrefix + ".x") ||
                !PlayerPrefs.HasKey(uvPrefix + ".y") ||
                !PlayerPrefs.HasKey(worldPrefix + ".x") ||
                !PlayerPrefs.HasKey(worldPrefix + ".y") ||
                !PlayerPrefs.HasKey(worldPrefix + ".z"))
            {
                return false;
            }

            loadedUvs[i] = new Vector2(
                PlayerPrefs.GetFloat(uvPrefix + ".x"),
                PlayerPrefs.GetFloat(uvPrefix + ".y"));
            loadedWorld[i] = new Vector3(
                PlayerPrefs.GetFloat(worldPrefix + ".x"),
                PlayerPrefs.GetFloat(worldPrefix + ".y"),
                PlayerPrefs.GetFloat(worldPrefix + ".z"));
        }

        if (!PiecewiseBilinearGrid.IsValidSourceGrid(loadedUvs))
            return false;

        Array.Copy(
            loadedUvs,
            boardPiecewiseGridTouchUvs,
            PiecewiseGridPointCount);
        Array.Copy(
            loadedWorld,
            boardPiecewiseGridWorld,
            PiecewiseGridPointCount);
        boardCalibrationUsesPiecewiseGrid = true;
        return true;
    }

    private void DeleteJointTipOffsetPrefs(string storageKey)
    {
        string prefix = GetJointTipOffsetPrefsPrefix(storageKey);
        PlayerPrefs.DeleteKey(prefix + ".valid");
        PlayerPrefs.DeleteKey(prefix + ".x");
        PlayerPrefs.DeleteKey(prefix + ".y");
        PlayerPrefs.DeleteKey(prefix + ".z");
    }

    private void SaveJointTipOffsetPrefs(string storageKey)
    {
        if (!boardCalibrationUsesJointTipOffset)
        {
            DeleteJointTipOffsetPrefs(storageKey);
            return;
        }

        string prefix = GetJointTipOffsetPrefsPrefix(storageKey);
        PlayerPrefs.SetFloat(prefix + ".x", boardJointTipOffsetDeviceMm.x);
        PlayerPrefs.SetFloat(prefix + ".y", boardJointTipOffsetDeviceMm.y);
        PlayerPrefs.SetFloat(prefix + ".z", boardJointTipOffsetDeviceMm.z);
        PlayerPrefs.SetInt(prefix + ".valid", 1);
    }

    private bool TryLoadJointTipOffsetPrefs(string storageKey)
    {
        string prefix = GetJointTipOffsetPrefsPrefix(storageKey);
        if (PlayerPrefs.GetInt(prefix + ".valid", 0) != 1 ||
            !PlayerPrefs.HasKey(prefix + ".x") ||
            !PlayerPrefs.HasKey(prefix + ".y") ||
            !PlayerPrefs.HasKey(prefix + ".z"))
        {
            boardCalibrationUsesJointTipOffset = false;
            boardJointTipOffsetDeviceMm = Vector3.zero;
            return false;
        }

        boardJointTipOffsetDeviceMm = new Vector3(
            PlayerPrefs.GetFloat(prefix + ".x"),
            PlayerPrefs.GetFloat(prefix + ".y"),
            PlayerPrefs.GetFloat(prefix + ".z"));
        boardCalibrationUsesJointTipOffset = true;
        if (hapticPlugin != null)
            hapticPlugin.SetTipOffsetDeviceMm(boardJointTipOffsetDeviceMm, true);
        return true;
    }

    private bool TryLoadCalibration()
    {
        string storageKey = GetCalibrationStorageKey();
        if (!PlayerPrefs.HasKey(storageKey + ".valid"))
        {
            if (TryLoadLegacyCalibration())
                return true;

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

        bool loadedJointTipOffset = TryLoadJointTipOffsetPrefs(storageKey);
        boardCalibrationMethod = PlayerPrefs.GetString(
            storageKey + BoardCalibrationMethodPrefsSuffix,
            loadedJointTipOffset
                ? "screen_touch_joint_tip_offset"
                : "legacy_haptic_button_bilinear");
        bool loadedPiecewiseGrid = TryLoadPiecewiseGridPrefs(storageKey);
        string savedAtUtc = PlayerPrefs.GetString(storageKey + SharedCalibrationSavedAtSuffix, "unknown");
        if (TryLoadCenterValidationPrefs(storageKey))
        {
            calibrationIndex = CalibrationStepCount;
            loadedSavedCalibration = true;
            HideCalibrationCenterMarker();
            Debug.Log(
                "[Calibration] Loaded complete shared Exp1/Exp2 calibration. method=" +
                boardCalibrationMethod +
                ", piecewise_grid=" + loadedPiecewiseGrid +
                ", saved_at_utc=" + savedAtUtc);
        }
        else
        {
            calibrationIndex = CalibrationCornerCount;
            loadedSavedCalibration = false;
            ShowCalibrationCenterMarker();
            Debug.LogWarning("[Calibration] Loaded four legacy corners. Complete step 5/5 at center cell (6,6).");
        }
        return true;
    }

    private void SaveCalibration(bool writeHistory = true)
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
        PlayerPrefs.SetString(storageKey + SharedCalibrationSavedAtSuffix, DateTime.UtcNow.ToString("o"));
        PlayerPrefs.SetString(
            storageKey + BoardCalibrationMethodPrefsSuffix,
            boardCalibrationMethod);
        SaveCenterValidationPrefs(storageKey);
        SaveJointTipOffsetPrefs(storageKey);
        SavePiecewiseGridPrefs(storageKey);
        PlayerPrefs.Save();
        loadedSavedCalibration = true;
        Debug.Log("[Calibration] Saved latest shared Exp1/Exp2 board calibration.");

        if (writeHistory)
            SaveFullCalibrationProfile(false);
    }

    private string GetFullCalibrationProfileDirectory()
    {
        string logDirectory = string.IsNullOrWhiteSpace(experimentLogDirectory)
            ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data"
            : experimentLogDirectory;
        return Path.Combine(logDirectory, "CalibrationProfiles", string.IsNullOrWhiteSpace(experimentId) ? "Exp1" : experimentId);
    }

    private bool SaveFullCalibrationProfile(bool markPreferred)
    {
        if (!IsCalibrated)
        {
            if (markPreferred)
                Debug.LogWarning("[CalibrationProfile] F5 ignored: complete all five calibration steps first.");
            return false;
        }

        try
        {
            string directory = GetFullCalibrationProfileDirectory();
            Directory.CreateDirectory(directory);
            FullCalibrationProfile profile = new FullCalibrationProfile
            {
                timestampLocal = DateTimeOffset.Now.ToString("o"),
                experimentId = string.IsNullOrWhiteSpace(experimentId) ? "Exp1" : experimentId,
                tipOffsetEnabled = hapticPlugin != null && hapticPlugin.TipOffsetCorrectionEnabled,
                tipOffsetDeviceMm = hapticPlugin != null ? hapticPlugin.TipOffsetDeviceMm : Vector3.zero,
                boardCorners = (Vector3[])corners.Clone(),
                centerValidationCompleted = centerValidationComplete,
                centerValidationMeasuredWorld = centerValidationMeasuredWorld,
                centerValidationPredictedWorld = centerValidationPredictedWorld,
                centerValidationErrorMm = centerValidationErrorMm,
                boardCalibrationMethod = boardCalibrationMethod,
                piecewiseGridEnabled = boardCalibrationUsesPiecewiseGrid,
                piecewiseGridTouchUvs = boardCalibrationUsesPiecewiseGrid
                    ? (Vector2[])boardPiecewiseGridTouchUvs.Clone()
                    : Array.Empty<Vector2>(),
                piecewiseGridWorld = boardCalibrationUsesPiecewiseGrid
                    ? (Vector3[])boardPiecewiseGridWorld.Clone()
                    : Array.Empty<Vector3>()
            };

            string json = JsonUtility.ToJson(profile, true);
            string historyPath = Path.Combine(directory, "calibration_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json");
            File.WriteAllText(historyPath, json);
            if (markPreferred)
            {
                if (!SharedCalibrationProfileStore.SaveBest(
                        json,
                        out string bestPath))
                {
                    return false;
                }

                Debug.Log(
                    "[SharedCalibration][Exp1] F5 saved the current calibration " +
                    "as the shared Exp1/Exp2 best profile: " + bestPath);
            }
            else
            {
                Debug.Log(
                    "[CalibrationProfile][Exp1] Automatic history saved: " +
                    historyPath);
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError("[CalibrationProfile] Save failed: " + ex.Message);
            return false;
        }
    }

    private bool TryLoadPreferredCalibrationProfile(bool announceMissing)
    {
        if (!SharedCalibrationProfileStore.TryReadBest(
                out string json,
                out string path))
        {
            if (announceMissing)
            {
                Debug.LogWarning(
                    "[SharedCalibration][Exp1] F6 ignored: no shared best " +
                    "profile exists yet. Save one with F5 first.");
            }
            return false;
        }

        try
        {
            FullCalibrationProfile profile =
                JsonUtility.FromJson<FullCalibrationProfile>(json);
            if (profile == null || profile.boardCorners == null || profile.boardCorners.Length != 4)
                throw new InvalidDataException("The profile does not contain four board corners.");

            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = profile.boardCorners[i];
                if (!IsFiniteVector(corner))
                    throw new InvalidDataException("The profile contains a non-finite board corner.");

                corners[i] = corner;
                hasCorner[i] = true;
                CreateOrMoveMarker(i);
            }

            bool usePiecewiseGrid =
                profile.piecewiseGridEnabled &&
                profile.piecewiseGridTouchUvs != null &&
                profile.piecewiseGridTouchUvs.Length ==
                    PiecewiseGridPointCount &&
                profile.piecewiseGridWorld != null &&
                profile.piecewiseGridWorld.Length ==
                    PiecewiseGridPointCount &&
                PiecewiseBilinearGrid.IsValidSourceGrid(
                    profile.piecewiseGridTouchUvs);

            boardCalibrationUsesPiecewiseGrid = usePiecewiseGrid;
            if (usePiecewiseGrid)
            {
                Array.Copy(
                    profile.piecewiseGridTouchUvs,
                    boardPiecewiseGridTouchUvs,
                    PiecewiseGridPointCount);
                Array.Copy(
                    profile.piecewiseGridWorld,
                    boardPiecewiseGridWorld,
                    PiecewiseGridPointCount);
            }

            boardCalibrationMethod = string.IsNullOrWhiteSpace(
                profile.boardCalibrationMethod)
                ? usePiecewiseGrid
                    ? "shared_best_piecewise_bilinear"
                    : "shared_best_four_corner_bilinear"
                : profile.boardCalibrationMethod;

            boardCalibrationUsesJointTipOffset = false;
            boardJointTipOffsetDeviceMm = Vector3.zero;
            if (hapticPlugin != null)
                hapticPlugin.SetTipOffsetDeviceMm(profile.tipOffsetDeviceMm, profile.tipOffsetEnabled);

            centerValidationComplete = profile.centerValidationCompleted;
            centerValidationMeasuredWorld = profile.centerValidationMeasuredWorld;
            centerValidationPredictedWorld = profile.centerValidationPredictedWorld;
            centerValidationErrorMm = profile.centerValidationErrorMm;
            calibrationIndex = centerValidationComplete ? CalibrationStepCount : CalibrationCornerCount;
            loadedSavedCalibration = centerValidationComplete;
            if (centerValidationComplete)
            {
                HideCalibrationCenterMarker();
                SaveCalibration(false);
            }
            else
            {
                ShowCalibrationCenterMarker();
            }
            UpdateCurrentCellFromPosition(GetHapticTipWorldPosition());
            Debug.Log(centerValidationComplete
                ? "[SharedCalibration][Exp1] Loaded the shared best calibration from " +
                  path +
                  ", method=" + boardCalibrationMethod +
                  ", piecewise_grid=" + boardCalibrationUsesPiecewiseGrid + "."
                : "[SharedCalibration][Exp1] Loaded four corners; center cell " +
                  "(6,6) validation is still required.");
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError("[CalibrationProfile] Load failed: " + ex.Message);
            return false;
        }
    }

    private static bool IsFiniteVector(Vector3 value)
    {
        return !(float.IsNaN(value.x) || float.IsInfinity(value.x) ||
                 float.IsNaN(value.y) || float.IsInfinity(value.y) ||
                 float.IsNaN(value.z) || float.IsInfinity(value.z));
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

        boardCalibrationUsesJointTipOffset = false;
        boardJointTipOffsetDeviceMm = Vector3.zero;
        boardCalibrationUsesPiecewiseGrid = false;
        boardCalibrationMethod = "legacy_haptic_button_bilinear";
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

        calibrationIndex = CalibrationCornerCount;
        centerValidationComplete = false;
        loadedSavedCalibration = false;
        ShowCalibrationCenterMarker();
        Debug.Log("[Calibration] Loaded legacy four-corner calibration. Center cell (6,6) validation is required.");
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
                return "KATAGOMO API";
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

    private Vector3 BoardUvToWorld(Vector2 uv)
    {
        if (boardCalibrationUsesPiecewiseGrid &&
            PiecewiseBilinearGrid.TryCanonicalToWorld(
                boardPiecewiseGridWorld,
                uv,
                out Vector3 piecewiseWorld))
        {
            return piecewiseWorld;
        }

        return Bilinear(
            corners[(int)CalibrationCorner.BottomLeft],
            corners[(int)CalibrationCorner.BottomRight],
            corners[(int)CalibrationCorner.TopRight],
            corners[(int)CalibrationCorner.TopLeft],
            Mathf.Clamp01(uv.x),
            Mathf.Clamp01(uv.y));
    }

    private bool TryGetDisplayBoardCoordinatesMm(
        Vector3 worldPosition,
        out Vector3 displayCoordinatesMm,
        out Vector3 displayXAxis,
        out Vector3 displayYAxis,
        out Vector3 displayZAxis)
    {
        displayCoordinatesMm = Vector3.zero;
        displayXAxis = Vector3.zero;
        displayYAxis = Vector3.zero;
        displayZAxis = Vector3.zero;
        if (!IsCalibrated || unityBoard == null)
            return false;

        Vector3 center = BoardUvToWorld(new Vector2(0.5f, 0.5f));
        Vector3 leftCenter = BoardUvToWorld(new Vector2(0f, 0.5f));
        Vector3 rightCenter = BoardUvToWorld(new Vector2(1f, 0.5f));
        Vector3 bottomCenter = BoardUvToWorld(new Vector2(0.5f, 0f));
        Vector3 topCenter = BoardUvToWorld(new Vector2(0.5f, 1f));

        Vector3 horizontal = rightCenter - leftCenter;
        Vector3 vertical = topCenter - bottomCenter;
        if (horizontal.sqrMagnitude <= 0.00000001f ||
            vertical.sqrMagnitude <= 0.00000001f)
        {
            return false;
        }

        displayXAxis = horizontal.normalized;
        vertical -= displayXAxis *
            Vector3.Dot(vertical, displayXAxis);
        if (vertical.sqrMagnitude <= 0.00000001f)
            return false;

        displayYAxis = vertical.normalized;
        displayZAxis =
            Vector3.Cross(displayXAxis, displayYAxis).normalized;
        Vector3 tipSide = GetHapticTipWorldPosition() - center;
        if (Vector3.Dot(tipSide, displayZAxis) < 0f)
            displayZAxis = -displayZAxis;

        Vector3 offset = worldPosition - center;
        displayCoordinatesMm = new Vector3(
            Vector3.Dot(offset, displayXAxis),
            Vector3.Dot(offset, displayYAxis),
            Vector3.Dot(offset, displayZAxis)) * 1000f;
        return true;
    }

    private Vector2 StylusPositionToBoardUV(Vector3 stylusPosition)
    {
        if (boardCalibrationUsesPiecewiseGrid &&
            PiecewiseBilinearGrid.TryWorldToCanonical(
                boardPiecewiseGridWorld,
                stylusPosition,
                out Vector2 piecewiseUv))
        {
            return piecewiseUv;
        }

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

    private void DrawManualBoardCalibrationPanel()
    {
        bool show =
            manualBoardCalibrationActive ||
            Time.unscaledTime < manualCalibrationStatusUntil;
        if (!show)
            return;

        GUIStyle boxStyle = new GUIStyle(GUI.skin.box);
        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 18,
            fontStyle = FontStyle.Bold,
            wordWrap = true
        };
        titleStyle.normal.textColor = Color.white;
        GUIStyle bodyStyle = new GUIStyle(titleStyle)
        {
            fontSize = 15,
            fontStyle = FontStyle.Normal
        };

        Rect box = new Rect(
            Screen.width - 490f,
            202f,
            470f,
            manualBoardCalibrationActive ? 210f : 128f);
        Color previousColor = GUI.color;
        GUI.color = new Color(0.06f, 0.065f, 0.075f, 0.96f);
        GUI.Box(box, GUIContent.none, boxStyle);
        GUI.color = previousColor;
        GUILayout.BeginArea(
            new Rect(
                box.x + 15f,
                box.y + 10f,
                box.width - 30f,
                box.height - 20f));
        GUILayout.Label(
            "MANUAL BOARD CALIBRATION — XY",
            titleStyle);

        if (manualBoardCalibrationActive)
        {
            GUILayout.Label(
                Ui("화면 커서 이동: X ", "Screen cursor offset: X ") +
                $"{manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm   " +
                $"Y {manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm",
                bodyStyle);
            GUILayout.Label(
                Ui(
                    "← → ↑ ↓ : 화살표 방향으로 매핑 이동 (기본 1 mm)",
                    "← → ↑ ↓ : move mapping with arrow keys (default 1 mm)"),
                bodyStyle);
            GUILayout.Label(
                Ui(
                    "Shift+화살표: 0.1 mm   Ctrl+화살표: 5 mm",
                    "Shift+arrows: 0.1 mm   Ctrl+arrows: 5 mm"),
                bodyStyle);
            GUILayout.Label(
                Ui(
                    "Enter 또는 F10: 저장   Esc: 원래 calibration으로 복원",
                    "Enter or F10: save   Esc: restore previous calibration"),
                bodyStyle);
        }
        else
        {
            GUILayout.Label(
                manualCalibrationStatusMessage,
                bodyStyle);
        }

        GUILayout.EndArea();
    }

    private void OnGUI()
    {
        DrawManualBoardCalibrationPanel();

        if (!showDebugUI)
            return;

        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.fontSize = 22;
        style.normal.textColor = Color.white;

        string nextCorner = GetNextCalibrationStepLabel();
        string text =
            "[Phantom Virtual Touch Gomoku]\n" +
            $"Stylus: {(stylusTip != null ? "YES" : "NO")}\n" +
            $"Board: {(unityBoard != null ? "YES" : "NO")}\n" +
            $"Next calibration point: {nextCorner}\n" +
            $"Calibrated: {(IsCalibrated ? "YES" : "NO")}\n";

        if (IsCalibrated)
        {
            text += $"UV: {currentUV}\n";
            text += $"Cell: col={currentCell.x}, row={currentCell.y}\n";
            text += "Modes: 0 practice, 1 manual, 2 none, 3 repulsive, 4 attractive, F11 force test. E toggles XAI text/confidence. F10 adjusts board XY.\n";
        }
        else
        {
            text += HasAllCalibrationCorners
                ? "Touch the translucent center marker at cell (6,6) to validate.\n"
                : "Touch corners: bottom-left, bottom-right, top-right, top-left.\n";
        }

        GUI.Label(new Rect(30, 30, 760, 260), text, style);
    }
}
