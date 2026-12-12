using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

public class GomokuExperimentLogger : MonoBehaviour
{
    public const string CurrentSchemaVersion = "2.6.0";

    private const string LegacyEventHeader = "timestamp_local,t_mono_ms,participant_id,session_id,xai_cond,haptic_cond,game_no,move_no,event_type,payload_json";
    private const string EventHeader = LegacyEventHeader + ",block_id,run_id";
    private const string ObsoleteUtcEventHeader = "timestamp_utc,t_mono_ms,participant_id,session_id,xai_cond,haptic_cond,game_no,move_no,event_type,payload_json";
    private const string LegacyHapticHeader = "t_mono_ms,stylus_x,stylus_y,stylus_z,vel_x,vel_y,vel_z,cmd_force_x,cmd_force_y,cmd_force_z,forcefield_active,target_cell_x,target_cell_y,move_no";
    private const string TipHapticHeader = "t_mono_ms,stylus_x,stylus_y,stylus_z,vel_x,vel_y,vel_z,cmd_force_x,cmd_force_y,cmd_force_z,forcefield_active,target_cell_x,target_cell_y,move_no,tip_x,tip_y,tip_z";
    private const string PreviousHapticHeader = "t_mono_ms,stylus_x,stylus_y,stylus_z,vel_x,vel_y,vel_z,cmd_force_x,cmd_force_y,cmd_force_z,forcefield_active,target_cell_x,target_cell_y,move_no,tip_x,tip_y,tip_z,actual_force_x,actual_force_y,actual_force_z,actual_force_n";
    private const string HapticHeader = PreviousHapticHeader +
        ",timestamp_local,experiment_id,block_id,game_no,mode,mode_label,phase,forcefield_type,force_reference_kind,force_reference_x,force_reference_y,force_reference_z,touch_contact,stylus_button_pressed,device_connected,frame_delta_ms,sample_delta_ms,mid_air_target_active,mid_air_target_x,mid_air_target_y,mid_air_target_z" +
        ",gimbal_x,gimbal_y,gimbal_z,gimbal_world_x,gimbal_world_y,gimbal_world_z,run_id,move_event_id,trial_id" +
        ",touch_input_type,touch_classification_method,touch_classification_reliable";
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(true);
    private static readonly byte[] Utf8Bom = Utf8WithBom.GetPreamble();
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [Header("Experiment Session")]
    public bool loggingEnabled = true;
    public bool initializeOnAwake = false;
    public string experimentId = "";
    public string participantId = "";
    public int sessionNo = 0;
    public string sessionId = "";
    public string orderPos = "";
    [Tooltip("Join key shared with the post-condition questionnaire (for example B01).")]
    public string blockId = "unassigned";
    public string confidenceGroup = "unassigned";
    public string hapticOrder = "unassigned";
    public string session2ModeOrder = "unassigned";
    public string buildCommitHash = "unknown";
    public string engineVersion = "unknown";
    public string modelVersion = "unknown";
    public int randomSeed = 0;
    public string schemaVersion = CurrentSchemaVersion;
    public string intendedMoveRule = "first selected cell; conflict intent fixed on first non-AI recommendation selection";

    [Header("Output")]
    [Tooltip("Data root (for example ...\\data) or a legacy experiment folder (...\\data\\Exp1). Participant IDs are saved exactly as entered after path sanitization. IDs beginning with P are stored under Pilot; all other IDs are stored under Main.")]
    public string logDirectory = @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data";
    [Tooltip("Optional filename suffix used to keep run variants in separate files within the same session directory.")]
    public string fileNameTag = "";

    public string XaiCondition { get; private set; } = "off";
    public string HapticCondition { get; private set; } = "none";
    public int CurrentGameNo { get; set; } = 1;
    public int CurrentMoveNo { get; set; }

    private readonly ConcurrentQueue<string> eventQueue = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<string> hapticQueue = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<string> apiQueue = new ConcurrentQueue<string>();
    private readonly Stopwatch stopwatch = new Stopwatch();
    private Thread workerThread;
    private volatile bool workerRunning;
    private volatile string lastError = string.Empty;
    private bool initialized;
    private bool stopped;
    private string eventLogPath;
    private string hapticStreamPath;
    private string apiLogPath;
    private string sessionLogDirectory;
    private string runId;
    private readonly Dictionary<string, HapticMoveAccumulator> hapticMoveAccumulators = new Dictionary<string, HapticMoveAccumulator>();

    public long MonoMs => stopwatch.ElapsedMilliseconds;
    public string ExperimentCode => BuildExperimentCode(experimentId);
    public string ParticipantCode => BuildParticipantCode(participantId);
    public string StudyPhaseCode => BuildStudyPhaseCode(participantId);
    public string SessionCode => BuildSessionCode(sessionNo);
    public string SessionId => ExperimentCode + "_" + ParticipantCode + "_" + SessionCode;
    public string SessionFileStem
    {
        get
        {
            string tag = SanitizePathSegment(fileNameTag);
            return string.IsNullOrWhiteSpace(tag) ? SessionId : SessionId + "_" + tag;
        }
    }
    public string ExperimentLogDirectory => BuildExperimentDirectory(logDirectory, experimentId, participantId);
    public string SessionLogDirectory => sessionLogDirectory;
    public string RunId => runId;
    public bool IsInitialized => initialized;
    public bool IsStopped => stopped;
    public bool IsWorkerAlive => workerThread != null && workerThread.IsAlive;
    public string LastError => lastError;
    public string EventLogPath => eventLogPath;
    public string HapticStreamPath => hapticStreamPath;
    public string ApiLogPath => apiLogPath;

    public struct HapticSampleMetadata
    {
        public string mode;
        public string modeLabel;
        public string phase;
        public string forcefieldType;
        public string forceReferenceKind;
        public Vector3 forceReferenceWorld;
        public bool touchContact;
        public bool stylusButtonPressed;
        public bool deviceConnected;
        public float frameDeltaMs;
        public float sampleDeltaMs;
        public int gameNo;
        public bool midAirTargetActive;
        public Vector3 midAirTargetWorld;
        /// <summary>Raw gimbal-joint translation from the device pose, in device coordinates (mm).</summary>
        public Vector3 gimbalDeviceMm;
        /// <summary>Raw gimbal-joint position transformed into Unity world coordinates (m).</summary>
        public Vector3 gimbalWorld;
        public string moveEventId;
        public string trialId;
        /// <summary>Normalized active contact source: none, hand, pen, mouse, or unknown.</summary>
        public string touchInputType;
        public string touchClassificationMethod;
        public bool touchClassificationReliable;
    }

    /// <summary>Time-integrated force-field summary for one game move.</summary>
    public struct HapticMoveSummary
    {
        public bool hasSamples;
        public int sampleCount;
        public float forceImpulseNs;
        public float actualForceImpulseNs;
        public float maxForceN;
        public float meanForceN;
        public float actualMeanForceN;
        public float dwellTimeMs;
        public int directionReversalCount;
    }

    private sealed class HapticMoveAccumulator
    {
        public int sampleCount;
        public float forceImpulseNs;
        public float actualForceImpulseNs;
        public float maxForceN;
        public float weightedForceSum;
        public float weightedActualForceSum;
        public float dwellSeconds;
        public int directionReversalCount;
        public Vector3 lastNonZeroForce;
        public bool hasLastNonZeroForce;
    }

    private void Awake()
    {
        if (initializeOnAwake)
            InitializeIfNeeded();
    }

    private void OnApplicationQuit()
    {
        StopAndFlush();
    }

    private void OnDestroy()
    {
        StopAndFlush();
    }

    public void InitializeIfNeeded()
    {
        if (initialized || !loggingEnabled)
            return;

        lastError = string.Empty;
        stopped = false;

        try
        {
            sessionId = SessionId;
            runId = Guid.NewGuid().ToString("N");

            if (randomSeed == 0)
                randomSeed = Environment.TickCount;

            sessionLogDirectory = Path.Combine(ExperimentLogDirectory, ParticipantCode, SessionCode);
            Directory.CreateDirectory(sessionLogDirectory);
            eventLogPath = Path.Combine(sessionLogDirectory, SessionFileStem + "_log.csv");
            hapticStreamPath = Path.Combine(sessionLogDirectory, SessionFileStem + "_haptic_stream.csv");
            apiLogPath = Path.Combine(sessionLogDirectory, SessionFileStem + "_api_log.jsonl");
            EnsureHeader(eventLogPath, EventHeader);
            EnsureHeader(hapticStreamPath, HapticHeader);

            stopwatch.Restart();
            workerRunning = true;
            workerThread = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "GomokuExperimentLogger"
            };
            workerThread.Start();
            initialized = true;
        }
        catch (Exception ex)
        {
            initialized = false;
            stopped = true;
            workerRunning = false;
            lastError = "Initialization failed: " + ex.Message;
            UnityEngine.Debug.LogError("[Gomoku][Logging] " + lastError);
        }
    }

    public bool TryGetHealth(out string detail)
    {
        if (!loggingEnabled)
        {
            detail = "loggingEnabled is OFF";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(lastError))
        {
            detail = lastError;
            return false;
        }

        if (!initialized)
        {
            detail = "logger is not initialized";
            return false;
        }

        if (stopped)
        {
            detail = "logger has stopped";
            return false;
        }

        if (!workerRunning || workerThread == null || !workerThread.IsAlive)
        {
            detail = "log writer thread is not running";
            return false;
        }

        try
        {
            if (string.IsNullOrWhiteSpace(eventLogPath))
            {
                detail = "event log path is empty";
                return false;
            }

            string expectedDirectory = Path.Combine(ExperimentLogDirectory, ParticipantCode, SessionCode);
            string expectedEventLogPath = Path.Combine(expectedDirectory, SessionFileStem + "_log.csv");
            if (!string.Equals(
                    Path.GetFullPath(eventLogPath),
                    Path.GetFullPath(expectedEventLogPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                detail = "logger identity changed but writer still targets " + Path.GetFileName(eventLogPath);
                return false;
            }

            if (!File.Exists(eventLogPath))
            {
                detail = "event log file was not created";
                return false;
            }

            if (string.IsNullOrWhiteSpace(hapticStreamPath) || !File.Exists(hapticStreamPath))
            {
                detail = "haptic stream file was not created";
                return false;
            }
        }
        catch (Exception ex)
        {
            detail = "log file check failed: " + ex.Message;
            return false;
        }

        detail = "OK: " + Path.GetFileName(eventLogPath);
        return true;
    }

    public void SetConditions(string xaiCond, string hapticCond)
    {
        XaiCondition = string.IsNullOrWhiteSpace(xaiCond) ? "off" : xaiCond;
        HapticCondition = string.IsNullOrWhiteSpace(hapticCond) ? "none" : hapticCond;
    }

    public void LogEvent(string eventType, string payloadJson, int? gameNo = null, int? moveNo = null)
    {
        if (!loggingEnabled)
            return;

        InitializeIfNeeded();
        if (!initialized)
            return;

        string line = string.Join(",",
            Csv(DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", Inv)),
            MonoMs.ToString(Inv),
            Csv(participantId),
            Csv(sessionId),
            Csv(XaiCondition),
            Csv(HapticCondition),
            gameNo.HasValue ? gameNo.Value.ToString(Inv) : "",
            moveNo.HasValue ? moveNo.Value.ToString(Inv) : "",
            Csv(eventType),
            Csv(string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson),
            Csv(blockId),
            Csv(runId));

        eventQueue.Enqueue(line);
    }

    public void LogApiExchange(string recordType, GomokuApiClient.ApiExchangeRecord record)
    {
        if (!loggingEnabled || record == null)
            return;

        InitializeIfNeeded();
        if (!initialized)
            return;

        apiQueue.Enqueue(JsonObject(
            JsonStringField("record_type", recordType),
            JsonStringField("log_schema_version", CurrentSchemaVersion),
            JsonStringField("timestamp_local", DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", Inv)),
            JsonLongField("t_mono_ms", MonoMs),
            JsonStringField("experiment_id", ExperimentCode),
            JsonStringField("participant_id", ParticipantCode),
            JsonIntField("session_no", sessionNo),
            JsonStringField("block_id", blockId),
            JsonStringField("run_id", string.IsNullOrWhiteSpace(record.run_id) ? runId : record.run_id),
            JsonIntField("game_no", record.game_no),
            JsonIntField("move_no", record.move_no),
            JsonStringField("move_event_id", record.move_event_id),
            JsonStringField("trial_id", record.trial_id),
            JsonIntField("request_seq", record.request_seq),
            JsonStringField("request_id", record.request_id),
            JsonStringField("endpoint", record.endpoint),
            JsonStringField("url", record.url),
            JsonStringField("board_hash", record.board_hash),
            JsonStringField("request_json", record.request_json),
            JsonStringField("response_raw", record.response_raw),
            JsonLongField("latency_ms", record.latency_ms),
            JsonLongField("http_status", record.http_status),
            JsonBoolField("success", record.success),
            JsonIntField("retry_count", record.retry_count),
            JsonStringField("error", record.error)));
    }

    public void LogHapticSample(
        Vector3 stylus,
        Vector3 velocity,
        Vector3 commandedForce,
        bool forcefieldActive,
        int targetCellX,
        int targetCellY,
        int moveNo,
        Vector3 tipDeviceMm,
        Vector3 actualForceNewtons)
    {
        LogHapticSample(stylus, velocity, commandedForce, forcefieldActive, targetCellX, targetCellY,
            moveNo, tipDeviceMm, actualForceNewtons, default(HapticSampleMetadata));
    }

    public void LogHapticSample(
        Vector3 stylus,
        Vector3 velocity,
        Vector3 commandedForce,
        bool forcefieldActive,
        int targetCellX,
        int targetCellY,
        int moveNo,
        Vector3 tipDeviceMm,
        Vector3 actualForceNewtons,
        HapticSampleMetadata metadata)
    {
        if (!loggingEnabled)
            return;

        InitializeIfNeeded();
        if (!initialized)
            return;

        string line = string.Join(",",
            MonoMs.ToString(Inv),
            F(stylus.x),
            F(stylus.y),
            F(stylus.z),
            F(velocity.x),
            F(velocity.y),
            F(velocity.z),
            F(commandedForce.x),
            F(commandedForce.y),
            F(commandedForce.z),
            forcefieldActive ? "1" : "0",
            targetCellX >= 0 ? targetCellX.ToString(Inv) : "",
            targetCellY >= 0 ? targetCellY.ToString(Inv) : "",
            moveNo > 0 ? moveNo.ToString(Inv) : "",
            F(tipDeviceMm.x),
            F(tipDeviceMm.y),
            F(tipDeviceMm.z),
            F(actualForceNewtons.x),
            F(actualForceNewtons.y),
            F(actualForceNewtons.z),
            F(actualForceNewtons.magnitude),
            Csv(DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", Inv)),
            Csv(ExperimentCode),
            Csv(blockId),
            metadata.gameNo > 0 ? metadata.gameNo.ToString(Inv) : "",
            Csv(metadata.mode),
            Csv(metadata.modeLabel),
            Csv(string.IsNullOrWhiteSpace(metadata.phase) ? "idle" : metadata.phase),
            Csv(string.IsNullOrWhiteSpace(metadata.forcefieldType) ? "none" : metadata.forcefieldType),
            Csv(string.IsNullOrWhiteSpace(metadata.forceReferenceKind) ? "none" : metadata.forceReferenceKind),
            F(metadata.forceReferenceWorld.x),
            F(metadata.forceReferenceWorld.y),
            F(metadata.forceReferenceWorld.z),
            metadata.touchContact ? "1" : "0",
            metadata.stylusButtonPressed ? "1" : "0",
            metadata.deviceConnected ? "1" : "0",
            F(metadata.frameDeltaMs),
            F(metadata.sampleDeltaMs),
            metadata.midAirTargetActive ? "1" : "0",
            metadata.midAirTargetActive ? F(metadata.midAirTargetWorld.x) : "",
            metadata.midAirTargetActive ? F(metadata.midAirTargetWorld.y) : "",
            metadata.midAirTargetActive ? F(metadata.midAirTargetWorld.z) : "",
            F(metadata.gimbalDeviceMm.x),
            F(metadata.gimbalDeviceMm.y),
            F(metadata.gimbalDeviceMm.z),
            F(metadata.gimbalWorld.x),
            F(metadata.gimbalWorld.y),
            F(metadata.gimbalWorld.z),
            Csv(runId),
            Csv(metadata.moveEventId),
            Csv(metadata.trialId),
            Csv(string.IsNullOrWhiteSpace(metadata.touchInputType) ? "none" : metadata.touchInputType),
            Csv(string.IsNullOrWhiteSpace(metadata.touchClassificationMethod) ? "none" : metadata.touchClassificationMethod),
            metadata.touchClassificationReliable ? "1" : "0");

        hapticQueue.Enqueue(line);
        AccumulateHapticMoveSummary(metadata.gameNo, moveNo, commandedForce, actualForceNewtons,
            forcefieldActive, metadata.sampleDeltaMs);
    }

    /// <summary>
    /// Returns the current force-field summary without clearing it. The raw
    /// haptic stream remains the source of truth for offline recomputation.
    /// </summary>
    public HapticMoveSummary GetHapticMoveSummary(int gameNo, int moveNo)
    {
        HapticMoveSummary summary = default(HapticMoveSummary);
        if (gameNo <= 0 || moveNo <= 0 || !hapticMoveAccumulators.TryGetValue(HapticMoveKey(gameNo, moveNo), out HapticMoveAccumulator accumulator))
            return summary;

        summary.hasSamples = accumulator.sampleCount > 0;
        summary.sampleCount = accumulator.sampleCount;
        summary.forceImpulseNs = accumulator.forceImpulseNs;
        summary.actualForceImpulseNs = accumulator.actualForceImpulseNs;
        summary.maxForceN = accumulator.maxForceN;
        summary.meanForceN = accumulator.dwellSeconds > 0f
            ? accumulator.weightedForceSum / accumulator.dwellSeconds
            : 0f;
        summary.actualMeanForceN = accumulator.dwellSeconds > 0f
            ? accumulator.weightedActualForceSum / accumulator.dwellSeconds
            : 0f;
        summary.dwellTimeMs = accumulator.dwellSeconds * 1000f;
        summary.directionReversalCount = accumulator.directionReversalCount;
        return summary;
    }

    public void DiscardHapticMoveSummary(int gameNo, int moveNo)
    {
        hapticMoveAccumulators.Remove(HapticMoveKey(gameNo, moveNo));
    }

    private void AccumulateHapticMoveSummary(int gameNo, int moveNo, Vector3 commandedForce,
        Vector3 actualForce, bool forcefieldActive, float sampleDeltaMs)
    {
        if (!forcefieldActive || gameNo <= 0 || moveNo <= 0)
            return;

        string key = HapticMoveKey(gameNo, moveNo);
        if (!hapticMoveAccumulators.TryGetValue(key, out HapticMoveAccumulator accumulator))
        {
            accumulator = new HapticMoveAccumulator();
            hapticMoveAccumulators[key] = accumulator;
        }

        // Ignore unreasonable gaps caused by pauses/device disconnects. They
        // are still present in the raw stream and quality events for auditing.
        float dtSeconds = Mathf.Clamp(sampleDeltaMs, 0f, 100f) / 1000f;
        float commandMagnitude = commandedForce.magnitude;
        float actualMagnitude = actualForce.magnitude;
        accumulator.sampleCount++;
        accumulator.maxForceN = Mathf.Max(accumulator.maxForceN, commandMagnitude, actualMagnitude);
        accumulator.forceImpulseNs += commandMagnitude * dtSeconds;
        accumulator.actualForceImpulseNs += actualMagnitude * dtSeconds;
        accumulator.weightedForceSum += commandMagnitude * dtSeconds;
        accumulator.weightedActualForceSum += actualMagnitude * dtSeconds;
        accumulator.dwellSeconds += dtSeconds;
        if (commandMagnitude > 0.0001f)
        {
            if (accumulator.hasLastNonZeroForce && Vector3.Dot(accumulator.lastNonZeroForce, commandedForce) < 0f)
                accumulator.directionReversalCount++;
            accumulator.lastNonZeroForce = commandedForce;
            accumulator.hasLastNonZeroForce = true;
        }
    }

    private static string HapticMoveKey(int gameNo, int moveNo)
    {
        return gameNo.ToString(Inv) + ":" + moveNo.ToString(Inv);
    }

    public void StopAndFlush()
    {
        if (stopped)
            return;

        stopped = true;
        workerRunning = false;

        if (workerThread != null && workerThread.IsAlive)
            workerThread.Join(2500);

        try
        {
            DrainOnce();
        }
        catch (Exception ex)
        {
            lastError = "Final log flush failed: " + ex.Message;
            UnityEngine.Debug.LogError("[Gomoku][Logging] " + lastError);
        }
    }

    private void WorkerLoop()
    {
        try
        {
            while (workerRunning || !eventQueue.IsEmpty || !hapticQueue.IsEmpty || !apiQueue.IsEmpty)
            {
                DrainOnce();
                Thread.Sleep(1000);
            }
        }
        catch (Exception ex)
        {
            lastError = "Log writer failed: " + ex.Message;
            workerRunning = false;
        }
    }

    private void DrainOnce()
    {
        if (!string.IsNullOrEmpty(eventLogPath))
            DrainQueue(eventQueue, eventLogPath);

        if (!string.IsNullOrEmpty(hapticStreamPath))
            DrainQueue(hapticQueue, hapticStreamPath);

        if (!string.IsNullOrEmpty(apiLogPath))
            DrainQueue(apiQueue, apiLogPath);
    }

    private static void DrainQueue(ConcurrentQueue<string> queue, string path)
    {
        if (queue.IsEmpty)
            return;

        using (StreamWriter writer = new StreamWriter(path, true, Utf8WithBom))
        {
            while (queue.TryDequeue(out string line))
                writer.WriteLine(line);

            writer.Flush();
        }
    }

    public static string BuildParticipantCode(string participantId)
    {
        string value = SanitizePathSegment(participantId);
        if (string.IsNullOrWhiteSpace(value))
            value = "000";

        return value;
    }

    public static string BuildStudyPhaseCode(string participantId)
    {
        string value = string.IsNullOrWhiteSpace(participantId) ? string.Empty : participantId.Trim();
        return value.StartsWith("P", StringComparison.OrdinalIgnoreCase) ? "Pilot" : "Main";
    }

    public static bool IsAutomaticTestParticipant(string participantId)
    {
        string participantCode = BuildParticipantCode(participantId);
        return string.Equals(participantCode, "000", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(participantCode, "P000", StringComparison.OrdinalIgnoreCase);
    }

    public static int FindNextSessionNumber(string baseDirectory, string experimentId, string participantId)
    {
        string experimentDirectory = BuildExperimentDirectory(baseDirectory, experimentId, participantId);
        string participantCode = BuildParticipantCode(participantId);
        List<string> participantDirectories = new List<string>
        {
            Path.Combine(experimentDirectory, participantCode)
        };

        // Numeric IDs were previously forced into a P-prefixed directory.
        // Scan that legacy Main directory too so 01/P01/S1 continues as 01/S2
        // after participant IDs start being preserved exactly.
        if (!participantCode.StartsWith("P", StringComparison.OrdinalIgnoreCase))
            participantDirectories.Add(Path.Combine(experimentDirectory, "P" + participantCode));

        int maximumSession = 0;
        try
        {
            foreach (string participantDirectory in participantDirectories)
            {
                if (!Directory.Exists(participantDirectory))
                    continue;

                foreach (string directory in Directory.EnumerateDirectories(participantDirectory, "S*", SearchOption.TopDirectoryOnly))
                {
                    string name = Path.GetFileName(directory);
                    if (name.Length > 1 && int.TryParse(name.Substring(1), NumberStyles.Integer, Inv, out int sessionNo))
                        maximumSession = Math.Max(maximumSession, sessionNo);
                }
            }
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogWarning("[ExperimentLogger] Could not scan automatic test sessions: " + ex.Message);
        }

        return maximumSession + 1;
    }

    public static string BuildSessionCode(int sessionNo)
    {
        return "S" + Math.Max(1, sessionNo).ToString(Inv);
    }

    public static string BuildExperimentCode(string experimentId)
    {
        string value = SanitizePathSegment(experimentId);
        return string.IsNullOrWhiteSpace(value) ? "ExpUnassigned" : value;
    }

    /// <summary>
    /// Returns the folder that owns one experiment and study phase. Accepts
    /// the common data root as well as legacy/current preselected folders, so
    /// Inspector overrides cannot duplicate Pilot/Main or Exp1/Exp2 segments.
    /// </summary>
    public static string BuildExperimentDirectory(string baseDirectory, string experimentId, string participantId)
    {
        string root = string.IsNullOrWhiteSpace(baseDirectory)
            ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\data"
            : baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string experimentCode = BuildExperimentCode(experimentId);
        string lastSegment = Path.GetFileName(root);

        if (IsExperimentFolderName(lastSegment))
        {
            string parent = Path.GetDirectoryName(root);
            if (!string.IsNullOrWhiteSpace(parent))
                root = parent;
        }

        lastSegment = Path.GetFileName(root);
        if (string.Equals(lastSegment, "Pilot", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(lastSegment, "Main", StringComparison.OrdinalIgnoreCase))
        {
            string parent = Path.GetDirectoryName(root);
            if (!string.IsNullOrWhiteSpace(parent))
                root = parent;
        }

        return Path.Combine(root, BuildStudyPhaseCode(participantId), experimentCode);
    }

    public static string BuildExperimentDirectory(string baseDirectory, string experimentId)
    {
        return BuildExperimentDirectory(baseDirectory, experimentId, string.Empty);
    }

    public static string BuildSessionDirectory(string baseDirectory, string experimentId, string participantId, int sessionNo)
    {
        return Path.Combine(BuildExperimentDirectory(baseDirectory, experimentId, participantId), BuildParticipantCode(participantId), BuildSessionCode(sessionNo));
    }

    public static string BuildSessionDirectory(string baseDirectory, string participantId, int sessionNo)
    {
        return Path.Combine(baseDirectory, BuildParticipantCode(participantId), BuildSessionCode(sessionNo));
    }

    public static string BuildSessionApiLogFileName(string experimentId, string participantId, int sessionNo)
    {
        return BuildExperimentCode(experimentId) + "_" + BuildParticipantCode(participantId) + "_" + BuildSessionCode(sessionNo) + "_api_log.jsonl";
    }

    private static bool IsExperimentFolderName(string value)
    {
        return string.Equals(value, "Exp1", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value, "Exp2", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value, "ExpUnassigned", StringComparison.OrdinalIgnoreCase);
    }

    private static string SanitizePathSegment(string value)
    {
        value = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
        if (value.Length == 0)
            return string.Empty;

        char[] invalid = Path.GetInvalidFileNameChars();
        StringBuilder sb = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool isInvalid = false;
            for (int j = 0; j < invalid.Length; j++)
            {
                if (c == invalid[j])
                {
                    isInvalid = true;
                    break;
                }
            }

            if (!isInvalid && !char.IsWhiteSpace(c))
                sb.Append(c);
        }

        return sb.ToString();
    }

    private static void EnsureHeader(string path, string header)
    {
        FileInfo info = new FileInfo(path);
        if (info.Exists && info.Length > 0)
        {
            EnsureUtf8Bom(path);
            ReplaceObsoleteHeaderIfNeeded(path, header);
            UpgradeEventHeaderIfNeeded(path, header);
            UpgradeLegacyHapticHeaderIfNeeded(path, header);
            return;
        }

        using (StreamWriter writer = new StreamWriter(path, false, Utf8WithBom))
        {
            writer.WriteLine(header);
            writer.Flush();
        }
    }

    private static void EnsureUtf8Bom(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path) || Utf8Bom.Length == 0)
            return;

        byte[] firstBytes = new byte[Utf8Bom.Length];
        int bytesRead;
        using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bytesRead = input.Read(firstBytes, 0, firstBytes.Length);
        }

        bool hasBom = bytesRead == Utf8Bom.Length;
        for (int i = 0; hasBom && i < Utf8Bom.Length; i++)
            hasBom = firstBytes[i] == Utf8Bom[i];

        if (hasBom)
            return;

        string tempPath = path + ".utf8bom.tmp";
        using (FileStream output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            output.Write(Utf8Bom, 0, Utf8Bom.Length);
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                input.CopyTo(output);
            }
        }

        File.Copy(tempPath, path, true);
        File.Delete(tempPath);
    }

    private static void ReplaceObsoleteHeaderIfNeeded(string path, string header)
    {
        string firstLine;
        string rest;
        using (StreamReader reader = new StreamReader(path, Utf8WithBom))
        {
            firstLine = reader.ReadLine();
            if (firstLine != ObsoleteUtcEventHeader)
                return;

            rest = reader.ReadToEnd();
        }

        using (StreamWriter writer = new StreamWriter(path, false, Utf8WithBom))
        {
            writer.WriteLine(header == EventHeader ? LegacyEventHeader : header);
            if (!string.IsNullOrEmpty(rest))
                writer.Write(rest);
        }
    }

    private static void UpgradeEventHeaderIfNeeded(string path, string header)
    {
        if (header != EventHeader)
            return;

        int missingColumnCount;
        using (StreamReader reader = new StreamReader(path, Utf8WithBom))
        {
            string existingHeader = reader.ReadLine();
            if (string.IsNullOrEmpty(existingHeader) ||
                !EventHeader.StartsWith(existingHeader + ",", StringComparison.Ordinal))
                return;
            missingColumnCount = CountColumns(EventHeader) - CountColumns(existingHeader);
        }

        AppendMissingColumns(path, EventHeader, missingColumnCount, ".eventcolumns.tmp");
    }

    private static void UpgradeLegacyHapticHeaderIfNeeded(string path, string header)
    {
        if (header != HapticHeader)
            return;

        int missingColumnCount;
        using (StreamReader reader = new StreamReader(path, Utf8WithBom))
        {
            string existingHeader = reader.ReadLine();
            if (existingHeader == LegacyHapticHeader)
                missingColumnCount = CountColumns(HapticHeader) - CountColumns(LegacyHapticHeader);
            else if (existingHeader == TipHapticHeader)
                missingColumnCount = CountColumns(HapticHeader) - CountColumns(TipHapticHeader);
            else if (existingHeader == PreviousHapticHeader)
                missingColumnCount = CountColumns(HapticHeader) - CountColumns(PreviousHapticHeader);
            else if (!string.IsNullOrEmpty(existingHeader) &&
                     HapticHeader.StartsWith(existingHeader + ",", StringComparison.Ordinal))
                missingColumnCount = CountColumns(HapticHeader) - CountColumns(existingHeader);
            else
                return;
        }

        AppendMissingColumns(path, HapticHeader, missingColumnCount, ".hapticcolumns.tmp");
    }

    private static void AppendMissingColumns(string path, string upgradedHeader, int missingColumnCount, string suffix)
    {
        string tempPath = path + suffix;
        using (StreamReader reader = new StreamReader(path, Utf8WithBom))
        using (StreamWriter writer = new StreamWriter(tempPath, false, Utf8WithBom))
        {
            reader.ReadLine();
            writer.WriteLine(upgradedHeader);

            string line;
            while ((line = reader.ReadLine()) != null)
                writer.WriteLine(string.IsNullOrEmpty(line) ? line : line + new string(',', missingColumnCount));
        }

        File.Copy(tempPath, path, true);
        File.Delete(tempPath);
    }

    private static int CountColumns(string header)
    {
        return string.IsNullOrEmpty(header) ? 0 : header.Split(',').Length;
    }

    public static string JsonObject(params string[] fields)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append('{');
        bool first = true;
        for (int i = 0; i < fields.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(fields[i]))
                continue;

            if (!first)
                sb.Append(',');

            sb.Append(fields[i]);
            first = false;
        }

        sb.Append('}');
        return sb.ToString();
    }

    public static string JsonField(string name, string rawJsonValue)
    {
        return JsonString(name) + ":" + (string.IsNullOrWhiteSpace(rawJsonValue) ? "null" : rawJsonValue);
    }

    public static string JsonStringField(string name, string value)
    {
        return JsonField(name, JsonString(value));
    }

    public static string JsonIntField(string name, int value)
    {
        return JsonField(name, value.ToString(Inv));
    }

    public static string JsonLongField(string name, long value)
    {
        return JsonField(name, value.ToString(Inv));
    }

    public static string JsonFloatField(string name, float value)
    {
        return JsonField(name, F(value));
    }

    public static string JsonBoolField(string name, bool value)
    {
        return JsonField(name, value ? "true" : "false");
    }

    public static string JsonNullableLongField(string name, long value)
    {
        return JsonField(name, value >= 0 ? value.ToString(Inv) : "null");
    }

    public static string JsonNullableLongField(string name, long value, bool hasValue)
    {
        return JsonField(name, hasValue ? value.ToString(Inv) : "null");
    }

    public static string JsonNullableFloatField(string name, float value, bool hasValue)
    {
        return JsonField(name, hasValue ? F(value) : "null");
    }

    public static string JsonNullableIntField(string name, int value, bool hasValue)
    {
        return JsonField(name, hasValue ? value.ToString(Inv) : "null");
    }

    public static string JsonString(string value)
    {
        if (value == null)
            return "null";

        StringBuilder sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    if (c < 32)
                        sb.Append("\\u").Append(((int)c).ToString("x4", Inv));
                    else
                        sb.Append(c);
                    break;
            }
        }

        sb.Append('"');
        return sb.ToString();
    }

    public static string F(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return "0";

        return value.ToString("0.######", Inv);
    }

    private static string Csv(string value)
    {
        if (value == null)
            value = string.Empty;

        bool quote = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
        if (!quote)
            return value;

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
