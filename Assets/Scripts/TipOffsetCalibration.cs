using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public enum TipCalibrationState
{
    Idle,
    Collecting,
    Solved
}

[Serializable]
public sealed class TipCalibrationResult
{
    public bool success;
    public Vector3 tipOffsetMm;
    public Vector3 pivotMm;
    public float rmsMm;
    public int sampleCount;
    public float coneHalfAngleDegrees;
    public string timestampUtc;
    public string message;
}

/// <summary>
/// Pivot calibration in the device-local coordinate system returned by
/// Haptics Direct getTransform(). Translation is kept in millimetres.
/// </summary>
public sealed class TipOffsetCalibration
{
    private struct PoseSample
    {
        public Quaternion rotation;
        public Vector3 translationMm;
        public Vector3 stylusAxis;
    }

    public const int MinimumSampleCount = 200;
    public const float MinimumOrientationDeltaDegrees = 2f;
    public const float RecommendedConeHalfAngleDegrees = 30f;
    public const float MaximumAcceptedRmsMm = 3f;

    private readonly List<PoseSample> samples = new List<PoseSample>(512);
    private Vector3 lastAcceptedAxis;
    private bool hasLastAcceptedAxis;

    public TipCalibrationState State { get; private set; } = TipCalibrationState.Idle;
    public Vector3 TipOffsetMm { get; private set; }
    public Vector3 PivotMm { get; private set; }
    public float RmsMm { get; private set; }
    public int SampleCount => samples.Count;
    public float ConeHalfAngleDegrees => CalculateConeHalfAngle(samples);
    public float SampleProgress => Mathf.Clamp01(SampleCount / (float)MinimumSampleCount);
    public float CoverageProgress => Mathf.Clamp01(ConeHalfAngleDegrees / RecommendedConeHalfAngleDegrees);
    public float OverallProgress => Mathf.Min(SampleProgress, CoverageProgress);

    public void BeginCollection()
    {
        samples.Clear();
        hasLastAcceptedAxis = false;
        TipOffsetMm = Vector3.zero;
        PivotMm = Vector3.zero;
        RmsMm = 0f;
        State = TipCalibrationState.Collecting;
    }

    public void CancelCollection()
    {
        samples.Clear();
        hasLastAcceptedAxis = false;
        State = TipCalibrationState.Idle;
    }

    public bool TryAddSample(Matrix4x4 devicePoseMm)
    {
        if (State != TipCalibrationState.Collecting)
            return false;

        Quaternion rotation = ExtractUnitRotation(devicePoseMm);
        Vector3 axis = (rotation * Vector3.forward).normalized;
        if (hasLastAcceptedAxis && Vector3.Angle(lastAcceptedAxis, axis) < MinimumOrientationDeltaDegrees)
            return false;

        PoseSample sample = new PoseSample
        {
            rotation = rotation,
            translationMm = ExtractTranslation(devicePoseMm),
            stylusAxis = axis
        };

        samples.Add(sample);
        lastAcceptedAxis = axis;
        hasLastAcceptedAxis = true;
        return true;
    }

    public TipCalibrationResult FinishAndSolve(string jsonPath)
    {
        if (State != TipCalibrationState.Collecting)
            return Failure("캘리브레이션 수집 상태가 아닙니다.");

        float coverage = ConeHalfAngleDegrees;
        if (samples.Count < MinimumSampleCount)
            return Failure($"샘플이 부족합니다: {samples.Count}/{MinimumSampleCount}", coverage);

        if (coverage < RecommendedConeHalfAngleDegrees)
            return Failure($"자세 범위가 부족합니다: {coverage:F1}°/{RecommendedConeHalfAngleDegrees:F0}°", coverage);

        List<int> allIndices = new List<int>(samples.Count);
        for (int i = 0; i < samples.Count; i++)
            allIndices.Add(i);

        if (!TrySolve(allIndices, out Vector3 offsetMm, out Vector3 pivotMm))
            return Failure("최소제곱 행렬이 특이합니다. pitch/yaw 방향을 더 다양하게 움직여 다시 수집하세요.", coverage);

        float[] residuals = CalculateResiduals(offsetMm, pivotMm);
        List<int> trimmedIndices = new List<int>(allIndices);
        trimmedIndices.Sort((a, b) => residuals[a].CompareTo(residuals[b]));
        int keepCount = Mathf.Max(MinimumSampleCount, Mathf.CeilToInt(trimmedIndices.Count * 0.9f));
        if (keepCount < trimmedIndices.Count)
            trimmedIndices.RemoveRange(keepCount, trimmedIndices.Count - keepCount);

        if (!TrySolve(trimmedIndices, out offsetMm, out pivotMm))
            return Failure("트림 후 최소제곱 풀이에 실패했습니다.", coverage);

        float rmsMm = CalculateRms(offsetMm, pivotMm, trimmedIndices);
        if (rmsMm > MaximumAcceptedRmsMm)
            return Failure($"RMS {rmsMm:F2}mm가 허용 기준 {MaximumAcceptedRmsMm:F0}mm를 초과했습니다.", coverage, offsetMm, pivotMm, rmsMm);

        TipOffsetMm = offsetMm;
        PivotMm = pivotMm;
        RmsMm = rmsMm;
        State = TipCalibrationState.Solved;

        TipCalibrationResult result = new TipCalibrationResult
        {
            success = true,
            tipOffsetMm = offsetMm,
            pivotMm = pivotMm,
            rmsMm = rmsMm,
            sampleCount = samples.Count,
            coneHalfAngleDegrees = coverage,
            timestampUtc = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            message = "Tip offset calibration solved."
        };

        Save(jsonPath, result);
        return result;
    }

    public bool TryLoad(string jsonPath, out TipCalibrationResult result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(jsonPath) || !File.Exists(jsonPath))
            return false;

        try
        {
            string json = File.ReadAllText(jsonPath);
            result = JsonUtility.FromJson<TipCalibrationResult>(json);
            if (result == null || !result.success || result.rmsMm > MaximumAcceptedRmsMm)
                return false;

            TipOffsetMm = result.tipOffsetMm;
            PivotMm = result.pivotMm;
            RmsMm = result.rmsMm;
            State = TipCalibrationState.Solved;
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[TipCalibration] Failed to load " + jsonPath + ": " + ex.Message);
            return false;
        }
    }

    private TipCalibrationResult Failure(
        string message,
        float coverage = 0f,
        Vector3 offsetMm = default(Vector3),
        Vector3 pivotMm = default(Vector3),
        float rmsMm = 0f)
    {
        TipCalibrationResult result = new TipCalibrationResult
        {
            success = false,
            tipOffsetMm = offsetMm,
            pivotMm = pivotMm,
            rmsMm = rmsMm,
            sampleCount = samples.Count,
            coneHalfAngleDegrees = coverage,
            timestampUtc = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            message = message
        };

        CancelCollection();
        return result;
    }

    private bool TrySolve(List<int> sampleIndices, out Vector3 offsetMm, out Vector3 pivotMm)
    {
        double[,] normal = new double[6, 6];
        double[] rhs = new double[6];

        for (int n = 0; n < sampleIndices.Count; n++)
        {
            PoseSample sample = samples[sampleIndices[n]];
            Matrix4x4 r = Matrix4x4.Rotate(sample.rotation);

            for (int row = 0; row < 3; row++)
            {
                double[] a = new double[6];
                a[0] = r[row, 0];
                a[1] = r[row, 1];
                a[2] = r[row, 2];
                a[3 + row] = -1.0;
                double b = -sample.translationMm[row];

                for (int i = 0; i < 6; i++)
                {
                    rhs[i] += a[i] * b;
                    for (int j = i; j < 6; j++)
                        normal[i, j] += a[i] * a[j];
                }
            }
        }

        for (int i = 0; i < 6; i++)
            for (int j = 0; j < i; j++)
                normal[i, j] = normal[j, i];

        if (!TryGaussianElimination(normal, rhs, out double[] x))
        {
            offsetMm = Vector3.zero;
            pivotMm = Vector3.zero;
            return false;
        }

        offsetMm = new Vector3((float)x[0], (float)x[1], (float)x[2]);
        pivotMm = new Vector3((float)x[3], (float)x[4], (float)x[5]);
        return IsFinite(offsetMm) && IsFinite(pivotMm);
    }

    private static bool TryGaussianElimination(double[,] matrix, double[] rhs, out double[] solution)
    {
        const int size = 6;
        solution = new double[size];

        for (int pivot = 0; pivot < size; pivot++)
        {
            int bestRow = pivot;
            double bestValue = Math.Abs(matrix[pivot, pivot]);
            for (int row = pivot + 1; row < size; row++)
            {
                double value = Math.Abs(matrix[row, pivot]);
                if (value > bestValue)
                {
                    bestValue = value;
                    bestRow = row;
                }
            }

            if (bestValue < 1e-10)
                return false;

            if (bestRow != pivot)
            {
                for (int col = pivot; col < size; col++)
                {
                    double temp = matrix[pivot, col];
                    matrix[pivot, col] = matrix[bestRow, col];
                    matrix[bestRow, col] = temp;
                }

                double rhsTemp = rhs[pivot];
                rhs[pivot] = rhs[bestRow];
                rhs[bestRow] = rhsTemp;
            }

            double divisor = matrix[pivot, pivot];
            for (int col = pivot; col < size; col++)
                matrix[pivot, col] /= divisor;
            rhs[pivot] /= divisor;

            for (int row = 0; row < size; row++)
            {
                if (row == pivot)
                    continue;

                double factor = matrix[row, pivot];
                if (Math.Abs(factor) < 1e-16)
                    continue;

                for (int col = pivot; col < size; col++)
                    matrix[row, col] -= factor * matrix[pivot, col];
                rhs[row] -= factor * rhs[pivot];
            }
        }

        Array.Copy(rhs, solution, size);
        return true;
    }

    private float[] CalculateResiduals(Vector3 offsetMm, Vector3 pivotMm)
    {
        float[] residuals = new float[samples.Count];
        for (int i = 0; i < samples.Count; i++)
            residuals[i] = GetResidual(samples[i], offsetMm, pivotMm).magnitude;
        return residuals;
    }

    private float CalculateRms(Vector3 offsetMm, Vector3 pivotMm, List<int> indices)
    {
        double sumSquared = 0.0;
        for (int i = 0; i < indices.Count; i++)
            sumSquared += GetResidual(samples[indices[i]], offsetMm, pivotMm).sqrMagnitude;
        return indices.Count > 0 ? (float)Math.Sqrt(sumSquared / indices.Count) : float.PositiveInfinity;
    }

    private static Vector3 GetResidual(PoseSample sample, Vector3 offsetMm, Vector3 pivotMm)
    {
        return sample.rotation * offsetMm + sample.translationMm - pivotMm;
    }

    private static float CalculateConeHalfAngle(List<PoseSample> poseSamples)
    {
        if (poseSamples.Count < 2)
            return 0f;

        Vector3 mean = Vector3.zero;
        for (int i = 0; i < poseSamples.Count; i++)
            mean += poseSamples[i].stylusAxis;
        if (mean.sqrMagnitude < 0.000001f)
            mean = poseSamples[0].stylusAxis;
        mean.Normalize();

        float maximum = 0f;
        for (int i = 0; i < poseSamples.Count; i++)
            maximum = Mathf.Max(maximum, Vector3.Angle(mean, poseSamples[i].stylusAxis));
        return maximum;
    }

    private static Quaternion ExtractUnitRotation(Matrix4x4 matrix)
    {
        Vector3 forward = matrix.GetColumn(2);
        Vector3 up = matrix.GetColumn(1);
        if (forward.sqrMagnitude < 0.000001f || up.sqrMagnitude < 0.000001f)
            return Quaternion.identity;
        return Quaternion.LookRotation(forward.normalized, up.normalized);
    }

    private static Vector3 ExtractTranslation(Matrix4x4 matrix)
    {
        return new Vector3(matrix.m03, matrix.m13, matrix.m23);
    }

    private static bool IsFinite(Vector3 value)
    {
        return !(float.IsNaN(value.x) || float.IsInfinity(value.x) ||
                 float.IsNaN(value.y) || float.IsInfinity(value.y) ||
                 float.IsNaN(value.z) || float.IsInfinity(value.z));
    }

    private static void Save(string jsonPath, TipCalibrationResult result)
    {
        try
        {
            string directory = Path.GetDirectoryName(jsonPath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            if (File.Exists(jsonPath) && !string.IsNullOrWhiteSpace(directory))
            {
                string historyDirectory = Path.Combine(directory, "tip_calibration_history");
                Directory.CreateDirectory(historyDirectory);
                string historyPath = Path.Combine(
                    historyDirectory,
                    "tip_calibration_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + ".json");
                File.Copy(jsonPath, historyPath, false);
                Debug.Log("[TipCalibration] Previous calibration backed up to " + historyPath);
            }

            File.WriteAllText(jsonPath, JsonUtility.ToJson(result, true));
        }
        catch (Exception ex)
        {
            Debug.LogError("[TipCalibration] Failed to save " + jsonPath + ": " + ex.Message);
        }
    }
}

/// <summary>
/// Developer-only F8/F9/F10 runtime controller. Its OnGUI panel is only visible
/// while collecting, validating, or briefly reporting a result.
/// </summary>
public sealed class TipOffsetCalibrationRuntime : MonoBehaviour
{
    public KeyCode calibrationKey = KeyCode.F9;
    public KeyCode validationKey = KeyCode.F10;
    public KeyCode restorePreviousKey = KeyCode.F8;
    public bool listenForKeyboardShortcuts = true;
    public bool useEnglishUi;
    public string calibrationFileName = "tip_calibration.json";

    public event Action<TipCalibrationResult> CalibrationFinished;

    private readonly TipOffsetCalibration calibration = new TipOffsetCalibration();
    private readonly List<Vector3> validationTipPositionsMm = new List<Vector3>(1000);
    private HapticPlugin hapticPlugin;
    private ulong lastPoseSequence;
    private bool validationActive;
    private string transientMessage = string.Empty;
    private float transientMessageUntil;
    private GUIStyle statusStyle;

    public TipOffsetCalibration Calibration => calibration;
    public bool IsCalibrationCollecting => calibration.State == TipCalibrationState.Collecting;
    public bool ValidationActive => validationActive;
    public string CalibrationPath => Path.Combine(Application.streamingAssetsPath, calibrationFileName);

    public void SetKeyboardShortcutInputEnabled(bool enabled)
    {
        listenForKeyboardShortcuts = enabled;
    }

    public void SetUseEnglishUi(bool enabled)
    {
        useEnglishUi = enabled;
    }

    private string Ui(string korean, string english)
    {
        return useEnglishUi ? english : korean;
    }

    private string LocalizeCalibrationMessage(string message)
    {
        if (!useEnglishUi || string.IsNullOrWhiteSpace(message))
            return message;

        if (message.StartsWith("캘리브레이션 수집 상태가 아닙니다.", StringComparison.Ordinal))
            return "Calibration is not collecting samples.";
        if (message.StartsWith("샘플이 부족합니다:", StringComparison.Ordinal))
            return message.Replace("샘플이 부족합니다:", "Not enough samples:");
        if (message.StartsWith("자세 범위가 부족합니다:", StringComparison.Ordinal))
            return message.Replace("자세 범위가 부족합니다:", "Not enough pose coverage:");
        if (message.StartsWith("최소제곱 행렬이 특이합니다.", StringComparison.Ordinal))
            return "The least-squares matrix is singular. Move through more varied pitch/yaw angles and collect again.";
        if (message.StartsWith("트림 후 최소제곱 풀이에 실패했습니다.", StringComparison.Ordinal))
            return "The trimmed least-squares solve failed.";
        if (message.StartsWith("RMS ", StringComparison.Ordinal) &&
            message.IndexOf("허용 기준", StringComparison.Ordinal) >= 0)
            return message.Replace("가 허용 기준", " exceeds the allowed ").Replace("를 초과했습니다.", ".");

        return message;
    }

    public void ToggleCalibrationFromExternalInput()
    {
        if (hapticPlugin == null)
        {
            Debug.LogWarning("[TipCalibration] F9 ignored because HapticPlugin is not configured.");
            return;
        }

        ToggleCalibration();
    }

    public void ToggleValidationFromExternalInput()
    {
        if (hapticPlugin == null)
        {
            Debug.LogWarning("[TipCalibration] F10 ignored because HapticPlugin is not configured.");
            return;
        }

        ToggleValidation();
    }

    public void Configure(HapticPlugin plugin, KeyCode startStopKey, KeyCode residualCheckKey)
    {
        hapticPlugin = plugin;
        calibrationKey = startStopKey;
        validationKey = residualCheckKey;

        if (hapticPlugin == null)
        {
            Debug.LogWarning("[TipCalibration] HapticPlugin is not assigned; correction remains disabled.");
            return;
        }

        if (calibration.TryLoad(CalibrationPath, out TipCalibrationResult loaded))
        {
            hapticPlugin.SetTipOffsetDeviceMm(loaded.tipOffsetMm, true);
            Debug.Log($"[TipCalibration] Loaded d={loaded.tipOffsetMm} mm, RMS={loaded.rmsMm:F2} mm, n={loaded.sampleCount}.");
        }
        else
        {
            hapticPlugin.SetTipOffsetDeviceMm(Vector3.zero, false);
            Debug.LogWarning("[TipCalibration] No valid calibration file at " + CalibrationPath + ". Using legacy gimbal position fallback.");
        }
    }

    private void Update()
    {
        if (hapticPlugin == null)
            return;

        if (listenForKeyboardShortcuts)
        {
            if (WasPressed(calibrationKey))
                ToggleCalibration();

            if (WasPressed(validationKey))
                ToggleValidation();

            if (WasPressed(restorePreviousKey))
                RestorePreviousCalibration();
        }

        if (hapticPlugin.DevicePoseSequence == lastPoseSequence)
            return;

        lastPoseSequence = hapticPlugin.DevicePoseSequence;
        if (!hapticPlugin.TryGetDevicePoseMm(out Matrix4x4 poseMm))
            return;

        if (calibration.State == TipCalibrationState.Collecting)
            calibration.TryAddSample(poseMm);

        if (validationActive)
        {
            validationTipPositionsMm.Add(hapticPlugin.TipPositionDeviceMm);
            if (validationTipPositionsMm.Count > 1000)
                validationTipPositionsMm.RemoveAt(0);
        }
    }

    private void ToggleCalibration()
    {
        validationActive = false;
        validationTipPositionsMm.Clear();

        if (calibration.State != TipCalibrationState.Collecting)
        {
            hapticPlugin.SetTipOffsetDeviceMm(Vector3.zero, false);
            calibration.BeginCollection();
            transientMessage = "Tip calibration collecting";
            transientMessageUntil = float.PositiveInfinity;
            Debug.Log("[TipCalibration] F9 started pivot sample collection. Keep the tip fixed in the divot and sweep pitch/yaw.");
            return;
        }

        TipCalibrationResult result = calibration.FinishAndSolve(CalibrationPath);
        if (result.success)
        {
            hapticPlugin.SetTipOffsetDeviceMm(result.tipOffsetMm, true);
            transientMessage = $"Solved: d={result.tipOffsetMm} mm, RMS={result.rmsMm:F2} mm";
            Debug.Log("[TipCalibration] " + transientMessage);
        }
        else
        {
            hapticPlugin.SetTipOffsetDeviceMm(Vector3.zero, false);
            transientMessage = "Failed: " + LocalizeCalibrationMessage(result.message);
            Debug.LogWarning("[TipCalibration] " + transientMessage);
        }

        transientMessageUntil = Time.unscaledTime + 10f;
        CalibrationFinished?.Invoke(result);
    }

    private void ToggleValidation()
    {
        if (calibration.State != TipCalibrationState.Solved || !hapticPlugin.TipOffsetCorrectionEnabled)
        {
            transientMessage = "F10 residual check requires a valid solved calibration.";
            transientMessageUntil = Time.unscaledTime + 6f;
            Debug.LogWarning("[TipCalibration] " + transientMessage);
            return;
        }

        validationActive = !validationActive;
        validationTipPositionsMm.Clear();
        transientMessage = validationActive ? "Residual check active" : "Residual check stopped";
        transientMessageUntil = validationActive ? float.PositiveInfinity : Time.unscaledTime + 5f;
    }

    private void RestorePreviousCalibration()
    {
        string directory = Path.GetDirectoryName(CalibrationPath);
        string historyDirectory = string.IsNullOrWhiteSpace(directory)
            ? string.Empty
            : Path.Combine(directory, "tip_calibration_history");
        if (string.IsNullOrWhiteSpace(historyDirectory) || !Directory.Exists(historyDirectory))
        {
            transientMessage = "F8 restore failed: no tip calibration history.";
            transientMessageUntil = Time.unscaledTime + 6f;
            Debug.LogWarning("[TipCalibration] " + transientMessage);
            return;
        }

        string[] candidates = Directory.GetFiles(historyDirectory, "*.json", SearchOption.TopDirectoryOnly);
        Array.Sort(candidates, (left, right) => File.GetLastWriteTimeUtc(right).CompareTo(File.GetLastWriteTimeUtc(left)));
        foreach (string candidate in candidates)
        {
            if (!calibration.TryLoad(candidate, out TipCalibrationResult loaded))
                continue;

            try
            {
                File.Copy(candidate, CalibrationPath, true);
                hapticPlugin.SetTipOffsetDeviceMm(loaded.tipOffsetMm, true);
                validationActive = false;
                validationTipPositionsMm.Clear();
                transientMessage = $"F8 restored: d={loaded.tipOffsetMm} mm, RMS={loaded.rmsMm:F2} mm";
                transientMessageUntil = Time.unscaledTime + 10f;
                Debug.Log("[TipCalibration] " + transientMessage + " from " + candidate);
                CalibrationFinished?.Invoke(loaded);
                return;
            }
            catch (Exception ex)
            {
                Debug.LogError("[TipCalibration] F8 restore failed: " + ex.Message);
                break;
            }
        }

        transientMessage = "F8 restore failed: no valid history JSON.";
        transientMessageUntil = Time.unscaledTime + 6f;
        Debug.LogWarning("[TipCalibration] " + transientMessage);
    }

    private void OnGUI()
    {
        bool collecting = calibration.State == TipCalibrationState.Collecting;
        bool show = collecting || validationActive || Time.unscaledTime < transientMessageUntil;
        if (!show)
            return;

        if (statusStyle == null)
        {
            statusStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white },
                wordWrap = true
            };
        }

        Rect box = new Rect(Screen.width - 430f, 18f, 410f, validationActive ? 178f : 156f);
        GUI.Box(box, GUIContent.none);
        GUILayout.BeginArea(new Rect(box.x + 14f, box.y + 10f, box.width - 28f, box.height - 20f));

        if (collecting)
        {
            bool readyToSolve = calibration.SampleProgress >= 1f && calibration.CoverageProgress >= 1f;
            GUILayout.Label(Ui("TIP CALIBRATION (개발자 모드)", "TIP CALIBRATION (Developer Mode)"), statusStyle);
            GUILayout.Label(Ui("샘플: ", "Samples: ") + $"{calibration.SampleCount}/{TipOffsetCalibration.MinimumSampleCount} ({calibration.SampleProgress * 100f:F0}%)", statusStyle);
            GUILayout.Label(Ui("자세 범위: ", "Pose coverage: ") + $"{calibration.ConeHalfAngleDegrees:F1}°/{TipOffsetCalibration.RecommendedConeHalfAngleDegrees:F0}° ({calibration.CoverageProgress * 100f:F0}%)", statusStyle);
            GUILayout.Label(
                readyToSolve
                    ? Ui(
                        "준비 완료: 펜촉을 고정한 상태로 F9를 눌러 풀이하세요.",
                        "Ready: keep the pen tip fixed and press F9 to solve.")
                    : Ui(
                        "펜촉 고정 → 천천히 원뿔을 그리듯 pitch/yaw 회전 (축 비틀기만 하는 동작은 제외)",
                        "Keep the tip fixed, then slowly sweep pitch/yaw in a cone. Avoid pure axial twisting."),
                statusStyle);
        }
        else if (validationActive)
        {
            Vector3 axisStd = CalculateAxisStandardDeviation(validationTipPositionsMm);
            float std3d = Mathf.Sqrt(axisStd.sqrMagnitude);
            string verdict = validationTipPositionsMm.Count >= 30
                ? (std3d <= 2f ? "PASS (≤ 2mm)" : "FAIL (> 2mm)")
                : Ui("수집 중", "Collecting");
            GUILayout.Label(Ui("TIP RESIDUAL CHECK (개발자 모드)", "TIP RESIDUAL CHECK (Developer Mode)"), statusStyle);
            GUILayout.Label($"n={validationTipPositionsMm.Count}, σ3D={std3d:F2}mm — {verdict}", statusStyle);
            GUILayout.Label($"σx={axisStd.x:F2}, σy={axisStd.y:F2}, σz={axisStd.z:F2} mm", statusStyle);
            GUILayout.Label(
                Ui(
                    "펜촉을 divot에 고정하고 pitch/yaw 회전. F10: 종료",
                    "Keep the pen tip fixed in the divot and rotate pitch/yaw. F10: stop"),
                statusStyle);
        }
        else
        {
            GUILayout.Label(Ui("TIP CALIBRATION (개발자 모드)", "TIP CALIBRATION (Developer Mode)"), statusStyle);
            GUILayout.Label(transientMessage, statusStyle);
        }

        GUILayout.EndArea();
    }

    private static Vector3 CalculateAxisStandardDeviation(List<Vector3> samples)
    {
        if (samples.Count < 2)
            return Vector3.zero;

        Vector3 mean = Vector3.zero;
        for (int i = 0; i < samples.Count; i++)
            mean += samples[i];
        mean /= samples.Count;

        Vector3 sum = Vector3.zero;
        for (int i = 0; i < samples.Count; i++)
        {
            Vector3 delta = samples[i] - mean;
            sum += new Vector3(delta.x * delta.x, delta.y * delta.y, delta.z * delta.z);
        }

        float denominator = samples.Count - 1f;
        return new Vector3(
            Mathf.Sqrt(sum.x / denominator),
            Mathf.Sqrt(sum.y / denominator),
            Mathf.Sqrt(sum.z / denominator));
    }

    private static bool WasPressed(KeyCode key)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return false;
        if (key == KeyCode.F9)
            return keyboard.f9Key.wasPressedThisFrame;
        if (key == KeyCode.F10)
            return keyboard.f10Key.wasPressedThisFrame;
        if (key == KeyCode.F8)
            return keyboard.f8Key.wasPressedThisFrame;
        return false;
#else
        return Input.GetKeyDown(key);
#endif
    }
}

[Serializable]
public sealed class BoardPostCalibrationResult
{
    public string timestampUtc;
    public bool applied;
    public string decision;
    public Vector3 correctionWorld;
    public Vector3 correctionDisplayMm;
    public float correctionMagnitudeMm;
    public float trainingRmsBeforeMm;
    public float trainingRmsAfterMm;
    public float trainingMaxAfterMm;
    public float centerErrorBeforeMm;
    public float centerErrorAfterMm;
    public int correctionPointCount;
    public Vector3[] expectedWorld;
    public Vector3[] measuredWorld;
}

public static class BoardPostCalibrationCorrection
{
    public static BoardPostCalibrationResult Evaluate(
        Vector3[] expectedWorld,
        Vector3[] measuredWorld,
        Vector3 centerExpectedBeforeWorld,
        Vector3 centerMeasuredWorld,
        Vector3 displayXAxis,
        Vector3 displayYAxis,
        Vector3 displayZAxis,
        float maximumTrainingScatterMm,
        float maximumCenterErrorMm,
        float maximumCorrectionMagnitudeMm,
        float minimumCenterImprovementMm)
    {
        BoardPostCalibrationResult result = new BoardPostCalibrationResult
        {
            timestampUtc = DateTimeOffset.UtcNow.ToString("o"),
            expectedWorld = expectedWorld != null ? (Vector3[])expectedWorld.Clone() : Array.Empty<Vector3>(),
            measuredWorld = measuredWorld != null ? (Vector3[])measuredWorld.Clone() : Array.Empty<Vector3>()
        };

        if (expectedWorld == null || measuredWorld == null ||
            expectedWorld.Length == 0 || expectedWorld.Length != measuredWorld.Length)
        {
            result.decision = "Invalid correction samples.";
            return result;
        }

        result.correctionPointCount = expectedWorld.Length;
        Vector3 correction = Vector3.zero;
        double beforeSquared = 0.0;
        for (int i = 0; i < expectedWorld.Length; i++)
        {
            Vector3 residual = measuredWorld[i] - expectedWorld[i];
            correction += residual;
            beforeSquared += residual.sqrMagnitude;
        }

        correction /= expectedWorld.Length;
        result.correctionWorld = correction;
        result.correctionMagnitudeMm = correction.magnitude * 1000f;
        result.trainingRmsBeforeMm = (float)Math.Sqrt(beforeSquared / expectedWorld.Length) * 1000f;

        double afterSquared = 0.0;
        float maximumAfter = 0f;
        for (int i = 0; i < expectedWorld.Length; i++)
        {
            Vector3 residualAfter = measuredWorld[i] - (expectedWorld[i] + correction);
            float residualAfterMm = residualAfter.magnitude * 1000f;
            afterSquared += residualAfter.sqrMagnitude;
            maximumAfter = Mathf.Max(maximumAfter, residualAfterMm);
        }

        result.trainingRmsAfterMm = (float)Math.Sqrt(afterSquared / expectedWorld.Length) * 1000f;
        result.trainingMaxAfterMm = maximumAfter;
        result.centerErrorBeforeMm = Vector3.Distance(centerMeasuredWorld, centerExpectedBeforeWorld) * 1000f;
        result.centerErrorAfterMm = Vector3.Distance(centerMeasuredWorld, centerExpectedBeforeWorld + correction) * 1000f;

        Vector3 x = displayXAxis.sqrMagnitude > 0.5f ? displayXAxis.normalized : Vector3.right;
        Vector3 y = displayYAxis.sqrMagnitude > 0.5f ? displayYAxis.normalized : Vector3.up;
        Vector3 z = displayZAxis.sqrMagnitude > 0.5f ? displayZAxis.normalized : Vector3.forward;
        result.correctionDisplayMm = new Vector3(
            Vector3.Dot(correction, x),
            Vector3.Dot(correction, y),
            Vector3.Dot(correction, z)) * 1000f;

        bool stableTraining = result.trainingRmsAfterMm <= Mathf.Max(0f, maximumTrainingScatterMm);
        bool boundedCorrection = result.correctionMagnitudeMm <= Mathf.Max(0f, maximumCorrectionMagnitudeMm);
        bool centerPass = result.centerErrorAfterMm <= Mathf.Max(0f, maximumCenterErrorMm);
        bool centerImproved = result.centerErrorAfterMm + Mathf.Max(0f, minimumCenterImprovementMm) < result.centerErrorBeforeMm;

        result.applied = stableTraining && boundedCorrection && centerPass && centerImproved;
        if (!stableTraining)
            result.decision = $"Rejected: eight-point residuals are not a consistent bias (RMS {result.trainingRmsAfterMm:F2} mm).";
        else if (!boundedCorrection)
            result.decision = $"Rejected: correction {result.correctionMagnitudeMm:F2} mm exceeds the safety limit.";
        else if (!centerPass)
            result.decision = $"Rejected: held-out center error remains {result.centerErrorAfterMm:F2} mm.";
        else if (!centerImproved)
            result.decision = $"Rejected: held-out center did not improve ({result.centerErrorBeforeMm:F2} -> {result.centerErrorAfterMm:F2} mm).";
        else
            result.decision = $"Applied: held-out center improved {result.centerErrorBeforeMm:F2} -> {result.centerErrorAfterMm:F2} mm.";

        return result;
    }
}
