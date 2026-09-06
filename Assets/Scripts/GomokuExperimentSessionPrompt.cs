using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Runtime-only participant/session prompt shared by experiment scenes.
/// Participant 000 is the test default. When the session field is left on
/// "자동", the experiment controller assigns S1, S2, S3, ... automatically.
/// </summary>
public sealed class GomokuExperimentSessionPrompt : MonoBehaviour
{
    private InputField participantInput;
    private InputField sessionInput;
    private Button startButton;
    private RectTransform startButtonRect;
    private RectTransform practiceButtonRect;
    private RectTransform experimentButtonRect;
    private RectTransform confidenceOnButtonRect;
    private RectTransform confidenceOffButtonRect;
    private Image practiceButtonImage;
    private Image experimentButtonImage;
    private Image confidenceOnButtonImage;
    private Image confidenceOffButtonImage;
    private Canvas promptCanvas;
    private Action<string, int, bool, bool> onConfirmed;
    private bool runTypeSelected;
    private bool practiceSelected;
    private bool confidenceSelected;
    private bool confidenceValueVisibleSelected;
    private bool submitting;
    private bool useEnglishUi;

    public static GomokuExperimentSessionPrompt Show(
        Canvas canvas,
        string experimentId,
        Action<string, int, bool, bool> onConfirmed,
        bool useEnglishUi = false)
    {
        if (canvas == null)
            return null;

        EnsureUiInput(canvas);

        GameObject overlay = new GameObject(
            experimentId + "ExperimentSessionPrompt",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(GomokuExperimentSessionPrompt));
        overlay.transform.SetParent(canvas.transform, false);
        overlay.transform.SetAsLastSibling();

        RectTransform overlayRect = overlay.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;

        Image overlayImage = overlay.GetComponent<Image>();
        overlayImage.color = new Color(0f, 0f, 0f, 0.58f);
        overlayImage.raycastTarget = true;

        GomokuExperimentSessionPrompt prompt = overlay.GetComponent<GomokuExperimentSessionPrompt>();
        prompt.promptCanvas = canvas;
        prompt.onConfirmed = onConfirmed;
        prompt.useEnglishUi = useEnglishUi;
        prompt.Build(experimentId);
        return prompt;
    }

    private string Ui(string korean, string english)
    {
        return useEnglishUi ? english : korean;
    }

    private static bool IsAutomaticSessionText(string text)
    {
        string value = (text ?? string.Empty).Trim();
        return string.Equals(value, "자동", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value, "Auto", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(value, "Automatic", StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureUiInput(Canvas canvas)
    {
        if (canvas.GetComponent<GraphicRaycaster>() == null)
            canvas.gameObject.AddComponent<GraphicRaycaster>();

        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            eventSystem = FindFirstObjectByType<EventSystem>();

        if (eventSystem == null)
        {
            GameObject eventSystemObject = new GameObject("EventSystem", typeof(EventSystem));
            eventSystem = eventSystemObject.GetComponent<EventSystem>();
        }

#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.UI.InputSystemUIInputModule inputSystemModule =
            eventSystem.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        if (inputSystemModule == null)
            inputSystemModule = eventSystem.gameObject.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        inputSystemModule.enabled = true;

        StandaloneInputModule[] legacyModules = FindObjectsByType<StandaloneInputModule>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (StandaloneInputModule legacyModule in legacyModules)
        {
            if (legacyModule != null)
                legacyModule.enabled = false;
        }
#else
        StandaloneInputModule standaloneModule = eventSystem.GetComponent<StandaloneInputModule>();
        if (standaloneModule == null)
            standaloneModule = eventSystem.gameObject.AddComponent<StandaloneInputModule>();
        standaloneModule.enabled = true;
#endif
    }

    private void Build(string experimentId)
    {
        GameObject panel = new GameObject("PromptPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        panelRect.sizeDelta = new Vector2(500f, 510f);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.96f, 0.96f, 0.98f, 0.98f);
        panelImage.raycastTarget = false;

        CreateText(panelRect, "Title", Ui(experimentId + " 로그 정보 입력", "Enter " + experimentId + " Logging Info"), new Vector2(0f, -28f), new Vector2(440f, 42f), 26, FontStyle.Bold, TextAnchor.MiddleCenter, Color.black);
        CreateText(panelRect, "ParticipantLabel", Ui("피험자 번호", "Participant ID"), new Vector2(-110f, -86f), new Vector2(160f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleRight, Color.black);
        CreateText(panelRect, "SessionLabel", Ui("세션 번호", "Session No."), new Vector2(-110f, -138f), new Vector2(160f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleRight, Color.black);

        participantInput = CreateInput(panelRect, "ParticipantInput", "000", new Vector2(88f, -86f));
        sessionInput = CreateInput(panelRect, "SessionInput", Ui("자동", "Auto"), new Vector2(88f, -138f));

        CreateText(panelRect, "RunTypeLabel", Ui("진행 유형을 먼저 선택하세요", "Select a run type first"), new Vector2(0f, -190f), new Vector2(440f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleCenter, Color.black);
        Button practiceButton = CreateButton(panelRect, "PracticeButton", Ui("연습판 (3분)", "Practice Board (3 min)"), new Vector2(-100f, -238f), new Vector2(185f, 46f));
        string experimentDurationLabel = string.Equals(experimentId, "Exp1", StringComparison.OrdinalIgnoreCase)
            ? Ui("실제 실험 (7분)", "Experiment (7 min)")
            : Ui("실제 실험 (5분)", "Experiment (5 min)");
        Button experimentButton = CreateButton(panelRect, "ExperimentButton", experimentDurationLabel, new Vector2(100f, -238f), new Vector2(185f, 46f));
        practiceButton.onClick.AddListener(() => SelectRunType(true));
        experimentButton.onClick.AddListener(() => SelectRunType(false));
        practiceButtonRect = practiceButton.transform as RectTransform;
        experimentButtonRect = experimentButton.transform as RectTransform;
        practiceButtonImage = practiceButton.GetComponent<Image>();
        experimentButtonImage = experimentButton.GetComponent<Image>();

        CreateText(panelRect, "ConfidenceLabel", Ui("신뢰도 표시 여부를 선택하세요", "Select confidence display"), new Vector2(0f, -292f), new Vector2(440f, 32f), 19, FontStyle.Bold, TextAnchor.MiddleCenter, Color.black);
        Button confidenceOnButton = CreateButton(panelRect, "ConfidenceOnButton", Ui("신뢰도 O", "Confidence O"), new Vector2(-100f, -340f), new Vector2(185f, 46f));
        Button confidenceOffButton = CreateButton(panelRect, "ConfidenceOffButton", Ui("신뢰도 X", "Confidence X"), new Vector2(100f, -340f), new Vector2(185f, 46f));
        confidenceOnButton.onClick.AddListener(() => SelectConfidenceVisibility(true));
        confidenceOffButton.onClick.AddListener(() => SelectConfidenceVisibility(false));
        confidenceOnButtonRect = confidenceOnButton.transform as RectTransform;
        confidenceOffButtonRect = confidenceOffButton.transform as RectTransform;
        confidenceOnButtonImage = confidenceOnButton.GetComponent<Image>();
        confidenceOffButtonImage = confidenceOffButton.GetComponent<Image>();

        startButton = CreateButton(panelRect, "StartButton", Ui("옵션 선택 후 시작", "Select Options First"), new Vector2(0f, -408f), new Vector2(240f, 46f));
        startButton.onClick.AddListener(Confirm);
        startButtonRect = startButton.transform as RectTransform;
        startButton.interactable = false;

        CreateText(panelRect, "Hint", Ui(
            "피험자 번호는 입력 그대로 저장 · 세션 '자동'은 다음 번호 사용",
            "Participant ID is saved as entered · session 'Auto' uses the next number"), new Vector2(0f, -468f), new Vector2(460f, 28f), 15, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.25f, 0.25f, 0.25f, 1f));
        UpdateRunTypeButtonVisuals();
        UpdateConfidenceButtonVisuals();
        UpdateStartButtonState();
    }

    private void Update()
    {
        if (submitting || startButtonRect == null)
            return;

#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
        {
            Confirm();
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            if (ProcessRunTypeOrStartPress(mouse.position.ReadValue()))
                return;
        }

        Pen pen = Pen.current;
        if (pen != null && pen.tip.wasPressedThisFrame)
        {
            if (ProcessRunTypeOrStartPress(pen.position.ReadValue()))
                return;
        }

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            foreach (UnityEngine.InputSystem.Controls.TouchControl touch in touchscreen.touches)
            {
                if (touch.press.wasPressedThisFrame && ProcessRunTypeOrStartPress(touch.position.ReadValue()))
                {
                    return;
                }
            }
        }
#else
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            Confirm();
            return;
        }

        if (Input.GetMouseButtonDown(0) && ProcessRunTypeOrStartPress(Input.mousePosition))
        {
            return;
        }

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            if (touch.phase == TouchPhase.Began && ProcessRunTypeOrStartPress(touch.position))
            {
                return;
            }
        }
#endif
    }

    private bool ProcessRunTypeOrStartPress(Vector2 screenPoint)
    {
        Camera eventCamera = null;
        if (promptCanvas != null && promptCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            eventCamera = promptCanvas.worldCamera;

        if (practiceButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(practiceButtonRect, screenPoint, eventCamera))
        {
            SelectRunType(true);
            return true;
        }

        if (experimentButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(experimentButtonRect, screenPoint, eventCamera))
        {
            SelectRunType(false);
            return true;
        }

        if (confidenceOnButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(confidenceOnButtonRect, screenPoint, eventCamera))
        {
            SelectConfidenceVisibility(true);
            return true;
        }

        if (confidenceOffButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(confidenceOffButtonRect, screenPoint, eventCamera))
        {
            SelectConfidenceVisibility(false);
            return true;
        }

        if (startButtonRect != null &&
            RectTransformUtility.RectangleContainsScreenPoint(startButtonRect, screenPoint, eventCamera))
        {
            Confirm();
            return true;
        }

        return false;
    }

    private void SelectRunType(bool practice)
    {
        practiceSelected = practice;
        runTypeSelected = true;
        UpdateRunTypeButtonVisuals();
        UpdateStartButtonState();
    }

    private void SelectConfidenceVisibility(bool visible)
    {
        confidenceValueVisibleSelected = visible;
        confidenceSelected = true;
        UpdateConfidenceButtonVisuals();
        UpdateStartButtonState();
    }

    private void UpdateStartButtonState()
    {
        if (startButton != null)
        {
            bool ready = runTypeSelected && confidenceSelected;
            startButton.interactable = ready;
            Text label = startButton.GetComponentInChildren<Text>(true);
            if (label != null)
                label.text = ready ? Ui("시작", "Start") : Ui("옵션 선택 후 시작", "Select Options First");
        }
    }

    private void UpdateRunTypeButtonVisuals()
    {
        Color inactive = new Color(0.34f, 0.38f, 0.46f, 1f);
        Color selected = new Color(0.10f, 0.48f, 0.28f, 1f);
        if (practiceButtonImage != null)
            practiceButtonImage.color = runTypeSelected && practiceSelected ? selected : inactive;
        if (experimentButtonImage != null)
            experimentButtonImage.color = runTypeSelected && !practiceSelected ? selected : inactive;
    }

    private void UpdateConfidenceButtonVisuals()
    {
        Color inactive = new Color(0.34f, 0.38f, 0.46f, 1f);
        Color selected = new Color(0.10f, 0.48f, 0.28f, 1f);
        if (confidenceOnButtonImage != null)
            confidenceOnButtonImage.color = confidenceSelected && confidenceValueVisibleSelected ? selected : inactive;
        if (confidenceOffButtonImage != null)
            confidenceOffButtonImage.color = confidenceSelected && !confidenceValueVisibleSelected ? selected : inactive;
    }

    private void Confirm()
    {
        if (submitting)
            return;
        if (!runTypeSelected || !confidenceSelected)
            return;

        submitting = true;
        string participant = participantInput != null ? participantInput.text.Trim() : string.Empty;
        if (string.IsNullOrWhiteSpace(participant))
            participant = "000";

        string sessionText = sessionInput != null ? sessionInput.text.Trim() : string.Empty;
        int sessionNo = 0;
        if (!string.IsNullOrWhiteSpace(sessionText) &&
            !IsAutomaticSessionText(sessionText) &&
            int.TryParse(sessionText, out int parsedSessionNo))
        {
            sessionNo = Mathf.Max(1, parsedSessionNo);
        }

        onConfirmed?.Invoke(participant, sessionNo, practiceSelected, confidenceValueVisibleSelected);
        Destroy(gameObject);
    }

    private static Text CreateText(RectTransform parent, string name, string value, Vector2 position, Vector2 size, int fontSize, FontStyle style, TextAnchor alignment, Color color)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Text text = obj.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = color;
        text.text = value;
        text.raycastTarget = false;
        return text;
    }

    private static InputField CreateInput(RectTransform parent, string name, string placeholderText, Vector2 position)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(190f, 38f);

        Image image = obj.GetComponent<Image>();
        image.color = Color.white;
        image.raycastTarget = true;

        Text inputText = CreateStretchText(obj.transform, "Text", 20, Color.black);
        inputText.supportRichText = false;
        Text placeholder = CreateStretchText(obj.transform, "Placeholder", 20, new Color(0.55f, 0.55f, 0.55f, 0.8f));
        placeholder.text = placeholderText;

        InputField input = obj.GetComponent<InputField>();
        input.textComponent = inputText;
        input.placeholder = placeholder;
        input.text = string.Empty;
        input.lineType = InputField.LineType.SingleLine;
        return input;
    }

    private static Text CreateStretchText(Transform parent, string name, int fontSize, Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(12f, 4f);
        rect.offsetMax = new Vector2(-12f, -4f);

        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleLeft;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    private static Button CreateButton(RectTransform parent, string name, string label, Vector2 position, Vector2 size)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Image image = obj.GetComponent<Image>();
        image.color = new Color(0.12f, 0.28f, 0.62f, 1f);
        image.raycastTarget = true;

        Button button = obj.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(0.18f, 0.38f, 0.78f, 1f);
        colors.pressedColor = new Color(0.07f, 0.18f, 0.46f, 1f);
        button.colors = colors;

        Text buttonText = CreateStretchText(obj.transform, "Text", 21, Color.white);
        buttonText.fontStyle = FontStyle.Bold;
        buttonText.alignment = TextAnchor.MiddleCenter;
        buttonText.rectTransform.offsetMin = Vector2.zero;
        buttonText.rectTransform.offsetMax = Vector2.zero;
        buttonText.text = label;
        return button;
    }
}
