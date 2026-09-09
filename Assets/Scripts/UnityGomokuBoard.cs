using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public class UnityGomokuBoard : MonoBehaviour
{
    private const int FixedBoardSize = GomokuApiClient.FixedBoardSize;

    [Header("API")]
    public GomokuApiClient api;
    public bool useApi = false;

    [Header("Board")]
    public RectTransform boardRect;
    public RectTransform stonesParent;
    public RectTransform previewStone;
    public GameObject resultPopup;
    public Text resultPopupText;
    public GomokuGridDrawer gridDrawer;

    [Header("Prefabs")]
    public GameObject blackStonePrefab;
    public GameObject whiteStonePrefab;
    public GameObject aiSuggestionPrefab;

    [Header("Settings")]
    public int boardSize = FixedBoardSize;
    public bool localAiMove = false;
    public bool resetOnStart = true;
    public bool showApiSuggestionMarker = true;
    public bool showOpponentLastMoveMarker = true;
    public float opponentLastMoveMarkerSize = 18f;
    public Color opponentLastMoveMarkerOuterColor = new Color(0.02f, 0.02f, 0.02f, 0.95f);
    public Color opponentLastMoveMarkerInnerColor = new Color(1f, 0.22f, 0.08f, 0.95f);
    public string gameStatus = "Playing";
    [HideInInspector] public string gameEndReason = "";
    public UndoRecord LastUndoRecord { get; private set; }

    private GameObject suggestionMarker;
    private GameObject opponentLastMoveMarker;
    private int[] renderedBoardSnapshot;
    private int[] localBoard;
    private int localCurrentPlayer = 1;
    private bool localGameOver;
    private bool forceTestBoardActive;
    private bool externalGameEndActive;

    public bool IsForceTestBoardActive => forceTestBoardActive;
    private int localLastMove = -1;
    private readonly List<int> localMoveHistory = new List<int>();

    public class UndoRecord
    {
        public int removed_index;
        public int removed_row;
        public int removed_col;
        public int removed_player;
        public int removed_ply_no;
        public int remaining_stones;
        public int move_history_count_before;
        public int move_history_count_after;
        public int revision_before;
        public int revision_after;
        public int winner_before;
        public int winner_after;
        public bool game_over_before;
        public bool game_over_after;
        public string end_reason_before;
        public string end_reason_after;
        public string board_hash_before;
        public string board_hash_after;
        public int current_player_after;
        public bool is_human_turn_after;
        public bool use_api;
    }

    void Start()
    {
        ResolveGridDrawer();
        ApplyBoardSize(FixedBoardSize);

        if (api != null)
        {
            api.OnBoardUpdated += RenderBoard;
            api.OnSuggestionReceived += RenderSuggestion;
            api.boardSize = FixedBoardSize;
        }

        if (useApi && api != null)
        {
            NewGame();
            return;
        }

        if (resetOnStart)
        {
            NewLocalGame();
        }
        else
        {
            EnsureLocalBoard();
            RenderLocalBoard();
        }
    }

    public void PlaceHumanStoneByCell(int row, int col)
    {
        if (externalGameEndActive)
            return;

        if (useApi && api != null)
        {
            api.HumanMove(row, col);
            return;
        }

        PlaceLocalStone(row, col);
    }

    public void RequestSuggestion(bool controlledScenario = false, string deterministicSeed = null)
    {
        if (externalGameEndActive)
            return;

        if (useApi && api != null)
        {
            api.RequestSuggestion(controlledScenario, deterministicSeed);
        }
    }

    public void RequestMoveEvaluation(
        int row,
        int col,
        System.Action<GomokuApiClient.SuggestionResponse> onSuccess,
        float suggestionWinRate = -1f,
        bool requestText = false,
        int recommendationRow = -1,
        int recommendationCol = -1)
    {
        if (externalGameEndActive)
            return;

        if (useApi && api != null)
            api.RequestMoveEvaluation(
                row,
                col,
                onSuccess,
                suggestionWinRate,
                requestText,
                recommendationRow,
                recommendationCol);
    }

    public void RequestControlledExplanation(
        int candidateRow,
        int candidateCol,
        int recommendationRow,
        int recommendationCol,
        float recommendationWinRate,
        float candidateWinRate,
        System.Action<GomokuApiClient.SuggestionResponse> onSuccess,
        System.Action<string> onFailure)
    {
        if (externalGameEndActive)
            return;

        if (useApi && api != null)
        {
            api.RequestControlledExplanation(
                candidateRow,
                candidateCol,
                recommendationRow,
                recommendationCol,
                recommendationWinRate,
                candidateWinRate,
                onSuccess,
                onFailure);
        }
    }

    public bool IsHumanTurn
    {
        get
        {
            if (externalGameEndActive)
                return false;

            if (useApi && api != null)
                return api.IsHumanTurn();

            return true;
        }
    }

    public bool IsCellOccupied(int row, int col)
    {
        if (!IsCellInBounds(row, col))
            return false;

        if (useApi && api != null && api.apiMode == GomokuApiClient.ApiMode.RapfiStateless)
            return api.IsCellOccupied(row, col);

        int index = row * boardSize + col;
        if (useApi)
            return renderedBoardSnapshot != null &&
                   index >= 0 &&
                   index < renderedBoardSnapshot.Length &&
                   renderedBoardSnapshot[index] != 0;

        EnsureLocalBoard();
        return localBoard[index] != 0;
    }

    public bool TryLoadControlledPosition(int[] board, int[] moveHistory, int lastMove, out string error)
    {
        error = string.Empty;
        int cellCount = FixedBoardSize * FixedBoardSize;
        if (board == null || board.Length != cellCount)
        {
            error = $"Controlled position must contain exactly {cellCount} cells.";
            return false;
        }

        forceTestBoardActive = false;
        externalGameEndActive = false;
        gameStatus = "Playing";
        gameEndReason = string.Empty;
        LastUndoRecord = null;
        ClearSuggestionMarker();
        ClearOpponentLastMoveMarker();
        SetResultPopup(false, string.Empty);
        if (previewStone != null)
            previewStone.gameObject.SetActive(false);

        if (useApi && api != null)
            return api.TryLoadControlledPosition(board, moveHistory, lastMove, out error);

        EnsureLocalBoard();
        System.Array.Copy(board, localBoard, cellCount);
        localMoveHistory.Clear();
        if (moveHistory != null)
            localMoveHistory.AddRange(moveHistory);
        localLastMove = lastMove;
        localCurrentPlayer = 1;
        localGameOver = false;
        RenderLocalBoard();
        return true;
    }

    public int[] GetBoardCopyForAnalysis()
    {
        if (useApi && api != null && api.apiMode == GomokuApiClient.ApiMode.RapfiStateless)
            return api.GetBoardCopyForAnalysis();

        EnsureLocalBoard();
        int[] copy = new int[localBoard.Length];
        System.Array.Copy(localBoard, copy, localBoard.Length);
        return copy;
    }

    public bool TryApplyControlledTurn(
        int humanRow,
        int humanCol,
        int opponentRow,
        int opponentCol,
        out string error,
        bool allowOpponentWin = false)
    {
        error = string.Empty;
        if (useApi && api != null)
            return api.TryApplyControlledTurn(
                humanRow,
                humanCol,
                opponentRow,
                opponentCol,
                out error,
                allowOpponentWin);

        EnsureLocalBoard();
        if (localCurrentPlayer != 1 || localGameOver)
        {
            error = "Local controlled turn is not on the human turn.";
            return false;
        }
        if (!IsCellInBounds(humanRow, humanCol) || !IsCellInBounds(opponentRow, opponentCol))
        {
            error = "Controlled human move or opponent reply is out of bounds.";
            return false;
        }

        int humanIndex = humanRow * boardSize + humanCol;
        int opponentIndex = opponentRow * boardSize + opponentCol;
        if (humanIndex == opponentIndex || localBoard[humanIndex] != 0 || localBoard[opponentIndex] != 0)
        {
            error = "Controlled human move or opponent reply is occupied/duplicated.";
            return false;
        }

        localBoard[humanIndex] = 1;
        if (HasFiveInRow(humanRow, humanCol, 1))
        {
            localBoard[humanIndex] = 0;
            error = "Controlled human move would end the game before the required conflict sequence is complete.";
            return false;
        }
        localBoard[opponentIndex] = 2;
        bool opponentWins = HasFiveInRow(opponentRow, opponentCol, 2);
        if (opponentWins && !allowOpponentWin)
        {
            localBoard[humanIndex] = 0;
            localBoard[opponentIndex] = 0;
            error = "Controlled opponent reply would end the game before the required conflict sequence is complete.";
            return false;
        }

        localMoveHistory.Add(humanIndex);
        localMoveHistory.Add(opponentIndex);
        localLastMove = opponentIndex;
        localCurrentPlayer = opponentWins ? 2 : 1;
        localGameOver = opponentWins;
        gameStatus = opponentWins ? "AI wins" : "Playing";
        gameEndReason = opponentWins ? "five_in_row" : string.Empty;
        RenderLocalBoard();
        if (opponentWins)
            SetResultPopup(true, "AI Win!");
        return true;
    }

    public bool TryUndoLastMove()
    {
        if (externalGameEndActive)
            return false;

        LastUndoRecord = null;
        ClearSuggestionMarker();

        if (useApi && api != null)
        {
            bool undone = api.TryUndoLastMove();
            if (undone)
            {
                gameStatus = "Playing";
                gameEndReason = "";
                SetResultPopup(false, "");
                LastUndoRecord = FromApiUndoRecord(api.LastUndoRecord);
            }

            return undone;
        }

        return TryUndoLocalLastMove();
    }

    public void NewGame()
    {
        externalGameEndActive = false;
        gameStatus = "Playing";
        gameEndReason = "";
        LastUndoRecord = null;
        localLastMove = -1;
        ClearOpponentLastMoveMarker();
        SetResultPopup(false, "");
        if (previewStone != null)
            previewStone.gameObject.SetActive(false);

        if (useApi && api != null)
        {
            api.boardSize = FixedBoardSize;
            api.NewGame();
            return;
        }

        NewLocalGame();
    }

    public void EndGameAsTimeout(string popupMessage = "Time Out")
    {
        externalGameEndActive = true;
        localGameOver = true;
        gameStatus = "Timeout";
        gameEndReason = "timeout";
        ClearSuggestionMarker();

        if (previewStone != null)
            previewStone.gameObject.SetActive(false);

        SetResultPopup(true, string.IsNullOrWhiteSpace(popupMessage) ? "Time Out" : popupMessage);
        Debug.Log("[Gomoku] Game ended by the Exp1 time limit. Result category: timeout.");
    }

    /// <summary>
    /// Ends a controlled Exp2 board segment with its configured experimental
    /// outcome. Controlled records can end before the rendered stones form a
    /// natural five, so this uses the same result popup as a normal game while
    /// leaving the injected API position untouched for logging/replay.
    /// </summary>
    public void EndGameAsControlledScenarioResult(bool humanWon, int finalHumanRow, int finalHumanCol)
    {
        int[] visualBoard = GetBoardCopyForAnalysis();
        int highlightedMove = -1;
        if (visualBoard != null && IsCellInBounds(finalHumanRow, finalHumanCol))
        {
            highlightedMove = finalHumanRow * boardSize + finalHumanCol;
            if (highlightedMove >= 0 && highlightedMove < visualBoard.Length && visualBoard[highlightedMove] == 0)
                visualBoard[highlightedMove] = 1;
            ShowControlledReplayFrame(visualBoard, highlightedMove);
        }

        externalGameEndActive = true;
        localGameOver = true;
        gameStatus = humanWon ? "Human wins" : "AI wins";
        gameEndReason = "controlled_scenario_result";
        ClearSuggestionMarker();
        if (previewStone != null)
            previewStone.gameObject.SetActive(false);
        SetResultPopup(true, humanWon ? "You Win!" : "AI Win!");
        Debug.Log($"[Gomoku][ControlledScenario] {gameStatus}. Result popup displayed.");
    }

    public void NewLocalGame()
    {
        externalGameEndActive = false;
        EnsureLocalBoard();
        System.Array.Clear(localBoard, 0, localBoard.Length);
        localCurrentPlayer = 1;
        localGameOver = false;
        localLastMove = -1;
        localMoveHistory.Clear();
        gameStatus = "Playing";
        gameEndReason = "";
        LastUndoRecord = null;
        ClearOpponentLastMoveMarker();
        SetResultPopup(false, "");
        RenderLocalBoard();
    }

    /// <summary>
    /// Shows an isolated, empty board for the developer force test. API board
    /// callbacks are ignored until EndForceTestBoard is called.
    /// </summary>
    public void BeginForceTestBoard()
    {
        forceTestBoardActive = true;
        ClearSuggestionMarker();
        NewLocalGame();
    }

    /// <summary>
    /// Places exactly one local human stone without sending an API request or
    /// advancing to an AI turn.
    /// </summary>
    public bool PlaceForceTestStone(int row, int col)
    {
        if (!forceTestBoardActive || !IsCellInBounds(row, col))
            return false;

        EnsureLocalBoard();
        int index = row * boardSize + col;
        if (localBoard[index] != 0)
            return false;

        localBoard[index] = 1;
        localLastMove = index;
        localMoveHistory.Clear();
        localMoveHistory.Add(index);
        RenderLocalBoard();
        return true;
    }

    public void EndForceTestBoard(bool startNormalNewGame)
    {
        forceTestBoardActive = false;
        if (startNormalNewGame)
            NewGame();
    }

    private void RenderBoard(GomokuApiClient.BoardResponse res)
    {
        if (forceTestBoardActive || externalGameEndActive)
            return;

        if (res.board == null)
            return;

        ApplyBoardSize(FixedBoardSize);
        StoreRenderedBoardSnapshot(res.board);
        ClearStones();

        gameStatus = FormatGameStatus(res.game_over, res.winner);
        gameEndReason = res.game_over ? (string.IsNullOrWhiteSpace(res.end_reason) ? (res.winner == 0 ? "draw" : "five_in_row") : res.end_reason) : "";

        int cellCount = Mathf.Min(res.board.Length, boardSize * boardSize);
        for (int i = 0; i < cellCount; i++)
        {
            int value = res.board[i];

            if (value == 0)
                continue;

            int row = i / boardSize;
            int col = i % boardSize;

            GameObject prefab = value == 1 ? blackStonePrefab : whiteStonePrefab;
            if (prefab == null || stonesParent == null)
                continue;

            GameObject stone = Instantiate(prefab, stonesParent);

            RectTransform rt = stone.GetComponent<RectTransform>();
            rt.anchoredPosition = CellToAnchoredPosition(row, col);
        }

        if (res.game_over)
        {
            Debug.Log($"Game Over. {gameStatus}");
            SetResultPopup(true, gameStatus == "Human wins" ? "You Win!" : gameStatus == "AI wins" ? "AI Win!" : "Draw");
        }
        else
        {
            SetResultPopup(false, "");
        }

        UpdateOpponentLastMoveMarker(res);
    }

    private void RenderSuggestion(GomokuApiClient.SuggestionResponse res)
    {
        if (forceTestBoardActive || externalGameEndActive)
            return;

        if (!showApiSuggestionMarker || aiSuggestionPrefab == null || stonesParent == null)
        {
            ClearSuggestionMarker();
            return;
        }

        ShowSuggestionByCell(res.row, res.col);

        Debug.Log($"AI suggestion: row={res.row}, col={res.col}, win_rate={res.win_rate}");
    }

    public void ShowSuggestionByCell(int row, int col)
    {
        if (aiSuggestionPrefab == null || stonesParent == null)
            return;

        ClearSuggestionMarker();
        suggestionMarker = Instantiate(aiSuggestionPrefab, stonesParent);
        RectTransform rt = suggestionMarker.GetComponent<RectTransform>();
        rt.anchoredPosition = CellToAnchoredPosition(row, col);
    }

    public void ClearSuggestionMarker()
    {
        if (suggestionMarker != null)
            Destroy(suggestionMarker);

        suggestionMarker = null;
    }

    public void ClearOpponentLastMoveMarker()
    {
        if (opponentLastMoveMarker != null)
            Destroy(opponentLastMoveMarker);

        opponentLastMoveMarker = null;
    }

    /// <summary>
    /// Renders a visual-only prefix of a controlled game record. The real API/local
    /// board is left untouched, so replay frames cannot create moves or server traffic.
    /// </summary>
    public bool ShowControlledReplayFrame(int[] replayBoard, int highlightedLastMove)
    {
        int cellCount = boardSize * boardSize;
        if (replayBoard == null || replayBoard.Length != cellCount)
            return false;

        ApplyBoardSize(FixedBoardSize);
        ClearSuggestionMarker();
        ClearStones();

        for (int index = 0; index < replayBoard.Length; index++)
        {
            int player = replayBoard[index];
            if (player != 1 && player != 2)
                continue;

            GameObject prefab = player == 1 ? blackStonePrefab : whiteStonePrefab;
            if (prefab == null || stonesParent == null)
                continue;

            GameObject stone = Instantiate(prefab, stonesParent);
            RectTransform rect = stone.GetComponent<RectTransform>();
            rect.anchoredPosition = CellToAnchoredPosition(index / boardSize, index % boardSize);
        }

        if (highlightedLastMove >= 0 && highlightedLastMove < cellCount &&
            replayBoard[highlightedLastMove] != 0)
        {
            CreateOrUpdateOpponentLastMoveMarker(
                highlightedLastMove / boardSize,
                highlightedLastMove % boardSize);
        }

        return true;
    }

    private void ApplyBoardSize(int size)
    {
        size = FixedBoardSize;
        bool changed = boardSize != size;
        boardSize = size;

        if (api != null)
            api.boardSize = size;

        ResolveGridDrawer();
        if (gridDrawer != null && (changed || gridDrawer.boardSize != size))
        {
            gridDrawer.boardSize = size;
            gridDrawer.DrawGrid();
        }
    }

    private void ResolveGridDrawer()
    {
        if (gridDrawer != null)
            return;

        gridDrawer = FindFirstObjectByType<GomokuGridDrawer>();
    }

    private bool IsCellInBounds(int row, int col)
    {
        return row >= 0 && row < boardSize && col >= 0 && col < boardSize;
    }

    private void StoreRenderedBoardSnapshot(int[] board)
    {
        if (board == null)
        {
            renderedBoardSnapshot = null;
            return;
        }

        int cellCount = boardSize * boardSize;
        if (renderedBoardSnapshot == null || renderedBoardSnapshot.Length != cellCount)
            renderedBoardSnapshot = new int[cellCount];

        System.Array.Clear(renderedBoardSnapshot, 0, renderedBoardSnapshot.Length);
        int copyCount = Mathf.Min(board.Length, renderedBoardSnapshot.Length);
        System.Array.Copy(board, renderedBoardSnapshot, copyCount);
    }

    public Vector2 CellToAnchoredPosition(int row, int col)
    {
        float width = boardRect.rect.width;
        float height = boardRect.rect.height;

        float x = Mathf.Lerp(-width / 2f, width / 2f, col / (float)(boardSize - 1));
        float y = Mathf.Lerp(-height / 2f, height / 2f, row / (float)(boardSize - 1));

        return new Vector2(x, y);
    }

    public Vector2Int UVToCell(Vector2 uv)
    {
        int col = Mathf.RoundToInt(uv.x * (boardSize - 1));
        int row = Mathf.RoundToInt(uv.y * (boardSize - 1));

        row = Mathf.Clamp(row, 0, boardSize - 1);
        col = Mathf.Clamp(col, 0, boardSize - 1);

        return new Vector2Int(col, row);
    }

    public bool TryScreenPointToCell(Vector2 screenPosition, Camera eventCamera, out Vector2Int cell, out Vector2 uv)
    {
        cell = Vector2Int.zero;
        uv = Vector2.zero;

        if (boardRect == null)
            return false;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(boardRect, screenPosition, eventCamera, out Vector2 localPoint))
            return false;

        Rect rect = boardRect.rect;
        if (rect.width <= 0f || rect.height <= 0f)
            return false;

        uv = new Vector2(
            (localPoint.x - rect.xMin) / rect.width,
            (localPoint.y - rect.yMin) / rect.height);

        if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f)
            return false;

        uv.x = Mathf.Clamp01(uv.x);
        uv.y = Mathf.Clamp01(uv.y);
        cell = UVToCell(uv);
        return true;
    }

    public void ShowPreviewByCell(int row, int col, bool valid)
    {
        if (previewStone == null)
            return;

        previewStone.gameObject.SetActive(valid);
        if (!valid)
            return;

        previewStone.anchoredPosition = CellToAnchoredPosition(row, col);
        previewStone.SetAsLastSibling();
    }

    private void EnsureLocalBoard()
    {
        int cellCount = boardSize * boardSize;
        if (localBoard == null || localBoard.Length != cellCount)
            localBoard = new int[cellCount];
    }

    private void PlaceLocalStone(int row, int col)
    {
        EnsureLocalBoard();

        if (localGameOver)
        {
            Debug.Log("[Gomoku] Game is over. Reset the scene or call NewLocalGame().");
            return;
        }

        if (row < 0 || row >= boardSize || col < 0 || col >= boardSize)
            return;

        int index = row * boardSize + col;
        if (localBoard[index] != 0)
        {
            Debug.Log($"[Gomoku] Cell already occupied: row={row}, col={col}");
            return;
        }

        localBoard[index] = localCurrentPlayer;
        localLastMove = index;
        localMoveHistory.Add(index);
        RenderLocalBoard();

        if (HasFiveInRow(row, col, localCurrentPlayer))
        {
            localGameOver = true;
            gameStatus = localCurrentPlayer == 1 ? "Human wins" : "AI wins";
            gameEndReason = "five_in_row";
            SetResultPopup(true, localCurrentPlayer == 1 ? "You Win!" : "AI Win!");
            Debug.Log($"[Gomoku] {gameStatus}.");
            return;
        }

        if (IsLocalBoardFull())
        {
            localGameOver = true;
            gameStatus = "Draw";
            gameEndReason = "draw";
            SetResultPopup(true, "Draw");
            Debug.Log("[Gomoku] Draw.");
            return;
        }

        if (!IsLocalWinStillPossibleForAnyPlayer())
        {
            localGameOver = true;
            gameStatus = "Draw";
            gameEndReason = "no_possible_five";
            SetResultPopup(true, "Draw");
            Debug.Log("[Gomoku] Draw. No possible five-in-a-row remains.");
            return;
        }

        localCurrentPlayer = localCurrentPlayer == 1 ? 2 : 1;
    }

    private bool TryUndoLocalLastMove()
    {
        LastUndoRecord = null;
        EnsureLocalBoard();
        if (localMoveHistory.Count == 0)
            return false;

        string boardHashBefore = ComputeLocalBoardHash();
        int moveHistoryCountBefore = localMoveHistory.Count;
        bool gameOverBefore = localGameOver;
        int winnerBefore = gameStatus == "Human wins" ? 1 : gameStatus == "AI wins" ? 2 : 0;
        string endReasonBefore = gameEndReason;
        int lastIndex = localMoveHistory[localMoveHistory.Count - 1];
        localMoveHistory.RemoveAt(localMoveHistory.Count - 1);

        int undonePlayer = 1;
        if (lastIndex >= 0 && lastIndex < localBoard.Length)
        {
            undonePlayer = localBoard[lastIndex] != 0 ? localBoard[lastIndex] : 1;
            localBoard[lastIndex] = 0;
        }

        localCurrentPlayer = undonePlayer;
        localGameOver = false;
        localLastMove = localMoveHistory.Count > 0 ? localMoveHistory[localMoveHistory.Count - 1] : -1;
        gameStatus = "Playing";
        gameEndReason = "";
        SetResultPopup(false, "");
        RenderLocalBoard();
        LastUndoRecord = new UndoRecord
        {
            removed_index = lastIndex,
            removed_row = lastIndex >= 0 ? lastIndex / boardSize : -1,
            removed_col = lastIndex >= 0 ? lastIndex % boardSize : -1,
            removed_player = undonePlayer,
            removed_ply_no = moveHistoryCountBefore,
            remaining_stones = CountOccupiedLocalCells(),
            move_history_count_before = moveHistoryCountBefore,
            move_history_count_after = localMoveHistory.Count,
            revision_before = -1,
            revision_after = -1,
            winner_before = winnerBefore,
            winner_after = 0,
            game_over_before = gameOverBefore,
            game_over_after = localGameOver,
            end_reason_before = endReasonBefore,
            end_reason_after = gameEndReason,
            board_hash_before = boardHashBefore,
            board_hash_after = ComputeLocalBoardHash(),
            current_player_after = localCurrentPlayer,
            is_human_turn_after = localCurrentPlayer == 1,
            use_api = false
        };
        return true;
    }

    private void RenderLocalBoard()
    {
        ClearStones();

        if (localBoard == null)
            return;

        StoreRenderedBoardSnapshot(localBoard);

        for (int i = 0; i < localBoard.Length; i++)
        {
            int value = localBoard[i];
            if (value == 0)
                continue;

            int row = i / boardSize;
            int col = i % boardSize;
            GameObject prefab = value == 1 ? blackStonePrefab : whiteStonePrefab;

            if (prefab == null || stonesParent == null)
                continue;

            GameObject stone = Instantiate(prefab, stonesParent);
            RectTransform rt = stone.GetComponent<RectTransform>();
            rt.anchoredPosition = CellToAnchoredPosition(row, col);
        }

        UpdateLocalOpponentLastMoveMarker();
    }

    private void UpdateOpponentLastMoveMarker(GomokuApiClient.BoardResponse res)
    {
        ClearOpponentLastMoveMarker();

        if (!showOpponentLastMoveMarker || res == null || res.board == null || res.last_move < 0)
            return;

        int cellCount = Mathf.Min(res.board.Length, boardSize * boardSize);
        if (res.last_move >= cellCount)
            return;

        int opponentPlayer = api != null ? api.aiPlayer : 2;
        if (res.board[res.last_move] != opponentPlayer)
            return;

        int row = res.last_move / boardSize;
        int col = res.last_move % boardSize;
        CreateOrUpdateOpponentLastMoveMarker(row, col);
    }

    private void UpdateLocalOpponentLastMoveMarker()
    {
        ClearOpponentLastMoveMarker();

        if (!showOpponentLastMoveMarker || localBoard == null || localLastMove < 0 || localLastMove >= localBoard.Length)
            return;

        if (localBoard[localLastMove] != 2)
            return;

        int row = localLastMove / boardSize;
        int col = localLastMove % boardSize;
        CreateOrUpdateOpponentLastMoveMarker(row, col);
    }

    private void CreateOrUpdateOpponentLastMoveMarker(int row, int col)
    {
        if (stonesParent == null)
            return;

        if (opponentLastMoveMarker == null)
        {
            opponentLastMoveMarker = new GameObject("OpponentLastMoveMarker", typeof(RectTransform), typeof(CanvasRenderer), typeof(CircleGraphic));
            opponentLastMoveMarker.transform.SetParent(stonesParent, false);

            GameObject dotObject = new GameObject("Dot", typeof(RectTransform), typeof(CanvasRenderer), typeof(CircleGraphic));
            dotObject.transform.SetParent(opponentLastMoveMarker.transform, false);
        }

        float outerSize = Mathf.Max(8f, opponentLastMoveMarkerSize);
        RectTransform outerRect = opponentLastMoveMarker.GetComponent<RectTransform>();
        outerRect.anchorMin = new Vector2(0.5f, 0.5f);
        outerRect.anchorMax = new Vector2(0.5f, 0.5f);
        outerRect.pivot = new Vector2(0.5f, 0.5f);
        outerRect.sizeDelta = new Vector2(outerSize, outerSize);
        outerRect.anchoredPosition = CellToAnchoredPosition(row, col);

        CircleGraphic outerGraphic = opponentLastMoveMarker.GetComponent<CircleGraphic>();
        outerGraphic.raycastTarget = false;
        outerGraphic.color = opponentLastMoveMarkerOuterColor;

        Transform dot = opponentLastMoveMarker.transform.Find("Dot");
        if (dot != null)
        {
            RectTransform dotRect = dot.GetComponent<RectTransform>();
            dotRect.anchorMin = new Vector2(0.5f, 0.5f);
            dotRect.anchorMax = new Vector2(0.5f, 0.5f);
            dotRect.pivot = new Vector2(0.5f, 0.5f);
            dotRect.anchoredPosition = Vector2.zero;
            float innerSize = outerSize * 0.58f;
            dotRect.sizeDelta = new Vector2(innerSize, innerSize);

            CircleGraphic dotGraphic = dot.GetComponent<CircleGraphic>();
            dotGraphic.raycastTarget = false;
            dotGraphic.color = opponentLastMoveMarkerInnerColor;
        }

        opponentLastMoveMarker.transform.SetAsLastSibling();
        opponentLastMoveMarker.SetActive(true);
    }

    private bool HasFiveInRow(int row, int col, int player)
    {
        return CountLine(row, col, 1, 0, player) >= 5 ||
               CountLine(row, col, 0, 1, player) >= 5 ||
               CountLine(row, col, 1, 1, player) >= 5 ||
               CountLine(row, col, 1, -1, player) >= 5;
    }

    private int CountLine(int row, int col, int dRow, int dCol, int player)
    {
        return 1 +
               CountDirection(row, col, dRow, dCol, player) +
               CountDirection(row, col, -dRow, -dCol, player);
    }

    private int CountDirection(int row, int col, int dRow, int dCol, int player)
    {
        int count = 0;
        int r = row + dRow;
        int c = col + dCol;

        while (r >= 0 && r < boardSize && c >= 0 && c < boardSize)
        {
            if (localBoard[r * boardSize + c] != player)
                break;

            count++;
            r += dRow;
            c += dCol;
        }

        return count;
    }

    private bool IsLocalBoardFull()
    {
        for (int i = 0; i < localBoard.Length; i++)
        {
            if (localBoard[i] == 0)
                return false;
        }

        return true;
    }

    private int CountOccupiedLocalCells()
    {
        int count = 0;
        if (localBoard == null)
            return count;

        for (int i = 0; i < localBoard.Length; i++)
        {
            if (localBoard[i] != 0)
                count++;
        }

        return count;
    }

    private string ComputeLocalBoardHash()
    {
        EnsureLocalBoard();
        unchecked
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < localBoard.Length; i++)
            {
                hash ^= (byte)(localBoard[i] & 0xff);
                hash *= 1099511628211UL;
            }

            hash ^= (uint)localMoveHistory.Count;
            hash *= 1099511628211UL;
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }
    }

    private UndoRecord FromApiUndoRecord(GomokuApiClient.UndoRecord apiRecord)
    {
        if (apiRecord == null)
            return null;

        return new UndoRecord
        {
            removed_index = apiRecord.removed_index,
            removed_row = apiRecord.removed_row,
            removed_col = apiRecord.removed_col,
            removed_player = apiRecord.removed_player,
            removed_ply_no = apiRecord.removed_ply_no,
            remaining_stones = apiRecord.remaining_stones,
            move_history_count_before = apiRecord.move_history_count_before,
            move_history_count_after = apiRecord.move_history_count_after,
            revision_before = apiRecord.revision_before,
            revision_after = apiRecord.revision_after,
            winner_before = apiRecord.winner_before,
            winner_after = apiRecord.winner_after,
            game_over_before = apiRecord.game_over_before,
            game_over_after = apiRecord.game_over_after,
            end_reason_before = apiRecord.end_reason_before,
            end_reason_after = apiRecord.end_reason_after,
            board_hash_before = apiRecord.board_hash_before,
            board_hash_after = apiRecord.board_hash_after,
            current_player_after = apiRecord.current_player_after,
            is_human_turn_after = apiRecord.is_human_turn_after,
            use_api = true
        };
    }

    private bool IsLocalWinStillPossibleForAnyPlayer()
    {
        return HasPossibleFiveWindow(1) || HasPossibleFiveWindow(2);
    }

    private bool HasPossibleFiveWindow(int player)
    {
        return HasPossibleFiveWindow(player, 1, 0) ||
               HasPossibleFiveWindow(player, 0, 1) ||
               HasPossibleFiveWindow(player, 1, 1) ||
               HasPossibleFiveWindow(player, 1, -1);
    }

    private bool HasPossibleFiveWindow(int player, int dRow, int dCol)
    {
        for (int row = 0; row < boardSize; row++)
        {
            for (int col = 0; col < boardSize; col++)
            {
                if (IsPossibleFiveWindow(row, col, dRow, dCol, player))
                    return true;
            }
        }

        return false;
    }

    private bool IsPossibleFiveWindow(int row, int col, int dRow, int dCol, int player)
    {
        const int targetLength = 5;
        int endRow = row + dRow * (targetLength - 1);
        int endCol = col + dCol * (targetLength - 1);
        if (endRow < 0 || endRow >= boardSize || endCol < 0 || endCol >= boardSize)
            return false;

        for (int i = 0; i < targetLength; i++)
        {
            int cell = localBoard[(row + dRow * i) * boardSize + col + dCol * i];
            if (cell != 0 && cell != player)
                return false;
        }

        return true;
    }

    private void ClearStones()
    {
        if (stonesParent == null)
            return;

        for (int i = stonesParent.childCount - 1; i >= 0; i--)
        {
            Transform child = stonesParent.GetChild(i);
            if (previewStone != null && child == previewStone.transform)
                continue;

            Destroy(child.gameObject);
        }

        suggestionMarker = null;
        opponentLastMoveMarker = null;
    }

    private string FormatGameStatus(bool gameOver, int winner)
    {
        if (!gameOver)
            return "Playing";

        int human = api != null ? api.humanPlayer : 1;
        int aiPlayer = api != null ? api.aiPlayer : 2;

        if (winner == human)
            return "Human wins";

        if (winner == aiPlayer)
            return "AI wins";

        return "Draw";
    }

    private void SetResultPopup(bool visible, string message)
    {
        if (resultPopup != null)
            resultPopup.SetActive(visible);

        if (resultPopupText != null)
            resultPopupText.text = message;
    }
}
