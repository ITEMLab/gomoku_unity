using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System.Collections;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class PhantomVirtualTouchToGomoku : MonoBehaviour
{
    private enum CalibrationCorner
    {
        BottomLeft = 0,
        BottomRight = 1,
        TopRight = 2,
        TopLeft = 3
    }

    [Header("Haptic Stylus")]
    public Transform stylusTip;
    public HapticPlugin hapticPlugin;
    public bool useHapticButton = true;
    public int hapticButtonIndex = 0;

    [Header("Gomoku Board")]
    public UnityGomokuBoard unityBoard;

    [Header("Keyboard Fallback")]
    public KeyCode manualModeKey = KeyCode.Alpha1;
    public KeyCode aiAssistModeKey = KeyCode.Alpha2;
    public KeyCode remoteControlModeKey = KeyCode.Alpha3;
    public KeyCode virtualTouchKey = KeyCode.Space;
    public KeyCode resetCalibrationKey = KeyCode.R;
    public KeyCode resetCalibrationAltKey = KeyCode.Backspace;
    public KeyCode suggestKey = KeyCode.S;
    public KeyCode newGameKey = KeyCode.N;

    [Header("Calibration")]
    public bool autoStartCalibration = true;
    public float markerSize = 0.02f;

    [Header("Debug")]
    public bool showDebugUI = true;
    public Text statusText;
    public Button popupNewGameButton;

    [Header("AI Server")]
    public string aiServerUrl = "http://163.180.160.225:5000";
    public float aiStatusCheckInterval = 2f;
    public string calibrationPrefsKey = "PhantomTouchGomokuCalibration";

    [Header("Input Safety")]
    public float startupInputDelay = 1.0f;
    public float touchDebounceSeconds = 0.45f;

    [Header("AI Assist Mode")]
    public float assistSnapDistance = 0.012f;
    public float assistSpringMagnitude = 0.008f;

    [Header("Remote Control Mode")]
    public float remoteSpringMagnitude = 0.035f;
    public bool remoteDirectPull = false;
    public float remoteAnchorSpeed = 0.18f;
    public float remoteBrakeDistance = 0.018f;
    public float remoteMinSpringMultiplier = 0.9f;
    public float remoteMinAnchorSpeedMultiplier = 0.8f;
    public float remoteLeadDistance = 0.012f;
    public float remoteLeadStopDistance = 0.008f;
    public float remotePlaceDistance = 0.006f;
    public float remoteAnchorArrivalDistance = 0.002f;
    public float remoteStableSeconds = 0.65f;
    public float remoteMaxMoveSeconds = 8.0f;
    public bool lockRemoteStylusVisualRotation = true;
    public Vector3 remoteStylusEulerAngles = new Vector3(0f, 0f, 0f);

    private readonly Vector3[] corners = new Vector3[4];
    private readonly bool[] hasCorner = new bool[4];
    private readonly GameObject[] markers = new GameObject[4];
    private readonly Color[] markerColors = { Color.red, Color.green, Color.yellow, Color.blue };

    private int calibrationIndex;
    private Vector2 currentUV;
    private Vector2Int currentCell;
    private bool aiServerConnected;
    private string aiServerStatus = "CHECKING";
    private bool loadedSavedCalibration;
    private float inputReadyTime;
    private float lastTouchTime = -99f;
    private int inputMode = 1;
    private bool assistMovePending;
    private bool assistSuggestionRequesting;
    private bool waitingForOpponentAi;
    private Vector2Int assistTargetCell;
    private Vector3 assistTargetWorld;
    private GameObject assistSpringAnchor;
    private bool remoteControlActive;
    private float remoteControlStartedAt;
    private float remoteStableTimer;
    private Vector3 remoteAnchorWorld;

    private bool IsCalibrated => hasCorner[0] && hasCorner[1] && hasCorner[2] && hasCorner[3];

    private void OnEnable()
    {
        if (hapticPlugin != null && hapticPlugin.Events == null)
            hapticPlugin.Events = new HapticEvents();

        if (hapticPlugin != null && hapticPlugin.Events != null)
        {
            hapticPlugin.Events.OnClickButton1.AddListener(OnHapticButton1Click);
            hapticPlugin.Events.OnClickButton2.AddListener(OnHapticButton2Click);
        }

        if (unityBoard != null && unityBoard.api != null)
        {
            unityBoard.api.OnSuggestionReceived += OnAssistSuggestionReceived;
            unityBoard.api.OnHumanMoveUpdated += OnHumanMoveUpdated;
            unityBoard.api.OnAiMoveUpdated += OnOpponentAiMoveUpdated;
            unityBoard.api.OnError += OnApiError;
        }
    }

    private void OnDisable()
    {
        if (hapticPlugin != null && hapticPlugin.Events != null)
        {
            hapticPlugin.Events.OnClickButton1.RemoveListener(OnHapticButton1Click);
            hapticPlugin.Events.OnClickButton2.RemoveListener(OnHapticButton2Click);
        }

        if (unityBoard != null && unityBoard.api != null)
        {
            unityBoard.api.OnSuggestionReceived -= OnAssistSuggestionReceived;
            unityBoard.api.OnHumanMoveUpdated -= OnHumanMoveUpdated;
            unityBoard.api.OnAiMoveUpdated -= OnOpponentAiMoveUpdated;
            unityBoard.api.OnError -= OnApiError;
        }

        if (popupNewGameButton != null)
            popupNewGameButton.onClick.RemoveListener(OnNewGameClicked);
    }

    private void Start()
    {
        DisableLegacyStandaloneInputModules();
        inputReadyTime = Time.time + startupInputDelay;

        if (unityBoard != null && unityBoard.api != null)
            aiServerUrl = unityBoard.api.serverUrl;

        if (popupNewGameButton != null)
        {
            popupNewGameButton.onClick.RemoveListener(OnNewGameClicked);
            popupNewGameButton.onClick.AddListener(OnNewGameClicked);
        }

        if (!TryLoadCalibration() && autoStartCalibration)
            ResetCalibration(false);

        StartCoroutine(CheckAiServerLoop());
        UpdateStatusText();
    }

    private void Update()
    {
        if (stylusTip == null || unityBoard == null)
            return;

        if (WasKeyPressed(manualModeKey))
            SetInputMode(1);

        if (WasKeyPressed(aiAssistModeKey))
            SetInputMode(2);

        if (WasKeyPressed(remoteControlModeKey))
            SetInputMode(3);

        if (WasKeyPressed(resetCalibrationKey) || WasKeyPressed(resetCalibrationAltKey))
            ResetCalibration();

        if (WasKeyPressed(newGameKey))
            OnNewGameClicked();

        if (WasKeyPressed(suggestKey))
            unityBoard.RequestSuggestion();

        if (WasKeyPressed(virtualTouchKey))
            HandleTouchDown();

        if (!IsCalibrated)
        {
            UpdateStatusText();
            return;
        }

        currentUV = StylusPositionToBoardUV(stylusTip.position);
        currentUV.x = Mathf.Clamp01(currentUV.x);
        currentUV.y = Mathf.Clamp01(currentUV.y);
        currentCell = unityBoard.UVToCell(currentUV);
        unityBoard.ShowPreviewByCell(currentCell.y, currentCell.x, true);
        EnsureAssistTarget();
        UpdateRemoteControlMode();
        UpdateStatusText();

        DrawCalibrationFrame();
    }

    private void LateUpdate()
    {
        if (inputMode != 3 || !lockRemoteStylusVisualRotation || stylusTip == null)
            return;

        stylusTip.rotation = Quaternion.Euler(remoteStylusEulerAngles);
    }

    public void HandleTouchDown()
    {
        if (stylusTip == null || unityBoard == null)
            return;

        if (unityBoard.gameStatus != "Playing")
        {
            OnNewGameClicked();
            return;
        }

        if (!CanAcceptTouch())
            return;

        if (!IsCalibrated)
        {
            CaptureNextCalibrationCorner();
            return;
        }

        if (inputMode == 3)
        {
            Debug.Log("[Gomoku] Button 1 ignored in Mode 3 Remote Control. The AI move is placed automatically after the device reaches the target.");
            return;
        }

        if (inputMode == 2)
        {
            PlaceAssistOrCurrentMove();
            return;
        }

        currentUV = StylusPositionToBoardUV(stylusTip.position);
        currentUV.x = Mathf.Clamp01(currentUV.x);
        currentUV.y = Mathf.Clamp01(currentUV.y);
        currentCell = unityBoard.UVToCell(currentUV);

        int col = currentCell.x;
        int row = currentCell.y;
        Debug.Log($"[PhantomVirtualTouch] Place move at row={row}, col={col}, uv={currentUV}");
        unityBoard.PlaceHumanStoneByCell(row, col);
    }

    public void ResetCalibration()
    {
        ResetCalibration(true);
    }

    public void ResetCalibration(bool clearSavedCalibration)
    {
        calibrationIndex = 0;
        loadedSavedCalibration = false;
        ClearAssistMove();
        for (int i = 0; i < hasCorner.Length; i++)
            hasCorner[i] = false;

        if (clearSavedCalibration)
        {
            PlayerPrefs.DeleteKey(calibrationPrefsKey);
            PlayerPrefs.DeleteKey(calibrationPrefsKey + ".valid");
            for (int i = 0; i < 4; i++)
            {
                string prefix = calibrationPrefsKey + "." + i;
                PlayerPrefs.DeleteKey(prefix + ".x");
                PlayerPrefs.DeleteKey(prefix + ".y");
                PlayerPrefs.DeleteKey(prefix + ".z");
            }

            PlayerPrefs.Save();
        }

        if (unityBoard != null)
            unityBoard.ShowPreviewByCell(0, 0, false);

        UpdateStatusText();
        Debug.Log("[Calibration] Touch four board corners in order: bottom-left, bottom-right, top-right, top-left.");
    }

    private void OnHapticButton1Click()
    {
        if (useHapticButton && hapticButtonIndex == 0)
            HandleTouchDown();
    }

    private void OnHapticButton2Click()
    {
        if (useHapticButton && hapticButtonIndex == 1)
            HandleTouchDown();
        else
            OnNewGameClicked();
    }

    private void OnNewGameClicked()
    {
        if (unityBoard == null)
            return;

        ClearAssistMove();
        waitingForOpponentAi = false;
        unityBoard.NewGame();
        if (inputMode == 2 || inputMode == 3)
            RequestAssistTarget();

        UpdateStatusText();
    }

    private void CaptureNextCalibrationCorner()
    {
        int index = Mathf.Clamp(calibrationIndex, 0, 3);
        corners[index] = stylusTip.position;
        hasCorner[index] = true;

        CreateOrMoveMarker(index);
        Debug.Log($"[Calibration] {(CalibrationCorner)index} saved at {corners[index]}.");

        calibrationIndex++;
        if (IsCalibrated)
        {
            calibrationIndex = 4;
            SaveCalibration();
            Debug.Log("[Calibration] Complete. Press the stylus button on a board intersection to place a stone.");
        }

        UpdateStatusText();
    }

    private void UpdateStatusText()
    {
        if (statusText == null)
            return;

        bool deviceConnected = hapticPlugin != null &&
                               hapticPlugin.isActiveAndEnabled &&
                               (hapticPlugin.DeviceHHD >= 0 || hapticPlugin.ModelType != "Not Connected");

        string next = IsCalibrated ? "DONE" : (calibrationIndex + 1).ToString();
        string game = unityBoard != null ? unityBoard.gameStatus : "Unknown";
        string mode = inputMode == 1 ? "1 Manual" : inputMode == 2 ? "2 AI Assist" : "3 Remote Control";
        string assist = waitingForOpponentAi
            ? "Waiting for AI move"
            : remoteControlActive
                ? $"Remote moving row={assistTargetCell.y}, col={assistTargetCell.x}"
                : assistMovePending
                    ? $"Guiding row={assistTargetCell.y}, col={assistTargetCell.x}"
                    : "--";
        statusText.text =
            "Phantom Touch: " + (deviceConnected ? "CONNECTED" : "NOT CONNECTED") + "\n" +
            "Gomoku AI: " + aiServerStatus + "\n" +
            "AI URL: " + aiServerUrl + "\n" +
            "Game: " + game + "\n" +
            "Mode: " + mode + "\n" +
            "Assist: " + assist + "\n" +
            "Calibration saved: " + (loadedSavedCalibration ? "LOADED" : PlayerPrefs.HasKey(calibrationPrefsKey + ".valid") ? "YES" : "--") + "\n" +
            "Calibration 1 bottom-left: " + (hasCorner[0] ? "OK" : "--") + "\n" +
            "Calibration 2 bottom-right: " + (hasCorner[1] ? "OK" : "--") + "\n" +
            "Calibration 3 top-right: " + (hasCorner[2] ? "OK" : "--") + "\n" +
            "Calibration 4 top-left: " + (hasCorner[3] ? "OK" : "--") + "\n" +
            "Next: " + next + "   Modes: 1/2/3   New: N/Button 2   Calib Reset: R";
    }

    private void SetInputMode(int mode)
    {
        inputMode = Mathf.Clamp(mode, 1, 3);
        ClearAssistMove();
        waitingForOpponentAi = false;
        if (inputMode == 2 || inputMode == 3)
            RequestAssistTarget();

        UpdateStatusText();
        Debug.Log(inputMode == 1 ? "[Gomoku] Mode 1 Manual." : inputMode == 2 ? "[Gomoku] Mode 2 AI Assist." : "[Gomoku] Mode 3 Remote Control.");
    }

    private void EnsureAssistTarget()
    {
        if ((inputMode != 2 && inputMode != 3) || assistMovePending || assistSuggestionRequesting || waitingForOpponentAi || remoteControlActive)
            return;

        RequestAssistTarget();
    }

    private void RequestAssistTarget()
    {
        if (unityBoard == null || unityBoard.api == null)
            return;

        if (unityBoard.gameStatus != "Playing" || waitingForOpponentAi)
            return;

        assistSuggestionRequesting = true;
        Debug.Log(inputMode == 3 ? "[Gomoku] Requesting remote-control top1 move." : "[Gomoku] Requesting AI assist top1 move.");
        unityBoard.RequestSuggestion();
    }

    private void OnAssistSuggestionReceived(GomokuApiClient.SuggestionResponse res)
    {
        assistSuggestionRequesting = false;

        if ((inputMode != 2 && inputMode != 3) || unityBoard == null || unityBoard.gameStatus != "Playing")
            return;

        assistTargetCell = new Vector2Int(res.col, res.row);
        assistTargetWorld = CellToWorldPosition(res.row, res.col);
        assistMovePending = true;

        if (inputMode == 3)
            StartRemoteControlMove();
        else
            EnableAssistSpring(assistTargetWorld, assistSpringMagnitude);

        Debug.Log(inputMode == 3 ? $"[Gomoku] Remote-control target row={res.row}, col={res.col}." : $"[Gomoku] AI assist target row={res.row}, col={res.col}.");
        UpdateStatusText();
    }

    private void OnApiError(string error)
    {
        ClearAssistMove();
        waitingForOpponentAi = false;
    }

    private void OnHumanMoveUpdated(GomokuApiClient.BoardResponse res)
    {
        if (waitingForOpponentAi && res.game_over)
        {
            waitingForOpponentAi = false;
            UpdateStatusText();
        }
    }

    private void OnOpponentAiMoveUpdated(GomokuApiClient.BoardResponse res)
    {
        if (!waitingForOpponentAi)
            return;

        waitingForOpponentAi = false;

        if ((inputMode == 2 || inputMode == 3) && unityBoard != null && unityBoard.gameStatus == "Playing")
            RequestAssistTarget();

        UpdateStatusText();
    }

    private void PlaceAssistOrCurrentMove()
    {
        if (stylusTip == null || unityBoard == null)
            return;

        int row;
        int col;

        if (assistMovePending && Vector3.Distance(stylusTip.position, assistTargetWorld) <= assistSnapDistance)
        {
            row = assistTargetCell.y;
            col = assistTargetCell.x;
            Debug.Log($"[Gomoku] AI assist target accepted at row={row}, col={col}.");
        }
        else
        {
            currentUV = StylusPositionToBoardUV(stylusTip.position);
            currentUV.x = Mathf.Clamp01(currentUV.x);
            currentUV.y = Mathf.Clamp01(currentUV.y);
            currentCell = unityBoard.UVToCell(currentUV);
            row = currentCell.y;
            col = currentCell.x;
            Debug.Log($"[Gomoku] AI assist overridden. Place current stylus move at row={row}, col={col}.");
        }

        ClearAssistMove();
        waitingForOpponentAi = true;
        unityBoard.PlaceHumanStoneByCell(row, col);

        Debug.Log($"[Gomoku] Mode 2 placed move at row={row}, col={col}.");
    }

    private Vector3 CellToWorldPosition(int row, int col)
    {
        float u = col / (float)(unityBoard.boardSize - 1);
        float v = row / (float)(unityBoard.boardSize - 1);
        return Bilinear(corners[0], corners[1], corners[2], corners[3], u, v);
    }

    private void StartRemoteControlMove()
    {
        if (hapticPlugin == null)
        {
            Debug.LogWarning("[Gomoku] Remote Control requested, but no HapticPlugin is assigned.");
            ClearAssistMove();
            return;
        }

        remoteControlActive = true;
        remoteControlStartedAt = Time.time;
        remoteStableTimer = 0f;
        remoteAnchorWorld = stylusTip != null ? stylusTip.position : assistTargetWorld;
        EnableAssistSpring(remoteAnchorWorld, remoteSpringMagnitude);
        Debug.Log("[Gomoku] Mode 3 Remote Control started. Do not hold the stylus while it moves.");
    }

    private void UpdateRemoteControlMode()
    {
        if (inputMode != 3 || !remoteControlActive || stylusTip == null || unityBoard == null)
            return;

        if (unityBoard.gameStatus != "Playing")
        {
            ClearAssistMove();
            return;
        }

        UpdateRemoteSpringAnchor();

        float stylusDistance = Vector3.Distance(stylusTip.position, assistTargetWorld);
        float anchorDistance = Vector3.Distance(remoteAnchorWorld, assistTargetWorld);
        bool targetReached = anchorDistance <= remoteAnchorArrivalDistance && stylusDistance <= remotePlaceDistance;

        if (targetReached)
            remoteStableTimer += Time.deltaTime;
        else
            remoteStableTimer = 0f;

        if (remoteStableTimer >= remoteStableSeconds)
        {
            PlaceRemoteControlMove();
            return;
        }

        if (Time.time - remoteControlStartedAt > remoteMaxMoveSeconds)
        {
            Debug.LogWarning($"[Gomoku] Remote Control did not reach target within {remoteMaxMoveSeconds:F1}s. Waiting for next suggestion request.");
            ClearAssistMove();
        }
    }

    private void UpdateRemoteSpringAnchor()
    {
        if (assistSpringAnchor == null || hapticPlugin == null)
            return;

        float distanceToTarget = Vector3.Distance(stylusTip.position, assistTargetWorld);
        Vector3 pullTarget = GetRemotePullTarget(distanceToTarget);
        float brake = remoteBrakeDistance > 0f ? Mathf.Clamp01(distanceToTarget / remoteBrakeDistance) : 1f;
        if (remoteDirectPull)
        {
            remoteAnchorWorld = pullTarget;
        }
        else
        {
            float step = remoteAnchorSpeed * Mathf.Lerp(remoteMinAnchorSpeedMultiplier, 1f, brake) * Time.deltaTime;
            remoteAnchorWorld = Vector3.MoveTowards(remoteAnchorWorld, pullTarget, step);
        }

        assistSpringAnchor.transform.position = remoteAnchorWorld;

        hapticPlugin.SpringGMag = remoteSpringMagnitude * Mathf.Lerp(remoteMinSpringMultiplier, 1f, brake);
        hapticPlugin.SpringAnchorObj = assistSpringAnchor;
        hapticPlugin.EnableSpring();
    }

    private Vector3 GetRemotePullTarget(float distanceToTarget)
    {
        if (stylusTip == null || remoteLeadDistance <= 0f || distanceToTarget <= remoteLeadStopDistance)
            return assistTargetWorld;

        Vector3 direction = assistTargetWorld - stylusTip.position;
        if (direction.sqrMagnitude < 0.000001f)
            return assistTargetWorld;

        return assistTargetWorld + direction.normalized * remoteLeadDistance;
    }

    private void PlaceRemoteControlMove()
    {
        if (!remoteControlActive || unityBoard == null)
            return;

        int row = assistTargetCell.y;
        int col = assistTargetCell.x;
        ClearAssistMove();
        waitingForOpponentAi = true;
        unityBoard.PlaceHumanStoneByCell(row, col);
        Debug.Log($"[Gomoku] Mode 3 Remote Control placed move at row={row}, col={col}.");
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
        hapticPlugin.EnableSpring();
    }

    private void ClearAssistMove()
    {
        assistMovePending = false;
        assistSuggestionRequesting = false;
        remoteControlActive = false;
        remoteStableTimer = 0f;
        remoteAnchorWorld = Vector3.zero;

        if (hapticPlugin != null)
            hapticPlugin.DisableSpring();
    }

    private bool CanAcceptTouch()
    {
        if (Time.time < inputReadyTime)
            return false;

        if (Time.time - lastTouchTime < touchDebounceSeconds)
            return false;

        lastTouchTime = Time.time;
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
            case KeyCode.S:
                return keyboard.sKey.wasPressedThisFrame;
            case KeyCode.N:
                return keyboard.nKey.wasPressedThisFrame;
            case KeyCode.Backspace:
                return keyboard.backspaceKey.wasPressedThisFrame;
            case KeyCode.Alpha1:
                return keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame;
            case KeyCode.Alpha2:
                return keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame;
            case KeyCode.Alpha3:
                return keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame;
            default:
                return false;
        }
#else
        return Input.GetKeyDown(key);
#endif
    }

    private bool TryLoadCalibration()
    {
        if (!PlayerPrefs.HasKey(calibrationPrefsKey + ".valid"))
        {
            if (TryLoadLegacyCalibration())
            {
                SaveCalibration();
                return true;
            }

            return false;
        }

        for (int i = 0; i < 4; i++)
        {
            string prefix = calibrationPrefsKey + "." + i;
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

        calibrationIndex = 4;
        loadedSavedCalibration = true;
        Debug.Log("[Calibration] Loaded saved calibration.");
        return true;
    }

    private void SaveCalibration()
    {
        if (!IsCalibrated)
            return;

        for (int i = 0; i < 4; i++)
        {
            string prefix = calibrationPrefsKey + "." + i;
            PlayerPrefs.SetFloat(prefix + ".x", corners[i].x);
            PlayerPrefs.SetFloat(prefix + ".y", corners[i].y);
            PlayerPrefs.SetFloat(prefix + ".z", corners[i].z);
        }

        PlayerPrefs.SetInt(calibrationPrefsKey + ".valid", 1);
        PlayerPrefs.Save();
        loadedSavedCalibration = true;
        Debug.Log("[Calibration] Saved calibration.");
    }

    private bool TryLoadLegacyCalibration()
    {
        if (!PlayerPrefs.HasKey(calibrationPrefsKey))
            return false;

        string value = PlayerPrefs.GetString(calibrationPrefsKey, string.Empty);
        string[] parts = value.Split(',');
        if (parts.Length != 12)
            return false;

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

        calibrationIndex = 4;
        loadedSavedCalibration = true;
        Debug.Log("[Calibration] Loaded legacy saved calibration.");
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
        string url = NormalizeAiServerUrl(aiServerUrl);
        aiServerUrl = url;

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 3;
            yield return request.SendWebRequest();

            aiServerConnected = request.result == UnityWebRequest.Result.Success ||
                                request.responseCode > 0;
            aiServerStatus = aiServerConnected ? "CONNECTED" : "NOT CONNECTED (" + request.error + ")";
        }
    }

    private string NormalizeAiServerUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            url = "http://163.180.160.225:5000";

        url = url.Trim().TrimEnd('/');

        if (url.StartsWith("http://localhost", System.StringComparison.OrdinalIgnoreCase))
            url = "http://127.0.0.1" + url.Substring("http://localhost".Length);

        if (url.StartsWith("http://127.0.0.1", System.StringComparison.OrdinalIgnoreCase))
            url = "http://163.180.160.225" + url.Substring("http://127.0.0.1".Length);

        return url;
    }

    private void DisableLegacyStandaloneInputModules()
    {
        StandaloneInputModule[] modules = FindObjectsByType<StandaloneInputModule>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (StandaloneInputModule module in modules)
        {
            if (module != null && module.enabled)
            {
                module.enabled = false;
                Debug.Log("[Gomoku] Disabled StandaloneInputModule because this project uses the Input System package.");
            }
        }
    }

    private Vector2 StylusPositionToBoardUV(Vector3 stylusPosition)
    {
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

    private void DrawCalibrationFrame()
    {
        Debug.DrawLine(corners[0], corners[1], Color.green);
        Debug.DrawLine(corners[1], corners[2], Color.green);
        Debug.DrawLine(corners[2], corners[3], Color.green);
        Debug.DrawLine(corners[3], corners[0], Color.green);
    }

    private void OnGUI()
    {
        if (!showDebugUI)
            return;

        GUIStyle style = new GUIStyle(GUI.skin.label);
        style.fontSize = 22;
        style.normal.textColor = Color.white;

        string nextCorner = IsCalibrated ? "DONE" : ((CalibrationCorner)calibrationIndex).ToString();
        string text =
            "[Phantom Virtual Touch Gomoku]\n" +
            $"Stylus: {(stylusTip != null ? "YES" : "NO")}\n" +
            $"Board: {(unityBoard != null ? "YES" : "NO")}\n" +
            $"Next calibration corner: {nextCorner}\n" +
            $"Calibrated: {(IsCalibrated ? "YES" : "NO")}\n";

        if (IsCalibrated)
        {
            text += $"UV: {currentUV}\n";
            text += $"Cell: col={currentCell.x}, row={currentCell.y}\n";
            text += "Modes: 1 manual, 2 assist, 3 remote control. Button 2/N starts a new game. R recalibrates.\n";
        }
        else
        {
            text += "Touch corners: bottom-left, bottom-right, top-right, top-left.\n";
        }

        GUI.Label(new Rect(30, 30, 760, 260), text, style);
    }
}
