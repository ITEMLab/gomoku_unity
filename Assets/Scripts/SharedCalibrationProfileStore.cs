using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Shared calibration profile storage with an additional Exp2 left-hand slot.
///
/// The legacy/right-hand packaged best profile remains shared by Exp1 and
/// Exp2. Exp2's mirrored left-hand layout uses a separate file. F5 saves a
/// newer best profile under persistentDataPath; that copy takes precedence on
/// the next launch.
/// </summary>
public static class SharedCalibrationProfileStore
{
    public const string BestFileName = "shared_calibration_best.json";
    public const string LeftHandBestFileName = "shared_calibration_best_left_hand.json";
    public const string RightHandProfileId = "right_hand";
    public const string LeftHandProfileId = "left_hand";

    public static string PackagedBestPath =>
        Path.Combine(Application.streamingAssetsPath, BestFileName);

    public static string WritableBestPath =>
        Path.Combine(Application.persistentDataPath, "CalibrationProfiles", BestFileName);

    public static bool TryReadBest(out string json, out string path)
    {
        return TryReadBest(RightHandProfileId, out json, out path);
    }

    public static bool TryReadBest(string profileId, out string json, out string path)
    {
        json = null;
        path = null;

        string fileName = GetBestFileName(profileId);
        string writablePath = Path.Combine(
            Application.persistentDataPath,
            "CalibrationProfiles",
            fileName);
        string packagedPath = Path.Combine(Application.streamingAssetsPath, fileName);
        string[] candidates = { writablePath, packagedPath };
        foreach (string candidate in candidates)
        {
            try
            {
                if (!File.Exists(candidate))
                    continue;

                string candidateJson = File.ReadAllText(candidate);
                if (string.IsNullOrWhiteSpace(candidateJson))
                    continue;

                json = candidateJson;
                path = candidate;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning(
                    "[SharedCalibration] Could not read best profile " +
                    candidate + ": " + ex.Message);
            }
        }

        return false;
    }

    public static bool SaveBest(string json, out string path)
    {
        return SaveBest(RightHandProfileId, json, out path);
    }

    public static bool SaveBest(string profileId, string json, out string path)
    {
        path = Path.Combine(
            Application.persistentDataPath,
            "CalibrationProfiles",
            GetBestFileName(profileId));
        try
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidDataException("Calibration JSON is empty.");

            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string temporaryPath = path + ".tmp";
            File.WriteAllText(temporaryPath, json);

            if (File.Exists(path))
            {
                string backupPath = path + ".previous";
                File.Copy(path, backupPath, true);
                File.Delete(path);
            }

            File.Move(temporaryPath, path);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogError(
                "[SharedCalibration] Could not save best profile " +
                path + ": " + ex.Message);
            return false;
        }
    }

    private static string GetBestFileName(string profileId)
    {
        return string.Equals(
            profileId,
            LeftHandProfileId,
            StringComparison.OrdinalIgnoreCase)
            ? LeftHandBestFileName
            : BestFileName;
    }
}
