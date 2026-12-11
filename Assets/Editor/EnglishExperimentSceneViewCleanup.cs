#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
internal static class EnglishExperimentSceneViewCleanup
{
    private struct GameViewGizmoState
    {
        public bool drawGizmos;
        public bool showGizmos;
    }

    private static readonly Dictionary<SceneView, bool> PreviousGridVisibility = new Dictionary<SceneView, bool>();
    private static readonly Dictionary<SceneView, bool> PreviousGizmoVisibility = new Dictionary<SceneView, bool>();
    private static readonly Dictionary<UnityEngine.Object, GameViewGizmoState> PreviousGameViewGizmoState =
        new Dictionary<UnityEngine.Object, GameViewGizmoState>();
    private static readonly System.Type GameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
    private static readonly PropertyInfo GameViewDrawGizmosProperty = GameViewType?.GetProperty(
        "drawGizmos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly PropertyInfo GameViewShowGizmosProperty = GameViewType?.GetProperty(
        "showGizmos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    static EnglishExperimentSceneViewCleanup()
    {
        EditorSceneManager.activeSceneChangedInEditMode += OnActiveSceneChanged;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.update += EnforceEnglishGameViewCleanup;
        SceneView.duringSceneGui += EnforceEnglishSceneViewCleanup;
        EditorApplication.delayCall += ApplyForActiveScene;
    }

    private static void OnActiveSceneChanged(Scene previousScene, Scene nextScene)
    {
        EditorApplication.delayCall += ApplyForActiveScene;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        EditorApplication.delayCall += ApplyForActiveScene;
    }

    private static void ApplyForActiveScene()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        bool hideGrid = sceneName == "Exp1_en" || sceneName == "Exp2_en";

        foreach (SceneView sceneView in SceneView.sceneViews)
        {
            if (hideGrid)
            {
                if (!PreviousGridVisibility.ContainsKey(sceneView))
                    PreviousGridVisibility[sceneView] = sceneView.showGrid;
                if (!PreviousGizmoVisibility.ContainsKey(sceneView))
                    PreviousGizmoVisibility[sceneView] = sceneView.drawGizmos;

                sceneView.showGrid = false;
                sceneView.drawGizmos = false;
            }
            else if (PreviousGridVisibility.TryGetValue(sceneView, out bool previousVisibility))
            {
                sceneView.showGrid = previousVisibility;
                PreviousGridVisibility.Remove(sceneView);

                if (PreviousGizmoVisibility.TryGetValue(sceneView, out bool previousGizmoVisibility))
                {
                    sceneView.drawGizmos = previousGizmoVisibility;
                    PreviousGizmoVisibility.Remove(sceneView);
                }
            }

            sceneView.Repaint();
        }

        ApplyGameViewGizmoVisibility(hideGrid);
    }

    private static void EnforceEnglishSceneViewCleanup(SceneView sceneView)
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (sceneName != "Exp1_en" && sceneName != "Exp2_en")
            return;

        if (!PreviousGridVisibility.ContainsKey(sceneView))
            PreviousGridVisibility[sceneView] = sceneView.showGrid;
        if (!PreviousGizmoVisibility.ContainsKey(sceneView))
            PreviousGizmoVisibility[sceneView] = sceneView.drawGizmos;

        sceneView.showGrid = false;
        sceneView.drawGizmos = false;
    }

    private static void EnforceEnglishGameViewCleanup()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        ApplyGameViewGizmoVisibility(sceneName == "Exp1_en" || sceneName == "Exp2_en");
    }

    private static void ApplyGameViewGizmoVisibility(bool hideGizmos)
    {
        if (GameViewType == null || GameViewDrawGizmosProperty == null || GameViewShowGizmosProperty == null)
            return;

        UnityEngine.Object[] gameViews = Resources.FindObjectsOfTypeAll(GameViewType);
        for (int i = 0; i < gameViews.Length; i++)
        {
            UnityEngine.Object gameView = gameViews[i];
            if (hideGizmos)
            {
                if (!PreviousGameViewGizmoState.ContainsKey(gameView))
                {
                    PreviousGameViewGizmoState[gameView] = new GameViewGizmoState
                    {
                        drawGizmos = (bool)GameViewDrawGizmosProperty.GetValue(gameView),
                        showGizmos = (bool)GameViewShowGizmosProperty.GetValue(gameView)
                    };
                }

                GameViewDrawGizmosProperty.SetValue(gameView, false);
                GameViewShowGizmosProperty.SetValue(gameView, false);
            }
            else if (PreviousGameViewGizmoState.TryGetValue(gameView, out GameViewGizmoState previousState))
            {
                GameViewDrawGizmosProperty.SetValue(gameView, previousState.drawGizmos);
                GameViewShowGizmosProperty.SetValue(gameView, previousState.showGizmos);
                PreviousGameViewGizmoState.Remove(gameView);
            }

            if (gameView is EditorWindow window)
                window.Repaint();
        }
    }
}
#endif
