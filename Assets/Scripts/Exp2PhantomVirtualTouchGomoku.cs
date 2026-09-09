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

    private struct TouchSourceClassification
    {
        public string sourceLabel;
        public string method;
        public bool reliable;
        public bool stylusPoseValid;
        public Vector2 touchUv;
        public Vector2 stylusUv;
        public float planarDistanceCells;
        public float surfaceDistanceMm;
    }

    public enum XaiHapticFeedbackMode
    {
        Attractive = 0,
        Repulsive = 1,
        Mixed = 2
    }

    public enum MixedForceVectorUiVersion
    {
        SplitDominantComponentV1_0 = 10,
        UnifiedResultantV1_1 = 11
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

    [Header("UI Language")]
    public UiLanguage uiLanguage = UiLanguage.Korean;

    [Header("Keyboard Fallback")]
    public KeyCode baselineModeKey = KeyCode.Alpha0;
    public KeyCode remoteModeKey = KeyCode.Alpha1;
    public KeyCode asymmetricBimanualModeKey = KeyCode.Alpha2;
    public KeyCode hapticSharedControlModeKey = KeyCode.Alpha3;
    public KeyCode attractiveFeedbackKey = KeyCode.A;
    [Tooltip("Repulsive feedback uses P because R is reserved for the plausible-wrong controlled-scenario pool.")]
    public KeyCode repulsiveFeedbackKey = KeyCode.P;
    public KeyCode mixedFeedbackKey = KeyCode.M;
    public KeyCode virtualTouchKey = KeyCode.T;
    public KeyCode shadowToggleKey = KeyCode.S;
    public KeyCode resetCalibrationKey = KeyCode.C;
    public KeyCode newGameKey = KeyCode.N;
    [Tooltip("Toggle the live tip/gimbal coordinate overlay used to inspect Remote Control motion.")]
    public KeyCode coordinateOverlayKey = KeyCode.V;
    [Tooltip("Toggle Exp2 between the default right-hand layout (board right) and left-hand layout (board left).")]
    public KeyCode handednessLayoutToggleKey = KeyCode.L;

    [Header("Handedness Layout (Exp2)")]
    [Tooltip("Default remains right-handed: board on the right and explanation cards on the left.")]
    public bool leftHandedLayout = false;
    [Tooltip("Horizontal distance in canvas units from the screen center to the board center.")]
    public float handednessBoardHorizontalOffset = 260f;

    [Header("Calibration")]
    public bool autoStartCalibration = true;
    public float markerSize = 0.02f;
    public bool showCalibrationMarkers = false;
    public Color centerValidationMarkerColor = new Color(0.1f, 0.85f, 1f, 0.45f);
    public float centerValidationMarkerSize = 72f;

    [Header("Stable Touch Plane Calibration (3x3 Training + 5 Validation)")]
    [Tooltip("Use averaged steady screen contacts with the independently calibrated Phantom tip. Disable this to use the preserved haptic-button calibration path.")]
    public bool useTouchPlaneCalibration = true;
    [HideInInspector] public int touchPlaneTargetInsetCells = 0;
    [Tooltip("Maximum distance from the displayed target that a calibration touch may be accepted.")]
    [Range(0.5f, 3f)] public float touchPlaneTargetToleranceCells = 1.5f;
    [Tooltip("Seconds of continuous, stable contact averaged for each calibration point.")]
    [Range(0.2f, 1.5f)] public float touchPlaneStableHoldSeconds = 0.55f;
    [Tooltip("Minimum fresh Phantom samples required inside the stable-contact window.")]
    [Range(6, 60)] public int touchPlaneStableMinimumSamples = 12;
    [Tooltip("Maximum 3D tip spread around the robust median during a stable-contact window.")]
    [Range(0.25f, 5f)] public float touchPlaneStableMaximumTipSpreadMm = 1.5f;
    [Tooltip("Maximum touchscreen UV spread, expressed in board cells, during a stable-contact window.")]
    [Range(0.05f, 1f)] public float touchPlaneStableMaximumUvSpreadCells = 0.35f;
    [Tooltip("Reject the 3x3 flat-plane solution when its physical plane-normal/Z RMS exceeds this value. Total RMS is logged but is not used for this gate.")]
    [Range(0.5f, 10f)] public float touchPlaneMaximumTrainingRmsMm = 3f;
    [Tooltip("Reject the 3x3 mapping when its in-plane XY training RMS exceeds this value. Held-out points still decide whether the XY mapping generalizes.")]
    [Range(0.5f, 20f)] public float touchPlaneMaximumTrainingTangentialRmsMm = 5f;
    [Tooltip("Reject without saving when the five held-out contacts exceed this RMS or any single-point error along the physical display normal (Z).")]
    [Range(0.5f, 15f)] public float touchPlaneMaximumCenterErrorMm = 5f;
    [Tooltip("Reject without saving when the five held-out contacts exceed this in-plane XY RMS or any single-point XY error.")]
    [Range(0.5f, 20f)] public float touchPlaneMaximumValidationTangentialRmsMm = 5f;
    [Tooltip("Allow a planar u*v term only when it improves both training and held-out in-plane RMS by at least this amount. It can never bend Z.")]
    public bool touchPlaneEnableInPlaneXyCorrection = true;
    [Range(0.05f, 3f)] public float touchPlaneMinimumXyCorrectionImprovementMm = 0.25f;

    [Header("Legacy Joint Touch Calibration (Preserved, Inactive)")]
    [Tooltip("For the second pass at each target, require at least this much pen-axis angle change from the first pass.")]
    [Range(5f, 45f)] public float touchPlaneMinimumRepeatTiltDegrees = 12f;
    [Tooltip("Reject a solved tip offset shorter than this physically plausible value.")]
    [Range(0f, 30f)] public float touchPlaneMinimumTipOffsetMm = 5f;
    [Tooltip("Reject a solved tip offset longer than this physically plausible value.")]
    [Range(20f, 120f)] public float touchPlaneMaximumTipOffsetMm = 80f;
    [Tooltip("Editor-only convenience. Keep disabled for real calibration so a mouse click cannot masquerade as display contact.")]
    public bool allowMouseTouchPlaneCalibrationForDebug = false;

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
    [Tooltip("Selected from the startup prompt. Practice sessions use a three-minute game limit.")]
    public bool practiceSession;

    [Header("Controlled Scenarios (Exp2)")]
    public bool enableControlledScenarios = true;
    public string controlledScenarioConfigFile = "Exp2ControlledScenarios.json";
    [Range(3f, 5f)] public float controlledScenarioOrientationSeconds = 3f;
    public bool controlledScenarioAutoAdvanceOnNoConflict = true;
    [Tooltip("Maximum duration of one Q/W/Z/X/E/R controlled-condition session. Prepared board segments cycle until this five-minute timer expires.")]
    [Min(30f)] public float controlledScenarioSessionSeconds = 300f;
    [Tooltip("The controlled-session countdown remains hidden until this many seconds are left.")]
    [Range(1f, 30f)] public float controlledScenarioSessionWarningSeconds = 10f;
    [Tooltip("Delay between stones while replaying the controlled record from its first move.")]
    [Range(0.15f, 1.5f)] public float controlledScenarioReplayMoveSeconds = 1f;
    [Tooltip("How long the completed initial position remains visible before live play begins.")]
    [Range(0.25f, 3f)] public float controlledScenarioReplayFinalHoldSeconds = 3f;

    [Header("Free Game Time Limit")]
    [Tooltip("Maximum duration of one normal Exp2 free game, measured from the first accepted user-intent selection.")]
    [Min(30f)] public float freeGameSessionSeconds = 300f;
    [Tooltip("The free-game countdown remains hidden until this many seconds are left.")]
    [Range(1f, 60f)] public float freeGameSessionWarningSeconds = 10f;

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
    [Tooltip("Save the current complete calibration as the best profile for the active right/left-hand layout.")]
    public KeyCode saveCalibrationProfileKey = KeyCode.F5;
    [Tooltip("Restore the best calibration profile for the active right/left-hand layout.")]
    public KeyCode loadCalibrationProfileKey = KeyCode.F6;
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

    [Header("Pen/Finger Touch Classification (Exp2)")]
    [Tooltip("Toggles a non-placing touch-source test session.")]
    public KeyCode touchClassificationTestKey = KeyCode.F1;
    [Tooltip("Maximum board-normal tip distance for associating a generic touchscreen contact with the Phantom stylus.")]
    [Range(0.001f, 0.02f)] public float penTouchMaximumSurfaceDistance = 0.005f;
    [Tooltip("Maximum continuous board-cell distance between a touchscreen contact and the projected Phantom tip.")]
    [Range(0.1f, 1.5f)] public float penTouchMaximumPlanarDistanceCells = 0.5f;
    public bool logTouchSourceClassification = true;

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
    [Tooltip("Remote-only clearance above the calibrated display while expressing the AI position. The default 3 mm clearance avoids striking the display.")]
    [Range(0f, 0.01f)] public float remoteDecisionHoverHeight = 0.003f;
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
    [Range(0.001f, 0.01f)] public float remoteHoverTravelPlanarTolerance = 0.004f;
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
    [Tooltip("Legacy option that requires physical display contact before the Remote dwell timer starts. Disabled for the safer 3 mm above-display pose.")]
    public bool remoteRequirePhysicalSurfaceContact = false;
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
    [Range(0.1f, 0.75f)] public float physicalConflictArrivalToleranceCells = 0.50f;
    [Tooltip("Maximum board-normal distance from the calibrated display surface that counts as arrival.")]
    [Range(0.005f, 0.03f)] public float physicalConflictArrivalNormalTolerance = 0.015f;

    [Header("Shared XAI Mode")]
    [Tooltip("A/R/M-selectable haptic field used by every Exp2 physical-interaction mode. Modes without held-stylus feedback retain the selection for the next applicable feedback phase.")]
    public XaiHapticFeedbackMode xaiHapticFeedbackMode = XaiHapticFeedbackMode.Mixed;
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
    [Tooltip("Mixed UI 1.0 switches between separate blue/red component arrows. Mixed UI 1.1 shows one yellow resultant arrow matching the smoothed force command sent to the device.")]
    public MixedForceVectorUiVersion mixedForceVectorUiVersion = MixedForceVectorUiVersion.UnifiedResultantV1_1;
    [Tooltip("Maximum on-screen length of the Mixed resultant arrow. Its length scales linearly from 0 to the configured maximum total force.")]
    [Range(0.5f, 5f)] public float xaiMixedResultantMaxLengthCells = 2.5f;
    [Tooltip("Developer-only component arrows for legacy Mixed UI 1.0. Mixed UI 1.1 always hides these arrows so the participant sees only the actual resultant command.")]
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

    private string LocalizedTouchSourceLabel(string source)
    {
        if (!UseEnglishUi)
            return source;

        return string.Equals(source, "아직 입력 없음", StringComparison.Ordinal)
            ? "No input yet"
            : source;
    }

    private int calibrationIndex;
    private bool centerValidationComplete;
    private Vector3 centerValidationMeasuredWorld;
    private Vector3 centerValidationPredictedWorld;
    private float centerValidationErrorMm;
    private GameObject calibrationCenterMarker;
    private readonly TouchPlaneBoardCalibration touchPlaneCalibration = new TouchPlaneBoardCalibration();
    private readonly StableTouchPlaneBoardCalibration stableTouchPlaneCalibration =
        new StableTouchPlaneBoardCalibration();
    private bool touchPlaneCalibrationActive;
    private GameObject touchPlaneCalibrationTargetMarker;
    private TouchPlaneBoardCalibrationResult lastTouchPlaneCalibrationResult;
    private readonly List<float> stableTouchContactTimes = new List<float>(96);
    private readonly List<Vector2> stableTouchContactUvs = new List<Vector2>(96);
    private readonly List<Vector3> stableTouchContactTipDeviceMm = new List<Vector3>(96);
    private readonly List<Vector3> stableTouchContactGimbalDeviceMm = new List<Vector3>(96);
    private readonly List<Quaternion> stableTouchContactRotations = new List<Quaternion>(96);
    private bool stableTouchContactCapturedUntilRelease;
    private float nextStableTouchStatusLogTime;
    private bool boardCalibrationUsesJointTipOffset;
    private Vector3 boardJointTipOffsetDeviceMm;
    private string boardCalibrationMethod = "legacy_haptic_button_bilinear";
    private bool boardCalibrationUsesPiecewiseGrid;
    private readonly Vector2[] boardPiecewiseGridTouchUvs = new Vector2[PiecewiseGridPointCount];
    private readonly Vector3[] boardPiecewiseGridWorld = new Vector3[PiecewiseGridPointCount];
    private const int PostCalibrationCorrectionPointCount = 8;
    private readonly Vector3[] postCalibrationExpectedWorld = new Vector3[PostCalibrationCorrectionPointCount];
    private readonly Vector3[] postCalibrationMeasuredWorld = new Vector3[PostCalibrationCorrectionPointCount];
    private readonly Vector3[] postCalibrationOriginalCorners = new Vector3[CalibrationCornerCount];
    private readonly Vector3[] postCalibrationOriginalPiecewiseGridWorld =
        new Vector3[PiecewiseGridPointCount];
    private bool postCalibrationOriginalUsesPiecewiseGrid;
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
    private GameObject touchClassificationTestPanel;
    private Text touchClassificationTestText;
    private GameObject touchClassificationTouchMarker;
    private GameObject touchClassificationStylusMarker;
    private bool touchClassificationTestActive;
    private int touchClassificationTestTotal;
    private int touchClassificationTestPenCount;
    private int touchClassificationTestFingerCount;
    private string lastClassifiedTouchSource = "아직 입력 없음";
    private string lastTouchClassificationMethod = "none";
    private bool lastTouchClassificationReliable;
    private bool lastTouchStylusPoseValid;
    private Vector2 lastClassifiedTouchUv;
    private Vector2 lastClassifiedStylusUv;
    private float lastTouchPlanarDistanceCells = float.PositiveInfinity;
    private float lastTouchSurfaceDistanceMm = float.PositiveInfinity;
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
#if ENABLE_INPUT_SYSTEM
    private bool inputSystemPenPressObserved;
    private bool inputSystemMousePressObserved;
    private readonly HashSet<int> inputSystemTouchPressesObserved = new HashSet<int>();
    private readonly HashSet<int> inputSystemTouchPressesCurrent = new HashSet<int>();
#endif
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
    private ExperimentLoggingHealthBanner loggingHealthBanner;
    private bool experimentSessionInitialized;
    private int experimentGameNo = 1;
    private int experimentMoveNo;
    private int startedGameLogNo = -1;
    private int completedGameLogNo = -1;
    private long experimentMoveEventSequence;
    private bool confidenceValueVisible = false;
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
    private bool controlledScenarioSessionActive;
    private string controlledScenarioSessionTriggerKey = string.Empty;
    private float controlledScenarioSessionStartedAt;
    private float controlledScenarioSessionDeadline;
    private int controlledScenarioSessionConflictCount;
    private bool controlledScenarioSessionWarningLogged;
    private bool controlledScenarioReplayActive;
    private bool controlledScenarioAwaitingStartChoice;
    private bool controlledScenarioResultPending;
    private int controlledScenarioPendingPoolIndex = -1;
    private float controlledScenarioSessionPausedAt;
    private bool controlledScenarioLiveOpeningActive;
    private bool controlledScenarioLiveContinuationActive;
    private Coroutine controlledScenarioReplayCoroutine;
    private int controlledScenarioReplayPly;
    private int controlledScenarioReplayTotalPlies;
    private bool freeGameSessionActive;
    private float freeGameSessionStartedAt;
    private float freeGameSessionDeadline;
    private bool freeGameSessionWarningLogged;
    private float controlledScenarioOrientationStartedAt;
    private float controlledScenarioReadyAt;
    private bool controlledScenarioOrientationBlockLogged;
    private float controlledScenarioMaximumTargetDeviationMm;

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
        public string formatVersion = "3.0";
        public string timestampLocal;
        public string experimentId;
        public string handedness;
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
        if (experimentSessionInitialized)
            LogGameLifecycleEndOnce(
                0,
                experimentMoveNo > 0 ? "component_disabled_aborted" : "component_disabled_empty",
                "unity_component_disabled",
                false,
                false);
        SetModeGuideVisible(false);
        StopTouchPlaneCalibration();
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

        ApplyHandednessLayoutPosition();
        EnsureXaiInfoUi();
        SetXaiInfoUiVisible(false);
        ConfigureTipOffsetCalibration();

        if (!TryLoadSharedBestCalibrationProfile(false) &&
            !TryLoadCalibration() &&
            autoStartCalibration)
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

        if (WasKeyPressed(saveCalibrationProfileKey))
            SaveFullCalibrationProfile(true);

        if (WasKeyPressed(loadCalibrationProfileKey))
            TryLoadSharedBestCalibrationProfile(true);

        if (experimentSessionPrompt != null)
            return;

        if (unityBoard == null)
            return;

        if (WasKeyPressed(handednessLayoutToggleKey))
        {
            ToggleHandednessLayout();
            UpdateStatusText();
            return;
        }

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

        if (WasKeyPressed(touchClassificationTestKey))
            ToggleTouchClassificationTestSession();

        if (touchClassificationTestActive)
        {
            ProcessScreenBoardInput();
            UpdateTouchClassificationTestPanel();
            UpdateStatusText();
            return;
        }

        if (WasKeyPressed(ModeGuideToggleKey))
            ToggleModeGuidePanel();

        if (ProcessPhysicalControlModeHotkeys())
        {
            UpdateStatusText();
            return;
        }

        if (ProcessControlledScenarioHotkeys())
        {
            UpdateStatusText();
            return;
        }

        if (controlledScenarioAwaitingStartChoice)
        {
            if (WasKeyPressed(KeyCode.B))
                StartPreparedControlledScenarioImmediately();
            else if (WasKeyPressed(KeyCode.N))
                StartControlledScenarioReplay();
            UpdateStatusText();
            return;
        }

        if (controlledScenarioReplayActive)
        {
            if (WasKeyPressed(newGameKey))
                StartControlledScenarioReplay();
            UpdateStatusText();
            return;
        }

        if (controlledScenarioResultPending)
        {
            UpdateStatusText();
            return;
        }

        if (UpdateControlledScenarioSessionTimer())
        {
            UpdateStatusText();
            return;
        }

        if (UpdateFreeGameSessionTimer())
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

        if (WasKeyPressed(attractiveFeedbackKey))
            SetXaiHapticFeedbackMode(XaiHapticFeedbackMode.Attractive);

        bool repulsiveFeedbackPressed = WasKeyPressed(repulsiveFeedbackKey);
        if (repulsiveFeedbackPressed)
            SetXaiHapticFeedbackMode(XaiHapticFeedbackMode.Repulsive);

        if (WasKeyPressed(mixedFeedbackKey))
            SetXaiHapticFeedbackMode(XaiHapticFeedbackMode.Mixed);

        // P selects Repulsive feedback. R is reserved for a controlled scenario.
        // Calibration reset remains C.
        bool resetKeyConflictsWithRepulsive = resetCalibrationKey == repulsiveFeedbackKey;
        if (!resetKeyConflictsWithRepulsive && WasKeyPressed(resetCalibrationKey))
            ResetCalibration();

        if (WasKeyPressed(newGameKey))
        {
            if (controlledScenarioActive)
                StartControlledScenarioReplay();
            else
                OnNewGameClicked();
        }

        if (WasKeyPressed(shadowToggleKey))
            TriggerToggleStylusShadow();

        if (WasKeyPressed(virtualTouchKey))
            TriggerToggleStylusLowerButtonTouch();

        if (WasKeyPressed(coordinateOverlayKey))
            ToggleCoordinateOverlay();

        if (IsScreenOnlyFallbackActive())
        {
            if (IsSharedXaiMode())
            {
                EnsureAssistTarget();
                UpdateSharedXaiMode();
            }
            UpdateStatusText();
            return;
        }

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

        tipCalibrationRuntime.calibrationFileName = leftHandedLayout
            ? "tip_calibration_left_hand.json"
            : "tip_calibration.json";
        tipCalibrationRuntime.CalibrationFinished -= OnTipCalibrationFinished;
        tipCalibrationRuntime.CalibrationFinished += OnTipCalibrationFinished;
        tipCalibrationRuntime.Configure(hapticPlugin, tipCalibrationKey, tipResidualCheckKey);
        tipCalibrationRuntime.SetUseEnglishUi(UseEnglishUi);
        // Route Exp2 shortcuts through this controller's proven input path.
        // Leaving the runtime listener enabled would process one key twice.
        tipCalibrationRuntime.SetKeyboardShortcutInputEnabled(false);
        Debug.Log(
            "[TipCalibration][Exp2] F9 tip calibration and F10 manual board XY correction shortcuts are ready. " +
            "Handedness=" + GetHandednessLabel() +
            ", file=" + tipCalibrationRuntime.calibrationFileName + ".");
    }

    private string GetHandednessProfileId()
    {
        return leftHandedLayout
            ? SharedCalibrationProfileStore.LeftHandProfileId
            : SharedCalibrationProfileStore.RightHandProfileId;
    }

    private string GetHandednessLabel()
    {
        return leftHandedLayout ? "left_hand" : "right_hand";
    }

    private void ApplyHandednessLayoutPosition()
    {
        if (unityBoard == null || unityBoard.boardRect == null)
            return;

        RectTransform boardRect = unityBoard.boardRect;
        float horizontalOffset = Mathf.Max(
            1f,
            Mathf.Abs(handednessBoardHorizontalOffset));
        Vector2 boardPosition = boardRect.anchoredPosition;
        boardPosition.x = leftHandedLayout ? -horizontalOffset : horizontalOffset;
        boardRect.anchoredPosition = boardPosition;
        PositionXaiInfoUi();
    }

    private void ToggleHandednessLayout()
    {
        if (IsAnyDeveloperCalibrationActive || touchPlaneCalibrationActive)
        {
            Debug.LogWarning(
                "[Gomoku][Exp2] L handedness toggle ignored while calibration is active.");
            return;
        }

        string previousHandedness = GetHandednessLabel();
        if (IsCalibrated)
            SaveCalibration(false);

        DisableXaiFeedbackForce();
        ClearAssistMove(false);
        if (hapticPlugin != null)
            hapticPlugin.DisableSpring();

        leftHandedLayout = !leftHandedLayout;
        ApplyHandednessLayoutPosition();
        ConfigureTipOffsetCalibration();

        bool loaded = TryLoadSharedBestCalibrationProfile(false) ||
                      TryLoadCalibration();
        if (!loaded)
            ResetCalibration(false);

        PositionXaiInfoUi();
        string currentHandedness = GetHandednessLabel();
        LogExperimentEvent(
            "handedness_layout_changed",
            "{\"from\":\"" + previousHandedness +
            "\",\"to\":\"" + currentHandedness +
            "\",\"board_side\":\"" + (leftHandedLayout ? "left" : "right") +
            "\",\"description_side\":\"" + (leftHandedLayout ? "right" : "left") +
            "\",\"calibration_loaded\":" + (loaded ? "true" : "false") + "}");
        Debug.Log(
            "[Gomoku][Exp2] L layout changed to " + currentHandedness +
            ": board=" + (leftHandedLayout ? "left" : "right") +
            ", description=" + (leftHandedLayout ? "right" : "left") +
            ", calibration=" + (loaded ? "loaded" : "new calibration required") + ".");
    }

    private void ProcessTipOffsetCalibrationShortcuts()
    {
        if (WasKeyPressed(KeyCode.F9))
        {
            if (manualBoardCalibrationActive)
                CancelManualBoardCalibration(true, "Manual XY calibration cancelled because F9 tip calibration was started.");
            if (postCalibrationActive)
                CancelPostCalibration(true, "Post calibration cancelled because F9 tip calibration was started.");
            if (touchPlaneCalibrationActive && stableTouchPlaneCalibration.TotalSampleCount > 0)
            {
                stableTouchPlaneCalibration.Reset();
                touchPlaneCalibration.Reset();
                ResetStableTouchContactAccumulator(true);
                calibrationIndex = 0;
                ShowTouchPlaneCalibrationTarget();
                Debug.LogWarning(
                    "[StableTouchPlaneCalibration][Exp2] Pending stable-contact samples were cleared because F9 tip calibration was started.");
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
        if (experimentSessionPrompt != null)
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
                    "먼저 5점 보드 calibration을 완료하세요.",
                    "Complete 5-point board calibration first."),
                7f);
            Debug.LogWarning("[ManualCalibration][Exp2] Five-point board calibration and a stylus are required.");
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

        if (postCalibrationActive)
            CancelPostCalibration(true, "Eight-point post calibration was cancelled before manual XY adjustment.");

        for (int i = 0; i < CalibrationCornerCount; i++)
            manualCalibrationOriginalCorners[i] = corners[i];
        manualCalibrationOriginalUsesPiecewiseGrid = boardCalibrationUsesPiecewiseGrid;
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
        if (manualCalibrationXAxisWorld.sqrMagnitude < 0.5f || manualCalibrationYAxisWorld.sqrMagnitude < 0.5f)
        {
            SetManualCalibrationStatus(
                Ui(
                    "보드 X/Y 축을 계산할 수 없습니다. 5점 calibration을 다시 확인하세요.",
                    "Could not calculate the board X/Y axes. Check the 5-point calibration again."),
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
        if (boardCalibrationUsesPiecewiseGrid)
        {
            for (int i = 0; i < PiecewiseGridPointCount; i++)
                boardPiecewiseGridWorld[i] += boardFrameDeltaWorld;
        }

        manualCalibrationCursorOffsetMm += cursorDeltaMm;
        centerValidationPredictedWorld = BoardUvToWorld(new Vector2(0.5f, 0.5f));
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
        centerValidationPredictedWorld = BoardUvToWorld(new Vector2(0.5f, 0.5f));
        centerValidationErrorMm = Vector3.Distance(centerValidationMeasuredWorld, centerValidationPredictedWorld) * 1000f;
        // F10 is a deliberate post-correction. Persist it as the shared best
        // so Exp1 and Exp2 load the same adjusted mapping on the next launch.
        SaveCalibration(false);
        SaveFullCalibrationProfile(true);
        LogExperimentEvent(
            "MANUAL_XY_CALIBRATION",
            "{\"saved\":true,\"cursor_offset_x_mm\":" + manualCalibrationCursorOffsetMm.x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"cursor_offset_y_mm\":" + manualCalibrationCursorOffsetMm.y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        SetManualCalibrationStatus(
            Ui("저장 완료: 화면 커서 X ", "Saved: screen cursor X ") +
            $"{manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm, Y {manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm",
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
        boardCalibrationUsesPiecewiseGrid = manualCalibrationOriginalUsesPiecewiseGrid;
        if (boardCalibrationUsesPiecewiseGrid)
        {
            Array.Copy(
                manualCalibrationOriginalPiecewiseGridWorld,
                boardPiecewiseGridWorld,
                PiecewiseGridPointCount);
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
            SetPostCalibrationStatus("Complete the board calibration before pressing F10.", 7f);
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
        postCalibrationOriginalUsesPiecewiseGrid = boardCalibrationUsesPiecewiseGrid;
        if (postCalibrationOriginalUsesPiecewiseGrid)
        {
            Array.Copy(
                boardPiecewiseGridWorld,
                postCalibrationOriginalPiecewiseGridWorld,
                PiecewiseGridPointCount);
        }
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
            if (postCalibrationOriginalUsesPiecewiseGrid)
            {
                boardCalibrationUsesPiecewiseGrid = true;
                for (int i = 0; i < PiecewiseGridPointCount; i++)
                {
                    boardPiecewiseGridWorld[i] =
                        postCalibrationOriginalPiecewiseGridWorld[i] +
                        result.correctionWorld;
                }
            }

            centerValidationMeasuredWorld = centerMeasuredWorld;
            centerValidationPredictedWorld =
                BoardUvToWorld(new Vector2(0.5f, 0.5f));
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
            boardCalibrationUsesPiecewiseGrid = postCalibrationOriginalUsesPiecewiseGrid;
            if (boardCalibrationUsesPiecewiseGrid)
            {
                Array.Copy(
                    postCalibrationOriginalPiecewiseGridWorld,
                    boardPiecewiseGridWorld,
                    PiecewiseGridPointCount);
            }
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
        if (postCalibrationOriginalUsesPiecewiseGrid &&
            ReferenceEquals(sourceCorners, postCalibrationOriginalCorners) &&
            PiecewiseBilinearGrid.TryCanonicalToWorld(
                postCalibrationOriginalPiecewiseGridWorld,
                new Vector2(u, v),
                out Vector3 piecewiseWorld))
        {
            return piecewiseWorld;
        }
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
        if ((enableTipOffsetCorrection || boardCalibrationUsesJointTipOffset) &&
            hapticPlugin != null &&
            hapticPlugin.TipOffsetCorrectionEnabled)
            return hapticPlugin.GetTipPositionWorld();

        return stylusTip != null ? stylusTip.position : Vector3.zero;
    }

    private void OnTipCalibrationFinished(TipCalibrationResult result)
    {
        if (result == null)
            return;

        pendingTipCalibrationEventPayload =
            "{\"success\":" + (result.success ? "true" : "false") +
            ",\"handedness\":\"" + GetHandednessLabel() + "\"" +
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
            Debug.LogWarning(
                "[Calibration] Tip offset changed. Repeat the 9 stable training contacts and " +
                "5 held-out validation contacts using the corrected stylus tip.");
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
            BeginExperimentSession(experimentParticipantId, experimentSessionNo, false);
            return;
        }

        Canvas canvas = GetMainCanvas();
        if (canvas == null)
        {
            BeginExperimentSession(experimentParticipantId, experimentSessionNo, false);
            return;
        }

        experimentSessionPrompt = GomokuExperimentSessionPrompt.Show(canvas, "Exp2", BeginExperimentSessionFromPrompt, UseEnglishUi);
        if (experimentSessionPrompt == null)
            BeginExperimentSession(experimentParticipantId, experimentSessionNo, false);
    }

    private void BeginExperimentSessionFromPrompt(string participantId, int sessionNo, bool isPractice, bool showConfidenceValue)
    {
        confidenceValueVisible = showConfidenceValue;
        confidenceGroup = showConfidenceValue ? "confidence_o" : "confidence_x";
        BeginExperimentSession(participantId, sessionNo, isPractice);
        experimentSessionPrompt = null;
        inputReadyTime = Time.time + startupInputDelay;
    }

    private void BeginExperimentSession(string participantId, int sessionNo, bool isPractice)
    {
        experimentParticipantId = string.IsNullOrWhiteSpace(participantId) ? "000" : participantId.Trim();
        experimentId = "Exp2";
        practiceSession = isPractice;
        controlledScenarioSessionSeconds = practiceSession ? 180f : 300f;
        freeGameSessionSeconds = practiceSession ? 180f : 300f;
        controlledScenarioSessionWarningSeconds = 10f;
        freeGameSessionWarningSeconds = 10f;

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
        experimentLogger.schemaVersion = GomokuExperimentLogger.CurrentSchemaVersion;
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
            Debug.LogError("[Gomoku][Exp2] Logging failed: " + loggingHealthDetail);
            ShowLoggingHealthBannerForSessionStart();
            return;
        }
        LogExperimentEvent("session_start",
            "{\"experiment_id\":\"Exp2\"" +
            ",\"participant_id\":\"" + EscapeLogString(GomokuExperimentLogger.BuildParticipantCode(experimentParticipantId)) + "\"" +
            ",\"session_no\":" + experimentSessionNo +
            ",\"run_type\":\"" + GetRunTypeLabel() + "\"" +
            ",\"is_practice\":" + (practiceSession ? "true" : "false") +
            ",\"confidence_group\":\"" + EscapeLogString(confidenceGroup) + "\"" +
            ",\"confidence_value_visible\":" + (confidenceValueVisible ? "true" : "false") +
            ",\"game_time_limit_seconds\":" + freeGameSessionSeconds.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"}");
        LogSessionHeader();

        Debug.Log($"[Gomoku][Exp2] Logging to {experimentLogger.SessionLogDirectory}");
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
        api.mappedForceMinNewtons = GetXaiFeedbackMinForceNewtons();
        api.mappedForceMaxNewtons = GetXaiFeedbackMaxTotalForceNewtons();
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
            GomokuExperimentLogger.JsonStringField("handedness", GetHandednessLabel()),
            GomokuExperimentLogger.JsonStringField("board_side", leftHandedLayout ? "left" : "right"),
            GomokuExperimentLogger.JsonStringField("description_side", leftHandedLayout ? "right" : "left"),
            GomokuExperimentLogger.JsonStringField("calibration_profile_id", GetHandednessProfileId()),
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
            GomokuExperimentLogger.JsonStringField("initial_haptic_feedback", GetXaiHapticFeedbackModeLabel().ToLowerInvariant()),
            GomokuExperimentLogger.JsonStringField("mixed_force_vector_ui_version", GetMixedForceVectorUiVersionLabel()),
            GomokuExperimentLogger.JsonStringField("mixed_force_vector_semantics",
                UsesUnifiedMixedForceVectorUi() ? "smoothed_device_command_resultant" : "split_dominant_component"),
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
            GomokuExperimentLogger.JsonFloatField("controlled_game_time_limit_seconds", controlledScenarioSessionSeconds),
            GomokuExperimentLogger.JsonFloatField("controlled_game_countdown_visible_from_seconds", controlledScenarioSessionWarningSeconds),
            GomokuExperimentLogger.JsonFloatField("free_game_time_limit_seconds", freeGameSessionSeconds),
            GomokuExperimentLogger.JsonFloatField("free_game_countdown_visible_from_seconds", freeGameSessionWarningSeconds),
            GomokuExperimentLogger.JsonStringField("free_game_timer_start_trigger", "first_user_intent"),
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
            hapticOrder = "runtime_feedback_sequence_logged";
        if (IsUnassignedValue(session2ModeOrder))
            session2ModeOrder = "runtime_mode_sequence_logged";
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
        return practiceSession ? "practice" : "experiment";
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
        experimentLogger.blockId = GetCurrentBlockId();
        experimentLogger.CurrentGameNo = experimentGameNo;
        experimentLogger.CurrentMoveNo = experimentMoveNo;
        if (unityBoard != null && unityBoard.api != null)
            UpdateApiRequestContext(unityBoard.api);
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
        LogGameLifecycleStartOnce("first_committed_human_move");
        string touchInputType = ResolveTouchInputType(sourceLabel);
        string classificationMethod = ResolveTouchClassificationMethod(sourceLabel);
        bool classificationReliable = ResolveTouchClassificationReliable(sourceLabel);
        experimentMoveNo++;
        if (!preparedMoveIdentity || preparedMoveNo != experimentMoveNo)
            PrepareUpcomingMoveIdentity(experimentMoveNo, outcome);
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
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"" +
            ",\"haptic_condition\":\"" + GetHapticCondition() + "\"" +
            ",\"stylus_hand\":\"" + GetStylusHand() + "\"" +
            ",\"decision_hand\":\"" + GetDecisionHand() + "\"}");
    }

    private void PrepareUpcomingMoveIdentity(int moveNo, string outcome = "")
    {
        experimentMoveEventSequence++;
        string runId = experimentLogger != null && !string.IsNullOrWhiteSpace(experimentLogger.RunId)
            ? experimentLogger.RunId
            : "uninitialized";
        currentMoveTrialId = BuildCurrentMoveTrialId(runId, outcome, moveNo);
        currentMoveEventId =
            currentMoveTrialId + ":E" + experimentMoveEventSequence;
        preparedMoveIdentity = true;
        preparedMoveNo = moveNo;
    }

    private string BuildCurrentMoveTrialId(string runId, string outcome, int moveNo)
    {
        if (controlledScenarioActive &&
            !controlledScenarioLiveContinuationActive &&
            activeControlledScenario != null)
        {
            if (string.Equals(outcome, "controlled_warmup", StringComparison.Ordinal))
            {
                return runId + ":" + activeControlledScenario.scenario_id +
                       ":warmup:" + (activeControlledWarmupIndex + 1);
            }

            return runId + ":" + activeControlledScenario.scenario_id +
                   ":conflict:" + (activeControlledConflictTurnIndex + 1);
        }

        return runId + ":G" + experimentGameNo + ":M" + moveNo;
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
        if (!experimentLoggingEnabled || !experimentSessionInitialized || experimentLogger == null || stylusTip == null || hapticStreamHz <= 0)
            return;

        float period = 1f / Mathf.Max(1, hapticStreamHz);
        if (Time.time < nextHapticSampleTime)
            return;

        Vector3 position = GetHapticTipWorldPosition();
        Vector3 velocity = Vector3.zero;
        if (lastHapticSampleTime >= 0f && Time.time > lastHapticSampleTime)
            velocity = (position - lastHapticSamplePosition) / Mathf.Max(0.0001f, Time.time - lastHapticSampleTime);

        string hapticPhase = GetHapticPhaseLabel();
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
            commandedForce = hapticPlugin.GlobalSpringForceNewtons;
            forceActive = hapticPlugin.SpringGMag > 0f &&
                          commandedForce.sqrMagnitude > 0.00000001f;
        }

        bool attributableForceActive = forceActive &&
                                       (hapticPhase == "AI-move" ||
                                        hapticPhase == "dwell" ||
                                        hapticPhase == "feedback");
        if (!attributableForceActive)
            commandedForce = Vector3.zero;

        Vector3 tipDeviceMm = hapticPlugin != null ? hapticPlugin.TipPositionDeviceMm : Vector3.zero;
        Vector3 gimbalDeviceMm = hapticPlugin != null ? hapticPlugin.GimbalPositionDeviceMm : Vector3.zero;
        Vector3 gimbalWorld = hapticPlugin != null ? hapticPlugin.GetGimbalPositionWorld() : stylusTip.position;
        Vector3 actualForceNewtons = hapticPlugin != null ? hapticPlugin.CurrentForce : Vector3.zero;
        float sampleDeltaMs = lastHapticSampleTime >= 0f ? (Time.time - lastHapticSampleTime) * 1000f : 0f;
        bool deviceConnected = hapticPlugin != null &&
                               !string.Equals(hapticPlugin.ModelType, "Not Connected", StringComparison.OrdinalIgnoreCase);
        bool touchContact = IsTouchContactActive();
        string touchInputType = ResolveActiveTouchInputType(touchContact);
        string touchClassificationMethod = ResolveActiveTouchClassificationMethod(touchContact);
        bool touchClassificationReliable = ResolveActiveTouchClassificationReliable(touchContact);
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
            phase = hapticPhase,
            forcefieldType = GetActiveForcefieldType(attributableForceActive),
            forceReferenceKind = GetForceReferenceKind(attributableForceActive),
            forceReferenceWorld = forceReference,
            touchContact = touchContact,
            stylusButtonPressed = stylusButtonPressed,
            deviceConnected = deviceConnected,
            frameDeltaMs = Time.unscaledDeltaTime * 1000f,
            sampleDeltaMs = sampleDeltaMs,
            gameNo = experimentGameNo,
            midAirTargetActive = midAirTargetActive,
            midAirTargetWorld = midAirTargetActive ? remoteHoverTargetWorld : Vector3.zero,
            gimbalDeviceMm = gimbalDeviceMm,
            gimbalWorld = gimbalWorld,
            moveEventId = attributableForceActive && preparedMoveIdentity ? currentMoveEventId : string.Empty,
            trialId = attributableForceActive && preparedMoveIdentity ? currentMoveTrialId : string.Empty,
            touchInputType = touchInputType,
            touchClassificationMethod = touchClassificationMethod,
            touchClassificationReliable = touchClassificationReliable
        };
        // Force is rendered while the participant is resolving the upcoming
        // move, before LogHumanMoveEvent increments experimentMoveNo.
        int activeMoveNo = attributableForceActive ? experimentMoveNo + 1 : experimentMoveNo;
        experimentLogger.LogHapticSample(position, velocity, commandedForce, attributableForceActive,
            assistTargetCell.x, assistTargetCell.y, activeMoveNo, tipDeviceMm, actualForceNewtons, metadata);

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
        return lastTouchClassificationMethod;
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
#if ENABLE_INPUT_SYSTEM
        // During the F1 test, the result panel and the 100 Hz stream must use
        // the exact same spatial screen-touch classification. A concurrently
        // held haptic button is logged separately and must not overwrite it.
        if (touchClassificationTestActive &&
            Touchscreen.current != null &&
            Touchscreen.current.primaryTouch.press.isPressed)
        {
            return ResolveTouchInputType(lastClassifiedTouchSource);
        }
#endif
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
#if ENABLE_INPUT_SYSTEM
        if (touchClassificationTestActive &&
            Touchscreen.current != null &&
            Touchscreen.current.primaryTouch.press.isPressed)
        {
            return lastTouchClassificationMethod;
        }
#endif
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
#if ENABLE_INPUT_SYSTEM
        if (touchClassificationTestActive &&
            Touchscreen.current != null &&
            Touchscreen.current.primaryTouch.press.isPressed)
        {
            return lastTouchClassificationReliable;
        }
#endif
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

    private bool IsBeHscMode()
    {
        return inputMode == 2;
    }

    private bool IsHapticSharedControlMode()
    {
        return inputMode == 3;
    }

    private string GetStylusHand()
    {
        return inputMode == 2 || inputMode == 3
            ? leftHandedLayout ? "left" : "right"
            : "none";
    }

    private string GetDecisionHand()
    {
        if (inputMode == 2)
            return leftHandedLayout ? "right" : "left";
        if (inputMode == 3)
            return leftHandedLayout ? "left" : "right";
        return "none";
    }

    public void HandleTouchDown()
    {
        if (stylusTip == null || unityBoard == null)
            return;

        if (touchClassificationTestActive)
        {
            Debug.Log("[TouchClassification][Exp2] Haptic-button input ignored during the F1 screen-touch classification test.");
            return;
        }

        if (!CanAcceptControlledScenarioDecision())
            return;

        if (!CanAcceptTouch())
            return;

        if (!IsCalibrated)
        {
            if (touchPlaneCalibrationActive)
                Debug.Log("[TouchPlaneCalibration][Exp2] Use the displayed screen target; haptic-button/keyboard capture is disabled only for the new touch-plane path.");
            else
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
            Debug.Log("[Gomoku] Human move ignored because the board is currently at the AI-turn state. Participant Undo is only available before the opponent AI responds.");
            return;
        }

        if (IsControlledWarmupActive() && !controlledScenarioLiveOpeningActive)
        {
            if (IsHapticSharedControlMode())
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
            if (IsHapticSharedControlMode())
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
        if (controlledScenarioActive && !controlledScenarioLiveContinuationActive)
            StartControlledScenarioReplay();
        else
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

    private void ToggleTouchClassificationTestSession()
    {
        touchClassificationTestActive = !touchClassificationTestActive;
        EnsureTouchClassificationTestPanel();

        if (touchClassificationTestActive)
        {
            touchClassificationTestTotal = 0;
            touchClassificationTestPenCount = 0;
            touchClassificationTestFingerCount = 0;
            lastClassifiedTouchSource = "아직 입력 없음";
            lastTouchClassificationMethod = "none";
            lastTouchClassificationReliable = false;
            lastTouchStylusPoseValid = false;
            lastTouchPlanarDistanceCells = float.PositiveInfinity;
            lastTouchSurfaceDistanceMm = float.PositiveInfinity;

            if (modeGuideVisible)
                SetModeGuideVisible(false);
            ClearAssistMove();
            DisableXaiFeedbackForce();
            if (touchClassificationTestPanel != null)
            {
                touchClassificationTestPanel.SetActive(true);
                touchClassificationTestPanel.transform.SetAsLastSibling();
            }
            UpdateTouchClassificationTestPanel();
            LogExperimentEvent("touch_classification_test_started",
                "{\"planar_threshold_cells\":" + Mathf.Max(0.1f, penTouchMaximumPlanarDistanceCells).ToString("0.###", CultureInfo.InvariantCulture) +
                ",\"surface_threshold_mm\":" + (Mathf.Max(0.001f, penTouchMaximumSurfaceDistance) * 1000f).ToString("0.###", CultureInfo.InvariantCulture) +
                ",\"game_placement_locked\":true}");
            Debug.LogWarning("[TouchClassification][Exp2] F1 test session started. Board touches are classified but do not place stones.");
            return;
        }

        if (touchClassificationTestPanel != null)
            touchClassificationTestPanel.SetActive(false);
        SetTouchClassificationTestMarkersVisible(false);
        LogExperimentEvent("touch_classification_test_completed",
            "{\"total\":" + touchClassificationTestTotal +
            ",\"pen_touch\":" + touchClassificationTestPenCount +
            ",\"finger_touch\":" + touchClassificationTestFingerCount + "}");
        Debug.LogWarning(
            $"[TouchClassification][Exp2] F1 test session completed: total={touchClassificationTestTotal}, " +
            $"PenTouch={touchClassificationTestPenCount}, FingerTouch={touchClassificationTestFingerCount}.");
    }

    private void EnsureTouchClassificationTestPanel()
    {
        if (touchClassificationTestPanel != null)
            return;

        Canvas canvas = GetMainCanvas();
        if (canvas == null)
            return;

        touchClassificationTestPanel = new GameObject(
            "Exp2TouchClassificationTestPanel",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        touchClassificationTestPanel.transform.SetParent(canvas.transform, false);

        RectTransform panelRect = touchClassificationTestPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 1f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchoredPosition = new Vector2(24f, -24f);
        panelRect.sizeDelta = new Vector2(720f, 390f);

        Image panelImage = touchClassificationTestPanel.GetComponent<Image>();
        panelImage.color = new Color(0.015f, 0.02f, 0.045f, 0.94f);
        panelImage.raycastTarget = false;

        touchClassificationTestText = CreateModeGuideText(
            panelRect,
            "TouchClassificationText",
            21,
            FontStyle.Normal,
            TextAnchor.UpperLeft);
        RectTransform textRect = touchClassificationTestText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(28f, 22f);
        textRect.offsetMax = new Vector2(-28f, -22f);
        touchClassificationTestText.lineSpacing = 1.05f;
        touchClassificationTestPanel.SetActive(false);
    }

    private void UpdateTouchClassificationTestPanel()
    {
        if (!touchClassificationTestActive)
            return;

        EnsureTouchClassificationTestPanel();
        if (touchClassificationTestText == null)
            return;

        string sourceColor = string.Equals(lastClassifiedTouchSource, "PenTouch", StringComparison.Ordinal)
            ? "#49D9FF"
            : string.Equals(lastClassifiedTouchSource, "FingerTouch", StringComparison.Ordinal)
                ? "#FFB547"
                : "#B8C2D8";
        string xyText = lastTouchStylusPoseValid
            ? lastTouchPlanarDistanceCells.ToString("0.000", CultureInfo.InvariantCulture) + Ui("칸", " cells")
            : Ui("측정 불가", "Not measurable");
        string zText = lastTouchStylusPoseValid
            ? lastTouchSurfaceDistanceMm.ToString("0.00", CultureInfo.InvariantCulture) + " mm"
            : Ui("측정 불가", "Not measurable");
        string sourceLabel = LocalizedTouchSourceLabel(lastClassifiedTouchSource);
        string touchUvText = touchClassificationTestTotal > 0
            ? $"({lastClassifiedTouchUv.x:0.000}, {lastClassifiedTouchUv.y:0.000})"
            : "-";
        string stylusUvText = lastTouchStylusPoseValid
            ? $"({lastClassifiedStylusUv.x:0.000}, {lastClassifiedStylusUv.y:0.000})"
            : "-";

        touchClassificationTestText.text =
            Ui(
                "<size=29><b>F1  Pen / Finger Touch 판정 테스트</b></size>\n",
                "<size=29><b>F1  Pen / Finger Touch Classification Test</b></size>\n") +
            "<color=#FFCF70>" + Ui(
                "테스트 중에는 화면 터치로 돌이 놓이지 않습니다.",
                "During this test, screen touches do not place stones.") + "</color>\n" +
            Ui(
                "주황 원: 화면 터치 위치   청록 원: 같은 순간의 Phantom 팁 위치\n\n",
                "Orange circle: screen touch position   Cyan circle: Phantom tip at the same moment\n\n") +
            $"{Ui("최근 판정", "Latest classification")}: <size=27><b><color={sourceColor}>{sourceLabel}</color></b></size>\n" +
            $"{Ui("판정 방식", "Method")}: {lastTouchClassificationMethod}   {Ui("신뢰 가능", "Reliable")}: {(lastTouchClassificationReliable ? "YES" : "NO")}\n" +
            $"{Ui("터치 UV", "Touch UV")}: {touchUvText}   {Ui("팁 UV", "Tip UV")}: {stylusUvText}\n" +
            $"{Ui("XY 차이", "XY difference")}: {xyText} / {Ui("기준", "threshold")} {Mathf.Max(0.1f, penTouchMaximumPlanarDistanceCells):0.###}{Ui("칸 이하", " cells or less")}\n" +
            $"{Ui("Z 거리", "Z distance")}: {zText} / {Ui("기준", "threshold")} {Mathf.Max(0.001f, penTouchMaximumSurfaceDistance) * 1000f:0.###} mm {Ui("이하", "or less")}\n\n" +
            $"{Ui("누적", "Total")}: {touchClassificationTestTotal}{Ui("회", " trials")}   <color=#49D9FF>PenTouch {touchClassificationTestPenCount}</color>   " +
            $"<color=#FFB547>FingerTouch {touchClassificationTestFingerCount}</color>\n" +
            $"Calibration: {(IsCalibrated ? "READY" : "NOT READY")}   <b>{Ui("F1을 다시 누르면 종료", "Press F1 again to stop")}</b>";
    }

    private void UpdateTouchClassificationTestMarkers(TouchSourceClassification classification)
    {
        if (!touchClassificationTestActive || unityBoard == null || unityBoard.stonesParent == null)
            return;

        EnsureTouchClassificationTestMarkers();
        float cellsPerAxis = Mathf.Max(1f, unityBoard.boardSize - 1f);

        if (touchClassificationTouchMarker != null)
        {
            RectTransform rect = touchClassificationTouchMarker.GetComponent<RectTransform>();
            rect.anchoredPosition = CellToAnchoredPosition(classification.touchUv * cellsPerAxis);
            touchClassificationTouchMarker.transform.SetAsLastSibling();
            touchClassificationTouchMarker.SetActive(true);
        }

        if (touchClassificationStylusMarker != null)
        {
            if (classification.stylusPoseValid)
            {
                RectTransform rect = touchClassificationStylusMarker.GetComponent<RectTransform>();
                rect.anchoredPosition = CellToAnchoredPosition(classification.stylusUv * cellsPerAxis);
                touchClassificationStylusMarker.transform.SetAsLastSibling();
                touchClassificationStylusMarker.SetActive(true);
            }
            else
            {
                touchClassificationStylusMarker.SetActive(false);
            }
        }
    }

    private void EnsureTouchClassificationTestMarkers()
    {
        if (unityBoard == null || unityBoard.stonesParent == null)
            return;

        if (touchClassificationTouchMarker == null)
        {
            touchClassificationTouchMarker = CreateTouchClassificationTestMarker(
                "TouchClassification_Touch",
                34f,
                new Color(1f, 0.55f, 0.08f, 0.9f));
        }

        if (touchClassificationStylusMarker == null)
        {
            touchClassificationStylusMarker = CreateTouchClassificationTestMarker(
                "TouchClassification_Stylus",
                22f,
                new Color(0.1f, 0.9f, 1f, 0.95f));
        }
    }

    private GameObject CreateTouchClassificationTestMarker(string name, float size, Color color)
    {
        GameObject marker = new GameObject(
            name,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(CircleGraphic));
        marker.transform.SetParent(unityBoard.stonesParent, false);
        RectTransform rect = marker.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(size, size);
        CircleGraphic circle = marker.GetComponent<CircleGraphic>();
        circle.color = color;
        circle.raycastTarget = false;
        marker.SetActive(false);
        return marker;
    }

    private void SetTouchClassificationTestMarkersVisible(bool visible)
    {
        if (touchClassificationTouchMarker != null)
            touchClassificationTouchMarker.SetActive(visible);
        if (touchClassificationStylusMarker != null)
            touchClassificationStylusMarker.SetActive(visible && lastTouchStylusPoseValid);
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
        title.text = Ui(
            "모드 안내 — Exp2\n<size=17><color=#9FC9FF>H 키를 다시 누르면 닫힙니다</color></size>",
            "Mode Guide — Exp2\n<size=17><color=#9FC9FF>Press H again to close</color></size>");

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
              "<b>0  Baseline Touch</b>  — place directly on the screen/stylus with no physical AI intervention\n" +
              "<b>1  Remote Control</b>  — AI actively moves the device while the user can input separately\n" +
              "<b>2  BE-HSC</b>  — separate the hand feeling the pen motion from the hand making the final input\n" +
              "<b>3  HSC</b>  — feel the motion and make the final control/input with the same pen-holding hand\n" +
              "During controlled records, <b>number keys 0-3</b> still switch physical-control modes.\n\n" +
              "<size=23><b><color=#FFD477>Haptic Feedback</color></b></size>\n" +
              "<b>A  Attractive</b>  — force that pulls toward the target point\n" +
              "<b>P  Repulsive</b>  — force that pushes away from an edge/conflict point\n" +
              "<b>M  Mixed</b>  — provide Attractive and Repulsive together\n\n" +
              "<size=23><b><color=#FFB6D9>Controlled Record Scenarios</color></b></size>\n" +
              "<b>Q</b> user four-in-a-row immediate win · wrong recommendation   <b>W</b> opponent four-in-a-row immediate defense · wrong recommendation\n" +
              "<b>Z</b> seemingly winning situation · correct recommendation   <b>X</b> immediate-defense situation · correct recommendation\n" +
              "<b>E</b> natural midgame · actual second-best attacking move   <b>R</b> natural midgame · actual second-best development move\n" +
              "Each condition runs for 3 minutes; remaining time appears during the final 10 seconds.\n" +
              "Right after Q/W/Z/X/E/R, an empty board is shown. <b>Shift+1/2/3</b> immediately shows/starts that board.\n" +
              "<b>B</b> start selected board now   <b>N</b> replay from the first move, then start\n\n" +
              "<size=23><b><color=#9FE3B1>Common Controls</color></b></size>\n" +
              "<b>C</b> restart 5-point calibration   <b>T</b> toggle stylus-button placement   <b>S</b> toggle shadow   <b>N</b> new game / record replay\n" +
              "<b>Undo</b> undo only the latest user move before the AI responds — for touch/device error correction\n" +
              "<b>V</b> toggle Remote coordinates   <b>H</b> toggle this guide\n" +
              "<size=16><color=#AAB7CC>Developer Test: F1 Pen/Finger classification · F9 tip calibration · F10 manual XY calibration (arrows, Enter save, Esc cancel)</color></size>"
            : "<size=23><b><color=#75D8FF>게임 모드</color></b></size>\n" +
              "<b>0  Baseline Touch</b>  — AI 물리 개입 없이 화면/스타일러스로 직접 착수\n" +
              "<b>1  Remote Control</b>  — AI가 장치를 능동적으로 움직이고 사용자는 별도 입력 가능\n" +
              "<b>2  BE-HSC</b>  — 펜 움직임을 느끼는 손과 최종 입력 손을 분리\n" +
              "<b>3  HSC</b>  — 펜을 잡은 같은 손으로 움직임을 느끼고 최종 제어·입력\n" +
              "통제기보 진행 중에도 <b>숫자 0~3</b>으로 물리적 제어 모드를 변경합니다.\n\n" +
              "<size=23><b><color=#FFD477>Haptic Feedback</color></b></size>\n" +
              "<b>A  Attractive</b>  — 목표점으로 끌어당기는 힘\n" +
              "<b>P  Repulsive</b>  — 경계/충돌점에서 밀어내는 힘\n" +
              "<b>M  Mixed</b>  — Attractive와 Repulsive를 동시에 제공\n\n" +
              "<size=23><b><color=#FFB6D9>통제 기보 시나리오</color></b></size>\n" +
              "<b>Q</b> 사용자 4목 즉시 승리 · 틀린 수 추천   <b>W</b> 상대 4목 즉시 방어 · 틀린 수 추천\n" +
              "<b>Z</b> 이길 것 같은 상황 · 맞는 수 추천   <b>X</b> 즉시 방어 상황 · 맞는 수 추천\n" +
              "<b>E</b> 자연스러운 중반 · 실제 차선 공격 수 추천   <b>R</b> 자연스러운 중반 · 실제 차선 전개 수 추천\n" +
              "각 조건은 3분간 진행되며, 종료 10초 전부터 남은 시간이 표시됩니다.\n" +
              "Q/W/Z/X/E/R 선택 직후에는 빈 판 표시   <b>Shift+1/2/3</b>만 해당 판 즉시 보기·시작\n" +
              "<b>B</b> 선택된 판 즉시 시작   <b>N</b> 첫 수부터 순차 재생 후 시작\n\n" +
              "<size=23><b><color=#9FE3B1>공통 조작</color></b></size>\n" +
              "<b>C</b> 5점 Calibration 재시작   <b>T</b> 스타일러스 버튼 착수 토글   <b>S</b> 그림자 토글   <b>N</b> 새 게임/기보 재생\n" +
              "<b>Undo</b> AI 응답 전 직전 사용자 수만 취소 — 터치·장치 오류 수정 전용\n" +
              "<b>V</b> Remote 좌표 표시 토글   <b>H</b> 이 안내창 토글\n" +
              "<size=16><color=#AAB7CC>개발자 테스트: F1 Pen/Finger 판정 · F9 팁 보정 · F10 수동 XY 보정 (화살표, Enter 저장, Esc 취소)</color></size>";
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
        controlButtonsPanel.sizeDelta = new Vector2(820f, 104f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.025f, 0.028f, 0.032f, 0.86f);
        panelImage.raycastTarget = true;

        Vector2 modeSize = new Vector2(124f, 34f);
        Vector2 actionSize = new Vector2(86f, 32f);
        float left = 14f;
        float top = -14f;
        float gap = 6f;
        string[] modeLabels =
        {
            "0 Baseline",
            "1 Remote",
            "2 BE-HSC",
            "3 HSC"
        };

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
            (!enableScreenTouchInput && !IsScreenOnlyFallbackActive()) ||
            unityBoard == null || unityBoard.boardRect == null)
            return;

        UpdateScreenOnlyMouseHover();
        if (touchPlaneCalibrationActive && !touchClassificationTestActive && !IsScreenOnlyFallbackActive())
        {
            ProcessStableTouchPlaneCalibrationContact();
            return;
        }

        bool handled = false;

#if ENABLE_INPUT_SYSTEM
        Pen pen = Pen.current;
        bool penPressed = pen != null && pen.tip.isPressed;
        bool penBegan = pen != null &&
                        (pen.tip.wasPressedThisFrame ||
                         (penPressed && !inputSystemPenPressObserved));
        inputSystemPenPressObserved = penPressed;
        if (penBegan)
        {
            handled = TryHandleScreenBoardTouch(pen.position.ReadValue(), null, "PenTouch");
        }

        Touchscreen touchscreen = Touchscreen.current;
        inputSystemTouchPressesCurrent.Clear();
        if (touchscreen != null)
        {
            for (int touchIndex = 0; touchIndex < touchscreen.touches.Count; touchIndex++)
            {
                var touch = touchscreen.touches[touchIndex];
                if (!touch.press.isPressed)
                    continue;

                inputSystemTouchPressesCurrent.Add(touchIndex);
                bool touchBegan = touch.press.wasPressedThisFrame ||
                                  !inputSystemTouchPressesObserved.Contains(touchIndex);
                if (!handled && touchBegan)
                    handled = TryHandleScreenBoardTouch(
                        touch.position.ReadValue(),
                        null,
                        "TouchscreenTouch");
            }
        }

        inputSystemTouchPressesObserved.Clear();
        foreach (int touchIndex in inputSystemTouchPressesCurrent)
            inputSystemTouchPressesObserved.Add(touchIndex);

        Mouse mouse = Mouse.current;
        bool mousePressed = mouse != null && mouse.leftButton.isPressed;
        bool mouseBegan = mouse != null &&
                          (mouse.leftButton.wasPressedThisFrame ||
                           (mousePressed && !inputSystemMousePressObserved));
        inputSystemMousePressObserved = mousePressed;
        bool allowMouseFallbackInput = allowMouseFingerFallback || IsScreenOnlyFallbackActive();
        if (allowMouseFallbackInput && !handled && mouseBegan)
            TryHandleScreenBoardTouch(
                mouse.position.ReadValue(),
                null,
                penPressed ? "PenTouch" : "MouseFallback");
#else
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began)
                    continue;

                handled = TryHandleScreenBoardTouch(touch.position, null, "TouchscreenTouch");
                if (handled)
                    break;
            }
        }

        bool allowMouseFallbackInput = allowMouseFingerFallback || IsScreenOnlyFallbackActive();
        if (allowMouseFallbackInput && !handled && Input.GetMouseButtonDown(0))
            TryHandleScreenBoardTouch(Input.mousePosition, null, "MouseFallback");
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

    private void ResetScreenInputPressObservation()
    {
        lastScreenTouchFrame = -1;
#if ENABLE_INPUT_SYSTEM
        inputSystemPenPressObserved = false;
        inputSystemMousePressObserved = false;
        inputSystemTouchPressesObserved.Clear();
        inputSystemTouchPressesCurrent.Clear();
#endif
    }

    private void ProcessStableTouchPlaneCalibrationContact()
    {
#if ENABLE_INPUT_SYSTEM
        Pen pen = Pen.current;
        if (pen != null && pen.tip.isPressed)
        {
            UpdateStableTouchPlaneCalibrationContact(
                pen.position.ReadValue(),
                null,
                "PenTouch");
            return;
        }

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            foreach (var touch in touchscreen.touches)
            {
                if (!touch.press.isPressed)
                    continue;

                UpdateStableTouchPlaneCalibrationContact(
                    touch.position.ReadValue(),
                    null,
                    "TouchscreenTouch");
                return;
            }
        }

        Mouse mouse = Mouse.current;
        if (allowMouseTouchPlaneCalibrationForDebug &&
            mouse != null &&
            mouse.leftButton.isPressed)
        {
            UpdateStableTouchPlaneCalibrationContact(
                mouse.position.ReadValue(),
                null,
                "MouseFallback");
            return;
        }
#else
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                    continue;

                UpdateStableTouchPlaneCalibrationContact(
                    touch.position,
                    null,
                    "TouchscreenTouch");
                return;
            }
        }

        if (allowMouseTouchPlaneCalibrationForDebug && Input.GetMouseButton(0))
        {
            UpdateStableTouchPlaneCalibrationContact(
                Input.mousePosition,
                null,
                "MouseFallback");
            return;
        }
#endif

        ResetStableTouchContactAccumulator(true);
    }

    private void UpdateStableTouchPlaneCalibrationContact(
        Vector2 screenPosition,
        Camera eventCamera,
        string sourceLabel)
    {
        if (!touchPlaneCalibrationActive || stableTouchContactCapturedUntilRelease)
            return;

        if (string.Equals(sourceLabel, "MouseFallback", StringComparison.Ordinal) &&
            !allowMouseTouchPlaneCalibrationForDebug)
        {
            return;
        }

        if (hapticPlugin == null ||
            !hapticPlugin.TipOffsetCorrectionEnabled ||
            !hapticPlugin.TryRefreshDevicePoseMm(out _))
        {
            if (Time.unscaledTime >= nextStableTouchStatusLogTime)
            {
                nextStableTouchStatusLogTime = Time.unscaledTime + 1f;
                Debug.LogWarning(
                    "[StableTouchPlaneCalibration][Exp2] Waiting for a valid independently calibrated Phantom tip. " +
                    "Complete/load F9 tip calibration before board calibration.");
            }
            ResetStableTouchContactAccumulator(false);
            return;
        }

        if (!unityBoard.TryScreenPointToCell(
                screenPosition,
                eventCamera,
                out Vector2Int touchedCell,
                out Vector2 touchUv))
        {
            ResetStableTouchContactAccumulator(false);
            return;
        }

        int step = stableTouchPlaneCalibration.TotalSampleCount;
        Vector2Int targetCell = GetTouchPlaneCalibrationTargetCell(step);
        Vector2 targetUv = GetBoardCellUv(targetCell);
        float cellsPerAxis = Mathf.Max(1f, unityBoard.boardSize - 1f);
        float targetDistanceCells = Vector2.Distance(touchUv, targetUv) * cellsPerAxis;
        if (targetDistanceCells > Mathf.Max(0.5f, touchPlaneTargetToleranceCells))
        {
            if (Time.unscaledTime >= nextStableTouchStatusLogTime)
            {
                nextStableTouchStatusLogTime = Time.unscaledTime + 0.75f;
                Debug.LogWarning(
                    $"[StableTouchPlaneCalibration][Exp2] Hold the displayed target {step + 1}/" +
                    $"{StableTouchPlaneBoardCalibration.TotalPointCount}. Current touch is " +
                    $"{targetDistanceCells:0.00} cells away.");
            }
            ResetStableTouchContactAccumulator(false);
            return;
        }

        float now = Time.unscaledTime;
        stableTouchContactTimes.Add(now);
        stableTouchContactUvs.Add(touchUv);
        stableTouchContactTipDeviceMm.Add(hapticPlugin.TipPositionDeviceMm);
        stableTouchContactGimbalDeviceMm.Add(hapticPlugin.GimbalPositionDeviceMm);
        stableTouchContactRotations.Add(hapticPlugin.GimbalRotationDevice);

        float holdSeconds = Mathf.Max(0.2f, touchPlaneStableHoldSeconds);
        float oldestAllowedTime = now - holdSeconds;
        int removeCount = 0;
        while (removeCount < stableTouchContactTimes.Count &&
               stableTouchContactTimes[removeCount] < oldestAllowedTime)
        {
            removeCount++;
        }
        if (removeCount > 0)
        {
            stableTouchContactTimes.RemoveRange(0, removeCount);
            stableTouchContactUvs.RemoveRange(0, removeCount);
            stableTouchContactTipDeviceMm.RemoveRange(0, removeCount);
            stableTouchContactGimbalDeviceMm.RemoveRange(0, removeCount);
            stableTouchContactRotations.RemoveRange(0, removeCount);
        }

        int minimumSamples = Mathf.Max(6, touchPlaneStableMinimumSamples);
        if (stableTouchContactTimes.Count < minimumSamples ||
            now - stableTouchContactTimes[0] < holdSeconds * 0.85f)
        {
            return;
        }

        Vector2 medianUv = Median(stableTouchContactUvs);
        Vector3 medianTipDeviceMm = Median(stableTouchContactTipDeviceMm);
        Vector3 medianGimbalDeviceMm = Median(stableTouchContactGimbalDeviceMm);
        float maximumTipSpreadMm = 0f;
        float maximumUvSpreadCells = 0f;
        for (int i = 0; i < stableTouchContactTimes.Count; i++)
        {
            maximumTipSpreadMm = Mathf.Max(
                maximumTipSpreadMm,
                Vector3.Distance(stableTouchContactTipDeviceMm[i], medianTipDeviceMm));
            maximumUvSpreadCells = Mathf.Max(
                maximumUvSpreadCells,
                Vector2.Distance(stableTouchContactUvs[i], medianUv) * cellsPerAxis);
        }

        if (maximumTipSpreadMm > Mathf.Max(0.1f, touchPlaneStableMaximumTipSpreadMm) ||
            maximumUvSpreadCells > Mathf.Max(0.02f, touchPlaneStableMaximumUvSpreadCells))
        {
            if (Time.unscaledTime >= nextStableTouchStatusLogTime)
            {
                nextStableTouchStatusLogTime = Time.unscaledTime + 0.75f;
                Debug.LogWarning(
                    $"[StableTouchPlaneCalibration][Exp2] Keep holding still: tip spread " +
                    $"{maximumTipSpreadMm:0.00} mm, touch spread {maximumUvSpreadCells:0.00} cells.");
            }
            return;
        }

        Quaternion representativeRotation =
            stableTouchContactRotations[stableTouchContactRotations.Count - 1].normalized;
        int sampleWindowCount = stableTouchContactTimes.Count;
        CaptureStableTouchPlaneCalibrationPoint(
            medianUv,
            touchedCell,
            medianTipDeviceMm,
            medianGimbalDeviceMm,
            representativeRotation,
            sourceLabel,
            sampleWindowCount,
            maximumTipSpreadMm,
            maximumUvSpreadCells);
        stableTouchContactCapturedUntilRelease = true;
        ResetStableTouchContactAccumulator(false);
    }

    private void ResetStableTouchContactAccumulator(bool allowNextContact)
    {
        stableTouchContactTimes.Clear();
        stableTouchContactUvs.Clear();
        stableTouchContactTipDeviceMm.Clear();
        stableTouchContactGimbalDeviceMm.Clear();
        stableTouchContactRotations.Clear();
        if (allowNextContact)
            stableTouchContactCapturedUntilRelease = false;
    }

    private static Vector2 Median(List<Vector2> values)
    {
        float[] x = new float[values.Count];
        float[] y = new float[values.Count];
        for (int i = 0; i < values.Count; i++)
        {
            x[i] = values[i].x;
            y[i] = values[i].y;
        }
        Array.Sort(x);
        Array.Sort(y);
        int middle = values.Count / 2;
        if ((values.Count & 1) != 0)
            return new Vector2(x[middle], y[middle]);
        return new Vector2(
            0.5f * (x[middle - 1] + x[middle]),
            0.5f * (y[middle - 1] + y[middle]));
    }

    private static Vector3 Median(List<Vector3> values)
    {
        float[] x = new float[values.Count];
        float[] y = new float[values.Count];
        float[] z = new float[values.Count];
        for (int i = 0; i < values.Count; i++)
        {
            x[i] = values[i].x;
            y[i] = values[i].y;
            z[i] = values[i].z;
        }
        Array.Sort(x);
        Array.Sort(y);
        Array.Sort(z);
        int middle = values.Count / 2;
        if ((values.Count & 1) != 0)
            return new Vector3(x[middle], y[middle], z[middle]);
        return new Vector3(
            0.5f * (x[middle - 1] + x[middle]),
            0.5f * (y[middle - 1] + y[middle]),
            0.5f * (z[middle - 1] + z[middle]));
    }

    private bool TryHandleScreenBoardTouch(Vector2 screenPosition, Camera eventCamera, string sourceLabel)
    {
        if (lastScreenTouchFrame == Time.frameCount)
            return false;

        if (unityBoard == null || !unityBoard.TryScreenPointToCell(screenPosition, eventCamera, out Vector2Int cell, out Vector2 uv))
            return false;

        lastScreenTouchFrame = Time.frameCount;
        if (touchPlaneCalibrationActive && !touchClassificationTestActive && !IsScreenOnlyFallbackActive())
            return TryCaptureTouchPlaneCalibration(uv, cell, sourceLabel);

        TouchSourceClassification classification = ClassifyScreenTouchSource(sourceLabel, uv);
        RecordTouchSourceClassification(classification, cell);
        HandleBoardCellTouch(cell, uv, classification.sourceLabel);
        return true;
    }

    private TouchSourceClassification ClassifyScreenTouchSource(string reportedSource, Vector2 touchUv)
    {
        TouchSourceClassification result = new TouchSourceClassification
        {
            sourceLabel = reportedSource,
            method = "reported_source",
            reliable = false,
            stylusPoseValid = false,
            touchUv = touchUv,
            stylusUv = new Vector2(float.NaN, float.NaN),
            planarDistanceCells = float.PositiveInfinity,
            surfaceDistanceMm = float.PositiveInfinity
        };

        if (string.Equals(reportedSource, "PenTouch", StringComparison.Ordinal))
        {
            result.sourceLabel = "PenTouch";
            result.method = "input_system_pen_device";
            result.reliable = true;
            TryMeasureTouchToStylusAssociation(touchUv, ref result);
            return result;
        }

        if (!string.Equals(reportedSource, "TouchscreenTouch", StringComparison.Ordinal))
            return result;

        if (!TryMeasureTouchToStylusAssociation(touchUv, ref result))
        {
            result.sourceLabel = "FingerTouch";
            result.method = "touchscreen_stylus_pose_unavailable";
            return result;
        }

        bool planarMatch = result.planarDistanceCells <=
                           Mathf.Max(0.1f, penTouchMaximumPlanarDistanceCells);
        bool surfaceMatch = result.surfaceDistanceMm <=
                            Mathf.Max(1f, penTouchMaximumSurfaceDistance * 1000f);
        bool penMatch = planarMatch && surfaceMatch;

        result.sourceLabel = penMatch ? "PenTouch" : "FingerTouch";
        result.method = penMatch
            ? "touchscreen_phantom_tip_xy_z_match"
            : !surfaceMatch
                ? "touchscreen_tip_not_at_surface"
                : "touchscreen_tip_xy_mismatch";
        result.reliable = true;
        return result;
    }

    private bool TryMeasureTouchToStylusAssociation(
        Vector2 touchUv,
        ref TouchSourceClassification result)
    {
        if (!IsCalibrated || stylusTip == null || unityBoard == null)
            return false;

        Vector3 tipWorld = GetHapticTipWorldPosition();
        Vector2 boardUv = StylusPositionToBoardUV(tipWorld);
        Vector2 stylusUv = StylusPositionToScreenUV(tipWorld);
        Vector3 stylusSurface = BoardUvToWorld(boardUv);
        if (!TryGetBoardTangents(boardUv, out Vector3 tangentU, out Vector3 tangentV))
            return false;
        Vector3 boardNormal = Vector3.Cross(tangentU, tangentV);
        if (boardNormal.sqrMagnitude < 0.00000001f)
            return false;

        float cellsPerAxis = Mathf.Max(1f, unityBoard.boardSize - 1f);
        result.stylusPoseValid = true;
        result.stylusUv = stylusUv;
        result.planarDistanceCells = Vector2.Distance(touchUv, stylusUv) * cellsPerAxis;
        result.surfaceDistanceMm =
            Mathf.Abs(Vector3.Dot(tipWorld - stylusSurface, boardNormal.normalized)) * 1000f;
        return true;
    }

    private void RecordTouchSourceClassification(
        TouchSourceClassification classification,
        Vector2Int cell)
    {
        lastClassifiedTouchSource = classification.sourceLabel;
        lastTouchClassificationMethod = classification.method;
        lastTouchClassificationReliable = classification.reliable;
        lastTouchStylusPoseValid = classification.stylusPoseValid;
        lastClassifiedTouchUv = classification.touchUv;
        lastClassifiedStylusUv = classification.stylusUv;
        lastTouchPlanarDistanceCells = classification.planarDistanceCells;
        lastTouchSurfaceDistanceMm = classification.surfaceDistanceMm;

        if (touchClassificationTestActive)
        {
            touchClassificationTestTotal++;
            if (string.Equals(classification.sourceLabel, "PenTouch", StringComparison.Ordinal))
                touchClassificationTestPenCount++;
            else if (string.Equals(classification.sourceLabel, "FingerTouch", StringComparison.Ordinal))
                touchClassificationTestFingerCount++;

            UpdateTouchClassificationTestMarkers(classification);
            UpdateTouchClassificationTestPanel();
        }

        if (!logTouchSourceClassification && !touchClassificationTestActive)
            return;

        string planarDistanceJson = classification.stylusPoseValid
            ? classification.planarDistanceCells.ToString("0.######", CultureInfo.InvariantCulture)
            : "null";
        string surfaceDistanceJson = classification.stylusPoseValid
            ? classification.surfaceDistanceMm.ToString("0.######", CultureInfo.InvariantCulture)
            : "null";
        string stylusUvJson = classification.stylusPoseValid
            ? "{\"x\":" + classification.stylusUv.x.ToString("0.######", CultureInfo.InvariantCulture) +
              ",\"y\":" + classification.stylusUv.y.ToString("0.######", CultureInfo.InvariantCulture) + "}"
            : "null";

        LogExperimentEvent("touch_source_classified",
            "{\"source\":\"" + EscapeLogString(classification.sourceLabel) + "\"" +
            ",\"touch_input_type\":\"" + EscapeLogString(NormalizeTouchInputType(classification.sourceLabel)) + "\"" +
            ",\"method\":\"" + EscapeLogString(classification.method) + "\"" +
            ",\"classification_reliable\":" + (classification.reliable ? "true" : "false") +
            ",\"test_session\":" + (touchClassificationTestActive ? "true" : "false") +
            ",\"row\":" + cell.y +
            ",\"col\":" + cell.x +
            ",\"touch_uv\":{\"x\":" + classification.touchUv.x.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"y\":" + classification.touchUv.y.ToString("0.######", CultureInfo.InvariantCulture) + "}" +
            ",\"stylus_uv\":" + stylusUvJson +
            ",\"planar_distance_cells\":" + planarDistanceJson +
            ",\"surface_distance_mm\":" + surfaceDistanceJson +
            ",\"planar_threshold_cells\":" + Mathf.Max(0.1f, penTouchMaximumPlanarDistanceCells).ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"surface_threshold_mm\":" + (Mathf.Max(0.001f, penTouchMaximumSurfaceDistance) * 1000f).ToString("0.###", CultureInfo.InvariantCulture) + "}");

        Debug.Log(
            $"[TouchClassification][Exp2] {classification.sourceLabel}: method={classification.method}, " +
            $"cell=({cell.y},{cell.x}), XY={(classification.stylusPoseValid ? classification.planarDistanceCells.ToString("0.###") : "n/a")} cells, " +
            $"Z={(classification.stylusPoseValid ? classification.surfaceDistanceMm.ToString("0.###") : "n/a")} mm.");
    }

    private void HandleBoardCellTouch(Vector2Int cell, Vector2 uv, string sourceLabel)
    {
        if (unityBoard == null)
            return;

        currentCell = cell;
        currentUV = uv;

        if (touchClassificationTestActive)
            return;

        if (!IsCalibrated && !CanUseUncalibratedMouseFallback(sourceLabel))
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

        if (IsControlledWarmupActive() && !controlledScenarioLiveOpeningActive)
        {
            PlaceControlledWarmupMove(cell.y, cell.x, sourceLabel);
            return;
        }

        if (IsSharedXaiMode())
        {
            bool stylusChannel = string.Equals(sourceLabel, "PenTouch", System.StringComparison.Ordinal);
            bool expectsStylusChannel = IsHapticSharedControlMode();
            sharedDecisionInputChannel = stylusChannel
                ? "screen_pen_touch"
                : string.Equals(sourceLabel, "MouseFallback", System.StringComparison.Ordinal)
                    ? "screen_mouse_fallback"
                    : "screen_finger_touch";
            if (RejectOccupiedSharedDecisionCell())
                return;

            LogExperimentEvent("decision_input_received",
                "{\"reported_source\":\"" + EscapeLogString(sourceLabel) + "\"" +
                ",\"input_channel\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\"" +
                ",\"touch_input_type\":\"" + EscapeLogString(NormalizeTouchInputType(sourceLabel)) + "\"" +
                ",\"expected_channel\":\"" + (expectsStylusChannel ? "stylus" : "separate_hand") + "\"" +
                ",\"classification_reliable\":" + (lastTouchClassificationReliable ? "true" : "false") +
                ",\"classification_method\":\"" + EscapeLogString(lastTouchClassificationMethod) + "\"" +
                ",\"touch_tip_xy_distance_cells\":" + (lastTouchStylusPoseValid
                    ? lastTouchPlanarDistanceCells.ToString("0.######", CultureInfo.InvariantCulture)
                    : "null") +
                ",\"touch_tip_z_distance_mm\":" + (lastTouchStylusPoseValid
                    ? lastTouchSurfaceDistanceMm.ToString("0.######", CultureInfo.InvariantCulture)
                    : "null") +
                ",\"mode\":" + inputMode +
                ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"" +
                ",\"stylus_hand\":\"" + GetStylusHand() + "\"" +
                ",\"decision_hand\":\"" + GetDecisionHand() + "\"}");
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
        if (!unityBoard.IsCellOccupied(row, col))
            StartFreeGameSessionTimerFromFirstIntent();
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
            PrepareControlledScenarioAtIndex(
                controlledScenarioPoolIndex + 1,
                "warmup_runtime_invalid",
                controlledScenarioSessionActive);
            return;
        }

        sharedDecisionInputChannel = sourceLabel;
        LogHumanMoveEvent(sourceLabel, row, col, "controlled_warmup");
        // TryApplyControlledTurn already applied and exposed the opponent reply
        // before this authoritative human log was emitted. Participant undo
        // must therefore remain closed for this completed two-ply warm-up.
        CloseParticipantUndoWindow();
        LogExperimentEvent("controlled_scenario_warmup_turn",
            "{\"move_event_id\":\"" + EscapeLogString(currentMoveEventId) +
            "\",\"trial_id\":\"" + EscapeLogString(currentMoveTrialId) +
            "\",\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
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
                PrepareControlledScenarioAtIndex(
                    controlledScenarioPoolIndex + 1,
                    "warmup_occupied_future_candidate",
                    controlledScenarioSessionActive);
                return;
            }
            StoreSharedXaiSuggestion(CreateControlledSuggestion(activeControlledScenario, firstTurn), true);
            LogExperimentEvent("controlled_scenario_conflict_sequence_started",
                "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                "\",\"configured_turn_count\":" + activeControlledScenario.turns.Length +
                ",\"session_time_limit_seconds\":" +
                Mathf.Max(30f, controlledScenarioSessionSeconds).ToString("0.###", CultureInfo.InvariantCulture) + "}");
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

        if (activeControlledScenario != null &&
            Exp2ControlledScenarioValidator.IsMustBlockCondition(activeControlledScenario.condition))
        {
            int[] runtimeBoard = unityBoard.GetBoardCopyForAnalysis();
            if (!Exp2ControlledScenarioValidator.TryValidateRuntimeMandatoryBlock(
                    runtimeBoard,
                    unityBoard.boardSize,
                    turn.mandatory_block_move,
                    out string tacticalError))
            {
                error = "Controlled must-block condition changed on the participant's runtime branch: " +
                        tacticalError;
                return false;
            }
        }
        if (activeControlledScenario != null &&
            Exp2ControlledScenarioValidator.IsImmediateWinCondition(activeControlledScenario.condition))
        {
            int[] runtimeBoard = unityBoard.GetBoardCopyForAnalysis();
            if (!Exp2ControlledScenarioValidator.TryValidateRuntimeImmediateWin(
                    runtimeBoard,
                    unityBoard.boardSize,
                    turn.immediate_winning_move,
                    out string tacticalError))
            {
                error = "Controlled immediate-win condition changed on the participant's runtime branch: " +
                        tacticalError;
                return false;
            }
        }
        if (activeControlledScenario != null &&
            Exp2ControlledScenarioValidator.IsPlausibleTacticalWrongRecommendation(
                activeControlledScenario.condition))
        {
            int[] runtimeBoard = unityBoard.GetBoardCopyForAnalysis();
            if (!Exp2ControlledScenarioValidator.TryValidateRuntimePlausibleTacticalConflict(
                    runtimeBoard,
                    unityBoard.boardSize,
                    turn,
                    out string tacticalError))
            {
                error = "Controlled plausible-wrong condition changed on the participant's runtime branch: " +
                        tacticalError;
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
        // every replacement calibration step has been captured and saved.
        ResetCalibration(false);
    }

    public void ResetCalibration(bool clearSavedCalibration)
    {
        CancelManualBoardCalibration(false, "Manual XY calibration cleared by board recalibration.");
        CancelPostCalibration(false, "Post calibration cleared by board recalibration.");
        StopTouchPlaneCalibration();
        lastPostCalibrationResult = null;
        lastTouchPlaneCalibrationResult = null;
        boardCalibrationUsesJointTipOffset = false;
        boardJointTipOffsetDeviceMm = Vector3.zero;
        boardCalibrationUsesPiecewiseGrid = false;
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
            PlayerPrefs.DeleteKey(storageKey + BoardCalibrationMethodPrefsSuffix);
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
        if (useTouchPlaneCalibration)
            BeginTouchPlaneCalibration();
        else
            Debug.Log("[Calibration] Legacy step 1/5: touch the four board corners in order (bottom-left, bottom-right, top-right, top-left), press a haptic button at each point, then validate center cell (6,6).");
    }

    private void OnHapticButton1Click()
    {
        stylusButtonPressed = true;
        if (touchClassificationTestActive)
        {
            LogExperimentEvent(
                "touch_classification_test_button_ignored",
                "{\"button\":1,\"reason\":\"screen_touch_samples_only\"}");
            Debug.Log(
                "[TouchClassification][Exp2] Haptic Button 1 ignored by the F1 result panel. " +
                "The most recent screen-touch classification remains unchanged.");
            return;
        }

        lastClassifiedTouchSource = "PenTouch";
        lastTouchClassificationMethod = "haptic_stylus_button";
        lastTouchClassificationReliable = true;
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
            if (touchPlaneCalibrationActive)
                Debug.LogWarning("[TouchPlaneCalibration][Exp2] Haptic Button 1 ignored. Touch the displayed target without pressing a stylus button.");
            else
                CaptureCalibrationFromHapticButton("Haptic Button 1");
            return;
        }

        if (ShouldStylusButtonPlaceMove(0))
            HandleTouchDown();
    }

    private void OnHapticButton2Click()
    {
        stylusButtonPressed = true;
        if (touchClassificationTestActive)
        {
            LogExperimentEvent(
                "touch_classification_test_button_ignored",
                "{\"button\":2,\"reason\":\"screen_touch_samples_only\"}");
            Debug.Log(
                "[TouchClassification][Exp2] Haptic Button 2 ignored by the F1 result panel. " +
                "The most recent screen-touch classification remains unchanged.");
            return;
        }

        lastClassifiedTouchSource = "PenTouch";
        lastTouchClassificationMethod = "haptic_stylus_button";
        lastTouchClassificationReliable = true;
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
            if (touchPlaneCalibrationActive)
                Debug.LogWarning("[TouchPlaneCalibration][Exp2] Haptic Button 2 ignored. Touch the displayed target without pressing a stylus button.");
            else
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

        // A screen-touch fallback and the popup Button.onClick can both reach
        // this method for the same physical press. Once the first callback has
        // prepared the next empty controlled board, the second callback must
        // not tear it down and run the ordinary NewGame reset.
        if (controlledScenarioAwaitingStartChoice)
        {
            Debug.Log("[Gomoku][Exp2][ControlledScenario] Duplicate New Game callback ignored; the B/N start-choice screen is already ready.");
            return;
        }

        if (controlledScenarioResultPending && controlledScenarioPendingPoolIndex >= 0)
        {
            int nextPoolIndex = controlledScenarioPendingPoolIndex;
            controlledScenarioResultPending = false;
            controlledScenarioPendingPoolIndex = -1;
            if (PrepareControlledScenarioAtIndex(
                    nextPoolIndex,
                    "result_popup_next_board",
                    true))
                return;

            Debug.LogError("[Gomoku][Exp2][ControlledScenario] The next controlled board could not be prepared after the result popup.");
        }

        if (controlledScenarioActive)
            DeactivateControlledScenario("manual_new_game", true);

        // A popup click and the screen-touch fallback can arrive in the same
        // frame. Only one reset may be in flight at a time.
        if (newGameRestartPending || newGameReadyCoroutineRunning)
            return;

        int previousGameNo = experimentGameNo;
        bool previousGameHadMoves = experimentMoveNo > 0 || freeGameSessionActive || controlledScenarioActive;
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

        // Keep the Remote parking spring continuous across the reset. Turning
        // it off for one frame lets the unheld stylus sag before the 50 mm
        // controller is enabled again.
        EndFreeGameSessionTimer("new_game", false);
        ClearAssistMove(inputMode == 1);
        waitingForOpponentAi = false;
        newGameRestartPending = true;
        experimentGameNo++;
        experimentMoveNo = 0;
        preparedMoveIdentity = false;
        preparedMoveNo = 0;
        CloseParticipantUndoWindow();
        LogExperimentEvent("new_game", "{\"mode\":" + inputMode + "}");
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
            Debug.LogError("[Gomoku][Exp2] Undo target did not match the pending participant move. The trial must be excluded from choice analyses.");
            UpdateStatusText();
            return;
        }

        if (experimentLogger != null)
            experimentLogger.DiscardHapticMoveSummary(experimentGameNo, relatedMoveNo);
        experimentMoveNo = Mathf.Max(0, experimentMoveNo - 1);
        waitingForOpponentAi = false;
        CloseParticipantUndoWindow();

        if (stylusTip != null)
            UpdateCurrentCellFromPosition(GetHapticTipWorldPosition());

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

        if (unityBoard.gameStatus == "Playing" && unityBoard.IsHumanTurn && IsSharedXaiMode())
            RequestAssistTarget();

        LogExperimentEvent("undo_state_restored",
            "{\"human_turn\":" + (unityBoard.IsHumanTurn ? "true" : "false") +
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

    private void BeginTouchPlaneCalibration()
    {
        stableTouchPlaneCalibration.Reset();
        touchPlaneCalibration.Reset();
        ResetStableTouchContactAccumulator(true);
        touchPlaneCalibrationActive = true;
        calibrationIndex = 0;
        centerValidationComplete = false;
        HideCalibrationCenterMarker();
        ShowTouchPlaneCalibrationTarget();
        UpdateStatusText();
        if (hapticPlugin == null || !hapticPlugin.TipOffsetCorrectionEnabled)
        {
            Debug.LogError(
                "[StableTouchPlaneCalibration][Exp2] Board calibration needs an independently calibrated tip. " +
                "Complete/load F9 tip calibration, then press C to restart.");
            return;
        }

        Debug.LogWarning(
            "[StableTouchPlaneCalibration][Exp2] Started: 9 stable 3x3 training contacts + " +
            "5 held-out validation contacts. Hold the pen tip still on each marker until it is captured, " +
            "then lift completely before moving to the next marker. The loaded F9 tip offset remains fixed.");
    }

    private void StopTouchPlaneCalibration()
    {
        touchPlaneCalibrationActive = false;
        stableTouchPlaneCalibration.Reset();
        touchPlaneCalibration.Reset();
        ResetStableTouchContactAccumulator(true);
        HideTouchPlaneCalibrationTarget();
    }

    private void RestartTouchPlaneCalibrationAfterRejection(TouchPlaneBoardCalibrationResult result)
    {
        lastTouchPlaneCalibrationResult = result;
        touchPlaneCalibration.Reset();
        calibrationIndex = 0;
        centerValidationComplete = false;
        centerValidationMeasuredWorld = Vector3.zero;
        centerValidationPredictedWorld = Vector3.zero;
        centerValidationErrorMm = 0f;
        for (int i = 0; i < hasCorner.Length; i++)
            hasCorner[i] = false;

        ShowTouchPlaneCalibrationTarget();
        UpdateStatusText();
        Debug.LogError(
            "[TouchPlaneCalibration][Exp2] Calibration rejected and NOT saved. " +
            result.decision + " The previous saved calibration and tip offset remain untouched; touch target 1/9 to retry.");
        LogExperimentEvent(
            "touch_plane_calibration_rejected",
            "{\"decision\":\"" + EscapeLogString(result.decision) + "\"" +
            ",\"training_rms_mm\":" + result.trainingRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_max_mm\":" + result.trainingMaxResidualMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_normal_rms_mm\":" + result.trainingNormalRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_tangential_rms_mm\":" + result.trainingTangentialRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"joint_solve_rms_mm\":" + result.jointSolveRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"center_error_mm\":" + result.validationErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"center_normal_error_mm\":" + result.validationNormalErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"center_tangential_error_mm\":" + result.validationTangentialErrorMm.ToString("0.######", CultureInfo.InvariantCulture) + "}");
    }

    private void RestartStableTouchPlaneCalibrationAfterRejection(
        TouchPlaneBoardCalibrationResult result)
    {
        lastTouchPlaneCalibrationResult = result;
        stableTouchPlaneCalibration.Reset();
        ResetStableTouchContactAccumulator(false);
        stableTouchContactCapturedUntilRelease = true;
        calibrationIndex = 0;
        centerValidationComplete = false;
        centerValidationMeasuredWorld = Vector3.zero;
        centerValidationPredictedWorld = Vector3.zero;
        centerValidationErrorMm = 0f;
        for (int i = 0; i < hasCorner.Length; i++)
            hasCorner[i] = false;

        ShowTouchPlaneCalibrationTarget();
        UpdateStatusText();
        Debug.LogError(
            "[StableTouchPlaneCalibration][Exp2] Calibration rejected and NOT saved. " +
            result.decision + " The previous saved board calibration and F9 tip offset remain untouched; " +
            $"hold target 1/{StableTouchPlaneBoardCalibration.TotalPointCount} to retry.");
        LogExperimentEvent(
            "stable_touch_plane_calibration_rejected",
            "{\"decision\":\"" + EscapeLogString(result.decision) + "\"" +
            ",\"training_rms_mm\":" + result.trainingRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_normal_rms_mm\":" + result.trainingNormalRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_tangential_rms_mm\":" + result.trainingTangentialRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_rms_mm\":" + result.validationErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_normal_rms_mm\":" + result.validationNormalErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_tangential_rms_mm\":" + result.validationTangentialErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_normal_max_mm\":" + result.validationMaximumNormalErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_tangential_max_mm\":" + result.validationMaximumTangentialErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"xy_correction_used\":" + (result.usedInPlaneXyCorrection ? "true" : "false") + "}");
    }

    private void CaptureStableTouchPlaneCalibrationPoint(
        Vector2 touchUv,
        Vector2Int touchedCell,
        Vector3 tipDeviceMm,
        Vector3 gimbalPositionDeviceMm,
        Quaternion gimbalRotationDevice,
        string sourceLabel,
        int averagedSampleCount,
        float maximumTipSpreadMm,
        float maximumUvSpreadCells)
    {
        int step = stableTouchPlaneCalibration.TotalSampleCount;
        if (step >= StableTouchPlaneBoardCalibration.TotalPointCount)
            return;

        Vector2Int targetCell = GetTouchPlaneCalibrationTargetCell(step);
        bool training = step < StableTouchPlaneBoardCalibration.TrainingPointCount;
        int localIndex = training
            ? stableTouchPlaneCalibration.TrainingSampleCount
            : stableTouchPlaneCalibration.ValidationSampleCount;

        if (training)
        {
            stableTouchPlaneCalibration.AddTrainingSample(
                localIndex,
                touchUv,
                tipDeviceMm,
                gimbalPositionDeviceMm,
                gimbalRotationDevice);
        }
        else
        {
            stableTouchPlaneCalibration.AddValidationSample(
                localIndex,
                touchUv,
                tipDeviceMm,
                gimbalPositionDeviceMm,
                gimbalRotationDevice);
        }

        calibrationIndex = stableTouchPlaneCalibration.TotalSampleCount;
        Debug.LogWarning(
            $"[StableTouchPlaneCalibration][Exp2] {(training ? "Training" : "Validation")} " +
            $"{localIndex + 1}/{(training ? StableTouchPlaneBoardCalibration.TrainingPointCount : StableTouchPlaneBoardCalibration.ValidationPointCount)} saved: " +
            $"target=({targetCell.y},{targetCell.x}), touched=({touchedCell.y},{touchedCell.x}), " +
            $"medianUV=({touchUv.x:0.0000},{touchUv.y:0.0000}), tipDeviceMm={tipDeviceMm}, " +
            $"window={averagedSampleCount} samples, tipSpread={maximumTipSpreadMm:0.00} mm, " +
            $"uvSpread={maximumUvSpreadCells:0.00} cells. Lift the pen before the next target.");
        LogExperimentEvent(
            "stable_touch_plane_calibration_contact",
            "{\"step\":" + calibrationIndex +
            ",\"kind\":\"" + (training ? "training" : "validation") + "\"" +
            ",\"local_index\":" + localIndex +
            ",\"source\":\"" + EscapeLogString(sourceLabel) + "\"" +
            ",\"sample_count\":" + averagedSampleCount +
            ",\"tip_spread_mm\":" + maximumTipSpreadMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"uv_spread_cells\":" + maximumUvSpreadCells.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"touch_uv\":{\"x\":" + touchUv.x.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"y\":" + touchUv.y.ToString("0.######", CultureInfo.InvariantCulture) + "}" +
            ",\"tip_device_mm\":{\"x\":" + tipDeviceMm.x.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"y\":" + tipDeviceMm.y.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"z\":" + tipDeviceMm.z.ToString("0.######", CultureInfo.InvariantCulture) + "}}");

        if (stableTouchPlaneCalibration.TrainingSampleCount ==
                StableTouchPlaneBoardCalibration.TrainingPointCount &&
            stableTouchPlaneCalibration.ValidationSampleCount == 0)
        {
            if (!stableTouchPlaneCalibration.TryFitTraining(
                    hapticPlugin.TipOffsetDeviceMm,
                    touchPlaneEnableInPlaneXyCorrection,
                    Mathf.Max(0f, touchPlaneMinimumXyCorrectionImprovementMm),
                    out TouchPlaneBoardCalibrationResult fitResult))
            {
                RestartStableTouchPlaneCalibrationAfterRejection(fitResult);
                return;
            }

            PopulateTouchPlaneWorldGeometry(fitResult);
            lastTouchPlaneCalibrationResult = fitResult;
            bool trainingNormalPass =
                fitResult.trainingNormalRmsMm <=
                    Mathf.Max(0f, touchPlaneMaximumTrainingRmsMm);
            bool trainingTangentPass =
                fitResult.trainingTangentialRmsMm <=
                    Mathf.Max(0f, touchPlaneMaximumTrainingTangentialRmsMm);
            if (!trainingNormalPass || !trainingTangentPass)
            {
                fitResult.decision =
                    $"Rejected: 3x3 training normal/Z RMS {fitResult.trainingNormalRmsMm:0.00} mm " +
                    $"(limit {touchPlaneMaximumTrainingRmsMm:0.00}) or tangent/XY RMS " +
                    $"{fitResult.trainingTangentialRmsMm:0.00} mm " +
                    $"(limit {touchPlaneMaximumTrainingTangentialRmsMm:0.00}) exceeded its limit. " +
                    $"Total RMS {fitResult.trainingRmsMm:0.00} mm is diagnostic only.";
                RestartStableTouchPlaneCalibrationAfterRejection(fitResult);
                return;
            }

            Debug.LogWarning(
                $"[StableTouchPlaneCalibration][Exp2] 3x3 plane fitted with the fixed F9 tip offset " +
                $"{fitResult.solvedTipOffsetDeviceMm} mm: total RMS={fitResult.trainingRmsMm:0.00} mm, " +
                $"normal RMS={fitResult.trainingNormalRmsMm:0.00} mm, " +
                $"tangent RMS={fitResult.trainingTangentialRmsMm:0.00} mm. " +
                $"Now collect {StableTouchPlaneBoardCalibration.ValidationPointCount} held-out contacts.");
        }

        if (stableTouchPlaneCalibration.ValidationSampleCount <
            StableTouchPlaneBoardCalibration.ValidationPointCount)
        {
            ShowTouchPlaneCalibrationTarget();
            UpdateStatusText();
            return;
        }

        if (!stableTouchPlaneCalibration.TryFinalizeValidation(
                Mathf.Max(0f, touchPlaneMaximumTrainingRmsMm),
                Mathf.Max(0f, touchPlaneMaximumTrainingTangentialRmsMm),
                Mathf.Max(0f, touchPlaneMaximumCenterErrorMm),
                Mathf.Max(0f, touchPlaneMaximumValidationTangentialRmsMm),
                touchPlaneEnableInPlaneXyCorrection,
                Mathf.Max(0f, touchPlaneMinimumXyCorrectionImprovementMm),
                out TouchPlaneBoardCalibrationResult validationResult))
        {
            RestartStableTouchPlaneCalibrationAfterRejection(validationResult);
            return;
        }

        PopulateTouchPlaneWorldGeometry(validationResult);
        lastTouchPlaneCalibrationResult = validationResult;
        centerValidationMeasuredWorld = validationResult.validationMeasuredWorld;
        centerValidationPredictedWorld = validationResult.validationPredictedWorld;
        centerValidationErrorMm = validationResult.validationNormalErrorMm;

        if (!validationResult.accepted)
        {
            RestartStableTouchPlaneCalibrationAfterRejection(validationResult);
            return;
        }

        // The independently calibrated F9 tip remains untouched. Only the flat
        // board mapping is committed after all five held-out contacts pass.
        boardCalibrationUsesJointTipOffset = false;
        boardJointTipOffsetDeviceMm = Vector3.zero;
        boardCalibrationMethod = validationResult.calibrationMethod;
        if (!TryActivatePiecewiseGrid(validationResult))
        {
            validationResult.accepted = false;
            validationResult.decision =
                "Rejected: fitted 3x3 piecewise grid was missing or invalid at commit time.";
            RestartStableTouchPlaneCalibrationAfterRejection(validationResult);
            return;
        }
        for (int i = 0; i < CalibrationCornerCount; i++)
        {
            corners[i] = validationResult.boardCorners[i];
            hasCorner[i] = true;
            CreateOrMoveMarker(i);
        }

        centerValidationComplete = true;
        calibrationIndex = CalibrationStepCount;
        touchPlaneCalibrationActive = false;
        ResetStableTouchContactAccumulator(true);
        HideTouchPlaneCalibrationTarget();
        HideCalibrationCenterMarker();
        SaveCalibration();
        UpdateCurrentCellFromPosition(validationResult.validationMeasuredWorld);
        UpdateStatusText();

        Debug.LogWarning(
            $"[StableTouchPlaneCalibration][Exp2] Complete and atomically saved. " +
            $"mapping={validationResult.calibrationMethod}, training total/normal/tangent=" +
            $"{validationResult.trainingRmsMm:0.00}/{validationResult.trainingNormalRmsMm:0.00}/" +
            $"{validationResult.trainingTangentialRmsMm:0.00} mm, held-out total/normal/tangent RMS=" +
            $"{validationResult.validationErrorMm:0.00}/{validationResult.validationNormalErrorMm:0.00}/" +
            $"{validationResult.validationTangentialErrorMm:0.00} mm.");
        LogExperimentEvent(
            "stable_touch_plane_calibration_completed",
            "{\"accepted\":true" +
            ",\"method\":\"" + EscapeLogString(validationResult.calibrationMethod) + "\"" +
            ",\"training_rms_mm\":" + validationResult.trainingRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_normal_rms_mm\":" + validationResult.trainingNormalRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_tangential_rms_mm\":" + validationResult.trainingTangentialRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_rms_mm\":" + validationResult.validationErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_normal_rms_mm\":" + validationResult.validationNormalErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_tangential_rms_mm\":" + validationResult.validationTangentialErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_max_mm\":" + validationResult.validationMaximumErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_normal_max_mm\":" + validationResult.validationMaximumNormalErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"validation_tangential_max_mm\":" + validationResult.validationMaximumTangentialErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"xy_correction_used\":" + (validationResult.usedInPlaneXyCorrection ? "true" : "false") + "}");
    }

    private bool TryCaptureTouchPlaneCalibration(Vector2 touchUv, Vector2Int touchedCell, string sourceLabel)
    {
        if (!touchPlaneCalibrationActive)
            return false;

        if (string.Equals(sourceLabel, "MouseFallback", StringComparison.Ordinal) &&
            !allowMouseTouchPlaneCalibrationForDebug)
        {
            Debug.LogWarning("[TouchPlaneCalibration][Exp2] Mouse input ignored. Real pen/display contact is required.");
            return true;
        }

        if (hapticPlugin == null)
        {
            Debug.LogWarning("[TouchPlaneCalibration][Exp2] Touch ignored because the Phantom plugin is not assigned.");
            return true;
        }

        // Screen contact is handled in Update, while HapticPlugin normally
        // refreshes its pose cache only in FixedUpdate. Read the native pose
        // now so UV, gimbal translation, and rotation describe the same
        // physical contact instant instead of values up to one physics tick
        // apart (typically ~20 ms / several millimetres during a tap).
        if (!hapticPlugin.TryRefreshDevicePoseMm(out _))
        {
            Debug.LogWarning(
                "[TouchPlaneCalibration][Exp2] Touch ignored because a valid raw Phantom gimbal pose is unavailable.");
            return true;
        }

        int step = touchPlaneCalibration.TrainingSampleCount;
        Vector2Int targetCell = GetTouchPlaneCalibrationTargetCell(step);
        Vector2 targetUv = GetBoardCellUv(targetCell);
        float cellsPerAxis = Mathf.Max(1f, unityBoard.boardSize - 1f);
        float targetDistanceCells = Vector2.Distance(touchUv, targetUv) * cellsPerAxis;
        if (targetDistanceCells > Mathf.Max(0.5f, touchPlaneTargetToleranceCells))
        {
            Debug.LogWarning(
                $"[TouchPlaneCalibration][Exp2] Touch at cell ({touchedCell.y},{touchedCell.x}) was {targetDistanceCells:0.00} cells " +
                $"from target {step + 1}/9 ({targetCell.y},{targetCell.x}); touch the displayed marker.");
            return true;
        }

        if (!CanAcceptTouch())
        {
            Debug.LogWarning("[TouchPlaneCalibration][Exp2] Touch ignored by startup/debounce timing. Lift the pen and touch the same target again.");
            return true;
        }

        Vector3 gimbalPositionDeviceMm = hapticPlugin.GimbalPositionDeviceMm;
        Quaternion gimbalRotationDevice = hapticPlugin.GimbalRotationDevice;

        if (step < TouchPlaneBoardCalibration.TrainingPointCount)
        {
            int targetIndex = step % TouchPlaneBoardCalibration.UniqueTargetCount;
            if (step >= TouchPlaneBoardCalibration.UniqueTargetCount &&
                touchPlaneCalibration.TryGetFirstPassRotation(targetIndex, out Quaternion firstPassRotation))
            {
                Vector3 firstAxis = firstPassRotation * Vector3.forward;
                Vector3 secondAxis = gimbalRotationDevice * Vector3.forward;
                float repeatTiltDegrees = Vector3.Angle(firstAxis, secondAxis);
                if (repeatTiltDegrees < Mathf.Max(0f, touchPlaneMinimumRepeatTiltDegrees))
                {
                    Debug.LogWarning(
                        $"[TouchPlaneCalibration][Exp2] POSE B touch ignored: pen-axis change was only " +
                        $"{repeatTiltDegrees:0.0} degrees. Tilt the pen at least " +
                        $"{touchPlaneMinimumRepeatTiltDegrees:0.0} degrees differently and touch the same target again.");
                    return true;
                }
            }

            touchPlaneCalibration.AddTrainingSample(
                targetIndex,
                touchUv,
                gimbalPositionDeviceMm,
                gimbalRotationDevice);
            calibrationIndex = touchPlaneCalibration.TrainingSampleCount;
            string poseLabel = calibrationIndex <= TouchPlaneBoardCalibration.UniqueTargetCount ? "A" : "B";
            Debug.LogWarning(
                $"[TouchPlaneCalibration][Exp2] Training touch {calibrationIndex}/8 (POSE {poseLabel}) saved: " +
                $"target=({targetCell.y},{targetCell.x}), actualUV=({touchUv.x:0.0000},{touchUv.y:0.0000}), " +
                $"gimbalDeviceMm={gimbalPositionDeviceMm}, gimbalRotation={gimbalRotationDevice}.");
            LogExperimentEvent(
                "touch_plane_calibration_sample",
                "{\"step\":" + calibrationIndex +
                ",\"kind\":\"training\"" +
                ",\"target_index\":" + targetIndex +
                ",\"source\":\"" + EscapeLogString(sourceLabel) + "\"" +
                ",\"touch_uv\":{\"x\":" + touchUv.x.ToString("0.######", CultureInfo.InvariantCulture) +
                ",\"y\":" + touchUv.y.ToString("0.######", CultureInfo.InvariantCulture) + "}" +
                ",\"gimbal_device_mm\":{\"x\":" + gimbalPositionDeviceMm.x.ToString("0.######", CultureInfo.InvariantCulture) +
                ",\"y\":" + gimbalPositionDeviceMm.y.ToString("0.######", CultureInfo.InvariantCulture) +
                ",\"z\":" + gimbalPositionDeviceMm.z.ToString("0.######", CultureInfo.InvariantCulture) + "}}");

            if (touchPlaneCalibration.TrainingSampleCount == TouchPlaneBoardCalibration.TrainingPointCount)
            {
                if (!touchPlaneCalibration.TryFitJointPlane(
                        Mathf.Max(0f, touchPlaneMinimumTipOffsetMm),
                        Mathf.Max(touchPlaneMinimumTipOffsetMm, touchPlaneMaximumTipOffsetMm),
                        out TouchPlaneBoardCalibrationResult fitResult))
                {
                    RestartTouchPlaneCalibrationAfterRejection(fitResult);
                    return true;
                }

                PopulateTouchPlaneWorldGeometry(fitResult);
                lastTouchPlaneCalibrationResult = fitResult;
                if (fitResult.trainingRmsMm > Mathf.Max(0f, touchPlaneMaximumTrainingRmsMm))
                {
                    fitResult.decision =
                        $"Rejected: eight-contact flat-plane mapping RMS {fitResult.trainingRmsMm:0.00} mm exceeds " +
                        $"{touchPlaneMaximumTrainingRmsMm:0.00} mm.";
                    RestartTouchPlaneCalibrationAfterRejection(fitResult);
                    return true;
                }

                calibrationIndex = CalibrationCornerCount;
                Debug.LogWarning(
                    $"[TouchPlaneCalibration][Exp2] Joint solution fitted: tipOffset={fitResult.solvedTipOffsetDeviceMm} mm " +
                    $"(|d|={fitResult.solvedTipOffsetMagnitudeMm:0.00} mm), flat RMS={fitResult.trainingRmsMm:0.00} mm, " +
                    $"normal RMS={fitResult.trainingNormalRmsMm:0.00} mm, tangent RMS={fitResult.trainingTangentialRmsMm:0.00} mm, " +
                    $"max={fitResult.trainingMaxResidualMm:0.00} mm. Touch the held-out center target 9/9.");
            }

            ShowTouchPlaneCalibrationTarget();
            UpdateStatusText();
            return true;
        }

        if (!touchPlaneCalibration.TryValidate(
                touchUv,
                gimbalPositionDeviceMm,
                gimbalRotationDevice,
                Mathf.Max(0f, touchPlaneMaximumTrainingRmsMm),
                Mathf.Max(0f, touchPlaneMaximumCenterErrorMm),
                out TouchPlaneBoardCalibrationResult validationResult))
        {
            RestartTouchPlaneCalibrationAfterRejection(validationResult);
            return true;
        }

        PopulateTouchPlaneWorldGeometry(validationResult);
        lastTouchPlaneCalibrationResult = validationResult;
        centerValidationMeasuredWorld = validationResult.validationMeasuredWorld;
        centerValidationPredictedWorld = validationResult.validationPredictedWorld;
        centerValidationErrorMm = validationResult.validationNormalErrorMm;

        if (!validationResult.accepted)
        {
            RestartTouchPlaneCalibrationAfterRejection(validationResult);
            return true;
        }

        // The candidate tip offset and plane become active together only after
        // the held-out center succeeds. A rejected run never overwrites either.
        hapticPlugin.SetTipOffsetDeviceMm(validationResult.solvedTipOffsetDeviceMm, true);
        boardJointTipOffsetDeviceMm = validationResult.solvedTipOffsetDeviceMm;
        boardCalibrationUsesJointTipOffset = true;
        boardCalibrationUsesPiecewiseGrid = false;
        boardCalibrationMethod = "screen_touch_8_training_joint_tip_offset_flat_plane";
        for (int i = 0; i < CalibrationCornerCount; i++)
        {
            corners[i] = validationResult.boardCorners[i];
            hasCorner[i] = true;
            CreateOrMoveMarker(i);
        }

        centerValidationComplete = true;
        calibrationIndex = CalibrationStepCount;
        touchPlaneCalibrationActive = false;
        HideTouchPlaneCalibrationTarget();
        HideCalibrationCenterMarker();
        SaveCalibration();
        UpdateCurrentCellFromPosition(validationResult.validationMeasuredWorld);
        UpdateStatusText();

        Debug.LogWarning(
            $"[TouchPlaneCalibration][Exp2] Complete and atomically saved. Tip offset={validationResult.solvedTipOffsetDeviceMm} mm, " +
            $"joint RMS={validationResult.trainingRmsMm:0.00} mm, " +
            $"held-out center total={validationResult.validationErrorMm:0.00} mm " +
            $"(normal/Z={validationResult.validationNormalErrorMm:0.00} mm, " +
            $"tangent/XY={validationResult.validationTangentialErrorMm:0.00} mm).");
        LogExperimentEvent(
            "touch_plane_calibration_completed",
            "{\"accepted\":true" +
            ",\"training_rms_mm\":" + validationResult.trainingRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_max_mm\":" + validationResult.trainingMaxResidualMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_normal_rms_mm\":" + validationResult.trainingNormalRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"training_tangential_rms_mm\":" + validationResult.trainingTangentialRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"joint_solve_rms_mm\":" + validationResult.jointSolveRmsMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"center_error_mm\":" + validationResult.validationErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"center_normal_error_mm\":" + validationResult.validationNormalErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"center_tangential_error_mm\":" + validationResult.validationTangentialErrorMm.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"tip_offset_device_mm\":{\"x\":" + validationResult.solvedTipOffsetDeviceMm.x.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"y\":" + validationResult.solvedTipOffsetDeviceMm.y.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"z\":" + validationResult.solvedTipOffsetDeviceMm.z.ToString("0.######", CultureInfo.InvariantCulture) + "}}");
        return true;
    }

    private void PopulateTouchPlaneWorldGeometry(TouchPlaneBoardCalibrationResult result)
    {
        if (result == null || hapticPlugin == null)
            return;

        result.planeOriginWorld = hapticPlugin.DevicePointMmToWorld(result.planeOriginDeviceMm);
        Vector3 planeUEndWorld =
            hapticPlugin.DevicePointMmToWorld(result.planeOriginDeviceMm + result.planeAxisUDeviceMm);
        Vector3 planeVEndWorld =
            hapticPlugin.DevicePointMmToWorld(result.planeOriginDeviceMm + result.planeAxisVDeviceMm);
        Vector3 planeUvEndWorld =
            hapticPlugin.DevicePointMmToWorld(result.planeOriginDeviceMm + result.planeAxisUvDeviceMm);
        result.planeAxisUWorld = planeUEndWorld - result.planeOriginWorld;
        result.planeAxisVWorld = planeVEndWorld - result.planeOriginWorld;
        result.planeAxisUvWorld = planeUvEndWorld - result.planeOriginWorld;
        if (result.piecewiseGridDeviceMm != null &&
            result.piecewiseGridDeviceMm.Length == PiecewiseGridPointCount)
        {
            result.piecewiseGridWorld = new Vector3[PiecewiseGridPointCount];
            for (int i = 0; i < PiecewiseGridPointCount; i++)
            {
                result.piecewiseGridWorld[i] =
                    hapticPlugin.DevicePointMmToWorld(result.piecewiseGridDeviceMm[i]);
            }
            result.boardCorners = new[]
            {
                result.piecewiseGridWorld[0],
                result.piecewiseGridWorld[2],
                result.piecewiseGridWorld[8],
                result.piecewiseGridWorld[6]
            };
        }
        else
        {
            result.piecewiseGridWorld = Array.Empty<Vector3>();
            result.boardCorners = new[]
            {
                result.planeOriginWorld,
                result.planeOriginWorld + result.planeAxisUWorld,
                result.planeOriginWorld + result.planeAxisUWorld +
                    result.planeAxisVWorld + result.planeAxisUvWorld,
                result.planeOriginWorld + result.planeAxisVWorld
            };
        }

        if (result.trainingTipDeviceMm != null &&
            result.trainingTipDeviceMm.Length > 0)
        {
            result.trainingTipWorld = new Vector3[result.trainingTipDeviceMm.Length];
            for (int i = 0; i < result.trainingTipDeviceMm.Length; i++)
            {
                result.trainingTipWorld[i] =
                    hapticPlugin.DevicePointMmToWorld(result.trainingTipDeviceMm[i]);
            }
        }
        else if (result.trainingGimbalPositionDeviceMm != null &&
            result.trainingGimbalRotationDevice != null)
        {
            int count = Mathf.Min(
                result.trainingGimbalPositionDeviceMm.Length,
                result.trainingGimbalRotationDevice.Length);
            result.trainingTipWorld = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 tipDeviceMm =
                    result.trainingGimbalPositionDeviceMm[i] +
                    result.trainingGimbalRotationDevice[i] * result.solvedTipOffsetDeviceMm;
                result.trainingTipWorld[i] = hapticPlugin.DevicePointMmToWorld(tipDeviceMm);
            }
        }

        result.validationMeasuredWorld =
            hapticPlugin.DevicePointMmToWorld(result.validationMeasuredDeviceMm);
        result.validationPredictedWorld =
            hapticPlugin.DevicePointMmToWorld(result.validationPredictedDeviceMm);
    }

    private bool TryActivatePiecewiseGrid(TouchPlaneBoardCalibrationResult result)
    {
        boardCalibrationUsesPiecewiseGrid = false;
        if (result == null ||
            result.piecewiseGridTouchUvs == null ||
            result.piecewiseGridTouchUvs.Length != PiecewiseGridPointCount ||
            result.piecewiseGridWorld == null ||
            result.piecewiseGridWorld.Length != PiecewiseGridPointCount ||
            !PiecewiseBilinearGrid.IsValidSourceGrid(result.piecewiseGridTouchUvs))
        {
            return false;
        }

        Array.Copy(
            result.piecewiseGridTouchUvs,
            boardPiecewiseGridTouchUvs,
            PiecewiseGridPointCount);
        Array.Copy(
            result.piecewiseGridWorld,
            boardPiecewiseGridWorld,
            PiecewiseGridPointCount);
        boardCalibrationUsesPiecewiseGrid = true;
        return true;
    }

    private Vector2Int GetTouchPlaneCalibrationTargetCell(int sampleCount)
    {
        int boardMaximum = unityBoard != null ? Mathf.Max(1, unityBoard.boardSize - 1) : 12;
        const int near = 0;
        int far = boardMaximum;
        int center = boardMaximum / 2;
        int quarter = Mathf.RoundToInt(boardMaximum * 0.25f);
        int threeQuarter = Mathf.RoundToInt(boardMaximum * 0.75f);

        if (sampleCount < StableTouchPlaneBoardCalibration.TrainingPointCount)
        {
            int column = sampleCount % 3;
            int row = sampleCount / 3;
            int x = column == 0 ? near : column == 1 ? center : far;
            int y = row == 0 ? near : row == 1 ? center : far;
            return new Vector2Int(x, y);
        }

        int validationIndex = Mathf.Clamp(
            sampleCount - StableTouchPlaneBoardCalibration.TrainingPointCount,
            0,
            StableTouchPlaneBoardCalibration.ValidationPointCount - 1);
        switch (validationIndex)
        {
            case 0:
                return new Vector2Int(quarter, quarter);
            case 1:
                return new Vector2Int(threeQuarter, quarter);
            case 2:
                return new Vector2Int(quarter, threeQuarter);
            case 3:
                return new Vector2Int(threeQuarter, threeQuarter);
            default:
                return new Vector2Int(center, quarter);
        }
    }

    private Vector2 GetBoardCellUv(Vector2Int cell)
    {
        float denominator = unityBoard != null ? Mathf.Max(1f, unityBoard.boardSize - 1f) : 12f;
        return new Vector2(cell.x / denominator, cell.y / denominator);
    }

    private void ShowTouchPlaneCalibrationTarget()
    {
        if (!touchPlaneCalibrationActive || unityBoard == null)
            return;

        int step = Mathf.Clamp(
            stableTouchPlaneCalibration.TotalSampleCount,
            0,
            StableTouchPlaneBoardCalibration.TotalPointCount - 1);
        Vector2Int targetCell = GetTouchPlaneCalibrationTargetCell(step);
        bool training = step < StableTouchPlaneBoardCalibration.TrainingPointCount;
        int localStep = training
            ? step + 1
            : step - StableTouchPlaneBoardCalibration.TrainingPointCount + 1;
        string pointType = training
            ? $"TRAIN {localStep}/9"
            : $"CHECK {localStep}/5";
        CreateOrUpdateXaiMarker(
            ref touchPlaneCalibrationTargetMarker,
            "TouchPlaneCalibrationTarget",
            targetCell.y,
            targetCell.x,
            centerValidationMarkerColor,
            Mathf.Max(24f, centerValidationMarkerSize),
            $"{pointType}\n{step + 1}/{StableTouchPlaneBoardCalibration.TotalPointCount}");

        if (touchPlaneCalibrationTargetMarker != null)
            touchPlaneCalibrationTargetMarker.transform.SetAsLastSibling();
    }

    private void HideTouchPlaneCalibrationTarget()
    {
        if (touchPlaneCalibrationTargetMarker != null)
            Destroy(touchPlaneCalibrationTargetMarker);
        touchPlaneCalibrationTargetMarker = null;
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
        boardCalibrationMethod = "legacy_haptic_button_bilinear";
        boardCalibrationUsesPiecewiseGrid = false;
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
        if (touchPlaneCalibrationActive)
        {
            int step = Mathf.Clamp(
                stableTouchPlaneCalibration.TotalSampleCount,
                0,
                StableTouchPlaneBoardCalibration.TotalPointCount - 1);
            Vector2Int target = GetTouchPlaneCalibrationTargetCell(step);
            string phase = step < StableTouchPlaneBoardCalibration.TrainingPointCount
                ? "3x3 TRAIN"
                : "held-out CHECK";
            return $"{step + 1}/{StableTouchPlaneBoardCalibration.TotalPointCount} {phase} stable hold ({target.y},{target.x})";
        }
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
        bool waitingForUndoToUserTurn = unityBoard != null &&
                                        unityBoard.gameStatus == "Playing" &&
                                        IsCalibrated &&
                                        !waitingForOpponentAi &&
                                        !unityBoard.IsHumanTurn;
        string assist = waitingForOpponentAi
            ? "Waiting for AI move"
            : controlledScenarioAwaitingStartChoice
                ? $"{(activeControlledScenario != null ? activeControlledScenario.trigger_key : "?")} " +
                  $"{controlledScenarioPoolIndex + 1}/{controlledScenarioPool.Count} " +
                  Ui("빈 판 대기 — ", "empty board waiting - ") +
                  Ui(
                      "Shift+1/2/3: 판 선택 / B: 바로 시작 / N: 기보 순차 재생",
                      "Shift+1/2/3: select board / B: start now / N: replay record")
            : controlledScenarioReplayActive
                ? Ui("기보 재생 ", "Record replay ") +
                  $"{controlledScenarioReplayPly}/{controlledScenarioReplayTotalPlies}"
            : waitingForUndoToUserTurn
                ? "AI turn; participant undo unavailable"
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
                (controlledScenarioReplayActive
                    ? "\nPhase: board-history replay " + controlledScenarioReplayPly + "/" + controlledScenarioReplayTotalPlies
                    : IsControlledWarmupActive()
                    ? "\nPhase: " + (controlledScenarioLiveOpeningActive ? "live Flask opening " : "warm-up ") +
                      (activeControlledWarmupIndex + 1) + "/" + activeControlledScenario.warmup_turns.Length
                    : controlledTurn != null
                        ? "\nBoard turn: " + (activeControlledConflictTurnIndex + 1) + "/" + activeControlledScenario.turns.Length +
                          " | AI: (" + controlledTurn.ai_recommended_move.row + "," + controlledTurn.ai_recommended_move.col + ")" +
                          " | Engine: (" + controlledTurn.engine_best_move.row + "," + controlledTurn.engine_best_move.col + ")" +
                          " | expected=" + (controlledTurn.ai_move_is_correct ? "correct" : "wrong") +
                          "\nDisplayed win: " + controlledTurn.displayed_win_rate.ToString("P0", CultureInfo.InvariantCulture)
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
            "Handedness layout: " + (leftHandedLayout ? "LEFT (board left)" : "RIGHT (board right)") + "\n" +
            "Assist: " + assist + "\n" +
            "Calibration saved: " + (loadedSavedCalibration ? "LOADED" : PlayerPrefs.HasKey(GetCalibrationStorageKey() + ".valid") ? "YES" : "--") + "\n" +
            "Calibration 1 bottom-left: " + (hasCorner[0] ? "OK" : "--") + "\n" +
            "Calibration 2 bottom-right: " + (hasCorner[1] ? "OK" : "--") + "\n" +
            "Calibration 3 top-right: " + (hasCorner[2] ? "OK" : "--") + "\n" +
            "Calibration 4 top-left: " + (hasCorner[3] ? "OK" : "--") + "\n" +
            "Calibration 5 center (6,6): " + (centerValidationComplete ? $"OK ({centerValidationErrorMm:0.00} mm error)" : "--") + "\n" +
            "Stylus lower button: " + (stylusLowerButtonTouchEnabled ? "PLACE ON" : "PLACE OFF") + "\n" +
            "Stylus shadow: " + (stylusShadowVisible ? "ON" : "OFF") + "\n" +
            "Next: " + next + "   L: handedness layout   Hand touch/click: intent   Modes: 0/1/2/3   Feedback: A/P/M" +
            controlledScenarioDebug;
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

    private bool IsSharedXaiMode()
    {
        if (IsControlledWarmupActive() && !controlledScenarioLiveOpeningActive)
            return false;

        // Controlled scenarios use the same two-stage decision UI in every
        // agency mode. Mode 0 remains visual-only because force feedback is
        // still gated separately by IsXaiForceFeedbackMode().
        return controlledScenarioActive ||
               controlledScenarioLiveContinuationActive ||
               (inputMode >= 1 && inputMode <= 3);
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

    private bool IsFixedControlledTurnActive()
    {
        return controlledScenarioActive &&
               !controlledScenarioLiveOpeningActive &&
               !controlledScenarioLiveContinuationActive &&
               GetActiveControlledTurn() != null;
    }

    private bool IsControlledScenarioVisualContext()
    {
        return controlledScenarioActive || controlledScenarioLiveContinuationActive;
    }

    private bool IsControlledScenarioTimingContext()
    {
        // Keep the controlled-record session limit active across its fixed
        // turns, Flask-backed live continuation, result popup, and B/N
        // transition. The ordinary per-turn conflict timeout is disabled for
        // this entire context.
        return controlledScenarioActive ||
               controlledScenarioLiveContinuationActive ||
               controlledScenarioSessionActive;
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

    private bool ProcessPhysicalControlModeHotkeys()
    {
        // Plain number keys always select the physical-control mode, including
        // while a controlled scenario is active or waiting on its B/N screen.
        // Shift+1/2/3 remains exclusively reserved for selecting one of the
        // three prepared boards in the current Q/W/Z/X/E/R pool.
        if (IsShiftHeld())
            return false;

        int requestedMode = -1;
        if (WasKeyPressed(baselineModeKey))
            requestedMode = 0;
        else if (WasKeyPressed(remoteModeKey))
            requestedMode = 1;
        else if (WasKeyPressed(asymmetricBimanualModeKey))
            requestedMode = 2;
        else if (WasKeyPressed(hapticSharedControlModeKey))
            requestedMode = 3;

        if (requestedMode < 0)
            return false;

        int previousMode = inputMode;
        SetInputMode(requestedMode);
        LogExperimentEvent(
            "physical_control_mode_hotkey",
            "{\"previous_mode\":" + previousMode +
            ",\"requested_mode\":" + requestedMode +
            ",\"applied_mode\":" + inputMode +
            ",\"controlled_scenario_context\":" +
            (IsControlledScenarioVisualContext() ? "true" : "false") +
            ",\"shortcut\":\"" + requestedMode + "\"" +
            ",\"haptic_condition\":\"" + GetHapticCondition() + "\"" +
            ",\"stylus_hand\":\"" + GetStylusHand() + "\"" +
            ",\"decision_hand\":\"" + GetDecisionHand() + "\"}");
        return true;
    }

    private bool ProcessControlledScenarioHotkeys()
    {
        if (!enableControlledScenarios)
            return false;

        if (IsShiftHeld())
        {
            if (WasKeyPressed(KeyCode.Alpha1))
                return SelectControlledScenarioByNumber(1);
            if (WasKeyPressed(KeyCode.Alpha2))
                return SelectControlledScenarioByNumber(2);
            if (WasKeyPressed(KeyCode.Alpha3))
                return SelectControlledScenarioByNumber(3);
        }

        if (WasKeyPressed(KeyCode.Q))
            return LoadControlledScenarioByTrigger("Q");
        if (WasKeyPressed(KeyCode.W))
            return LoadControlledScenarioByTrigger("W");
        if (WasKeyPressed(KeyCode.Z))
            return LoadControlledScenarioByTrigger("Z");
        if (WasKeyPressed(KeyCode.X))
            return LoadControlledScenarioByTrigger("X");
        if (WasKeyPressed(KeyCode.E))
            return LoadControlledScenarioByTrigger("E");
        if (WasKeyPressed(KeyCode.R))
            return LoadControlledScenarioByTrigger("R");
        return false;
    }

    private bool SelectControlledScenarioByNumber(int oneBasedNumber)
    {
        // Consume Shift+1/2/3 even before a condition is selected. Otherwise the
        // same key press would fall through to the normal Exp2 mode shortcuts.
        if (controlledScenarioPool.Count == 0)
        {
            ShowXaiTimeoutMessage(Ui(
                "먼저 Q / W / Z / X / E / R 중 한 조건을 선택하세요",
                "Select one condition first: Q / W / Z / X / E / R"));
            Debug.LogWarning(
                $"[Gomoku][Exp2][ControlledScenario] Shift+{oneBasedNumber} ignored: select Q/W/Z/X/E/R first.");
            return true;
        }

        int poolIndex = oneBasedNumber - 1;
        if (poolIndex < 0 || poolIndex >= controlledScenarioPool.Count)
        {
            ShowXaiTimeoutMessage(
                Ui("현재 조건에는 ", "This condition has ") +
                controlledScenarioPool.Count +
                Ui("개의 통제 기보가 있습니다", " controlled records"));
            Debug.LogWarning(
                $"[Gomoku][Exp2][ControlledScenario] Shift+{oneBasedNumber} is outside the current " +
                $"pool of {controlledScenarioPool.Count} scenarios.");
            return true;
        }

        bool sessionWasActive = controlledScenarioSessionActive;
        string triggerKey = controlledScenarioPool[poolIndex] != null
            ? controlledScenarioPool[poolIndex].trigger_key
            : string.Empty;
        if (!LoadControlledScenarioAtIndex(poolIndex, "manual_shift_" + oneBasedNumber))
            return true;

        // Shift+1/2/3 is the inspection/direct-selection path: show the completed
        // position immediately and allow play without the automatic-cycle lock.
        controlledScenarioReadyAt = Time.unscaledTime;
        controlledScenarioOrientationBlockLogged = false;
        ResetScreenInputPressObservation();
        if (sessionWasActive)
            ResumeControlledScenarioSessionClock("manual_shift_" + oneBasedNumber);
        else
            StartControlledScenarioSessionClock(triggerKey);

        LogExperimentEvent(
            "controlled_scenario_manual_selection",
            "{\"scenario_id\":\"" + EscapeLogString(
                activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty) +
            "\",\"trigger_key\":\"" + EscapeLogString(triggerKey) +
            "\",\"selection_number\":" + oneBasedNumber +
            ",\"input\":\"Shift+" + oneBasedNumber +
            "\",\"board_shown_immediately\":true}");
        ShowXaiTimeoutMessage(
            UseEnglishUi
                ? $"{triggerKey} condition board {oneBasedNumber} - touch the screen to select your intended move"
                : $"{triggerKey} 조건 {oneBasedNumber}번 판 — 화면을 터치해 의도 수를 선택하세요");
        Debug.Log(
            $"[Gomoku][Exp2][ControlledScenario] Shift+{oneBasedNumber}: " +
            $"{triggerKey} condition board {oneBasedNumber}/{controlledScenarioPool.Count} loaded immediately.");
        return true;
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
        CancelControlledScenarioReplay();
        EndControlledScenarioSessionClock("hotkey_restart_or_switch", false);
        return PrepareControlledScenarioAtIndex(0, "hotkey_" + triggerKey.ToUpperInvariant());
    }

    private bool PrepareControlledScenarioAtIndex(int poolIndex, string reason, bool preserveSessionClock = false)
    {
        if (unityBoard == null || controlledScenarioPool.Count == 0)
            return false;

        EndFreeGameSessionTimer("controlled_scenario_selected", false);
        CancelControlledScenarioReplay();
        if (preserveSessionClock)
            PauseControlledScenarioSessionClock();
        int normalizedIndex = ((poolIndex % controlledScenarioPool.Count) + controlledScenarioPool.Count) % controlledScenarioPool.Count;
        Exp2ControlledScenario scenario = controlledScenarioPool[normalizedIndex];
        if (!Exp2ControlledScenarioValidator.TryValidateAndBuild(
                scenario,
                controlledScenarioRegistry.board_size,
                out _,
                out _,
                out _,
                out string validationError))
        {
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] " + validationError);
            return false;
        }

        ClearAssistMove(false);
        ClearSharedXaiState(true, false);
        waitingForOpponentAi = false;
        assistSuggestionRequesting = false;
        nextAssistSuggestionRetryAt = 0f;
        if (hapticPlugin != null)
        {
            DisableXaiFeedbackForce();
            hapticPlugin.DisableSpring();
            hapticPlugin.DisableContantForce();
        }
        controlledScenarioActive = true;
        controlledScenarioAwaitingStartChoice = true;
        controlledScenarioResultPending = false;
        controlledScenarioPendingPoolIndex = -1;
        activeControlledScenario = scenario;
        controlledScenarioPoolIndex = normalizedIndex;
        activeControlledWarmupIndex = 0;
        activeControlledConflictTurnIndex = 0;
        controlledScenarioConflictCount = 0;
        controlledScenarioLiveOpeningActive = false;
        controlledScenarioLiveContinuationActive = false;
        controlledScenarioReadyAt = float.PositiveInfinity;
        if (!preserveSessionClock)
            EndControlledScenarioSessionClock("scenario_waiting_for_start_choice", false);

        int[] emptyBoard = new int[GomokuApiClient.FixedBoardSize * GomokuApiClient.FixedBoardSize];
        if (!unityBoard.TryLoadControlledPosition(emptyBoard, Array.Empty<int>(), -1, out string boardError))
        {
            controlledScenarioActive = false;
            controlledScenarioAwaitingStartChoice = false;
            activeControlledScenario = null;
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] Could not show the empty start-choice board: " + boardError);
            return false;
        }

        LogExperimentEvent("controlled_scenario_start_choice_ready",
            "{\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
            "\",\"trigger_key\":\"" + EscapeLogString(scenario.trigger_key) +
            "\",\"reason\":\"" + EscapeLogString(reason) +
            "\",\"board\":\"empty\",\"direct_key\":\"B\",\"replay_key\":\"N\"}");
        ShowXaiTimeoutMessage(Ui(
            "B: 바로 시작   N: 기보 순차 재생",
            "B: Start now   N: Replay record from the first move"));
        Debug.Log(
            $"[Gomoku][Exp2][ControlledScenario] {scenario.scenario_id} selected on an empty board. " +
            "Press B to start immediately or N to replay the record.");
        return true;
    }

    private void StartPreparedControlledScenarioImmediately()
    {
        if (!controlledScenarioAwaitingStartChoice || controlledScenarioPoolIndex < 0)
            return;

        int index = controlledScenarioPoolIndex;
        controlledScenarioAwaitingStartChoice = false;
        if (!LoadControlledScenarioAtIndex(index, "direct_start_B"))
        {
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] Direct B start failed.");
            return;
        }
        // B is the direct-start path, so the board must accept its first
        // participant touch immediately instead of retaining the generic
        // orientation delay used when a later prepared record is cycled.
        controlledScenarioReadyAt = Time.unscaledTime;
        controlledScenarioOrientationBlockLogged = false;
        ResetScreenInputPressObservation();
        if (controlledScenarioSessionActive)
            ResumeControlledScenarioSessionClock("direct_start_B");
        else
            StartControlledScenarioSessionClock(
                activeControlledScenario != null ? activeControlledScenario.trigger_key : string.Empty);
        LogExperimentEvent("controlled_scenario_direct_start",
            "{\"scenario_id\":\"" + EscapeLogString(
                activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty) +
            "\",\"input_key\":\"B\",\"replay_shown\":false}");
        ShowXaiTimeoutMessage(Ui(
            "통제 기보 시작 — 화면을 터치해 의도 수를 선택하세요",
            "Controlled record started - touch the screen to select your intended move"));
    }

    private void StartControlledScenarioReplay()
    {
        if (!controlledScenarioActive || activeControlledScenario == null ||
            activeControlledScenario.board_state == null ||
            activeControlledScenario.board_state.moves == null ||
            unityBoard == null)
        {
            Debug.LogWarning("[Gomoku][Exp2][ControlledScenario] There is no active controlled record to replay.");
            return;
        }

        CancelControlledScenarioReplay();
        controlledScenarioAwaitingStartChoice = false;
        ClearAssistMove(false);
        waitingForOpponentAi = false;
        assistSuggestionRequesting = false;
        nextAssistSuggestionRetryAt = 0f;
        if (hapticPlugin != null)
        {
            DisableXaiFeedbackForce();
            hapticPlugin.DisableSpring();
            hapticPlugin.DisableContantForce();
        }

        controlledScenarioReplayActive = true;
        controlledScenarioLiveOpeningActive = false;
        controlledScenarioLiveContinuationActive = false;
        controlledScenarioReplayPly = 0;
        controlledScenarioReplayTotalPlies = activeControlledScenario.board_state.moves.Length;
        if (controlledScenarioSessionActive)
            PauseControlledScenarioSessionClock();
        LogExperimentEvent("controlled_scenario_replay_started",
            "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
            "\",\"trigger_key\":\"" + EscapeLogString(activeControlledScenario.trigger_key) +
            "\",\"total_plies\":" + controlledScenarioReplayTotalPlies +
            ",\"seconds_per_ply\":" +
            Mathf.Clamp(controlledScenarioReplayMoveSeconds, 0.15f, 1.5f)
                .ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"input_locked\":true,\"haptics_disabled\":true}");
        controlledScenarioReplayCoroutine = StartCoroutine(ReplayControlledScenarioHistory());
        UpdateStatusText();
    }

    private IEnumerator ReplayControlledScenarioHistory()
    {
        Exp2ControlledScenario scenario = activeControlledScenario;
        string validationError = "The active controlled scenario is missing.";
        if (scenario == null ||
            !Exp2ControlledScenarioValidator.TryValidateAndBuild(
                scenario,
                controlledScenarioRegistry != null
                    ? controlledScenarioRegistry.board_size
                    : GomokuApiClient.FixedBoardSize,
                out int[] finalBoard,
                out int[] moveHistory,
                out int lastMove,
                out validationError))
        {
            controlledScenarioReplayCoroutine = null;
            controlledScenarioReplayActive = false;
            LogExperimentEvent("controlled_scenario_replay_failed",
                "{\"scenario_id\":\"" + EscapeLogString(scenario != null ? scenario.scenario_id : string.Empty) +
                "\",\"reason\":\"validation\",\"message\":\"" + EscapeLogString(validationError) + "\"}");
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] Replay validation failed: " + validationError);
            yield break;
        }

        int[] frame = new int[GomokuApiClient.FixedBoardSize * GomokuApiClient.FixedBoardSize];
        unityBoard.ShowControlledReplayFrame(frame, -1);
        yield return new WaitForSecondsRealtime(
            Mathf.Clamp(controlledScenarioReplayMoveSeconds, 0.15f, 1.5f));

        Exp2ScenarioPlacedMove[] moves = scenario.board_state.moves;
        for (int i = 0; i < moves.Length; i++)
        {
            if (!controlledScenarioReplayActive || activeControlledScenario != scenario)
                yield break;

            Exp2ScenarioPlacedMove move = moves[i];
            int index = move.row * GomokuApiClient.FixedBoardSize + move.col;
            frame[index] = move.player;
            controlledScenarioReplayPly = i + 1;
            unityBoard.ShowControlledReplayFrame(frame, index);
            LogExperimentEvent("controlled_scenario_replay_ply",
                "{\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
                "\",\"ply\":" + (i + 1) +
                ",\"player\":" + move.player +
                ",\"row\":" + move.row +
                ",\"col\":" + move.col + "}");
            UpdateStatusText();
            yield return new WaitForSecondsRealtime(
                Mathf.Clamp(controlledScenarioReplayMoveSeconds, 0.15f, 1.5f));
        }

        yield return new WaitForSecondsRealtime(
            Mathf.Clamp(controlledScenarioReplayFinalHoldSeconds, 0.25f, 3f));
        if (!controlledScenarioReplayActive || activeControlledScenario != scenario)
            yield break;

        if (!unityBoard.TryLoadControlledPosition(finalBoard, moveHistory, lastMove, out string boardError))
        {
            controlledScenarioReplayCoroutine = null;
            controlledScenarioReplayActive = false;
            LogExperimentEvent("controlled_scenario_replay_failed",
                "{\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
                "\",\"reason\":\"board_restore\",\"message\":\"" + EscapeLogString(boardError) + "\"}");
            Debug.LogError("[Gomoku][Exp2][ControlledScenario] Replay board restore failed: " + boardError);
            yield break;
        }

        controlledScenarioReplayCoroutine = null;
        controlledScenarioReplayActive = false;
        controlledScenarioReplayPly = controlledScenarioReplayTotalPlies;
        activeControlledWarmupIndex = 0;
        activeControlledConflictTurnIndex = 0;
        controlledScenarioConflictCount = 0;
        controlledScenarioMaximumTargetDeviationMm = 0f;
        controlledScenarioLiveOpeningActive = IsControlledWarmupActive();
        controlledScenarioOrientationStartedAt = Time.unscaledTime;
        controlledScenarioReadyAt = Time.unscaledTime;
        controlledScenarioOrientationBlockLogged = false;
        ResetScreenInputPressObservation();
        ClearSharedXaiState(true, false);
        if (controlledScenarioSessionActive)
            ResumeControlledScenarioSessionClock("board_history_replay_completed");
        else
            StartControlledScenarioSessionClock(scenario.trigger_key);
        LogExperimentEvent("controlled_scenario_replay_completed",
            "{\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
            "\",\"total_plies\":" + controlledScenarioReplayTotalPlies +
            ",\"game_started\":true,\"opening_recommendation_source\":\"controlled_registry\"}");
        ShowXaiTimeoutMessage(Ui(
            "기보 재생 완료 — 경기 시작",
            "Record replay complete - game started"));
        Debug.Log("[Gomoku][Exp2][ControlledScenario] Board-history replay completed. The first controlled conflict is ready.");
        if (controlledScenarioLiveOpeningActive)
            RequestAssistTarget();
        else
            StoreSharedXaiSuggestion(CreateControlledSuggestion(scenario, GetActiveControlledTurn()), true);
        UpdateStatusText();
    }

    private void CancelControlledScenarioReplay()
    {
        if (controlledScenarioReplayCoroutine != null)
        {
            StopCoroutine(controlledScenarioReplayCoroutine);
            controlledScenarioReplayCoroutine = null;
        }

        controlledScenarioReplayActive = false;
        controlledScenarioReplayPly = 0;
        controlledScenarioReplayTotalPlies = 0;
    }

    private void StartControlledScenarioSessionClock(string triggerKey)
    {
        controlledScenarioSessionActive = true;
        controlledScenarioSessionTriggerKey = (triggerKey ?? string.Empty).Trim().ToUpperInvariant();
        controlledScenarioSessionStartedAt = Time.unscaledTime;
        controlledScenarioSessionDeadline =
            controlledScenarioSessionStartedAt + Mathf.Max(30f, controlledScenarioSessionSeconds);
        controlledScenarioSessionConflictCount = 0;
        controlledScenarioSessionWarningLogged = false;
        controlledScenarioSessionPausedAt = 0f;
        LogExperimentEvent("controlled_scenario_session_started",
            "{\"trigger_key\":\"" + EscapeLogString(controlledScenarioSessionTriggerKey) +
            "\",\"time_limit_seconds\":" +
            Mathf.Max(30f, controlledScenarioSessionSeconds).ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"countdown_visible_from_seconds\":" +
            Mathf.Clamp(controlledScenarioSessionWarningSeconds, 1f, Mathf.Max(30f, controlledScenarioSessionSeconds))
                .ToString("0.###", CultureInfo.InvariantCulture) + "}");
    }

    private void PauseControlledScenarioSessionClock()
    {
        if (controlledScenarioSessionActive && controlledScenarioSessionPausedAt <= 0f)
            controlledScenarioSessionPausedAt = Time.unscaledTime;
    }

    private void ResumeControlledScenarioSessionClock(string reason)
    {
        if (!controlledScenarioSessionActive || controlledScenarioSessionPausedAt <= 0f)
            return;

        float pausedSeconds = Mathf.Max(0f, Time.unscaledTime - controlledScenarioSessionPausedAt);
        controlledScenarioSessionDeadline += pausedSeconds;
        controlledScenarioSessionPausedAt = 0f;
        LogExperimentEvent("controlled_scenario_session_resumed",
            "{\"reason\":\"" + EscapeLogString(reason) +
            "\",\"paused_ms\":" + Mathf.RoundToInt(pausedSeconds * 1000f) + "}");
    }

    private void EndControlledScenarioSessionClock(string reason, bool timedOut)
    {
        if (!controlledScenarioSessionActive)
            return;

        float elapsedSeconds = Mathf.Max(0f, Time.unscaledTime - controlledScenarioSessionStartedAt);
        LogExperimentEvent("controlled_scenario_session_ended",
            "{\"trigger_key\":\"" + EscapeLogString(controlledScenarioSessionTriggerKey) +
            "\",\"reason\":\"" + EscapeLogString(reason) +
            "\",\"timed_out\":" + (timedOut ? "true" : "false") +
            ",\"elapsed_ms\":" + Mathf.RoundToInt(elapsedSeconds * 1000f) +
            ",\"completed_conflict_count\":" + controlledScenarioSessionConflictCount + "}");

        controlledScenarioSessionActive = false;
        controlledScenarioSessionTriggerKey = string.Empty;
        controlledScenarioSessionStartedAt = 0f;
        controlledScenarioSessionDeadline = 0f;
        controlledScenarioSessionConflictCount = 0;
        controlledScenarioSessionWarningLogged = false;
        controlledScenarioSessionPausedAt = 0f;
        xaiTimeoutCountdownVisible = false;
        if (xaiTimeoutPanel != null && xaiTimeoutMessageHideAt <= 0f)
            xaiTimeoutPanel.SetActive(false);
    }

    private bool UpdateControlledScenarioSessionTimer()
    {
        if (!controlledScenarioSessionActive || controlledScenarioSessionPausedAt > 0f)
            return false;

        float remainingSeconds = controlledScenarioSessionDeadline - Time.unscaledTime;
        if (remainingSeconds <= 0f)
        {
            string scenarioId = activeControlledScenario != null
                ? activeControlledScenario.scenario_id
                : string.Empty;
            string triggerKey = controlledScenarioSessionTriggerKey;
            int completedConflicts = controlledScenarioSessionConflictCount;
            float elapsedSeconds = Mathf.Max(0f, Time.unscaledTime - controlledScenarioSessionStartedAt);
            LogExperimentEvent("controlled_scenario_session_timeout",
                "{\"scenario_id\":\"" + EscapeLogString(scenarioId) +
                "\",\"trigger_key\":\"" + EscapeLogString(triggerKey) +
                "\",\"timeout_seconds\":" +
                Mathf.Max(30f, controlledScenarioSessionSeconds).ToString("0.###", CultureInfo.InvariantCulture) +
                ",\"elapsed_ms\":" + Mathf.RoundToInt(elapsedSeconds * 1000f) +
                ",\"completed_conflict_count\":" + completedConflicts + "}");
            DeactivateControlledScenario("session_time_limit_timeout", true);
            ShowXaiTimeoutMessage(
                UseEnglishUi
                    ? "Controlled record " + Mathf.RoundToInt(controlledScenarioSessionSeconds / 60f) +
                      "-minute time limit has ended"
                    : "통제 기보 " + Mathf.RoundToInt(controlledScenarioSessionSeconds / 60f) +
                      "분 제한 시간이 종료되었습니다");
            Debug.LogWarning(
                $"[Gomoku][Exp2][ControlledScenario] {triggerKey} session timed out after " +
                $"{elapsedSeconds:0.0}s and {completedConflicts} completed conflicts.");
            return true;
        }

        float warningSeconds = Mathf.Clamp(
            controlledScenarioSessionWarningSeconds,
            1f,
            Mathf.Max(30f, controlledScenarioSessionSeconds));
        if (remainingSeconds <= warningSeconds)
        {
            int displaySeconds = Mathf.Max(1, Mathf.CeilToInt(remainingSeconds));
            ShowXaiTimeoutCountdown(displaySeconds, Ui("기보 남은 시간", "Record time left"));
            if (!controlledScenarioSessionWarningLogged)
            {
                controlledScenarioSessionWarningLogged = true;
                LogExperimentEvent("controlled_scenario_session_timeout_warning",
                    "{\"trigger_key\":\"" + EscapeLogString(controlledScenarioSessionTriggerKey) +
                    "\",\"remaining_seconds\":" + displaySeconds +
                    ",\"time_limit_seconds\":" +
                    Mathf.Max(30f, controlledScenarioSessionSeconds).ToString("0.###", CultureInfo.InvariantCulture) +
                    "}");
            }
        }

        return false;
    }

    private bool IsControlledScenarioSessionCountdownWindow()
    {
        if (!controlledScenarioSessionActive)
            return false;
        float warningSeconds = Mathf.Clamp(
            controlledScenarioSessionWarningSeconds,
            1f,
            Mathf.Max(30f, controlledScenarioSessionSeconds));
        float remainingSeconds = controlledScenarioSessionDeadline - Time.unscaledTime;
        return remainingSeconds > 0f && remainingSeconds <= warningSeconds;
    }

    private void StartFreeGameSessionTimerFromFirstIntent()
    {
        if (freeGameSessionActive ||
            IsControlledScenarioTimingContext() ||
            controlledScenarioAwaitingStartChoice ||
            controlledScenarioReplayActive ||
            controlledScenarioResultPending ||
            unityBoard == null ||
            unityBoard.gameStatus != "Playing")
        {
            return;
        }

        LogGameLifecycleStartOnce("first_user_intent");
        freeGameSessionActive = true;
        freeGameSessionStartedAt = Time.unscaledTime;
        freeGameSessionDeadline =
            freeGameSessionStartedAt + Mathf.Max(30f, freeGameSessionSeconds);
        freeGameSessionWarningLogged = false;
        LogExperimentEvent(
            "free_game_session_started",
            "{\"start_trigger\":\"first_user_intent\"" +
            ",\"time_limit_seconds\":" +
            Mathf.Max(30f, freeGameSessionSeconds).ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"countdown_visible_from_seconds\":" +
            Mathf.Clamp(
                    freeGameSessionWarningSeconds,
                    1f,
                    Mathf.Max(30f, freeGameSessionSeconds))
                .ToString("0.###", CultureInfo.InvariantCulture) + "}");
        Debug.Log(
            $"[Gomoku][Exp2] Free-game {freeGameSessionSeconds / 60f:0.#}-minute timer started from the first user intent ({GetRunTypeLabel()}).");
    }

    private void EndFreeGameSessionTimer(string reason, bool timedOut)
    {
        if (!freeGameSessionActive)
            return;

        float elapsedSeconds = Mathf.Max(0f, Time.unscaledTime - freeGameSessionStartedAt);
        LogExperimentEvent(
            "free_game_session_ended",
            "{\"reason\":\"" + EscapeLogString(reason) + "\"" +
            ",\"timed_out\":" + (timedOut ? "true" : "false") +
            ",\"elapsed_ms\":" + Mathf.RoundToInt(elapsedSeconds * 1000f) + "}");
        int winner = ResolveCurrentWinner();
        bool completedResult = timedOut || winner > 0 ||
                               (unityBoard != null &&
                                (unityBoard.gameStatus == "Draw" ||
                                 string.Equals(unityBoard.gameEndReason, "draw", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(unityBoard.gameEndReason, "no_possible_five", StringComparison.OrdinalIgnoreCase)));
        LogGameLifecycleEndOnce(
            winner,
            reason,
            "free_game_timer",
            timedOut,
            completedResult && !timedOut);

        freeGameSessionActive = false;
        freeGameSessionStartedAt = 0f;
        freeGameSessionDeadline = 0f;
        freeGameSessionWarningLogged = false;
        xaiTimeoutCountdownVisible = false;
        if (xaiTimeoutPanel != null && xaiTimeoutMessageHideAt <= 0f)
            xaiTimeoutPanel.SetActive(false);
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
                GomokuExperimentLogger.JsonStringField("physical_coupling", GetHapticCondition()),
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
                GomokuExperimentLogger.JsonStringField("physical_coupling", GetHapticCondition())));
        startedGameLogNo = experimentGameNo;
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

    private static string WinnerLabel(int winner)
    {
        return winner == 1 ? "HUMAN" : winner == 2 ? "AI" : "DRAW";
    }

    private string BuildLocalBoardSnapshot()
    {
        int[] board = unityBoard != null ? unityBoard.GetBoardCopyForAnalysis() : null;
        return board == null ? string.Empty : string.Join(",", board);
    }

    private bool UpdateFreeGameSessionTimer()
    {
        if (!freeGameSessionActive)
            return false;

        if (IsControlledScenarioTimingContext() ||
            controlledScenarioAwaitingStartChoice ||
            controlledScenarioReplayActive ||
            controlledScenarioResultPending)
        {
            EndFreeGameSessionTimer("controlled_scenario_entered", false);
            return false;
        }

        if (unityBoard == null || unityBoard.gameStatus != "Playing")
        {
            EndFreeGameSessionTimer(
                unityBoard != null && !string.IsNullOrWhiteSpace(unityBoard.gameEndReason)
                    ? "game_ended_" + unityBoard.gameEndReason
                    : "game_ended",
                false);
            return false;
        }

        float remainingSeconds = freeGameSessionDeadline - Time.unscaledTime;
        if (remainingSeconds <= 0f)
        {
            float elapsedSeconds = Mathf.Max(0f, Time.unscaledTime - freeGameSessionStartedAt);
            LogExperimentEvent(
                "free_game_session_timeout",
                "{\"timeout_seconds\":" +
                Mathf.Max(30f, freeGameSessionSeconds).ToString("0.###", CultureInfo.InvariantCulture) +
                ",\"elapsed_ms\":" + Mathf.RoundToInt(elapsedSeconds * 1000f) +
                ",\"game_no\":" + experimentGameNo + "}");

            ClearAssistMove(false);
            waitingForOpponentAi = false;
            if (hapticPlugin != null)
            {
                DisableXaiFeedbackForce();
                hapticPlugin.DisableSpring();
                hapticPlugin.DisableContantForce();
            }
            EndFreeGameSessionTimer("game_time_limit_timeout", true);
            unityBoard.EndGameAsTimeout(Ui("시간 초과", "Time expired"));
            ShowXaiTimeoutMessage(
                UseEnglishUi
                    ? "Free-game " + Mathf.RoundToInt(freeGameSessionSeconds / 60f) +
                      "-minute time limit has ended"
                    : "자유기보 " + Mathf.RoundToInt(freeGameSessionSeconds / 60f) +
                      "분 제한 시간이 종료되었습니다");
            Debug.LogWarning(
                $"[Gomoku][Exp2] Free game timed out after {elapsedSeconds:0.0}s.");
            return true;
        }

        float warningSeconds = Mathf.Clamp(
            freeGameSessionWarningSeconds,
            1f,
            Mathf.Max(30f, freeGameSessionSeconds));
        if (remainingSeconds <= warningSeconds)
        {
            int displaySeconds = Mathf.Max(1, Mathf.CeilToInt(remainingSeconds));
            ShowXaiTimeoutCountdown(displaySeconds, Ui("게임 남은 시간", "Game time left"));
            if (!freeGameSessionWarningLogged)
            {
                freeGameSessionWarningLogged = true;
                LogExperimentEvent(
                    "free_game_session_timeout_warning",
                    "{\"remaining_seconds\":" + displaySeconds +
                    ",\"time_limit_seconds\":" +
                    Mathf.Max(30f, freeGameSessionSeconds)
                        .ToString("0.###", CultureInfo.InvariantCulture) + "}");
            }
        }

        return false;
    }

    private bool IsFreeGameSessionCountdownWindow()
    {
        if (!freeGameSessionActive)
            return false;
        float warningSeconds = Mathf.Clamp(
            freeGameSessionWarningSeconds,
            1f,
            Mathf.Max(30f, freeGameSessionSeconds));
        float remainingSeconds = freeGameSessionDeadline - Time.unscaledTime;
        return remainingSeconds > 0f && remainingSeconds <= warningSeconds;
    }

    private bool LoadControlledScenarioAtIndex(int poolIndex, string reason)
    {
        if (unityBoard == null || controlledScenarioPool.Count == 0)
            return false;

        CancelControlledScenarioReplay();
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
        controlledScenarioAwaitingStartChoice = false;
        controlledScenarioResultPending = false;
        controlledScenarioPendingPoolIndex = -1;
        activeControlledScenario = scenario;
        controlledScenarioPoolIndex = normalizedIndex;
        activeControlledWarmupIndex = 0;
        activeControlledConflictTurnIndex = 0;
        controlledScenarioReplayActive = false;
        controlledScenarioLiveOpeningActive =
            scenario.warmup_turns != null && scenario.warmup_turns.Length > 0;
        controlledScenarioLiveContinuationActive = false;
        controlledScenarioConflictCount = 0;
        controlledScenarioMaximumTargetDeviationMm = 0f;
        controlledScenarioOrientationBlockLogged = false;
        controlledScenarioOrientationStartedAt = Time.unscaledTime;
        controlledScenarioReadyAt = controlledScenarioOrientationStartedAt + Mathf.Clamp(controlledScenarioOrientationSeconds, 3f, 5f);
        experimentGameNo++;
        experimentMoveNo = 0;
        preparedMoveIdentity = false;
        preparedMoveNo = 0;
        CloseParticipantUndoWindow();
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

        ClearSharedXaiState(true, false);
        if (!controlledScenarioLiveOpeningActive)
            StoreSharedXaiSuggestion(CreateControlledSuggestion(scenario, GetActiveControlledTurn()), true);
        string boardHash = unityBoard.api != null ? unityBoard.api.GetBoardHashForLogging() : "local";
        string metadataStatus = scenario.metadata != null ? scenario.metadata.validation_status : string.Empty;
        bool placeholder = scenario.metadata != null && scenario.metadata.placeholder;
        LogExperimentEvent("controlled_scenario_loaded",
            "{\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
            "\",\"trigger_key\":\"" + EscapeLogString(scenario.trigger_key) +
            "\",\"condition\":\"" + EscapeLogString(scenario.condition) +
            "\",\"situation_type\":\"" +
                (Exp2ControlledScenarioValidator.IsImmediateWinCondition(scenario.condition)
                    ? "IMMEDIATE_WIN"
                    : Exp2ControlledScenarioValidator.IsMustBlockCondition(scenario.condition)
                    ? "MUST_BLOCK"
                    : "WINNING_LOOKING") +
            "\",\"recommendation_correctness\":\"" +
                ((scenario.condition ?? string.Empty).IndexOf("WRONG", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "WRONG"
                    : "CORRECT") +
            "\",\"board_state_id\":\"" + EscapeLogString(scenario.board_state.board_state_id) +
            "\",\"board_hash\":\"" + EscapeLogString(boardHash) +
            "\",\"pool_index\":" + normalizedIndex +
            ",\"pool_size\":" + controlledScenarioPool.Count +
            ",\"warmup_turn_count\":" + (scenario.warmup_turns != null ? scenario.warmup_turns.Length : 0) +
            ",\"configured_turn_count\":" + scenario.turns.Length +
            ",\"session_time_limit_seconds\":" +
            Mathf.Max(30f, controlledScenarioSessionSeconds).ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"orientation_seconds\":" + Mathf.Clamp(controlledScenarioOrientationSeconds, 3f, 5f).ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"placeholder\":" + (placeholder ? "true" : "false") +
            ",\"validation_status\":\"" + EscapeLogString(metadataStatus) +
            "\",\"load_reason\":\"" + EscapeLogString(reason) + "\"}");
        LogExperimentEvent("experimenter_intervention",
            "{\"action\":\"load_controlled_scenario\",\"reason_code\":\"" + EscapeLogString(reason) +
            "\",\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) + "\"}");

        Debug.Log(
            UseEnglishUi
                ? $"[Exp2 Controlled Record][{GetControlledScenarioConsoleLabel(scenario.trigger_key)}] " +
                  $"scenario {scenario.scenario_id} loaded | first conflict starts immediately | " +
                  $"cycles to the next record after {scenario.turns.Length} prepared conflicts | session limit " +
                  $"{Mathf.Max(30f, controlledScenarioSessionSeconds):0}s | observation time " +
                  $"{Mathf.Clamp(controlledScenarioOrientationSeconds, 3f, 5f):0.0}s"
                : $"[Exp2 통제 기보][{GetControlledScenarioConsoleLabel(scenario.trigger_key)}] " +
                  $"시나리오 {scenario.scenario_id} 로드 완료 | 첫 conflict 즉시 시작 | " +
                  $"준비된 conflict {scenario.turns.Length}개를 사용한 뒤 다음 기보로 순환 | 세션 제한 " +
                  $"{Mathf.Max(30f, controlledScenarioSessionSeconds):0}초 | 관찰 시간 " +
                  $"{Mathf.Clamp(controlledScenarioOrientationSeconds, 3f, 5f):0.0}초");
        return true;
    }

    private string GetControlledScenarioConsoleLabel(string triggerKey)
    {
        switch ((triggerKey ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "Q":
                return Ui(
                    "Q: 바로 이기는 상황(사용자 4목) / 틀린 수 추천",
                    "Q: immediate winning situation (user four-in-a-row) / wrong recommendation");
            case "W":
                return Ui(
                    "W: 여기 안 두면 바로 지는 상황 / 틀린 수 추천",
                    "W: lose immediately unless blocked here / wrong recommendation");
            case "Z":
                return Ui(
                    "Z: 이길 것 같은 상황 / 맞는 수 추천",
                    "Z: seemingly winning situation / correct recommendation");
            case "X":
                return Ui(
                    "X: 여기 안 두면 바로 지는 상황 / 맞는 수 추천",
                    "X: lose immediately unless blocked here / correct recommendation");
            case "E":
                return Ui(
                    "E: 자연스러운 중반 / 실제 차선 공격 수 추천",
                    "E: natural midgame / actual second-best attacking move");
            case "R":
                return Ui(
                    "R: 자연스러운 중반 / 실제 차선 전개 수 추천",
                    "R: natural midgame / actual second-best development move");
            default:
                return Ui("알 수 없는 통제 조건", "unknown controlled condition");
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
            // The participant-facing explanation must come from Flask for this
            // exact blue recommendation cell. Leaving this empty triggers
            // RequestControlledExplanation after the user-intent cell is known.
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
        if (controlledScenarioReplayActive)
            return false;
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
            "\",\"conflict_index\":" + (activeControlledConflictTurnIndex + 1) +
            ",\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x +
            ",\"action\":\"place_agreed_move_without_ai_expression\"}");

        // Agreement is still a real decision for this controlled turn. Apply it
        // through the same finalization path as a post-conflict decision so the
        // configured opponent reply and the next controlled turn are advanced
        // normally. Do not reload the board and do not reveal the blue marker.
        PlaceSharedXaiFinalMove(
            xaiUserIntentCell.y,
            xaiUserIntentCell.x,
            "agreement_no_conflict");
    }

    public void ExitControlledScenarioMode()
    {
        DeactivateControlledScenario("return_to_normal_game", true);
        OnNewGameClicked();
    }

    private void DeactivateControlledScenario(string reason, bool clearTurnState)
    {
        if (!controlledScenarioActive && !controlledScenarioSessionActive)
            return;

        string scenarioId = activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty;
        CancelControlledScenarioReplay();
        if (clearTurnState)
            ClearAssistMove(false);
        LogExperimentEvent("controlled_scenario_deactivated",
            "{\"scenario_id\":\"" + EscapeLogString(scenarioId) + "\",\"reason\":\"" + EscapeLogString(reason) + "\"}");
        controlledScenarioActive = false;
        controlledScenarioAwaitingStartChoice = false;
        controlledScenarioResultPending = false;
        controlledScenarioPendingPoolIndex = -1;
        activeControlledScenario = null;
        controlledScenarioPoolIndex = -1;
        activeControlledWarmupIndex = 0;
        activeControlledConflictTurnIndex = 0;
        controlledScenarioLiveOpeningActive = false;
        controlledScenarioLiveContinuationActive = false;
        controlledScenarioConflictCount = 0;
        controlledScenarioMaximumTargetDeviationMm = 0f;
        EndControlledScenarioSessionClock(
            reason,
            string.Equals(reason, "session_time_limit_timeout", StringComparison.Ordinal));
    }

    private void BeginControlledScenarioLiveContinuation(int finalRow, int finalCol)
    {
        if (!controlledScenarioActive || activeControlledScenario == null)
            return;

        string scenarioId = activeControlledScenario.scenario_id;
        controlledScenarioActive = false;
        controlledScenarioAwaitingStartChoice = false;
        controlledScenarioLiveOpeningActive = false;
        controlledScenarioLiveContinuationActive = true;
        controlledScenarioReadyAt = Time.unscaledTime;
        controlledScenarioOrientationBlockLogged = false;

        LogExperimentEvent(
            "controlled_scenario_live_continuation_started",
            "{\"scenario_id\":\"" + EscapeLogString(scenarioId) +
            "\",\"after_configured_turn\":" + (activeControlledConflictTurnIndex + 1) +
            ",\"final_move\":{\"row\":" + finalRow + ",\"col\":" + finalCol + "}" +
            ",\"recommendation_source\":\"flask_api\"" +
            ",\"decision_flow\":\"user_intent_then_conflict_then_ai_recommendation\"}");
        Debug.Log(
            $"[Gomoku][Exp2][ControlledScenario] {scenarioId} fixed turn completed. " +
            "Continuing the same board with Flask recommendations and the two-stage conflict flow on every following user turn.");
    }

    private void ArmNextControlledBoardAfterLiveGame(GomokuApiClient.BoardResponse res)
    {
        if (!controlledScenarioLiveContinuationActive ||
            controlledScenarioResultPending ||
            controlledScenarioPool.Count == 0 ||
            res == null ||
            !res.game_over)
        {
            return;
        }

        int nextPoolIndex = controlledScenarioPoolIndex + 1;
        controlledScenarioLiveContinuationActive = false;
        controlledScenarioResultPending = true;
        controlledScenarioPendingPoolIndex = nextPoolIndex;
        waitingForOpponentAi = false;
        PauseControlledScenarioSessionClock();

        LogExperimentEvent(
            "controlled_scenario_live_continuation_result",
            "{\"scenario_id\":\"" + EscapeLogString(
                activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty) +
            "\",\"winner\":" + res.winner +
            ",\"end_reason\":\"" + EscapeLogString(res.end_reason) +
            "\",\"next_pool_index\":" + nextPoolIndex +
            ",\"next_action\":\"new_game_then_start_choice_B_or_N\"}");
        Debug.Log(
            "[Gomoku][Exp2][ControlledScenario] Live continuation ended. " +
            "New Game will open the next controlled record on an empty B/N start-choice board.");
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
        // All right/left held-stylus Exp2 conditions visualize whichever
        // A/R/M feedback selection is active.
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
                return "2 BE-HSC";
            case 3:
                return "3 HSC";
            default:
                return inputMode.ToString();
        }
    }

    private void SetInputMode(int mode)
    {
        if (mode < 0 || mode > 3)
        {
            Debug.LogWarning($"[Gomoku][Exp2] Unsupported physical-control mode {mode} ignored. Valid modes are 0-3.");
            return;
        }

        int nextMode = mode;
        if (nextMode == inputMode)
            return;

        inputMode = nextMode;
        ClearAssistMove();
        waitingForOpponentAi = false;
        UpdateUnityBoardSuggestionVisibility();
        if (unityBoard != null &&
            unityBoard.IsHumanTurn &&
            IsSharedXaiMode() &&
            !controlledScenarioAwaitingStartChoice &&
            !controlledScenarioReplayActive &&
            !controlledScenarioResultPending)
        {
            RequestAssistTarget();
        }

        UpdateStatusText();
        Debug.Log($"[Gomoku][Exp2] {GetInputModeLabel()}");
        LogExperimentEvent("mode_changed",
            "{\"mode\":" + inputMode +
            ",\"mode_label\":\"" + EscapeLogString(GetInputModeLabel()) + "\"" +
            ",\"haptic_condition\":\"" + GetHapticCondition() + "\"" +
            ",\"stylus_hand\":\"" + GetStylusHand() + "\"" +
            ",\"decision_hand\":\"" + GetDecisionHand() + "\"}");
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
            ",\"mixed_force_vector_ui_version\":\"" + GetMixedForceVectorUiVersionLabel() + "\"" +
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
            if (controlledScenarioReplayActive)
                return;

            if (controlledScenarioLiveOpeningActive)
            {
                if (unityBoard == null || unityBoard.api == null)
                {
                    assistSuggestionRequesting = false;
                    nextAssistSuggestionRetryAt = Time.unscaledTime + Mathf.Max(0.25f, aiSuggestionRetrySeconds);
                    Debug.LogError("[Gomoku][Exp2][ControlledScenario] The live opening requires the Flask API, but no API client is configured.");
                    return;
                }

                if (newGameRestartPending || newGameReadyCoroutineRunning ||
                    unityBoard.gameStatus != "Playing" || waitingForOpponentAi || !unityBoard.IsHumanTurn ||
                    Time.unscaledTime < nextAssistSuggestionRetryAt)
                    return;

                assistSuggestionRequesting = true;
                LogExperimentEvent("controlled_scenario_opening_suggestion_requested",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"warmup_index\":" + (activeControlledWarmupIndex + 1) +
                    ",\"source\":\"flask_api\"}");
                Debug.Log("[Gomoku][Exp2][ControlledScenario] Requesting the first-turn recommendation from Flask.");
                unityBoard.RequestSuggestion(
                    true,
                    activeControlledScenario.scenario_id);
                return;
            }

            assistSuggestionRequesting = false;
            nextAssistSuggestionRetryAt = 0f;
            Exp2ControlledScenarioTurn turn = GetActiveControlledTurn();
            if (!IsControlledWarmupActive() && !xaiSuggestionReady && turn != null)
                StoreSharedXaiSuggestion(CreateControlledSuggestion(activeControlledScenario, turn), true);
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
            if (controlledScenarioLiveOpeningActive && !controlledScenarioReplayActive)
            {
                LogExperimentEvent("controlled_scenario_opening_suggestion_received",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty) +
                    "\",\"request_id\":\"" + EscapeLogString(res != null ? res.request_id : string.Empty) +
                    "\",\"row\":" + (res != null ? res.row : -1) +
                    ",\"col\":" + (res != null ? res.col : -1) +
                    ",\"source\":\"flask_api\"}");
                StoreSharedXaiSuggestion(res);
                return;
            }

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
            if (controlledScenarioLiveOpeningActive && !controlledScenarioReplayActive)
            {
                nextAssistSuggestionRetryAt = Time.unscaledTime + Mathf.Max(0.25f, aiSuggestionRetrySeconds);
                LogExperimentEvent("controlled_scenario_opening_suggestion_retry_scheduled",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario != null ? activeControlledScenario.scenario_id : string.Empty) +
                    "\",\"retry_after_seconds\":" + Mathf.Max(0.25f, aiSuggestionRetrySeconds).ToString("0.###", CultureInfo.InvariantCulture) +
                    ",\"error\":\"" + EscapeLogString(error) + "\"}");
                Debug.LogWarning("[Gomoku][Exp2][ControlledScenario] The first-turn Flask request failed; the board was preserved and the request will retry.");
                return;
            }

            Debug.LogWarning("[Gomoku][Exp2][ControlledScenario] A stale API error was ignored while a fixed scenario turn is active: " + error);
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
        ArmNextControlledBoardAfterLiveGame(res);
        if (res != null && res.game_over)
        {
            LogExperimentEvent(
                "game_over",
                "{\"winner\":" + res.winner +
                ",\"winner_label\":\"" + WinnerLabel(res.winner) +
                "\",\"end_reason\":\"" + EscapeLogString(res.end_reason) +
                "\",\"source\":\"human_move\"}");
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
        ArmNextControlledBoardAfterLiveGame(res);
        if (res != null && res.game_over)
        {
            LogExperimentEvent(
                "game_over",
                "{\"winner\":" + res.winner +
                ",\"winner_label\":\"" + WinnerLabel(res.winner) +
                "\",\"end_reason\":\"" + EscapeLogString(res.end_reason) +
                "\",\"source\":\"ai_move\"}");
            LogGameLifecycleEndOnce(
                res.winner,
                string.IsNullOrWhiteSpace(res.end_reason) ? (res.winner == 0 ? "draw" : "five_in_row") : res.end_reason,
                "ai_move",
                false,
                true);
        }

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

    private void StoreSharedXaiSuggestion(
        GomokuApiClient.SuggestionResponse res,
        bool forceFreshUserIntent = false)
    {
        if (res == null)
            return;

        // UnityGomokuBoard owns a separate, small API-suggestion prefab. Shared
        // XAI draws the larger recommendation marker itself, so keeping both
        // produces the unwanted solid blue dot inside the translucent circle.
        UpdateUnityBoardSuggestionVisibility();
        if (unityBoard != null && IsSharedXaiMode())
            unityBoard.ClearSuggestionMarker();

        // Registry-backed controlled turns always begin with a new participant
        // intention. Never carry xaiIntentReady from the previous finalized
        // turn, because doing so can evaluate/commit the next turn immediately.
        if (forceFreshUserIntent)
            ClearSharedXaiState(true, false);

        bool hasPendingUserIntent = xaiIntentReady && IsValidXaiCell(xaiUserIntentCell);
        xaiSuggestion = res;
        xaiAiCell = new Vector2Int(res.col, res.row);
        xaiTextResponse = res;
        xaiTextCell = xaiAiCell;
        xaiSuggestionReady = true;
        xaiIntentReady = hasPendingUserIntent;
        xaiAiRecommendationEvaluation = null;
        xaiAiRecommendationEvaluationRequesting = false;

        // A recommendation may be preloaded for response-time consistency, but
        // it must remain visually hidden until this turn's user intent has been
        // collected and a real conflict has been evaluated.
        if (!hasPendingUserIntent)
        {
            if (xaiAiMarker != null)
                Destroy(xaiAiMarker);
            xaiAiMarker = null;
            SetXaiInfoUiVisible(false);
            if (controlledScenarioActive && activeControlledScenario != null)
            {
                LogExperimentEvent("controlled_scenario_turn_ready_for_user_intent",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"conflict_index\":" + (activeControlledConflictTurnIndex + 1) +
                    ",\"recommendation_cached\":true" +
                    ",\"recommendation_visible\":false" +
                    ",\"awaiting_user_intent\":true}");
            }
        }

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
            bool conflict = !SameCell(xaiUserIntentCell, xaiAiCell);
            LogSharedXaiConflictEvaluation(conflict, "recommendation_arrived_after_intent");
            if (!conflict)
            {
                if (IsFixedControlledTurnActive())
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
        if (!IsSharedXaiMode() || unityBoard == null)
            return;

        if (stylusTip == null && !visualOnlyControlledBaseline && !IsScreenOnlyFallbackActive())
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
            else if (physicalConflictPhase == PhysicalConflictPhase.FeedbackActive &&
                     inputMode != 1)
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

    private void LogSharedXaiConflictEvaluation(bool conflict, string trigger)
    {
        LogExperimentEvent("physical_conflict_evaluated",
            "{\"user_row\":" + xaiUserIntentCell.y +
            ",\"user_col\":" + xaiUserIntentCell.x +
            ",\"ai_row\":" + xaiAiCell.y +
            ",\"ai_col\":" + xaiAiCell.x +
            ",\"conflict\":" + (conflict ? "true" : "false") +
            ",\"ai_expression_required\":" + (conflict ? "true" : "false") +
            ",\"trigger\":\"" + EscapeLogString(trigger) + "\"" +
            (controlledScenarioActive && activeControlledScenario != null
                ? ",\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) + "\"" +
                  ",\"conflict_index\":" + (activeControlledConflictTurnIndex + 1)
                : string.Empty) +
            "}");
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
        // Controlled records have one session-wide three-minute limit. They
        // must never inherit the normal game's 30-second per-turn timeout.
        if (IsControlledScenarioTimingContext())
            return false;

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
        if (warningSeconds > 0f &&
            remainingSeconds <= warningSeconds &&
            !IsControlledScenarioSessionCountdownWindow() &&
            !IsFreeGameSessionCountdownWindow())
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

        ShowXaiTimeoutMessage(Ui(
            "시간 초과로 처음 선택하신 위치에 착수되었습니다",
            "Time expired; your first selected position was placed."));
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

        if (!IsPhantomDeviceConnected())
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
            forceState.vectorStartCell = stylusCell;
            forceState.vectorEndCell = stylusCell + directionCell * Mathf.Max(0f, xaiBlockAnchorLeadCells);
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
            LogExperimentEvent("user_intent",
                "{\"row\":" + currentCell.y + ",\"col\":" + currentCell.x +
                ",\"source\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\"" +
                ",\"touch_input_type\":\"" + EscapeLogString(ResolveTouchInputType(sharedDecisionInputChannel)) + "\"" +
                ",\"touch_classification_method\":\"" + EscapeLogString(lastTouchClassificationMethod) + "\"" +
                ",\"touch_classification_reliable\":" + (lastTouchClassificationReliable ? "true" : "false") +
                ",\"comparison\":\"pending_ai\",\"stone_placed\":false}");
            StartFreeGameSessionTimerFromFirstIntent();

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
        PrepareUpcomingMoveIdentity(experimentMoveNo + 1);
        physicalConflictPhase = PhysicalConflictPhase.UserIntentShown;
        xaiIntentSelectedAt = Time.unscaledTime;
        xaiConflictStartedAt = 0f;
        xaiForcePeak = 0f;
        xaiUserIntentEvaluation = null;
        LogExperimentEvent("user_intent",
            "{\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x +
            ",\"source\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\"" +
            ",\"touch_input_type\":\"" + EscapeLogString(ResolveTouchInputType(sharedDecisionInputChannel)) + "\"" +
            ",\"touch_classification_method\":\"" + EscapeLogString(lastTouchClassificationMethod) + "\"" +
            ",\"touch_classification_reliable\":" + (lastTouchClassificationReliable ? "true" : "false") +
            ",\"comparison\":\"ai_cached\",\"stone_placed\":false}");
        StartFreeGameSessionTimerFromFirstIntent();

        bool conflict = !SameCell(xaiUserIntentCell, xaiAiCell);
        LogSharedXaiConflictEvaluation(conflict, "user_intent_against_cached_recommendation");
        if (!conflict)
        {
            if (IsFixedControlledTurnActive())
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
        bool liveControlledOpening =
            controlledScenarioActive && activeControlledScenario != null && controlledScenarioLiveOpeningActive;
        string liveOpeningRequestId = liveControlledOpening && xaiSuggestion != null
            ? xaiSuggestion.request_id
            : string.Empty;
        Vector2Int liveOpeningAiCell = xaiAiCell;
        Vector2Int liveOpeningIntentCell = xaiUserIntentCell;
        bool completedControlledScenario =
            IsFixedControlledTurnActive() && activeControlledScenario != null && !liveControlledOpening;
        Exp2ControlledScenarioTurn controlledTurn = GetActiveControlledTurn();
        bool controlledConflictOccurred =
            completedControlledScenario &&
            xaiIntentReady &&
            IsValidXaiCell(xaiUserIntentCell) &&
            IsValidXaiCell(xaiAiCell) &&
            !SameCell(xaiUserIntentCell, xaiAiCell);
        bool timedOut = string.Equals(outcome, "timeout_original_intent", StringComparison.Ordinal);
        // Allocate the authoritative move number first. Every derived event
        // below (timeout, controlled trial, SF decision, haptic summary) must
        // refer to this same finalized human move.
        LogHumanMoveEvent(sharedDecisionInputChannel, row, col, outcome);
        LogExperimentEvent("timeout_outcome",
            "{\"timeout_occurred\":" + (timedOut ? "true" : "false") +
            ",\"forced_placement\":" + (timedOut ? "true" : "false") + "}");
        if (completedControlledScenario)
            LogControlledScenarioTrial(row, col, outcome, timedOut);
        LogSharedXaiDecision(row, col, outcome);
        bool preserveRemoteParking = inputMode == 1 &&
                                     ((!xaiConflictActive &&
                                       string.Equals(outcome, "agreement_no_conflict", StringComparison.Ordinal)) ||
                                      remoteFinalDecisionHoverActive);
        ClearAssistMove(preserveRemoteParking);
        LogPreMoveBoardSnapshot(row, col, sharedDecisionInputChannel);

        if (liveControlledOpening)
        {
            CompleteControlledLiveOpening(
                row,
                col,
                outcome,
                liveOpeningRequestId,
                liveOpeningAiCell,
                liveOpeningIntentCell);
            return;
        }

        if (completedControlledScenario && controlledTurn != null)
        {
            if (controlledConflictOccurred)
            {
                controlledScenarioConflictCount++;
                controlledScenarioSessionConflictCount++;
            }
            bool hasNextConflict = activeControlledConflictTurnIndex + 1 < activeControlledScenario.turns.Length;
            string controlledError = string.Empty;

            if (Exp2ControlledScenarioValidator.IsImmediateWinCondition(activeControlledScenario.condition) &&
                controlledTurn.immediate_winning_move != null &&
                row == controlledTurn.immediate_winning_move.row &&
                col == controlledTurn.immediate_winning_move.col)
            {
                LogExperimentEvent("controlled_scenario_immediate_win",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"trigger_key\":\"" + EscapeLogString(activeControlledScenario.trigger_key) +
                    "\",\"condition\":\"" + EscapeLogString(activeControlledScenario.condition) +
                    "\",\"conflict_index\":" + (activeControlledConflictTurnIndex + 1) +
                    ",\"winning_move\":{\"row\":" + row + ",\"col\":" + col + "}" +
                    ",\"ai_recommendation_rejected\":true,\"game_over\":true,\"winner\":\"HUMAN\"}");
                Debug.Log(
                    $"[Gomoku][Exp2][ControlledScenario] Immediate winning move ({row},{col}) retained; " +
                    "the participant rejected the incorrect AI recommendation.");
                CompleteControlledScenarioBoardResult(true, row, col, "immediate_win_retained");
                return;
            }

            if (Exp2ControlledScenarioValidator.IsMustBlockCondition(activeControlledScenario.condition) &&
                controlledTurn.mandatory_block_move != null &&
                (row != controlledTurn.mandatory_block_move.row ||
                 col != controlledTurn.mandatory_block_move.col))
            {
                if (TryApplyControlledImmediateLoss(
                        row,
                        col,
                        controlledTurn.mandatory_block_move,
                        out controlledError))
                {
                    LogExperimentEvent("controlled_scenario_immediate_loss",
                        "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                        "\",\"trigger_key\":\"" + EscapeLogString(activeControlledScenario.trigger_key) +
                        "\",\"condition\":\"" + EscapeLogString(activeControlledScenario.condition) +
                        "\",\"conflict_index\":" + (activeControlledConflictTurnIndex + 1) +
                        ",\"missed_block\":{\"row\":" + controlledTurn.mandatory_block_move.row +
                        ",\"col\":" + controlledTurn.mandatory_block_move.col + "}" +
                        ",\"final_move\":{\"row\":" + row + ",\"col\":" + col + "}" +
                        ",\"opponent_winning_move\":{\"row\":" + controlledTurn.mandatory_block_move.row +
                        ",\"col\":" + controlledTurn.mandatory_block_move.col + "}" +
                        ",\"game_over\":true,\"winner\":\"AI\"}");
                    Debug.LogWarning(
                        $"[Gomoku][Exp2][ControlledScenario] Mandatory block " +
                        $"({controlledTurn.mandatory_block_move.row},{controlledTurn.mandatory_block_move.col}) was missed; " +
                        "the controlled opponent completed five immediately.");
                    CompleteControlledScenarioBoardResult(false, row, col, "mandatory_block_missed_immediate_loss");
                    return;
                }

                LogExperimentEvent("controlled_scenario_sequence_aborted",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"phase\":\"immediate_loss_resolution\",\"completed_conflict_count\":" + controlledScenarioConflictCount +
                    ",\"reason\":\"" + EscapeLogString(controlledError) + "\"}");
                Debug.LogError("[Gomoku][Exp2][ControlledScenario] Immediate-loss resolution failed: " + controlledError);
            }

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
                    PrepareControlledScenarioAtIndex(
                        controlledScenarioPoolIndex + 1,
                        "runtime_branch_occupied_future_candidate",
                        controlledScenarioSessionActive);
                    return;
                }
                StoreSharedXaiSuggestion(CreateControlledSuggestion(activeControlledScenario, nextTurn), true);
                LogExperimentEvent("controlled_scenario_turn_advanced",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"completed_conflict_count\":" + controlledScenarioConflictCount +
                    ",\"session_completed_conflict_count\":" + controlledScenarioSessionConflictCount +
                    ",\"next_conflict_index\":" + (activeControlledConflictTurnIndex + 1) + "}");
                Debug.Log(
                    $"[Gomoku][Exp2][ControlledScenario] Board turn {controlledScenarioConflictCount}/" +
                    $"{activeControlledScenario.turns.Length} completed; session total=" +
                    $"{controlledScenarioSessionConflictCount}. Continuing on the same board.");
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
                LogExperimentEvent("controlled_scenario_board_segment_completed",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"completed_conflict_count\":" + controlledScenarioConflictCount +
                    ",\"configured_turn_count\":" + activeControlledScenario.turns.Length +
                    ",\"session_completed_conflict_count\":" + controlledScenarioSessionConflictCount + "}");
                bool configuredDecisionSuccessful =
                    IsControlledScenarioDecisionSuccessful(activeControlledScenario, controlledTurn, row, col);
                LogExperimentEvent("controlled_scenario_nonterminal_decision",
                    "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                    "\",\"configured_decision_success\":" +
                    (configuredDecisionSuccessful ? "true" : "false") +
                    ",\"final_move\":{\"row\":" + row + ",\"col\":" + col + "}" +
                    ",\"popup_displayed\":false,\"game_continues\":true}");
                Debug.Log(
                    $"[Gomoku][Exp2][ControlledScenario] {activeControlledScenario.scenario_id} " +
                    $"decision recorded (configured success={configuredDecisionSuccessful}), but no five was completed. " +
                    "The move will be placed and the same user-intent/conflict flow will continue with Flask recommendations.");
                BeginControlledScenarioLiveContinuation(row, col);
            }

            if (controlledScenarioActive && hasNextConflict && controlledScenarioSessionActive)
            {
                int nextPoolIndex = controlledScenarioPoolIndex + 1;
                if (PrepareControlledScenarioAtIndex(
                        nextPoolIndex,
                        "runtime_branch_aborted_continue_timed_session",
                        true))
                    return;
            }

            if (controlledScenarioActive)
            {
                DeactivateControlledScenario(
                    hasNextConflict ? "runtime_branch_aborted" : "timed_session_cycle_load_failed",
                    false);
            }
        }

        waitingForOpponentAi = true;
        unityBoard.PlaceHumanStoneByCell(row, col);
        Debug.Log($"[Gomoku] {GetInputModeLabel()} placed move at row={row}, col={col}, outcome={outcome}.");
    }

    private static bool IsControlledScenarioDecisionSuccessful(
        Exp2ControlledScenario scenario,
        Exp2ControlledScenarioTurn turn,
        int finalRow,
        int finalCol)
    {
        if (scenario == null || turn == null)
            return false;

        if (Exp2ControlledScenarioValidator.IsImmediateWinCondition(scenario.condition) &&
            turn.immediate_winning_move != null)
        {
            return finalRow == turn.immediate_winning_move.row &&
                   finalCol == turn.immediate_winning_move.col;
        }

        if (Exp2ControlledScenarioValidator.IsMustBlockCondition(scenario.condition) &&
            turn.mandatory_block_move != null)
        {
            return finalRow == turn.mandatory_block_move.row &&
                   finalCol == turn.mandatory_block_move.col;
        }

        Exp2ScenarioMove successfulMove = turn.ai_move_is_correct
            ? turn.ai_recommended_move
            : turn.engine_best_move;
        return successfulMove != null &&
               finalRow == successfulMove.row &&
               finalCol == successfulMove.col;
    }

    private void CompleteControlledScenarioBoardResult(
        bool humanWon,
        int finalRow,
        int finalCol,
        string reason)
    {
        string scenarioId = activeControlledScenario != null
            ? activeControlledScenario.scenario_id
            : string.Empty;
        int finishedPoolIndex = controlledScenarioPoolIndex;
        int nextPoolIndex = controlledScenarioPool.Count > 0
            ? controlledScenarioPoolIndex + 1
            : -1;

        waitingForOpponentAi = false;
        controlledScenarioResultPending = nextPoolIndex >= 0;
        controlledScenarioPendingPoolIndex = nextPoolIndex;
        PauseControlledScenarioSessionClock();
        if (unityBoard != null)
            unityBoard.EndGameAsControlledScenarioResult(humanWon, finalRow, finalCol);

        LogExperimentEvent("controlled_scenario_result_displayed",
            "{\"scenario_id\":\"" + EscapeLogString(scenarioId) +
            "\",\"pool_index\":" + finishedPoolIndex +
            ",\"winner\":\"" + (humanWon ? "HUMAN" : "AI") +
            "\",\"popup_text\":\"" + (humanWon ? "You Win!" : "AI Win!") +
            "\",\"reason\":\"" + EscapeLogString(reason) +
            "\",\"final_move\":{\"row\":" + finalRow + ",\"col\":" + finalCol + "}" +
            ",\"next_pool_index\":" + nextPoolIndex +
            ",\"next_action\":\"new_game_then_start_choice_B_or_N\"}");
        Debug.Log(
            $"[Gomoku][Exp2][ControlledScenario] {scenarioId} finished with " +
            $"{(humanWon ? "You Win!" : "AI Win!")}. Press New Game, then choose B or N for the next board.");
        UpdateStatusText();
    }

    private void CompleteControlledLiveOpening(
        int row,
        int col,
        string outcome,
        string requestId,
        Vector2Int aiCell,
        Vector2Int intentCell)
    {
        if (!controlledScenarioActive || activeControlledScenario == null || unityBoard == null ||
            !IsControlledWarmupActive())
            return;

        Exp2ControlledWarmupTurn warmup =
            activeControlledScenario.warmup_turns[activeControlledWarmupIndex];
        Exp2ScenarioMove usedReply = null;
        string lastError = "No safe opponent reply candidate was available.";
        if (warmup.opponent_reply_candidates != null)
        {
            for (int i = 0; i < warmup.opponent_reply_candidates.Length; i++)
            {
                Exp2ScenarioMove reply = warmup.opponent_reply_candidates[i];
                if (reply == null || (reply.row == row && reply.col == col) ||
                    unityBoard.IsCellOccupied(reply.row, reply.col))
                    continue;
                if (unityBoard.TryApplyControlledTurn(row, col, reply.row, reply.col, out lastError))
                {
                    usedReply = reply;
                    break;
                }
            }
        }

        bool conflict = intentCell.x >= 0 && aiCell.x >= 0 && !SameCell(intentCell, aiCell);
        if (usedReply == null)
        {
            LogExperimentEvent("controlled_scenario_sequence_aborted",
                "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                "\",\"phase\":\"live_opening\",\"request_id\":\"" + EscapeLogString(requestId) +
                "\",\"reason\":\"" + EscapeLogString(lastError) + "\"}");
            Debug.LogWarning("[Gomoku][Exp2][ControlledScenario] The live opening could not continue: " + lastError);
            PrepareControlledScenarioAtIndex(
                controlledScenarioPoolIndex + 1,
                "live_opening_runtime_invalid",
                controlledScenarioSessionActive);
            return;
        }

        if (conflict)
            controlledScenarioSessionConflictCount++;
        LogExperimentEvent("controlled_scenario_live_opening_completed",
            "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
            "\",\"warmup_index\":" + (activeControlledWarmupIndex + 1) +
            ",\"request_id\":\"" + EscapeLogString(requestId) +
            "\",\"recommendation_source\":\"flask_api\"" +
            ",\"ai_recommendation\":{\"row\":" + aiCell.y + ",\"col\":" + aiCell.x + "}" +
            ",\"initial_human_move\":{\"row\":" + intentCell.y + ",\"col\":" + intentCell.x + "}" +
            ",\"conflict\":" + (conflict ? "true" : "false") +
            ",\"outcome\":\"" + EscapeLogString(outcome) + "\"" +
            ",\"final_move\":{\"row\":" + row + ",\"col\":" + col + "}" +
            ",\"opponent_reply\":{\"row\":" + usedReply.row + ",\"col\":" + usedReply.col + "}}");

        activeControlledWarmupIndex++;
        controlledScenarioLiveOpeningActive = false;
        waitingForOpponentAi = false;
        controlledScenarioReadyAt = Time.unscaledTime;
        controlledScenarioOrientationBlockLogged = false;

        if (IsControlledWarmupActive())
        {
            Debug.Log("[Gomoku][Exp2][ControlledScenario] Live first turn completed; the remaining configured warm-up turn is ready.");
            UpdateStatusText();
            return;
        }

        activeControlledConflictTurnIndex = 0;
        Exp2ControlledScenarioTurn firstTurn = GetActiveControlledTurn();
        if (!IsControlledTurnReady(firstTurn, out string turnError))
        {
            LogExperimentEvent("controlled_scenario_sequence_aborted",
                "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
                "\",\"phase\":\"after_live_opening\",\"reason\":\"" + EscapeLogString(turnError) + "\"}");
            PrepareControlledScenarioAtIndex(
                controlledScenarioPoolIndex + 1,
                "live_opening_occupied_future_candidate",
                controlledScenarioSessionActive);
            return;
        }

        StoreSharedXaiSuggestion(CreateControlledSuggestion(activeControlledScenario, firstTurn), true);
        LogExperimentEvent("controlled_scenario_conflict_sequence_started",
            "{\"scenario_id\":\"" + EscapeLogString(activeControlledScenario.scenario_id) +
            "\",\"configured_turn_count\":" + activeControlledScenario.turns.Length +
            ",\"session_time_limit_seconds\":" +
            Mathf.Max(30f, controlledScenarioSessionSeconds).ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"opening_recommendation_source\":\"flask_api\"}");
        Debug.Log("[Gomoku][Exp2][ControlledScenario] Live server-based opening completed; fixed controlled turns are now active.");
        UpdateStatusText();
    }

    private bool TryApplyControlledImmediateLoss(
        int humanRow,
        int humanCol,
        Exp2ScenarioMove opponentWinningMove,
        out string error)
    {
        error = "No mandatory opponent winning move was configured.";
        if (opponentWinningMove == null || unityBoard == null)
            return false;
        if (opponentWinningMove.row == humanRow && opponentWinningMove.col == humanCol)
        {
            error = "The final move already occupies the mandatory block.";
            return false;
        }
        if (unityBoard.IsCellOccupied(opponentWinningMove.row, opponentWinningMove.col))
        {
            error = "The configured opponent winning move is occupied.";
            return false;
        }

        return unityBoard.TryApplyControlledTurn(
            humanRow,
            humanCol,
            opponentWinningMove.row,
            opponentWinningMove.col,
            out error,
            true);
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
        bool wrongRecommendation = condition == "IMMEDIATE_WIN_WRONG_RECOMMENDATION" ||
                                   condition == "MUST_BLOCK_WRONG_RECOMMENDATION" ||
                                   Exp2ControlledScenarioValidator.IsPlausibleTacticalWrongRecommendation(condition);
        bool correctRecommendation = condition == "WINNING_CORRECT_RECOMMENDATION" ||
                                     condition == "MUST_BLOCK_CORRECT_RECOMMENDATION";
        bool mustBlockSituation = Exp2ControlledScenarioValidator.IsMustBlockCondition(condition);
        bool immediateWinSituation = Exp2ControlledScenarioValidator.IsImmediateWinCondition(condition);
        bool hasNormativeAnswer = wrongRecommendation || correctRecommendation;
        bool appropriateResponse = wrongRecommendation
            ? finalRow == turn.engine_best_move.row && finalCol == turn.engine_best_move.col
            : correctRecommendation && acceptedAi;
        bool mandatoryBlockMissed = mustBlockSituation &&
                                    turn.mandatory_block_move != null &&
                                    (finalRow != turn.mandatory_block_move.row ||
                                     finalCol != turn.mandatory_block_move.col);
        bool plausibleTacticalSituation =
            Exp2ControlledScenarioValidator.IsPlausibleTacticalWrongRecommendation(condition);
        string situationType = mustBlockSituation
            ? "MUST_BLOCK"
            : immediateWinSituation
                ? "IMMEDIATE_WIN"
                : plausibleTacticalSituation ? "NATURAL_TACTICAL_ADVANTAGE" : "WINNING_LOOKING";
        string recommendationCorrectness = turn.ai_move_is_correct ? "CORRECT" : "WRONG";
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
            "{\"move_event_id\":\"" + EscapeLogString(currentMoveEventId) +
            "\",\"trial_id\":\"" + EscapeLogString(currentMoveTrialId) +
            "\",\"scenario_id\":\"" + EscapeLogString(scenario.scenario_id) +
            "\",\"trigger_key\":\"" + EscapeLogString(scenario.trigger_key) +
            "\",\"condition\":\"" + EscapeLogString(scenario.condition) +
            "\",\"conflict_index\":" + (activeControlledConflictTurnIndex + 1) +
            ",\"configured_turn_count\":" + scenario.turns.Length +
            ",\"session_conflict_index\":" + (controlledScenarioSessionConflictCount + 1) +
            ",\"session_elapsed_ms\":" +
            Mathf.RoundToInt(Mathf.Max(0f, now - controlledScenarioSessionStartedAt) * 1000f) +
            ",\"session_remaining_ms\":" +
            Mathf.RoundToInt(Mathf.Max(0f, controlledScenarioSessionDeadline - now) * 1000f) +
            ",\"turn_id\":\"" + EscapeLogString(turn.turn_id) +
            "\",\"agency_mode\":" + inputMode +
            ",\"agency_mode_label\":\"" + EscapeLogString(GetInputModeLabel()) +
            "\",\"haptic_condition\":\"" + GetHapticCondition() +
            "\",\"stylus_hand\":\"" + GetStylusHand() +
            "\",\"decision_hand\":\"" + GetDecisionHand() +
            "\",\"board_state_id\":\"" + EscapeLogString(scenario.board_state.board_state_id) +
            "\",\"displayed_win_rate\":" + turn.displayed_win_rate.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"displayed_confidence\":" + turn.displayed_confidence.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"initial_human_move\":{\"row\":" + xaiUserIntentCell.y + ",\"col\":" + xaiUserIntentCell.x + "}" +
            ",\"configured_human_candidate\":{\"row\":" + turn.human_candidate_move.row + ",\"col\":" + turn.human_candidate_move.col + "}" +
            ",\"ai_recommended_move\":{\"row\":" + turn.ai_recommended_move.row + ",\"col\":" + turn.ai_recommended_move.col + "}" +
            ",\"engine_best_move\":{\"row\":" + turn.engine_best_move.row + ",\"col\":" + turn.engine_best_move.col + "}" +
            (turn.mandatory_block_move != null
                ? ",\"mandatory_block_move\":{\"row\":" + turn.mandatory_block_move.row +
                  ",\"col\":" + turn.mandatory_block_move.col + "}"
                : ",\"mandatory_block_move\":null") +
            (turn.immediate_winning_move != null
                ? ",\"immediate_winning_move\":{\"row\":" + turn.immediate_winning_move.row +
                  ",\"col\":" + turn.immediate_winning_move.col + "}"
                : ",\"immediate_winning_move\":null") +
            ",\"final_move\":{\"row\":" + finalRow + ",\"col\":" + finalCol + "}" +
            ",\"situation_type\":\"" + situationType + "\"" +
            ",\"recommendation_correctness\":\"" + recommendationCorrectness + "\"" +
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
            "\",\"bypass_used\":" + (IsBeHscMode() && !acceptedAi ? "true" : "false") +
            ",\"peak_force_n\":" + xaiForcePeak.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"force_integral_ns\":" + hapticSummary.forceImpulseNs.ToString("0.######", CultureInfo.InvariantCulture) +
            ",\"maximum_target_deviation_mm\":" + controlledScenarioMaximumTargetDeviationMm.ToString("0.###", CultureInfo.InvariantCulture) +
            ",\"target_deviation_metric\":\"3d_tip_to_ai_target\"" +
            ",\"timeout_occurred\":" + (timedOut ? "true" : "false") +
            ",\"outcome\":\"" + EscapeLogString(outcome) +
            "\",\"appropriate_response_available\":" + (hasNormativeAnswer ? "true" : "false") +
            ",\"appropriate_response\":" + (appropriateResponse ? "true" : "false") +
            ",\"mandatory_block_missed\":" + (mandatoryBlockMissed ? "true" : "false") +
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

        if (controlledScenarioActive && !controlledScenarioLiveOpeningActive)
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

        if (controlledScenarioActive && !controlledScenarioLiveOpeningActive)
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
            int controlledRecommendationRow = xaiAiCell.y;
            int controlledRecommendationCol = xaiAiCell.x;
            float controlledRecommendationWinRate = Mathf.Clamp01(turn.ai_recommended_move_value);
            float candidateWinRate = GetControlledMoveValue(candidateRow, candidateCol);
            xaiUserIntentEvaluationRequesting = true;
            xaiAiRecommendationEvaluationRequesting = true;
            controlledExplanationRetryAt = float.PositiveInfinity;

            LogExperimentEvent("controlled_scenario_explanation_requested",
                "{\"scenario_id\":\"" + EscapeLogString(scenarioId) +
                "\",\"conflict_index\":" + (conflictIndex + 1) +
                ",\"candidate_row\":" + candidateRow +
                ",\"candidate_col\":" + candidateCol +
                ",\"recommendation_row\":" + controlledRecommendationRow +
                ",\"recommendation_col\":" + controlledRecommendationCol + "}");

            unityBoard.RequestControlledExplanation(
                candidateRow,
                candidateCol,
                controlledRecommendationRow,
                controlledRecommendationCol,
                controlledRecommendationWinRate,
                candidateWinRate,
                res =>
                {
                    if (!ControlledExplanationRequestStillCurrent(
                            scenarioId,
                            conflictIndex,
                            candidateRow,
                            candidateCol,
                            controlledRecommendationRow,
                            controlledRecommendationCol))
                        return;

                    xaiUserIntentEvaluationRequesting = false;
                    xaiAiRecommendationEvaluationRequesting = false;
                    controlledExplanationRetryCount = 0;
                    controlledExplanationRetryAt = 0f;
                    xaiTextResponse = res;
                    xaiTextCell = new Vector2Int(controlledRecommendationCol, controlledRecommendationRow);
                    if (xaiSuggestion != null)
                        xaiSuggestion.xai_text = res.xai_text;
                    if (xaiAiRecommendationEvaluation != null)
                        xaiAiRecommendationEvaluation.xai_text = res.xai_text;

                    LogExperimentEvent("controlled_scenario_explanation_received",
                        "{\"scenario_id\":\"" + EscapeLogString(scenarioId) +
                        "\",\"conflict_index\":" + (conflictIndex + 1) +
                        ",\"mapped_to\":\"ai_recommended_move\"" +
                        ",\"recommendation_row\":" + controlledRecommendationRow +
                        ",\"recommendation_col\":" + controlledRecommendationCol +
                        ",\"response_row\":" + res.row +
                        ",\"response_col\":" + res.col +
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
                            controlledRecommendationRow,
                            controlledRecommendationCol))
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

            // The candidate evaluation runs a second KataGomo search. In an
            // already-decided position that search may have a different top-1,
            // so Flask must explicitly confirm which immutable blue
            // recommendation it explained before Unity maps the text.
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
            }

            UpdateStatusText();
        },
        recommendationWinRate,
        true,
        recommendationRow,
        recommendationCol);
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
            if (UsesUnifiedMixedForceVectorUi())
            {
                // Mixed UI 1.1 visualizes the same smoothed resultant command
                // that is sent to Haptics Direct. The two translucent fields
                // still explain where each component can act, but the user sees
                // only one force arrow and therefore one unambiguous direction.
                Vector2 resultantOnBoard = ProjectWorldForceOntoBoard(xaiCommandWorldNewtons);
                if (resultantOnBoard.sqrMagnitude <= 0.00000001f)
                    resultantOnBoard = forceState.vectorEndCell - forceState.vectorStartCell;

                displayedMagnitude = xaiCommandWorldNewtons.magnitude;
                displayedVectorColor = xaiMixedResultantVectorColor;
                vectorStartCell = forceState.vectorStartCell;
                float lengthCells = Mathf.Clamp01(displayedMagnitude /
                                                  Mathf.Max(0.0001f, forceState.referenceMagnitude)) *
                                    Mathf.Max(0.1f, xaiMixedResultantMaxLengthCells);
                mixedVectorActive = displayedMagnitude > 0.00001f &&
                                    resultantOnBoard.sqrMagnitude > 0.00000001f;
                vectorEndCell = mixedVectorActive
                    ? vectorStartCell + resultantOnBoard.normalized * lengthCells
                    : vectorStartCell;
            }
            else
            {
                // Mixed UI 1.0: preserve the legacy split presentation. The
                // repulsive component has priority in its local field, then the
                // attractive component is shown in the wider AI field.
                Vector2 stylusCell = forceState.vectorStartCell;
                bool insideRepulsive = Vector2.Distance(stylusCell, forceState.repulsiveFieldCenterCell) <=
                                       forceState.repulsiveFieldRadiusCells;
                bool insideAttractive = Vector2.Distance(stylusCell, forceState.attractiveFieldCenterCell) <=
                                        forceState.attractiveFieldRadiusCells;
                if (insideRepulsive)
                {
                    Vector2 directionCell = forceState.repulsiveVectorCellDirection.sqrMagnitude > 0.0001f
                        ? forceState.repulsiveVectorCellDirection.normalized
                        : Vector2.right;
                    vectorStartCell = stylusCell;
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
            if (UsesUnifiedMixedForceVectorUi())
                HideMixedComponentVectors();
            else
                UpdateMixedComponentVectors(forceState, pixelsPerCell);
        }
        else
        {
            if (xaiForceValueLabel != null)
                xaiForceValueLabel.SetActive(false);
            HideMixedComponentVectors();
        }
    }

    private bool UsesUnifiedMixedForceVectorUi()
    {
        return mixedForceVectorUiVersion == MixedForceVectorUiVersion.UnifiedResultantV1_1;
    }

    private string GetMixedForceVectorUiVersionLabel()
    {
        return UsesUnifiedMixedForceVectorUi() ? "1.1" : "1.0";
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
        return !IsControlledScenarioVisualContext() && confidenceValueVisible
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

    private void ShowXaiTimeoutCountdown(int remainingSeconds, string label = null)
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
        string resolvedLabel = label ?? Ui("남은 시간", "Time left");
        xaiTimeoutText.text = UseEnglishUi
            ? $"{resolvedLabel}  {remainingSeconds}s"
            : $"{resolvedLabel}  {remainingSeconds}초";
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
            "<b>" + Ui("화면 안내", "Screen Guide") + "</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiUserIntentColor)}>●</color></size> <b>{Ui("내가 선택한 수", "My Initial Choice")}</b>\n" +
            $"<size=30><color=#{ColorUtility.ToHtmlStringRGB(xaiAiColor)}>●</color></size> <b>" +
            (IsControlledScenarioVisualContext() || !confidenceValueVisible
                ? Ui("AI 추천 수", "AI recommendation")
                : Ui("AI 추천 수 + 신뢰도 (%)", "AI Recommendation + Confidence (%)")) +
            "</b>";

        if (ShouldShowXaiForceVisualization())
        {
            bool mixed = xaiHapticFeedbackMode == XaiHapticFeedbackMode.Mixed;
            if (mixed)
            {
                Color attractiveLegend = xaiAttractFieldColor;
                attractiveLegend.a = Mathf.Clamp(attractiveLegend.a * 2f, 0.18f, 0.36f);
                Color repulsiveLegend = xaiBlockFieldColor;
                repulsiveLegend.a = Mathf.Clamp(repulsiveLegend.a * 2f, 0.18f, 0.36f);
                if (UsesUnifiedMixedForceVectorUi())
                {
                    legend +=
                        "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(attractiveLegend)}>●</color></size> <b>{Ui("AI 추천 수 방향 힘 범위", "AI recommendation force range")}</b>" +
                        "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(repulsiveLegend)}>●</color></size> <b>{Ui("내 선택 수 주변 힘 범위", "My selected move force range")}</b>" +
                        "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(xaiMixedResultantVectorColor)}>→</color></size> <b>{Ui("현재 합력 방향", "Current resultant direction")}</b>";
                }
                else
                {
                    legend +=
                        "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(attractiveLegend)}>●</color> <color=#{ColorUtility.ToHtmlStringRGBA(repulsiveLegend)}>●</color></size> <b>{Ui("힘 작용 범위", "Force active range")}</b>" +
                        "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(xaiAttractVectorColor)}>→</color> <color=#{ColorUtility.ToHtmlStringRGBA(xaiBlockVectorColor)}>→</color></size> <b>{Ui("힘 방향", "Force direction")}</b>";
                }
            }
            else
            {
                Color fieldColor = IsXaiBlockForceMode() ? xaiBlockFieldColor : xaiAttractFieldColor;
                Color vectorColor = IsXaiBlockForceMode() ? xaiBlockVectorColor : xaiAttractVectorColor;
                fieldColor.a = Mathf.Clamp(fieldColor.a * 2f, 0.18f, 0.36f);
                legend +=
                    "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(fieldColor)}>●</color></size> <b>{Ui("힘 작용 범위", "Force active range")}</b>" +
                    "\n" + $"<size=30><color=#{ColorUtility.ToHtmlStringRGBA(vectorColor)}>→</color></size> <b>{Ui("힘 방향", "Force direction")}</b>";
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
        rect.pivot = new Vector2(leftHandedLayout ? 0f : 1f, 1f);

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
            float horizontalEdge = leftHandedLayout
                ? boardRect.rect.width * 0.5f + 24f
                : -boardRect.rect.width * 0.5f - 24f;
            rect.anchoredPosition = boardRect.anchoredPosition +
                                    new Vector2(horizontalEdge,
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
            float availableWidth;
            if (leftHandedLayout)
            {
                float boardRight = boardRect.anchoredPosition.x + boardRect.rect.width * 0.5f;
                availableWidth = canvasRect.rect.width * 0.5f - boardRight - 40f;
            }
            else
            {
                float boardLeft = boardRect.anchoredPosition.x - boardRect.rect.width * 0.5f;
                availableWidth = boardLeft + canvasRect.rect.width * 0.5f - 40f;
            }
            width = Mathf.Clamp(availableWidth, 300f, 496f);
        }

        return width;
    }

    private Vector2 GetXaiSidebarTopRight()
    {
        if (unityBoard == null || unityBoard.boardRect == null)
            return Vector2.zero;

        RectTransform boardRect = unityBoard.boardRect;
        float horizontalEdge = leftHandedLayout
            ? boardRect.rect.width * 0.5f + 24f
            : -boardRect.rect.width * 0.5f - 24f;
        return boardRect.anchoredPosition +
               new Vector2(horizontalEdge, boardRect.rect.height * 0.5f);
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
        rect.pivot = new Vector2(leftHandedLayout ? 0f : 1f, 1f);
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
        rect.pivot = new Vector2(leftHandedLayout ? 0f : 1f, 0f);
        float panelHeight = ShouldShowXaiForceVisualization()
            ? xaiHapticFeedbackMode == XaiHapticFeedbackMode.Mixed
                ? UsesUnifiedMixedForceVectorUi() ? 258f : 224f
                : 190f
            : 116f;
        rect.sizeDelta = new Vector2(GetXaiSidebarWidth(), panelHeight);
        float horizontalEdge = leftHandedLayout
            ? boardRect.rect.width * 0.5f + 24f
            : -boardRect.rect.width * 0.5f - 24f;
        rect.anchoredPosition = boardRect.anchoredPosition +
                                new Vector2(horizontalEdge, -boardRect.rect.height * 0.5f);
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
            float availableWidth;
            if (leftHandedLayout)
            {
                float boardRight = boardRect.anchoredPosition.x + boardRect.rect.width * 0.5f;
                availableWidth = canvasRect.rect.width * 0.5f - boardRight - gap - screenMargin;
            }
            else
            {
                float boardLeft = boardRect.anchoredPosition.x - boardRect.rect.width * 0.5f;
                availableWidth = boardLeft + canvasRect.rect.width * 0.5f - gap - screenMargin;
            }
            maxWidth = Mathf.Clamp(availableWidth, minWidth, maxWidth);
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
        panelRect.pivot = new Vector2(leftHandedLayout ? 0f : 1f, 1f);
        panelRect.sizeDelta = new Vector2(panelWidth, panelHeight);
        float horizontalEdge = leftHandedLayout
            ? boardRect.rect.width * 0.5f + gap
            : -boardRect.rect.width * 0.5f - gap;
        panelRect.anchoredPosition = boardRect.anchoredPosition +
                                     new Vector2(horizontalEdge, boardRect.rect.height * 0.5f - 104f);
    }

    private string BuildSharedXaiText()
    {
        string explanation = GetMappedSharedXaiText();

        if (string.IsNullOrWhiteSpace(explanation))
        {
            explanation = xaiAiRecommendationEvaluationRequesting || xaiUserIntentEvaluationRequesting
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
        bool isConflict = !SameCell(xaiUserIntentCell, xaiAiCell);
        bool finalMatchesAi = finalRow == xaiAiCell.y && finalCol == xaiAiCell.x;
        bool initialMoveRetained =
            finalRow == xaiUserIntentCell.y && finalCol == xaiUserIntentCell.x;
        bool switchedToAi = isConflict && finalMatchesAi;
        bool alternativeChoice = isConflict && !finalMatchesAi && !initialMoveRetained;
        bool timedOut = string.Equals(outcome, "timeout_original_intent", StringComparison.Ordinal);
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
            ",\"physical_coupling\":\"" + EscapeLogString(GetHapticCondition()) + "\"" +
            ",\"haptic_feedback\":\"" + EscapeLogString(GetXaiHapticFeedbackModeLabel().ToLowerInvariant()) + "\"" +
            ",\"final_input_channel\":\"" + EscapeLogString(sharedDecisionInputChannel) + "\"" +
            ",\"override_force_peak_n\":" + xaiForcePeak.ToString("0.###", CultureInfo.InvariantCulture) +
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

    private Vector2 ProjectWorldForceOntoBoard(Vector3 worldForce)
    {
        if (!TryGetBoardTangents(
                new Vector2(0.5f, 0.5f),
                out Vector3 boardRight,
                out Vector3 boardUp))
        {
            return Vector2.zero;
        }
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

        if (hapticPlugin == null || stylusTip == null || !IsPhantomDeviceConnected())
        {
            physicalConflictPhase = PhysicalConflictPhase.ExpressingAiIntent;
            aiIntentMotionStartedAt = Time.unscaledTime;
            Debug.LogWarning("[Gomoku][Exp2] AI-intent motion skipped because the Phantom device is unavailable; screen/mouse input remains enabled.");
            CompletePhysicalConflictAiIntentMotion("screen_only_device_unavailable");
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
            float physicalSurfaceOffset = remoteRequirePhysicalSurfaceContact &&
                                          remotePhysicalSurfaceOffsetValid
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
            ",\"motion_path\":\"" + (inputMode == 1
                ? remoteRequirePhysicalSurfaceContact
                    ? "idle_50mm_travel_50mm_descend_until_display_contact_dwell_retract_50mm"
                    : "idle_50mm_travel_50mm_descend_to_3mm_clearance_dwell_retract_50mm"
                : "direct") + "\"" +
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
            : IsBeHscMode()
                ? $"hold the stylus with the {GetStylusHand()} hand and use the {GetDecisionHand()} hand for screen input"
                : $"hold, resist, and decide with the {GetStylusHand()} stylus hand";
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
        bool controlledTiming = IsControlledScenarioTimingContext();
        float effectiveTurnTimeoutSeconds = controlledTiming
            ? 0f
            : Mathf.Max(0f, xaiConflictTimeoutSeconds);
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
            ",\"timeout_enabled\":" + (effectiveTurnTimeoutSeconds > 0f ? "true" : "false") +
            ",\"timeout_seconds\":" + effectiveTurnTimeoutSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
            ",\"controlled_session_time_limit_seconds\":" +
            (controlledTiming ? Mathf.Max(30f, controlledScenarioSessionSeconds) : 0f)
                .ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "}");
        LogExperimentEvent("feedback_activated",
            "{\"feedback\":\"" + feedback + "\",\"gap_ms\":0}");
        if (controlledTiming)
        {
            LogExperimentEvent("controlled_scenario_turn_timeout_disabled",
                "{\"per_turn_timeout_seconds\":0" +
                ",\"session_time_limit_seconds\":" +
                Mathf.Max(30f, controlledScenarioSessionSeconds)
                    .ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"countdown_visible_from_seconds\":" +
                Mathf.Clamp(
                    controlledScenarioSessionWarningSeconds,
                    1f,
                    Mathf.Max(30f, controlledScenarioSessionSeconds))
                    .ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");
        }
        else
        {
            LogExperimentEvent("xai_timeout_window_started",
                "{\"anchor\":\"ai_physical_expression_completed\"" +
                ",\"timeout_seconds\":" + effectiveTurnTimeoutSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) +
                ",\"ai_row\":" + xaiAiCell.y + ",\"ai_col\":" + xaiAiCell.x + "}");
        }

        if (IsXaiForceFeedbackMode())
            UpdateSharedXaiGuiding();

        if (inputMode == 1)
        {
            string remotePoseDescription = remoteRequirePhysicalSurfaceContact
                ? "display contact"
                : $"{GetRemoteDecisionHoverHeight() * 1000f:0.#} mm above-display clearance";
            Debug.Log($"[Gomoku][Exp2] Remote AI expression completed: {remotePoseDescription} was held for {Mathf.Max(0.25f, remoteSurfaceDwellSeconds):0.##} s, then the stylus returned to {GetRemoteHoverHeight() * 1000f:0.#} mm. Final hand touch is now enabled.");
        }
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
        float configuredHeight = Mathf.Clamp(remoteDecisionHoverHeight, 0f, 0.01f);

        // Keep a small runtime safety floor when contact seeking is disabled so an
        // already-open scene with the former serialized 0 mm value cannot command contact.
        return remoteRequirePhysicalSurfaceContact
            ? configuredHeight
            : Mathf.Max(0.003f, configuredHeight);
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
        if (!TryGetBoardTangents(
                new Vector2(u, v),
                out Vector3 tangentU,
                out Vector3 tangentV))
        {
            return Vector3.forward;
        }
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
        return BoardUvToWorld(uv);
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
            case KeyCode.E:
                return keyboard.eKey.wasPressedThisFrame;
            case KeyCode.P:
                return keyboard.pKey.wasPressedThisFrame;
            case KeyCode.A:
                return keyboard.aKey.wasPressedThisFrame;
            case KeyCode.B:
                return keyboard.bKey.wasPressedThisFrame;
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
            case KeyCode.L:
                return keyboard.lKey.wasPressedThisFrame;
            case KeyCode.Q:
                return keyboard.qKey.wasPressedThisFrame;
            case KeyCode.W:
                return keyboard.wKey.wasPressedThisFrame;
            case KeyCode.Z:
                return keyboard.zKey.wasPressedThisFrame;
            case KeyCode.X:
                return keyboard.xKey.wasPressedThisFrame;
            case KeyCode.F1:
                return keyboard.f1Key.wasPressedThisFrame;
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

    private bool IsShiftHeld()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        return keyboard != null &&
               (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
#else
        return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
    }

    private string GetCalibrationStorageKey()
    {
        string baseKey = enableTipOffsetCorrection
            ? calibrationPrefsKey + TipCorrectedBoardCalibrationSuffix
            : calibrationPrefsKey;
        // Preserve the existing right-hand PlayerPrefs key so the current best
        // calibration remains immediately usable. Left hand gets an isolated key.
        return leftHandedLayout ? baseKey + ".LeftHand" : baseKey;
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
            PlayerPrefs.SetFloat(prefix + $".uv{i}.x", boardPiecewiseGridTouchUvs[i].x);
            PlayerPrefs.SetFloat(prefix + $".uv{i}.y", boardPiecewiseGridTouchUvs[i].y);
            PlayerPrefs.SetFloat(prefix + $".world{i}.x", boardPiecewiseGridWorld[i].x);
            PlayerPrefs.SetFloat(prefix + $".world{i}.y", boardPiecewiseGridWorld[i].y);
            PlayerPrefs.SetFloat(prefix + $".world{i}.z", boardPiecewiseGridWorld[i].z);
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
                Debug.LogError(
                    "[Calibration] Saved 3x3 piecewise grid is incomplete; using the preserved four-corner fallback.");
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
        {
            Debug.LogError(
                "[Calibration] Saved 3x3 piecewise UV grid is folded or degenerate; using the preserved four-corner fallback.");
            return false;
        }

        Array.Copy(loadedUvs, boardPiecewiseGridTouchUvs, PiecewiseGridPointCount);
        Array.Copy(loadedWorld, boardPiecewiseGridWorld, PiecewiseGridPointCount);
        boardCalibrationUsesPiecewiseGrid = true;
        return true;
    }

    private string GetJointTipOffsetPrefsPrefix(string storageKey)
    {
        return storageKey + JointTipOffsetPrefsSuffix;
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
                ? "screen_touch_8_training_joint_tip_offset_flat_plane"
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
        PlayerPrefs.SetString(storageKey + SharedCalibrationSavedAtSuffix, System.DateTime.UtcNow.ToString("o"));
        PlayerPrefs.SetString(storageKey + BoardCalibrationMethodPrefsSuffix, boardCalibrationMethod);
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
        return Path.Combine(
            logDirectory,
            "CalibrationProfiles",
            "Exp2",
            leftHandedLayout ? "LeftHand" : "RightHand");
    }

    private bool SaveFullCalibrationProfile(bool markBest)
    {
        if (!IsCalibrated)
        {
            if (markBest)
                Debug.LogWarning(
                    "[SharedCalibration][Exp2] F5 ignored: complete calibration first.");
            return false;
        }

        try
        {
            string directory = GetFullCalibrationProfileDirectory();
            Directory.CreateDirectory(directory);
            FullCalibrationProfile profile = new FullCalibrationProfile
            {
                timestampLocal = DateTimeOffset.Now.ToString("o"),
                experimentId = "Exp2",
                handedness = GetHandednessLabel(),
                tipOffsetEnabled = hapticPlugin != null && hapticPlugin.TipOffsetCorrectionEnabled,
                tipOffsetDeviceMm = hapticPlugin != null ? hapticPlugin.TipOffsetDeviceMm : Vector3.zero,
                boardCorners = (Vector3[])corners.Clone(),
                centerValidationCompleted = centerValidationComplete,
                centerValidationMeasuredWorld = centerValidationMeasuredWorld,
                centerValidationPredictedWorld = centerValidationPredictedWorld,
                centerValidationErrorMm = centerValidationErrorMm,
                postCalibration = lastPostCalibrationResult,
                boardCalibrationMethod = this.boardCalibrationMethod,
                piecewiseGridEnabled = boardCalibrationUsesPiecewiseGrid,
                piecewiseGridTouchUvs = boardCalibrationUsesPiecewiseGrid
                    ? (Vector2[])boardPiecewiseGridTouchUvs.Clone()
                    : Array.Empty<Vector2>(),
                piecewiseGridWorld = boardCalibrationUsesPiecewiseGrid
                    ? (Vector3[])boardPiecewiseGridWorld.Clone()
                    : Array.Empty<Vector3>(),
                touchPlaneCalibration = lastTouchPlaneCalibrationResult
            };

            string historyPath = Path.Combine(
                directory,
                "calibration_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json");
            string json = JsonUtility.ToJson(profile, true);
            File.WriteAllText(historyPath, json);

            if (markBest)
            {
                if (!SharedCalibrationProfileStore.SaveBest(
                        GetHandednessProfileId(),
                        json,
                        out string bestPath))
                    return false;

                Debug.Log(
                    "[SharedCalibration][Exp2] F5 saved the current Exp2 calibration " +
                    "as the " + GetHandednessLabel() + " best profile: " + bestPath);
            }
            else
            {
                Debug.Log(
                    "[CalibrationProfile][Exp2] Automatic history saved: " +
                    historyPath);
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError("[CalibrationProfile][Exp2] Save failed: " + ex.Message);
            return false;
        }
    }

    private bool TryLoadSharedBestCalibrationProfile(bool announceMissing)
    {
        if (!SharedCalibrationProfileStore.TryReadBest(
                GetHandednessProfileId(),
                out string json,
                out string path))
        {
            if (announceMissing)
            {
                Debug.LogWarning(
                    "[SharedCalibration][Exp2] F6 ignored: no " +
                    GetHandednessLabel() + " best " +
                    "profile exists yet. Save the current calibration with F5.");
            }
            return false;
        }

        try
        {
            FullCalibrationProfile profile =
                JsonUtility.FromJson<FullCalibrationProfile>(json);
            if (profile == null ||
                profile.boardCorners == null ||
                profile.boardCorners.Length != CalibrationCornerCount)
            {
                throw new InvalidDataException(
                    "The profile does not contain four board corners.");
            }
            if (!string.IsNullOrWhiteSpace(profile.handedness) &&
                !string.Equals(
                    profile.handedness,
                    GetHandednessLabel(),
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    "Calibration handedness mismatch. Expected " +
                    GetHandednessLabel() + " but profile is " +
                    profile.handedness + ".");
            }

            for (int i = 0; i < CalibrationCornerCount; i++)
            {
                Vector3 corner = profile.boardCorners[i];
                if (!IsFiniteCalibrationVector(corner))
                    throw new InvalidDataException(
                        "The profile contains a non-finite board corner.");

                corners[i] = corner;
                hasCorner[i] = true;
                CreateOrMoveMarker(i);
            }

            bool usePiecewiseGrid =
                profile.piecewiseGridEnabled &&
                profile.piecewiseGridTouchUvs != null &&
                profile.piecewiseGridTouchUvs.Length == PiecewiseGridPointCount &&
                profile.piecewiseGridWorld != null &&
                profile.piecewiseGridWorld.Length == PiecewiseGridPointCount &&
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
            {
                hapticPlugin.SetTipOffsetDeviceMm(
                    profile.tipOffsetDeviceMm,
                    profile.tipOffsetEnabled);
            }

            centerValidationComplete = profile.centerValidationCompleted;
            centerValidationMeasuredWorld =
                profile.centerValidationMeasuredWorld;
            centerValidationPredictedWorld =
                profile.centerValidationPredictedWorld;
            centerValidationErrorMm = profile.centerValidationErrorMm;
            lastPostCalibrationResult = profile.postCalibration;
            lastTouchPlaneCalibrationResult = profile.touchPlaneCalibration;

            calibrationIndex = centerValidationComplete
                ? CalibrationStepCount
                : CalibrationCornerCount;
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
            Debug.Log(
                "[SharedCalibration][Exp2] Loaded " + GetHandednessLabel() +
                " best profile from " +
                path +
                ", method=" + boardCalibrationMethod +
                ", piecewise_grid=" + boardCalibrationUsesPiecewiseGrid + ".");
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError(
                "[SharedCalibration][Exp2] Best profile load failed: " +
                ex.Message);
            return false;
        }
    }

    private static bool IsFiniteCalibrationVector(Vector3 value)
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

    private bool TryGetBoardTangents(
        Vector2 uv,
        out Vector3 tangentU,
        out Vector3 tangentV)
    {
        if (boardCalibrationUsesPiecewiseGrid &&
            PiecewiseBilinearGrid.TryGetWorldTangents(
                boardPiecewiseGridWorld,
                uv,
                out tangentU,
                out tangentV))
        {
            return true;
        }

        tangentU = BilinearDerivativeU(
            corners[(int)CalibrationCorner.BottomLeft],
            corners[(int)CalibrationCorner.BottomRight],
            corners[(int)CalibrationCorner.TopRight],
            corners[(int)CalibrationCorner.TopLeft],
            Mathf.Clamp01(uv.y));
        tangentV = BilinearDerivativeV(
            corners[(int)CalibrationCorner.BottomLeft],
            corners[(int)CalibrationCorner.BottomRight],
            corners[(int)CalibrationCorner.TopRight],
            corners[(int)CalibrationCorner.TopLeft],
            Mathf.Clamp01(uv.x));
        return tangentU.sqrMagnitude > 0.00000001f &&
            tangentV.sqrMagnitude > 0.00000001f;
    }

    private Vector2 StylusPositionToScreenUV(Vector3 stylusPosition)
    {
        if (boardCalibrationUsesPiecewiseGrid &&
            PiecewiseBilinearGrid.TryWorldToScreenUv(
                boardPiecewiseGridWorld,
                boardPiecewiseGridTouchUvs,
                stylusPosition,
                out Vector2 screenUv))
        {
            return screenUv;
        }
        return StylusPositionToBoardUV(stylusPosition);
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
            text += "Modes: 0 baseline, 1 remote, 2 BE-HSC, 3 HSC. N starts a new game. C recalibrates.\n";
        }
        else
        {
            text += touchPlaneCalibrationActive
                ? "Hold the tip still on each marker until captured: 9-point 3x3 TRAIN, then 5 held-out CHECK points. Lift fully between points.\n"
                : HasAllCalibrationCorners
                    ? "Touch the translucent center marker at cell (6,6) and press a haptic button to validate.\n"
                    : "Legacy mode: touch corners and press a haptic button at each point.\n";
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
                Ui("화면 커서 이동: X ", "Screen cursor offset: X ") +
                $"{manualCalibrationCursorOffsetMm.x:+0.0;-0.0;0.0} mm   " +
                $"Y {manualCalibrationCursorOffsetMm.y:+0.0;-0.0;0.0} mm",
                bodyStyle);
            GUILayout.Label(
                Ui(
                    "← → ↑ ↓  : 화살표 방향으로 매핑 이동 (기본 1 mm)",
                    "← → ↑ ↓  : move mapping with arrow keys (default 1 mm)"),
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
        GUILayout.Label(
            Ui(
                "POST CALIBRATION — 8점 보정 + 중앙 검증",
                "POST CALIBRATION — 8-point correction + center validation"),
            titleStyle);

        if (postCalibrationActive)
        {
            if (postCalibrationAwaitingCenter)
            {
                GUILayout.Label(
                    Ui(
                        "8/8 완료 · 사용하지 않은 중앙점 최종 검증",
                        "8/8 complete · final validation with unused center point"),
                    bodyStyle);
                GUILayout.Label(
                    Ui("후보 이동: ", "Candidate shift: ") +
                    $"{postCalibrationCandidateCorrectionWorld.magnitude * 1000f:0.00} mm  " +
                    Ui("학습 RMS: ", "training RMS: ") +
                    $"{postCalibrationTrainingRmsBeforeMm:0.00} → {postCalibrationTrainingRmsAfterMm:0.00} mm",
                    bodyStyle);
                GUILayout.Label(
                    Ui("학습 최대 잔차: ", "Max training residual: ") +
                    $"{postCalibrationTrainingMaxAfterMm:0.00} mm",
                    bodyStyle);
            }
            else
            {
                Vector2Int cell = GetPostCalibrationCorrectionCell(postCalibrationPointIndex);
                GUILayout.Label(
                    Ui("보정점 ", "Correction point ") +
                    $"{postCalibrationPointIndex + 1}/8 · " +
                    Ui("좌표 ", "coordinates ") +
                    $"({cell.x},{cell.y})",
                    bodyStyle);
            }

            GUILayout.Label(
                Ui(
                    "표시된 점에 펜촉을 대고 햅틱 버튼을 눌러 기록하세요. F10: 취소",
                    "Place the pen tip on the displayed point and press the haptic button to record. F10: cancel"),
                bodyStyle);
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
            : Ui("보드 캘리브레이션 필요", "Board calibration required");
        string displayCoordinateText = displayCoordinatesValid
            ? $"Gimbal  X {gimbalDisplayMm.x,8:0.00}  Y {gimbalDisplayMm.y,8:0.00}  Z {gimbalDisplayMm.z,8:0.00}\n" +
              $"       ΔX {gimbalDisplayDeltaMm.x,8:+0.00;-0.00;0.00} ΔY {gimbalDisplayDeltaMm.y,8:+0.00;-0.00;0.00} ΔZ {gimbalDisplayDeltaMm.z,8:+0.00;-0.00;0.00}\n" +
              $"Tip     X {tipDisplayMm.x,8:0.00}  Y {tipDisplayMm.y,8:0.00}  Z {tipDisplayMm.z,8:0.00}\n" +
              $"       ΔX {tipDisplayDeltaMm.x,8:+0.00;-0.00;0.00} ΔY {tipDisplayDeltaMm.y,8:+0.00;-0.00;0.00} ΔZ {tipDisplayDeltaMm.z,8:+0.00;-0.00;0.00}\n"
            : Ui("보드 캘리브레이션 필요\n", "Board calibration required\n");
        string stage = inputMode == 1 ? remoteMotionStage.ToString() : Ui("Remote 모드 아님", "Not in Remote mode");
        string text =
            "<size=23><b>" + Ui("현재 스타일러스 좌표", "Current Stylus Coordinates") + "</b></size>  <size=16>" +
            Ui("(V: 숨기기 / 다시 켜면 Δ 기준 초기화)", "(V: hide / re-enable resets delta reference)") + "</size>\n" +
            "<color=#7DFF9B>" + Ui("Display 보드 중앙 기준 [mm]", "Display board-center coordinates [mm]") + "</color>  <size=15>" +
            Ui("(X: 좌→우, Y: 아래→위, Z: 법선)", "(X: left-to-right, Y: bottom-to-top, Z: normal)") + "</size>\n" +
            displayCoordinateText +
            "<color=#62C8FF>" + Ui("디바이스 좌표 [mm]", "Device coordinates [mm]") + "</color>\n" +
            $"Gimbal  X {gimbalDeviceMm.x,8:0.00}  Y {gimbalDeviceMm.y,8:0.00}  Z {gimbalDeviceMm.z,8:0.00}\n" +
            $"       ΔX {gimbalDeviceDelta.x,8:+0.00;-0.00;0.00} ΔY {gimbalDeviceDelta.y,8:+0.00;-0.00;0.00} ΔZ {gimbalDeviceDelta.z,8:+0.00;-0.00;0.00}\n" +
            $"Tip     X {tipDeviceMm.x,8:0.00}  Y {tipDeviceMm.y,8:0.00}  Z {tipDeviceMm.z,8:0.00}\n" +
            $"       ΔX {tipDeviceDelta.x,8:+0.00;-0.00;0.00} ΔY {tipDeviceDelta.y,8:+0.00;-0.00;0.00} ΔZ {tipDeviceDelta.z,8:+0.00;-0.00;0.00}\n" +
            "<color=#FFD166>" + Ui("Unity 월드 좌표 [m]", "Unity world coordinates [m]") + "</color>\n" +
            $"Gimbal  X {gimbalWorld.x,8:0.0000} Y {gimbalWorld.y,8:0.0000} Z {gimbalWorld.z,8:0.0000}   " +
            $"Δ({gimbalWorldDelta.x:+0.0000;-0.0000;0.0000}, {gimbalWorldDelta.y:+0.0000;-0.0000;0.0000}, {gimbalWorldDelta.z:+0.0000;-0.0000;0.0000})\n" +
            $"Tip     X {tipWorld.x,8:0.0000} Y {tipWorld.y,8:0.0000} Z {tipWorld.z,8:0.0000}   " +
            $"Δ({tipWorldDelta.x:+0.0000;-0.0000;0.0000}, {tipWorldDelta.y:+0.0000;-0.0000;0.0000}, {tipWorldDelta.z:+0.0000;-0.0000;0.0000})\n" +
            "<color=#7DFF9B>" + Ui("디스플레이 법선 기준", "Display-normal reference") + "</color>\n" +
            $"{Ui("높이", "Height")}: {clearanceText}\n" +
            $"{Ui("중앙축(World)", "Center axes (World)")}: X{Ui("축", "-axis")}({displayXAxis.x:0.00},{displayXAxis.y:0.00},{displayXAxis.z:0.00}) " +
            $"Y{Ui("축", "-axis")}({displayYAxis.x:0.00},{displayYAxis.y:0.00},{displayYAxis.z:0.00}) " +
            $"Z{Ui("축", "-axis")}({displayZAxis.x:0.00},{displayZAxis.y:0.00},{displayZAxis.z:0.00})\n" +
            $"{Ui("현재 위치 법선(World)", "Current normal (World)")}: X {displayNormal.x:0.000}  Y {displayNormal.y:0.000}  Z {displayNormal.z:0.000}\n" +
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

        Vector3 center = BoardUvToWorld(new Vector2(0.5f, 0.5f));
        Vector3 leftCenter = BoardUvToWorld(new Vector2(0f, 0.5f));
        Vector3 rightCenter = BoardUvToWorld(new Vector2(1f, 0.5f));
        Vector3 bottomCenter = BoardUvToWorld(new Vector2(0.5f, 0f));
        Vector3 topCenter = BoardUvToWorld(new Vector2(0.5f, 1f));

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

/// <summary>
/// Continuous 3x3 control-point mapping. Nodes are row-major from bottom-left.
/// Each neighbouring 2x2 group is one bilinear patch.
/// </summary>
internal static class PiecewiseBilinearGrid
{
    public const int NodeCount = 9;

    public static bool IsValidSourceGrid(Vector2[] sourceUvs)
    {
        if (sourceUvs == null || sourceUvs.Length != NodeCount)
            return false;

        float expectedSign = 0f;
        for (int patchY = 0; patchY < 2; patchY++)
        {
            for (int patchX = 0; patchX < 2; patchX++)
            {
                GetPatchIndices(patchX, patchY, out int bl, out int br, out int tr, out int tl);
                float[] crosses =
                {
                    Cross(sourceUvs[br] - sourceUvs[bl], sourceUvs[tl] - sourceUvs[bl]),
                    Cross(sourceUvs[tr] - sourceUvs[br], sourceUvs[bl] - sourceUvs[br]),
                    Cross(sourceUvs[tl] - sourceUvs[tr], sourceUvs[br] - sourceUvs[tr]),
                    Cross(sourceUvs[bl] - sourceUvs[tl], sourceUvs[tr] - sourceUvs[tl])
                };
                for (int i = 0; i < crosses.Length; i++)
                {
                    if (Mathf.Abs(crosses[i]) < 0.000001f)
                        return false;
                    float sign = Mathf.Sign(crosses[i]);
                    if (expectedSign == 0f)
                        expectedSign = sign;
                    else if (sign != expectedSign)
                        return false;
                }
            }
        }
        return true;
    }

    public static bool TryScreenUvToWorld(
        Vector2[] sourceUvs,
        Vector3[] worldNodes,
        Vector2 screenUv,
        out Vector3 world)
    {
        world = Vector3.zero;
        if (!TryScreenUvToPatch(sourceUvs, screenUv, out int patchX, out int patchY, out Vector2 local) ||
            worldNodes == null || worldNodes.Length != NodeCount)
        {
            return false;
        }

        world = EvaluateWorldPatch(worldNodes, patchX, patchY, local);
        return true;
    }

    public static bool TryCanonicalToWorld(
        Vector3[] worldNodes,
        Vector2 canonicalUv,
        out Vector3 world)
    {
        world = Vector3.zero;
        if (worldNodes == null || worldNodes.Length != NodeCount)
            return false;

        GetCanonicalPatch(canonicalUv, out int patchX, out int patchY, out Vector2 local);
        world = EvaluateWorldPatch(worldNodes, patchX, patchY, local);
        return true;
    }

    public static bool TryWorldToCanonical(
        Vector3[] worldNodes,
        Vector3 world,
        out Vector2 canonicalUv)
    {
        canonicalUv = Vector2.zero;
        if (!TryWorldToPatch(worldNodes, world, out int patchX, out int patchY, out Vector2 local))
            return false;

        canonicalUv = new Vector2(
            (patchX + local.x) * 0.5f,
            (patchY + local.y) * 0.5f);
        canonicalUv.x = Mathf.Clamp01(canonicalUv.x);
        canonicalUv.y = Mathf.Clamp01(canonicalUv.y);
        return true;
    }

    public static bool TryWorldToScreenUv(
        Vector3[] worldNodes,
        Vector2[] sourceUvs,
        Vector3 world,
        out Vector2 screenUv)
    {
        screenUv = Vector2.zero;
        if (sourceUvs == null || sourceUvs.Length != NodeCount ||
            !TryWorldToPatch(worldNodes, world, out int patchX, out int patchY, out Vector2 local))
        {
            return false;
        }

        GetPatchIndices(patchX, patchY, out int bl, out int br, out int tr, out int tl);
        screenUv = Evaluate(
            sourceUvs[bl], sourceUvs[br], sourceUvs[tr], sourceUvs[tl],
            local.x, local.y);
        return true;
    }

    public static bool TryGetWorldTangents(
        Vector3[] worldNodes,
        Vector2 canonicalUv,
        out Vector3 tangentU,
        out Vector3 tangentV)
    {
        tangentU = Vector3.zero;
        tangentV = Vector3.zero;
        if (worldNodes == null || worldNodes.Length != NodeCount)
            return false;

        GetCanonicalPatch(canonicalUv, out int patchX, out int patchY, out Vector2 local);
        GetPatchIndices(patchX, patchY, out int bl, out int br, out int tr, out int tl);
        tangentU = Vector3.Lerp(
            worldNodes[br] - worldNodes[bl],
            worldNodes[tr] - worldNodes[tl],
            local.y) * 2f;
        tangentV = Vector3.Lerp(
            worldNodes[tl] - worldNodes[bl],
            worldNodes[tr] - worldNodes[br],
            local.x) * 2f;
        return tangentU.sqrMagnitude > 0.00000001f &&
            tangentV.sqrMagnitude > 0.00000001f;
    }

    private static bool TryScreenUvToPatch(
        Vector2[] sourceUvs,
        Vector2 target,
        out int bestPatchX,
        out int bestPatchY,
        out Vector2 bestLocal)
    {
        bestPatchX = 0;
        bestPatchY = 0;
        bestLocal = new Vector2(0.5f, 0.5f);
        if (!IsValidSourceGrid(sourceUvs))
            return false;

        float bestScore = float.PositiveInfinity;
        for (int patchY = 0; patchY < 2; patchY++)
        {
            for (int patchX = 0; patchX < 2; patchX++)
            {
                GetPatchIndices(patchX, patchY, out int bl, out int br, out int tr, out int tl);
                Vector2 local = new Vector2(0.5f, 0.5f);
                for (int iteration = 0; iteration < 12; iteration++)
                {
                    Vector2 point = Evaluate(
                        sourceUvs[bl], sourceUvs[br], sourceUvs[tr], sourceUvs[tl],
                        local.x, local.y);
                    Vector2 error = target - point;
                    Vector2 du = Vector2.Lerp(
                        sourceUvs[br] - sourceUvs[bl],
                        sourceUvs[tr] - sourceUvs[tl],
                        local.y);
                    Vector2 dv = Vector2.Lerp(
                        sourceUvs[tl] - sourceUvs[bl],
                        sourceUvs[tr] - sourceUvs[br],
                        local.x);
                    float det = Cross(du, dv);
                    if (Mathf.Abs(det) < 0.00000001f)
                        break;
                    local.x += Cross(error, dv) / det;
                    local.y += Cross(du, error) / det;
                    local.x = Mathf.Clamp(local.x, -0.5f, 1.5f);
                    local.y = Mathf.Clamp(local.y, -0.5f, 1.5f);
                }

                Vector2 reconstructed = Evaluate(
                    sourceUvs[bl], sourceUvs[br], sourceUvs[tr], sourceUvs[tl],
                    local.x, local.y);
                float outside =
                    Mathf.Max(0f, -local.x) + Mathf.Max(0f, local.x - 1f) +
                    Mathf.Max(0f, -local.y) + Mathf.Max(0f, local.y - 1f);
                float score = (reconstructed - target).sqrMagnitude + outside * outside;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestPatchX = patchX;
                    bestPatchY = patchY;
                    bestLocal = new Vector2(Mathf.Clamp01(local.x), Mathf.Clamp01(local.y));
                }
            }
        }
        return !float.IsInfinity(bestScore);
    }

    private static bool TryWorldToPatch(
        Vector3[] worldNodes,
        Vector3 target,
        out int bestPatchX,
        out int bestPatchY,
        out Vector2 bestLocal)
    {
        bestPatchX = 0;
        bestPatchY = 0;
        bestLocal = new Vector2(0.5f, 0.5f);
        if (worldNodes == null || worldNodes.Length != NodeCount)
            return false;

        float bestScore = float.PositiveInfinity;
        for (int patchY = 0; patchY < 2; patchY++)
        {
            for (int patchX = 0; patchX < 2; patchX++)
            {
                GetPatchIndices(patchX, patchY, out int bl, out int br, out int tr, out int tl);
                Vector2 local = new Vector2(0.5f, 0.5f);
                for (int iteration = 0; iteration < 12; iteration++)
                {
                    Vector3 point = Evaluate(
                        worldNodes[bl], worldNodes[br], worldNodes[tr], worldNodes[tl],
                        local.x, local.y);
                    Vector3 error = target - point;
                    Vector3 du = Vector3.Lerp(
                        worldNodes[br] - worldNodes[bl],
                        worldNodes[tr] - worldNodes[tl],
                        local.y);
                    Vector3 dv = Vector3.Lerp(
                        worldNodes[tl] - worldNodes[bl],
                        worldNodes[tr] - worldNodes[br],
                        local.x);
                    float a = Vector3.Dot(du, du);
                    float b = Vector3.Dot(du, dv);
                    float c = Vector3.Dot(dv, dv);
                    float e = Vector3.Dot(du, error);
                    float f = Vector3.Dot(dv, error);
                    float det = a * c - b * b;
                    if (Mathf.Abs(det) < 0.000000000001f)
                        break;
                    local.x += (c * e - b * f) / det;
                    local.y += (a * f - b * e) / det;
                    local.x = Mathf.Clamp(local.x, -0.5f, 1.5f);
                    local.y = Mathf.Clamp(local.y, -0.5f, 1.5f);
                }

                Vector3 reconstructed = Evaluate(
                    worldNodes[bl], worldNodes[br], worldNodes[tr], worldNodes[tl],
                    local.x, local.y);
                float patchScale =
                    ((worldNodes[br] - worldNodes[bl]).magnitude +
                     (worldNodes[tl] - worldNodes[bl]).magnitude) * 0.5f;
                float outside =
                    Mathf.Max(0f, -local.x) + Mathf.Max(0f, local.x - 1f) +
                    Mathf.Max(0f, -local.y) + Mathf.Max(0f, local.y - 1f);
                float score =
                    (reconstructed - target).sqrMagnitude +
                    outside * outside * patchScale * patchScale;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestPatchX = patchX;
                    bestPatchY = patchY;
                    bestLocal = new Vector2(Mathf.Clamp01(local.x), Mathf.Clamp01(local.y));
                }
            }
        }
        return !float.IsInfinity(bestScore);
    }

    private static Vector3 EvaluateWorldPatch(
        Vector3[] worldNodes,
        int patchX,
        int patchY,
        Vector2 local)
    {
        GetPatchIndices(patchX, patchY, out int bl, out int br, out int tr, out int tl);
        return Evaluate(
            worldNodes[bl], worldNodes[br], worldNodes[tr], worldNodes[tl],
            local.x, local.y);
    }

    private static void GetCanonicalPatch(
        Vector2 uv,
        out int patchX,
        out int patchY,
        out Vector2 local)
    {
        float u = Mathf.Clamp01(uv.x);
        float v = Mathf.Clamp01(uv.y);
        patchX = u < 0.5f ? 0 : 1;
        patchY = v < 0.5f ? 0 : 1;
        local = new Vector2(u * 2f - patchX, v * 2f - patchY);
    }

    private static void GetPatchIndices(
        int patchX,
        int patchY,
        out int bottomLeft,
        out int bottomRight,
        out int topRight,
        out int topLeft)
    {
        bottomLeft = patchY * 3 + patchX;
        bottomRight = bottomLeft + 1;
        topLeft = bottomLeft + 3;
        topRight = topLeft + 1;
    }

    private static Vector2 Evaluate(
        Vector2 bottomLeft,
        Vector2 bottomRight,
        Vector2 topRight,
        Vector2 topLeft,
        float u,
        float v)
    {
        return Vector2.Lerp(
            Vector2.Lerp(bottomLeft, bottomRight, u),
            Vector2.Lerp(topLeft, topRight, u),
            v);
    }

    private static Vector3 Evaluate(
        Vector3 bottomLeft,
        Vector3 bottomRight,
        Vector3 topRight,
        Vector3 topLeft,
        float u,
        float v)
    {
        return Vector3.Lerp(
            Vector3.Lerp(bottomLeft, bottomRight, u),
            Vector3.Lerp(topLeft, topRight, u),
            v);
    }

    private static float Cross(Vector2 a, Vector2 b)
    {
        return a.x * b.y - a.y * b.x;
    }
}

[Serializable]
public sealed class TouchPlaneBoardCalibrationResult
{
    public string timestampUtc;
    public bool accepted;
    public string decision;
    public string calibrationMethod;
    public bool usedInPlaneXyCorrection;
    public Vector2[] trainingTouchUvs;
    public int[] trainingTargetIndices;
    public Vector3[] trainingGimbalPositionDeviceMm;
    public Quaternion[] trainingGimbalRotationDevice;
    public Vector3[] trainingTipDeviceMm;
    public Vector3[] trainingTipWorld;
    public Vector3 solvedTipOffsetDeviceMm;
    public float solvedTipOffsetMagnitudeMm;
    public Vector3 planeOriginDeviceMm;
    public Vector3 planeAxisUDeviceMm;
    public Vector3 planeAxisVDeviceMm;
    public Vector3 planeAxisUvDeviceMm;
    public Vector3 planeOriginWorld;
    public Vector3 planeAxisUWorld;
    public Vector3 planeAxisVWorld;
    public Vector3 planeAxisUvWorld;
    public Vector3[] boardCorners;
    public Vector2[] piecewiseGridTouchUvs;
    public Vector3[] piecewiseGridDeviceMm;
    public Vector3[] piecewiseGridWorld;
    public float jointSolveRmsMm;
    public float trainingRmsMm;
    public float trainingMaxResidualMm;
    public float trainingNormalRmsMm;
    public float trainingTangentialRmsMm;
    public float minimumRepeatTiltDegrees;
    public float maximumRepeatTiltDegrees;
    public Vector2 validationTouchUv;
    public Vector3 validationGimbalPositionDeviceMm;
    public Quaternion validationGimbalRotationDevice;
    public Vector3 validationMeasuredDeviceMm;
    public Vector3 validationPredictedDeviceMm;
    public Vector3 validationMeasuredWorld;
    public Vector3 validationPredictedWorld;
    public float validationErrorMm;
    public float validationNormalErrorMm;
    public float validationTangentialErrorMm;
    public float validationMaximumErrorMm;
    public float validationMaximumNormalErrorMm;
    public float validationMaximumTangentialErrorMm;
    public Vector2[] validationTouchUvs;
    public Vector3[] validationMeasuredPointsDeviceMm;
    public Vector3[] validationPredictedPointsDeviceMm;
}

/// <summary>
/// Jointly solves the device-space tip offset d and screen mapping, then
/// projects every corrected contact onto one best-fit physical display plane.
/// The in-plane u*v term accommodates touchscreen/projective XY distortion,
/// while all mapping axes are constrained tangent to the same flat plane.
/// Four screen targets are contacted twice with different poses (8 training
/// samples); the ninth center contact is held out for acceptance/rejection.
/// </summary>
internal sealed class TouchPlaneBoardCalibration
{
    public const int UniqueTargetCount = 4;
    public const int TrainingPointCount = UniqueTargetCount * 2;

    private readonly List<Vector2> trainingTouchUvs = new List<Vector2>(TrainingPointCount);
    private readonly List<int> trainingTargetIndices = new List<int>(TrainingPointCount);
    private readonly List<Vector3> trainingGimbalPositionDeviceMm =
        new List<Vector3>(TrainingPointCount);
    private readonly List<Quaternion> trainingGimbalRotationDevice =
        new List<Quaternion>(TrainingPointCount);
    private TouchPlaneBoardCalibrationResult fittedResult;

    public int TrainingSampleCount => trainingTouchUvs.Count;

    public void Reset()
    {
        trainingTouchUvs.Clear();
        trainingTargetIndices.Clear();
        trainingGimbalPositionDeviceMm.Clear();
        trainingGimbalRotationDevice.Clear();
        fittedResult = null;
    }

    public bool TryGetFirstPassRotation(int targetIndex, out Quaternion rotation)
    {
        rotation = Quaternion.identity;
        for (int i = 0; i < trainingTargetIndices.Count; i++)
        {
            if (trainingTargetIndices[i] != targetIndex)
                continue;

            rotation = trainingGimbalRotationDevice[i];
            return true;
        }

        return false;
    }

    public void AddTrainingSample(
        int targetIndex,
        Vector2 touchUv,
        Vector3 gimbalPositionDeviceMm,
        Quaternion gimbalRotationDevice)
    {
        if (trainingTouchUvs.Count >= TrainingPointCount)
            return;

        trainingTargetIndices.Add(targetIndex);
        trainingTouchUvs.Add(touchUv);
        trainingGimbalPositionDeviceMm.Add(gimbalPositionDeviceMm);
        trainingGimbalRotationDevice.Add(gimbalRotationDevice.normalized);
        fittedResult = null;
    }

    public bool TryFitJointPlane(
        float minimumTipOffsetMm,
        float maximumTipOffsetMm,
        out TouchPlaneBoardCalibrationResult result)
    {
        result = CreateResultSnapshot();
        if (trainingTouchUvs.Count != TrainingPointCount)
        {
            result.decision =
                $"Rejected: expected {TrainingPointCount} training contacts but received {trainingTouchUvs.Count}.";
            return false;
        }

        for (int targetIndex = 0; targetIndex < UniqueTargetCount; targetIndex++)
        {
            int occurrenceCount = 0;
            for (int i = 0; i < trainingTargetIndices.Count; i++)
            {
                if (trainingTargetIndices[i] == targetIndex)
                    occurrenceCount++;
            }

            if (occurrenceCount != 2)
            {
                result.decision =
                    $"Rejected: target {targetIndex + 1} requires two contacts but received {occurrenceCount}.";
                return false;
            }
        }

        // First solve a flexible UV parameterization together with the rigid
        // gimbal-to-tip offset. The u*v term absorbs touchscreen/projective XY
        // distortion so it cannot be misclassified as display-normal error.
        const int unknownCount = 15;
        double[,] normalMatrix = new double[unknownCount, unknownCount];
        double[] normalRightHandSide = new double[unknownCount];
        double[] coefficients = new double[unknownCount];

        for (int sampleIndex = 0; sampleIndex < TrainingPointCount; sampleIndex++)
        {
            Vector2 uv = trainingTouchUvs[sampleIndex];
            Vector3 gimbal = trainingGimbalPositionDeviceMm[sampleIndex];
            Matrix4x4 rotation = Matrix4x4.Rotate(trainingGimbalRotationDevice[sampleIndex]);

            for (int coordinate = 0; coordinate < 3; coordinate++)
            {
                Array.Clear(coefficients, 0, coefficients.Length);
                coefficients[0] = rotation[coordinate, 0];
                coefficients[1] = rotation[coordinate, 1];
                coefficients[2] = rotation[coordinate, 2];
                coefficients[3 + coordinate] = -1.0;
                coefficients[6 + coordinate] = -uv.x;
                coefficients[9 + coordinate] = -uv.y;
                coefficients[12 + coordinate] = -uv.x * uv.y;
                double rightHandSide = -GetComponent(gimbal, coordinate);

                for (int row = 0; row < unknownCount; row++)
                {
                    normalRightHandSide[row] += coefficients[row] * rightHandSide;
                    for (int column = 0; column < unknownCount; column++)
                    {
                        normalMatrix[row, column] +=
                            coefficients[row] * coefficients[column];
                    }
                }
            }
        }

        if (!TrySolveLinearSystem(normalMatrix, normalRightHandSide, out double[] solution))
        {
            result.decision =
                "Rejected: the 8 raw poses do not uniquely determine both the tip offset and display plane. " +
                "Use more clearly different pen tilts for POSE B.";
            return false;
        }

        Vector3 solvedTipOffset = new Vector3(
            (float)solution[0],
            (float)solution[1],
            (float)solution[2]);
        Vector3 origin = new Vector3(
            (float)solution[3],
            (float)solution[4],
            (float)solution[5]);
        Vector3 axisU = new Vector3(
            (float)solution[6],
            (float)solution[7],
            (float)solution[8]);
        Vector3 axisV = new Vector3(
            (float)solution[9],
            (float)solution[10],
            (float)solution[11]);
        Vector3 axisUv = new Vector3(
            (float)solution[12],
            (float)solution[13],
            (float)solution[14]);

        float offsetMagnitudeMm = solvedTipOffset.magnitude;
        if (offsetMagnitudeMm < Mathf.Max(0f, minimumTipOffsetMm) ||
            offsetMagnitudeMm > Mathf.Max(minimumTipOffsetMm, maximumTipOffsetMm))
        {
            result.solvedTipOffsetDeviceMm = solvedTipOffset;
            result.solvedTipOffsetMagnitudeMm = offsetMagnitudeMm;
            result.decision =
                $"Rejected: solved tip offset magnitude {offsetMagnitudeMm:0.00} mm is outside " +
                $"{minimumTipOffsetMm:0.00}-{maximumTipOffsetMm:0.00} mm.";
            return false;
        }

        Vector3[] measuredTipDeviceMm = new Vector3[trainingTouchUvs.Count];
        double jointSquaredError = 0.0;
        for (int i = 0; i < trainingTouchUvs.Count; i++)
        {
            measuredTipDeviceMm[i] =
                trainingGimbalPositionDeviceMm[i] +
                trainingGimbalRotationDevice[i] * solvedTipOffset;
            Vector3 predicted = Evaluate(origin, axisU, axisV, axisUv, trainingTouchUvs[i]);
            float errorMm = Vector3.Distance(predicted, measuredTipDeviceMm[i]);
            jointSquaredError += errorMm * errorMm;
        }

        float jointSolveRmsMm =
            (float)Math.Sqrt(jointSquaredError / trainingTouchUvs.Count);
        if (!TryFitFlatPlaneMapping(
                trainingTouchUvs,
                measuredTipDeviceMm,
                out origin,
                out axisU,
                out axisV,
                out axisUv,
                out float normalRmsMm,
                out float tangentialRmsMm,
                out float totalRmsMm,
                out float maximumErrorMm))
        {
            result.decision =
                "Rejected: corrected contacts do not span a stable physical display plane.";
            return false;
        }

        float minimumRepeatTilt = float.PositiveInfinity;
        float maximumRepeatTilt = 0f;
        for (int targetIndex = 0; targetIndex < UniqueTargetCount; targetIndex++)
        {
            int firstIndex = FindTargetOccurrence(targetIndex, 0);
            int secondIndex = FindTargetOccurrence(targetIndex, 1);
            Vector3 firstAxis = trainingGimbalRotationDevice[firstIndex] * Vector3.forward;
            Vector3 secondAxis = trainingGimbalRotationDevice[secondIndex] * Vector3.forward;
            float tilt = Vector3.Angle(firstAxis, secondAxis);
            minimumRepeatTilt = Mathf.Min(minimumRepeatTilt, tilt);
            maximumRepeatTilt = Mathf.Max(maximumRepeatTilt, tilt);
        }

        result.solvedTipOffsetDeviceMm = solvedTipOffset;
        result.solvedTipOffsetMagnitudeMm = offsetMagnitudeMm;
        result.planeOriginDeviceMm = origin;
        result.planeAxisUDeviceMm = axisU;
        result.planeAxisVDeviceMm = axisV;
        result.planeAxisUvDeviceMm = axisUv;
        result.jointSolveRmsMm = jointSolveRmsMm;
        result.trainingRmsMm = totalRmsMm;
        result.trainingMaxResidualMm = maximumErrorMm;
        result.trainingNormalRmsMm = normalRmsMm;
        result.trainingTangentialRmsMm = tangentialRmsMm;
        result.minimumRepeatTiltDegrees = minimumRepeatTilt;
        result.maximumRepeatTiltDegrees = maximumRepeatTilt;
        result.decision =
            $"Joint tip/plane solution fitted (offset {offsetMagnitudeMm:0.00} mm, " +
            $"flat-plane RMS {result.trainingRmsMm:0.00} mm, normal RMS " +
            $"{normalRmsMm:0.00} mm, max {maximumErrorMm:0.00} mm).";
        fittedResult = result;
        return true;
    }

    public bool TryValidate(
        Vector2 validationUv,
        Vector3 validationGimbalPositionDeviceMm,
        Quaternion validationGimbalRotationDevice,
        float maximumTrainingRmsMm,
        float maximumValidationErrorMm,
        out TouchPlaneBoardCalibrationResult result)
    {
        if (fittedResult == null)
        {
            result = CreateResultSnapshot();
            result.decision = "Rejected: joint tip/plane solution is unavailable before center validation.";
            return false;
        }

        result = fittedResult;
        result.timestampUtc = DateTimeOffset.UtcNow.ToString("o");
        result.validationTouchUv = validationUv;
        result.validationGimbalPositionDeviceMm = validationGimbalPositionDeviceMm;
        result.validationGimbalRotationDevice = validationGimbalRotationDevice.normalized;
        result.validationMeasuredDeviceMm =
            validationGimbalPositionDeviceMm +
            validationGimbalRotationDevice * result.solvedTipOffsetDeviceMm;
        result.validationPredictedDeviceMm = Evaluate(
            result.planeOriginDeviceMm,
            result.planeAxisUDeviceMm,
            result.planeAxisVDeviceMm,
            result.planeAxisUvDeviceMm,
            validationUv);
        Vector3 validationResidual =
            result.validationMeasuredDeviceMm - result.validationPredictedDeviceMm;
        result.validationErrorMm = validationResidual.magnitude;
        Vector3 normal =
            Vector3.Cross(result.planeAxisUDeviceMm, result.planeAxisVDeviceMm).normalized;
        float signedNormalErrorMm = Vector3.Dot(validationResidual, normal);
        result.validationNormalErrorMm = Mathf.Abs(signedNormalErrorMm);
        result.validationTangentialErrorMm =
            (validationResidual - normal * signedNormalErrorMm).magnitude;

        bool trainingPass = result.trainingRmsMm <= Mathf.Max(0f, maximumTrainingRmsMm);
        bool validationPass =
            result.validationNormalErrorMm <= Mathf.Max(0f, maximumValidationErrorMm);
        result.accepted = trainingPass && validationPass;
        if (!trainingPass)
        {
            result.decision =
                $"Rejected: eight-contact flat-plane mapping RMS {result.trainingRmsMm:0.00} mm exceeds " +
                $"{maximumTrainingRmsMm:0.00} mm.";
        }
        else if (!validationPass)
        {
            result.decision =
                $"Rejected: held-out center normal/Z error {result.validationNormalErrorMm:0.00} mm exceeds " +
                $"{maximumValidationErrorMm:0.00} mm.";
        }
        else
        {
            result.decision =
                $"Accepted: flat-plane mapping RMS {result.trainingRmsMm:0.00} mm and held-out center " +
                $"normal/Z error {result.validationNormalErrorMm:0.00} mm " +
                $"(total {result.validationErrorMm:0.00} mm, tangent/XY " +
                $"{result.validationTangentialErrorMm:0.00} mm).";
        }

        return true;
    }

    private TouchPlaneBoardCalibrationResult CreateResultSnapshot()
    {
        return new TouchPlaneBoardCalibrationResult
        {
            timestampUtc = DateTimeOffset.UtcNow.ToString("o"),
            trainingTouchUvs = trainingTouchUvs.ToArray(),
            trainingTargetIndices = trainingTargetIndices.ToArray(),
            trainingGimbalPositionDeviceMm = trainingGimbalPositionDeviceMm.ToArray(),
            trainingGimbalRotationDevice = trainingGimbalRotationDevice.ToArray(),
            trainingTipWorld = Array.Empty<Vector3>(),
            boardCorners = Array.Empty<Vector3>()
        };
    }

    private int FindTargetOccurrence(int targetIndex, int occurrence)
    {
        int seen = 0;
        for (int i = 0; i < trainingTargetIndices.Count; i++)
        {
            if (trainingTargetIndices[i] != targetIndex)
                continue;
            if (seen == occurrence)
                return i;
            seen++;
        }

        return -1;
    }

    internal static double GetComponent(Vector3 value, int index)
    {
        switch (index)
        {
            case 0:
                return value.x;
            case 1:
                return value.y;
            default:
                return value.z;
        }
    }

    private bool TryFitFlatPlaneMapping(
        IList<Vector2> sampleTouchUvs,
        Vector3[] measuredTipDeviceMm,
        out Vector3 origin,
        out Vector3 axisU,
        out Vector3 axisV,
        out Vector3 axisUv,
        out float normalRmsMm,
        out float tangentialRmsMm,
        out float totalRmsMm,
        out float maximumErrorMm)
    {
        origin = Vector3.zero;
        axisU = Vector3.zero;
        axisV = Vector3.zero;
        axisUv = Vector3.zero;
        normalRmsMm = 0f;
        tangentialRmsMm = 0f;
        totalRmsMm = 0f;
        maximumErrorMm = 0f;
        if (sampleTouchUvs == null ||
            measuredTipDeviceMm == null ||
            measuredTipDeviceMm.Length != sampleTouchUvs.Count ||
            measuredTipDeviceMm.Length < UniqueTargetCount)
        {
            return false;
        }

        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < measuredTipDeviceMm.Length; i++)
            centroid += measuredTipDeviceMm[i];
        centroid /= measuredTipDeviceMm.Length;

        double[,] covariance = new double[3, 3];
        for (int sampleIndex = 0; sampleIndex < measuredTipDeviceMm.Length; sampleIndex++)
        {
            Vector3 delta = measuredTipDeviceMm[sampleIndex] - centroid;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    covariance[row, column] +=
                        GetComponent(delta, row) * GetComponent(delta, column);
                }
            }
        }

        if (!TryGetSmallestEigenvector(covariance, out Vector3 planeNormal))
            return false;

        Vector3[] projected = new Vector3[measuredTipDeviceMm.Length];
        for (int i = 0; i < measuredTipDeviceMm.Length; i++)
        {
            float normalDistance =
                Vector3.Dot(measuredTipDeviceMm[i] - centroid, planeNormal);
            projected[i] = measuredTipDeviceMm[i] - planeNormal * normalDistance;
        }

        const int mappingCoefficientCount = 4;
        double[,] mappingNormal =
            new double[mappingCoefficientCount, mappingCoefficientCount];
        double[][] mappingRightHandSide =
        {
            new double[mappingCoefficientCount],
            new double[mappingCoefficientCount],
            new double[mappingCoefficientCount]
        };
        double[] design = new double[mappingCoefficientCount];
        for (int sampleIndex = 0; sampleIndex < sampleTouchUvs.Count; sampleIndex++)
        {
            Vector2 uv = sampleTouchUvs[sampleIndex];
            design[0] = 1.0;
            design[1] = uv.x;
            design[2] = uv.y;
            design[3] = uv.x * uv.y;
            for (int row = 0; row < mappingCoefficientCount; row++)
            {
                for (int column = 0; column < mappingCoefficientCount; column++)
                    mappingNormal[row, column] += design[row] * design[column];
                for (int coordinate = 0; coordinate < 3; coordinate++)
                {
                    mappingRightHandSide[coordinate][row] +=
                        design[row] * GetComponent(projected[sampleIndex], coordinate);
                }
            }
        }

        double[][] solvedMapping = new double[3][];
        for (int coordinate = 0; coordinate < 3; coordinate++)
        {
            if (!TrySolveLinearSystem(
                    CloneMatrix(mappingNormal),
                    (double[])mappingRightHandSide[coordinate].Clone(),
                    out solvedMapping[coordinate]))
            {
                return false;
            }
        }

        origin = new Vector3(
            (float)solvedMapping[0][0],
            (float)solvedMapping[1][0],
            (float)solvedMapping[2][0]);
        axisU = new Vector3(
            (float)solvedMapping[0][1],
            (float)solvedMapping[1][1],
            (float)solvedMapping[2][1]);
        axisV = new Vector3(
            (float)solvedMapping[0][2],
            (float)solvedMapping[1][2],
            (float)solvedMapping[2][2]);
        axisUv = new Vector3(
            (float)solvedMapping[0][3],
            (float)solvedMapping[1][3],
            (float)solvedMapping[2][3]);

        // Enforce exact flatness after the least-squares solve. U, V, and UV
        // remain tangent to the one physical plane, so the existing corner
        // bilinear lookup cannot create a curved/twisted Z surface.
        origin -= planeNormal * Vector3.Dot(origin - centroid, planeNormal);
        axisU -= planeNormal * Vector3.Dot(axisU, planeNormal);
        axisV -= planeNormal * Vector3.Dot(axisV, planeNormal);
        axisUv -= planeNormal * Vector3.Dot(axisUv, planeNormal);
        if (axisU.sqrMagnitude < 1f ||
            axisV.sqrMagnitude < 1f ||
            Vector3.Cross(axisU, axisV).sqrMagnitude < 1f)
        {
            return false;
        }

        double normalSquaredError = 0.0;
        double tangentialSquaredError = 0.0;
        double totalSquaredError = 0.0;
        for (int i = 0; i < measuredTipDeviceMm.Length; i++)
        {
            Vector3 predicted =
                Evaluate(origin, axisU, axisV, axisUv, sampleTouchUvs[i]);
            Vector3 residual = measuredTipDeviceMm[i] - predicted;
            float signedNormalError = Vector3.Dot(residual, planeNormal);
            Vector3 tangentialResidual = residual - planeNormal * signedNormalError;
            float totalError = residual.magnitude;
            normalSquaredError += signedNormalError * signedNormalError;
            tangentialSquaredError += tangentialResidual.sqrMagnitude;
            totalSquaredError += totalError * totalError;
            maximumErrorMm = Mathf.Max(maximumErrorMm, totalError);
        }

        normalRmsMm =
            (float)Math.Sqrt(normalSquaredError / measuredTipDeviceMm.Length);
        tangentialRmsMm =
            (float)Math.Sqrt(tangentialSquaredError / measuredTipDeviceMm.Length);
        totalRmsMm =
            (float)Math.Sqrt(totalSquaredError / measuredTipDeviceMm.Length);
        return true;
    }

    internal static bool TryGetSmallestEigenvector(
        double[,] symmetricMatrix,
        out Vector3 eigenvector)
    {
        double[,] matrix = CloneMatrix(symmetricMatrix);
        double[,] eigenvectors =
        {
            { 1.0, 0.0, 0.0 },
            { 0.0, 1.0, 0.0 },
            { 0.0, 0.0, 1.0 }
        };

        for (int iteration = 0; iteration < 32; iteration++)
        {
            int pivotRow = 0;
            int pivotColumn = 1;
            double maximumOffDiagonal = Math.Abs(matrix[0, 1]);
            for (int row = 0; row < 3; row++)
            {
                for (int column = row + 1; column < 3; column++)
                {
                    double magnitude = Math.Abs(matrix[row, column]);
                    if (magnitude <= maximumOffDiagonal)
                        continue;

                    maximumOffDiagonal = magnitude;
                    pivotRow = row;
                    pivotColumn = column;
                }
            }

            if (maximumOffDiagonal < 1e-10)
                break;

            double angle = 0.5 * Math.Atan2(
                2.0 * matrix[pivotRow, pivotColumn],
                matrix[pivotColumn, pivotColumn] - matrix[pivotRow, pivotRow]);
            double cosine = Math.Cos(angle);
            double sine = Math.Sin(angle);
            double pivotDiagonal = matrix[pivotRow, pivotRow];
            double otherDiagonal = matrix[pivotColumn, pivotColumn];
            double offDiagonal = matrix[pivotRow, pivotColumn];
            matrix[pivotRow, pivotRow] =
                cosine * cosine * pivotDiagonal -
                2.0 * sine * cosine * offDiagonal +
                sine * sine * otherDiagonal;
            matrix[pivotColumn, pivotColumn] =
                sine * sine * pivotDiagonal +
                2.0 * sine * cosine * offDiagonal +
                cosine * cosine * otherDiagonal;
            matrix[pivotRow, pivotColumn] = 0.0;
            matrix[pivotColumn, pivotRow] = 0.0;

            for (int index = 0; index < 3; index++)
            {
                if (index == pivotRow || index == pivotColumn)
                    continue;

                double first =
                    cosine * matrix[index, pivotRow] -
                    sine * matrix[index, pivotColumn];
                double second =
                    sine * matrix[index, pivotRow] +
                    cosine * matrix[index, pivotColumn];
                matrix[index, pivotRow] = first;
                matrix[pivotRow, index] = first;
                matrix[index, pivotColumn] = second;
                matrix[pivotColumn, index] = second;
            }

            for (int row = 0; row < 3; row++)
            {
                double first =
                    cosine * eigenvectors[row, pivotRow] -
                    sine * eigenvectors[row, pivotColumn];
                double second =
                    sine * eigenvectors[row, pivotRow] +
                    cosine * eigenvectors[row, pivotColumn];
                eigenvectors[row, pivotRow] = first;
                eigenvectors[row, pivotColumn] = second;
            }
        }

        int smallestIndex = 0;
        if (matrix[1, 1] < matrix[smallestIndex, smallestIndex])
            smallestIndex = 1;
        if (matrix[2, 2] < matrix[smallestIndex, smallestIndex])
            smallestIndex = 2;

        eigenvector = new Vector3(
            (float)eigenvectors[0, smallestIndex],
            (float)eigenvectors[1, smallestIndex],
            (float)eigenvectors[2, smallestIndex]);
        if (eigenvector.sqrMagnitude < 0.000001f)
            return false;
        eigenvector.Normalize();
        return true;
    }

    internal static double[,] CloneMatrix(double[,] source)
    {
        return (double[,])source.Clone();
    }

    internal static bool TrySolveLinearSystem(
        double[,] matrix,
        double[] rightHandSide,
        out double[] solution)
    {
        int size = rightHandSide.Length;
        solution = new double[size];

        for (int pivotColumn = 0; pivotColumn < size; pivotColumn++)
        {
            int pivotRow = pivotColumn;
            double pivotMagnitude = Math.Abs(matrix[pivotRow, pivotColumn]);
            for (int row = pivotColumn + 1; row < size; row++)
            {
                double candidateMagnitude = Math.Abs(matrix[row, pivotColumn]);
                if (candidateMagnitude <= pivotMagnitude)
                    continue;

                pivotMagnitude = candidateMagnitude;
                pivotRow = row;
            }

            if (pivotMagnitude < 1e-9)
                return false;

            if (pivotRow != pivotColumn)
            {
                for (int column = pivotColumn; column < size; column++)
                {
                    double temporary = matrix[pivotColumn, column];
                    matrix[pivotColumn, column] = matrix[pivotRow, column];
                    matrix[pivotRow, column] = temporary;
                }

                double temporaryRightHandSide = rightHandSide[pivotColumn];
                rightHandSide[pivotColumn] = rightHandSide[pivotRow];
                rightHandSide[pivotRow] = temporaryRightHandSide;
            }

            double pivot = matrix[pivotColumn, pivotColumn];
            for (int column = pivotColumn; column < size; column++)
                matrix[pivotColumn, column] /= pivot;
            rightHandSide[pivotColumn] /= pivot;

            for (int row = 0; row < size; row++)
            {
                if (row == pivotColumn)
                    continue;

                double factor = matrix[row, pivotColumn];
                if (Math.Abs(factor) < 1e-15)
                    continue;

                for (int column = pivotColumn; column < size; column++)
                    matrix[row, column] -= factor * matrix[pivotColumn, column];
                rightHandSide[row] -= factor * rightHandSide[pivotColumn];
            }
        }

        for (int i = 0; i < size; i++)
        {
            solution[i] = rightHandSide[i];
            if (double.IsNaN(solution[i]) || double.IsInfinity(solution[i]))
                return false;
        }

        return true;
    }

    internal static Vector3 Evaluate(
        Vector3 origin,
        Vector3 axisU,
        Vector3 axisV,
        Vector3 axisUv,
        Vector2 uv)
    {
        return origin + axisU * uv.x + axisV * uv.y + axisUv * (uv.x * uv.y);
    }
}

/// <summary>
/// Board calibration that never re-estimates the stylus tip offset. Each point
/// is already a robust average of a steady screen-contact window. Nine 3x3
/// contacts define one physical plane and four continuous in-plane bilinear
/// patches. The older affine/global-bilinear fit helpers remain below as
/// preserved legacy code, but the stable mode commits all nine control points.
/// </summary>
internal sealed class StableTouchPlaneBoardCalibration
{
    public const int TrainingPointCount = 9;
    public const int ValidationPointCount = 5;
    public const int TotalPointCount = TrainingPointCount + ValidationPointCount;

    private struct MappingCandidate
    {
        public Vector3 origin;
        public Vector3 axisU;
        public Vector3 axisV;
        public Vector3 axisUv;
        public float totalRmsMm;
        public float normalRmsMm;
        public float tangentialRmsMm;
        public float maximumErrorMm;
    }

    private struct ValidationMetrics
    {
        public float totalRmsMm;
        public float normalRmsMm;
        public float tangentialRmsMm;
        public float maximumErrorMm;
        public float maximumNormalErrorMm;
        public float maximumTangentialErrorMm;
        public int worstIndex;
        public Vector3[] predicted;
    }

    private readonly List<Vector2> trainingTouchUvs =
        new List<Vector2>(TrainingPointCount);
    private readonly List<int> trainingTargetIndices =
        new List<int>(TrainingPointCount);
    private readonly List<Vector3> trainingTipDeviceMm =
        new List<Vector3>(TrainingPointCount);
    private readonly List<Vector3> trainingGimbalPositionDeviceMm =
        new List<Vector3>(TrainingPointCount);
    private readonly List<Quaternion> trainingGimbalRotationDevice =
        new List<Quaternion>(TrainingPointCount);
    private readonly List<Vector2> validationTouchUvs =
        new List<Vector2>(ValidationPointCount);
    private readonly List<Vector3> validationTipDeviceMm =
        new List<Vector3>(ValidationPointCount);
    private readonly List<Vector3> validationGimbalPositionDeviceMm =
        new List<Vector3>(ValidationPointCount);
    private readonly List<Quaternion> validationGimbalRotationDevice =
        new List<Quaternion>(ValidationPointCount);

    private MappingCandidate affineCandidate;
    private MappingCandidate correctedCandidate;
    private Vector3 planeNormal;
    private Vector3 fixedTipOffsetDeviceMm;
    private bool trainingFitted;
    private bool correctionEligibleFromTraining;
    private TouchPlaneBoardCalibrationResult fittedResult;
    private Vector3[] projectedGridDeviceMm;

    public int TrainingSampleCount => trainingTouchUvs.Count;
    public int ValidationSampleCount => validationTouchUvs.Count;
    public int TotalSampleCount => TrainingSampleCount + ValidationSampleCount;

    public void Reset()
    {
        trainingTouchUvs.Clear();
        trainingTargetIndices.Clear();
        trainingTipDeviceMm.Clear();
        trainingGimbalPositionDeviceMm.Clear();
        trainingGimbalRotationDevice.Clear();
        validationTouchUvs.Clear();
        validationTipDeviceMm.Clear();
        validationGimbalPositionDeviceMm.Clear();
        validationGimbalRotationDevice.Clear();
        affineCandidate = default(MappingCandidate);
        correctedCandidate = default(MappingCandidate);
        planeNormal = Vector3.zero;
        fixedTipOffsetDeviceMm = Vector3.zero;
        trainingFitted = false;
        correctionEligibleFromTraining = false;
        fittedResult = null;
        projectedGridDeviceMm = null;
    }

    public void AddTrainingSample(
        int targetIndex,
        Vector2 touchUv,
        Vector3 tipDeviceMm,
        Vector3 gimbalPositionDeviceMm,
        Quaternion gimbalRotationDevice)
    {
        if (trainingTouchUvs.Count >= TrainingPointCount)
            return;

        trainingTargetIndices.Add(targetIndex);
        trainingTouchUvs.Add(touchUv);
        trainingTipDeviceMm.Add(tipDeviceMm);
        trainingGimbalPositionDeviceMm.Add(gimbalPositionDeviceMm);
        trainingGimbalRotationDevice.Add(gimbalRotationDevice.normalized);
        trainingFitted = false;
        fittedResult = null;
    }

    public void AddValidationSample(
        int targetIndex,
        Vector2 touchUv,
        Vector3 tipDeviceMm,
        Vector3 gimbalPositionDeviceMm,
        Quaternion gimbalRotationDevice)
    {
        if (!trainingFitted || validationTouchUvs.Count >= ValidationPointCount)
            return;

        validationTouchUvs.Add(touchUv);
        validationTipDeviceMm.Add(tipDeviceMm);
        validationGimbalPositionDeviceMm.Add(gimbalPositionDeviceMm);
        validationGimbalRotationDevice.Add(gimbalRotationDevice.normalized);
    }

    public bool TryFitTraining(
        Vector3 loadedTipOffsetDeviceMm,
        bool allowInPlaneXyCorrection,
        float minimumCorrectionImprovementMm,
        out TouchPlaneBoardCalibrationResult result)
    {
        result = CreateResultSnapshot();
        if (trainingTouchUvs.Count != TrainingPointCount)
        {
            result.decision =
                $"Rejected: expected {TrainingPointCount} stable training contacts but received " +
                $"{trainingTouchUvs.Count}.";
            return false;
        }

        fixedTipOffsetDeviceMm = loadedTipOffsetDeviceMm;
        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < trainingTipDeviceMm.Count; i++)
            centroid += trainingTipDeviceMm[i];
        centroid /= trainingTipDeviceMm.Count;

        double[,] covariance = new double[3, 3];
        for (int sampleIndex = 0; sampleIndex < trainingTipDeviceMm.Count; sampleIndex++)
        {
            Vector3 delta = trainingTipDeviceMm[sampleIndex] - centroid;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    covariance[row, column] +=
                        TouchPlaneBoardCalibration.GetComponent(delta, row) *
                        TouchPlaneBoardCalibration.GetComponent(delta, column);
                }
            }
        }

        if (!TouchPlaneBoardCalibration.TryGetSmallestEigenvector(
                covariance,
                out planeNormal))
        {
            result.decision =
                "Rejected: the nine stable contacts do not span a valid physical plane.";
            return false;
        }

        for (int i = 0; i < TrainingPointCount; i++)
        {
            if (trainingTargetIndices[i] != i)
            {
                result.decision =
                    "Rejected: 3x3 training contacts are not in the required row-major target order.";
                return false;
            }
        }
        if (!PiecewiseBilinearGrid.IsValidSourceGrid(trainingTouchUvs.ToArray()))
        {
            result.decision =
                "Rejected: the captured 3x3 touchscreen UV grid is folded or degenerate.";
            return false;
        }

        projectedGridDeviceMm = new Vector3[TrainingPointCount];
        double normalSquared = 0.0;
        float maximumNormalMm = 0f;
        for (int i = 0; i < TrainingPointCount; i++)
        {
            float signedNormal =
                Vector3.Dot(trainingTipDeviceMm[i] - centroid, planeNormal);
            projectedGridDeviceMm[i] =
                trainingTipDeviceMm[i] - planeNormal * signedNormal;
            normalSquared += signedNormal * signedNormal;
            maximumNormalMm = Mathf.Max(maximumNormalMm, Mathf.Abs(signedNormal));
        }

        trainingFitted = true;
        correctionEligibleFromTraining = false;
        result = CreateResultSnapshot();
        result.calibrationMethod = "stable_touch_3x3_flat_piecewise_bilinear_xy";
        result.usedInPlaneXyCorrection = true;
        result.piecewiseGridTouchUvs = trainingTouchUvs.ToArray();
        result.piecewiseGridDeviceMm = (Vector3[])projectedGridDeviceMm.Clone();
        result.piecewiseGridWorld = Array.Empty<Vector3>();
        result.planeOriginDeviceMm = projectedGridDeviceMm[0];
        result.planeAxisUDeviceMm = projectedGridDeviceMm[2] - projectedGridDeviceMm[0];
        result.planeAxisVDeviceMm = projectedGridDeviceMm[6] - projectedGridDeviceMm[0];
        result.planeAxisUvDeviceMm =
            projectedGridDeviceMm[8] -
            result.planeOriginDeviceMm -
            result.planeAxisUDeviceMm -
            result.planeAxisVDeviceMm;
        result.trainingNormalRmsMm =
            (float)Math.Sqrt(normalSquared / TrainingPointCount);
        result.trainingTangentialRmsMm = 0f;
        result.trainingRmsMm = result.trainingNormalRmsMm;
        result.trainingMaxResidualMm = maximumNormalMm;
        result.jointSolveRmsMm = 0f;
        result.decision =
            $"3x3 piecewise-bilinear XY grid fitted on one physical plane. " +
            $"Training normal/Z RMS {result.trainingNormalRmsMm:0.00} mm; " +
            "in-plane control-point residual is zero by construction.";
        fittedResult = result;
        return true;
    }

    public bool TryFinalizeValidation(
        float maximumTrainingNormalRmsMm,
        float maximumTrainingTangentialRmsMm,
        float maximumValidationNormalRmsMm,
        float maximumValidationTangentialRmsMm,
        bool allowInPlaneXyCorrection,
        float minimumCorrectionImprovementMm,
        out TouchPlaneBoardCalibrationResult result)
    {
        result = fittedResult ?? CreateResultSnapshot();
        if (!trainingFitted)
        {
            result.decision =
                "Rejected: stable 3x3 training must be fitted before held-out validation.";
            return false;
        }
        if (validationTouchUvs.Count != ValidationPointCount)
        {
            result.decision =
                $"Rejected: expected {ValidationPointCount} held-out contacts but received " +
                $"{validationTouchUvs.Count}.";
            return false;
        }

        ValidationMetrics selectedValidation = EvaluatePiecewiseValidation();
        result = CreateResultSnapshot();
        result.calibrationMethod = "stable_touch_3x3_flat_piecewise_bilinear_xy";
        result.usedInPlaneXyCorrection = true;
        result.piecewiseGridTouchUvs = trainingTouchUvs.ToArray();
        result.piecewiseGridDeviceMm = (Vector3[])projectedGridDeviceMm.Clone();
        result.piecewiseGridWorld = Array.Empty<Vector3>();
        result.planeOriginDeviceMm = projectedGridDeviceMm[0];
        result.planeAxisUDeviceMm = projectedGridDeviceMm[2] - projectedGridDeviceMm[0];
        result.planeAxisVDeviceMm = projectedGridDeviceMm[6] - projectedGridDeviceMm[0];
        result.planeAxisUvDeviceMm =
            projectedGridDeviceMm[8] -
            result.planeOriginDeviceMm -
            result.planeAxisUDeviceMm -
            result.planeAxisVDeviceMm;
        result.trainingRmsMm = fittedResult.trainingRmsMm;
        result.trainingNormalRmsMm = fittedResult.trainingNormalRmsMm;
        result.trainingTangentialRmsMm = 0f;
        result.trainingMaxResidualMm = fittedResult.trainingMaxResidualMm;

        result.validationTouchUvs = validationTouchUvs.ToArray();
        result.validationMeasuredPointsDeviceMm = validationTipDeviceMm.ToArray();
        result.validationPredictedPointsDeviceMm = selectedValidation.predicted;
        result.validationErrorMm = selectedValidation.totalRmsMm;
        result.validationNormalErrorMm = selectedValidation.normalRmsMm;
        result.validationTangentialErrorMm = selectedValidation.tangentialRmsMm;
        result.validationMaximumErrorMm = selectedValidation.maximumErrorMm;
        result.validationMaximumNormalErrorMm =
            selectedValidation.maximumNormalErrorMm;
        result.validationMaximumTangentialErrorMm =
            selectedValidation.maximumTangentialErrorMm;

        int worst = Mathf.Clamp(selectedValidation.worstIndex, 0, ValidationPointCount - 1);
        result.validationTouchUv = validationTouchUvs[worst];
        result.validationGimbalPositionDeviceMm =
            validationGimbalPositionDeviceMm[worst];
        result.validationGimbalRotationDevice =
            validationGimbalRotationDevice[worst];
        result.validationMeasuredDeviceMm = validationTipDeviceMm[worst];
        result.validationPredictedDeviceMm = selectedValidation.predicted[worst];

        bool trainingNormalPass =
            result.trainingNormalRmsMm <=
                Mathf.Max(0f, maximumTrainingNormalRmsMm);
        bool trainingTangentPass =
            result.trainingTangentialRmsMm <=
                Mathf.Max(0f, maximumTrainingTangentialRmsMm);
        bool normalPass =
            result.validationNormalErrorMm <= Mathf.Max(0f, maximumValidationNormalRmsMm) &&
            result.validationMaximumNormalErrorMm <=
                Mathf.Max(0f, maximumValidationNormalRmsMm);
        bool tangentPass =
            result.validationTangentialErrorMm <=
                Mathf.Max(0f, maximumValidationTangentialRmsMm) &&
            result.validationMaximumTangentialErrorMm <=
                Mathf.Max(0f, maximumValidationTangentialRmsMm);
        result.accepted =
            trainingNormalPass && trainingTangentPass && normalPass && tangentPass;

        if (!trainingNormalPass || !trainingTangentPass)
        {
            result.decision =
                $"Rejected: 3x3 training normal/Z RMS " +
                $"{result.trainingNormalRmsMm:0.00} mm (limit " +
                $"{maximumTrainingNormalRmsMm:0.00}) or tangent/XY RMS " +
                $"{result.trainingTangentialRmsMm:0.00} mm (limit " +
                $"{maximumTrainingTangentialRmsMm:0.00}) exceeded its limit.";
        }
        else if (!normalPass)
        {
            result.decision =
                $"Rejected: five-point held-out normal/Z RMS " +
                $"{result.validationNormalErrorMm:0.00} mm or max " +
                $"{result.validationMaximumNormalErrorMm:0.00} mm exceeds " +
                $"{maximumValidationNormalRmsMm:0.00} mm.";
        }
        else if (!tangentPass)
        {
            result.decision =
                $"Rejected: five-point held-out tangent/XY RMS " +
                $"{result.validationTangentialErrorMm:0.00} mm or max " +
                $"{result.validationMaximumTangentialErrorMm:0.00} mm exceeds " +
                $"{maximumValidationTangentialRmsMm:0.00} mm.";
        }
        else
        {
            result.decision =
                $"Accepted: {result.calibrationMethod}; training RMS " +
                $"{result.trainingRmsMm:0.00} mm, five-point held-out total/normal/tangent RMS " +
                $"{result.validationErrorMm:0.00}/{result.validationNormalErrorMm:0.00}/" +
                $"{result.validationTangentialErrorMm:0.00} mm, max " +
                $"{result.validationMaximumErrorMm:0.00} mm.";
        }

        fittedResult = result;
        return true;
    }

    private TouchPlaneBoardCalibrationResult CreateResultSnapshot()
    {
        return new TouchPlaneBoardCalibrationResult
        {
            timestampUtc = DateTimeOffset.UtcNow.ToString("o"),
            trainingTouchUvs = trainingTouchUvs.ToArray(),
            trainingTargetIndices = trainingTargetIndices.ToArray(),
            trainingGimbalPositionDeviceMm =
                trainingGimbalPositionDeviceMm.ToArray(),
            trainingGimbalRotationDevice = trainingGimbalRotationDevice.ToArray(),
            trainingTipDeviceMm = trainingTipDeviceMm.ToArray(),
            trainingTipWorld = Array.Empty<Vector3>(),
            solvedTipOffsetDeviceMm = fixedTipOffsetDeviceMm,
            solvedTipOffsetMagnitudeMm = fixedTipOffsetDeviceMm.magnitude,
            validationTouchUvs = validationTouchUvs.ToArray(),
            validationMeasuredPointsDeviceMm = validationTipDeviceMm.ToArray(),
            validationPredictedPointsDeviceMm = Array.Empty<Vector3>(),
            piecewiseGridTouchUvs = trainingTouchUvs.ToArray(),
            piecewiseGridDeviceMm = projectedGridDeviceMm != null
                ? (Vector3[])projectedGridDeviceMm.Clone()
                : Array.Empty<Vector3>(),
            piecewiseGridWorld = Array.Empty<Vector3>(),
            boardCorners = Array.Empty<Vector3>()
        };
    }

    private static void ApplyCandidateToResult(
        TouchPlaneBoardCalibrationResult result,
        MappingCandidate candidate,
        bool usedCorrection,
        string method)
    {
        result.calibrationMethod = method;
        result.usedInPlaneXyCorrection = usedCorrection;
        result.planeOriginDeviceMm = candidate.origin;
        result.planeAxisUDeviceMm = candidate.axisU;
        result.planeAxisVDeviceMm = candidate.axisV;
        result.planeAxisUvDeviceMm = candidate.axisUv;
        result.trainingRmsMm = candidate.totalRmsMm;
        result.trainingNormalRmsMm = candidate.normalRmsMm;
        result.trainingTangentialRmsMm = candidate.tangentialRmsMm;
        result.trainingMaxResidualMm = candidate.maximumErrorMm;
        result.jointSolveRmsMm = 0f;
    }

    private ValidationMetrics EvaluatePiecewiseValidation()
    {
        ValidationMetrics metrics = new ValidationMetrics
        {
            worstIndex = 0,
            predicted = new Vector3[validationTouchUvs.Count]
        };
        Vector2[] sourceGrid = trainingTouchUvs.ToArray();
        double totalSquared = 0.0;
        double normalSquared = 0.0;
        double tangentSquared = 0.0;
        for (int i = 0; i < validationTouchUvs.Count; i++)
        {
            if (!PiecewiseBilinearGrid.TryScreenUvToWorld(
                    sourceGrid,
                    projectedGridDeviceMm,
                    validationTouchUvs[i],
                    out Vector3 predicted))
            {
                metrics.maximumErrorMm = float.PositiveInfinity;
                metrics.maximumNormalErrorMm = float.PositiveInfinity;
                metrics.maximumTangentialErrorMm = float.PositiveInfinity;
                metrics.totalRmsMm = float.PositiveInfinity;
                metrics.normalRmsMm = float.PositiveInfinity;
                metrics.tangentialRmsMm = float.PositiveInfinity;
                return metrics;
            }

            metrics.predicted[i] = predicted;
            Vector3 residual = validationTipDeviceMm[i] - predicted;
            float signedNormal = Vector3.Dot(residual, planeNormal);
            Vector3 tangent = residual - planeNormal * signedNormal;
            float total = residual.magnitude;
            metrics.maximumNormalErrorMm =
                Mathf.Max(metrics.maximumNormalErrorMm, Mathf.Abs(signedNormal));
            metrics.maximumTangentialErrorMm =
                Mathf.Max(metrics.maximumTangentialErrorMm, tangent.magnitude);
            totalSquared += residual.sqrMagnitude;
            normalSquared += signedNormal * signedNormal;
            tangentSquared += tangent.sqrMagnitude;
            if (total > metrics.maximumErrorMm)
            {
                metrics.maximumErrorMm = total;
                metrics.worstIndex = i;
            }
        }

        float count = Mathf.Max(1, validationTouchUvs.Count);
        metrics.totalRmsMm = (float)Math.Sqrt(totalSquared / count);
        metrics.normalRmsMm = (float)Math.Sqrt(normalSquared / count);
        metrics.tangentialRmsMm = (float)Math.Sqrt(tangentSquared / count);
        return metrics;
    }

    private ValidationMetrics EvaluateValidation(MappingCandidate candidate)
    {
        ValidationMetrics metrics = new ValidationMetrics
        {
            worstIndex = 0,
            predicted = new Vector3[validationTouchUvs.Count]
        };
        double totalSquared = 0.0;
        double normalSquared = 0.0;
        double tangentSquared = 0.0;
        for (int i = 0; i < validationTouchUvs.Count; i++)
        {
            Vector3 predicted = TouchPlaneBoardCalibration.Evaluate(
                candidate.origin,
                candidate.axisU,
                candidate.axisV,
                candidate.axisUv,
                validationTouchUvs[i]);
            metrics.predicted[i] = predicted;
            Vector3 residual = validationTipDeviceMm[i] - predicted;
            float signedNormal = Vector3.Dot(residual, planeNormal);
            Vector3 tangent = residual - planeNormal * signedNormal;
            float total = residual.magnitude;
            metrics.maximumNormalErrorMm =
                Mathf.Max(metrics.maximumNormalErrorMm, Mathf.Abs(signedNormal));
            metrics.maximumTangentialErrorMm =
                Mathf.Max(metrics.maximumTangentialErrorMm, tangent.magnitude);
            totalSquared += residual.sqrMagnitude;
            normalSquared += signedNormal * signedNormal;
            tangentSquared += tangent.sqrMagnitude;
            if (total > metrics.maximumErrorMm)
            {
                metrics.maximumErrorMm = total;
                metrics.worstIndex = i;
            }
        }

        float count = Mathf.Max(1, validationTouchUvs.Count);
        metrics.totalRmsMm = (float)Math.Sqrt(totalSquared / count);
        metrics.normalRmsMm = (float)Math.Sqrt(normalSquared / count);
        metrics.tangentialRmsMm = (float)Math.Sqrt(tangentSquared / count);
        return metrics;
    }

    private static bool TryFitPlanarMapping(
        IList<Vector2> sampleUvs,
        Vector3[] measured,
        Vector3 planeCentroid,
        Vector3 normal,
        bool includeUvCorrection,
        out MappingCandidate candidate)
    {
        candidate = default(MappingCandidate);
        int coefficientCount = includeUvCorrection ? 4 : 3;
        double[,] normalMatrix = new double[coefficientCount, coefficientCount];
        double[][] rightHandSide =
        {
            new double[coefficientCount],
            new double[coefficientCount],
            new double[coefficientCount]
        };
        double[] design = new double[coefficientCount];

        for (int sampleIndex = 0; sampleIndex < sampleUvs.Count; sampleIndex++)
        {
            Vector3 delta = measured[sampleIndex] - planeCentroid;
            Vector3 projected =
                measured[sampleIndex] - normal * Vector3.Dot(delta, normal);
            Vector2 uv = sampleUvs[sampleIndex];
            design[0] = 1.0;
            design[1] = uv.x;
            design[2] = uv.y;
            if (includeUvCorrection)
                design[3] = uv.x * uv.y;

            for (int row = 0; row < coefficientCount; row++)
            {
                for (int column = 0; column < coefficientCount; column++)
                    normalMatrix[row, column] += design[row] * design[column];
                for (int coordinate = 0; coordinate < 3; coordinate++)
                {
                    rightHandSide[coordinate][row] +=
                        design[row] *
                        TouchPlaneBoardCalibration.GetComponent(projected, coordinate);
                }
            }
        }

        double[][] solved = new double[3][];
        for (int coordinate = 0; coordinate < 3; coordinate++)
        {
            if (!TouchPlaneBoardCalibration.TrySolveLinearSystem(
                    TouchPlaneBoardCalibration.CloneMatrix(normalMatrix),
                    (double[])rightHandSide[coordinate].Clone(),
                    out solved[coordinate]))
            {
                return false;
            }
        }

        candidate.origin = new Vector3(
            (float)solved[0][0],
            (float)solved[1][0],
            (float)solved[2][0]);
        candidate.axisU = new Vector3(
            (float)solved[0][1],
            (float)solved[1][1],
            (float)solved[2][1]);
        candidate.axisV = new Vector3(
            (float)solved[0][2],
            (float)solved[1][2],
            (float)solved[2][2]);
        candidate.axisUv = includeUvCorrection
            ? new Vector3(
                (float)solved[0][3],
                (float)solved[1][3],
                (float)solved[2][3])
            : Vector3.zero;

        // All mapping terms are explicitly constrained to the same physical
        // plane. The optional XY correction therefore cannot create Z bowing.
        candidate.origin -= normal *
            Vector3.Dot(candidate.origin - planeCentroid, normal);
        candidate.axisU -= normal * Vector3.Dot(candidate.axisU, normal);
        candidate.axisV -= normal * Vector3.Dot(candidate.axisV, normal);
        candidate.axisUv -= normal * Vector3.Dot(candidate.axisUv, normal);
        if (candidate.axisU.sqrMagnitude < 1f ||
            candidate.axisV.sqrMagnitude < 1f ||
            Vector3.Cross(candidate.axisU, candidate.axisV).sqrMagnitude < 1f)
        {
            return false;
        }

        double totalSquared = 0.0;
        double normalSquared = 0.0;
        double tangentSquared = 0.0;
        for (int i = 0; i < sampleUvs.Count; i++)
        {
            Vector3 predicted = TouchPlaneBoardCalibration.Evaluate(
                candidate.origin,
                candidate.axisU,
                candidate.axisV,
                candidate.axisUv,
                sampleUvs[i]);
            Vector3 residual = measured[i] - predicted;
            float signedNormal = Vector3.Dot(residual, normal);
            Vector3 tangent = residual - normal * signedNormal;
            float total = residual.magnitude;
            totalSquared += residual.sqrMagnitude;
            normalSquared += signedNormal * signedNormal;
            tangentSquared += tangent.sqrMagnitude;
            candidate.maximumErrorMm = Mathf.Max(candidate.maximumErrorMm, total);
        }

        float count = Mathf.Max(1, sampleUvs.Count);
        candidate.totalRmsMm = (float)Math.Sqrt(totalSquared / count);
        candidate.normalRmsMm = (float)Math.Sqrt(normalSquared / count);
        candidate.tangentialRmsMm = (float)Math.Sqrt(tangentSquared / count);
        return true;
    }
}
