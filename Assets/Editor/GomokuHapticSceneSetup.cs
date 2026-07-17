using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class GomokuHapticSceneSetup
{
    private const string ScenePath = "Assets/3DSystems/HapticsDirect/FeaturesScenes/GomokuHapticScene.unity";
    private const string PrefabFolder = "Assets/Gomoku/Prefabs";
    private const int BoardSize = GomokuApiClient.FixedBoardSize;
    private const float BoardPanelSize = 620f;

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
        panelRect.sizeDelta = new Vector2(BoardPanelSize, BoardPanelSize);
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
        previewGraphic.color = new Color(0.45f, 0.45f, 0.45f, 0.55f);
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
        statusText.horizontalOverflow = HorizontalWrapMode.Overflow;
        statusText.verticalOverflow = VerticalWrapMode.Overflow;
        statusText.raycastTarget = false;
        statusText.text =
            "Phantom Touch: CHECKING\n" +
            "Gomoku AI: CHECKING\n" +
            "AI Engine: CHECKING\n" +
            "AI URL: http://127.0.0.1:5000\n" +
            "Game: Playing\n" +
            "Mode: 1 Manual\n" +
            "Assist: --\n" +
            "Calibration saved: --\n" +
            "Calibration 1 bottom-left: --\n" +
            "Calibration 2 bottom-right: --\n" +
            "Calibration 3 top-right: --\n" +
            "Calibration 4 top-left: --\n" +
            "Stylus lower button: PLACE OFF\n" +
            "Stylus shadow: OFF\n" +
            "Next: 1   Board touch/click: place   T: stylus option   S: shadow   Modes: 1/2/3/4/5/6/7/8";

        GameObject xaiPanel = CreateUiObject("SharedXAITextPanel", canvasRect, typeof(Image));
        RectTransform xaiPanelRect = xaiPanel.GetComponent<RectTransform>();
        xaiPanelRect.anchorMin = new Vector2(0.5f, 0.5f);
        xaiPanelRect.anchorMax = new Vector2(0.5f, 0.5f);
        xaiPanelRect.pivot = new Vector2(1f, 1f);
        xaiPanelRect.anchoredPosition = new Vector2(220f - BoardPanelSize * 0.5f - 24f, BoardPanelSize * 0.5f);
        xaiPanelRect.sizeDelta = new Vector2(150f, 58f);
        Image xaiPanelImage = xaiPanel.GetComponent<Image>();
        xaiPanelImage.color = new Color(0.02f, 0.025f, 0.03f, 0.9f);
        xaiPanelImage.raycastTarget = false;

        GameObject xaiTextObject = CreateUiObject("Text", xaiPanelRect, typeof(Text));
        RectTransform xaiTextRect = xaiTextObject.GetComponent<RectTransform>();
        xaiTextRect.anchorMin = Vector2.zero;
        xaiTextRect.anchorMax = Vector2.one;
        xaiTextRect.offsetMin = new Vector2(20f, 18f);
        xaiTextRect.offsetMax = new Vector2(-20f, -18f);
        Text xaiText = xaiTextObject.GetComponent<Text>();
        xaiText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        xaiText.fontSize = 22;
        xaiText.lineSpacing = 1.08f;
        xaiText.alignment = TextAnchor.UpperLeft;
        xaiText.color = Color.white;
        xaiText.supportRichText = true;
        xaiText.horizontalOverflow = HorizontalWrapMode.Wrap;
        xaiText.verticalOverflow = VerticalWrapMode.Truncate;
        xaiText.raycastTarget = false;
        xaiText.text = "";
        xaiPanel.SetActive(false);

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
        api.serverUrl = "http://127.0.0.1:5000";
        api.apiMode = GomokuApiClient.ApiMode.RapfiStateless;
        api.boardSize = BoardSize;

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
        board.boardSize = BoardSize;
        board.resetOnStart = true;
        board.showOpponentLastMoveMarker = true;
        board.opponentLastMoveMarkerSize = 18f;
        board.opponentLastMoveMarkerOuterColor = new Color(0.02f, 0.02f, 0.02f, 0.95f);
        board.opponentLastMoveMarkerInnerColor = new Color(1f, 0.22f, 0.08f, 0.95f);

        GameObject drawerObject = new GameObject("GomokuGridDrawer");
        GomokuGridDrawer drawer = drawerObject.AddComponent<GomokuGridDrawer>();
        drawer.boardRect = panelRect;
        drawer.lineParent = lines.GetComponent<RectTransform>();
        drawer.boardSize = BoardSize;
        drawer.lineThickness = 3f;
        drawer.lineColor = new Color(0.1f, 0.06f, 0.025f, 1f);
        drawer.DrawGrid();
        board.gridDrawer = drawer;

        GameObject virtualTouchObject = new GameObject("PhantomVirtualTouch");
        PhantomVirtualTouchToGomoku virtualTouch = virtualTouchObject.AddComponent<PhantomVirtualTouchToGomoku>();
        virtualTouch.unityBoard = board;
        HapticPlugin hapticPlugin = Object.FindFirstObjectByType<HapticPlugin>();
        virtualTouch.hapticPlugin = hapticPlugin;
        virtualTouch.stylusTip = FindStylusTip(hapticPlugin);
        virtualTouch.useHapticButton = true;
        virtualTouch.hapticButtonIndex = 0;
        virtualTouch.stylusLowerButtonTouchEnabled = false;
        virtualTouch.stylusLowerButtonIndex = 1;
        virtualTouch.hideHapticVisuals = true;
        virtualTouch.manualModeKey = KeyCode.Alpha1;
        virtualTouch.aiAssistModeKey = KeyCode.Alpha2;
        virtualTouch.remoteControlModeKey = KeyCode.Alpha3;
        virtualTouch.sharedXaiModeKey = KeyCode.Alpha4;
        virtualTouch.xaiBlockModeKey = KeyCode.Alpha5;
        virtualTouch.xaiAttractModeKey = KeyCode.Alpha6;
        virtualTouch.xaiHapticBlockModeKey = KeyCode.Alpha7;
        virtualTouch.xaiHapticAttractModeKey = KeyCode.Alpha8;
        virtualTouch.xaiForceVisualizationToggleKey = KeyCode.V;
        virtualTouch.xaiForceMonitorToggleKey = KeyCode.F;
        virtualTouch.xaiMoveMarkerToggleKey = KeyCode.C;
        virtualTouch.virtualTouchKey = KeyCode.T;
        virtualTouch.shadowToggleKey = KeyCode.S;
        virtualTouch.resetCalibrationAltKey = KeyCode.Backspace;
        virtualTouch.showCalibrationMarkers = false;
        virtualTouch.aiServerUrl = api.serverUrl;
        virtualTouch.calibrationPrefsKey = "PhantomTouchGomokuCalibration";
        virtualTouch.enableScreenTouchInput = true;
        virtualTouch.stylusShadowVisible = true;
        virtualTouch.stylusShadowColor = new Color(0.45f, 0.45f, 0.45f, 0.55f);
        virtualTouch.stylusShadowSize = 42f;
        virtualTouch.usePressPositionStabilization = true;
        virtualTouch.pressSampleWindowSeconds = 0.22f;
        virtualTouch.pressMinimumSamples = 3;
        virtualTouch.pressOutlierDistance = 0.006f;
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
        virtualTouch.xaiGuideBaseForce = 0.004f;
        virtualTouch.xaiGuideMaxForce = 0.018f;
        virtualTouch.xaiGuideRangeCells = 3.0f;
        virtualTouch.xaiGuideStopCells = 0.3f;
        virtualTouch.xaiGuideSmoothingSeconds = 0.18f;
        virtualTouch.xaiBlockMaxForce = 0.032f;
        virtualTouch.xaiBlockRangeCells = 1.8f;
        virtualTouch.xaiBlockAnchorLeadCells = 1.5f;
        virtualTouch.xaiConfidenceMinForceMultiplier = 0.45f;
        virtualTouch.xaiConfidenceMaxForceMultiplier = 1f;
        virtualTouch.xaiAttractMaxForce = virtualTouch.xaiBlockMaxForce;
        virtualTouch.xaiAttractMinForce = 0f;
        virtualTouch.xaiAttractRangeCells = 8.0f;
        virtualTouch.xaiAttractCaptureCells = virtualTouch.xaiAttractRangeCells;
        virtualTouch.xaiAttractNonlinearGain = 1f;
        virtualTouch.xaiAttractStopCells = 0.04f;
        virtualTouch.xaiAttractAnchorLeadCells = virtualTouch.xaiBlockAnchorLeadCells;
        virtualTouch.xaiAttractStabilityCells = 0.18f;
        virtualTouch.xaiForceVectorThickness = 12f;
        virtualTouch.xaiAiMarkerSize = 74f;
        virtualTouch.xaiUserMarkerSize = 74f;
        virtualTouch.xaiMarkerStatsFontSize = 16;
        virtualTouch.xaiPanel = xaiPanel;
        virtualTouch.xaiPanelText = xaiText;
        virtualTouch.showDebugUI = false;
        virtualTouch.statusText = statusText;
        virtualTouch.popupNewGameButton = popupNewGameButton;
        CreateControlButtons(canvasRect, virtualTouch);
        HideHapticVisualRenderers(hapticPlugin);

        CreateEventSystem();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        Debug.Log($"[GomokuSetup] GomokuHapticScene setup complete: {BoardSize}x{BoardSize} board, Rapfi Flask AI play, Phantom button calibration.");
    }

    private static void CreateControlButtons(RectTransform canvasRect, PhantomVirtualTouchToGomoku virtualTouch)
    {
        GameObject panel = CreateUiObject("GomokuControlButtons", canvasRect, typeof(Image));
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        virtualTouch.controlButtonsPanel = panelRect;
        panelRect.anchorMin = new Vector2(0f, 0f);
        panelRect.anchorMax = new Vector2(0f, 0f);
        panelRect.pivot = new Vector2(0f, 0f);
        panelRect.anchoredPosition = new Vector2(24f, 24f);
        panelRect.sizeDelta = new Vector2(600f, 150f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.025f, 0.028f, 0.032f, 0.86f);
        panelImage.raycastTarget = true;

        Vector2 modeSize = new Vector2(68f, 30f);
        Vector2 actionSize = new Vector2(86f, 32f);
        float left = 14f;
        float top = -14f;
        float gap = 6f;

        string[] modeLabels =
        {
            "1 Manual",
            "2 Assist",
            "3 Remote",
            "4 XAI",
            "5 Block",
            "6 Attract",
            "7 H-Block",
            "8 H-Attr"
        };

        for (int i = 0; i < modeLabels.Length; i++)
        {
            Button button = CreateControlButton(panelRect, "Mode" + (i + 1), modeLabels[i], new Vector2(left + i * (modeSize.x + gap), top), modeSize);
            UnityEventTools.AddIntPersistentListener(button.onClick, virtualTouch.SetInputModeFromButton, i + 1);
        }

        Button stylusButton = CreateControlButton(panelRect, "StylusLowerButton", "T Stylus", new Vector2(left, -54f), actionSize);
        UnityEventTools.AddPersistentListener(stylusButton.onClick, virtualTouch.TriggerToggleStylusLowerButtonTouch);

        Button undoButton = CreateControlButton(panelRect, "Undo", "Undo", new Vector2(left + 1f * (actionSize.x + gap), -54f), actionSize);
        UnityEventTools.AddPersistentListener(undoButton.onClick, virtualTouch.TriggerUndo);

        Button shadowButton = CreateControlButton(panelRect, "Suggest", "S Shadow", new Vector2(left + 2f * (actionSize.x + gap), -54f), actionSize);
        UnityEventTools.AddPersistentListener(shadowButton.onClick, virtualTouch.TriggerToggleStylusShadow);

        Button newButton = CreateControlButton(panelRect, "NewGame", "N New", new Vector2(left + 3f * (actionSize.x + gap), -54f), actionSize);
        UnityEventTools.AddPersistentListener(newButton.onClick, virtualTouch.TriggerNewGame);

        Button resetButton = CreateControlButton(panelRect, "ResetCalibration", "R Calib", new Vector2(left + 4f * (actionSize.x + gap), -54f), actionSize);
        UnityEventTools.AddPersistentListener(resetButton.onClick, virtualTouch.TriggerResetCalibration);

        Button forceButton = CreateControlButton(panelRect, "ForceVisualization", "F Force", new Vector2(left, -94f), actionSize);
        UnityEventTools.AddPersistentListener(forceButton.onClick, virtualTouch.TriggerToggleXaiForceVisualization);

        Button markerButton = CreateControlButton(panelRect, "MoveMarkers", "C Marks", new Vector2(left + 1f * (actionSize.x + gap), -94f), actionSize);
        UnityEventTools.AddPersistentListener(markerButton.onClick, virtualTouch.TriggerToggleHapticOnlyXaiMoveMarkers);
    }

    private static Button CreateControlButton(RectTransform parent, string name, string label, Vector2 anchoredPosition, Vector2 size)
    {
        GameObject buttonObject = CreateUiObject(name, parent, typeof(Image), typeof(Button));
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

        GameObject textObject = CreateUiObject("Text", buttonRect, typeof(Text));
        RectTransform textRect = textObject.GetComponent<RectTransform>();
        Stretch(textRect);

        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 15;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.black;
        text.raycastTarget = false;
        text.text = label;

        return button;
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

    private static void HideHapticVisualRenderers(HapticPlugin plugin)
    {
        if (plugin == null)
            return;

        if (plugin.VisualizationMesh != null)
            DisableRenderersUnder(plugin.VisualizationMesh.transform.root);

        if (plugin.CollisionMesh != null)
            DisableRenderersUnder(plugin.CollisionMesh.transform);
    }

    private static void DisableRenderersUnder(Transform root)
    {
        if (root == null)
            return;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
            renderers[i].enabled = false;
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
