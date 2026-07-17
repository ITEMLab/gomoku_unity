using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

public class GomokuExperimentLogger : MonoBehaviour
{
    private const string EventHeader = "timestamp_local,t_mono_ms,participant_id,session_id,xai_cond,haptic_cond,game_no,move_no,event_type,payload_json";
    private const string ObsoleteUtcEventHeader = "timestamp_utc,t_mono_ms,participant_id,session_id,xai_cond,haptic_cond,game_no,move_no,event_type,payload_json";
    private const string LegacyHapticHeader = "t_mono_ms,stylus_x,stylus_y,stylus_z,vel_x,vel_y,vel_z,cmd_force_x,cmd_force_y,cmd_force_z,forcefield_active,target_cell_x,target_cell_y,move_no";
    private const string TipHapticHeader = "t_mono_ms,stylus_x,stylus_y,stylus_z,vel_x,vel_y,vel_z,cmd_force_x,cmd_force_y,cmd_force_z,forcefield_active,target_cell_x,target_cell_y,move_no,tip_x,tip_y,tip_z";
    private const string HapticHeader = "t_mono_ms,stylus_x,stylus_y,stylus_z,vel_x,vel_y,vel_z,cmd_force_x,cmd_force_y,cmd_force_z,forcefield_active,target_cell_x,target_cell_y,move_no,tip_x,tip_y,tip_z,actual_force_x,actual_force_y,actual_force_z,actual_force_n";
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
    public int randomSeed = 0;
    public string schemaVersion = "1.0.0";
    public string intendedMoveRule = "first selected cell; conflict intent fixed on first non-AI recommendation selection";

    [Header("Output")]
    public string logDirectory = @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data";

    public string XaiCondition { get; private set; } = "off";
    public string HapticCondition { get; private set; } = "none";
    public int CurrentGameNo { get; set; } = 1;
    public int CurrentMoveNo { get; set; }

    private readonly ConcurrentQueue<string> eventQueue = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<string> hapticQueue = new ConcurrentQueue<string>();
    private readonly Stopwatch stopwatch = new Stopwatch();
    private Thread workerThread;
    private volatile bool workerRunning;
    private bool initialized;
    private bool stopped;
    private string eventLogPath;
    private string hapticStreamPath;
    private string sessionLogDirectory;

    public long MonoMs => stopwatch.ElapsedMilliseconds;
    public string ExperimentCode => BuildExperimentCode(experimentId);
    public string ParticipantCode => BuildParticipantCode(participantId);
    public string SessionCode => BuildSessionCode(sessionNo);
    public string SessionId => ExperimentCode + "_" + ParticipantCode + "_" + SessionCode;
    public string SessionLogDirectory => sessionLogDirectory;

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

        initialized = true;
        stopped = false;

        sessionId = SessionId;

        if (randomSeed == 0)
            randomSeed = Environment.TickCount;

        sessionLogDirectory = Path.Combine(logDirectory, ExperimentCode, ParticipantCode, SessionCode);
        Directory.CreateDirectory(sessionLogDirectory);
        eventLogPath = Path.Combine(sessionLogDirectory, SessionId + "_log.csv");
        hapticStreamPath = Path.Combine(sessionLogDirectory, SessionId + "_haptic_stream.csv");
        EnsureHeader(eventLogPath, EventHeader);
        EnsureHeader(hapticStreamPath, HapticHeader);

        stopwatch.Start();
        workerRunning = true;
        workerThread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "GomokuExperimentLogger"
        };
        workerThread.Start();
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
            Csv(string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson));

        eventQueue.Enqueue(line);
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
            F(actualForceNewtons.magnitude));

        hapticQueue.Enqueue(line);
    }

    public void StopAndFlush()
    {
        if (stopped)
            return;

        stopped = true;
        workerRunning = false;

        if (workerThread != null && workerThread.IsAlive)
            workerThread.Join(2500);

        DrainOnce();
    }

    private void WorkerLoop()
    {
        while (workerRunning || !eventQueue.IsEmpty || !hapticQueue.IsEmpty)
        {
            DrainOnce();
            Thread.Sleep(1000);
        }
    }

    private void DrainOnce()
    {
        if (!string.IsNullOrEmpty(eventLogPath))
            DrainQueue(eventQueue, eventLogPath);

        if (!string.IsNullOrEmpty(hapticStreamPath))
            DrainQueue(hapticQueue, hapticStreamPath);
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

        return value.StartsWith("P", StringComparison.OrdinalIgnoreCase) ? "P" + value.Substring(1) : "P" + value;
    }

    public static bool IsAutomaticTestParticipant(string participantId)
    {
        return string.Equals(BuildParticipantCode(participantId), "P000", StringComparison.OrdinalIgnoreCase);
    }

    public static int FindNextSessionNumber(string baseDirectory, string experimentId, string participantId)
    {
        string participantDirectory = Path.Combine(
            string.IsNullOrWhiteSpace(baseDirectory) ? @"C:\Users\hitlab\Desktop\dys-gomoku-unity-2026\Data" : baseDirectory,
            BuildExperimentCode(experimentId),
            BuildParticipantCode(participantId));

        if (!Directory.Exists(participantDirectory))
            return 1;

        int maximumSession = 0;
        try
        {
            foreach (string directory in Directory.EnumerateDirectories(participantDirectory, "S*", SearchOption.TopDirectoryOnly))
            {
                string name = Path.GetFileName(directory);
                if (name.Length > 1 && int.TryParse(name.Substring(1), NumberStyles.Integer, Inv, out int sessionNo))
                    maximumSession = Math.Max(maximumSession, sessionNo);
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

    public static string BuildSessionDirectory(string baseDirectory, string experimentId, string participantId, int sessionNo)
    {
        return Path.Combine(baseDirectory, BuildExperimentCode(experimentId), BuildParticipantCode(participantId), BuildSessionCode(sessionNo));
    }

    public static string BuildSessionDirectory(string baseDirectory, string participantId, int sessionNo)
    {
        return Path.Combine(baseDirectory, BuildParticipantCode(participantId), BuildSessionCode(sessionNo));
    }

    public static string BuildSessionApiLogFileName(string experimentId, string participantId, int sessionNo)
    {
        return BuildExperimentCode(experimentId) + "_" + BuildParticipantCode(participantId) + "_" + BuildSessionCode(sessionNo) + "_api_log.jsonl";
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
            writer.WriteLine(header);
            if (!string.IsNullOrEmpty(rest))
                writer.Write(rest);
        }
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
                missingColumnCount = 7;
            else if (existingHeader == TipHapticHeader)
                missingColumnCount = 4;
            else
                return;
        }

        string tempPath = path + ".hapticcolumns.tmp";
        using (StreamReader reader = new StreamReader(path, Utf8WithBom))
        using (StreamWriter writer = new StreamWriter(tempPath, false, Utf8WithBom))
        {
            reader.ReadLine();
            writer.WriteLine(HapticHeader);

            string line;
            while ((line = reader.ReadLine()) != null)
                writer.WriteLine(string.IsNullOrEmpty(line) ? line : line + new string(',', missingColumnCount));
        }

        File.Copy(tempPath, path, true);
        File.Delete(tempPath);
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
