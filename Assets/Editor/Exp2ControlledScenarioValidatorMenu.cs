using System.IO;
using UnityEditor;
using UnityEngine;

public static class Exp2ControlledScenarioValidatorMenu
{
    private const string ConfigFileName = "Exp2ControlledScenarios.json";

    [MenuItem("Tools/Gomoku/Validate Exp2 Controlled Scenarios")]
    public static void Validate()
    {
        string path = Path.Combine(Application.streamingAssetsPath, ConfigFileName);
        if (!Exp2ControlledScenarioRegistry.TryLoad(path, out Exp2ControlledScenarioRegistry registry, out string loadError))
        {
            Debug.LogError("[Exp2 Controlled Scenario Validator] " + loadError);
            return;
        }

        int validCount = 0;
        for (int i = 0; i < registry.scenarios.Length; i++)
        {
            Exp2ControlledScenario scenario = registry.scenarios[i];
            if (Exp2ControlledScenarioValidator.TryValidateAndBuild(
                    scenario,
                    registry.board_size,
                    out _, out _, out _, out string validationError))
            {
                validCount++;
                Debug.Log($"[Exp2 Controlled Scenario Validator] PASS {scenario.scenario_id} ({scenario.trigger_key})");
            }
            else
            {
                Debug.LogError("[Exp2 Controlled Scenario Validator] FAIL " + validationError);
            }
        }

        if (!Exp2ControlledScenarioValidator.TryValidateUniqueInitialBoards(registry, out string uniquenessError))
            Debug.LogError("[Exp2 Controlled Scenario Validator] FAIL " + uniquenessError);

        string summary = $"[Exp2 Controlled Scenario Validator] {validCount}/{registry.scenarios.Length} scenarios passed structural validation.";
        if (validCount == registry.scenarios.Length)
            Debug.Log(summary);
        else
            Debug.LogError(summary);
    }
}
