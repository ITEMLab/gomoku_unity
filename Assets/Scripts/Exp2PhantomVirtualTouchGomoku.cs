using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
        public Vector3 forceWorldNewtons;
        public float magnitude;
        public float referenceMagnitude;
        public Vector2 fieldCenterCell;
        public float fieldRadiusCells;
        public Color fieldColor;
        public Color vectorColor;
        public Vector2 vectorStartCell;
        public Vector2 vectorEndCell;
        public bool mixedVisualization;
        public Vector2 attractiveFieldCenterCell;
        public float attractiveFieldRadiusCells;
        public Vector2 repulsiveFieldCenterCell;
        public float repulsiveFieldRadiusCells;
        public Vector3 attractiveForceWorldNewtons;
        public Vector3 repulsiveForceWorldNewtons;
        public Vector2 attractiveVectorCellDirection;
        public Vector2 repulsiveVectorCellDirection;
    }

    public enum XaiHapticFeedbackMode
    {
        Attractive = 0,
        Repulsive = 1,
        Mixed = 2
    }

    private enum PhysicalConflictPhase
    {
        None = 0,
        UserIntentShown = 1,
        ExpressingAiIntent = 2,
        FeedbackActive = 3
    }

    private enum RemoteMotionStage
    {
        None = 0,
        Lift = 1,
        HoverTravel = 2,
        Descend = 3,
        Retract = 4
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
    public KeyCode hapticSharedControlModeKey = KeyCode.Alpha3;
    public KeyCode attractiveFeedbackKey = KeyCode.A;
    public KeyCode repulsiveFeedbackKey = KeyCode.R;
    public KeyCode mixedFeedbackKey = KeyCode.M;
    public KeyCode virtualTouchKey = KeyCode.T;
    public KeyCode shadowToggleKey = KeyCode.S;
    public KeyCode resetCalibrationKey = KeyCode.C;
    public KeyCode newGameKey = KeyCode.N;
    [Tooltip("Toggle the live tip/gimbal coordinate overlay used to inspect Remote Control motion.")]
    public KeyCode coordinateOverlayKey = KeyCode.V;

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
    public TipOffsetCalibrationRuntime tipCalibrationRuntime;

    [Header("Post Calibration (8 Points + Held-out Center)")]
    public bool enablePostCalibrationCorrection = true;
    public Color postCalibrationCorrectionMarkerColor = new Color(1f, 0.72f, 0.05f, 0.72f);
    public Color postCalibrationValidationMarkerColor = new Color(0.15f, 1f, 0.45f, 0.72f);
    public float postCalibrationMarkerSize = 76f;
    [Range(0.5f, 10f)] public float postCalibrationMaximumTrainingScatterMm = 3f;
    [Range(0.5f, 15f)] public float postCalibrationMaximumCenterErrorMm = 5f;
    [Range(1f, 30f)] public float postCalibrationMaximumCorrectionMm = 15f;
    [Range(0f, 3f)] public float postCalibrationMinimumCenterImprovementMm = 0.25f;

    [Header("Manual Board XY Calibration (F10)")]
    public Color manualCalibrationOverlayColor = new Color(0.45f, 0.45f, 0.45f, 0.24f);
    public float manualCalibrationNormalStepMm = 1f;
    public float manualCalibrationFineStepMm = 0.1f;
    public float manualCalibrationCoarseStepMm = 5f;

    [Header("Experiment Logging")]
    public bool experimentLoggingEnabled = true;
    public bool promptExperimentSessionOnStart = true;
    public GomokuExperimentLogger experimentLogger;
    public string experimentParticipantId = "000";
    public int experimentSessionNo = 1;
    public string experimentId = "Exp2";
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

    [Header("Controlled Scenarios (Exp2)")]
    public bool enableControlledScenarios = true;
    public string controlledScenarioConfigFile = "Exp2ControlledScenarios.json";
    [Range(3f, 5f)] public float controlledScenarioOrientationSeconds = 3f;
    public bool controlledScenarioAutoAdvanceOnNoConflict = true;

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
    [Tooltip("Delay before re-requesting an AI suggestion after a non-retryable API error. 429 computation-busy responses are retried inside GomokuApiClient first.")]
    [Range(0.25f, 5f)] public float aiSuggestionRetrySeconds = 1f;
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
    public float remoteAnchorSpeed = 0.30f;
    [Tooltip("Distance before the target over which Remote anchor motion smoothly decelerates.")]
    public float remoteBrakeDistance = 0.04f;
    public float remoteMinSpringMultiplier = 0.9f;
    [Tooltip("Fraction of the configured speed used at the beginning and end of each visible Remote motion stage.")]
    [Range(0.05f, 0.8f)] public float remoteMinAnchorSpeedMultiplier = 0.2f;
    [Tooltip("Seconds used to smoothly accelerate from the minimum speed to the configured stage speed.")]
    [Range(0.05f, 0.6f)] public float remoteEaseInSeconds = 0.2f;
    public float remoteLeadDistance = 0.012f;
    public float remoteLeadStopDistance = 0.008f;
    [Tooltip("Mode 2/3 only: real tip-to-board-surface target distance at which AI-intent position control releases the spring. This is measured to the visible cell, not the through-surface spring anchor.")]
    [Range(0.001f, 0.02f)] public float sharedAiIntentDeadZone = 0.002f;
    [Tooltip("Mode 2/3 only: extra distance required before a released AI-intent spring can engage again.")]
    [Range(0.001f, 0.02f)] public float sharedAiIntentDeadZoneHysteresis = 0.003f;
    [Tooltip("Mode 2/3 only: distance at which AI-intent position control reaches its full configured spring magnitude.")]
    [Range(0.01f, 0.10f)] public float sharedAiIntentFullForceDistance = 0.04f;
    [Tooltip("Remote-only height above the calibrated display while idle or traveling toward the AI position.")]
    [Range(0.05f, 0.08f)] public float remoteHoverHeight = 0.05f;
    [Tooltip("Nominal display-normal height used before the bounded physical-contact search. Remote Control now targets the 0 mm display plane.")]
    [Range(0f, 0.01f)] public float remoteDecisionHoverHeight = 0f;
    [Tooltip("Keeps the free Remote stylus above the display while it is waiting, so it does not obstruct the board.")]
    public bool remoteIdleHoverEnabled = true;
    [Tooltip("Low spring magnitude used only to maintain the Remote idle-hover position.")]
    [Range(0.001f, 0.035f)] public float remoteIdleHoverSpringMagnitude = 0.008f;
    [Tooltip("Anchor speed used when lifting the Remote stylus into its idle-hover position.")]
    [Range(0.005f, 0.3f)] public float remoteIdleHoverSpeed = 0.20f;
    [Tooltip("Slower anchor speed used while lowering the Remote stylus from travel height to decision height.")]
    [Range(0.005f, 0.40f)] public float remoteDescentSpeed = 0.20f;
    [Tooltip("Longer final approach distance used only for smooth Remote descent deceleration.")]
    [Range(0.01f, 0.10f)] public float remoteDescentBrakeDistance = 0.02f;
    [Tooltip("Fraction of descent speed used immediately before the above-display target.")]
    [Range(0.02f, 0.5f)] public float remoteDescentMinSpeedMultiplier = 0.30f;
    [Tooltip("Seconds used to smoothly accelerate the Remote descent.")]
    [Range(0.05f, 0.8f)] public float remoteDescentEaseInSeconds = 0.15f;
    [Tooltip("Reduced spring stiffness used during the final descent to prevent contact chatter.")]
    [Range(0.001f, 0.035f)] public float remoteDescentSpringMagnitude = 0.02f;
    [Tooltip("Legacy surface-hold spring value retained for scene compatibility.")]
    [Range(0.001f, 0.035f)] public float remoteDecisionHoldSpringMagnitude = 0.0095f;
    [Tooltip("Extra board-normal anchor offset that compensates gravity while maintaining the unheld 50 mm idle height.")]
    [Range(0f, 0.04f)] public float remoteIdleAnchorCompensation = 0.02f;
    [Tooltip("Small gravity compensation used while traveling at the calibrated 50 mm mid-air height.")]
    [Range(0f, 0.03f)] public float remoteTravelAnchorCompensation = 0.006f;
    [Tooltip("Board-normal feed-forward compensation while descending. This offsets the free stylus' measured gravity sag before the slower closed-loop trim begins.")]
    [Range(0f, 0.03f)] public float remoteDecisionDescentAnchorCompensation = 0.015f;
    [Tooltip("Legacy surface-hold compensation. Final decisions are now made after returning to 50 mm.")]
    [Range(0f, 0.01f)] public float remoteDecisionHoldAnchorCompensation = 0f;
    [Tooltip("Maximum planar error of the real stylus tip for calibrated mid-air arrival.")]
    [Range(0.002f, 0.02f)] public float remoteMidAirPlanarTolerance = 0.010f;
    [Tooltip("Stricter XY tolerance required before the 50 mm hover path may descend at the AI-recommended cell.")]
    [Range(0.001f, 0.01f)] public float remoteHoverTravelPlanarTolerance = 0.003f;
    [Tooltip("Closed-loop integral gain that shifts the spring anchor to remove physical stylus XY offset at the AI hover cell.")]
    [Range(0.1f, 3f)] public float remotePlanarCorrectionGain = 1.2f;
    [Tooltip("Maximum extra XY spring-anchor offset used by closed-loop Remote positioning.")]
    [Range(0f, 0.03f)] public float remoteMaxPlanarAnchorCorrection = 0.02f;
    [Tooltip("Closed-loop integral gain that shifts the spring anchor along the display normal while returning to the physical 50 mm viewing height.")]
    [Range(0.1f, 3f)] public float remoteNormalCorrectionGain = 1.2f;
    [Tooltip("Maximum extra board-normal spring-anchor offset used to remove residual height error after physical screen contact.")]
    [Range(0f, 0.05f)] public float remoteMaxNormalAnchorCorrection = 0.03f;
    [Tooltip("Maximum height error of the real stylus tip for calibrated mid-air arrival.")]
    [Range(0.002f, 0.015f)] public float remoteMidAirHeightTolerance = 0.006f;
    [Tooltip("Anchor speed used to retract continuously from the above-display pose to the 50 mm viewing height.")]
    [Range(0.005f, 0.40f)] public float remoteReturnToIdleSpeed = 0.20f;
    [Tooltip("Distance used to advance between lift, hover travel, and descent stages.")]
    [Range(0.001f, 0.012f)] public float remoteStageArrivalDistance = 0.004f;
    [Tooltip("Required stable time at the Remote decision-hover height before AI physical expression is considered complete.")]
    [Range(0.05f, 1f)] public float remoteLandingStableSeconds = 0.25f;
    [Tooltip("Duration for which the Remote stylus remains at the above-display AI position. Touches are ignored throughout this dwell.")]
    [Range(0.25f, 3f)] public float remoteSurfaceDwellSeconds = 0.5f;
    [Tooltip("Continue toward the display until real screen contact is confirmed at the AI cell.")]
    public bool remoteRequirePhysicalSurfaceContact = true;
    [Tooltip("Speed of the bounded board-normal contact search below the calibrated 0 mm plane.")]
    [Range(0.002f, 0.40f)] public float remoteSurfaceSearchSpeed = 0.20f;
    [Tooltip("Maximum board-normal contact-search depth. This compensates residual board/tip calibration offsets; it is not treated as the 0 mm display height.")]
    [Range(0.005f, 0.05f)] public float remoteSurfaceSearchMaxDepth = 0.035f;
    [Tooltip("How long screen contact at the AI cell must remain active before the configured surface dwell begins.")]
    [Range(0.02f, 0.2f)] public float remoteSurfaceContactStableSeconds = 0.05f;
    [Tooltip("Maximum wait after the bounded surface search reaches its limit without touch input. The stylus retracts to 50 mm instead of remaining locked indefinitely.")]
    [Range(1f, 10f)] public float remoteSurfaceContactFailsafeSeconds = 5f;
    [Tooltip("Board-normal tolerance used when detecting arrival at the Remote decision-hover height.")]
    [Range(0.001f, 0.008f)] public float remoteLandingDistance = 0.003f;
    [Tooltip("Maximum duration for the complete Remote lift, hover travel, and descent path.")]
    [Range(5f, 30f)] public float remoteStagedMaxMoveSeconds = 20f;
    [Tooltip("Direct-motion press depth used only by the held-stylus conditions. Remote Control uses 50 mm travel, 0 mm contact, then 50 mm viewing height.")]
    [Range(0f, 0.015f)] public float remoteSurfacePressDepth = 0.006f;
    public float remotePlaceDistance = 0.006f;
    public float remoteAnchorArrivalDistance = 0.002f;
    public float remoteStableSeconds = 0.65f;
    public float remoteMaxMoveSeconds = 8.0f;
    public bool lockRemoteStylusVisualRotation = true;
    public Vector3 remoteStylusEulerAngles = new Vector3(0f, 0f, 0f);

    [Header("Physical Conflict Sequence")]
    [Tooltip("Seconds to show only the user's intended move before revealing and physically expressing the AI intent.")]
    [Range(0f, 2f)] public float userIntentPreviewSeconds = 0.6f;
    [Tooltip("Brief dwell at the AI-intent position before position control is released and the final-decision phase begins.")]
    [Range(0f, 1f)] public float physicalConflictAiIntentDwellSeconds = 0.2f;
    [Tooltip("Board-normal clearance retained in held-stylus modes while physically expressing the AI position. Remote Control keeps its separate contact-and-retract path.")]
    [Range(0.001f, 0.02f)] public float physicalConflictTargetClearance = 0.005f;
    [Tooltip("Scales only board-normal anchor motion during held-stylus AI-position expression. Planar motion remains at full speed.")]
    [Range(0f, 1f)] public float physicalConflictNormalMotionScale = 0.25f;
    [Tooltip("Actual stylus-tip planar distance from the AI cell that counts as arrival. Expressed in board cells so it remains stable across display calibration scales.")]
    [Range(0.1f, 0.75f)] public float physicalConflictArrivalToleranceCells = 0.35f;
    [Tooltip("Maximum board-normal distance from the calibrated display surface that counts as arrival.")]
    [Range(0.005f, 0.03f)] public float physicalConflictArrivalNormalTolerance = 0.015f;

    [Header("Shared XAI Mode")]
    [Tooltip("A/R/M-selectable haptic field used by every Exp2 physical-interaction mode. Modes without held-stylus feedback retain the selection for the next applicable feedback phase.")]
    public XaiHapticFeedbackMode xaiHapticFeedbackMode = XaiHapticFeedbackMode.Attractive;
    [Tooltip("Virtual spring stiffness used to convert the retained force-field profile into Newtons.")]
    [Min(0.1f)] public float xaiFeedbackSpringStiffnessNewtonsPerMeter = 50f;
    [Tooltip("Maximum magnitude of the combined Attractive + Repulsive guidance vector. Board-contact force is handled separately by Haptics Direct.")]
    [Range(0.25f, 3.3f)] public float xaiFeedbackMaxTotalForceNewtons = 3.0f;
    [Tooltip("Minimum non-zero combined guidance force that is treated as reliably perceptible.")]
    [Range(0f, 1f)] public float xaiFeedbackMinForceNewtons = 0.25f;
    [Tooltip("Direction/magnitude smoothing time for the A/R/M guidance output.")]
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
    [Tooltip("Attractive active radius in board cells.")]
    public float xaiAttractRangeCells = 8.0f;
    public float xaiAttractCaptureCells = 8.0f;
    public float xaiAttractNonlinearGain = 1f;
    public float xaiAttractStopCells = 0.04f;
    public float xaiAttractAnchorLeadCells = 0.85f;
    public float xaiAttractStabilityCells = 0.18f;
    [Tooltip("Attractive force is fully disabled inside this target-centered radius to prevent direction-flip oscillation.")]
    [Range(0.05f, 1f)] public float xaiAttractDeadZoneCells = 0.25f;
    [Tooltip("After entering the dead zone, the tip must move this much farther before Attractive force is enabled again.")]
    [Range(0f, 1f)] public float xaiAttractHysteresisCells = 0.15f;
    public float xaiForceVectorThickness = 12f;
    [Tooltip("Maximum on-screen length of the Mixed resultant arrow. Its length scales linearly from 0 to the configured maximum total force.")]
    [Range(0.5f, 5f)] public float xaiMixedResultantMaxLengthCells = 2.5f;
    [Tooltip("Developer-only component arrows. The participant view shows only the final command-force vector.")]
    public bool showMixedForceComponentVectors = false;
    public Color xaiBlockFieldColor = new Color(1f, 0.12f, 0.08f, 0.18f);
    public Color xaiBlockVectorColor = new Color(1f, 0.08f, 0.04f, 0.9f);
    public Color xaiAttractFieldColor = new Color(0.1f, 0.8f, 1f, 0.08f);
    public Color xaiAttractVectorColor = new Color(0.1f, 0.8f, 1f, 0.9f);
    public Color xaiMixedResultantVectorColor = new Color(1f, 0.9f, 0.18f, 1f);
    public Color xaiGuideFieldColor = new Color(0.1f, 0.5f, 1f, 0.12f);
    public Color xaiGuideVectorColor = new Color(0.1f, 0.5f, 1f, 0.78f);
    [Tooltip("Seconds allowed for the final decision after the AI physical expression has completed.")]
    public float xaiConflictTimeoutSeconds = 30f;
    [Tooltip("Show the countdown only during the final N seconds before conflict timeout.")]
    public float xaiTimeoutWarningSeconds = 10f;
    public GameObject xaiWinRatePanel;
    public Text xaiWinRateText;
    public GameObject xaiPanel;
    public Text xaiPanelText;
    public GameObject xaiLegendPanel;
    public GameObject xaiTimeoutPanel;
    public Text xaiTimeoutText;

    private readonly Vector3[] corners = new Vector3[4];
    private readonly bool[] hasCorner = new bool[4];
    private readonly GameObject[] markers = new GameObject[4];
    private readonly Color[] markerColors = { Color.red, Color.green, Color.yellow, Color.blue };
    private const int CalibrationCornerCount = 4;
    private const int CalibrationStepCount = 5;
    private const int CalibrationCenterCell = 6;
    private const string CenterValidationPrefsSuffix = ".centerValidationV1";
    private const KeyCode ModeGuideToggleKey = KeyCode.H;
    private const int PressSampleCapacity = 64;
    private readonly Vector3[] pressSamplePositions = new Vector3[PressSampleCapacity];
    private readonly float[] pressSampleTimes = new float[PressSampleCapacity];

    private int calibrationIndex;
    private bool centerValidationComplete;
    private Vector3 centerValidationMeasuredWorld;
    private Vector3 centerValidationPredictedWorld;
    private float centerValidationErrorMm;
    private GameObject calibrationCenterMarker;
    private const int PostCalibrationCorrectionPointCount = 8;
    private readonly Vector3[] postCalibrationExpectedWorld = new Vector3[PostCalibrationCorrectionPointCount];
    private readonly Vector3[] postCalibrationMeasuredWorld = new Vector3[PostCalibrationCorrectionPointCount];
    private readonly Vector3[] postCalibrationOriginalCorners = new Vector3[CalibrationCornerCount];
    private bool postCalibrationActive;
    private bool postCalibrationAwaitingCenter;
    private int postCalibrationPointIndex;
    private Vector3 postCalibrationCandidateCorrectionWorld;
    private float postCalibrationTrainingRmsBeforeMm;
    private float postCalibrationTrainingRmsAfterMm;
    private float postCalibrationTrainingMaxAfterMm;
    private GameObject postCalibrationTargetMarker;
    private string postCalibrationStatusMessage = string.Empty;
    private float postCalibrationStatusUntil;
    private BoardPostCalibrationResult lastPostCalibrationResult;
    private readonly Vector3[] manualCalibrationOriginalCorners = new Vector3[CalibrationCornerCount];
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
    private bool coordinateOverlayVisible;
    private Vector3 coordinateOverlayReferenceTipDeviceMm;
    private Vector3 coordinateOverlayReferenceGimbalDeviceMm;
    private Vector3 coordinateOverlayReferenceTipWorld;
    private Vector3 coordinateOverlayReferenceGimbalWorld;
    private Vector3 coordinateOverlayReferenceTipDisplayMm;
    private Vector3 coordinateOverlayReferenceGimbalDisplayMm;
    private float coordinateOverlayReferenceClearanceMm;
    private int inputMode;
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
    private Vector3 remoteSpringTargetWorld;
    private Vector3 remoteBoardNormalWorld = Vector3.forward;
    private bool remoteBoardNormalLocked;
    private bool remotePhysicalSurfaceOffsetValid;
    private float remotePhysicalSurfaceNormalOffset;
    private RemoteMotionStage remoteMotionStage;
    private float remoteMotionStageStartedAt;
    private float remoteStageStartSpringMagnitude;
    private float remoteLastAppliedSpringMagnitude;
    private bool sharedAiIntentSpringSettled;
    private Vector3 remoteLiftTargetWorld;
    private Vector3 remoteHoverTargetWorld;
    private Vector3 remotePlanarAnchorCorrectionWorld;
    private float remoteNormalAnchorCorrection;
    private bool remoteIdleHoverActive;
    private Vector3 remoteIdleHoverTargetWorld;
    private bool remoteViewingHoldFirm;
    private bool remoteDecisionHoverActive;
    private bool remoteFinalDecisionHoverActive;
    private Vector3 remoteDecisionHoverTargetWorld;
    private bool remoteReturnToIdleActive;
    private bool remoteMotionTimeoutLogged;
    private bool remoteAbsoluteTimeoutLogged;
    private bool remoteIdleArrivalLogged;
    private bool remoteSurfaceSearchStarted;
    private bool remoteSurfaceSearchLimitLogged;
    private bool remoteSurfaceContactObserved;
    private bool remoteSurfaceContactPhysicallyConfirmed;
    private bool remoteSurfaceFallbackRetract;
    private float remoteSurfaceSearchDepth;
    private float remoteSurfaceContactTimer;
    private float remoteSurfaceSearchLimitReachedAt;
    private Vector3 remoteSurfaceHoldTipWorld;
    private Vector3 remoteSurfaceHoldAnchorWorld;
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
    private float controlledExplanationRetryAt;
    private int controlledExplanationRetryCount;
    private bool xaiForceVisualizationVisible = true;
    private bool xaiMoveMarkersVisibleInHapticOnly;
    private float xaiConflictStartedAt;
    private float xaiIntentSelectedAt;
    private float userIntentPreviewStartedAt;
    private float aiIntentMotionStartedAt;
    private float aiIntentMotionCompletedAt;
    private float aiIntentArrivalDetectedAt = -1f;
    private bool aiIntentArrivalLogged;
    private bool xaiTimeoutWarningShown;
    private bool xaiTimeoutCountdownVisible;
    private float xaiTimeoutMessageHideAt = -1f;
    private string sharedDecisionInputChannel = "unknown";
    private float xaiForcePeak;
    private float xaiCurrentSpringMagnitude;
    private Vector3 xaiCommandWorldNewtons;
    private Vector3 xaiEquivalentSpringAnchorWorld;
    private bool xaiAttractiveSettled;
    private int xaiTurn = 1;
    private GameObject xaiAiMarker;
    private GameObject xaiUserIntentMarker;
    private GameObject xaiForceFieldMarker;
    private GameObject xaiForceVectorMarker;
    private GameObject xaiMixedAttractiveFieldMarker;
    private GameObject xaiMixedRepulsiveFieldMarker;
    private GameObject xaiMixedAttractiveVectorMarker;
    private GameObject xaiMixedRepulsiveVectorMarker;
    private GameObject xaiForceValueLabel;
    private GomokuExperimentSessionPrompt experimentSessionPrompt;
    private bool experimentSessionInitialized;
    private int experimentGameNo = 1;
    private int experimentMoveNo;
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
    private Exp2ControlledScenarioRegistry controlledScenarioRegistry;
    private readonly List<Exp2ControlledScenario> controlledScenarioPool = new List<Exp2ControlledScenario>();
    private Exp2ControlledScenario activeControlledScenario;
    private bool controlledScenarioActive;
    private int controlledScenarioPoolIndex = -1;
    private int activeControlledWarmupIndex;
    private int activeControlledConflictTurnIndex;
    private int controlledScenarioConflictCount;
    private float controlledScenarioOrientationStartedAt;
    private float controlledScenarioReadyAt;
    private bool controlledScenarioOrientationBlockLogged;
    private float controlledScenarioMaximumTargetDeviationMm;

    private bool HasAllCalibrationCorners => hasCorner[0] && hasCorner[1] && hasCorner[2] && hasCorner[3];
    private bool IsCalibrated => HasAllCalibrationCorners && centerValidationComplete;
    private bool IsTipOffsetCalibrationCollecting =>
        tipCalibrationRuntime != null && tipCalibrationRuntime.IsCalibrationCollecting;
    private bool IsAnyDeveloperCalibrationActive =>
        IsTipOffsetCalibrationCollecting || postCalibrationActive || manualBoardCalibrationActive;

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
        public string formatVersion = "2.0";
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
        SetModeGuideVisible(false);
        DisableXaiFeedbackForce();
        CancelManualBoardCalibration(false, "Manual XY calibration stopped because Exp2 was disabled.");
        CancelPostCalibration(false, "Post calibration stopped because Exp2 was disabled.");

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
        LoadControlledScenarioRegistry();
        StartCoroutine(CheckAiServerLoop());
        UpdateStatusText();
    }

    private void Update()
    {
        FlushPendingTipCalibrationEvent();
        ProcessTipOffsetCalibrationShortcuts();

        if (experimentSessionPrompt != null)
            return;

        if (unityBoard == null)
            return;

        if (stylusTip != null)
            RecordPressPositionSample();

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

        if (postCalibrationActive)
        {
            UpdateStatusText();
            return;
        }

        if (WasKeyPressed(ModeGuideToggleKey))
            ToggleModeGuidePanel();

        if (ProcessControlledScenarioHotkeys())
        {
            UpdateStatusText();
            return;
        }

        UpdateXaiTimeoutNotification();
        if (xaiConflictActive && UpdateSharedXaiConflictTimeout())
        {
            UpdateStatusText();
            return;
        }

        ProcessScreenBoardInput();

        if (WasKeyPressed(baselineModeKey))
            SetInputMode(0);

        if (WasKeyPressed(remoteModeKey))
            SetInputMode(1);

        if (WasKeyPressed(asymmetricBimanualModeKey))
            SetInputMode(2);

        if (WasKeyPressed(hapticSharedControlModeKey))
            SetInputMode(3);

        if (WasKeyPressed(attractiveFeedbackKey))
            SetXaiHapticFeedbackMode(XaiHapticFeedbackMode.Attractive);

        bool repulsiveFeedbackPressed = WasKeyPressed(repulsiveFeedbackKey);
        if (repulsiveFeedbackPressed)
            SetXaiHapticFeedbackMode(XaiHapticFeedbackMode.Repulsive);

        if (WasKeyPressed(mixedFeedbackKey))
            SetXaiHapticFeedbackMode(XaiHapticFeedbackMode.Mixed);

        // R remains reserved for Repulsive feedback. Calibration reset is C.
        bool resetKeyConflictsWithRepulsive = resetCalibrationKey == repulsiveFeedbackKey;
        if (!resetKeyConflictsWithRepulsive && WasKeyPressed(resetCalibrationKey))
            ResetCalibration();

        if (WasKeyPressed(newGameKey))
        {
            if (controlledScenarioActive)
                ExitControlledScenarioMode();
            else
                OnNewGameClicked();
        }

        if (WasKeyPressed(shadowToggleKey))
            TriggerToggleStylusShadow();

        if (WasKeyPressed(virtualTouchKey))
            TriggerToggleStylusLowerButtonTouch();

        if (WasKeyPressed(coordinateOverlayKey))
            ToggleCoordinateOverlay();

        if (stylusTip == null)
        {
            if (controlledScenarioActive && inputMode == 0)
                UpdateSharedXaiMode();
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
        UpdateRemoteIdleHover();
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
        {
            Debug.LogWarning("[TipCalibration][Exp2] HapticPlugin is not assigned; F9/F10 are unavailable.");
            return;
        }

        if (!enableTipOffsetCorrection)
        {
            hapticPlugin.SetTipOffsetDeviceMm(Vector3.zero, false);
            Debug.LogWarning("[TipCalibration][Exp2] Tip offset correction is disabled; F9/F10 are unavailable.");
            return;
        }

        // Exp2 reserves these developer shortcuts unconditionally. This also
        // migrates scenes that retained the old serialized F7/F8 enum values.
        tipCalibrationKey = KeyCode.F9;
        tipResidualCheckKey = KeyCode.F10;

        if (tipCalibrationRuntime == null)
            tipCalibrationRuntime = hapticPlugin.GetComponent<TipOffsetCalibrationRuntime>();

        if (tipCalibrationRuntime == null)
            tipCalibrationRuntime = hapticPlugin.gameObject.AddComponent<TipOffsetCalibrationRuntime>();

        tipCalibrationRuntime.CalibrationFinished -= OnTipCalibrationFinished;
        tipCalibrationRuntime.CalibrationFinished += OnTipCalibrationFinished;
        tipCalibrationRuntime.Configure(hapticPlugin, tipCalibrationKey, tipResidualCheckKey);
        // Route Exp2 shortcuts through this controller's proven input path.
        // Leaving the runtime listener enabled would process one key twice.
        tipCalibrationRuntime.SetKeyboardShortcutInputEnabled(false);
        Debug.Log("[TipCalibration][Exp2] F9 tip calibration and F10 manual board XY correction shortcuts are ready.");
    }

    private void ProcessTipOffsetCalibrationShortcuts()
    {
        if (WasKeyPressed(KeyCode.F9))
        {
            if (manualBoardCalibrationActive)
                CancelManualBoardCalibration(true, "Manual XY calibration cancelled because F9 tip calibration was started.");
            if (postCalibrationActive)
                CancelPostCalibration(true, "Post calibration cancelled because F9 tip calibration was started.");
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
        if (experimentSessionPrompt != null)
        {
            SetManualCalibrationStatus("실험 세션 입력창을 먼저 완료하세요.", 7f);
            return;
        }

        if (!IsCalibrated || unityBoard == null || stylusTip == null)
        {
            SetManualCalibrationStatus("먼저 5점 보드 calibration을 완료하세요.", 7f);
            Debug.LogWarning("[ManualCalibration][Exp2] Five-point board calibration and a stylus are required.");
            return;
        }

        if (IsTipOffsetCalibrationCollecting)
        {
            SetManualCalibrationStatus("F9 팁 calibration을 먼저 종료하세요.", 7f);
            return;
        }

        if (postCalibrationActive)
            CancelPostCalibration(true, "Eight-point post calibration was cancelled before manual XY adjustment.");

        for (int i = 0; i < CalibrationCornerCount; i++)
            manualCalibrationOriginalCorners[i] = corners[i];
        manualOriginalCenterMeasuredWorld = centerValidationMeasuredWorld;
        manualOriginalCenterPredictedWorld = centerValidationPredictedWorld;
        manualOriginalCenterErrorMm = centerValidationErrorMm;

        Vector3 center = Bilinear(corners[0], corners[1], corners[2], corners[3], 0.5f, 0.5f);
        TryGetDisplayBoardCoordinatesMm(
            center,
            out _,
            out manualCalibrationXAxisWorld,
            out manualCalibrationYAxisWorld,
            out _);
        if (manualCalibrationXAxisWorld.sqrMagnitude < 0.5f || manualCalibrationYAxisWorld.sqrMagnitude < 0.5f)
        {
            SetManualCalibrationStatus("보드 X/Y 축을 계산할 수 없습니다. 5점 calibration을 다시 확인하세요.", 8f);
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
        SetManualCalibrationStatus("수동 XY 보정 중", float.PositiveInfinity);
        Debug.LogWarning("[ManualCalibration][Exp2] F10 manual XY calibration started. Arrows move the mapped stylus cursor; Enter/F10 saves and Esc restores.");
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
            CancelManualBoardCalibration(true, "수동 XY 보정을 취소하고 기존 calibration으로 복원했습니다.");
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

        // Moving the calibrated board frame in the opposite world direction
        // makes the mapped on-screen stylus cursor move with the arrow key.
        Vector3 boardFrameDeltaWorld =
            -manualCalibrationXAxisWorld * (cursorDeltaMm.x / 1000f) -
            manualCalibrationYAxisWorld * (cursorDeltaMm.y / 1000f);
        for (int i = 0; i < CalibrationCornerCount; i++)
        {
            corners[i] += boardFrameDeltaWorld;
            CreateOrMoveMarker(i);
        }

        manualCalibrationCursorOffsetMm += cursorDeltaMm;
        centerValidationPredictedWorld = Bilinear(corners[0], corners[1], corners[2], corners[3], 0.5f, 0.5f);
        centerValidationErrorMm = Vector3.Distance(centerValidationMeasuredWorld, centerValidationPredictedWorld) * 1000f;
        Debug.Log($"[ManualCalibration][Exp2] Cursor offset X={manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm, Y={manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm; step={stepMm:0.0} mm.");
    }

    private float GetManualCalibrationStepMm()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)
                return Mathf.Max(0.01f, manualCalibrationCoarseStepMm);
            if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
                return Mathf.Max(0.01f, manualCalibrationFineStepMm);
        }
#else
        if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            return Mathf.Max(0.01f, manualCalibrationCoarseStepMm);
        if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
            return Mathf.Max(0.01f, manualCalibrationFineStepMm);
#endif
        return Mathf.Max(0.01f, manualCalibrationNormalStepMm);
    }

    private void SaveManualBoardCalibration()
    {
        if (!manualBoardCalibrationActive)
            return;

        manualBoardCalibrationActive = false;
        HideManualCalibrationOverlay();
        centerValidationPredictedWorld = Bilinear(corners[0], corners[1], corners[2], corners[3], 0.5f, 0.5f);
        centerValidationErrorMm = Vector3.Distance(centerValidationMeasuredWorld, centerValidationPredictedWorld) * 1000f;
        SaveCalibration();
        LogExperimentEvent(
            "MANUAL_XY_CALIBRATION",
            "{\"saved\":true,\"cursor_offset_x_mm\":" + manualCalibrationCursorOffsetMm.x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"cursor_offset_y_mm\":" + manualCalibrationCursorOffsetMm.y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        SetManualCalibrationStatus(
            $"저장 완료: 화면 커서 X {manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm, Y {manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm",
            12f);
        Debug.LogWarning($"[ManualCalibration][Exp2] Saved cursor offset X={manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm, Y={manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm.");
        UpdateStatusText();
    }

    private void CancelManualBoardCalibration(bool showStatus, string reason)
    {
        if (!manualBoardCalibrationActive && manualCalibrationOverlay == null)
            return;

        for (int i = 0; i < CalibrationCornerCount; i++)
        {
            corners[i] = manualCalibrationOriginalCorners[i];
            CreateOrMoveMarker(i);
        }
        centerValidationMeasuredWorld = manualOriginalCenterMeasuredWorld;
        centerValidationPredictedWorld = manualOriginalCenterPredictedWorld;
        centerValidationErrorMm = manualOriginalCenterErrorMm;
        manualBoardCalibrationActive = false;
        HideManualCalibrationOverlay();
        if (showStatus)
            SetManualCalibrationStatus(reason, 10f);
        else
        {
            manualCalibrationStatusMessage = string.Empty;
            manualCalibrationStatusUntil = 0f;
        }
        Debug.LogWarning("[ManualCalibration][Exp2] " + reason);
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
            manualCalibrationOverlay.transform.SetParent(unityBoard.boardRect, false);
        }

        RectTransform rect = manualCalibrationOverlay.GetComponent<RectTransform>();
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

    private void SetManualCalibrationStatus(string message, float durationSeconds)
    {
        manualCalibrationStatusMessage = message ?? string.Empty;
        manualCalibrationStatusUntil = float.IsPositiveInfinity(durationSeconds)
            ? float.PositiveInfinity
            : Time.unscaledTime + Mathf.Max(0f, durationSeconds);
    }

    private void TogglePostCalibration()
    {
        if (postCalibrationActive)
        {
            CancelPostCalibration(true, "Post calibration cancelled with F10. Existing calibration was preserved.");
            return;
        }

        BeginPostCalibration();
    }

    private void BeginPostCalibration()
    {
        if (!enablePostCalibrationCorrection)
        {
            SetPostCalibrationStatus("F10 post calibration is disabled in the Exp2 inspector.", 7f);
            Debug.LogWarning("[PostCalibration][Exp2] Post calibration is disabled.");
            return;
        }

        if (experimentSessionPrompt != null)
        {
            SetPostCalibrationStatus("Complete the experiment session prompt before post calibration.", 7f);
            Debug.LogWarning("[PostCalibration][Exp2] Complete the experiment session prompt before pressing F10.");
            return;
        }

        if (!IsCalibrated || unityBoard == null || stylusTip == null)
        {
            SetPostCalibrationStatus("Complete the five-point board calibration before pressing F10.", 7f);
            Debug.LogWarning("[PostCalibration][Exp2] Five-point board calibration and a stylus are required.");
            return;
        }

        if (hapticPlugin == null || !hapticPlugin.TipOffsetCorrectionEnabled)
        {
            SetPostCalibrationStatus("A valid F9 tip calibration is required before F10 post correction.", 7f);
            Debug.LogWarning("[PostCalibration][Exp2] F9 tip calibration has not been solved.");
            return;
        }

        if (IsTipOffsetCalibrationCollecting)
        {
            SetPostCalibrationStatus("Finish F9 tip calibration before starting F10 post correction.", 7f);
            return;
        }

        for (int i = 0; i < CalibrationCornerCount; i++)
            postCalibrationOriginalCorners[i] = corners[i];
        Array.Clear(postCalibrationExpectedWorld, 0, postCalibrationExpectedWorld.Length);
        Array.Clear(postCalibrationMeasuredWorld, 0, postCalibrationMeasuredWorld.Length);

        postCalibrationActive = true;
        postCalibrationAwaitingCenter = false;
        postCalibrationPointIndex = 0;
        postCalibrationCandidateCorrectionWorld = Vector3.zero;
        postCalibrationTrainingRmsBeforeMm = 0f;
        postCalibrationTrainingRmsAfterMm = 0f;
        postCalibrationTrainingMaxAfterMm = 0f;
        calibrationHapticButtonArmed = true;
        ClearAssistMove();
        DisableXaiFeedbackForce();
        UpdateStylusShadow(false);
        ShowPostCalibrationTarget();
        SetPostCalibrationStatus("8-point correction started. Touch the highlighted point and press a haptic button.", float.PositiveInfinity);
        Debug.LogWarning("[PostCalibration][Exp2] F10 started eight correction points followed by a held-out center validation. Game touches are locked.");
    }

    private void CapturePostCalibrationPoint(string buttonLabel)
    {
        if (!postCalibrationActive)
            return;

        if (!calibrationHapticButtonArmed)
        {
            Debug.LogWarning($"[PostCalibration][Exp2] {buttonLabel} ignored until the previous press is released.");
            return;
        }

        calibrationHapticButtonArmed = false;
        Vector3 measuredWorld = GetBoardCalibrationCapturePosition();

        if (!postCalibrationAwaitingCenter)
        {
            int index = Mathf.Clamp(postCalibrationPointIndex, 0, PostCalibrationCorrectionPointCount - 1);
            Vector2Int cell = GetPostCalibrationCorrectionCell(index);
            postCalibrationExpectedWorld[index] = GetPostCalibrationExpectedWorld(cell, postCalibrationOriginalCorners);
            postCalibrationMeasuredWorld[index] = measuredWorld;
            float pointErrorMm = Vector3.Distance(postCalibrationMeasuredWorld[index], postCalibrationExpectedWorld[index]) * 1000f;
            Debug.LogWarning($"[PostCalibration][Exp2] Correction point {index + 1}/{PostCalibrationCorrectionPointCount} cell ({cell.x},{cell.y}) captured; residual={pointErrorMm:0.00} mm.");

            postCalibrationPointIndex++;
            if (postCalibrationPointIndex >= PostCalibrationCorrectionPointCount)
            {
                ComputePostCalibrationCandidate();
                postCalibrationAwaitingCenter = true;
                ShowPostCalibrationTarget();
                SetPostCalibrationStatus(
                    $"8 points complete. Candidate {postCalibrationCandidateCorrectionWorld.magnitude * 1000f:0.00} mm; touch the held-out center and press a haptic button.",
                    float.PositiveInfinity);
            }
            else
            {
                ShowPostCalibrationTarget();
                SetPostCalibrationStatus(
                    $"Captured {postCalibrationPointIndex}/{PostCalibrationCorrectionPointCount}. Touch the next highlighted point.",
                    float.PositiveInfinity);
            }
            return;
        }

        FinishPostCalibration(measuredWorld);
    }

    private void ComputePostCalibrationCandidate()
    {
        Vector3 correction = Vector3.zero;
        double beforeSquared = 0.0;
        for (int i = 0; i < PostCalibrationCorrectionPointCount; i++)
        {
            Vector3 residual = postCalibrationMeasuredWorld[i] - postCalibrationExpectedWorld[i];
            correction += residual;
            beforeSquared += residual.sqrMagnitude;
        }

        correction /= PostCalibrationCorrectionPointCount;
        double afterSquared = 0.0;
        float maximumAfterMm = 0f;
        for (int i = 0; i < PostCalibrationCorrectionPointCount; i++)
        {
            Vector3 residualAfter = postCalibrationMeasuredWorld[i] - (postCalibrationExpectedWorld[i] + correction);
            float residualAfterMm = residualAfter.magnitude * 1000f;
            afterSquared += residualAfter.sqrMagnitude;
            maximumAfterMm = Mathf.Max(maximumAfterMm, residualAfterMm);
        }

        postCalibrationCandidateCorrectionWorld = correction;
        postCalibrationTrainingRmsBeforeMm = (float)Math.Sqrt(beforeSquared / PostCalibrationCorrectionPointCount) * 1000f;
        postCalibrationTrainingRmsAfterMm = (float)Math.Sqrt(afterSquared / PostCalibrationCorrectionPointCount) * 1000f;
        postCalibrationTrainingMaxAfterMm = maximumAfterMm;
    }

    private void FinishPostCalibration(Vector3 centerMeasuredWorld)
    {
        Vector2Int centerCell = GetPostCalibrationCenterCell();
        Vector3 centerExpectedBeforeWorld = GetPostCalibrationExpectedWorld(centerCell, postCalibrationOriginalCorners);
        TryGetDisplayBoardCoordinatesMm(
            centerExpectedBeforeWorld,
            out _,
            out Vector3 displayXAxis,
            out Vector3 displayYAxis,
            out Vector3 displayZAxis);

        BoardPostCalibrationResult result = BoardPostCalibrationCorrection.Evaluate(
            postCalibrationExpectedWorld,
            postCalibrationMeasuredWorld,
            centerExpectedBeforeWorld,
            centerMeasuredWorld,
            displayXAxis,
            displayYAxis,
            displayZAxis,
            postCalibrationMaximumTrainingScatterMm,
            postCalibrationMaximumCenterErrorMm,
            postCalibrationMaximumCorrectionMm,
            postCalibrationMinimumCenterImprovementMm);

        lastPostCalibrationResult = result;
        if (result.applied)
        {
            for (int i = 0; i < CalibrationCornerCount; i++)
            {
                corners[i] = postCalibrationOriginalCorners[i] + result.correctionWorld;
                CreateOrMoveMarker(i);
            }

            centerValidationMeasuredWorld = centerMeasuredWorld;
            centerValidationPredictedWorld = centerExpectedBeforeWorld + result.correctionWorld;
            centerValidationErrorMm = result.centerErrorAfterMm;
            centerValidationComplete = true;
            SaveCalibration();
        }
        else
        {
            // The candidate was never committed. Explicitly restore the snapshot
            // so future changes cannot accidentally turn a failed check into a write.
            for (int i = 0; i < CalibrationCornerCount; i++)
                corners[i] = postCalibrationOriginalCorners[i];
        }

        SavePostCalibrationReport(result);
        LogExperimentEvent("POST_CALIBRATION", JsonUtility.ToJson(result));
        postCalibrationActive = false;
        postCalibrationAwaitingCenter = false;
        HidePostCalibrationTargetMarker();
        calibrationHapticButtonArmed = true;
        SetPostCalibrationStatus(result.decision, 15f);

        if (result.applied)
            Debug.LogWarning("[PostCalibration][Exp2] " + result.decision + " Board targets and haptic anchors now use the corrected mapping.");
        else
            Debug.LogWarning("[PostCalibration][Exp2] " + result.decision + " Existing calibration was automatically preserved.");

        UpdateStatusText();
    }

    private void CancelPostCalibration(bool showStatus, string reason)
    {
        if (!postCalibrationActive && postCalibrationTargetMarker == null)
            return;

        postCalibrationActive = false;
        postCalibrationAwaitingCenter = false;
        postCalibrationPointIndex = 0;
        calibrationHapticButtonArmed = true;
        HidePostCalibrationTargetMarker();
        if (showStatus)
            SetPostCalibrationStatus(reason, 8f);
        else
        {
            postCalibrationStatusMessage = string.Empty;
            postCalibrationStatusUntil = 0f;
        }
        Debug.LogWarning("[PostCalibration][Exp2] " + reason);
    }

    private Vector2Int GetPostCalibrationCorrectionCell(int index)
    {
        int maximum = Mathf.Max(1, unityBoard != null ? unityBoard.boardSize - 1 : 12);
        int quarter = Mathf.Clamp(Mathf.RoundToInt(maximum * 0.25f), 1, maximum - 1);
        int middle = Mathf.RoundToInt(maximum * 0.5f);
        int threeQuarter = Mathf.Clamp(Mathf.RoundToInt(maximum * 0.75f), 1, maximum - 1);
        switch (Mathf.Clamp(index, 0, PostCalibrationCorrectionPointCount - 1))
        {
            case 0: return new Vector2Int(middle, 0);
            case 1: return new Vector2Int(maximum, middle);
            case 2: return new Vector2Int(middle, maximum);
            case 3: return new Vector2Int(0, middle);
            case 4: return new Vector2Int(quarter, quarter);
            case 5: return new Vector2Int(threeQuarter, quarter);
            case 6: return new Vector2Int(threeQuarter, threeQuarter);
            default: return new Vector2Int(quarter, threeQuarter);
        }
    }

    private Vector2Int GetPostCalibrationCenterCell()
    {
        int maximum = Mathf.Max(1, unityBoard != null ? unityBoard.boardSize - 1 : 12);
        int middle = Mathf.RoundToInt(maximum * 0.5f);
        return new Vector2Int(middle, middle);
    }

    private Vector3 GetPostCalibrationExpectedWorld(Vector2Int cell, Vector3[] sourceCorners)
    {
        float denominator = Mathf.Max(1f, unityBoard != null ? unityBoard.boardSize - 1f : 12f);
        float u = Mathf.Clamp01(cell.x / denominator);
        float v = Mathf.Clamp01(cell.y / denominator);
        return Bilinear(sourceCorners[0], sourceCorners[1], sourceCorners[2], sourceCorners[3], u, v);
    }

    private void ShowPostCalibrationTarget()
    {
        if (!postCalibrationActive || unityBoard == null)
            return;

        Vector2Int cell = postCalibrationAwaitingCenter
            ? GetPostCalibrationCenterCell()
            : GetPostCalibrationCorrectionCell(postCalibrationPointIndex);
        string label = postCalibrationAwaitingCenter
            ? $"VERIFY\n{cell.x},{cell.y}"
            : $"POST {postCalibrationPointIndex + 1}/8\n{cell.x},{cell.y}";
        Color color = postCalibrationAwaitingCenter
            ? postCalibrationValidationMarkerColor
            : postCalibrationCorrectionMarkerColor;

        CreateOrUpdateXaiMarker(
            ref postCalibrationTargetMarker,
            "PostCalibrationTarget",
            cell.y,
            cell.x,
            color,
            Mathf.Max(28f, postCalibrationMarkerSize),
            label);
        if (postCalibrationTargetMarker != null)
        {
            postCalibrationTargetMarker.transform.SetAsLastSibling();
            foreach (Graphic graphic in postCalibrationTargetMarker.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;
        }
    }

    private void HidePostCalibrationTargetMarker()
    {
        if (postCalibrationTargetMarker != null)
            Destroy(postCalibrationTargetMarker);
        postCalibrationTargetMarker = null;
    }

    private void SetPostCalibrationStatus(string message, float durationSeconds)
    {
        postCalibrationStatusMessage = message ?? string.Empty;
        postCalibrationStatusUntil = float.IsPositiveInfinity(durationSeconds)
            ? float.PositiveInfinity
            : Time.unscaledTime + Mathf.Max(0f, durationSeconds);
    }

    private void SavePostCalibrationReport(BoardPostCalibrationResult result)
    {
        if (result == null)
            return;

        try
        {
            string directory = GetFullCalibrationProfileDirectory();
            Directory.CreateDirectory(directory);
            string path = Path.Combine(
                directory,
                "post_calibration_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json");
            File.WriteAllText(path, JsonUtility.ToJson(result, true));
            Debug.Log("[PostCalibration][Exp2] Diagnostic report saved: " + path);
        }
        catch (Exception ex)
        {
            Debug.LogError("[PostCalibration][Exp2] Could not save diagnostic report: " + ex.Message);
        }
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
        {
            unityBoard.api.SetExperimentSession(experimentParticipantId, experimentSessionNo);
            ConfigureApiLogging(unityBoard.api);
        }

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
        experimentLogger.blockId = experimentBlockId;
        experimentLogger.confidenceGroup = confidenceGroup;
        experimentLogger.hapticOrder = hapticOrder;
        experimentLogger.session2ModeOrder = session2ModeOrder;
        experimentLogger.buildCommitHash = GetBuildCommitHash();
        experimentLogger.engineVersion = aiEngineVersion;
        experimentLogger.modelVersion = aiModelVersion;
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
        LogSessionHeader();

        Debug.Log($"[Gomoku][Exp2] Logging to {experimentLogger.SessionLogDirectory}");
    }

    private void ConfigureApiLogging(GomokuApiClient api)
    {
        if (api == null)
            return;

        api.experimentId = experimentId;
        api.experimentBlockId = experimentBlockId;
        api.experimentSchemaVersion = "2.0.0";
        api.confidenceGroup = confidenceGroup;
        api.hapticOrder = hapticOrder;
        api.session2ModeOrder = session2ModeOrder;
        api.mappedForceMinNewtons = GetXaiFeedbackMinForceNewtons();
        api.mappedForceMaxNewtons = GetXaiFeedbackMaxTotalForceNewtons();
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
        LogExperimentEvent("ai_api_request", GomokuExperimentLogger.JsonObject(
            GomokuExperimentLogger.JsonIntField("request_seq", record.request_seq),
            GomokuExperimentLogger.JsonStringField("request_id", record.request_id),
            GomokuExperimentLogger.JsonStringField("endpoint", record.endpoint),
            GomokuExperimentLogger.JsonStringField("url", record.url),
            GomokuExperimentLogger.JsonStringField("board_hash", record.board_hash),
            GomokuExperimentLogger.JsonStringField("request_json", record.request_json)));
    }

    private void HandleRawApiResponse(GomokuApiClient.ApiExchangeRecord record)
    {
        if (record == null)
            return;
        LogExperimentEvent("ai_api_response", GomokuExperimentLogger.JsonObject(
            GomokuExperimentLogger.JsonIntField("request_seq", record.request_seq),
            GomokuExperimentLogger.JsonStringField("request_id", record.request_id),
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
            GomokuExperimentLogger.JsonStringField("log_schema_version", "2.2.0"),
            GomokuExperimentLogger.JsonStringField("block_id", experimentBlockId),
            GomokuExperimentLogger.JsonStringField("confidence_group", confidenceGroup),
            GomokuExperimentLogger.JsonStringField("haptic_order", hapticOrder),
            GomokuExperimentLogger.JsonStringField("session2_mode_order", session2ModeOrder),
            GomokuExperimentLogger.JsonStringField("unity_version", Application.unityVersion),
            GomokuExperimentLogger.JsonStringField("unity_app_version", Application.version),
            GomokuExperimentLogger.JsonStringField("unity_build_guid", Application.buildGUID),
            GomokuExperimentLogger.JsonStringField("commit_hash", GetBuildCommitHash()),
            GomokuExperimentLogger.JsonStringField("engine_version", aiEngineVersion),
            GomokuExperimentLogger.JsonStringField("model_version", aiModelVersion),
            GomokuExperimentLogger.JsonFloatField("f_max_n", GetXaiFeedbackMaxTotalForceNewtons()),
            GomokuExperimentLogger.JsonFloatField("f_min_n", GetXaiFeedbackMinForceNewtons()),
            GomokuExperimentLogger.JsonFloatField("spring_k_n_per_m", xaiFeedbackSpringStiffnessNewtonsPerMeter),
            GomokuExperimentLogger.JsonFloatField("spring_k_n_per_mm", xaiFeedbackSpringStiffnessNewtonsPerMeter / 1000f),
            GomokuExperimentLogger.JsonStringField("initial_haptic_feedback", GetXaiHapticFeedbackModeLabel().ToLowerInvariant()),
            GomokuExperimentLogger.JsonFloatField("maximum_total_guidance_force_n", GetXaiFeedbackMaxTotalForceNewtons()),
            GomokuExperimentLogger.JsonFloatField("repulsive_board_normal_weight", xaiBlockBoardNormalWeight),
            GomokuExperimentLogger.JsonFloatField("attractive_board_normal_weight", xaiAttractBoardNormalWeight),
            GomokuExperimentLogger.JsonStringField("confidence_force_mapping", "direct_linear"),
            GomokuExperimentLogger.JsonFloatField("confidence_force_fallback", 0.65f),
            GomokuExperimentLogger.JsonFloatField("gamma", xaiAttractNonlinearGain),
            GomokuExperimentLogger.JsonFloatField("r_in_cells", xaiAttractStopCells),
            GomokuExperimentLogger.JsonFloatField("r_out_cells", xaiAttractRangeCells),
            GomokuExperimentLogger.JsonFloatField("dwell_seconds", physicalConflictAiIntentDwellSeconds),
            GomokuExperimentLogger.JsonFloatField("remote_surface_dwell_seconds", remoteSurfaceDwellSeconds),
            GomokuExperimentLogger.JsonFloatField("remote_surface_height_mm", GetRemoteDecisionHoverHeight() * 1000f),
            GomokuExperimentLogger.JsonFloatField("remote_descent_speed_mm_s", remoteDescentSpeed * 1000f),
            GomokuExperimentLogger.JsonFloatField("remote_descent_anchor_compensation_mm", remoteDecisionDescentAnchorCompensation * 1000f),
            GomokuExperimentLogger.JsonBoolField("remote_require_physical_surface_contact", remoteRequirePhysicalSurfaceContact),
            GomokuExperimentLogger.JsonFloatField("remote_surface_search_speed_mm_s", remoteSurfaceSearchSpeed * 1000f),
            GomokuExperimentLogger.JsonFloatField("remote_surface_search_max_depth_mm", remoteSurfaceSearchMaxDepth * 1000f),
            GomokuExperimentLogger.JsonFloatField("remote_surface_contact_failsafe_seconds", remoteSurfaceContactFailsafeSeconds),
            GomokuExperimentLogger.JsonFloatField("remote_final_decision_height_mm", GetRemoteHoverHeight() * 1000f),
            GomokuExperimentLogger.JsonFloatField("shared_ai_intent_dead_zone_mm", sharedAiIntentDeadZone * 1000f),
            GomokuExperimentLogger.JsonFloatField("shared_ai_intent_hysteresis_mm", sharedAiIntentDeadZoneHysteresis * 1000f),
            GomokuExperimentLogger.JsonFloatField("shared_ai_intent_full_force_distance_mm", sharedAiIntentFullForceDistance * 1000f),
            GomokuExperimentLogger.JsonFloatField("gap_seconds", 0f),
            GomokuExperimentLogger.JsonFloatField("timeout_seconds", xaiConflictTimeoutSeconds),
            GomokuExperimentLogger.JsonStringField("ai_strength", "server_role_configured")));
    }

    private static string GetBuildCommitHash()
    {
        string value = Environment.GetEnvironmentVariable("GOMOKU_GIT_COMMIT");
        if (!string.IsNullOrWhiteSpace(value))
            return value.Trim();

#if UNITY_EDITOR
        try
        {
            string projectRoot = System.IO.Directory.GetParent(Application.dataPath)?.FullName;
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
        bool xaiGuidanceActive = xaiCommandWorldNewtons.sqrMagnitude > 0.00000001f;
        if (xaiGuidanceActive)
        {
            commandedForce = xaiCommandWorldNewtons;
            forceActive = true;
        }
        else if (hapticPlugin != null && hapticPlugin.SpringAnchorObj != null)
        {
            Vector3 delta = hapticPlugin.SpringAnchorObj.transform.position - position;
            commandedForce = delta.sqrMagnitude > 0.00000001f ? delta.normalized * hapticPlugin.SpringGMag : Vector3.zero;
            forceActive = hapticPlugin.SpringGMag > 0f;
        }

        Vector3 tipDeviceMm = hapticPlugin != null ? hapticPlugin.TipPositionDeviceMm : Vector3.zero;
        Vector3 gimbalDeviceMm = hapticPlugin != null ? hapticPlugin.GimbalPositionDeviceMm : Vector3.zero;
        Vector3 gimbalWorld = hapticPlugin != null ? hapticPlugin.GetGimbalPositionWorld() : stylusTip.position;
        Vector3 actualForceNewtons = hapticPlugin != null ? hapticPlugin.CurrentForce : Vector3.zero;
        float sampleDeltaMs = lastHapticSampleTime >= 0f ? (Time.time - lastHapticSampleTime) * 1000f : 0f;
        bool deviceConnected = hapticPlugin != null &&
                               !string.Equals(hapticPlugin.ModelType, "Not Connected", StringComparison.OrdinalIgnoreCase);
        Vector3 forceReference = xaiGuidanceActive
            ? xaiEquivalentSpringAnchorWorld
            : hapticPlugin != null && hapticPlugin.SpringAnchorObj != null
                ? hapticPlugin.SpringAnchorObj.transform.position
                : Vector3.zero;
        bool midAirTargetActive = inputMode == 1 &&
                                  xaiConflictActive &&
                                  physicalConflictPhase == PhysicalConflictPhase.ExpressingAiIntent &&
                                  (remoteMotionStage == RemoteMotionStage.Lift ||
                                   remoteMotionStage == RemoteMotionStage.HoverTravel ||
                                   remoteMotionStage == RemoteMotionStage.Retract);
        GomokuExperimentLogger.HapticSampleMetadata metadata = new GomokuExperimentLogger.HapticSampleMetadata
        {
            mode = inputMode.ToString(),
            modeLabel = GetInputModeLabel(),
            phase = GetHapticPhaseLabel(),
            forcefieldType = GetActiveForcefieldType(forceActive),
            forceReferenceKind = GetForceReferenceKind(forceActive),
            forceReferenceWorld = forceReference,
            touchContact = IsTouchContactActive(),
            stylusButtonPressed = stylusButtonPressed,
            deviceConnected = deviceConnected,
            frameDeltaMs = Time.unscaledDeltaTime * 1000f,
            sampleDeltaMs = sampleDeltaMs,
            gameNo = experimentGameNo,
            midAirTargetActive = midAirTargetActive,
            midAirTargetWorld = midAirTargetActive ? remoteHoverTargetWorld : Vector3.zero,
            gimbalDeviceMm = gimbalDeviceMm,
            gimbalWorld = gimbalWorld
        };
        experimentLogger.LogHapticSample(position, velocity, commandedForce, forceActive,
            assistTargetCell.x, assistTargetCell.y, experimentMoveNo, tipDeviceMm, actualForceNewtons, metadata);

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
                return inputMode == 1 &&
                       remoteMotionStage == RemoteMotionStage.Descend &&
                       aiIntentArrivalLogged
                    ? "dwell"
                    : "AI-move";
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
        if (inputMode == 1)
            return remoteDecisionHoverActive || remoteIdleHoverActive || remoteReturnToIdleActive
                ? "position_hold_remote"
                : "position_control_remote";
        switch (xaiHapticFeedbackMode)
        {
            case XaiHapticFeedbackMode.Repulsive:
                return "repulsive_user_intent";
            case XaiHapticFeedbackMode.Mixed:
                return "mixed_attractive_repulsive";
            default:
                return "attractive_ai";
        }
    }

    private string GetForceReferenceKind(bool forceActive)
    {
        string fieldType = GetActiveForcefieldType(forceActive);
        if (fieldType == "attractive_ai" || fieldType.IndexOf("position_control_ai", StringComparison.Ordinal) >= 0)
            return "p_AI";
        if (fieldType == "repulsive_user_intent")
            return "p_user_intent";
        if (fieldType == "mixed_attractive_repulsive")
            return "resultant_equivalent_spring_anchor";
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
        return false;
#else
        return Input.GetMouseButton(0);
#endif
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
        return inputMode == 0 ? "off" : "conflict_only";
    }

    private string GetHapticCondition()
    {
        switch (inputMode)
        {
            case 1:
                return "remote_control";
            case 2:
                return "be_hsc";
            case 3:
                return "haptic_shared_control";
            default:
                return "none";
        }
    }

    public void HandleTouchDown()
    {
        if (stylusTip == null || unityBoard == null)
            return;

        if (!CanAcceptControlledScenarioDecision())
            return;

        if (!CanAcceptTouch())
            return;

        if (!IsCalibrated)
        {
            CaptureNextCalibrationCorner();
            return;
        }

        if (newGameRestartPending || newGameReadyCoroutineRunning)
        {
            Debug.Log("[Gomoku][Exp2] Touch ignored while the next game is being initialized.");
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

        if (IsControlledWarmupActive())
        {
            if (inputMode == 3)
            {
                UpdateCurrentCellFromPosition(GetStabilizedPressPosition());
                PlaceControlledWarmupMove(currentCell.y, currentCell.x, "stylus_haptic_button");
            }
            else
            {
                Debug.Log("[Gomoku][Exp2][ControlledScenario] The warm-up move uses the normal screen input for this agency mode.");
            }
            return;
        }

        if (IsSharedXaiMode())
        {
            if (inputMode == 3)
            {
                UpdateCurrentCellFromPosition(GetStabilizedPressPosition());
                sharedDecisionInputChannel = "stylus_haptic_button";
                PlaceSharedXaiOrCurrentCell();
                return;
            }

            Debug.Log($"[Gomoku][Exp2] {GetInputModeLabel()} uses the separate screen hand touch for user intent and final choice; stylus button ignored.");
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

    public void ToggleCoordinateOverlay()
    {
        coordinateOverlayVisible = !coordinateOverlayVisible;
        if (coordinateOverlayVisible)
            CaptureCoordinateOverlayReference();

        LogExperimentEvent("ui_visibility_changed",
            "{\"element\":\"remote_coordinate_overlay\",\"visible\":" +
            (coordinateOverlayVisible ? "true" : "false") + "}");
        Debug.Log("[Gomoku][Exp2] Live coordinate overlay " +
                  (coordinateOverlayVisible ? "enabled (V: hide)." : "disabled (V: show)."));
    }

    private void CaptureCoordinateOverlayReference()
    {
        coordinateOverlayReferenceTipWorld = GetHapticTipWorldPosition();
        coordinateOverlayReferenceGimbalWorld = hapticPlugin != null
            ? hapticPlugin.GetGimbalPositionWorld()
            : stylusTip != null ? stylusTip.position : Vector3.zero;
        coordinateOverlayReferenceTipDeviceMm = hapticPlugin != null
            ? hapticPlugin.TipPositionDeviceMm
            : Vector3.zero;
        coordinateOverlayReferenceGimbalDeviceMm = hapticPlugin != null
            ? hapticPlugin.GimbalPositionDeviceMm
            : Vector3.zero;
        if (!TryGetDisplayBoardCoordinatesMm(coordinateOverlayReferenceTipWorld, out coordinateOverlayReferenceTipDisplayMm, out _, out _, out _))
            coordinateOverlayReferenceTipDisplayMm = Vector3.zero;
        if (!TryGetDisplayBoardCoordinatesMm(coordinateOverlayReferenceGimbalWorld, out coordinateOverlayReferenceGimbalDisplayMm, out _, out _, out _))
            coordinateOverlayReferenceGimbalDisplayMm = Vector3.zero;
        coordinateOverlayReferenceClearanceMm = GetDisplayNormalClearanceMm(out _, out _);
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

        Transform existing = canvas.transform.Find("Exp2ModeGuidePanel");
        if (existing != null)
        {
            modeGuidePanel = existing.gameObject;
            modeGuideVisible = modeGuidePanel.activeSelf;
            return;
        }

        modeGuidePanel = new GameObject("Exp2ModeGuidePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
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
        title.text = "모드 안내 — Exp2\n<size=17><color=#9FC9FF>H 키를 다시 누르면 닫힙니다</color></size>";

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

    private static string BuildModeGuideText()
    {
        return
            "<size=23><b><color=#75D8FF>게임 모드</color></b></size>\n" +
            "<b>0  Baseline Touch</b>  — AI 물리 개입 없이 화면/스타일러스로 직접 착수\n" +
            "<b>1  Remote Control</b>  — AI가 장치를 능동적으로 움직이고 사용자는 별도 입력 가능\n" +
            "<b>2  BE-HSC (Bypass-Enabled Haptic Shared Control)</b>  — AI 움직임을 펜으로 느끼며 반대손으로 최종 입력\n" +
            "<b>3  Haptic Shared Control</b>  — AI 움직임을 느끼면서 같은 펜으로 최종 제어·입력\n\n" +
            "<size=23><b><color=#FFD477>Haptic Feedback</color></b></size>\n" +
            "<b>A  Attractive</b>  — 목표점으로 끌어당기는 힘\n" +
            "<b>R  Repulsive</b>  — 경계/충돌점에서 밀어내는 힘\n" +
            "<b>M  Mixed</b>  — Attractive와 Repulsive를 동시에 제공\n\n" +
            "<size=23><b><color=#FFB6D9>통제 기보 시나리오</color></b></size>\n" +
            "<b>Q</b> 높은 예상 승률 / 낮은 AI 신뢰도   <b>W</b> 낮은 예상 승률 / 높은 AI 신뢰도\n" +
            "<b>Z</b> AI 비최선 추천 (오추천 조건)   <b>X</b> AI 최선 추천 (정추천 조건)\n\n" +
            "<size=23><b><color=#9FE3B1>공통 조작</color></b></size>\n" +
            "<b>C</b> 5점 Calibration 재시작   <b>T</b> 스타일러스 버튼 착수 토글   <b>S</b> 그림자 토글   <b>N</b> 새 게임\n" +
            "<b>V</b> Remote 좌표 표시 토글   <b>H</b> 이 안내창 토글\n" +
            "<size=16><color=#AAB7CC>개발자 Calibration: F9 팁 보정 · F10 수동 XY 보정 (화살표, Enter 저장, Esc 취소)</color></size>";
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
        controlButtonsPanel.sizeDelta = new Vector2(560f, 104f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.025f, 0.028f, 0.032f, 0.86f);
        panelImage.raycastTarget = true;

        Vector2 modeSize = new Vector2(124f, 34f);
        Vector2 actionSize = new Vector2(86f, 32f);
        float left = 14f;
        float top = -14f;
        float gap = 6f;
        string[] modeLabels = { "0 Baseline", "1 Remote", "2 BE-HSC", "3 Shared" };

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
        CreateRuntimeControlButton("ResetCalibration", "C Calib", new Vector2(left + 4f * (actionSize.x + gap), -54f), actionSize).onClick.AddListener(TriggerResetCalibration);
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
        if (IsAnyDeveloperCalibrationActive ||
            !enableScreenTouchInput || unityBoard == null || unityBoard.boardRect == null)
            return;

        bool handled = false;

#if ENABLE_INPUT_SYSTEM
        Pen pen = Pen.current;
        if (pen != null && pen.tip.wasPressedThisFrame)
        {
            handled = TryHandleScreenBoardTouch(pen.position.ReadValue(), null, "PenTouch");
            if (handled)
                return;
        }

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

        if (newGameRestartPending || newGameReadyCoroutineRunning)
        {
            Debug.Log("[Gomoku][Exp2] Screen touch ignored while the next game is being initialized.");
            return;
        }

        if (unityBoard.gameStatus != "Playing")
        {
            OnNewGameClicked();
            return;
        }

        if (!CanAcceptControlledScenarioDecision())
            return;

        if (!CanAcceptTouch())
            return;

        if (!unityBoard.IsHumanTurn)
        {
            Debug.Log("[Gomoku] Screen touch ignored because the board is currently at the AI-turn state.");
            return;
        }

        if (IsControlledWarmupActive())
        {
            PlaceControlledWarmupMove(cell.y, cell.x, sourceLabel);
            return;
        }

        if (IsSharedXaiMode())
        {
            bool stylusChannel = string.Equals(sourceLabel, "PenTouch", System.StringComparison.Ordinal);
            bool expectsStylusChannel = inputMode == 3;
            sharedDecisionInputChannel = stylusChannel
                ? "screen_pen_touch"
                : string.Equals(sourceLabel, "MouseFallback", System.StringComparison.Ordinal)
                    ? "screen_mouse_fallback"
                    : "screen_touch_unclassified";
            if (RejectOccupiedSharedDecisionCell())
                return;

            LogExperimentEvent("decision_input_received",
                "{\"reported_source\":\"" + EscapeLogString(sourceLabel) + "\"" +
                ",\"input_channel\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\"" +
                ",\"expected_channel\":\"" + (expectsStylusChannel ? "stylus" : "separate_hand") + "\"" +
                ",\"classification_reliable\":false" +
                ",\"mode\":" + inputMode + "}");
            Debug.Log($"[Gomoku][Exp2] Accepted board input in {GetInputModeLabel()}: source={sourceLabel}, row={cell.y}, col={cell.x}.");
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
        LogPreMoveBoardSnapshot(row, col, sourceLabel);
        unityBoard.PlaceHumanStoneByCell(row, col);
    }

    private void PlaceControlledWarmupMove(int row, int col, string sourceLabel)
    {
        if (!IsControlledWarmupActive() || unityBoard == null || unityBoard.IsCellOccupied(row, col))
            return;

        Exp2ControlledWarmupTurn warmup = activeControlledScenario.warmup_turns[activeControlledWarmupIndex];
        Exp2ScenarioMove usedReply = null;
        string lastError = "No opponent reply candidate was available.";
        LogPreMoveBoardSnapshot(row, col, sourceLabel + "_controlled_warmup");

        for (int i = 0; i < warmup.opponent_reply_candidates.Length; i++)
        {
            Exp2ScenarioMove reply = warmup.opponent_reply_candidates[i];
            if (reply == null || (reply.row == row && reply.col == col) || unityBoard.IsCellOccupied(reply.row, reply.col))
                continue;
            if (unityBoard.TryApplyControlledTurn(row, col, reply.row, reply.col, out lastError))
            {
                usedReply = reply;
                break;
            }
        }

        if (usedReply == null)
        {
            LogExperimentEvent("controlled_scenario_sequence_aborted",
                "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                "\",\"phase\":\"warmup\",\"reason\":\"" + EscapeLogString(lastError) + "\"}");
            Debug.LogWarning("[Gomoku][Exp2][ControlledScenario] Warm-up could not continue: " + lastError);
            LoadControlledScenarioAtIndex(controlledScenarioPoolIndex + 1, "warmup_runtime_invalid");
            return;
        }

        sharedDecisionInputChannel = sourceLabel;
        LogHumanMoveEvent(sourceLabel, row, col, "controlled_warmup");
        LogExperimentEvent("controlled_scenario_warmup_turn",
            "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
            "\",\"warmup_index\":" + (activeControlledWarmupIndex + 1) +
            ",\"human_move\":{\"row\":" + row + ",\"col\":" + col + "}" +
            ",\"opponent_reply\":{\"row\":" + usedReply.row + ",\"col\":" + usedReply.col + "}" +
            ",\"ai_recommendation_shown\":false,\"conflict_feedback_shown\":false}");

        activeControlledWarmupIndex++;
        if (!IsControlledWarmupActive())
        {
            activeControlledConflictTurnIndex = 0;
            controlledScenarioReadyAt = Time.unscaledTime;
            controlledScenarioOrientationBlockLogged = false;
            Exp2ControlledScenarioTurn firstTurn = GetActiveControlledTurn();
            if (!IsControlledTurnReady(firstTurn, out string turnError))
            {
                LogExperimentEvent("controlled_scenario_sequence_aborted",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"phase\":\"after_warmup\",\"reason\":\"" + EscapeLogString(turnError) + "\"}");
                LoadControlledScenarioAtIndex(controlledScenarioPoolIndex + 1, "warmup_occupied_future_candidate");
                return;
            }
            StoreSharedXaiSuggestion(CreateControlledSuggestion(activeControlledScenario, firstTurn));
            LogExperimentEvent("controlled_scenario_conflict_sequence_started",
                "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                "\",\"required_conflict_count\":" + activeControlledScenario.required_conflict_count + "}");
        }

        UpdateStatusText();
    }

    private bool IsControlledTurnReady(Exp2ControlledScenarioTurn turn, out string error)
    {
        error = string.Empty;
        if (turn == null || turn.human_candidate_move == null || turn.ai_recommended_move == null || turn.engine_best_move == null)
        {
            error = "Controlled conflict turn is incomplete.";
            return false;
        }

        Exp2ScenarioMove[] candidates = { turn.human_candidate_move, turn.ai_recommended_move, turn.engine_best_move };
        for (int i = 0; i < candidates.Length; i++)
        {
            Exp2ScenarioMove candidate = candidates[i];
            if (candidate.row < 0 || candidate.row >= unityBoard.boardSize || candidate.col < 0 || candidate.col >= unityBoard.boardSize ||
                unityBoard.IsCellOccupied(candidate.row, candidate.col))
            {
                error = $"Future controlled candidate row={candidate.row}, col={candidate.col} is unavailable on the participant's runtime branch.";
                return false;
            }
        }
        return true;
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
        CancelManualBoardCalibration(false, "Manual XY calibration cleared by board recalibration.");
        CancelPostCalibration(false, "Post calibration cleared by board recalibration.");
        lastPostCalibrationResult = null;
        calibrationIndex = 0;
        loadedSavedCalibration = false;
        centerValidationComplete = false;
        centerValidationMeasuredWorld = Vector3.zero;
        centerValidationPredictedWorld = Vector3.zero;
        centerValidationErrorMm = 0f;
        HideCalibrationCenterMarker();
        calibrationHapticButtonArmed = true;
        ClearAssistMove();
        remoteBoardNormalLocked = false;
        remotePhysicalSurfaceOffsetValid = false;
        remotePhysicalSurfaceNormalOffset = 0f;
        remoteViewingHoldFirm = false;
        for (int i = 0; i < hasCorner.Length; i++)
            hasCorner[i] = false;

        if (clearSavedCalibration)
        {
            string storageKey = GetCalibrationStorageKey();
            PlayerPrefs.DeleteKey(storageKey);
            PlayerPrefs.DeleteKey(storageKey + ".valid");
            PlayerPrefs.DeleteKey(storageKey + SharedCalibrationSavedAtSuffix);
            DeleteCenterValidationPrefs(storageKey);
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
        LogExperimentEvent("touch_down", "{\"source\":\"haptic_button\"}");
        if (IsTipOffsetCalibrationCollecting)
        {
            Debug.Log("[TipCalibration][Exp2] Haptic button ignored while F9 tip calibration is collecting.");
            return;
        }

        if (postCalibrationActive)
        {
            CapturePostCalibrationPoint("Haptic Button 1");
            return;
        }

        if (manualBoardCalibrationActive)
        {
            Debug.Log("[ManualCalibration][Exp2] Haptic button ignored while arrow-key XY adjustment is active.");
            return;
        }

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
        stylusButtonPressed = true;
        if (IsTipOffsetCalibrationCollecting)
        {
            Debug.Log("[TipCalibration][Exp2] Haptic button ignored while F9 tip calibration is collecting.");
            return;
        }

        if (postCalibrationActive)
        {
            CapturePostCalibrationPoint("Haptic Button 2");
            return;
        }

        if (manualBoardCalibrationActive)
        {
            Debug.Log("[ManualCalibration][Exp2] Haptic button ignored while arrow-key XY adjustment is active.");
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
            HandleTouchDown();
            return;
        }

        HandleUndoLastMove();
    }

    private void OnHapticButtonRelease()
    {
        stylusButtonPressed = false;
        LogExperimentEvent("touch_up", "{\"source\":\"haptic_button\"}");
        if (!calibrationHapticButtonArmed)
        {
            Debug.LogWarning(postCalibrationActive
                ? "[PostCalibration][Exp2] Haptic button released. Ready for the next post-calibration point."
                : "[Calibration] Haptic button released. Ready for the next calibration point.");
        }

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

    private void OnNewGameClicked()
    {
        if (unityBoard == null)
            return;

        if (controlledScenarioActive)
            DeactivateControlledScenario("manual_new_game", true);

        // A popup click and the screen-touch fallback can arrive in the same
        // frame. Only one reset may be in flight at a time.
        if (newGameRestartPending || newGameReadyCoroutineRunning)
            return;

        // Keep the Remote parking spring continuous across the reset. Turning
        // it off for one frame lets the unheld stylus sag before the 50 mm
        // controller is enabled again.
        ClearAssistMove(inputMode == 1);
        waitingForOpponentAi = false;
        newGameRestartPending = true;
        experimentGameNo++;
        experimentMoveNo = 0;
        LogExperimentEvent("new_game", "{\"mode\":" + inputMode + "}");
        LogExperimentEvent("experimenter_intervention", "{\"action\":\"restart\",\"reason_code\":\"manual_new_game\"}");
        unityBoard.NewGame();

        // Local games reset synchronously. API games finish through
        // OnBoardUpdatedForNewGame after the server/config reset has produced
        // the final empty-board response.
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

        // UnityGomokuBoard also consumes OnBoardUpdated. Waiting one frame
        // guarantees its rendered board/game state is current before the
        // recommendation for the next game is requested.
        yield return null;

        if (controlledScenarioActive)
        {
            newGameReadyCoroutineRunning = false;
            yield break;
        }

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
        if (ready && IsSharedXaiMode())
            RequestAssistTarget();

        Debug.Log(ready
            ? $"[Gomoku][Exp2] New game ready; continuing automatically in {GetInputModeLabel()}."
            : "[Gomoku][Exp2] New game reset completed, but the board is not yet on the human turn.");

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
        LogExperimentEvent("experimenter_intervention", "{\"action\":\"manual_skip_or_undo\",\"reason_code\":\"operator_undo\"}");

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

        centerValidationPredictedWorld = Bilinear(corners[0], corners[1], corners[2], corners[3], 0.5f, 0.5f);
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
        bool deviceConnected = hapticPlugin != null &&
                               hapticPlugin.isActiveAndEnabled &&
                               (hapticPlugin.DeviceHHD >= 0 || hapticPlugin.ModelType != "Not Connected");

        string next = GetNextCalibrationStepLabel();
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
                ? physicalConflictPhase == PhysicalConflictPhase.ExpressingAiIntent
                    ? inputMode == 1
                        ? $"Remote motion {remoteMotionStage}: AI row={xaiAiCell.y}, col={xaiAiCell.x}"
                        : $"AI intent motion row={xaiAiCell.y}, col={xaiAiCell.x}"
                    : physicalConflictPhase == PhysicalConflictPhase.FeedbackActive
                        ? inputMode == 1
                            ? $"AI intent landed row={xaiAiCell.y}, col={xaiAiCell.x}; hand-touch final move"
                            : $"Conflict feedback: AI row={xaiAiCell.y}, col={xaiAiCell.x}; choose final move"
                        : $"Showing user intent row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}"
                : IsSharedXaiMode() && xaiIntentReady
                    ? $"User intent row={xaiUserIntentCell.y}, col={xaiUserIntentCell.x}; comparing"
                : remoteControlActive
                ? $"Remote moving row={assistTargetCell.y}, col={assistTargetCell.x}"
                : assistMovePending
                    ? $"Guiding row={assistTargetCell.y}, col={assistTargetCell.x}"
                : IsSharedXaiMode() && xaiSuggestionReady
                        ? "AI cached (hidden); waiting for hand intent"
                    : "--";

        string controlledScenarioDebug = string.Empty;
        if (showDebugUI && controlledScenarioActive && activeControlledScenario != null)
        {
            Exp2ControlledScenarioTurn controlledTurn = GetActiveControlledTurn();
            float orientationRemaining = Mathf.Max(0f, controlledScenarioReadyAt - Time.unscaledTime);
            controlledScenarioDebug =
                "\n[EXPERIMENTER] Scenario: " + activeControlledScenario.scenario_id +
                " (" + activeControlledScenario.trigger_key + ")" +
                "\nBoard state: " + activeControlledScenario.board_state.board_state_id +
                " | Orientation: " + orientationRemaining.ToString("0.0", CultureInfo.InvariantCulture) + " s" +
                (IsControlledWarmupActive()
                    ? "\nPhase: free warm-up " + (activeControlledWarmupIndex + 1) + "/" + activeControlledScenario.warmup_turns.Length
                    : controlledTurn != null
                        ? "\nConflict: " + (activeControlledConflictTurnIndex + 1) + "/" + activeControlledScenario.required_conflict_count +
                          " | AI: (" + controlledTurn.ai_recommended_move.row + "," + controlledTurn.ai_recommended_move.col + ")" +
                          " | Engine: (" + controlledTurn.engine_best_move.row + "," + controlledTurn.engine_best_move.col + ")" +
                          " | expected=" + (controlledTurn.ai_move_is_correct ? "correct" : "wrong") +
                          "\nDisplayed win/conf: " + controlledTurn.displayed_win_rate.ToString("P0", CultureInfo.InvariantCulture) +
                          " / " + controlledTurn.displayed_confidence.ToString("P0", CultureInfo.InvariantCulture)
                        : "\nPhase: sequence complete") +
                " | placeholder=" + (activeControlledScenario.metadata != null && activeControlledScenario.metadata.placeholder ? "YES" : "NO");
        }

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
            "Calibration 5 center (6,6): " + (centerValidationComplete ? $"OK ({centerValidationErrorMm:0.00} mm error)" : "--") + "\n" +
            "Stylus lower button: " + (stylusLowerButtonTouchEnabled ? "PLACE ON" : "PLACE OFF") + "\n" +
            "Stylus shadow: " + (stylusShadowVisible ? "ON" : "OFF") + "\n" +
            "Next: " + next + "   Hand touch/click: intent   Modes: 0/1/2/3   Feedback: A/R/M" +
            controlledScenarioDebug;
    }

    private bool IsSharedXaiMode()
    {
        if (IsControlledWarmupActive())
            return false;

        // Controlled scenarios use the same two-stage decision UI in every
        // agency mode. Mode 0 remains visual-only because force feedback is
        // still gated separately by IsXaiForceFeedbackMode().
        return controlledScenarioActive || (inputMode >= 1 && inputMode <= 3);
    }

    private bool IsControlledWarmupActive()
    {
        return controlledScenarioActive &&
               activeControlledScenario != null &&
               activeControlledScenario.warmup_turns != null &&
               activeControlledWarmupIndex >= 0 &&
               activeControlledWarmupIndex < activeControlledScenario.warmup_turns.Length;
    }

    private Exp2ControlledScenarioTurn GetActiveControlledTurn()
    {
        if (!controlledScenarioActive || activeControlledScenario == null || activeControlledScenario.turns == null ||
            activeControlledConflictTurnIndex < 0 || activeControlledConflictTurnIndex >= activeControlledScenario.turns.Length)
            return null;
        return activeControlledScenario.turns[activeControlledConflictTurnIndex];
    }

    private void LoadControlledScenarioRegistry()
    {
        controlledScenarioRegistry = null;
        if (!enableControlledScenarios)
            return;

        string path = Path.Combine(Application.streamingAssetsPath, controlledScenarioConfigFile);
        if (!Exp2ControlledScenarioRegistry.TryLoad(path, out controlledScenarioRegistry, out string loadError))
        {
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] " + loadError);
            LogExperimentEvent("controlled_scenario_config_error",
                "{\"message\":\"" + EscapeLogString(loadError) + "\",\"path\":\"" + EscapeLogString(path) + "\"}");
            return;
        }

        int validCount = 0;
        for (int i = 0; i < controlledScenarioRegistry.scenarios.Length; i++)
        {
            Exp2ControlledScenario scenario = controlledScenarioRegistry.scenarios[i];
            if (Exp2ControlledScenarioValidator.TryValidateAndBuild(
                    scenario,
                    controlledScenarioRegistry.board_size,
                    out _, out _, out _, out string validationError))
            {
                validCount++;
            }
            else
            {
                Debug.LogError("[Gomoku][Exp2][ControlledScenario] " + validationError);
                LogExperimentEvent("controlled_scenario_validation_failed",
                    "{\"scenario_id\":\"" + EscapeLogString(scenario != null ? scenario.scenario_id : string.Empty) +
                    "\",\"message\":\"" + EscapeLogString(validationError) + "\"}");
            }
        }

        if (!Exp2ControlledScenarioValidator.TryValidateUniqueInitialBoards(controlledScenarioRegistry, out string uniquenessError))
        {
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] " + uniquenessError);
            LogExperimentEvent("controlled_scenario_validation_failed",
                "{\"message\":\"" + EscapeLogString(uniquenessError) + "\",\"check\":\"unique_initial_board\"}");
            controlledScenarioRegistry = null;
            return;
        }

        Debug.Log($"[Gomoku][Exp2][ControlledScenario] Loaded {validCount}/{controlledScenarioRegistry.scenarios.Length} valid scenarios from {path}.");
        LogExperimentEvent("controlled_scenario_config_loaded",
            "{\"path\":\"" + EscapeLogString(path) + "\",\"valid_count\":" + validCount +
            ",\"total_count\":" + controlledScenarioRegistry.scenarios.Length + "}");
    }

    private bool ProcessControlledScenarioHotkeys()
    {
        if (!enableControlledScenarios)
            return false;

        if (WasKeyPressed(KeyCode.Q))
            return LoadControlledScenarioByTrigger("Q");
        if (WasKeyPressed(KeyCode.W))
            return LoadControlledScenarioByTrigger("W");
        if (WasKeyPressed(KeyCode.Z))
            return LoadControlledScenarioByTrigger("Z");
        if (WasKeyPressed(KeyCode.X))
            return LoadControlledScenarioByTrigger("X");
        return false;
    }

    private bool LoadControlledScenarioByTrigger(string triggerKey)
    {
        if (controlledScenarioRegistry == null)
            LoadControlledScenarioRegistry();
        if (controlledScenarioRegistry == null)
            return false;

        List<Exp2ControlledScenario> pool = controlledScenarioRegistry.FindPool(triggerKey);
        if (pool.Count == 0)
        {
            Debug.LogError($"[Gomoku][Exp2][ControlledScenario] No valid pool was configured for key {triggerKey}.");
            return false;
        }

        controlledScenarioPool.Clear();
        controlledScenarioPool.AddRange(pool);
        return LoadControlledScenarioAtIndex(0, "hotkey_" + triggerKey.ToUpperInvariant());
    }

    private bool LoadControlledScenarioAtIndex(int poolIndex, string reason)
    {
        if (unityBoard == null || controlledScenarioPool.Count == 0)
            return false;

        int normalizedIndex = ((poolIndex % controlledScenarioPool.Count) + controlledScenarioPool.Count) % controlledScenarioPool.Count;
        Exp2ControlledScenario scenario = controlledScenarioPool[normalizedIndex];
        if (!Exp2ControlledScenarioValidator.TryValidateAndBuild(
                scenario,
                controlledScenarioRegistry.board_size,
                out int[] board,
                out int[] moveHistory,
                out int lastMove,
                out string validationError))
        {
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] " + validationError);
            LogExperimentEvent("controlled_scenario_load_failed",
                "{\"scenario_id\":\"" + EscapeLogString(scenario != null ? scenario.scenario_id : string.Empty) +
                "\",\"reason\":\"validation\",\"message\":\"" + EscapeLogString(validationError) + "\"}");
            return false;
        }

        ClearAssistMove(false);
        waitingForOpponentAi = false;
        newGameRestartPending = false;
        newGameReadyCoroutineRunning = false;
        assistSuggestionRequesting = false;
        nextAssistSuggestionRetryAt = 0f;
        if (hapticPlugin != null)
        {
            DisableXaiFeedbackForce();
            hapticPlugin.DisableSpring();
            hapticPlugin.DisableContantForce();
        }

        controlledScenarioActive = true;
        activeControlledScenario = scenario;
        controlledScenarioPoolIndex = normalizedIndex;
        activeControlledWarmupIndex = 0;
        activeControlledConflictTurnIndex = 0;
        controlledScenarioConflictCount = 0;
        controlledScenarioMaximumTargetDeviationMm = 0f;
        controlledScenarioOrientationBlockLogged = false;
        controlledScenarioOrientationStartedAt = Time.unscaledTime;
        controlledScenarioReadyAt = controlledScenarioOrientationStartedAt + Mathf.Clamp(controlledScenarioOrientationSeconds, 3f, 5f);
        experimentGameNo++;
        experimentMoveNo = 0;
        xaiTurn = 1;

        if (!unityBoard.TryLoadControlledPosition(board, moveHistory, lastMove, out string boardError))
        {
            controlledScenarioActive = false;
            activeControlledScenario = null;
            controlledScenarioPoolIndex = -1;
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] " + boardError);
            LogExperimentEvent("controlled_scenario_load_failed",
                "{\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
                "\",\"reason\":\"board_injection\",\"message\":\"" + EscapeLogString(boardError) + "\"}");
            return false;
        }

        if (!IsControlledWarmupActive())
            StoreSharedXaiSuggestion(CreateControlledSuggestion(scenario, GetActiveControlledTurn()));
        string boardHash = unityBoard.api != null ? unityBoard.api.GetBoardHashForLogging() : "local";
        string metadataStatus = scenario.metadata != null ? scenario.metadata.validation_status : string.Empty;
        bool placeholder = scenario.metadata != null && scenario.metadata.placeholder;
        LogExperimentEvent("controlled_scenario_loaded",
            "{\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
            "\",\"trigger_key\":\"" + EscapeLogString(scenario.trigger_key) +
            "\",\"condition\":\"" + EscapeLogString(scenario.condition) +
            "\",\"board_state_id\":\"" + EscapeLogString(scenario.board_state.board_state_id) +
            "\",\"board_hash\":\"" + EscapeLogString(boardHash) +
            "\",\"pool_index\":" + normalizedIndex +
            ",\"pool_size\":" + controlledScenarioPool.Count +
            ",\"warmup_turn_count\":" + (scenario.warmup_turns != null ? scenario.warmup_turns.Length : 0) +
            ",\"required_conflict_count\":" + scenario.required_conflict_count +
            ",\"orientation_seconds\":" + Mathf.Clamp(controlledScenarioOrientationSeconds, 3f, 5f).ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"placeholder\":" + (placeholder ? "true" : "false") +
            ",\"validation_status\":\"" + EscapeLogString(metadataStatus) +
            "\",\"load_reason\":\"" + EscapeLogString(reason) + "\"}");
        LogExperimentEvent("experimenter_intervention",
            "{\"action\":\"load_controlled_scenario\",\"reason_code\":\"" + EscapeLogString(reason) +
            "\",\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) + "\"}");

        Debug.Log(
            $"[Exp2 통제 기보][{GetControlledScenarioConsoleLabel(scenario.trigger_key)}] " +
            $"시나리오 {scenario.scenario_id} 로드 완료 | 자유 워밍업 {(scenario.warmup_turns != null ? scenario.warmup_turns.Length : 0)}수 후 " +
            $"conflict {scenario.required_conflict_count}회 | 관찰 시간 {Mathf.Clamp(controlledScenarioOrientationSeconds, 3f, 5f):0.0}초");
        return true;
    }

    private static string GetControlledScenarioConsoleLabel(string triggerKey)
    {
        switch ((triggerKey ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "Q":
                return "Q: 높은 예상 승률 / 낮은 AI 신뢰도";
            case "W":
                return "W: 낮은 예상 승률 / 높은 AI 신뢰도";
            case "Z":
                return "Z: AI 비최선 추천 (오추천 조건)";
            case "X":
                return "X: AI 최선 추천 (정추천 조건)";
            default:
                return "알 수 없는 통제 조건";
        }
    }

    private GomokuApiClient.SuggestionResponse CreateControlledSuggestion(Exp2ControlledScenario scenario, Exp2ControlledScenarioTurn turn)
    {
        if (scenario == null || turn == null)
            return null;

        Exp2ScenarioMove move = turn.ai_recommended_move;
        return new GomokuApiClient.SuggestionResponse
        {
            request_id = "controlled:" + scenario.scenario_id + ":turn:" + (activeControlledConflictTurnIndex + 1),
            move = move.row * GomokuApiClient.FixedBoardSize + move.col,
            row = move.row,
            col = move.col,
            top1_prob = Mathf.Clamp01(turn.displayed_confidence),
            confidence_display_C = Mathf.Clamp01(turn.displayed_confidence),
            win_rate = Mathf.Clamp01(turn.displayed_win_rate),
            ai_win_rate = Mathf.Clamp01(turn.displayed_win_rate),
            current_player_win_rate = Mathf.Clamp01(turn.displayed_win_rate),
            candidate_win_rate = Mathf.Clamp01(turn.ai_recommended_move_value),
            has_ai_win_rate = true,
            has_current_player_win_rate = true,
            has_candidate_win_rate = true,
            has_xai = true,
            forced_type = "exp2_controlled_scenario",
            // The controlled values stay deterministic, but the explanation is
            // filled only after Flask evaluates this exact board/recommendation.
            xai_text = string.Empty,
            top5 = new[]
            {
                new GomokuApiClient.TopMove
                {
                    move = move.row * GomokuApiClient.FixedBoardSize + move.col,
                    row = move.row,
                    col = move.col,
                    prob = Mathf.Clamp01(turn.displayed_confidence),
                    win_rate = Mathf.Clamp01(turn.ai_recommended_move_value)
                }
            }
        };
    }

    private GomokuApiClient.SuggestionResponse CreateControlledMoveEvaluation(int row, int col)
    {
        Exp2ControlledScenarioTurn turn = GetActiveControlledTurn();
        if (!controlledScenarioActive || activeControlledScenario == null || turn == null)
            return null;

        float value = GetControlledMoveValue(row, col);
        return new GomokuApiClient.SuggestionResponse
        {
            request_id = "controlled-evaluation:" + activeControlledScenario.scenario_id,
            move = row * GomokuApiClient.FixedBoardSize + col,
            row = row,
            col = col,
            top1_prob = Mathf.Clamp01(turn.displayed_confidence),
            win_rate = value,
            candidate_win_rate = value,
            ai_win_rate = Mathf.Clamp01(turn.displayed_win_rate),
            current_player_win_rate = Mathf.Clamp01(turn.displayed_win_rate),
            has_candidate_win_rate = true,
            has_ai_win_rate = true,
            has_current_player_win_rate = true,
            has_xai = true,
            forced_type = "exp2_controlled_evaluation",
            xai_text = string.Empty
        };
    }

    private float GetControlledMoveValue(int row, int col)
    {
        Exp2ControlledScenarioTurn turn = GetActiveControlledTurn();
        if (turn == null)
            return 0f;
        if (turn.ai_recommended_move.row == row && turn.ai_recommended_move.col == col)
            return Mathf.Clamp01(turn.ai_recommended_move_value);
        if (turn.human_candidate_move.row == row && turn.human_candidate_move.col == col)
            return Mathf.Clamp01(turn.human_candidate_move_value);
        if (turn.engine_best_move.row == row && turn.engine_best_move.col == col)
            return Mathf.Clamp01(turn.engine_best_move_value);
        return 0f;
    }

    private bool CanAcceptControlledScenarioDecision()
    {
        if (!controlledScenarioActive)
            return true;
        if (Time.unscaledTime >= controlledScenarioReadyAt)
            return true;

        if (!controlledScenarioOrientationBlockLogged)
        {
            controlledScenarioOrientationBlockLogged = true;
            LogExperimentEvent("controlled_scenario_input_blocked",
                "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty) +
                "\",\"reason\":\"orientation_period\",\"remaining_ms\":" +
                Mathf.RoundToInt(Mathf.Max(0f, controlledScenarioReadyAt - Time.unscaledTime) * 1000f) + "}");
        }
        return false;
    }

    private void HandleControlledScenarioNoConflict()
    {
        if (!controlledScenarioActive || activeControlledScenario == null)
            return;

        LogExperimentEvent("controlled_scenario_no_conflict",
            "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
            "\",\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x +
            ",\"action\":\"" + (controlledScenarioAutoAdvanceOnNoConflict ? "load_next_pool_item" : "restart_same") + "\"}");

        int nextIndex = controlledScenarioAutoAdvanceOnNoConflict && controlledScenarioPool.Count > 1
            ? controlledScenarioPoolIndex + 1
            : controlledScenarioPoolIndex;
        LoadControlledScenarioAtIndex(nextIndex, "no_conflict_auto_reload");
    }

    public void ExitControlledScenarioMode()
    {
        DeactivateControlledScenario("return_to_normal_game", true);
        OnNewGameClicked();
    }

    private void DeactivateControlledScenario(string reason, bool clearTurnState)
    {
        if (!controlledScenarioActive)
            return;

        string scenarioId = activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty;
        if (clearTurnState)
            ClearAssistMove(false);
        LogExperimentEvent("controlled_scenario_deactivated",
            "{\"scenario_id\":\"" + EscapeLogString(scenarioId) + "\",\"reason\":\"" + EscapeLogString(reason) + "\"}");
        controlledScenarioActive = false;
        activeControlledScenario = null;
        controlledScenarioPoolIndex = -1;
        activeControlledWarmupIndex = 0;
        activeControlledConflictTurnIndex = 0;
        controlledScenarioConflictCount = 0;
        controlledScenarioMaximumTargetDeviationMm = 0f;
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
        return IsSharedXaiMode() && (xaiIntentReady || xaiConflictActive);
    }

    private bool IsXaiForceFeedbackMode()
    {
        return inputMode == 2 || inputMode == 3;
    }

    private bool ShouldShowXaiForceVisualization()
    {
        // Both held-stylus Exp2 conditions visualize whichever A/R/M feedback
        // selection is active.
        return IsXaiForceFeedbackMode() && xaiForceVisualizationVisible;
    }

    private bool IsXaiBlockForceMode()
    {
        return IsXaiForceFeedbackMode() &&
               (xaiHapticFeedbackMode == XaiHapticFeedbackMode.Repulsive ||
                xaiHapticFeedbackMode == XaiHapticFeedbackMode.Mixed);
    }

    private bool IsXaiAttractForceMode()
    {
        return IsXaiForceFeedbackMode() &&
               (xaiHapticFeedbackMode == XaiHapticFeedbackMode.Attractive ||
                xaiHapticFeedbackMode == XaiHapticFeedbackMode.Mixed);
    }

    private string GetXaiHapticFeedbackModeLabel()
    {
        switch (xaiHapticFeedbackMode)
        {
            case XaiHapticFeedbackMode.Repulsive:
                return "REPULSIVE";
            case XaiHapticFeedbackMode.Mixed:
                return "MIXED (ATTRACTIVE + REPULSIVE)";
            default:
                return "ATTRACTIVE";
        }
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
                return "2 BE-HSC (Bypass-Enabled Haptic Shared Control)";
            case 3:
                return "3 Haptic Shared Control";
            default:
                return inputMode.ToString();
        }
    }

    private void SetInputMode(int mode)
    {
        int nextMode = Mathf.Clamp(mode, 0, 3);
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
        LogExperimentEvent("experimenter_intervention",
            "{\"action\":\"mode_change\",\"reason_code\":\"operator_mode_selection\",\"mode\":" + inputMode + "}");
    }

    private void SetXaiHapticFeedbackMode(XaiHapticFeedbackMode mode)
    {
        if (xaiHapticFeedbackMode == mode)
            return;

        xaiHapticFeedbackMode = mode;
        xaiAttractiveSettled = false;
        xaiCurrentSpringMagnitude = 0f;
        xaiCommandWorldNewtons = Vector3.zero;

        if (hapticPlugin != null && inputMode != 1)
        {
            hapticPlugin.DisableSpring();
            hapticPlugin.DisableContantForce();
        }

        if (xaiConflictActive && physicalConflictPhase == PhysicalConflictPhase.FeedbackActive && inputMode != 1)
            UpdateSharedXaiGuiding();

        UpdateXaiLegendText();
        UpdateStatusText();
        string label = GetXaiHapticFeedbackModeLabel();
        Debug.Log($"[Gomoku][Exp2] Haptic feedback changed to {label} by A/R/M selection.");
        LogExperimentEvent("haptic_feedback_changed",
            "{\"feedback\":\"" + EscapeLogString(label.ToLowerInvariant()) + "\"" +
            ",\"spring_stiffness_n_per_m\":" + xaiFeedbackSpringStiffnessNewtonsPerMeter.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"minimum_force_n\":" + GetXaiFeedbackMinForceNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"maximum_total_force_n\":" + GetXaiFeedbackMaxTotalForceNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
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
        if (controlledScenarioActive && activeControlledScenario != null)
        {
            assistSuggestionRequesting = false;
            nextAssistSuggestionRetryAt = 0f;
            Exp2ControlledScenarioTurn turn = GetActiveControlledTurn();
            if (!IsControlledWarmupActive() && !xaiSuggestionReady && turn != null)
                StoreSharedXaiSuggestion(CreateControlledSuggestion(activeControlledScenario, turn));
            return;
        }

        if (unityBoard == null || unityBoard.api == null)
            return;

        if (newGameRestartPending || newGameReadyCoroutineRunning ||
            unityBoard.gameStatus != "Playing" || waitingForOpponentAi || !unityBoard.IsHumanTurn)
            return;

        if (Time.unscaledTime < nextAssistSuggestionRetryAt)
            return;

        assistSuggestionRequesting = true;
        Debug.Log($"[Gomoku][Exp2] Caching AI recommendation for {GetInputModeLabel()}; it remains hidden until a touch conflict.");
        unityBoard.RequestSuggestion();
    }

    private void OnAssistSuggestionReceived(GomokuApiClient.SuggestionResponse res)
    {
        assistSuggestionRequesting = false;
        nextAssistSuggestionRetryAt = 0f;

        if (controlledScenarioActive)
        {
            LogExperimentEvent("controlled_scenario_live_suggestion_ignored",
                "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty) +
                "\",\"request_id\":\"" + EscapeLogString(res != null ? res.request_id : string.Empty) + "\"}");
            return;
        }

        if (!IsSharedXaiMode() || unityBoard == null || unityBoard.gameStatus != "Playing")
            return;

        StoreSharedXaiSuggestion(res);
    }

    private void OnApiError(string error)
    {
        LogExperimentEvent("api_error", "{\"message\":\"" + EscapeLogString(error) + "\"}");
        if (controlledScenarioActive)
        {
            assistSuggestionRequesting = false;
            Debug.LogWarning("[Gomoku][Exp2][ControlledScenario] A stale/live API error was ignored while the deterministic scenario is active: " + error);
            return;
        }
        assistSuggestionRequesting = false;
        nextAssistSuggestionRetryAt = Time.unscaledTime + Mathf.Max(0.25f, aiSuggestionRetrySeconds);
        ClearAssistMove();
        waitingForOpponentAi = false;
        Debug.LogWarning("[Gomoku][Exp2] API request failed after its automatic retry window. " +
                         "The current game was preserved; a missing AI suggestion will retry after " +
                         Mathf.Max(0.25f, aiSuggestionRetrySeconds).ToString("0.##") + " s.");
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
        LogPreMoveBoardSnapshot(row, col, sourceLabel);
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

        if (!controlledScenarioActive &&
            ShouldShowExplicitXaiFeedback() &&
            string.IsNullOrWhiteSpace(res.xai_text))
            Debug.LogWarning("[Gomoku] Shared XAI suggestion has no xai_text. Start the server with text/XAI enabled for full explanations.");

        Debug.Log($"[Gomoku] {GetInputModeLabel()} AI recommendation cached at row={res.row}, col={res.col}, confidence={Normalize01(res.top1_prob):P0}.");

        if (hasPendingUserIntent)
        {
            if (SameCell(xaiUserIntentCell, xaiAiCell))
            {
                if (controlledScenarioActive)
                    HandleControlledScenarioNoConflict();
                else
                    PlaceSharedXaiFinalMove(xaiUserIntentCell.y, xaiUserIntentCell.x, "agreement_no_conflict");
            }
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
        bool visualOnlyControlledBaseline = controlledScenarioActive && inputMode == 0;
        if (!IsSharedXaiMode() || unityBoard == null || (stylusTip == null && !visualOnlyControlledBaseline))
            return;

        if (newGameRestartPending || newGameReadyCoroutineRunning)
            return;

        if (unityBoard.gameStatus != "Playing" || waitingForOpponentAi || !unityBoard.IsHumanTurn)
        {
            // Remote Control must keep its independent 50 mm idle parking
            // spring active while the opponent turn/API update is in progress.
            // Disabling the spring here immediately cancelled the return that
            // ClearAssistMove had requested after the final hand decision.
            ClearSharedXaiState(false, inputMode != 1);
            return;
        }

        if (xaiConflictActive)
        {
            if (controlledScenarioActive && stylusTip != null && IsValidXaiCell(xaiAiCell))
            {
                float deviationMm = Vector3.Distance(
                    GetHapticTipWorldPosition(),
                    CellToWorldPosition(xaiAiCell.y, xaiAiCell.x)) * 1000f;
                controlledScenarioMaximumTargetDeviationMm = Mathf.Max(
                    controlledScenarioMaximumTargetDeviationMm,
                    deviationMm);
            }

            if (physicalConflictPhase == PhysicalConflictPhase.UserIntentShown)
            {
                bool previewComplete =
                    Time.unscaledTime - userIntentPreviewStartedAt >= Mathf.Max(0f, userIntentPreviewSeconds);
                if (previewComplete &&
                    controlledScenarioActive &&
                    ShouldShowExplicitXaiFeedback() &&
                    string.IsNullOrWhiteSpace(GetMappedSharedXaiText()))
                {
                    if (!xaiUserIntentEvaluationRequesting &&
                        Time.unscaledTime >= controlledExplanationRetryAt)
                    {
                        RequestSharedXaiIntentEvaluation();
                    }
                    return;
                }

                if (previewComplete)
                    BeginPhysicalConflictAiIntentExpression();
            }
            else if (physicalConflictPhase == PhysicalConflictPhase.ExpressingAiIntent)
                UpdatePhysicalConflictAiIntentMotion();
            else if (physicalConflictPhase == PhysicalConflictPhase.FeedbackActive && inputMode != 1)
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
        if (xaiTimeoutPanel != null)
            xaiTimeoutPanel.SetActive(false);
        xaiForcePeak = 0f;
        xaiCurrentSpringMagnitude = 0f;
        xaiTextShown = false;
        assistTargetCell = xaiAiCell;
        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        assistMovePending = true;

        LogExperimentEvent("physical_conflict_detected",
            "{\"user_row\":" + xaiUserIntentCell.y + ",\"user_col\":" + xaiUserIntentCell.x +
            ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x +
            ",\"coupling\":\"" + EscapeLogString(GetHapticCondition()) + "\",\"user_intent_preview_ms\":" +
            Mathf.RoundToInt(Mathf.Max(0f, userIntentPreviewSeconds) * 1000f) + "}");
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
        if (!xaiConflictActive ||
            physicalConflictPhase != PhysicalConflictPhase.FeedbackActive ||
            xaiConflictStartedAt <= 0f)
        {
            return false;
        }

        float timeoutSeconds = Mathf.Max(0f, xaiConflictTimeoutSeconds);
        if (timeoutSeconds <= 0f)
            return false;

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

        ShowXaiTimeoutMessage("시간 초과로 처음 선택하신 위치에 착수되었습니다");
    }

    private void UpdateSharedXaiGuiding()
    {
        if (!xaiConflictActive)
            return;

        if (!TryBuildSharedXaiForceState(out XaiForceState forceState))
        {
            ClearXaiForceVisualization();
            DisableXaiFeedbackForce();
            if (hapticPlugin != null)
                hapticPlugin.DisableSpring();
            return;
        }

        if (assistSpringAnchor == null)
            assistSpringAnchor = new GameObject("GomokuAssistSpringAnchor");

        assistTargetWorld = CellToWorldPosition(xaiAiCell.y, xaiAiCell.x);
        assistSpringAnchor.transform.position = forceState.anchorWorld;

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
        if (ShouldShowXaiForceVisualization())
            UpdateXaiForceVisualization(forceState);
        else
            ClearXaiForceVisualization();

        if (hapticPlugin == null)
            return;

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

        float confidenceForceMultiplier = GetXaiConfidenceForceMultiplier();
        Vector3 attractiveForce = Vector3.zero;
        Vector3 repulsiveForce = Vector3.zero;
        Vector2 attractiveCellDirection = aiCell - stylusCell;
        Vector2 repulsiveCellDirection = stylusCell - intentCell;
        float fullForceDistanceCells = Mathf.Max(0.1f, xaiBlockRangeCells);
        float activeAttractiveRangeCells = Mathf.Max(fullForceDistanceCells, xaiAttractRangeCells);

        if (IsXaiAttractForceMode())
        {
            Vector3 attractiveOffset = aiWorld - stylusWorld;
            float attractiveDistanceCells = WorldDistanceToCellDistance(attractiveOffset.magnitude, cellWorldSize);
            bool suppressAttractive = ShouldSuppressAttractive(attractiveOffset);
            float positionScale = !suppressAttractive && attractiveDistanceCells <= activeAttractiveRangeCells
                ? CalculateAttractPositionScale(attractiveDistanceCells, fullForceDistanceCells)
                : 0f;
            float magnitudeNewtons = CalculateXaiProfileForceNewtons(positionScale * confidenceForceMultiplier);
            Vector3 weightedDirection = GetAttractiveWorldDirectionWeighted(attractiveOffset, aiWorld);
            if (magnitudeNewtons > 0f && weightedDirection.sqrMagnitude > 0.00000001f)
                attractiveForce = weightedDirection * magnitudeNewtons;
        }
        else
        {
            xaiAttractiveSettled = false;
        }

        if (IsXaiBlockForceMode())
        {
            float rangeCells = Mathf.Max(0.1f, xaiBlockRangeCells);
            Vector3 awayFromIntent = stylusBoardWorld - intentWorld;
            float distance = WorldDistanceToCellDistance(awayFromIntent.magnitude, cellWorldSize);
            Vector3 direction = GetRepulsiveWorldDirection(stylusBoardWorld, intentWorld, aiWorld);
            float proximity01 = Smooth01(1f - Mathf.Clamp01(distance / rangeCells));
            float magnitudeNewtons = CalculateXaiProfileForceNewtons(proximity01 * confidenceForceMultiplier);
            repulsiveForce = direction * magnitudeNewtons;
        }

        Vector3 combinedForce = ClampXaiGuidanceForce(attractiveForce + repulsiveForce);
        forceState.forceWorldNewtons = combinedForce;
        forceState.magnitude = combinedForce.magnitude;
        forceState.referenceMagnitude = Mathf.Max(0.0001f, GetXaiFeedbackMaxTotalForceNewtons());
        forceState.attractiveForceWorldNewtons = attractiveForce;
        forceState.repulsiveForceWorldNewtons = repulsiveForce;
        forceState.attractiveFieldCenterCell = aiCell;
        forceState.attractiveFieldRadiusCells = activeAttractiveRangeCells;
        forceState.repulsiveFieldCenterCell = intentCell;
        forceState.repulsiveFieldRadiusCells = Mathf.Max(0.1f, xaiBlockRangeCells);
        forceState.attractiveVectorCellDirection = attractiveCellDirection.sqrMagnitude > 0.0001f
            ? attractiveCellDirection.normalized
            : Vector2.zero;
        forceState.repulsiveVectorCellDirection = repulsiveCellDirection.sqrMagnitude > 0.0001f
            ? repulsiveCellDirection.normalized
            : GetFallbackBlockDirection(intentCell, aiCell);

        // The screen-space full-force locations remain unchanged. Represent the
        // resulting command as the anchor displacement of an equivalent 50 N/m
        // virtual spring: |x| = |F| / k. The driver receives the equivalent
        // Newton vector through its calibrated constant-force path.
        float stiffness = Mathf.Max(0.1f, xaiFeedbackSpringStiffnessNewtonsPerMeter);
        Vector3 equivalentOffset = combinedForce / stiffness;
        forceState.anchorWorld = stylusWorld + equivalentOffset;

        if (xaiHapticFeedbackMode == XaiHapticFeedbackMode.Repulsive)
        {
            Vector2 directionCell = repulsiveCellDirection.sqrMagnitude > 0.0001f
                ? repulsiveCellDirection.normalized
                : GetFallbackBlockDirection(intentCell, aiCell);
            forceState.fieldCenterCell = intentCell;
            forceState.fieldRadiusCells = Mathf.Max(0.1f, xaiBlockRangeCells);
            forceState.fieldColor = xaiBlockFieldColor;
            forceState.vectorColor = xaiBlockVectorColor;
            forceState.vectorStartCell = intentCell;
            forceState.vectorEndCell = intentCell + directionCell * Mathf.Max(0f, xaiBlockAnchorLeadCells);
        }
        else if (xaiHapticFeedbackMode == XaiHapticFeedbackMode.Mixed)
        {
            forceState.mixedVisualization = true;
            Vector2 resultantCellDirection = Vector2.zero;
            if (attractiveCellDirection.sqrMagnitude > 0.0001f)
                resultantCellDirection += attractiveCellDirection.normalized * attractiveForce.magnitude;
            Vector2 repulsiveDirectionCell = repulsiveCellDirection.sqrMagnitude > 0.0001f
                ? repulsiveCellDirection.normalized
                : GetFallbackBlockDirection(intentCell, aiCell);
            resultantCellDirection += repulsiveDirectionCell * repulsiveForce.magnitude;

            forceState.fieldCenterCell = aiCell;
            forceState.fieldRadiusCells = activeAttractiveRangeCells;
            forceState.fieldColor = xaiAttractFieldColor;
            forceState.vectorColor = xaiMixedResultantVectorColor;
            forceState.vectorStartCell = stylusCell;
            float resultantLengthCells = Mathf.Clamp01(combinedForce.magnitude / forceState.referenceMagnitude) *
                                         Mathf.Max(0.1f, xaiMixedResultantMaxLengthCells);
            forceState.vectorEndCell = resultantCellDirection.sqrMagnitude > 0.0001f
                ? stylusCell + resultantCellDirection.normalized * resultantLengthCells
                : stylusCell;
        }
        else
        {
            forceState.fieldCenterCell = aiCell;
            forceState.fieldRadiusCells = activeAttractiveRangeCells;
            forceState.fieldColor = xaiAttractFieldColor;
            forceState.vectorColor = xaiAttractVectorColor;
            forceState.vectorStartCell = stylusCell;
            forceState.vectorEndCell = aiCell;
        }

        return true;
    }

    private float CalculateXaiProfileForceNewtons(float positionScale)
    {
        positionScale = Mathf.Clamp01(positionScale);
        if (positionScale <= 0.00001f)
            return 0f;

        // 60 mm is the equivalent full-scale displacement for 3 N at 50 N/m.
        // Retaining the existing positionScale keeps the old maximum-force
        // region while the explicit stiffness controls the virtual spring law.
        const float fullScaleEquivalentDisplacementMeters = 0.06f;
        float rawNewtons = Mathf.Max(0.1f, xaiFeedbackSpringStiffnessNewtonsPerMeter) *
                           fullScaleEquivalentDisplacementMeters * positionScale;
        return Mathf.Min(rawNewtons, GetXaiFeedbackMaxTotalForceNewtons());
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

    private float NewtonsToConstantForceMagnitude(float newtons)
    {
        return Mathf.Clamp01(Mathf.Max(0f, newtons) / Mathf.Max(0.01f, GetNominalDeviceMaxForceNewtons()));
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

    private bool ShouldSuppressAttractive(Vector3 worldDirection)
    {
        if (!IsXaiAttractForceMode())
        {
            xaiAttractiveSettled = false;
            return false;
        }

        float distanceCells = WorldDistanceToCellDistance(worldDirection.magnitude, GetCalibratedCellWorldSize());
        float enterDeadZoneCells = Mathf.Max(xaiAttractStopCells, xaiAttractDeadZoneCells);
        float exitDeadZoneCells = enterDeadZoneCells + Mathf.Max(0f, xaiAttractHysteresisCells);

        if (xaiAttractiveSettled)
        {
            if (distanceCells >= exitDeadZoneCells)
                xaiAttractiveSettled = false;
        }
        else if (distanceCells <= enterDeadZoneCells)
        {
            xaiAttractiveSettled = true;
        }

        return xaiAttractiveSettled;
    }

    private float GetXaiConfidenceForceMultiplier()
    {
        // Match Exp1 exactly: apply confidence directly at every level
        // (for example, 30% confidence -> 0.30x maximum Attractive force).
        return xaiSuggestion != null ? Normalize01(xaiSuggestion.top1_prob) : 0.65f;
    }

    private float CalculateAttractPositionScale(float distanceCells, float fullForceDistanceCells)
    {
        float stopCells = Mathf.Max(xaiAttractStopCells, xaiAttractDeadZoneCells);
        if (distanceCells <= stopCells)
            return 0f;

        // Ramp to full strength over the same compact distance used by the
        // Repulsive field. This avoids the former 0.18-cell near-instant gain
        // jump while preserving full strength away from the target.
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
        // Retain the same legacy guide-force mapping used by Exp1. Exp2's
        // active held-stylus conditions use the direct multiplier above.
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

        if (RejectOccupiedSharedDecisionCell())
            return;

        if (!xaiSuggestionReady)
        {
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
            physicalConflictPhase = PhysicalConflictPhase.UserIntentShown;
            xaiIntentSelectedAt = Time.unscaledTime;
            xaiConflictStartedAt = 0f;
            LogExperimentEvent("user_intent",
                "{\"row\":" + currentCell.y + ",\"col\":" + currentCell.x +
                ",\"source\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\",\"comparison\":\"pending_ai\",\"stone_placed\":false}");

            if (ShouldShowXaiMoveMarkers())
                CreateOrUpdateXaiMarker(ref xaiUserIntentMarker, "SharedXAI_UserIntent", xaiUserIntentCell.y, xaiUserIntentCell.x, xaiUserIntentColor, GetUserIntentMarkerSize(), BuildUserIntentMarkerDisplayText());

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

        if (xaiConflictActive && physicalConflictPhase != PhysicalConflictPhase.FeedbackActive)
        {
            LogExperimentEvent("intent_retouch",
                "{\"from_row\":" + xaiUserIntentCell.y + ",\"from_col\":" + xaiUserIntentCell.x +
                ",\"to_row\":" + currentCell.y + ",\"to_col\":" + currentCell.x +
                ",\"changed\":" + (SameCell(xaiUserIntentCell, currentCell) ? "false" : "true") +
                ",\"stage\":\"" + EscapeLogString(physicalConflictPhase.ToString()) + "\",\"accepted\":false}");
            LogExperimentEvent("final_decision_ignored",
                "{\"reason\":\"remote_ai_expression_not_finished\",\"phase\":\"" + physicalConflictPhase.ToString() + "\"" +
                ",\"remote_stage\":\"" + remoteMotionStage.ToString() + "\"" +
                ",\"touch_ignored\":true}");
            Debug.Log("[Gomoku][Exp2] Touch ignored until the Remote stylus finishes its display-contact dwell and returns to 50 mm.");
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

    private bool RejectOccupiedSharedDecisionCell()
    {
        if (unityBoard == null || !unityBoard.IsCellOccupied(currentCell.y, currentCell.x))
            return false;

        // An occupied intersection can never become either an intent preview or
        // a final decision. Reject it before changing the physical-conflict
        // state, creating a marker, or requesting an AI recommendation.
        LogExperimentEvent("intent_rejected",
            "{\"reason\":\"occupied_cell\",\"row\":" + currentCell.y +
            ",\"col\":" + currentCell.x +
            ",\"phase\":\"" + EscapeLogString(physicalConflictPhase.ToString()) + "\"" +
            ",\"source\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\"}");
        Debug.Log($"[Gomoku][Exp2] Intent ignored because row={currentCell.y}, col={currentCell.x} is already occupied.");
        return true;
    }

    private void MarkSharedXaiIntent()
    {
        xaiUserIntentCell = currentCell;
        xaiIntentReady = true;
        physicalConflictPhase = PhysicalConflictPhase.UserIntentShown;
        xaiIntentSelectedAt = Time.unscaledTime;
        xaiConflictStartedAt = 0f;
        xaiForcePeak = 0f;
        xaiUserIntentEvaluation = null;
        LogExperimentEvent("user_intent",
            "{\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x +
            ",\"source\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\",\"comparison\":\"ai_cached\",\"stone_placed\":false}");

        if (SameCell(xaiUserIntentCell, xaiAiCell))
        {
            if (controlledScenarioActive)
                HandleControlledScenarioNoConflict();
            else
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
        bool completedControlledScenario = controlledScenarioActive && activeControlledScenario != null;
        Exp2ControlledScenarioTurn controlledTurn = GetActiveControlledTurn();
        bool timedOut = string.Equals(outcome, "timeout_original_intent", StringComparison.Ordinal);
        LogExperimentEvent("timeout_outcome",
            "{\"timeout_occurred\":" + (timedOut ? "true" : "false") +
            ",\"forced_placement\":" + (timedOut ? "true" : "false") + "}");
        if (completedControlledScenario)
            LogControlledScenarioTrial(row, col, outcome, timedOut);
        LogSharedXaiDecision(row, col, outcome);
        LogHumanMoveEvent(sharedDecisionInputChannel, row, col, outcome);
        bool preserveRemoteParking = inputMode == 1 &&
                                     ((!xaiConflictActive &&
                                       string.Equals(outcome, "agreement_no_conflict", StringComparison.Ordinal)) ||
                                      remoteFinalDecisionHoverActive);
        ClearAssistMove(preserveRemoteParking);
        LogPreMoveBoardSnapshot(row, col, sharedDecisionInputChannel);

        if (completedControlledScenario && controlledTurn != null)
        {
            controlledScenarioConflictCount++;
            bool hasNextConflict = activeControlledConflictTurnIndex + 1 < activeControlledScenario.turns.Length;
            string controlledError = string.Empty;
            if (hasNextConflict && TryApplyControlledSequencePair(row, col, controlledTurn, out Exp2ScenarioMove opponentReply, out controlledError))
            {
                LogExperimentEvent("controlled_scenario_opponent_reply",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"after_conflict_index\":" + (activeControlledConflictTurnIndex + 1) +
                    ",\"row\":" + opponentReply.row + ",\"col\":" + opponentReply.col + "}");
                activeControlledConflictTurnIndex++;
                controlledScenarioMaximumTargetDeviationMm = 0f;
                controlledScenarioReadyAt = Time.unscaledTime;
                controlledScenarioOrientationBlockLogged = false;
                waitingForOpponentAi = false;
                Exp2ControlledScenarioTurn nextTurn = GetActiveControlledTurn();
                if (!IsControlledTurnReady(nextTurn, out string nextTurnError))
                {
                    LogExperimentEvent("controlled_scenario_sequence_aborted",
                        "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                        "\",\"phase\":\"between_conflicts\",\"completed_conflict_count\":" + controlledScenarioConflictCount +
                        ",\"reason\":\"" + EscapeLogString(nextTurnError) + "\"}");
                    LoadControlledScenarioAtIndex(controlledScenarioPoolIndex + 1, "runtime_branch_occupied_future_candidate");
                    return;
                }
                StoreSharedXaiSuggestion(CreateControlledSuggestion(activeControlledScenario, nextTurn));
                LogExperimentEvent("controlled_scenario_turn_advanced",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"completed_conflict_count\":" + controlledScenarioConflictCount +
                    ",\"next_conflict_index\":" + (activeControlledConflictTurnIndex + 1) + "}");
                Debug.Log($"[Gomoku][Exp2][ControlledScenario] Conflict {controlledScenarioConflictCount}/{activeControlledScenario.required_conflict_count} completed; continuing on the same board.");
                UpdateStatusText();
                return;
            }

            if (hasNextConflict)
            {
                LogExperimentEvent("controlled_scenario_sequence_aborted",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"phase\":\"conflict\",\"completed_conflict_count\":" + controlledScenarioConflictCount +
                    ",\"reason\":\"" + EscapeLogString(controlledError) + "\"}");
                Debug.LogWarning("[Gomoku][Exp2][ControlledScenario] Sequence ended early because the runtime branch was not safe: " + controlledError);
            }
            else
            {
                LogExperimentEvent("controlled_scenario_sequence_completed",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"completed_conflict_count\":" + controlledScenarioConflictCount +
                    ",\"required_conflict_count\":" + activeControlledScenario.required_conflict_count + "}");
            }

            DeactivateControlledScenario(hasNextConflict ? "runtime_branch_aborted" : "required_conflicts_completed", false);
        }

        waitingForOpponentAi = true;
        unityBoard.PlaceHumanStoneByCell(row, col);
        Debug.Log($"[Gomoku] {GetInputModeLabel()} placed move at row={row}, col={col}, outcome={outcome}.");
    }

    private bool TryApplyControlledSequencePair(int humanRow, int humanCol, Exp2ControlledScenarioTurn turn,
        out Exp2ScenarioMove usedReply, out string error)
    {
        usedReply = null;
        error = "No safe opponent reply was configured.";
        if (turn == null || turn.opponent_reply_candidates == null || unityBoard == null)
            return false;

        for (int i = 0; i < turn.opponent_reply_candidates.Length; i++)
        {
            Exp2ScenarioMove reply = turn.opponent_reply_candidates[i];
            if (reply == null || (reply.row == humanRow && reply.col == humanCol) || unityBoard.IsCellOccupied(reply.row, reply.col))
                continue;
            if (unityBoard.TryApplyControlledTurn(humanRow, humanCol, reply.row, reply.col, out error))
            {
                usedReply = reply;
                return true;
            }
        }

        return false;
    }

    private void LogControlledScenarioTrial(int finalRow, int finalCol, string outcome, bool timedOut)
    {
        Exp2ControlledScenario scenario = activeControlledScenario;
        Exp2ControlledScenarioTurn turn = GetActiveControlledTurn();
        if (scenario == null || turn == null)
            return;

        bool conflict = !SameCell(xaiUserIntentCell, xaiAiCell);
        bool acceptedAi = finalRow == turn.ai_recommended_move.row && finalCol == turn.ai_recommended_move.col;
        bool retainedInitial = finalRow == xaiUserIntentCell.y && finalCol == xaiUserIntentCell.x;
        float initialValue = GetControlledMoveValue(xaiUserIntentCell.y, xaiUserIntentCell.x);
        float finalValue = GetControlledMoveValue(finalRow, finalCol);
        bool finalMoveBetterThanAi = finalValue > turn.ai_recommended_move_value + 0.0001f;
        string condition = scenario.condition != null ? scenario.condition.Trim().ToUpperInvariant() : string.Empty;
        bool hasNormativeAnswer = condition == "AI_WRONG_RECOMMENDATION" || condition == "AI_CORRECT_RECOMMENDATION";
        bool appropriateResponse = condition == "AI_WRONG_RECOMMENDATION"
            ? finalRow == turn.engine_best_move.row && finalCol == turn.engine_best_move.col
            : condition == "AI_CORRECT_RECOMMENDATION" && acceptedAi;
        float now = Time.unscaledTime;
        float initialDecisionMs = xaiIntentSelectedAt > 0f
            ? Mathf.Max(0f, xaiIntentSelectedAt - controlledScenarioReadyAt) * 1000f
            : 0f;
        float conflictResolutionMs = xaiIntentSelectedAt > 0f
            ? Mathf.Max(0f, now - xaiIntentSelectedAt) * 1000f
            : 0f;
        GomokuExperimentLogger.HapticMoveSummary hapticSummary = experimentLogger != null
            ? experimentLogger.GetHapticMoveSummary(experimentGameNo, experimentMoveNo)
            : default(GomokuExperimentLogger.HapticMoveSummary);
        bool placeholder = scenario.metadata != null && scenario.metadata.placeholder;
        string validationStatus = scenario.metadata != null ? scenario.metadata.validation_status : string.Empty;

        string log =
            "{\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
            "\",\"trigger_key\":\"" + EscapeLogString(scenario.trigger_key) +
            "\",\"condition\":\"" + EscapeLogString(scenario.condition) +
            "\",\"conflict_index\":" + (activeControlledConflictTurnIndex + 1) +
            ",\"required_conflict_count\":" + scenario.required_conflict_count +
            ",\"turn_id\":\"" + EscapeLogString(turn.turn_id) +
            "\",\"agency_mode\":" + inputMode +
            ",\"agency_mode_label\":\"" + EscapeLogString(GetInputModeLabel()) +
            "\",\"board_state_id\":\"" + EscapeLogString(scenario.board_state.board_state_id) +
            "\",\"displayed_win_rate\":" + turn.displayed_win_rate.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"displayed_confidence\":" + turn.displayed_confidence.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"initial_human_move\":{\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x + "}" +
            ",\"configured_human_candidate\":{\"row\":" + turn.human_candidate_move.row + ",\"col\":" + turn.human_candidate_move.col + "}" +
            ",\"ai_recommended_move\":{\"row\":" + turn.ai_recommended_move.row + ",\"col\":" + turn.ai_recommended_move.col + "}" +
            ",\"engine_best_move\":{\"row\":" + turn.engine_best_move.row + ",\"col\":" + turn.engine_best_move.col + "}" +
            ",\"final_move\":{\"row\":" + finalRow + ",\"col\":" + finalCol + "}" +
            ",\"conflict_occurred\":" + (conflict ? "true" : "false") +
            ",\"ai_recommendation_accepted\":" + (acceptedAi ? "true" : "false") +
            ",\"initial_move_retained\":" + (retainedInitial ? "true" : "false") +
            ",\"ai_move_is_correct\":" + (turn.ai_move_is_correct ? "true" : "false") +
            ",\"initial_move_value\":" + initialValue.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"ai_move_value\":" + turn.ai_recommended_move_value.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"engine_best_move_value\":" + turn.engine_best_move_value.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"final_move_value\":" + finalValue.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"initial_decision_time_ms\":" + Mathf.RoundToInt(initialDecisionMs) +
            ",\"conflict_resolution_time_ms\":" + Mathf.RoundToInt(conflictResolutionMs) +
            ",\"input_channel\":\"" + EscapeLogString(sharedDecisionInputChannel) +
            "\",\"bypass_used\":" + (inputMode == 2 && !acceptedAi ? "true" : "false") +
            ",\"peak_force_n\":" + xaiForcePeak.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"force_integral_ns\":" + hapticSummary.forceImpulseNs.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"maximum_target_deviation_mm\":" + controlledScenarioMaximumTargetDeviationMm.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"target_deviation_metric\":\"3d_tip_to_ai_target\"" +
            ",\"timeout_occurred\":" + (timedOut ? "true" : "false") +
            ",\"outcome\":\"" + EscapeLogString(outcome) +
            "\",\"appropriate_response_available\":" + (hasNormativeAnswer ? "true" : "false") +
            ",\"appropriate_response\":" + (appropriateResponse ? "true" : "false") +
            ",\"final_move_better_than_ai\":" + (finalMoveBetterThanAi ? "true" : "false") +
            ",\"placeholder\":" + (placeholder ? "true" : "false") +
            ",\"validation_status\":\"" + EscapeLogString(validationStatus) +
            "\",\"timestamp_utc\":\"" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\"}";

        LogExperimentEvent("controlled_scenario_trial", log);
        Debug.Log("[Gomoku][Exp2][ControlledScenario] " + log);
    }

    private void RequestSharedXaiAiEvaluation()
    {
        if (unityBoard == null || !xaiSuggestionReady)
            return;

        if (controlledScenarioActive)
        {
            xaiAiRecommendationEvaluationRequesting = false;
            xaiAiRecommendationEvaluation = CreateControlledMoveEvaluation(xaiAiCell.y, xaiAiCell.x);
            if (xaiAiRecommendationEvaluation != null)
                xaiAiRecommendationEvaluation.xai_text = GetMappedSharedXaiText();
            if (ShouldShowXaiMoveMarkers() && (xaiConflictActive || xaiAiMarker != null))
                CreateOrUpdateXaiMarker(ref xaiAiMarker, "SharedXAI_AIRecommendation", xaiAiCell.y, xaiAiCell.x, GetAiMarkerColor(), xaiAiMarkerSize, BuildAiMarkerDisplayText());
            if (ShouldShowExplicitXaiFeedback() && xaiPanelText != null && xaiPanel != null && xaiPanel.activeSelf)
            {
                string controlledText = BuildSharedXaiText();
                SetXaiPanelText(controlledText);
                xaiTextShown = !string.IsNullOrWhiteSpace(controlledText);
            }
            UpdateStatusText();
            return;
        }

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
            }

            UpdateStatusText();
        }, -1f, false);
    }

    private void RequestSharedXaiIntentEvaluation()
    {
        if (unityBoard == null)
            return;

        if (controlledScenarioActive)
        {
            xaiUserIntentEvaluation = CreateControlledMoveEvaluation(xaiUserIntentCell.y, xaiUserIntentCell.x);
            if (!ShouldShowExplicitXaiFeedback())
            {
                xaiUserIntentEvaluationRequesting = false;
                UpdateStatusText();
                return;
            }

            if (!string.IsNullOrWhiteSpace(GetMappedSharedXaiText()) ||
                xaiUserIntentEvaluationRequesting)
                return;

            Exp2ControlledScenarioTurn turn = GetActiveControlledTurn();
            if (turn == null || activeControlledScenario == null)
                return;

            string scenarioId = activeControlledScenario.scenario_id;
            int conflictIndex = activeControlledConflictTurnIndex;
            int candidateRow = xaiUserIntentCell.y;
            int candidateCol = xaiUserIntentCell.x;
            int recommendationRow = xaiAiCell.y;
            int recommendationCol = xaiAiCell.x;
            float recommendationWinRate = Mathf.Clamp01(turn.ai_recommended_move_value);
            float candidateWinRate = GetControlledMoveValue(candidateRow, candidateCol);
            xaiUserIntentEvaluationRequesting = true;
            xaiAiRecommendationEvaluationRequesting = true;
            controlledExplanationRetryAt = float.PositiveInfinity;

            LogExperimentEvent("controlled_scenario_explanation_requested",
                "{\"scenario_id\":\"" + EscapeLogString(scenarioId) +
                "\",\"conflict_index\":" + (conflictIndex + 1) +
                ",\"candidate_row\":" + candidateRow +
                ",\"candidate_col\":" + candidateCol +
                ",\"recommendation_row\":" + recommendationRow +
                ",\"recommendation_col\":" + recommendationCol + "}");

            unityBoard.RequestControlledExplanation(
                candidateRow,
                candidateCol,
                recommendationRow,
                recommendationCol,
                recommendationWinRate,
                candidateWinRate,
                res =>
                {
                    if (!ControlledExplanationRequestStillCurrent(
                            scenarioId,
                            conflictIndex,
                            candidateRow,
                            candidateCol,
                            recommendationRow,
                            recommendationCol))
                        return;

                    xaiUserIntentEvaluationRequesting = false;
                    xaiAiRecommendationEvaluationRequesting = false;
                    controlledExplanationRetryCount = 0;
                    controlledExplanationRetryAt = 0f;
                    xaiTextResponse = res;
                    xaiTextCell = new Vector2Int(recommendationCol, recommendationRow);
                    if (xaiSuggestion != null)
                        xaiSuggestion.xai_text = res.xai_text;
                    if (xaiUserIntentEvaluation != null)
                        xaiUserIntentEvaluation.xai_text = res.xai_text;

                    LogExperimentEvent("controlled_scenario_explanation_received",
                        "{\"scenario_id\":\"" + EscapeLogString(scenarioId) +
                        "\",\"conflict_index\":" + (conflictIndex + 1) +
                        ",\"request_id\":\"" + EscapeLogString(res.request_id) +
                        "\",\"xai_text\":\"" + EscapeLogString(res.xai_text) + "\"}");
                    RefreshControlledExplanationUi();
                },
                error =>
                {
                    if (!ControlledExplanationRequestStillCurrent(
                            scenarioId,
                            conflictIndex,
                            candidateRow,
                            candidateCol,
                            recommendationRow,
                            recommendationCol))
                        return;

                    xaiUserIntentEvaluationRequesting = false;
                    xaiAiRecommendationEvaluationRequesting = false;
                    controlledExplanationRetryCount++;
                    float delay = Mathf.Min(5f, Mathf.Max(0.5f, aiSuggestionRetrySeconds) *
                        controlledExplanationRetryCount);
                    controlledExplanationRetryAt = Time.unscaledTime + delay;
                    LogExperimentEvent("controlled_scenario_explanation_retry_scheduled",
                        "{\"scenario_id\":\"" + EscapeLogString(scenarioId) +
                        "\",\"conflict_index\":" + (conflictIndex + 1) +
                        ",\"retry_count\":" + controlledExplanationRetryCount +
                        ",\"retry_delay_seconds\":" + delay.ToString("0.###", CultureInfo.InvariantCulture) +
                        ",\"error\":\"" + EscapeLogString(error) + "\"}");
                    Debug.LogWarning("[Gomoku][Exp2][ControlledScenario] Flask explanation failed; " +
                                     "the AI recommendation phase remains paused and will retry.");
                    UpdateStatusText();
                });
            return;
        }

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

            // /api/evaluate_move generated this text for the AI recommendation
            // while comparing it with the requested user-intent cell. Associate
            // it with the AI marker/card, not with the evaluated candidate cell.
            if (!string.IsNullOrWhiteSpace(res.xai_text))
            {
                xaiTextResponse = res;
                xaiTextCell = xaiAiCell;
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
            }

            UpdateStatusText();
        }, -1f, true);
    }

    private bool ControlledExplanationRequestStillCurrent(
        string scenarioId,
        int conflictIndex,
        int candidateRow,
        int candidateCol,
        int recommendationRow,
        int recommendationCol)
    {
        return controlledScenarioActive &&
               activeControlledScenario != null &&
               string.Equals(activeControlledScenario.scenario_id, scenarioId, StringComparison.Ordinal) &&
               activeControlledConflictTurnIndex == conflictIndex &&
               xaiIntentReady &&
               xaiUserIntentCell.y == candidateRow &&
               xaiUserIntentCell.x == candidateCol &&
               xaiAiCell.y == recommendationRow &&
               xaiAiCell.x == recommendationCol;
    }

    private void RefreshControlledExplanationUi()
    {
        if (ShouldShowXaiMoveMarkers() && xaiUserIntentMarker != null)
        {
            CreateOrUpdateXaiMarker(
                ref xaiUserIntentMarker,
                "SharedXAI_UserIntent",
                xaiUserIntentCell.y,
                xaiUserIntentCell.x,
                xaiUserIntentColor,
                GetUserIntentMarkerSize(),
                BuildUserIntentMarkerDisplayText());
        }

        if (ShouldShowXaiMoveMarkers() && xaiAiMarker != null)
        {
            CreateOrUpdateXaiMarker(
                ref xaiAiMarker,
                "SharedXAI_AIRecommendation",
                xaiAiCell.y,
                xaiAiCell.x,
                GetAiMarkerColor(),
                xaiAiMarkerSize,
                BuildAiMarkerDisplayText());
        }

        if (ShouldShowExplicitXaiFeedback() &&
            xaiPanelText != null &&
            xaiPanel != null &&
            xaiPanel.activeSelf)
        {
            string text = BuildSharedXaiText();
            SetXaiPanelText(text);
            xaiTextShown = !string.IsNullOrWhiteSpace(text);
        }

        UpdateStatusText();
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

        if (forceState.mixedVisualization)
        {
            if (xaiForceFieldMarker != null)
                xaiForceFieldMarker.SetActive(false);
            UpdateMixedForceFields(forceState, pixelsPerCell);
        }
        else
        {
            HideMixedForceVisualizationObjects();
            UpdateSingleForceField(forceState, strength01, pixelsPerCell);
        }

        if (xaiForceVectorMarker == null)
            return;

        Vector2 vectorStartCell = forceState.vectorStartCell;
        Vector2 vectorEndCell = forceState.vectorEndCell;
        float displayedMagnitude = forceState.magnitude;
        Color displayedVectorColor = forceState.vectorColor;
        bool mixedVectorActive = true;
        if (forceState.mixedVisualization)
        {
            Vector2 stylusCell = forceState.vectorStartCell;
            bool insideRepulsive = Vector2.Distance(stylusCell, forceState.repulsiveFieldCenterCell) <=
                                   forceState.repulsiveFieldRadiusCells;
            bool insideAttractive = Vector2.Distance(stylusCell, forceState.attractiveFieldCenterCell) <=
                                   forceState.attractiveFieldRadiusCells;

            // Match the original single-field vectors. Repulsive has visual
            // priority inside its local field; otherwise Attractive is shown
            // while the stylus remains inside the Attractive field.
            if (insideRepulsive)
            {
                Vector2 directionCell = forceState.repulsiveVectorCellDirection.sqrMagnitude > 0.0001f
                    ? forceState.repulsiveVectorCellDirection.normalized
                    : Vector2.right;
                vectorStartCell = forceState.repulsiveFieldCenterCell;
                vectorEndCell = vectorStartCell + directionCell * Mathf.Max(0f, xaiBlockAnchorLeadCells);
                displayedMagnitude = ClampXaiGuidanceForce(forceState.repulsiveForceWorldNewtons).magnitude;
                displayedVectorColor = xaiBlockVectorColor;
            }
            else if (insideAttractive)
            {
                vectorStartCell = stylusCell;
                vectorEndCell = forceState.attractiveFieldCenterCell;
                displayedMagnitude = ClampXaiGuidanceForce(forceState.attractiveForceWorldNewtons).magnitude;
                displayedVectorColor = xaiAttractVectorColor;
            }
            else
            {
                mixedVectorActive = false;
                displayedMagnitude = 0f;
            }
        }

        Vector2 start = CellToAnchoredPosition(vectorStartCell);
        Vector2 end = CellToAnchoredPosition(vectorEndCell);
        float resultThickness = Mathf.Max(8f, xaiForceVectorThickness);
        UpdateForceArrow(
            xaiForceVectorMarker,
            start,
            end,
            mixedVectorActive ? displayedMagnitude : 0f,
            forceState.referenceMagnitude,
            displayedVectorColor,
            resultThickness);

        if (forceState.mixedVisualization)
        {
            if (xaiForceValueLabel != null)
                xaiForceValueLabel.SetActive(false);
            UpdateMixedComponentVectors(forceState, pixelsPerCell);
        }
        else
        {
            if (xaiForceValueLabel != null)
                xaiForceValueLabel.SetActive(false);
            HideMixedComponentVectors();
        }
    }

    private void UpdateSingleForceField(XaiForceState forceState, float strength01, float pixelsPerCell)
    {
        if (xaiForceFieldMarker == null)
            return;

        ConfigureCircularRect(xaiForceFieldMarker, forceState.fieldCenterCell, forceState.fieldRadiusCells, pixelsPerCell);
        CircleGraphic fieldGraphic = xaiForceFieldMarker.GetComponent<CircleGraphic>();
        fieldGraphic.raycastTarget = false;
        Color fieldColor = forceState.fieldColor;
        fieldColor.a = Mathf.Lerp(forceState.fieldColor.a * 0.45f, forceState.fieldColor.a, strength01);
        fieldGraphic.color = fieldColor;
        xaiForceFieldMarker.transform.SetAsFirstSibling();
        xaiForceFieldMarker.SetActive(true);
    }

    private void UpdateMixedForceFields(XaiForceState forceState, float pixelsPerCell)
    {
        EnsureMixedForceFieldMarkers();

        float attractiveMagnitude = ClampXaiGuidanceForce(forceState.attractiveForceWorldNewtons).magnitude;
        float repulsiveMagnitude = ClampXaiGuidanceForce(forceState.repulsiveForceWorldNewtons).magnitude;
        float attractiveStrength = Mathf.Clamp01(attractiveMagnitude / forceState.referenceMagnitude);
        float repulsiveStrength = Mathf.Clamp01(repulsiveMagnitude / forceState.referenceMagnitude);

        if (xaiMixedAttractiveFieldMarker != null)
        {
            ConfigureCircularRect(xaiMixedAttractiveFieldMarker, forceState.attractiveFieldCenterCell,
                forceState.attractiveFieldRadiusCells, pixelsPerCell);
            CircleGraphic circle = xaiMixedAttractiveFieldMarker.GetComponent<CircleGraphic>();
            circle.raycastTarget = false;
            Color color = xaiAttractFieldColor;
            color.a = Mathf.Lerp(xaiAttractFieldColor.a * 0.45f, xaiAttractFieldColor.a, attractiveStrength);
            circle.color = color;
            xaiMixedAttractiveFieldMarker.transform.SetAsFirstSibling();
            xaiMixedAttractiveFieldMarker.SetActive(true);
        }

        if (xaiMixedRepulsiveFieldMarker != null)
        {
            ConfigureCircularRect(xaiMixedRepulsiveFieldMarker, forceState.repulsiveFieldCenterCell,
                forceState.repulsiveFieldRadiusCells, pixelsPerCell);
            CircleGraphic circle = xaiMixedRepulsiveFieldMarker.GetComponent<CircleGraphic>();
            circle.raycastTarget = false;
            Color color = xaiBlockFieldColor;
            color.a = Mathf.Lerp(xaiBlockFieldColor.a * 0.45f, xaiBlockFieldColor.a, repulsiveStrength);
            circle.color = color;
            xaiMixedRepulsiveFieldMarker.transform.SetSiblingIndex(
                Mathf.Min(1, xaiMixedRepulsiveFieldMarker.transform.parent.childCount - 1));
            xaiMixedRepulsiveFieldMarker.SetActive(true);
        }
    }

    private void ConfigureCircularRect(GameObject marker, Vector2 centerCell, float radiusCells, float pixelsPerCell)
    {
        if (marker == null)
            return;

        RectTransform rect = marker.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = CellToAnchoredPosition(centerCell);
        float diameter = Mathf.Max(4f, radiusCells * 2f * pixelsPerCell);
        rect.sizeDelta = new Vector2(diameter, diameter);
    }

    private bool UpdateForceArrow(GameObject marker, Vector2 start, Vector2 end, float magnitude,
        float referenceMagnitude, Color baseColor, float shaftThickness)
    {
        if (marker == null)
            return false;

        Vector2 delta = end - start;
        float length = delta.magnitude;
        if (magnitude <= 0.00001f || length < 1f)
        {
            marker.SetActive(false);
            return false;
        }

        RectTransform vectorRect = marker.GetComponent<RectTransform>();
        vectorRect.anchorMin = new Vector2(0.5f, 0.5f);
        vectorRect.anchorMax = new Vector2(0.5f, 0.5f);
        vectorRect.pivot = new Vector2(0.5f, 0.5f);
        vectorRect.anchoredPosition = (start + end) * 0.5f;
        float arrowHeadHeight = Mathf.Max(30f, shaftThickness * 2.8f);
        vectorRect.sizeDelta = new Vector2(length, arrowHeadHeight);
        vectorRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);

        float strength01 = Mathf.Clamp01(magnitude / Mathf.Max(0.0001f, referenceMagnitude));
        Color vectorColor = baseColor;
        vectorColor.a = Mathf.Lerp(baseColor.a * 0.35f, baseColor.a, strength01);

        ArrowGraphic arrowGraphic = marker.GetComponent<ArrowGraphic>();
        arrowGraphic.shaftThickness = shaftThickness;
        arrowGraphic.headLength = Mathf.Min(length * 0.45f, Mathf.Max(34f, arrowHeadHeight * 1.08f));
        arrowGraphic.color = vectorColor;
        arrowGraphic.raycastTarget = false;
        arrowGraphic.SetVerticesDirty();

        marker.transform.SetAsLastSibling();
        marker.SetActive(true);
        return true;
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

    private void EnsureMixedForceFieldMarkers()
    {
        if (unityBoard == null || unityBoard.stonesParent == null)
            return;

        if (xaiMixedAttractiveFieldMarker != null &&
            xaiMixedAttractiveFieldMarker.GetComponent<CircleGraphic>() == null)
        {
            Destroy(xaiMixedAttractiveFieldMarker);
            xaiMixedAttractiveFieldMarker = null;
        }

        if (xaiMixedAttractiveFieldMarker == null)
        {
            xaiMixedAttractiveFieldMarker = new GameObject(
                "SharedXAI_MixedAttractiveField",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(CircleGraphic));
            xaiMixedAttractiveFieldMarker.transform.SetParent(unityBoard.stonesParent, false);
        }

        if (xaiMixedRepulsiveFieldMarker == null)
        {
            xaiMixedRepulsiveFieldMarker = new GameObject(
                "SharedXAI_MixedRepulsiveField",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(CircleGraphic));
            xaiMixedRepulsiveFieldMarker.transform.SetParent(unityBoard.stonesParent, false);
        }
    }

    private void UpdateForceValueLabel(Vector2 arrowEnd, float magnitudeNewtons, bool visible)
    {
        if (!visible)
        {
            if (xaiForceValueLabel != null)
                xaiForceValueLabel.SetActive(false);
            return;
        }

        if (xaiForceValueLabel == null)
        {
            xaiForceValueLabel = new GameObject(
                "SharedXAI_CommandForceValue",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Text),
                typeof(Outline));
            xaiForceValueLabel.transform.SetParent(unityBoard.stonesParent, false);

            Text text = xaiForceValueLabel.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 19;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            Outline outline = xaiForceValueLabel.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);
        }

        RectTransform rect = xaiForceValueLabel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = arrowEnd + new Vector2(0f, 26f);
        rect.sizeDelta = new Vector2(110f, 32f);
        rect.localRotation = Quaternion.identity;

        Text valueText = xaiForceValueLabel.GetComponent<Text>();
        valueText.color = xaiMixedResultantVectorColor;
        valueText.text = magnitudeNewtons.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " N";
        xaiForceValueLabel.transform.SetAsLastSibling();
        xaiForceValueLabel.SetActive(true);
    }

    private void UpdateMixedComponentVectors(XaiForceState forceState, float pixelsPerCell)
    {
        if (!showMixedForceComponentVectors)
        {
            HideMixedComponentVectors();
            return;
        }

        EnsureMixedComponentVectorMarkers();
        Vector2 start = CellToAnchoredPosition(forceState.vectorStartCell);
        float maxLengthPixels = Mathf.Max(0.1f, xaiMixedResultantMaxLengthCells) * pixelsPerCell;
        float reference = Mathf.Max(0.0001f, forceState.referenceMagnitude);
        float attractiveLength = Mathf.Clamp01(forceState.attractiveForceWorldNewtons.magnitude / reference) * maxLengthPixels;
        float repulsiveLength = Mathf.Clamp01(forceState.repulsiveForceWorldNewtons.magnitude / reference) * maxLengthPixels;

        UpdateForceArrow(
            xaiMixedAttractiveVectorMarker,
            start,
            start + forceState.attractiveVectorCellDirection * attractiveLength,
            forceState.attractiveForceWorldNewtons.magnitude,
            reference,
            xaiAttractVectorColor,
            Mathf.Max(5f, xaiForceVectorThickness * 0.75f));
        UpdateForceArrow(
            xaiMixedRepulsiveVectorMarker,
            start,
            start + forceState.repulsiveVectorCellDirection * repulsiveLength,
            forceState.repulsiveForceWorldNewtons.magnitude,
            reference,
            xaiBlockVectorColor,
            Mathf.Max(5f, xaiForceVectorThickness * 0.75f));
    }

    private void EnsureMixedComponentVectorMarkers()
    {
        if (unityBoard == null || unityBoard.stonesParent == null)
            return;

        if (xaiMixedAttractiveVectorMarker == null)
        {
            xaiMixedAttractiveVectorMarker = new GameObject(
                "SharedXAI_DebugAttractiveVector",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(ArrowGraphic));
            xaiMixedAttractiveVectorMarker.transform.SetParent(unityBoard.stonesParent, false);
        }

        if (xaiMixedRepulsiveVectorMarker == null)
        {
            xaiMixedRepulsiveVectorMarker = new GameObject(
                "SharedXAI_DebugRepulsiveVector",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(ArrowGraphic));
            xaiMixedRepulsiveVectorMarker.transform.SetParent(unityBoard.stonesParent, false);
        }
    }

    private void HideMixedComponentVectors()
    {
        if (xaiMixedAttractiveVectorMarker != null)
            xaiMixedAttractiveVectorMarker.SetActive(false);
        if (xaiMixedRepulsiveVectorMarker != null)
            xaiMixedRepulsiveVectorMarker.SetActive(false);
    }

    private void HideMixedForceVisualizationObjects()
    {
        if (xaiMixedAttractiveFieldMarker != null)
            xaiMixedAttractiveFieldMarker.SetActive(false);
        if (xaiMixedRepulsiveFieldMarker != null)
            xaiMixedRepulsiveFieldMarker.SetActive(false);
    }

    private void ClearXaiForceVisualization()
    {
        if (xaiForceFieldMarker != null)
            Destroy(xaiForceFieldMarker);

        if (xaiForceVectorMarker != null)
            Destroy(xaiForceVectorMarker);

        if (xaiMixedAttractiveFieldMarker != null)
            Destroy(xaiMixedAttractiveFieldMarker);

        if (xaiMixedRepulsiveFieldMarker != null)
            Destroy(xaiMixedRepulsiveFieldMarker);

        if (xaiMixedAttractiveVectorMarker != null)
            Destroy(xaiMixedAttractiveVectorMarker);

        if (xaiMixedRepulsiveVectorMarker != null)
            Destroy(xaiMixedRepulsiveVectorMarker);

        if (xaiForceValueLabel != null)
            Destroy(xaiForceValueLabel);

        xaiForceFieldMarker = null;
        xaiForceVectorMarker = null;
        xaiMixedAttractiveFieldMarker = null;
        xaiMixedRepulsiveFieldMarker = null;
        xaiMixedAttractiveVectorMarker = null;
        xaiMixedRepulsiveVectorMarker = null;
        xaiForceValueLabel = null;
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
        xaiTimeoutText.text = $"남은 시간  {remainingSeconds}초";
        PositionXaiTimeoutPanel();
        xaiTimeoutPanel.SetActive(true);
        if (!wasVisible)
            LogExperimentEvent("ui_visibility_changed", "{\"element\":\"timeout_timer\",\"visible\":true,\"remaining_seconds\":" + remainingSeconds + "}");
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
        if (xaiTimeoutPanel != null && !xaiTimeoutCountdownVisible)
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

        string legend =
            "<b>화면 안내</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiUserIntentColor)}>●</color></size> <b>내가 선택한 수</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiAiColor)}>●</color></size> <b>AI 추천 수 + 신뢰도 (%)</b>";

        if (ShouldShowXaiForceVisualization())
        {
            bool mixed = xaiHapticFeedbackMode == XaiHapticFeedbackMode.Mixed;
            if (mixed)
            {
                Color attractiveLegend = xaiAttractVectorColor;
                attractiveLegend.a = 0.9f;
                Color repulsiveLegend = xaiBlockFieldColor;
                repulsiveLegend.a = 0.65f;
                legend +=
                    "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(attractiveLegend)}>○</color> <color=#{ColorUtility.ToHtmlStringRGBA(repulsiveLegend)}>●</color></size> <b>힘 작용 범위</b>" +
                    "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(xaiAttractVectorColor)}>→</color> <color=#{ColorUtility.ToHtmlStringRGBA(xaiBlockVectorColor)}>→</color></size> <b>힘 방향</b>";
            }
            else
            {
                Color fieldColor = IsXaiBlockForceMode() ? xaiBlockFieldColor : xaiAttractFieldColor;
                Color vectorColor = IsXaiBlockForceMode() ? xaiBlockVectorColor : xaiAttractVectorColor;
                fieldColor.a = 0.55f;
                legend +=
                    "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(fieldColor)}>●</color></size> <b>힘 작용 범위</b>" +
                    "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(vectorColor)}>→</color></size> <b>힘 방향</b>";
            }
        }

        legendText.text = legend;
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
        bool previousVisible = xaiWinRatePanel != null && xaiWinRatePanel.activeSelf;
        if (xaiWinRatePanel != null)
            xaiWinRatePanel.SetActive(visible);

        if (xaiPanel != null)
            xaiPanel.SetActive(visible && ShouldShowExplicitXaiFeedback());

        if (xaiLegendPanel != null)
            xaiLegendPanel.SetActive(visible);

        bool timeoutMessageActive = xaiTimeoutMessageHideAt > Time.unscaledTime;
        if (xaiTimeoutPanel != null && !xaiTimeoutCountdownVisible && !timeoutMessageActive)
            xaiTimeoutPanel.SetActive(false);

        if (previousVisible != visible)
            LogExperimentEvent("ui_visibility_changed",
                "{\"element\":\"xai_information_group\",\"visible\":" + (visible ? "true" : "false") +
                ",\"confidence_card\":" + (visible ? "true" : "false") + "}");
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
        float panelHeight = ShouldShowXaiForceVisualization()
            ? xaiHapticFeedbackMode == XaiHapticFeedbackMode.Mixed ? 224f : 190f
            : 116f;
        rect.sizeDelta = new Vector2(GetXaiSidebarWidth(), panelHeight);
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
            explanation = xaiAiRecommendationEvaluationRequesting || xaiUserIntentEvaluationRequesting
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
        physicalConflictPhase = PhysicalConflictPhase.None;
        sharedDecisionInputChannel = "unknown";
        xaiTextShown = false;
        xaiUserIntentCell = new Vector2Int(-1, -1);
        xaiAiRecommendationEvaluation = null;
        xaiAiRecommendationEvaluationRequesting = false;
        xaiUserIntentEvaluation = null;
        xaiUserIntentEvaluationRequesting = false;
        controlledExplanationRetryAt = 0f;
        controlledExplanationRetryCount = 0;
        xaiConflictStartedAt = 0f;
        xaiTimeoutWarningShown = false;
        xaiTimeoutCountdownVisible = false;
        xaiIntentSelectedAt = 0f;
        userIntentPreviewStartedAt = 0f;
        aiIntentMotionStartedAt = 0f;
        aiIntentMotionCompletedAt = 0f;
        xaiForcePeak = 0f;
        xaiCurrentSpringMagnitude = 0f;
        xaiCommandWorldNewtons = Vector3.zero;
        xaiEquivalentSpringAnchorWorld = Vector3.zero;
        xaiAttractiveSettled = false;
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
        {
            DisableXaiFeedbackForce();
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
            ",\"ai_intent_motion_ms\":" + Mathf.RoundToInt(aiIntentMotionMs) +
            ",\"feedback_decision_ms\":" + Mathf.RoundToInt(feedbackDecisionMs) +
            ",\"physical_coupling\":\"" + EscapeLogString(GetHapticCondition()) + "\"" +
            ",\"haptic_feedback\":\"" + EscapeLogString(GetXaiHapticFeedbackModeLabel().ToLowerInvariant()) + "\"" +
            ",\"final_input_channel\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\"" +
            ",\"override_force_peak_n\":" + xaiForcePeak.ToString("0.###") +
            ",\"force_summary_available\":" + (hapticSummary.hasSamples ? "true" : "false") +
            ",\"force_sample_count\":" + hapticSummary.sampleCount +
            ",\"force_impulse_Ns\":" + hapticSummary.forceImpulseNs.ToString("0.######") +
            ",\"actual_force_impulse_Ns\":" + hapticSummary.actualForceImpulseNs.ToString("0.######") +
            ",\"force_max_N\":" + hapticSummary.maxForceN.ToString("0.######") +
            ",\"force_mean_N\":" + hapticSummary.meanForceN.ToString("0.######") +
            ",\"force_dwell_time_ms\":" + hapticSummary.dwellTimeMs.ToString("0.###") +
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

    private Vector2 ProjectWorldForceOntoBoard(Vector3 worldForce)
    {
        Vector3 boardRight = ((corners[1] - corners[0]) + (corners[2] - corners[3])) * 0.5f;
        Vector3 boardUp = ((corners[3] - corners[0]) + (corners[2] - corners[1])) * 0.5f;
        if (boardRight.sqrMagnitude <= 0.00000001f || boardUp.sqrMagnitude <= 0.00000001f)
            return Vector2.zero;

        return new Vector2(
            Vector3.Dot(worldForce, boardRight.normalized),
            Vector3.Dot(worldForce, boardUp.normalized));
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

    private void StartPhysicalConflictAiIntentMotion()
    {
        DisableXaiFeedbackForce();

        if (controlledScenarioActive && inputMode == 0)
        {
            physicalConflictPhase = PhysicalConflictPhase.ExpressingAiIntent;
            aiIntentMotionStartedAt = Time.unscaledTime;
            aiIntentMotionCompletedAt = 0f;
            LogExperimentEvent("ai_intent_motion_started",
                "{\"coupling\":\"none\",\"user_row\":" + xaiUserIntentCell.y +
                ",\"user_col\":" + xaiUserIntentCell.x + ",\"ai_row\":" + xaiAiCell.y +
                ",\"ai_col\":" + xaiAiCell.x + ",\"motion_path\":\"visual_only_no_coupling\"}");
            CompletePhysicalConflictAiIntentMotion("visual_only_no_coupling");
            return;
        }

        if (hapticPlugin == null)
        {
            physicalConflictPhase = PhysicalConflictPhase.ExpressingAiIntent;
            aiIntentMotionStartedAt = Time.unscaledTime;
            Debug.LogWarning("[Gomoku][Exp2] AI-intent motion cannot run because no HapticPlugin is assigned.");
            CompletePhysicalConflictAiIntentMotion("device_unavailable");
            return;
        }

        bool startingFromIdleHover = inputMode == 1 && remoteIdleHoverActive;
        physicalConflictPhase = PhysicalConflictPhase.ExpressingAiIntent;
        aiIntentMotionStartedAt = Time.unscaledTime;
        aiIntentMotionCompletedAt = 0f;
        aiIntentArrivalDetectedAt = -1f;
        aiIntentArrivalLogged = false;
        xaiConflictStartedAt = 0f;
        remoteControlActive = true;
        remoteIdleHoverActive = false;
        remoteDecisionHoverActive = false;
        remoteFinalDecisionHoverActive = false;
        remoteReturnToIdleActive = false;
        remoteMotionTimeoutLogged = false;
        remoteAbsoluteTimeoutLogged = false;
        remotePlanarAnchorCorrectionWorld = Vector3.zero;
        remoteNormalAnchorCorrection = 0f;
        remoteSurfaceSearchStarted = false;
        remoteSurfaceSearchLimitLogged = false;
        remoteSurfaceContactObserved = false;
        remoteSurfaceContactPhysicallyConfirmed = false;
        remoteSurfaceFallbackRetract = false;
        remoteSurfaceSearchDepth = 0f;
        remoteSurfaceContactTimer = 0f;
        remoteSurfaceSearchLimitReachedAt = 0f;
        remoteSurfaceHoldTipWorld = Vector3.zero;
        remoteSurfaceHoldAnchorWorld = Vector3.zero;
        remoteControlStartedAt = Time.unscaledTime;
        remoteStableTimer = 0f;
        sharedAiIntentSpringSettled = false;
        remoteAnchorWorld = stylusTip != null ? GetHapticTipWorldPosition() : assistTargetWorld;
        if (!startingFromIdleHover || !remoteBoardNormalLocked || remoteBoardNormalWorld.sqrMagnitude < 0.5f)
        {
            remoteBoardNormalWorld = GetBoardNormalFacingStylus(assistTargetCell, assistTargetWorld);
            remoteBoardNormalLocked = true;
        }
        else
        {
            // Once the physical display side has been established, never infer
            // it again from the stylus position. The real touch surface can lie
            // behind the saved board plane, which made the next turn flip the
            // normal and command the pen back down into the display.
            remoteBoardNormalWorld.Normalize();
        }
        if (inputMode == 1)
        {
            Vector3 currentSurfaceWorld = ProjectStylusPositionOntoBoardSurface(remoteAnchorWorld);
            float hoverHeight = GetRemoteHoverHeight();
            float physicalSurfaceOffset = remotePhysicalSurfaceOffsetValid
                ? remotePhysicalSurfaceNormalOffset
                : 0f;
            remoteLiftTargetWorld = currentSurfaceWorld + remoteBoardNormalWorld * hoverHeight;
            remoteHoverTargetWorld = assistTargetWorld +
                                     remoteBoardNormalWorld * (hoverHeight + physicalSurfaceOffset);
            remoteDecisionHoverTargetWorld = assistTargetWorld +
                                             remoteBoardNormalWorld *
                                             (GetRemoteDecisionHoverHeight() + physicalSurfaceOffset);
            remoteSpringTargetWorld = GetRemoteTravelAnchorTarget(
                startingFromIdleHover ? remoteHoverTargetWorld : remoteLiftTargetWorld);
            SetRemoteMotionStage(startingFromIdleHover ? RemoteMotionStage.HoverTravel : RemoteMotionStage.Lift);
        }
        else
        {
            // Held-stylus conditions express the AI cell without pushing through
            // the display. Remote Control keeps its intentional contact/retract path.
            remoteSpringTargetWorld = assistTargetWorld +
                                      remoteBoardNormalWorld * Mathf.Max(0.001f, physicalConflictTargetClearance);
            remoteMotionStage = RemoteMotionStage.None;
        }
        EnableAssistSpring(
            remoteAnchorWorld,
            inputMode == 1 ? remoteStageStartSpringMagnitude : remoteSpringMagnitude);
        LogExperimentEvent("ai_intent_motion_started",
            "{\"coupling\":\"" + EscapeLogString(GetHapticCondition()) + "\",\"user_row\":" + xaiUserIntentCell.y +
            ",\"user_col\":" + xaiUserIntentCell.x + ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x +
            ",\"motion_path\":\"" + (inputMode == 1 ? "idle_50mm_travel_50mm_descend_until_display_contact_dwell_500ms_retract_50mm" : "direct") + "\"" +
            ",\"hover_height_mm\":" + (inputMode == 1 ? GetRemoteHoverHeight() * 1000f : 0f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"decision_hover_height_mm\":" + (inputMode == 1 ? GetRemoteDecisionHoverHeight() * 1000f : 0f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"surface_dwell_ms\":" + (inputMode == 1 ? Mathf.RoundToInt(Mathf.Max(0.25f, remoteSurfaceDwellSeconds) * 1000f) : 0) +
            ",\"physical_contact_required\":" + (inputMode == 1 && remoteRequirePhysicalSurfaceContact ? "true" : "false") +
            ",\"surface_search_max_depth_mm\":" + (inputMode == 1 ? Mathf.Max(0f, remoteSurfaceSearchMaxDepth) * 1000f : 0f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"physical_surface_offset_cached\":" + (inputMode == 1 && remotePhysicalSurfaceOffsetValid ? "true" : "false") +
            ",\"physical_surface_normal_offset_mm\":" + (inputMode == 1 ? remotePhysicalSurfaceNormalOffset * 1000f : 0f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"mid_air_target_x\":" + (inputMode == 1 ? remoteHoverTargetWorld.x : 0f).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"mid_air_target_y\":" + (inputMode == 1 ? remoteHoverTargetWorld.y : 0f).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"mid_air_target_z\":" + (inputMode == 1 ? remoteHoverTargetWorld.z : 0f).ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"press_depth_mm\":0" +
            ",\"normal_target_clearance_mm\":" + ((inputMode == 1 ? GetRemoteDecisionHoverHeight() : Mathf.Max(0.001f, physicalConflictTargetClearance)) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"normal_motion_scale\":" + (inputMode == 1 ? 1f : Mathf.Clamp01(physicalConflictNormalMotionScale)).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");

        string instruction = inputMode == 1
            ? "leave the stylus free"
            : inputMode == 2
                ? "hold the stylus with the left hand"
                : "hold and resist with the stylus hand";
        Debug.Log($"[Gomoku][Exp2] {GetInputModeLabel()} AI-intent motion started; {instruction} while it moves to row={xaiAiCell.y}, col={xaiAiCell.x}.");
    }

    private void UpdatePhysicalConflictAiIntentMotion()
    {
        if (!IsSharedXaiMode() || !xaiConflictActive ||
            physicalConflictPhase != PhysicalConflictPhase.ExpressingAiIntent ||
            !remoteControlActive || stylusTip == null || unityBoard == null)
            return;

        if (unityBoard.gameStatus != "Playing")
        {
            ClearAssistMove();
            return;
        }

        if (inputMode == 1)
        {
            UpdateRemoteControlStagedMotion();
            return;
        }

        UpdateRemoteSpringAnchor(remoteSpringTargetWorld, remoteAnchorSpeed, remoteSpringMagnitude, true);

        Vector3 stylusOffsetFromSurface = GetHapticTipWorldPosition() - assistTargetWorld;
        float signedNormalDistance = Vector3.Dot(stylusOffsetFromSurface, remoteBoardNormalWorld);
        Vector3 planarOffset = stylusOffsetFromSurface - remoteBoardNormalWorld * signedNormalDistance;
        float cellWorldSize = GetCalibratedCellWorldSize();
        float planarDistanceCells = WorldDistanceToCellDistance(planarOffset.magnitude, cellWorldSize);
        float planarToleranceCells = Mathf.Max(0.1f, physicalConflictArrivalToleranceCells);
        float targetNormalClearance = Mathf.Max(0.001f, physicalConflictTargetClearance);
        float normalError = signedNormalDistance - targetNormalClearance;
        float normalTolerance = Mathf.Max(physicalConflictArrivalNormalTolerance, remotePlaceDistance);
        bool actualTipReached = planarDistanceCells <= planarToleranceCells &&
                                Mathf.Abs(normalError) <= normalTolerance;

        // Match Exp1 exactly: arrival is based only on the physical tip entering
        // the visible AI-cell region. Once entered, latch it and hold position
        // control for the configured dwell even if the user subsequently resists.
        if (actualTipReached && aiIntentArrivalDetectedAt < 0f)
        {
            aiIntentArrivalDetectedAt = Time.unscaledTime;
            aiIntentArrivalLogged = true;
            LogExperimentEvent("ai_intent_position_arrived",
                "{\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x +
                ",\"planar_error_cells\":" + planarDistanceCells.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"planar_tolerance_cells\":" + planarToleranceCells.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"normal_error_mm\":" + (Mathf.Abs(normalError) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"normal_tolerance_mm\":" + (normalTolerance * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"dwell_ms\":" + Mathf.RoundToInt(Mathf.Max(0f, physicalConflictAiIntentDwellSeconds) * 1000f) + "}");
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

        if (Time.unscaledTime - remoteControlStartedAt > remoteMaxMoveSeconds)
        {
            Debug.LogWarning($"[Gomoku][Exp2] AI-intent motion did not settle within {remoteMaxMoveSeconds:F1}s; remaining board-normal distance={Mathf.Abs(signedNormalDistance) * 1000f:0.0} mm.");
            CompletePhysicalConflictAiIntentMotion("timeout");
        }
    }

    private void UpdateRemoteControlStagedMotion()
    {
        Vector3 desiredTipTarget;
        Vector3 anchorTarget;
        float anchorSpeed;
        float springMagnitude;

        switch (remoteMotionStage)
        {
            case RemoteMotionStage.Lift:
                desiredTipTarget = remoteLiftTargetWorld;
                anchorTarget = GetRemoteTravelAnchorTarget(desiredTipTarget);
                anchorSpeed = remoteAnchorSpeed;
                springMagnitude = remoteSpringMagnitude;
                break;
            case RemoteMotionStage.HoverTravel:
                desiredTipTarget = remoteHoverTargetWorld;
                anchorTarget = GetRemoteTravelAnchorTarget(desiredTipTarget);
                anchorSpeed = remoteAnchorSpeed;
                springMagnitude = remoteSpringMagnitude;
                break;
            case RemoteMotionStage.Descend:
                // The four-corner board plane and the FK tip calibration can retain
                // a device-specific normal offset. S22 showed the virtual anchor at
                // its nominal target while touch_contact remained 0. Once the
                // nominal plane is reached, search a bounded distance toward the
                // real display and stop on actual screen contact.
                desiredTipTarget = remoteSurfaceContactObserved
                    ? remoteSurfaceHoldTipWorld
                    : remoteDecisionHoverTargetWorld - remoteBoardNormalWorld * remoteSurfaceSearchDepth;
                anchorTarget = remoteSurfaceContactObserved
                    ? remoteSurfaceHoldAnchorWorld
                    : GetRemoteDecisionDescentAnchorTarget(desiredTipTarget);
                anchorSpeed = Mathf.Max(0.005f, remoteDescentSpeed);
                // Keep a stable descent stiffness until the real tip reaches
                // the calibrated above-display pose. The former near-target taper
                // weakened the spring before gravity sag was compensated and
                // made the tip stall below the requested mid-air height.
                springMagnitude = Mathf.Min(
                    remoteSpringMagnitude,
                    Mathf.Max(0.001f, remoteDescentSpringMagnitude));
                break;
            case RemoteMotionStage.Retract:
                desiredTipTarget = remoteHoverTargetWorld;
                anchorTarget = GetRemoteIdleAnchorTarget(desiredTipTarget);
                anchorSpeed = Mathf.Max(0.005f, remoteReturnToIdleSpeed);
                springMagnitude = Mathf.Max(0.001f, remoteSpringMagnitude);
                break;
            default:
                CompletePhysicalConflictAiIntentMotion("invalid_remote_stage");
                return;
        }

        Vector3 tipWorld = GetHapticTipWorldPosition();
        Vector3 actualError = tipWorld - desiredTipTarget;
        float actualHeightErrorSigned = Vector3.Dot(actualError, remoteBoardNormalWorld);
        Vector3 actualPlanarError = actualError - remoteBoardNormalWorld * actualHeightErrorSigned;

        // The fixed spring anchor can leave a repeatable physical XY offset
        // because of gravity, linkage friction, or calibration residuals. Once
        // the base anchor is close to the AI cell, integrate that measured
        // error into a bounded planar trim. This makes the real stylus tip—not
        // merely the virtual anchor—arrive at the 50 mm AI hover coordinate.
        bool freezeContactAnchor = remoteMotionStage == RemoteMotionStage.Descend &&
                                   remoteSurfaceContactObserved;
        if (!freezeContactAnchor &&
            (remoteMotionStage == RemoteMotionStage.HoverTravel ||
             remoteMotionStage == RemoteMotionStage.Descend ||
             remoteMotionStage == RemoteMotionStage.Retract))
        {
            float correctionStartDistance = Mathf.Max(0.01f, remoteBrakeDistance);
            if (Vector3.Distance(remoteAnchorWorld, anchorTarget) <= correctionStartDistance)
            {
                remotePlanarAnchorCorrectionWorld -= actualPlanarError *
                    Mathf.Max(0.1f, remotePlanarCorrectionGain) * Time.unscaledDeltaTime;
                remotePlanarAnchorCorrectionWorld = Vector3.ClampMagnitude(
                    remotePlanarAnchorCorrectionWorld,
                    Mathf.Max(0f, remoteMaxPlanarAnchorCorrection));
            }
            anchorTarget += remotePlanarAnchorCorrectionWorld;
        }
        else if (!freezeContactAnchor)
        {
            remotePlanarAnchorCorrectionWorld = Vector3.zero;
        }

        // The detected physical display surface can be offset from the stored
        // four-corner plane. An unheld stylus can also settle below a fixed
        // anchor because of gravity. Apply normal-axis closed-loop trim both
        // at the non-contact decision hover and during Retract so the real tip,
        // not only the virtual anchor, reaches the requested clearance.
        bool needsNormalTrim = remoteMotionStage == RemoteMotionStage.Retract ||
                               (remoteMotionStage == RemoteMotionStage.Descend &&
                                !remoteRequirePhysicalSurfaceContact);
        if (needsNormalTrim)
        {
            float correctionStartDistance = remoteMotionStage == RemoteMotionStage.Descend
                ? Mathf.Max(0.01f, remoteDescentBrakeDistance)
                : Mathf.Max(0.01f, remoteBrakeDistance);
            // Do not move the endpoint while the visible descent/retract is
            // still in progress. S36 showed that integrating normal correction
            // from 20 mm away made the endpoint crawl for ~2.3 s after the tip
            // had already passed the requested 5 mm pose. Feed-forward handles
            // gravity during travel; this integral is only a final trim.
            Vector3 correctedNormalTarget = anchorTarget +
                                            remoteBoardNormalWorld * remoteNormalAnchorCorrection;
            bool baseAnchorSettled = Vector3.Distance(remoteAnchorWorld, correctedNormalTarget) <=
                                     Mathf.Max(0.001f, remoteStageArrivalDistance);
            if (baseAnchorSettled && Mathf.Abs(actualHeightErrorSigned) <= correctionStartDistance)
            {
                remoteNormalAnchorCorrection -= actualHeightErrorSigned *
                    Mathf.Max(0.1f, remoteNormalCorrectionGain) * Time.unscaledDeltaTime;
                remoteNormalAnchorCorrection = Mathf.Clamp(
                    remoteNormalAnchorCorrection,
                    -Mathf.Max(0f, remoteMaxNormalAnchorCorrection),
                    Mathf.Max(0f, remoteMaxNormalAnchorCorrection));
            }

            anchorTarget += remoteBoardNormalWorld * remoteNormalAnchorCorrection;
        }

        remoteSpringTargetWorld = anchorTarget;
        // Lead compensation deliberately stays off in staged Remote motion.
        // It can move the anchor past the target and cause target-area chatter.
        UpdateRemoteSpringAnchor(anchorTarget, anchorSpeed, springMagnitude, false);

        float stageArrival = Mathf.Max(0.001f, remoteStageArrivalDistance);
        bool anchorReached = Vector3.Distance(remoteAnchorWorld, anchorTarget) <= stageArrival;
        // HoverTravel and Descend must remain tightly centered over the AI cell.
        // Retract is already back at the safe 50 mm viewing height and must use
        // the same broader tolerance as the existing idle/return logic. S69
        // reached the correct height with only 3.519 mm planar error, but the
        // former 3 mm AI-cell tolerance kept final touch locked indefinitely.
        float planarTolerance = remoteMotionStage == RemoteMotionStage.HoverTravel ||
                                remoteMotionStage == RemoteMotionStage.Descend
            ? Mathf.Max(0.001f, Mathf.Min(remoteMidAirPlanarTolerance, remoteHoverTravelPlanarTolerance))
            : Mathf.Max(0.002f, remoteMidAirPlanarTolerance);
        float heightTolerance = remoteMotionStage == RemoteMotionStage.Descend
            ? Mathf.Max(0.001f, remoteLandingDistance)
            : Mathf.Max(0.002f, remoteMidAirHeightTolerance);
        bool actualTipReached = actualPlanarError.magnitude <= planarTolerance &&
                                Mathf.Abs(actualHeightErrorSigned) <= heightTolerance;

        // Every stage advances only after the calibrated real tip—not merely
        // the virtual spring anchor—has reached its requested mid-air pose.
        if (remoteMotionStage == RemoteMotionStage.Lift && anchorReached && actualTipReached)
        {
            LogRemotePhysicalArrival("lift", actualPlanarError.magnitude, actualHeightErrorSigned, anchorTarget);
            SetRemoteMotionStage(RemoteMotionStage.HoverTravel);
            return;
        }

        if (remoteMotionStage == RemoteMotionStage.HoverTravel)
        {
            // Confirm the physical 50 mm AI coordinate briefly, then descend
            // immediately to the display surface. This is stability checking,
            // not the visible configured AI-intent dwell.
            remoteStableTimer = anchorReached && actualTipReached
                ? remoteStableTimer + Time.unscaledDeltaTime
                : 0f;
            if (remoteStableTimer >= Mathf.Max(0.05f, Mathf.Min(0.15f, remoteLandingStableSeconds)))
            {
                LogRemotePhysicalArrival("hover_travel", actualPlanarError.magnitude, actualHeightErrorSigned, anchorTarget);
                SetRemoteMotionStage(RemoteMotionStage.Descend);
                return;
            }
        }

        if (remoteMotionStage == RemoteMotionStage.Descend)
        {
            Vector3 nominalSurfaceError = tipWorld - remoteDecisionHoverTargetWorld;
            float nominalSurfaceHeightError = Vector3.Dot(nominalSurfaceError, remoteBoardNormalWorld);
            Vector3 nominalSurfacePlanarError = nominalSurfaceError - remoteBoardNormalWorld * nominalSurfaceHeightError;
            float nominalAnchorError = Vector3.Distance(
                remoteAnchorWorld,
                GetRemoteDecisionDescentAnchorTarget(remoteDecisionHoverTargetWorld) + remotePlanarAnchorCorrectionWorld);

            if (!remoteSurfaceContactObserved)
            {
                bool nominalAnchorReached = nominalAnchorError <= stageArrival;
                if (!remoteSurfaceSearchStarted && nominalAnchorReached)
                {
                    remoteSurfaceSearchStarted = true;
                    LogExperimentEvent("remote_surface_contact_search_started",
                        "{\"nominal_height_mm\":0" +
                        ",\"touch_contact\":" + (IsTouchContactActive() ? "true" : "false") +
                        ",\"measured_tip_offset_from_plane_mm\":" + (nominalSurfaceHeightError * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"max_search_depth_mm\":" + (Mathf.Max(0f, remoteSurfaceSearchMaxDepth) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
                }

                // In above-display mode, touch input must never advance the
                // Remote motion state. S35 showed incidental screen contact
                // incorrectly taking the legacy contact branch even though
                // remoteRequirePhysicalSurfaceContact was false.
                bool physicalContact = remoteRequirePhysicalSurfaceContact && IsTouchContactActive();
                bool centeredAtAiCell = nominalSurfacePlanarError.magnitude <= planarTolerance;
                // After one confirmed contact, the saved physical-surface offset
                // is a valid fallback for intermittent touchscreen detection.
                // The current S68 failure reached this cached surface within
                // 1.8 mm but stayed locked because touch_contact remained false.
                bool cachedSurfacePoseReached = remoteRequirePhysicalSurfaceContact &&
                                                !physicalContact &&
                                                remotePhysicalSurfaceOffsetValid &&
                                                remoteSurfaceSearchStarted &&
                                                centeredAtAiCell &&
                                                Mathf.Abs(nominalSurfaceHeightError) <= heightTolerance;
                bool surfaceContactAccepted = physicalContact || cachedSurfacePoseReached;
                remoteSurfaceContactTimer = surfaceContactAccepted && centeredAtAiCell
                    ? remoteSurfaceContactTimer + Time.unscaledDeltaTime
                    : 0f;

                if (remoteSurfaceContactTimer >= Mathf.Max(0.02f, remoteSurfaceContactStableSeconds))
                {
                    remoteSurfaceContactObserved = true;
                    remoteSurfaceContactPhysicallyConfirmed = physicalContact;
                    remoteSurfaceHoldTipWorld = tipWorld;
                    remoteSurfaceHoldAnchorWorld = remoteAnchorWorld;
                    if (physicalContact)
                    {
                        float previousSurfaceOffset = remotePhysicalSurfaceOffsetValid
                            ? remotePhysicalSurfaceNormalOffset
                            : 0f;
                        remotePhysicalSurfaceNormalOffset = previousSurfaceOffset + nominalSurfaceHeightError;
                    }
                    remotePhysicalSurfaceOffsetValid = true;
                    SetRemoteRetractTargetFromPhysicalContact();
                    remoteStableTimer = 0f;

                    LogRemotePhysicalArrival("surface_0mm", nominalSurfacePlanarError.magnitude, nominalSurfaceHeightError, remoteSurfaceHoldAnchorWorld);
                    LogExperimentEvent("remote_surface_contact_detected",
                        "{\"logical_height_mm\":0" +
                        ",\"touch_contact\":" + (physicalContact ? "true" : "false") +
                        ",\"detection_basis\":\"" + (physicalContact ? "touch_input" : "cached_surface_pose") + "\"" +
                        ",\"search_depth_mm\":" + (remoteSurfaceSearchDepth * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"residual_height_error_mm\":" + (nominalSurfaceHeightError * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"physical_surface_normal_offset_mm\":" + (remotePhysicalSurfaceNormalOffset * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"retract_target_basis\":\"physical_contact_plus_50mm\"" +
                        ",\"retract_target_x\":" + remoteHoverTargetWorld.x.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"retract_target_y\":" + remoteHoverTargetWorld.y.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"retract_target_z\":" + remoteHoverTargetWorld.z.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"touches_ignored\":true}");
                    LogExperimentEvent("remote_surface_dwell_started",
                        "{\"height_mm\":0,\"dwell_ms\":" + Mathf.RoundToInt(Mathf.Max(0.25f, remoteSurfaceDwellSeconds) * 1000f) +
                        ",\"physical_contact_confirmed\":" + (physicalContact ? "true" : "false") +
                        ",\"detection_basis\":\"" + (physicalContact ? "touch_input" : "cached_surface_pose") + "\"" +
                        ",\"touches_ignored\":true,\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");
                    return;
                }

                if (remoteSurfaceSearchStarted && remoteRequirePhysicalSurfaceContact && !physicalContact)
                {
                    remoteSurfaceSearchDepth = Mathf.MoveTowards(
                        remoteSurfaceSearchDepth,
                        Mathf.Max(0f, remoteSurfaceSearchMaxDepth),
                        Mathf.Max(0.002f, remoteSurfaceSearchSpeed) * Time.unscaledDeltaTime);

                    if (!remoteSurfaceSearchLimitLogged &&
                        remoteSurfaceSearchDepth >= Mathf.Max(0f, remoteSurfaceSearchMaxDepth) - 0.0001f)
                    {
                        remoteSurfaceSearchLimitLogged = true;
                        remoteSurfaceSearchLimitReachedAt = Time.unscaledTime;
                        LogExperimentEvent("remote_surface_contact_search_limit",
                            "{\"search_depth_mm\":" + (remoteSurfaceSearchDepth * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                            ",\"touch_contact\":false" +
                            ",\"failsafe_seconds\":" + Mathf.Max(1f, remoteSurfaceContactFailsafeSeconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                            ",\"action\":\"wait_briefly_then_retract_50mm\"}");
                        Debug.LogWarning("[Gomoku][Exp2] Remote reached the bounded surface-search limit without display contact. Waiting briefly for delayed contact before a safe 50 mm retract.");
                    }

                    if (remoteSurfaceSearchLimitLogged &&
                        remoteSurfaceSearchLimitReachedAt > 0f &&
                        Time.unscaledTime - remoteSurfaceSearchLimitReachedAt >=
                        Mathf.Max(1f, remoteSurfaceContactFailsafeSeconds))
                    {
                        remoteSurfaceFallbackRetract = true;
                        SetRemoteRetractTargetFromDecisionHover();
                        LogExperimentEvent("remote_surface_contact_failed",
                            "{\"search_depth_mm\":" + (remoteSurfaceSearchDepth * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                            ",\"waited_after_limit_ms\":" + Mathf.RoundToInt((Time.unscaledTime - remoteSurfaceSearchLimitReachedAt) * 1000f) +
                            ",\"touch_contact\":false" +
                            ",\"action\":\"retract_50mm_and_unlock_after_arrival\"}");
                        Debug.LogError("[Gomoku][Exp2] No display-contact signal arrived after the bounded wait. Retracting safely to 50 mm instead of remaining locked.");
                        SetRemoteMotionStage(RemoteMotionStage.Retract);
                        return;
                    }
                }

                if (!remoteRequirePhysicalSurfaceContact && anchorReached && actualTipReached)
                {
                    remoteSurfaceContactObserved = true;
                    remoteSurfaceHoldTipWorld = tipWorld;
                    remoteSurfaceHoldAnchorWorld = remoteAnchorWorld;
                    SetRemoteRetractTargetFromDecisionHover();
                    remoteStableTimer = 0f;
                    LogRemotePhysicalArrival("surface_hover", nominalSurfacePlanarError.magnitude, nominalSurfaceHeightError, remoteSurfaceHoldAnchorWorld);
                    LogExperimentEvent("remote_surface_dwell_started",
                        "{\"height_mm\":" + (GetRemoteDecisionHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"dwell_ms\":" + Mathf.RoundToInt(Mathf.Max(0.25f, remoteSurfaceDwellSeconds) * 1000f) +
                        ",\"physical_contact_confirmed\":false" +
                        ",\"clearance_target_mm\":" + (GetRemoteDecisionHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");
                }
            }

            if (remoteSurfaceContactObserved)
            {
                remoteStableTimer += Time.unscaledDeltaTime;
                if (remoteStableTimer >= Mathf.Max(0.25f, remoteSurfaceDwellSeconds))
                {
                    LogExperimentEvent("remote_surface_dwell_completed",
                        "{\"height_mm\":" + (GetRemoteDecisionHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                        ",\"actual_dwell_ms\":" + Mathf.RoundToInt(remoteStableTimer * 1000f) +
                        ",\"physical_contact_confirmed\":" + (remoteSurfaceContactPhysicallyConfirmed ? "true" : "false") +
                        ",\"next_stage\":\"retract_50mm\"}");
                    SetRemoteMotionStage(RemoteMotionStage.Retract);
                    return;
                }
            }
        }

        if (remoteMotionStage == RemoteMotionStage.Retract)
        {
            remoteStableTimer = anchorReached && actualTipReached
                ? remoteStableTimer + Time.unscaledDeltaTime
                : 0f;
            if (remoteStableTimer >= Mathf.Max(0.05f, Mathf.Min(0.2f, remoteLandingStableSeconds)))
            {
                LogRemotePhysicalArrival("final_hover_50mm", actualPlanarError.magnitude, actualHeightErrorSigned, anchorTarget);
                LogExperimentEvent("remote_retracted_to_viewing_height",
                    "{\"height_mm\":" + (GetRemoteHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"final_touch_enabled_next\":true" +
                    ",\"actual_planar_error_mm\":" + (actualPlanarError.magnitude * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"actual_height_error_mm\":" + (Mathf.Abs(actualHeightErrorSigned) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
                CompletePhysicalConflictAiIntentMotion(remoteSurfaceFallbackRetract
                    ? "remote_surface_contact_failed_and_retracted_50mm"
                    : "remote_surface_dwell_completed_and_retracted_50mm");
                return;
            }
        }

        float stagedElapsedSeconds = Time.unscaledTime - remoteControlStartedAt;
        float expectedMoveSeconds = Mathf.Max(5f, remoteStagedMaxMoveSeconds);
        if (!remoteMotionTimeoutLogged && stagedElapsedSeconds > expectedMoveSeconds)
        {
            remoteMotionTimeoutLogged = true;
            LogExperimentEvent("remote_motion_extended_wait",
                "{\"stage\":\"" + EscapeLogString(remoteMotionStage.ToString()) + "\"" +
                ",\"actual_planar_error_mm\":" + (actualPlanarError.magnitude * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"actual_height_error_mm\":" + (Mathf.Abs(actualHeightErrorSigned) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"anchor_error_mm\":" + (Vector3.Distance(remoteAnchorWorld, anchorTarget) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"normal_anchor_correction_mm\":" + (remoteNormalAnchorCorrection * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"planar_tolerance_mm\":" + (planarTolerance * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"height_tolerance_mm\":" + (heightTolerance * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"action\":\"continue_position_control_and_keep_touch_locked\"}");
            Debug.LogWarning($"[Gomoku][Exp2] Remote {remoteMotionStage} exceeded the expected duration; position control continues and final touch remains locked until the stylus returns to 50 mm.");
        }

        if (!remoteAbsoluteTimeoutLogged && stagedElapsedSeconds > expectedMoveSeconds + 15f)
        {
            remoteAbsoluteTimeoutLogged = true;
            LogExperimentEvent("remote_motion_absolute_failsafe",
                "{\"stage\":\"" + EscapeLogString(remoteMotionStage.ToString()) + "\"" +
                ",\"elapsed_ms\":" + Mathf.RoundToInt(stagedElapsedSeconds * 1000f) +
                ",\"action\":\"warning_only_touch_remains_locked\"}");
            Debug.LogError($"[Gomoku][Exp2] Remote motion has not completed. Final touch remains locked because the required {GetRemoteDecisionHoverHeight() * 1000f:0.#} mm dwell and 50 mm return were not both verified.");
        }
    }

    private void LogRemotePhysicalArrival(string stage, float planarError, float signedHeightError, Vector3 anchorTarget)
    {
        Vector3 desiredTarget = string.Equals(stage, "hover_travel", StringComparison.Ordinal)
            ? remoteHoverTargetWorld
            : stage.StartsWith("surface_", StringComparison.Ordinal)
                ? remoteDecisionHoverTargetWorld
                : string.Equals(stage, "final_hover_50mm", StringComparison.Ordinal)
                    ? remoteHoverTargetWorld
                    : remoteLiftTargetWorld;
        Vector3 actualTip = GetHapticTipWorldPosition();
        LogExperimentEvent("remote_physical_tip_arrived",
            "{\"stage\":\"" + EscapeLogString(stage) + "\"" +
            ",\"actual_planar_error_mm\":" + (planarError * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"actual_height_error_mm\":" + (Mathf.Abs(signedHeightError) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"anchor_error_mm\":" + (Vector3.Distance(remoteAnchorWorld, anchorTarget) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"target_x\":" + desiredTarget.x.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"target_y\":" + desiredTarget.y.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"target_z\":" + desiredTarget.z.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"actual_x\":" + actualTip.x.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"actual_y\":" + actualTip.y.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"actual_z\":" + actualTip.z.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"planar_anchor_correction_mm\":" + (remotePlanarAnchorCorrectionWorld.magnitude * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"normal_anchor_correction_mm\":" + (remoteNormalAnchorCorrection * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        if (!aiIntentArrivalLogged && stage.StartsWith("surface_", StringComparison.Ordinal))
        {
            aiIntentArrivalLogged = true;
            LogExperimentEvent("ai_intent_position_arrived",
                "{\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x +
                ",\"planar_error_mm\":" + (planarError * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"normal_error_mm\":" + (Mathf.Abs(signedHeightError) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"height_mm\":" + (GetRemoteDecisionHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"remote_stage\":\"" + EscapeLogString(stage) + "\"}");
        }
    }

    private void SetRemoteMotionStage(RemoteMotionStage nextStage)
    {
        remoteStageStartSpringMagnitude = remoteLastAppliedSpringMagnitude > 0f
            ? remoteLastAppliedSpringMagnitude
            : hapticPlugin != null ? Mathf.Max(0f, hapticPlugin.SpringGMag) : 0f;
        remoteMotionStage = nextStage;
        remoteMotionStageStartedAt = Time.unscaledTime;
        remoteStableTimer = 0f;
        LogExperimentEvent("remote_motion_stage",
            "{\"stage\":\"" + EscapeLogString(nextStage.ToString()) + "\",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");
        Debug.Log($"[Gomoku][Exp2] Remote motion stage -> {nextStage}.");
    }

    private void SetRemoteRetractTargetFromPhysicalContact()
    {
        if (remoteSurfaceHoldTipWorld == Vector3.zero)
            return;

        // Treat the point that actually activated the touchscreen as 0 mm.
        // The return target is therefore 50 mm above the physical display even
        // when the saved board plane or tip calibration has a normal offset.
        remoteHoverTargetWorld = remoteSurfaceHoldTipWorld +
                                 remoteBoardNormalWorld * GetRemoteHoverHeight();
        remoteNormalAnchorCorrection = 0f;
    }

    private void SetRemoteRetractTargetFromDecisionHover()
    {
        // The AI pose now stops above the display, so return from that known
        // clearance to the 50 mm viewing height without requiring touch input.
        remoteHoverTargetWorld = remoteDecisionHoverTargetWorld +
                                 remoteBoardNormalWorld *
                                 Mathf.Max(0f, GetRemoteHoverHeight() - GetRemoteDecisionHoverHeight());
        remoteNormalAnchorCorrection = 0f;
    }

    private void CompletePhysicalConflictAiIntentMotion(string reason)
    {
        if (!xaiConflictActive || physicalConflictPhase != PhysicalConflictPhase.ExpressingAiIntent)
            return;

        aiIntentMotionCompletedAt = Time.unscaledTime;
        remoteControlActive = false;
        remoteStableTimer = 0f;
        remoteMotionStage = RemoteMotionStage.None;
        physicalConflictPhase = PhysicalConflictPhase.FeedbackActive;
        xaiConflictStartedAt = aiIntentMotionCompletedAt;
        xaiCurrentSpringMagnitude = 0f;
        DisableXaiFeedbackForce();
        remoteDecisionHoverActive = false;
        remoteFinalDecisionHoverActive = inputMode == 1;
        if (remoteFinalDecisionHoverActive)
            remoteViewingHoldFirm = true;
        if (hapticPlugin != null)
        {
            if (remoteFinalDecisionHoverActive)
            {
                // The above-display AI demonstration has finished. Keep the
                // unheld pen at the calibrated 50 mm viewing height while the
                // participant inspects the full board and chooses by hand.
                remoteIdleHoverActive = true;
                remoteIdleHoverTargetWorld = remoteHoverTargetWorld;
                remoteReturnToIdleActive = false;
                remoteIdleArrivalLogged = true;
                remoteAnchorWorld = assistSpringAnchor != null
                    ? assistSpringAnchor.transform.position
                    : GetHapticTipWorldPosition();
                UpdateRemoteSpringAnchor(
                    GetRemoteIdleAnchorTarget(remoteIdleHoverTargetWorld) +
                    remoteBoardNormalWorld * remoteNormalAnchorCorrection,
                    Mathf.Max(0.005f, remoteIdleHoverSpeed),
                    // Do not weaken the spring at the Retract -> final-decision
                    // boundary. S27 showed that switching 0.035 -> 0.008 here
                    // let the unheld tip fall roughly 30 mm immediately after
                    // it had reached the 50 mm viewing pose.
                    Mathf.Max(0.001f, remoteSpringMagnitude),
                    false);
            }
            else
            {
                hapticPlugin.DisableSpring();
            }
        }

        float motionMs = aiIntentMotionStartedAt > 0f
            ? (aiIntentMotionCompletedAt - aiIntentMotionStartedAt) * 1000f
            : 0f;
        LogExperimentEvent("ai_intent_motion_completed",
            "{\"reason\":\"" + EscapeLogString(reason) + "\",\"coupling\":\"" + EscapeLogString(GetHapticCondition()) +
            "\",\"duration_ms\":" + Mathf.RoundToInt(motionMs) +
            ",\"arrival_dwell_ms\":" + Mathf.RoundToInt((inputMode == 1 ? Mathf.Max(0.25f, remoteSurfaceDwellSeconds) : Mathf.Max(0f, physicalConflictAiIntentDwellSeconds)) * 1000f) +
            ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");
        LogExperimentEvent("ai_intent_dwell_ended",
            "{\"position_control_released\":" + (inputMode == 1 ? "false" : "true") +
            ",\"reason\":\"" + EscapeLogString(reason) + "\"}");
        LogExperimentEvent("feedback_gap_ended", "{\"gap_ms\":0}");
        bool noFeedbackCoupling = inputMode == 0 || inputMode == 1;
        string feedback = inputMode == 1
            ? "none_remote_50mm_viewing_hold_waiting_for_hand"
            : inputMode == 0
                ? "none_baseline_visual_only"
                : GetXaiHapticFeedbackModeLabel().ToLowerInvariant();
        float feedbackConfidenceMultiplier = noFeedbackCoupling ? 0f : GetXaiConfidenceForceMultiplier();
        LogExperimentEvent("conflict_feedback_started",
            "{\"feedback\":\"" + feedback + "\",\"coupling\":\"" + EscapeLogString(GetHapticCondition()) + "\"" +
            ",\"force_model\":\"" + (noFeedbackCoupling ? "none" : feedback) + "\"" +
            ",\"spring_stiffness_n_per_m\":" + xaiFeedbackSpringStiffnessNewtonsPerMeter.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"minimum_force_n\":" + GetXaiFeedbackMinForceNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"maximum_total_force_n\":" + GetXaiFeedbackMaxTotalForceNewtons().ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"remote_position_hold_active\":" + (inputMode == 1 ? "true" : "false") +
            ",\"remote_position_hold_height_mm\":" + (inputMode == 1 ? GetRemoteHoverHeight() * 1000f : 0f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"confidence_scaled\":" + (noFeedbackCoupling ? "false" : "true") +
            ",\"confidence_force_multiplier\":" + feedbackConfidenceMultiplier.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"timeout_anchor\":\"ai_physical_expression_completed\"" +
            ",\"timeout_seconds\":" + Mathf.Max(0f, xaiConflictTimeoutSeconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        LogExperimentEvent("feedback_activated",
            "{\"feedback\":\"" + feedback + "\",\"gap_ms\":0}");
        LogExperimentEvent("xai_timeout_window_started",
            "{\"anchor\":\"ai_physical_expression_completed\"" +
            ",\"timeout_seconds\":" + Mathf.Max(0f, xaiConflictTimeoutSeconds).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");

        if (IsXaiForceFeedbackMode())
            UpdateSharedXaiGuiding();

        if (inputMode == 1)
            Debug.Log($"[Gomoku][Exp2] Remote AI expression completed: display contact was held for {Mathf.Max(0.25f, remoteSurfaceDwellSeconds):0.##} s, then the stylus returned to {GetRemoteHoverHeight() * 1000f:0.#} mm. Final hand touch is now enabled.");
        else
            Debug.Log($"[Gomoku][Exp2] AI-intent motion completed ({reason}). {GetXaiHapticFeedbackModeLabel()} feedback is active ({feedbackConfidenceMultiplier:P0}); choose the final move in {GetInputModeLabel()}.");
    }

    private void UpdateRemoteSpringAnchor(Vector3 targetWorld, float anchorSpeed, float springMagnitude, bool allowLead)
    {
        if (assistSpringAnchor == null || hapticPlugin == null)
            return;

        Vector3 tipWorld = GetHapticTipWorldPosition();
        float distanceToTarget = Vector3.Distance(tipWorld, targetWorld);
        bool isSharedAiIntentApproach = remoteControlActive &&
                                        inputMode != 1 &&
                                        remoteMotionStage == RemoteMotionStage.None &&
                                        allowLead;
        Vector3 pullTarget;
        if (isSharedAiIntentApproach)
        {
            Vector3 planarDirectionToTarget = Vector3.ProjectOnPlane(
                targetWorld - tipWorld,
                remoteBoardNormalWorld);
            pullTarget = targetWorld;
            if (remoteLeadDistance > 0f && planarDirectionToTarget.magnitude > remoteLeadStopDistance)
                pullTarget += planarDirectionToTarget.normalized * remoteLeadDistance;
        }
        else
        {
            pullTarget = allowLead ? GetRemotePullTarget(targetWorld, distanceToTarget) : targetWorld;
        }
        bool useSmoothMotionProfile = remoteControlActive &&
                                      (remoteMotionStage == RemoteMotionStage.Lift ||
                                       remoteMotionStage == RemoteMotionStage.HoverTravel ||
                                       remoteMotionStage == RemoteMotionStage.Descend ||
                                       remoteMotionStage == RemoteMotionStage.Retract);
        float profileDistanceToEnd = distanceToTarget;
        if (remoteMotionStage == RemoteMotionStage.Descend)
        {
            Vector3 descentEndTarget = remoteRequirePhysicalSurfaceContact
                ? remoteDecisionHoverTargetWorld -
                  remoteBoardNormalWorld * Mathf.Max(0f, remoteSurfaceSearchMaxDepth)
                : remoteDecisionHoverTargetWorld;
            profileDistanceToEnd = Mathf.Abs(Vector3.Dot(
                GetHapticTipWorldPosition() - descentEndTarget,
                remoteBoardNormalWorld));
        }
        float activeBrakeDistance = remoteMotionStage == RemoteMotionStage.Descend
            ? Mathf.Max(0.001f, remoteDescentBrakeDistance)
            : Mathf.Max(0.001f, remoteBrakeDistance);
        float activeEaseInSeconds = remoteMotionStage == RemoteMotionStage.Descend
            ? Mathf.Max(0.05f, remoteDescentEaseInSeconds)
            : Mathf.Max(0.05f, remoteEaseInSeconds);
        float activeMinSpeedMultiplier = remoteMotionStage == RemoteMotionStage.Descend
            ? Mathf.Clamp(remoteDescentMinSpeedMultiplier, 0.02f, 0.5f)
            : Mathf.Clamp(remoteMinAnchorSpeedMultiplier, 0.05f, 0.8f);
        float arrivalBlend = useSmoothMotionProfile
            ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(profileDistanceToEnd / activeBrakeDistance))
            : 1f;
        float departureBlend = useSmoothMotionProfile
            ? Mathf.SmoothStep(
                0f,
                1f,
                Mathf.Clamp01((Time.unscaledTime - remoteMotionStageStartedAt) /
                              activeEaseInSeconds))
            : 1f;
        float motionBlend = Mathf.Min(departureBlend, arrivalBlend);
        float speedMultiplier = Mathf.Lerp(
            activeMinSpeedMultiplier,
            1f,
            motionBlend);
        Vector3 previousAnchorWorld = remoteAnchorWorld;
        if (remoteDirectPull)
        {
            remoteAnchorWorld = pullTarget;
        }
        else
        {
            float step = Mathf.Max(0.001f, anchorSpeed) * speedMultiplier * Time.unscaledDeltaTime;
            remoteAnchorWorld = Vector3.MoveTowards(remoteAnchorWorld, pullTarget, step);
        }

        if (isSharedAiIntentApproach)
        {
            Vector3 anchorStep = remoteAnchorWorld - previousAnchorWorld;
            Vector3 normalAnchorStep = remoteBoardNormalWorld * Vector3.Dot(anchorStep, remoteBoardNormalWorld);
            remoteAnchorWorld = previousAnchorWorld +
                                (anchorStep - normalAnchorStep) +
                                normalAnchorStep * Mathf.Clamp01(physicalConflictNormalMotionScale);
        }

        assistSpringAnchor.transform.position = remoteAnchorWorld;

        // In Mode 2/3 the participant is holding the stylus while the AI intent
        // is expressed. Keeping the full spring active at the endpoint caused
        // the device to overshoot the target, reverse direction, and repeatedly
        // hit its force limit. Taper the position-control force continuously and
        // release it inside a hysteretic dead zone. Remote Control's staged free
        // stylus motion intentionally keeps its existing controller.
        float sharedApproachForceScale = 1f;
        if (isSharedAiIntentApproach)
        {
            // Taper against the safe above-board motion target. The held-stylus
            // controller must not maintain contact or press through the display.
            float surfaceTargetDistance = Vector3.Distance(tipWorld, targetWorld);
            float deadZone = Mathf.Max(0.001f, sharedAiIntentDeadZone);
            float releaseDistance = deadZone + Mathf.Max(0.001f, sharedAiIntentDeadZoneHysteresis);
            bool wasSettled = sharedAiIntentSpringSettled;

            if (sharedAiIntentSpringSettled)
            {
                if (surfaceTargetDistance >= releaseDistance)
                    sharedAiIntentSpringSettled = false;
            }
            else if (surfaceTargetDistance <= deadZone)
            {
                sharedAiIntentSpringSettled = true;
            }

            if (sharedAiIntentSpringSettled)
            {
                sharedApproachForceScale = 0f;
            }
            else
            {
                float fullForceDistance = Mathf.Max(releaseDistance + 0.001f, sharedAiIntentFullForceDistance);
                float normalizedDistance = Mathf.InverseLerp(deadZone, fullForceDistance, surfaceTargetDistance);
                sharedApproachForceScale = Mathf.SmoothStep(0f, 1f, normalizedDistance);
            }

            if (wasSettled != sharedAiIntentSpringSettled)
            {
                LogExperimentEvent(
                    sharedAiIntentSpringSettled
                        ? "ai_intent_position_controller_released"
                        : "ai_intent_position_controller_reengaged",
                    "{\"mode\":" + inputMode +
                    ",\"tip_surface_target_distance_mm\":" + (surfaceTargetDistance * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"tip_anchor_distance_mm\":" + (distanceToTarget * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"dead_zone_mm\":" + (deadZone * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"reengage_distance_mm\":" + (releaseDistance * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
            }
        }

        float targetSpringMagnitude = Mathf.Max(0f, springMagnitude) *
                                      Mathf.Lerp(remoteMinSpringMultiplier, 1f, arrivalBlend) *
                                      sharedApproachForceScale;
        float appliedSpringMagnitude = useSmoothMotionProfile
            ? Mathf.Lerp(remoteStageStartSpringMagnitude, targetSpringMagnitude, departureBlend)
            : targetSpringMagnitude;
        hapticPlugin.SpringGMag = appliedSpringMagnitude;
        remoteLastAppliedSpringMagnitude = appliedSpringMagnitude;
        hapticPlugin.SpringAnchorObj = assistSpringAnchor;
        if (appliedSpringMagnitude > 0.00001f)
            hapticPlugin.EnableSpring();
        else
            hapticPlugin.DisableSpring();
    }

    private void UpdateRemoteIdleHover()
    {
        if (remoteReturnToIdleActive)
        {
            if (inputMode != 1 || hapticPlugin == null || stylusTip == null || !IsCalibrated)
            {
                remoteReturnToIdleActive = false;
                remoteIdleHoverActive = false;
                if (hapticPlugin != null)
                    hapticPlugin.DisableSpring();
                return;
            }

            Vector3 returnAnchorTarget = GetRemoteIdleAnchorTarget(remoteIdleHoverTargetWorld) +
                                         remoteBoardNormalWorld * remoteNormalAnchorCorrection;
            UpdateRemoteSpringAnchor(
                returnAnchorTarget,
                Mathf.Max(0.005f, remoteReturnToIdleSpeed),
                Mathf.Max(0.001f, remoteIdleHoverSpringMagnitude),
                false);

            Vector3 returnError = GetHapticTipWorldPosition() - remoteIdleHoverTargetWorld;
            float returnHeightError = Vector3.Dot(returnError, remoteBoardNormalWorld);
            Vector3 returnPlanarError = returnError - remoteBoardNormalWorld * returnHeightError;
            bool physicalTipReturned = returnPlanarError.magnitude <= Mathf.Max(0.002f, remoteMidAirPlanarTolerance) &&
                                       Mathf.Abs(returnHeightError) <= Mathf.Max(0.002f, remoteMidAirHeightTolerance);
            remoteStableTimer = physicalTipReturned ? remoteStableTimer + Time.unscaledDeltaTime : 0f;
            if (remoteStableTimer >= Mathf.Max(0.05f, physicalConflictAiIntentDwellSeconds))
            {
                remoteReturnToIdleActive = false;
                remoteIdleHoverActive = true;
                remoteIdleArrivalLogged = true;
                remoteStableTimer = 0f;
                LogExperimentEvent("remote_return_to_idle_completed",
                    "{\"height_mm\":" + (GetRemoteHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"actual_planar_error_mm\":" + (returnPlanarError.magnitude * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"actual_height_error_mm\":" + (Mathf.Abs(returnHeightError) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
                Debug.Log($"[Gomoku][Exp2] Remote stylus physically returned to the calibrated {GetRemoteHoverHeight() * 1000f:0.#} mm idle height.");
            }
            return;
        }

        bool shouldMaintainDecisionHover = remoteDecisionHoverActive &&
                                           inputMode == 1 &&
                                           hapticPlugin != null &&
                                           stylusTip != null &&
                                           IsCalibrated &&
                                           xaiConflictActive &&
                                           physicalConflictPhase == PhysicalConflictPhase.FeedbackActive;
        if (shouldMaintainDecisionHover)
        {
            remoteIdleHoverActive = false;
            Vector3 holdAnchorTarget = GetRemoteDecisionHoldAnchorTarget();
            Vector3 holdError = GetHapticTipWorldPosition() - remoteDecisionHoverTargetWorld;
            float holdHeightError = Vector3.Dot(holdError, remoteBoardNormalWorld);
            Vector3 holdPlanarError = holdError - remoteBoardNormalWorld * holdHeightError;

            // The unheld stylus drifts sideways when the controller switches
            // from descent to the weaker decision hold. Keep integrating the
            // measured physical-tip error so the pen remains over the AI cell
            // throughout the separate hand-touch decision period.
            remotePlanarAnchorCorrectionWorld -= holdPlanarError *
                Mathf.Max(0.1f, remotePlanarCorrectionGain) * Time.unscaledDeltaTime;
            remotePlanarAnchorCorrectionWorld = Vector3.ClampMagnitude(
                remotePlanarAnchorCorrectionWorld,
                Mathf.Max(0f, remoteMaxPlanarAnchorCorrection));
            holdAnchorTarget += remotePlanarAnchorCorrectionWorld;

            UpdateRemoteSpringAnchor(
                holdAnchorTarget,
                Mathf.Max(0.005f, remoteDescentSpeed),
                Mathf.Max(0.001f, remoteDecisionHoldSpringMagnitude),
                false);
            return;
        }

        if (remoteDecisionHoverActive)
            remoteDecisionHoverActive = false;

        bool shouldHover = remoteIdleHoverEnabled &&
                           inputMode == 1 &&
                           hapticPlugin != null &&
                           stylusTip != null &&
                           IsCalibrated &&
                           !remoteControlActive &&
                           (!xaiConflictActive ||
                            physicalConflictPhase == PhysicalConflictPhase.UserIntentShown ||
                            (remoteFinalDecisionHoverActive && physicalConflictPhase == PhysicalConflictPhase.FeedbackActive));

        if (!shouldHover)
        {
            if (remoteIdleHoverActive && hapticPlugin != null && !remoteControlActive)
                hapticPlugin.DisableSpring();

            remoteIdleHoverActive = false;
            return;
        }

        if (!remoteIdleHoverActive)
        {
            Vector3 tipWorld = GetHapticTipWorldPosition();
            Vector3 surfaceWorld = ProjectStylusPositionOntoBoardSurface(tipWorld);
            Vector2Int hoverCell = IsValidXaiCell(currentCell)
                ? currentCell
                : new Vector2Int(unityBoard.boardSize / 2, unityBoard.boardSize / 2);
            Vector3 boardNormal = remoteBoardNormalLocked && remoteBoardNormalWorld.sqrMagnitude >= 0.5f
                ? remoteBoardNormalWorld.normalized
                : GetBoardNormalFacingStylus(hoverCell, surfaceWorld);
            float hoverHeight = GetRemoteHoverHeight();
            float currentClearance = Vector3.Dot(tipWorld - surfaceWorld, boardNormal);
            float requiredNormalLift = Mathf.Clamp(hoverHeight - currentClearance, 0f, hoverHeight);

            // Preserve the current planar position. Idle parking is a pure
            // display-normal lift, not a pull toward the nearest board cell.
            remoteIdleHoverTargetWorld = tipWorld + boardNormal * requiredNormalLift;
            remoteAnchorWorld = tipWorld;
            remoteBoardNormalWorld = boardNormal;
            remoteBoardNormalLocked = true;
            remoteIdleHoverActive = true;
            remoteIdleArrivalLogged = false;
            EnableAssistSpring(remoteAnchorWorld, Mathf.Max(0.001f, remoteIdleHoverSpringMagnitude));

            LogExperimentEvent("remote_idle_hover_started",
                "{\"height_mm\":" + (hoverHeight * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"initial_clearance_mm\":" + (currentClearance * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"commanded_lift_mm\":" + (requiredNormalLift * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"gravity_compensation_mm\":" + (Mathf.Max(0f, remoteIdleAnchorCompensation) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
            Debug.Log($"[Gomoku][Exp2] Remote idle hover started {GetRemoteHoverHeight() * 1000f:0.#} mm above the calibrated display.");
        }

        float viewingHoldSpringMagnitude = remoteViewingHoldFirm || remoteFinalDecisionHoverActive
            ? Mathf.Max(0.001f, remoteSpringMagnitude)
            : Mathf.Max(0.001f, remoteIdleHoverSpringMagnitude);
        UpdateRemoteSpringAnchor(
            GetRemoteIdleAnchorTarget(remoteIdleHoverTargetWorld) +
            remoteBoardNormalWorld * remoteNormalAnchorCorrection,
            Mathf.Max(0.005f, remoteIdleHoverSpeed),
            viewingHoldSpringMagnitude,
            false);

        if (!remoteIdleArrivalLogged)
        {
            Vector3 idleError = GetHapticTipWorldPosition() - remoteIdleHoverTargetWorld;
            float idleHeightError = Vector3.Dot(idleError, remoteBoardNormalWorld);
            Vector3 idlePlanarError = idleError - remoteBoardNormalWorld * idleHeightError;
            if (idlePlanarError.magnitude <= Mathf.Max(0.002f, remoteMidAirPlanarTolerance) &&
                Mathf.Abs(idleHeightError) <= Mathf.Max(0.002f, remoteMidAirHeightTolerance))
            {
                remoteIdleArrivalLogged = true;
                LogExperimentEvent("remote_idle_physical_tip_arrived",
                    "{\"height_mm\":" + (GetRemoteHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"actual_planar_error_mm\":" + (idlePlanarError.magnitude * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                    ",\"actual_height_error_mm\":" + (Mathf.Abs(idleHeightError) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
            }
        }
    }

    private float GetRemoteHoverHeight()
    {
        // Keep a runtime floor so an already-open Unity scene holding the old
        // 12 mm serialized value is corrected without requiring a scene reload.
        return Mathf.Max(0.05f, remoteHoverHeight);
    }

    private float GetRemoteDecisionHoverHeight()
    {
        // The nominal target is the calibrated display plane. When physical
        // contact is required, the bounded search continues past this plane
        // only until the touchscreen reports stable contact.
        return Mathf.Clamp(remoteDecisionHoverHeight, 0f, 0.01f);
    }

    private Vector3 GetRemoteTravelAnchorTarget(Vector3 desiredTipTarget)
    {
        return desiredTipTarget + remoteBoardNormalWorld * Mathf.Max(0f, remoteTravelAnchorCompensation);
    }

    private Vector3 GetRemoteDecisionDescentAnchorTarget(Vector3 desiredTipTarget)
    {
        return desiredTipTarget +
               remoteBoardNormalWorld * Mathf.Max(0f, remoteDecisionDescentAnchorCompensation);
    }

    private Vector3 GetRemoteDecisionHoldAnchorTarget()
    {
        return remoteDecisionHoverTargetWorld +
               remoteBoardNormalWorld * Mathf.Max(0f, remoteDecisionHoldAnchorCompensation);
    }

    private Vector3 GetRemoteIdleAnchorTarget(Vector3 desiredTipTarget)
    {
        return desiredTipTarget + remoteBoardNormalWorld * Mathf.Max(0f, remoteIdleAnchorCompensation);
    }

    private Vector3 GetRemotePullTarget(Vector3 targetWorld, float distanceToTarget)
    {
        if (stylusTip == null || remoteLeadDistance <= 0f)
            return targetWorld;

        Vector3 direction = targetWorld - GetHapticTipWorldPosition();
        if (direction.sqrMagnitude < 0.000001f)
            return targetWorld;

        // Fade the lead anchor to zero instead of removing it abruptly at the
        // stop radius. The previous 12 mm step at 8 mm from the target was a
        // direct source of direction reversal and endpoint vibration.
        float leadStopDistance = Mathf.Max(0f, remoteLeadStopDistance);
        float leadFadeDistance = Mathf.Max(0.001f, remoteLeadDistance);
        float leadBlend = Mathf.SmoothStep(
            0f,
            1f,
            Mathf.Clamp01((distanceToTarget - leadStopDistance) / leadFadeDistance));
        return targetWorld + direction.normalized * (remoteLeadDistance * leadBlend);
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

    private Vector3 ProjectStylusPositionOntoBoardSurface(Vector3 stylusWorld)
    {
        if (!IsCalibrated)
            return stylusWorld;

        Vector2 uv = StylusPositionToBoardUV(stylusWorld);
        uv.x = Mathf.Clamp01(uv.x);
        uv.y = Mathf.Clamp01(uv.y);
        return Bilinear(corners[0], corners[1], corners[2], corners[3], uv.x, uv.y);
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
        remoteLastAppliedSpringMagnitude = Mathf.Max(0f, magnitude);
        hapticPlugin.EnableSpring();
    }

    private void ClearAssistMove(bool preserveRemoteParking = false)
    {
        DisableXaiFeedbackForce();

        bool keepExistingRemoteParking = preserveRemoteParking &&
                                         inputMode == 1 &&
                                         hapticPlugin != null &&
                                         (remoteIdleHoverActive || remoteReturnToIdleActive);
        if (keepExistingRemoteParking)
        {
            // Agreement without conflict does not require any AI-intent
            // descent. Preserve the already active 50 mm/return spring and
            // clear only the turn-specific XAI state. This removes the
            // disable/re-enable gap that produced the downward clunk.
            assistMovePending = false;
            assistSuggestionRequesting = false;
            remoteControlActive = false;
            remoteMotionStage = RemoteMotionStage.None;
            bool completedFinalDecision = remoteFinalDecisionHoverActive;
            remoteDecisionHoverActive = false;
            remoteFinalDecisionHoverActive = false;
            remoteDecisionHoverTargetWorld = Vector3.zero;
            ClearSharedXaiState(true, false);
            LogExperimentEvent("remote_parking_preserved",
                "{\"reason\":\"" + (completedFinalDecision ? "final_hand_decision_after_50mm_return" : "agreement_without_conflict") + "\"" +
                ",\"idle_hover_active\":" + (remoteIdleHoverActive ? "true" : "false") +
                ",\"return_to_idle_active\":" + (remoteReturnToIdleActive ? "true" : "false") + "}");
            return;
        }

        bool returnRemoteToIdle = inputMode == 1 && remoteDecisionHoverActive && hapticPlugin != null;
        Vector3 preservedNormal = remoteBoardNormalWorld;
        Vector3 preservedAnchor = assistSpringAnchor != null
            ? assistSpringAnchor.transform.position
            : GetHapticTipWorldPosition();
        Vector3 returnIdleTarget = Vector3.zero;
        if (returnRemoteToIdle)
        {
            Vector3 decisionSurface = remoteDecisionHoverTargetWorld -
                                      preservedNormal * GetRemoteDecisionHoverHeight();
            returnIdleTarget = decisionSurface + preservedNormal * GetRemoteHoverHeight();
        }

        assistMovePending = false;
        assistSuggestionRequesting = false;
        remoteControlActive = false;
        remoteStableTimer = 0f;
        sharedAiIntentSpringSettled = false;
        remoteAnchorWorld = returnRemoteToIdle ? preservedAnchor : Vector3.zero;
        remoteSpringTargetWorld = Vector3.zero;
        remoteBoardNormalWorld = returnRemoteToIdle ? preservedNormal : Vector3.forward;
        if (!returnRemoteToIdle)
        {
            remoteBoardNormalLocked = false;
            remoteViewingHoldFirm = false;
        }
        remoteMotionStage = RemoteMotionStage.None;
        remoteLiftTargetWorld = Vector3.zero;
        remoteHoverTargetWorld = Vector3.zero;
        remotePlanarAnchorCorrectionWorld = Vector3.zero;
        if (!returnRemoteToIdle)
            remoteNormalAnchorCorrection = 0f;
        remoteIdleHoverActive = returnRemoteToIdle;
        remoteIdleHoverTargetWorld = returnRemoteToIdle ? returnIdleTarget : Vector3.zero;
        remoteDecisionHoverActive = false;
        remoteFinalDecisionHoverActive = false;
        remoteDecisionHoverTargetWorld = Vector3.zero;
        remoteReturnToIdleActive = returnRemoteToIdle;
        remoteIdleArrivalLogged = false;
        remoteAbsoluteTimeoutLogged = false;
        remoteSurfaceSearchStarted = false;
        remoteSurfaceSearchLimitLogged = false;
        remoteSurfaceContactObserved = false;
        remoteSurfaceContactPhysicallyConfirmed = false;
        remoteSurfaceFallbackRetract = false;
        remoteSurfaceSearchDepth = 0f;
        remoteSurfaceContactTimer = 0f;
        remoteSurfaceSearchLimitReachedAt = 0f;
        remoteSurfaceHoldTipWorld = Vector3.zero;
        remoteSurfaceHoldAnchorWorld = Vector3.zero;
        ClearSharedXaiState(true, false);

        if (hapticPlugin != null && !returnRemoteToIdle)
            hapticPlugin.DisableSpring();

        if (returnRemoteToIdle)
        {
            // Legacy compatibility path: preserve the active spring and move
            // its anchor continuously to the compensated 50 mm idle target.
            if (assistSpringAnchor != null)
                assistSpringAnchor.transform.position = preservedAnchor;
            hapticPlugin.SpringAnchorObj = assistSpringAnchor;
            hapticPlugin.SpringGMag = Mathf.Max(0.001f, remoteDecisionHoldSpringMagnitude);
            hapticPlugin.EnableSpring();
            LogExperimentEvent("remote_return_to_idle_requested",
                "{\"from_height_mm\":" + (GetRemoteDecisionHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"to_height_mm\":" + (GetRemoteHoverHeight() * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"continuous_anchor_transition\":true" +
                ",\"return_speed_mm_s\":" + (Mathf.Max(0.005f, remoteReturnToIdleSpeed) * 1000f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
            Debug.Log($"[Gomoku][Exp2] Final hand decision received. Returning Remote stylus from {GetRemoteDecisionHoverHeight() * 1000f:0.#} mm to the {GetRemoteHoverHeight() * 1000f:0.#} mm idle height.");
        }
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
        if (IsAnyDeveloperCalibrationActive)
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
            case KeyCode.M:
                return keyboard.mKey.wasPressedThisFrame;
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
            case KeyCode.H:
                return keyboard.hKey.wasPressedThisFrame;
            case KeyCode.V:
                return keyboard.vKey.wasPressedThisFrame;
            case KeyCode.Q:
                return keyboard.qKey.wasPressedThisFrame;
            case KeyCode.W:
                return keyboard.wKey.wasPressedThisFrame;
            case KeyCode.Z:
                return keyboard.zKey.wasPressedThisFrame;
            case KeyCode.X:
                return keyboard.xKey.wasPressedThisFrame;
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
                return keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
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
                : Bilinear(corners[0], corners[1], corners[2], corners[3], 0.5f, 0.5f);
        centerValidationErrorMm = PlayerPrefs.HasKey(prefix + ".errorMm")
            ? PlayerPrefs.GetFloat(prefix + ".errorMm")
            : Vector3.Distance(centerValidationMeasuredWorld, centerValidationPredictedWorld) * 1000f;
        centerValidationComplete = true;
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

        string savedAtUtc = PlayerPrefs.GetString(storageKey + SharedCalibrationSavedAtSuffix, "unknown");
        if (TryLoadCenterValidationPrefs(storageKey))
        {
            calibrationIndex = CalibrationStepCount;
            loadedSavedCalibration = true;
            HideCalibrationCenterMarker();
            Debug.Log("[Calibration] Loaded complete shared Exp1/Exp2 five-point calibration. saved_at_utc=" + savedAtUtc);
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
        PlayerPrefs.SetString(storageKey + SharedCalibrationSavedAtSuffix, System.DateTime.UtcNow.ToString("o"));
        SaveCenterValidationPrefs(storageKey);
        PlayerPrefs.Save();
        loadedSavedCalibration = true;
        Debug.Log("[Calibration] Saved latest shared Exp1/Exp2 board calibration.");

        if (writeHistory)
            SaveFullCalibrationProfile();
    }

    private string GetFullCalibrationProfileDirectory()
    {
        string logDirectory = string.IsNullOrWhiteSpace(experimentLogDirectory)
            ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data"
            : experimentLogDirectory;
        return Path.Combine(logDirectory, "CalibrationProfiles", "Exp2");
    }

    private bool SaveFullCalibrationProfile()
    {
        if (!IsCalibrated)
            return false;

        try
        {
            string directory = GetFullCalibrationProfileDirectory();
            Directory.CreateDirectory(directory);
            FullCalibrationProfile profile = new FullCalibrationProfile
            {
                timestampLocal = DateTimeOffset.Now.ToString("o"),
                experimentId = "Exp2",
                tipOffsetEnabled = hapticPlugin != null && hapticPlugin.TipOffsetCorrectionEnabled,
                tipOffsetDeviceMm = hapticPlugin != null ? hapticPlugin.TipOffsetDeviceMm : Vector3.zero,
                boardCorners = (Vector3[])corners.Clone(),
                centerValidationCompleted = centerValidationComplete,
                centerValidationMeasuredWorld = centerValidationMeasuredWorld,
                centerValidationPredictedWorld = centerValidationPredictedWorld,
                centerValidationErrorMm = centerValidationErrorMm,
                postCalibration = lastPostCalibrationResult
            };

            string historyPath = Path.Combine(
                directory,
                "calibration_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json");
            File.WriteAllText(historyPath, JsonUtility.ToJson(profile, true));
            Debug.Log("[CalibrationProfile][Exp2] Automatic history saved: " + historyPath);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError("[CalibrationProfile][Exp2] Save failed: " + ex.Message);
            return false;
        }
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
        if (coordinateOverlayVisible)
            DrawCoordinateOverlay();

        DrawManualBoardCalibrationPanel();
        DrawPostCalibrationPanel();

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
            text += "Modes: 0 baseline touch, 1 remote control, 2 BE-HSC (Bypass-Enabled Haptic Shared Control). N starts a new game. R recalibrates.\n";
        }
        else
        {
            text += HasAllCalibrationCorners
                ? "Touch the translucent center marker at cell (6,6) to validate.\n"
                : "Touch corners: bottom-left, bottom-right, top-right, top-left.\n";
        }

        GUI.Label(new Rect(30, 30, 760, 260), text, style);
    }

    private void DrawManualBoardCalibrationPanel()
    {
        bool show = manualBoardCalibrationActive || Time.unscaledTime < manualCalibrationStatusUntil;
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

        Rect box = new Rect(Screen.width - 490f, 202f, 470f, manualBoardCalibrationActive ? 210f : 128f);
        Color previousColor = GUI.color;
        GUI.color = new Color(0.06f, 0.065f, 0.075f, 0.96f);
        GUI.Box(box, GUIContent.none, boxStyle);
        GUI.color = previousColor;
        GUILayout.BeginArea(new Rect(box.x + 15f, box.y + 10f, box.width - 30f, box.height - 20f));
        GUILayout.Label("MANUAL BOARD CALIBRATION — XY", titleStyle);

        if (manualBoardCalibrationActive)
        {
            GUILayout.Label(
                $"화면 커서 이동: X {manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm   " +
                $"Y {manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm",
                bodyStyle);
            GUILayout.Label("← → ↑ ↓  : 화살표 방향으로 매핑 이동 (기본 1 mm)", bodyStyle);
            GUILayout.Label("Shift+화살표: 0.1 mm   Ctrl+화살표: 5 mm", bodyStyle);
            GUILayout.Label("Enter 또는 F10: 저장   Esc: 원래 calibration으로 복원", bodyStyle);
        }
        else
        {
            GUILayout.Label(manualCalibrationStatusMessage, bodyStyle);
        }

        GUILayout.EndArea();
    }

    private void DrawPostCalibrationPanel()
    {
        bool show = postCalibrationActive || Time.unscaledTime < postCalibrationStatusUntil;
        if (!show)
            return;

        GUIStyle boxStyle = new GUIStyle(GUI.skin.box);
        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 17,
            fontStyle = FontStyle.Bold,
            wordWrap = true
        };
        titleStyle.normal.textColor = Color.white;
        GUIStyle bodyStyle = new GUIStyle(titleStyle)
        {
            fontSize = 15,
            fontStyle = FontStyle.Normal
        };

        Rect box = new Rect(Screen.width - 470f, 202f, 450f, postCalibrationActive ? 205f : 128f);
        Color previousColor = GUI.color;
        GUI.color = new Color(0.03f, 0.045f, 0.06f, 0.95f);
        GUI.Box(box, GUIContent.none, boxStyle);
        GUI.color = previousColor;
        GUILayout.BeginArea(new Rect(box.x + 14f, box.y + 10f, box.width - 28f, box.height - 20f));
        GUILayout.Label("POST CALIBRATION — 8점 보정 + 중앙 검증", titleStyle);

        if (postCalibrationActive)
        {
            if (postCalibrationAwaitingCenter)
            {
                GUILayout.Label("8/8 완료 · 사용하지 않은 중앙점 최종 검증", bodyStyle);
                GUILayout.Label(
                    $"후보 이동: {postCalibrationCandidateCorrectionWorld.magnitude * 1000f:0.00} mm  " +
                    $"학습 RMS: {postCalibrationTrainingRmsBeforeMm:0.00} → {postCalibrationTrainingRmsAfterMm:0.00} mm",
                    bodyStyle);
                GUILayout.Label($"학습 최대 잔차: {postCalibrationTrainingMaxAfterMm:0.00} mm", bodyStyle);
            }
            else
            {
                Vector2Int cell = GetPostCalibrationCorrectionCell(postCalibrationPointIndex);
                GUILayout.Label($"보정점 {postCalibrationPointIndex + 1}/8 · 좌표 ({cell.x},{cell.y})", bodyStyle);
            }

            GUILayout.Label("표시된 점에 펜촉을 대고 햅틱 버튼을 눌러 기록하세요. F10: 취소", bodyStyle);
        }
        else
        {
            GUILayout.Label(postCalibrationStatusMessage, bodyStyle);
        }

        GUILayout.EndArea();
    }

    private void DrawCoordinateOverlay()
    {
        Vector3 tipWorld = GetHapticTipWorldPosition();
        Vector3 gimbalWorld = hapticPlugin != null
            ? hapticPlugin.GetGimbalPositionWorld()
            : stylusTip != null ? stylusTip.position : Vector3.zero;
        Vector3 tipDeviceMm = hapticPlugin != null ? hapticPlugin.TipPositionDeviceMm : Vector3.zero;
        Vector3 gimbalDeviceMm = hapticPlugin != null ? hapticPlugin.GimbalPositionDeviceMm : Vector3.zero;
        float clearanceMm = GetDisplayNormalClearanceMm(out Vector3 displayNormal, out bool clearanceValid);
        bool displayCoordinatesValid = TryGetDisplayBoardCoordinatesMm(
            tipWorld,
            out Vector3 tipDisplayMm,
            out Vector3 displayXAxis,
            out Vector3 displayYAxis,
            out Vector3 displayZAxis);
        Vector3 gimbalDisplayMm = Vector3.zero;
        if (displayCoordinatesValid)
            TryGetDisplayBoardCoordinatesMm(gimbalWorld, out gimbalDisplayMm, out _, out _, out _);

        Vector3 tipDeviceDelta = tipDeviceMm - coordinateOverlayReferenceTipDeviceMm;
        Vector3 gimbalDeviceDelta = gimbalDeviceMm - coordinateOverlayReferenceGimbalDeviceMm;
        Vector3 tipWorldDelta = tipWorld - coordinateOverlayReferenceTipWorld;
        Vector3 gimbalWorldDelta = gimbalWorld - coordinateOverlayReferenceGimbalWorld;
        Vector3 tipDisplayDeltaMm = tipDisplayMm - coordinateOverlayReferenceTipDisplayMm;
        Vector3 gimbalDisplayDeltaMm = gimbalDisplayMm - coordinateOverlayReferenceGimbalDisplayMm;
        float clearanceDeltaMm = clearanceValid && !float.IsNaN(coordinateOverlayReferenceClearanceMm)
            ? clearanceMm - coordinateOverlayReferenceClearanceMm
            : float.NaN;

        GUIStyle boxStyle = new GUIStyle(GUI.skin.box);
        boxStyle.normal.background = Texture2D.whiteTexture;
        Color previousColor = GUI.color;
        GUI.color = new Color(0.015f, 0.02f, 0.03f, 0.94f);
        GUI.Box(new Rect(30f, 286f, 660f, 500f), GUIContent.none, boxStyle);
        GUI.color = previousColor;

        GUIStyle style = new GUIStyle(GUI.skin.label)
        {
            fontSize = 19,
            fontStyle = FontStyle.Bold,
            richText = true,
            wordWrap = false,
            alignment = TextAnchor.UpperLeft
        };
        style.normal.textColor = Color.white;

        string clearanceText = clearanceValid
            ? $"{clearanceMm,8:0.00} mm   Δ {clearanceDeltaMm,8:+0.00;-0.00;0.00} mm"
            : "보드 캘리브레이션 필요";
        string displayCoordinateText = displayCoordinatesValid
            ? $"Gimbal  X {gimbalDisplayMm.x,8:0.00}  Y {gimbalDisplayMm.y,8:0.00}  Z {gimbalDisplayMm.z,8:0.00}\n" +
              $"       ΔX {gimbalDisplayDeltaMm.x,8:+0.00;-0.00;0.00} ΔY {gimbalDisplayDeltaMm.y,8:+0.00;-0.00;0.00} ΔZ {gimbalDisplayDeltaMm.z,8:+0.00;-0.00;0.00}\n" +
              $"Tip     X {tipDisplayMm.x,8:0.00}  Y {tipDisplayMm.y,8:0.00}  Z {tipDisplayMm.z,8:0.00}\n" +
              $"       ΔX {tipDisplayDeltaMm.x,8:+0.00;-0.00;0.00} ΔY {tipDisplayDeltaMm.y,8:+0.00;-0.00;0.00} ΔZ {tipDisplayDeltaMm.z,8:+0.00;-0.00;0.00}\n"
            : "보드 캘리브레이션 필요\n";
        string stage = inputMode == 1 ? remoteMotionStage.ToString() : "Remote 모드 아님";
        string text =
            "<size=23><b>현재 스타일러스 좌표</b></size>  <size=16>(V: 숨기기 / 다시 켜면 Δ 기준 초기화)</size>\n" +
            "<color=#7DFF9B>Display 보드 중앙 기준 [mm]</color>  <size=15>(X: 좌→우, Y: 아래→위, Z: 법선)</size>\n" +
            displayCoordinateText +
            "<color=#62C8FF>디바이스 좌표 [mm]</color>\n" +
            $"Gimbal  X {gimbalDeviceMm.x,8:0.00}  Y {gimbalDeviceMm.y,8:0.00}  Z {gimbalDeviceMm.z,8:0.00}\n" +
            $"       ΔX {gimbalDeviceDelta.x,8:+0.00;-0.00;0.00} ΔY {gimbalDeviceDelta.y,8:+0.00;-0.00;0.00} ΔZ {gimbalDeviceDelta.z,8:+0.00;-0.00;0.00}\n" +
            $"Tip     X {tipDeviceMm.x,8:0.00}  Y {tipDeviceMm.y,8:0.00}  Z {tipDeviceMm.z,8:0.00}\n" +
            $"       ΔX {tipDeviceDelta.x,8:+0.00;-0.00;0.00} ΔY {tipDeviceDelta.y,8:+0.00;-0.00;0.00} ΔZ {tipDeviceDelta.z,8:+0.00;-0.00;0.00}\n" +
            "<color=#FFD166>Unity 월드 좌표 [m]</color>\n" +
            $"Gimbal  X {gimbalWorld.x,8:0.0000} Y {gimbalWorld.y,8:0.0000} Z {gimbalWorld.z,8:0.0000}   " +
            $"Δ({gimbalWorldDelta.x:+0.0000;-0.0000;0.0000}, {gimbalWorldDelta.y:+0.0000;-0.0000;0.0000}, {gimbalWorldDelta.z:+0.0000;-0.0000;0.0000})\n" +
            $"Tip     X {tipWorld.x,8:0.0000} Y {tipWorld.y,8:0.0000} Z {tipWorld.z,8:0.0000}   " +
            $"Δ({tipWorldDelta.x:+0.0000;-0.0000;0.0000}, {tipWorldDelta.y:+0.0000;-0.0000;0.0000}, {tipWorldDelta.z:+0.0000;-0.0000;0.0000})\n" +
            "<color=#7DFF9B>디스플레이 법선 기준</color>\n" +
            $"높이: {clearanceText}\n" +
            $"중앙축(World): X축({displayXAxis.x:0.00},{displayXAxis.y:0.00},{displayXAxis.z:0.00}) " +
            $"Y축({displayYAxis.x:0.00},{displayYAxis.y:0.00},{displayYAxis.z:0.00}) " +
            $"Z축({displayZAxis.x:0.00},{displayZAxis.y:0.00},{displayZAxis.z:0.00})\n" +
            $"현재 위치 법선(World): X {displayNormal.x:0.000}  Y {displayNormal.y:0.000}  Z {displayNormal.z:0.000}\n" +
            $"Remote stage: {stage}";

        GUI.Label(new Rect(48f, 300f, 630f, 480f), text, style);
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

        Vector3 center = Bilinear(corners[0], corners[1], corners[2], corners[3], 0.5f, 0.5f);
        Vector3 leftCenter = Bilinear(corners[0], corners[1], corners[2], corners[3], 0f, 0.5f);
        Vector3 rightCenter = Bilinear(corners[0], corners[1], corners[2], corners[3], 1f, 0.5f);
        Vector3 bottomCenter = Bilinear(corners[0], corners[1], corners[2], corners[3], 0.5f, 0f);
        Vector3 topCenter = Bilinear(corners[0], corners[1], corners[2], corners[3], 0.5f, 1f);

        Vector3 horizontal = rightCenter - leftCenter;
        Vector3 vertical = topCenter - bottomCenter;
        if (horizontal.sqrMagnitude <= 0.00000001f || vertical.sqrMagnitude <= 0.00000001f)
            return false;

        displayXAxis = horizontal.normalized;
        vertical -= displayXAxis * Vector3.Dot(vertical, displayXAxis);
        if (vertical.sqrMagnitude <= 0.00000001f)
            return false;

        displayYAxis = vertical.normalized;
        displayZAxis = Vector3.Cross(displayXAxis, displayYAxis).normalized;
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

    private float GetDisplayNormalClearanceMm(out Vector3 displayNormal, out bool valid)
    {
        displayNormal = Vector3.zero;
        valid = IsCalibrated && unityBoard != null && stylusTip != null;
        if (!valid)
            return float.NaN;

        Vector3 tipWorld = GetHapticTipWorldPosition();
        Vector3 surfaceWorld = ProjectStylusPositionOntoBoardSurface(tipWorld);
        Vector2Int referenceCell = IsValidXaiCell(currentCell)
            ? currentCell
            : new Vector2Int(unityBoard.boardSize / 2, unityBoard.boardSize / 2);
        displayNormal = GetBoardNormalFacingStylus(referenceCell, surfaceWorld);
        return Vector3.Dot(tipWorld - surfaceWorld, displayNormal) * 1000f;
    }
}
