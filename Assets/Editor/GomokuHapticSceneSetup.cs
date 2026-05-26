using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class GomokuHapticSceneSetup
{
    private const string ScenePath = "Assets/3DSystems/HapticsDirect/FeaturesScenes/GomokuHapticScene.unity";
    private const string PrefabFolder = "Assets/Gomoku/Prefabs";

    [MenuItem("Tools/Gomoku/Setup Haptic Gomoku Scene")]
    public static void SetupScene()
    {
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;

        if (EditorSceneManager.GetActiveScene().path != ScenePath)
            EditorSceneManager.OpenScene(ScenePath);

        DeleteIfExists("GomokuCanvas");
        DeleteIfExists("GomokuApiClient");
        DeleteIfExists("UnityGomokuBoard");
        DeleteIfExists("GomokuGridDrawer");
        DeleteIfExists("PhantomVirtualTouch");
        DeleteIfExists("EventSystem");
        DeleteIfExists("SceneObjects");
        DeleteIfExists("SceneManager");
        RemoveComponentIfExists("Main Camera", "HelpWindow");

        EnsureFolder("Assets/Gomoku");
        EnsureFolder(PrefabFolder);

        GameObject blackStonePrefab = CreateStonePrefab("BlackStone", new Color(0.02f, 0.02f, 0.02f, 1f), 48f);
        GameObject whiteStonePrefab = CreateStonePrefab("WhiteStone", new Color(0.92f, 0.9f, 0.86f, 1f), 48f);
        GameObject suggestionPrefab = CreateStonePrefab("SuggestionStone", new Color(0.2f, 0.6f, 1f, 0.7f), 32f);

        GameObject canvasObject = new GameObject("GomokuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();

        GameObject panel = CreateUiObject("GomokuBoardPanel", canvasRect, typeof(Image));
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = new Vector2(220f, 0f);
        panelRect.sizeDelta = new Vector2(720f, 720f);
        panel.GetComponent<Image>().color = new Color(0.78f, 0.57f, 0.31f, 1f);

        GameObject lines = CreateUiObject("GridLines", panelRect);
        Stretch(lines.GetComponent<RectTransform>());

        GameObject stones = CreateUiObject("Stones", panelRect);
        Stretch(stones.GetComponent<RectTransform>());

        GameObject preview = CreateUiObject("PreviewStone", stones.GetComponent<RectTransform>(), typeof(CircleGraphic));
        RectTransform previewRect = preview.GetComponent<RectTransform>();
        previewRect.anchorMin = new Vector2(0.5f, 0.5f);
        previewRect.anchorMax = new Vector2(0.5f, 0.5f);
        previewRect.pivot = new Vector2(0.5f, 0.5f);
        previewRect.sizeDelta = new Vector2(42f, 42f);
        CircleGraphic previewGraphic = preview.GetComponent<CircleGraphic>();
        previewGraphic.color = new Color(0f, 0f, 0f, 0.35f);
        preview.SetActive(false);

        GameObject statusObject = CreateUiObject("PhantomTouchStatusText", canvasRect, typeof(Text));
        RectTransform statusRect = statusObject.GetComponent<RectTransform>();
        statusRect.anchorMin = new Vector2(0f, 1f);
        statusRect.anchorMax = new Vector2(0f, 1f);
        statusRect.pivot = new Vector2(0f, 1f);
        statusRect.anchoredPosition = new Vector2(24f, -24f);
        statusRect.sizeDelta = new Vector2(500f, 340f);
        Text statusText = statusObject.GetComponent<Text>();
        statusText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        statusText.fontSize = 20;
        statusText.lineSpacing = 1.02f;
        statusText.alignment = TextAnchor.UpperLeft;
        statusText.color = Color.white;
        statusText.raycastTarget = false;
        statusText.text =
            "Phantom Touch: CHECKING\n" +
            "Gomoku AI: CHECKING\n" +
            "Game: Playing\n" +
            "Mode: 1 Manual\n" +
            "Assist: --\n" +
            "Calibration saved: --\n" +
            "Calibration 1 bottom-left: --\n" +
            "Calibration 2 bottom-right: --\n" +
            "Calibration 3 top-right: --\n" +
            "Calibration 4 top-left: --\n" +
            "Next: 1   Modes: 1/2/3   New: N/Button 2   Calib Reset: R";

        GameObject resultPopup = CreateUiObject("ResultPopup", canvasRect, typeof(Image));
        RectTransform resultPopupRect = resultPopup.GetComponent<RectTransform>();
        resultPopupRect.anchorMin = new Vector2(0.5f, 0.5f);
        resultPopupRect.anchorMax = new Vector2(0.5f, 0.5f);
        resultPopupRect.pivot = new Vector2(0.5f, 0.5f);
        resultPopupRect.anchoredPosition = Vector2.zero;
        resultPopupRect.sizeDelta = new Vector2(460f, 240f);
        Image resultPopupImage = resultPopup.GetComponent<Image>();
        resultPopupImage.color = new Color(0.04f, 0.04f, 0.04f, 0.92f);

        GameObject resultTextObject = CreateUiObject("ResultText", resultPopupRect, typeof(Text));
        RectTransform resultTextRect = resultTextObject.GetComponent<RectTransform>();
        resultTextRect.anchorMin = new Vector2(0f, 0.45f);
        resultTextRect.anchorMax = new Vector2(1f, 1f);
        resultTextRect.offsetMin = new Vector2(24f, 0f);
        resultTextRect.offsetMax = new Vector2(-24f, -20f);
        Text resultText = resultTextObject.GetComponent<Text>();
        resultText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        resultText.fontSize = 56;
        resultText.alignment = TextAnchor.MiddleCenter;
        resultText.color = Color.white;
        resultText.raycastTarget = false;
        resultText.text = "You Win!";

        GameObject popupButtonObject = CreateUiObject("PopupNewGameButton", resultPopupRect, typeof(Image), typeof(Button));
        RectTransform popupButtonRect = popupButtonObject.GetComponent<RectTransform>();
        popupButtonRect.anchorMin = new Vector2(0.5f, 0f);
        popupButtonRect.anchorMax = new Vector2(0.5f, 0f);
        popupButtonRect.pivot = new Vector2(0.5f, 0f);
        popupButtonRect.anchoredPosition = new Vector2(0f, 32f);
        popupButtonRect.sizeDelta = new Vector2(210f, 50f);
        Image popupButtonImage = popupButtonObject.GetComponent<Image>();
        popupButtonImage.color = new Color(0.9f, 0.9f, 0.9f, 1f);
        Button popupNewGameButton = popupButtonObject.GetComponent<Button>();

        GameObject popupButtonTextObject = CreateUiObject("Text", popupButtonRect, typeof(Text));
        RectTransform popupButtonTextRect = popupButtonTextObject.GetComponent<RectTransform>();
        Stretch(popupButtonTextRect);
        Text popupButtonText = popupButtonTextObject.GetComponent<Text>();
        popupButtonText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        popupButtonText.fontSize = 22;
        popupButtonText.alignment = TextAnchor.MiddleCenter;
        popupButtonText.color = Color.black;
        popupButtonText.raycastTarget = false;
        popupButtonText.text = "New Game";

        resultPopup.SetActive(false);

        GameObject apiObject = new GameObject("GomokuApiClient");
        GomokuApiClient api = apiObject.AddComponent<GomokuApiClient>();
        api.boardSize = 8;

        GameObject boardObject = new GameObject("UnityGomokuBoard");
        UnityGomokuBoard board = boardObject.AddComponent<UnityGomokuBoard>();
        board.api = api;
        board.useApi = true;
        board.boardRect = panelRect;
        board.stonesParent = stones.GetComponent<RectTransform>();
        board.previewStone = previewRect;
        board.resultPopup = resultPopup;
        board.resultPopupText = resultText;
        board.blackStonePrefab = blackStonePrefab;
        board.whiteStonePrefab = whiteStonePrefab;
        board.aiSuggestionPrefab = suggestionPrefab;
        board.boardSize = 8;
        board.resetOnStart = true;

        GameObject drawerObject = new GameObject("GomokuGridDrawer");
        GomokuGridDrawer drawer = drawerObject.AddComponent<GomokuGridDrawer>();
        drawer.boardRect = panelRect;
        drawer.lineParent = lines.GetComponent<RectTransform>();
        drawer.boardSize = 8;
        drawer.lineThickness = 3f;
        drawer.lineColor = new Color(0.1f, 0.06f, 0.025f, 1f);
        drawer.DrawGrid();

        GameObject virtualTouchObject = new GameObject("PhantomVirtualTouch");
        PhantomVirtualTouchToGomoku virtualTouch = virtualTouchObject.AddComponent<PhantomVirtualTouchToGomoku>();
        virtualTouch.unityBoard = board;
        HapticPlugin hapticPlugin = Object.FindFirstObjectByType<HapticPlugin>();
        virtualTouch.hapticPlugin = hapticPlugin;
        virtualTouch.stylusTip = FindStylusTip(hapticPlugin);
        virtualTouch.useHapticButton = true;
        virtualTouch.hapticButtonIndex = 0;
        virtualTouch.manualModeKey = KeyCode.Alpha1;
        virtualTouch.aiAssistModeKey = KeyCode.Alpha2;
        virtualTouch.remoteControlModeKey = KeyCode.Alpha3;
        virtualTouch.resetCalibrationAltKey = KeyCode.Backspace;
        virtualTouch.aiServerUrl = api.serverUrl;
        virtualTouch.calibrationPrefsKey = "PhantomTouchGomokuCalibration";
        virtualTouch.assistSnapDistance = 0.012f;
        virtualTouch.assistSpringMagnitude = 0.008f;
        virtualTouch.remoteSpringMagnitude = 0.035f;
        virtualTouch.remoteDirectPull = false;
        virtualTouch.remoteAnchorSpeed = 0.18f;
        virtualTouch.remoteBrakeDistance = 0.018f;
        virtualTouch.remoteMinSpringMultiplier = 0.9f;
        virtualTouch.remoteMinAnchorSpeedMultiplier = 0.8f;
        virtualTouch.remoteLeadDistance = 0.012f;
        virtualTouch.remoteLeadStopDistance = 0.008f;
        virtualTouch.remotePlaceDistance = 0.006f;
        virtualTouch.remoteAnchorArrivalDistance = 0.002f;
        virtualTouch.remoteStableSeconds = 0.65f;
        virtualTouch.remoteMaxMoveSeconds = 8.0f;
        virtualTouch.lockRemoteStylusVisualRotation = true;
        virtualTouch.remoteStylusEulerAngles = Vector3.zero;
        virtualTouch.showDebugUI = false;
        virtualTouch.statusText = statusText;
        virtualTouch.popupNewGameButton = popupNewGameButton;

        CreateEventSystem();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        Debug.Log("[GomokuSetup] GomokuHapticScene setup complete: 8x8 board, Flask AI play, Phantom button calibration.");
    }

    private static Transform FindStylusTip(HapticPlugin plugin)
    {
        if (plugin == null)
            return null;

        if (plugin.VisualizationMesh != null)
            return plugin.VisualizationMesh.transform;

        if (plugin.CollisionMesh != null)
            return plugin.CollisionMesh.transform;

        return plugin.transform;
    }

    private static void CreateEventSystem()
    {
        GameObject eventSystem = new GameObject("EventSystem", typeof(EventSystem));
        eventSystem.transform.SetAsLastSibling();
    }

    private static GameObject CreateStonePrefab(string name, Color color, float size)
    {
        GameObject stone = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(CircleGraphic));
        RectTransform rect = stone.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(size, size);
        CircleGraphic graphic = stone.GetComponent<CircleGraphic>();
        graphic.color = color;

        string path = $"{PrefabFolder}/{name}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(stone, path);
        Object.DestroyImmediate(stone);
        return prefab;
    }

    private static GameObject CreateUiObject(string name, Transform parent, params System.Type[] components)
    {
        System.Type[] allComponents = new System.Type[components.Length + 1];
        allComponents[0] = typeof(RectTransform);
        for (int i = 0; i < components.Length; i++)
            allComponents[i + 1] = components[i];

        GameObject obj = new GameObject(name, allComponents);
        obj.transform.SetParent(parent, false);
        return obj;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
    }

    private static void DeleteIfExists(string name)
    {
        List<GameObject> targets = new List<GameObject>();
        GameObject[] objects = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (GameObject obj in objects)
        {
            if (obj != null && obj.name == name)
                targets.Add(obj);
        }

        foreach (GameObject target in targets)
        {
            if (target != null)
                Object.DestroyImmediate(target);
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
        string folder = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, folder);
    }

    private static void RemoveComponentIfExists(string gameObjectName, string componentTypeName)
    {
        GameObject target = GameObject.Find(gameObjectName);
        if (target == null)
            return;

        Component component = target.GetComponent(componentTypeName);
        if (component != null)
            Object.DestroyImmediate(component);
    }
}
