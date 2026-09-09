using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class GomokuApiClient : MonoBehaviour
{
    public const int FixedBoardSize = 13;

    public enum ApiMode
    {
        RapfiStateless,
        LegacyStateful
    }

    [Header("Server")]
    public string serverUrl = "http://127.0.0.1:5000";
    public ApiMode apiMode = ApiMode.RapfiStateless;

    [Header("Game")]
    public int boardSize = FixedBoardSize;
    public int playout = 400;
    public int humanPlayer = 1;
    public int aiPlayer = 2;
    public int nInRow = 5;

    [Header("Experiment Logging")]
    public string experimentParticipantId = "";
    public int experimentSessionNo = 1;
    public string experimentId = "ExpUnassigned";
    public string experimentBlockId = "unassigned";
    public string experimentSchemaVersion = "2.0.0";
    public string confidenceGroup = "unassigned";
    public string hapticOrder = "unassigned";
    public string session2ModeOrder = "unassigned";
    public string experimentRunId = "";
    public int experimentGameNo = 1;
    public int experimentMoveNo;
    public string experimentMoveEventId = "";
    public string experimentTrialId = "";
    public float mappedForceMinNewtons;
    public float mappedForceMaxNewtons;
    [Tooltip("Periodic Unity/Flask clock synchronization interval. Set to 0 to disable.")]
    public float clockSyncIntervalSeconds = 30f;

    [Header("Transient API Retry")]
    [Tooltip("Keeps the current request alive when the local engine replies 429 because another computation still owns the engine.")]
    public bool retryComputationBusyResponses = true;
    [Tooltip("Maximum automatic retries for one 429 response. At the default delay this covers about 24 minutes without resetting the game state.")]
    [Range(0, 720)] public int computationBusyMaxRetries = 720;
    [Tooltip("Initial wait before retrying a 429 computation-in-progress response. The delay increases gradually up to the maximum below.")]
    [Range(0.1f, 10f)] public float computationBusyRetrySeconds = 0.5f;
    [Tooltip("Upper bound for the automatic 429 retry delay.")]
    [Range(0.1f, 10f)] public float computationBusyMaxRetrySeconds = 2f;

    public Action<BoardResponse> OnBoardUpdated;
    public Action<BoardResponse> OnHumanMoveUpdated;
    public Action<BoardResponse> OnAiMoveUpdated;
    public Action<SuggestionResponse> OnSuggestionReceived;
    public Action<ApiExchangeRecord> OnRawApiRequest;
    public Action<ApiExchangeRecord> OnRawApiResponse;
    public Action<ClockSyncRecord> OnClockSync;
    public Action<SystemQualityRecord> OnSystemQuality;
    public Action<string> OnError;
    public UndoRecord LastUndoRecord { get; private set; }

    private int[] statelessBoard;
    private bool statelessGameOver;
    private int statelessWinner;
    private string statelessEndReason = "";
    private bool statelessMoveRequesting;
    private bool statelessAiMoveQueued;
    private bool statelessSuggestionQueued;
    private int statelessMoveRequestGeneration;
    private int statelessRevision;
    private int apiRequestSequence;
    private Coroutine clockSyncCoroutine;
    private readonly List<int> statelessMoveHistory = new List<int>();
    private readonly Dictionary<string, int> endpointFailureCounts = new Dictionary<string, int>();

    private void Awake()
    {
        EnforceFixedBoardSize();
        NormalizeServerUrl();
        EnsureStatelessBoard();
        if (clockSyncIntervalSeconds > 0f)
            clockSyncCoroutine = StartCoroutine(ClockSyncLoop());
    }

    private void OnValidate()
    {
        NormalizeServerUrl();
        EnforceFixedBoardSize();
        nInRow = Mathf.Max(2, nInRow);
    }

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
    }

    [Serializable]
    public class NewGameRequest
    {
        public int board_size;
        public int playout;
    }

    [Serializable]
    public class MoveRequest
    {
        public int move;
    }

    [Serializable]
    public class EvaluateRequest
    {
        public int move;
        public float suggestion_win_rate;
    }

    [Serializable]
    public class BoardResponse
    {
        public int[] board;
        public int last_move;
        public bool game_over;
        public int winner;
        public string end_reason;
        public int cols;
        public int rows;
        public int n_in_row;
        public string ai_label;
        public bool has_xai;
        public string model_type;
        public int az_size;
    }

    [Serializable]
    public class SuggestionResponse
    {
        public string request_id;
        public int move;
        public int row;
        public int col;
        public bool has_xai_move;
        public int xai_row;
        public int xai_col;
        public float top1_prob;
        public float margin;
        public float entropy_norm;
        public float confidence_D;
        public float confidence_S_lambda;
        public float confidence_raw_C;
        public float confidence_actual_C;
        public float confidence_display_C;
        public float mapped_force_magnitude_n;
        public float win_rate;
        public float candidate_win_rate;
        public float ai_win_rate;
        public float current_player_win_rate;
        public bool has_candidate_win_rate;
        public bool has_ai_win_rate;
        public bool has_current_player_win_rate;
        public string strength;
        public bool delegate_;
        public bool has_xai;
        public string forced_type;
        public string xai_text;
        public TopMove[] top5;
    }

    [Serializable]
    public class TopMove
    {
        public int move;
        public int row;
        public int col;
        public float prob;
        public float win_rate;
    }

    public class ApiExchangeRecord
    {
        public int request_seq;
        public string request_id;
        public string participant_id;
        public int session_no;
        public string run_id;
        public int game_no;
        public int move_no;
        public string move_event_id;
        public string trial_id;
        public string endpoint;
        public string url;
        public string board_hash;
        public string request_json;
        public string response_raw;
        public long latency_ms;
        public long http_status;
        public bool success;
        public string error;
        public int retry_count;
    }

    public class ClockSyncRecord
    {
        public string request_id;
        public long client_send_unix_ms;
        public long client_receive_unix_ms;
        public long server_unix_ms;
        public long round_trip_ms;
        public long estimated_offset_ms;
        public bool success;
        public string error;
    }

    public class SystemQualityRecord
    {
        public string event_type;
        public string endpoint;
        public long http_status;
        public long latency_ms;
        public int retry_count;
        public string detail;
    }

#pragma warning disable 0649

    [Serializable]
    private class RapfiConfigResponse
    {
        public int color;
        public int size;
    }

    [Serializable]
    private class RapfiMoveResponse
    {
        public string request_id;
        public RapfiMove move;
        public RapfiMove explained_move;
        public float win_rate;
        public float candidate_win_rate;
        public float ai_win_rate;
        public float current_player_win_rate;
        public float confidence;
        public float confidence_D;
        public float confidence_S_lambda;
        public float confidence_raw_C;
        public float confidence_actual_C;
        public float confidence_display_C;
        public float mapped_force_magnitude_n;
        public float uncertainty;
        public float advantage_margin;
        public RapfiTopMove[] top5;
        public RapfiTopMove[] nbest;
        public bool mock_mode;
        public float thinking_time;
        public string xai_text;
        public string error;
        public bool has_candidate_win_rate;
        public bool has_ai_win_rate;
        public bool has_current_player_win_rate;
    }

    [Serializable]
    private class RapfiMove
    {
        public int x;
        public int y;
    }

    [Serializable]
    private class RapfiTopMove
    {
        public int x;
        public int y;
        public float score;
        public int rank;
    }

#pragma warning restore 0649

    public void NewGame()
    {
        EnforceFixedBoardSize();

        if (apiMode == ApiMode.RapfiStateless)
        {
            StartCoroutine(StartRapfiNewGame());
            return;
        }

        var req = new NewGameRequest
        {
            board_size = boardSize,
            playout = playout
        };

        StartCoroutine(PostJson<BoardResponse>("/new_game", JsonUtility.ToJson(req), res =>
        {
            OnBoardUpdated?.Invoke(res);
        }));
    }

    public void RequestSuggestion(bool controlledScenario = false, string deterministicSeed = null)
    {
        EnforceFixedBoardSize();

        if (apiMode == ApiMode.RapfiStateless)
        {
            if (!IsHumanTurn())
            {
                ReportError("[GomokuApiClient] Suggestion request ignored because the current board state is the AI turn.");
                return;
            }

            StartCoroutine(RequestRapfiMove(
                humanPlayer, false, null, controlledScenario, deterministicSeed));
            return;
        }

        StartCoroutine(PostJson<SuggestionResponse>("/suggest", "{}", res =>
        {
            OnSuggestionReceived?.Invoke(res);
        }));
    }

    public void RequestMoveEvaluation(
        int row,
        int col,
        Action<SuggestionResponse> onSuccess,
        float suggestionWinRate = -1f,
        bool requestText = false,
        int recommendationRow = -1,
        int recommendationCol = -1)
    {
        EnforceFixedBoardSize();

        if (apiMode == ApiMode.RapfiStateless)
        {
            if (!IsHumanTurn())
            {
                ReportError("[GomokuApiClient] Move evaluation ignored because the current board state is the AI turn.");
                return;
            }

            StartCoroutine(EvaluateRapfiMove(
                row,
                col,
                onSuccess,
                suggestionWinRate,
                requestText,
                recommendationRow,
                recommendationCol));
            return;
        }

        ReportError("[GomokuApiClient] Move evaluation is only implemented for RapfiStateless mode.");
    }

    public void RequestControlledExplanation(
        int candidateRow,
        int candidateCol,
        int recommendationRow,
        int recommendationCol,
        float recommendationWinRate,
        float candidateWinRate,
        Action<SuggestionResponse> onSuccess,
        Action<string> onFailure = null)
    {
        EnforceFixedBoardSize();

        if (apiMode != ApiMode.RapfiStateless)
        {
            string message = "[GomokuApiClient] Controlled explanations are only implemented for RapfiStateless mode.";
            ReportError(message);
            onFailure?.Invoke(message);
            return;
        }

        if (!IsHumanTurn())
        {
            string message = "[GomokuApiClient] Controlled explanation ignored because the current board state is the AI turn.";
            ReportError(message);
            onFailure?.Invoke(message);
            return;
        }

        StartCoroutine(RequestRapfiControlledExplanation(
            candidateRow,
            candidateCol,
            recommendationRow,
            recommendationCol,
            recommendationWinRate,
            candidateWinRate,
            onSuccess,
            onFailure));
    }

    public void HumanMove(int row, int col)
    {
        EnforceFixedBoardSize();

        if (apiMode == ApiMode.RapfiStateless)
        {
            PlaceStatelessHumanMove(row, col);
            return;
        }

        int move = row * boardSize + col;

        var req = new MoveRequest
        {
            move = move
        };

        StartCoroutine(PostJson<BoardResponse>("/move", JsonUtility.ToJson(req), res =>
        {
            OnBoardUpdated?.Invoke(res);
            OnHumanMoveUpdated?.Invoke(res);

            if (!res.game_over)
            {
                AiMove();
            }
        }));
    }

    public void SetExperimentSession(string participantId, int sessionNo)
    {
        experimentParticipantId = string.IsNullOrWhiteSpace(participantId) ? string.Empty : participantId.Trim();
        experimentSessionNo = Mathf.Max(1, sessionNo);
    }

    public void SetExperimentRequestContext(
        string runId,
        int gameNo,
        int moveNo,
        string moveEventId,
        string trialId)
    {
        experimentRunId = runId ?? string.Empty;
        experimentGameNo = Mathf.Max(1, gameNo);
        experimentMoveNo = Mathf.Max(0, moveNo);
        experimentMoveEventId = moveEventId ?? string.Empty;
        experimentTrialId = trialId ?? string.Empty;
    }

    public bool IsHumanTurn()
    {
        if (apiMode != ApiMode.RapfiStateless)
            return true;

        EnsureStatelessBoard();
        int humanCount = CountStatelessStones(humanPlayer);
        int aiCount = CountStatelessStones(aiPlayer);
        return humanCount <= aiCount;
    }

    public bool IsCellOccupied(int row, int col)
    {
        if (apiMode != ApiMode.RapfiStateless)
            return false;

        EnsureStatelessBoard();
        if (!IsInBounds(row, col))
            return false;

        return statelessBoard[ToIndex(row, col)] != 0;
    }

    /// <summary>
    /// Replaces the stateless board with a validated, deterministic Exp2
    /// position. Incrementing the revision also makes any response from a
    /// request issued for the previous board stale, so it cannot overwrite the
    /// controlled position.
    /// </summary>
    public bool TryLoadControlledPosition(int[] board, int[] moveHistory, int lastMove, out string error)
    {
        error = string.Empty;
        EnforceFixedBoardSize();

        if (apiMode != ApiMode.RapfiStateless)
        {
            error = "Controlled positions require RapfiStateless API mode.";
            return false;
        }

        int cellCount = boardSize * boardSize;
        if (board == null || board.Length != cellCount)
        {
            error = $"Controlled position must contain exactly {cellCount} cells.";
            return false;
        }

        if (moveHistory == null)
        {
            error = "Controlled position requires a complete move history.";
            return false;
        }

        bool[] visited = new bool[cellCount];
        int occupiedCount = 0;
        int humanCount = 0;
        int aiCount = 0;
        for (int i = 0; i < board.Length; i++)
        {
            int player = board[i];
            if (player == 0)
                continue;

            if (player != humanPlayer && player != aiPlayer)
            {
                error = $"Controlled position contains invalid player value {player} at index {i}.";
                return false;
            }

            occupiedCount++;
            if (player == humanPlayer)
                humanCount++;
            else
                aiCount++;
        }

        if (moveHistory.Length != occupiedCount)
        {
            error = $"Move history has {moveHistory.Length} plies but the board contains {occupiedCount} stones.";
            return false;
        }

        for (int ply = 0; ply < moveHistory.Length; ply++)
        {
            int index = moveHistory[ply];
            int expectedPlayer = (ply % 2 == 0) ? humanPlayer : aiPlayer;
            if (index < 0 || index >= cellCount || visited[index])
            {
                error = $"Move history contains an invalid or duplicate index at ply {ply + 1}.";
                return false;
            }

            if (board[index] != expectedPlayer)
            {
                error = $"Move history/player mismatch at ply {ply + 1}.";
                return false;
            }

            visited[index] = true;
        }

        if (humanCount != aiCount)
        {
            error = $"Controlled position must be the human turn (human={humanCount}, ai={aiCount}).";
            return false;
        }

        int expectedLastMove = moveHistory.Length > 0 ? moveHistory[moveHistory.Length - 1] : -1;
        if (lastMove != expectedLastMove || (lastMove >= 0 && board[lastMove] != aiPlayer))
        {
            error = "The declared last move must be the final AI move in the history.";
            return false;
        }

        if (HasNInRowOnBoard(board, humanPlayer) || HasNInRowOnBoard(board, aiPlayer))
        {
            error = "Controlled position is already terminal (five in a row).";
            return false;
        }

        statelessBoard = new int[cellCount];
        Array.Copy(board, statelessBoard, cellCount);
        statelessMoveHistory.Clear();
        statelessMoveHistory.AddRange(moveHistory);
        statelessGameOver = false;
        statelessWinner = 0;
        statelessEndReason = string.Empty;
        InvalidateStatelessMoveRequests();
        statelessRevision++;
        LastUndoRecord = null;

        OnBoardUpdated?.Invoke(CreateBoardResponse(lastMove));
        return true;
    }

    public string GetBoardHashForLogging()
    {
        EnsureStatelessBoard();
        return ComputeBoardHash();
    }

    public int[] GetBoardCopyForAnalysis()
    {
        EnsureStatelessBoard();
        int[] copy = new int[statelessBoard.Length];
        Array.Copy(statelessBoard, copy, statelessBoard.Length);
        return copy;
    }

    /// <summary>
    /// Applies one participant move and one preconfigured opponent reply
    /// without contacting the live AI server. This keeps a controlled Exp2
    /// sequence on the human turn for its next conflict opportunity.
    /// </summary>
    public bool TryApplyControlledTurn(
        int humanRow,
        int humanCol,
        int opponentRow,
        int opponentCol,
        out string error,
        bool allowOpponentWin = false)
    {
        error = string.Empty;
        EnforceFixedBoardSize();
        if (apiMode != ApiMode.RapfiStateless)
        {
            error = "Controlled turns require RapfiStateless API mode.";
            return false;
        }

        EnsureStatelessBoard();
        if (!IsHumanTurn())
        {
            error = "Controlled turn cannot start because it is not the human turn.";
            return false;
        }
        if (!IsInBounds(humanRow, humanCol) || !IsInBounds(opponentRow, opponentCol))
        {
            error = "Controlled human move or opponent reply is out of bounds.";
            return false;
        }

        int humanIndex = ToIndex(humanRow, humanCol);
        int opponentIndex = ToIndex(opponentRow, opponentCol);
        if (humanIndex == opponentIndex || statelessBoard[humanIndex] != 0 || statelessBoard[opponentIndex] != 0)
        {
            error = "Controlled human move or opponent reply is occupied/duplicated.";
            return false;
        }

        int[] candidateBoard = new int[statelessBoard.Length];
        Array.Copy(statelessBoard, candidateBoard, statelessBoard.Length);
        candidateBoard[humanIndex] = humanPlayer;
        if (HasNInRowOnBoard(candidateBoard, humanPlayer))
        {
            error = "Controlled human move would end the game before the required conflict sequence is complete.";
            return false;
        }
        candidateBoard[opponentIndex] = aiPlayer;
        bool opponentWins = HasNInRowOnBoard(candidateBoard, aiPlayer);
        if (opponentWins && !allowOpponentWin)
        {
            error = "Controlled opponent reply would end the game before the required conflict sequence is complete.";
            return false;
        }

        statelessBoard[humanIndex] = humanPlayer;
        statelessMoveHistory.Add(humanIndex);
        statelessRevision++;
        InvalidateStatelessMoveRequests();
        BoardResponse humanResponse = CreateBoardResponse(humanIndex);
        OnBoardUpdated?.Invoke(humanResponse);
        OnHumanMoveUpdated?.Invoke(humanResponse);

        statelessBoard[opponentIndex] = aiPlayer;
        statelessMoveHistory.Add(opponentIndex);
        statelessRevision++;
        if (opponentWins)
            UpdateGameOver(opponentRow, opponentCol, aiPlayer);
        BoardResponse opponentResponse = CreateBoardResponse(opponentIndex);
        OnBoardUpdated?.Invoke(opponentResponse);
        OnAiMoveUpdated?.Invoke(opponentResponse);
        return true;
    }

    public bool TryUndoLastMove()
    {
        LastUndoRecord = null;
        EnforceFixedBoardSize();

        if (apiMode != ApiMode.RapfiStateless)
        {
            ReportError("[GomokuApiClient] Undo is only implemented for RapfiStateless mode.");
            return false;
        }

        EnsureStatelessBoard();
        if (statelessMoveHistory.Count == 0)
            return false;

        string boardHashBefore = ComputeBoardHash();
        int moveHistoryCountBefore = statelessMoveHistory.Count;
        int revisionBefore = statelessRevision;
        bool gameOverBefore = statelessGameOver;
        int winnerBefore = statelessWinner;
        string endReasonBefore = statelessEndReason;
        int lastIndex = statelessMoveHistory[statelessMoveHistory.Count - 1];
        int removedPlayer = lastIndex >= 0 && lastIndex < statelessBoard.Length ? statelessBoard[lastIndex] : 0;
        statelessMoveHistory.RemoveAt(statelessMoveHistory.Count - 1);

        if (lastIndex >= 0 && lastIndex < statelessBoard.Length)
            statelessBoard[lastIndex] = 0;

        statelessGameOver = false;
        statelessWinner = 0;
        statelessEndReason = "";
        // Undo changes the board revision while an /api/move request may still
        // be in flight. Release the old request ownership immediately so a
        // recommendation for the restored board can start without waiting for
        // (or becoming permanently blocked by) the stale response.
        InvalidateStatelessMoveRequests();
        statelessRevision++;

        LastUndoRecord = new UndoRecord
        {
            removed_index = lastIndex,
            removed_row = lastIndex >= 0 ? lastIndex / boardSize : -1,
            removed_col = lastIndex >= 0 ? lastIndex % boardSize : -1,
            removed_player = removedPlayer,
            removed_ply_no = moveHistoryCountBefore,
            remaining_stones = CountOccupiedStatelessCells(),
            move_history_count_before = moveHistoryCountBefore,
            move_history_count_after = statelessMoveHistory.Count,
            revision_before = revisionBefore,
            revision_after = statelessRevision,
            winner_before = winnerBefore,
            winner_after = statelessWinner,
            game_over_before = gameOverBefore,
            game_over_after = statelessGameOver,
            end_reason_before = endReasonBefore,
            end_reason_after = statelessEndReason,
            board_hash_before = boardHashBefore,
            board_hash_after = ComputeBoardHash(),
            current_player_after = IsHumanTurn() ? humanPlayer : aiPlayer,
            is_human_turn_after = IsHumanTurn()
        };

        OnBoardUpdated?.Invoke(CreateBoardResponse(GetLastStatelessMove()));
        return true;
    }

    public void AiMove()
    {
        EnforceFixedBoardSize();

        if (apiMode == ApiMode.RapfiStateless)
        {
            if (statelessGameOver)
                return;

            if (statelessMoveRequesting)
            {
                statelessAiMoveQueued = true;
                return;
            }

            StartCoroutine(RequestRapfiMove(aiPlayer, true, null));
            return;
        }

        StartCoroutine(PostJson<BoardResponse>("/ai_move", "{}", res =>
        {
            OnBoardUpdated?.Invoke(res);
            OnAiMoveUpdated?.Invoke(res);
        }));
    }

    public string GetStatusUrl()
    {
        NormalizeServerUrl();
        return apiMode == ApiMode.RapfiStateless
            ? BuildUrl("/api/status")
            : serverUrl;
    }

    private IEnumerator StartRapfiNewGame()
    {
        ResetStatelessBoard();
        int resetRevision = statelessRevision;
        yield return SyncRapfiConfig();

        // A controlled Exp2 position may have been injected while the config
        // request was in flight. Do not let this late NewGame coroutine erase
        // the newer board state.
        if (statelessRevision != resetRevision)
            yield break;

        ResetStatelessBoard();
        OnBoardUpdated?.Invoke(CreateBoardResponse(-1));
    }

    private IEnumerator SyncRapfiConfig()
    {
        NormalizeServerUrl();
        string url = BuildUrl("/api/config");

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 3;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[GomokuApiClient] Could not read server board size from {url}: {request.error}");
                yield break;
            }

            RapfiConfigResponse config = JsonUtility.FromJson<RapfiConfigResponse>(request.downloadHandler.text);
            if (config != null && config.size >= 2 && config.size != boardSize)
            {
                Debug.LogWarning($"[GomokuApiClient] Ignoring server board size {config.size}x{config.size}; using fixed {FixedBoardSize}x{FixedBoardSize} board.");
            }
        }
    }

    private void PlaceStatelessHumanMove(int row, int col)
    {
        EnsureStatelessBoard();

        if (statelessGameOver)
        {
            ReportError("[GomokuApiClient] Game is already over.");
            return;
        }

        if (!IsInBounds(row, col))
        {
            ReportError($"[GomokuApiClient] Move out of bounds: row={row}, col={col}");
            return;
        }

        if (!IsHumanTurn())
        {
            ReportError("[GomokuApiClient] Human move rejected because the current board state is the AI turn. Undo one more move or wait for the AI move.");
            return;
        }

        int index = ToIndex(row, col);
        if (statelessBoard[index] != 0)
        {
            ReportError($"[GomokuApiClient] Cell already occupied: row={row}, col={col}");
            return;
        }

        statelessBoard[index] = humanPlayer;
        statelessMoveHistory.Add(index);
        statelessRevision++;
        UpdateGameOver(row, col, humanPlayer);

        BoardResponse humanResponse = CreateBoardResponse(index);
        OnBoardUpdated?.Invoke(humanResponse);
        OnHumanMoveUpdated?.Invoke(humanResponse);

        if (!humanResponse.game_over)
            AiMove();
    }

    private IEnumerator RequestRapfiMove(
        int currentPlayer,
        bool applyToBoard,
        Action<RapfiMoveResponse> onSuccess,
        bool controlledScenario = false,
        string deterministicSeed = null)
    {
        if (statelessMoveRequesting)
        {
            if (applyToBoard)
                statelessAiMoveQueued = true;
            else
                statelessSuggestionQueued = true;

            yield break;
        }

        EnsureStatelessBoard();
        int requestRevision = statelessRevision;
        int requestGeneration = ++statelessMoveRequestGeneration;
        statelessMoveRequesting = true;

        string json = BuildRapfiMoveJson(
            currentPlayer,
            applyToBoard ? "opponent" : "assistant",
            controlledScenario,
            deterministicSeed);
        yield return PostJsonRaw("/api/move", json, (responseText, exchangeRecord) =>
        {
            if (requestRevision != statelessRevision)
                return;

            RapfiMoveResponse response = JsonUtility.FromJson<RapfiMoveResponse>(responseText);
            if (response == null)
            {
                ReportError("[GomokuApiClient] AI response could not be parsed.\n" + responseText);
                return;
            }

            response.request_id = exchangeRecord != null ? exchangeRecord.request_id : string.Empty;
            HydrateRapfiResponseFromRawJson(response, responseText, warnIfXaiTextIsNull: true);
            if (response.move == null)
            {
                ReportError("[GomokuApiClient] AI response did not include a move.\n" + responseText);
                return;
            }

            int row = response.move.y;
            int col = response.move.x;
            if (!IsInBounds(row, col))
            {
                ReportError($"[GomokuApiClient] AI move out of bounds: row={row}, col={col}");
                return;
            }

            if (applyToBoard)
            {
                ApplyRapfiAiMove(row, col);
            }
            else
            {
                OnSuggestionReceived?.Invoke(CreateSuggestionResponse(response));
            }

            onSuccess?.Invoke(response);
        });

        // Board resets/undo can release this request and allow a replacement
        // request to start before the stale network response returns. Only the
        // coroutine that still owns the current generation may clear the
        // in-flight flag or drain the queue.
        if (requestGeneration != statelessMoveRequestGeneration)
            yield break;

        statelessMoveRequesting = false;
        StartQueuedRapfiRequest();
    }

    private void StartQueuedRapfiRequest()
    {
        if (statelessGameOver)
        {
            statelessAiMoveQueued = false;
            statelessSuggestionQueued = false;
            return;
        }

        if (statelessAiMoveQueued && !statelessGameOver)
        {
            statelessAiMoveQueued = false;
            StartCoroutine(RequestRapfiMove(aiPlayer, true, null));
            return;
        }

        if (statelessSuggestionQueued)
        {
            statelessSuggestionQueued = false;
            StartCoroutine(RequestRapfiMove(humanPlayer, false, null));
        }
    }

    private void ApplyRapfiAiMove(int row, int col)
    {
        int index = ToIndex(row, col);
        if (statelessBoard[index] != 0)
        {
            ReportError($"[GomokuApiClient] AI returned an occupied cell: row={row}, col={col}");
            return;
        }

        statelessBoard[index] = aiPlayer;
        statelessMoveHistory.Add(index);
        statelessRevision++;
        UpdateGameOver(row, col, aiPlayer);

        BoardResponse aiResponse = CreateBoardResponse(index);
        OnBoardUpdated?.Invoke(aiResponse);
        OnAiMoveUpdated?.Invoke(aiResponse);
    }

    private IEnumerator EvaluateRapfiMove(
        int row,
        int col,
        Action<SuggestionResponse> onSuccess,
        float suggestionWinRate,
        bool requestText,
        int recommendationRow,
        int recommendationCol)
    {
        EnsureStatelessBoard();

        if (!IsInBounds(row, col))
        {
            ReportError($"[GomokuApiClient] Evaluation candidate out of bounds: row={row}, col={col}");
            yield break;
        }

        int index = ToIndex(row, col);
        if (statelessBoard[index] != 0)
        {
            ReportError($"[GomokuApiClient] Evaluation candidate is occupied: row={row}, col={col}");
            yield break;
        }

        int requestRevision = statelessRevision;
        string json = BuildRapfiEvaluateMoveJson(
            humanPlayer,
            row,
            col,
            suggestionWinRate,
            requestText,
            recommendationRow,
            recommendationCol);
        yield return PostJsonRaw("/api/evaluate_move", json, (responseText, exchangeRecord) =>
        {
            if (requestRevision != statelessRevision)
                return;

            RapfiMoveResponse response = JsonUtility.FromJson<RapfiMoveResponse>(responseText);
            if (response == null)
            {
                ReportError("[GomokuApiClient] Evaluation response could not be parsed.\n" + responseText);
                return;
            }

            response.request_id = exchangeRecord != null ? exchangeRecord.request_id : string.Empty;
            // Numeric evaluations return xai_text: null. Shared-XAI comparison
            // requests set text=true and receive the recommendation explanation.
            HydrateRapfiResponseFromRawJson(response, responseText, warnIfXaiTextIsNull: false);
            onSuccess?.Invoke(CreateSuggestionResponse(response, row, col));
        });
    }

    private IEnumerator RequestRapfiControlledExplanation(
        int candidateRow,
        int candidateCol,
        int recommendationRow,
        int recommendationCol,
        float recommendationWinRate,
        float candidateWinRate,
        Action<SuggestionResponse> onSuccess,
        Action<string> onFailure)
    {
        EnsureStatelessBoard();

        if (!IsInBounds(candidateRow, candidateCol) ||
            !IsInBounds(recommendationRow, recommendationCol))
        {
            string message = "[GomokuApiClient] Controlled explanation coordinates are out of bounds.";
            ReportError(message);
            onFailure?.Invoke(message);
            yield break;
        }

        if (statelessBoard[ToIndex(candidateRow, candidateCol)] != 0 ||
            statelessBoard[ToIndex(recommendationRow, recommendationCol)] != 0)
        {
            string message = "[GomokuApiClient] Controlled explanation coordinates must be empty.";
            ReportError(message);
            onFailure?.Invoke(message);
            yield break;
        }

        int requestRevision = statelessRevision;
        string json = BuildRapfiControlledExplanationJson(
            humanPlayer,
            candidateRow,
            candidateCol,
            recommendationRow,
            recommendationCol,
            recommendationWinRate,
            candidateWinRate);

        yield return PostJsonRaw("/api/explain_controlled_move", json, (responseText, exchangeRecord) =>
        {
            if (requestRevision != statelessRevision)
                return;

            RapfiMoveResponse response = JsonUtility.FromJson<RapfiMoveResponse>(responseText);
            if (response == null)
            {
                string message = "[GomokuApiClient] Controlled explanation response could not be parsed.\n" + responseText;
                ReportError(message);
                onFailure?.Invoke(message);
                return;
            }

            response.request_id = exchangeRecord != null ? exchangeRecord.request_id : string.Empty;
            HydrateRapfiResponseFromRawJson(response, responseText, warnIfXaiTextIsNull: true);
            if (response.move == null ||
                response.move.y != recommendationRow ||
                response.move.x != recommendationCol)
            {
                string returnedCell = response.move == null
                    ? "null"
                    : $"row={response.move.y}, col={response.move.x}";
                string message =
                    "[GomokuApiClient] Controlled explanation move mismatch. " +
                    $"Requested blue recommendation row={recommendationRow}, col={recommendationCol}, " +
                    $"but Flask returned {returnedCell}. The text was rejected.";
                ReportError(message);
                onFailure?.Invoke(message);
                return;
            }

            if (string.IsNullOrWhiteSpace(response.xai_text))
            {
                string message = "[GomokuApiClient] Controlled explanation response did not contain xai_text.";
                ReportError(message);
                onFailure?.Invoke(message);
                return;
            }

            onSuccess?.Invoke(CreateSuggestionResponse(response, recommendationRow, recommendationCol));
        }, failedRecord =>
        {
            string detail = failedRecord != null
                ? failedRecord.error + (string.IsNullOrWhiteSpace(failedRecord.response_raw)
                    ? string.Empty
                    : " | " + failedRecord.response_raw)
                : "unknown request failure";
            onFailure?.Invoke(detail);
        });
    }

    private IEnumerator PostJsonRaw(
        string endpoint,
        string json,
        Action<string, ApiExchangeRecord> onSuccess,
        Action<ApiExchangeRecord> onFailure = null)
    {
        NormalizeServerUrl();
        string url = BuildUrl(endpoint);
        int requestSeq = ++apiRequestSequence;
        string requestId = Guid.NewGuid().ToString("D");
        string boardHash = ComputeBoardHash();
        string participantCode = string.IsNullOrWhiteSpace(experimentParticipantId)
            ? string.Empty
            : GomokuExperimentLogger.BuildParticipantCode(experimentParticipantId);
        int sessionNo = Mathf.Max(1, experimentSessionNo);
        string requestRunId = experimentRunId ?? string.Empty;
        int requestGameNo = Mathf.Max(1, experimentGameNo);
        int requestMoveNo = Mathf.Max(0, experimentMoveNo);
        string requestMoveEventId = experimentMoveEventId ?? string.Empty;
        string requestTrialId = experimentTrialId ?? string.Empty;

        OnRawApiRequest?.Invoke(new ApiExchangeRecord
        {
            request_seq = requestSeq,
            request_id = requestId,
            participant_id = participantCode,
            session_no = sessionNo,
            run_id = requestRunId,
            game_no = requestGameNo,
            move_no = requestMoveNo,
            move_event_id = requestMoveEventId,
            trial_id = requestTrialId,
            endpoint = endpoint,
            url = url,
            board_hash = boardHash,
            request_json = json ?? string.Empty
        });

        // A 429 from the local Flask service means that its single engine is
        // working on another request; the request was not accepted. Retain
        // this exact board/request identity and retry it instead of making
        // the experiment controller abandon or reset the current game.
        int busyRetryCount = 0;
        while (true)
        {
            using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
            {
                byte[] bodyRaw = Encoding.UTF8.GetBytes(json);
                request.uploadHandler = new UploadHandlerRaw(bodyRaw);
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("X-Request-Id", requestId);
                request.SetRequestHeader("X-Board-Hash", boardHash);
                request.SetRequestHeader("X-Retry-Count", busyRetryCount.ToString(CultureInfo.InvariantCulture));
                ApplyExperimentHeaders(request);
                request.SetRequestHeader("X-Run-Id", string.IsNullOrWhiteSpace(requestRunId) ? "unavailable" : requestRunId);
                request.SetRequestHeader("X-Game-No", requestGameNo.ToString(CultureInfo.InvariantCulture));
                request.SetRequestHeader("X-Move-No", requestMoveNo.ToString(CultureInfo.InvariantCulture));
                request.SetRequestHeader("X-Move-Event-Id", string.IsNullOrWhiteSpace(requestMoveEventId) ? "unavailable" : requestMoveEventId);
                request.SetRequestHeader("X-Trial-Id", string.IsNullOrWhiteSpace(requestTrialId) ? "unavailable" : requestTrialId);
                if (!string.IsNullOrWhiteSpace(participantCode))
                {
                    request.SetRequestHeader("X-Participant-Id", participantCode);
                    request.SetRequestHeader("X-Session-No", sessionNo.ToString(CultureInfo.InvariantCulture));
                    request.SetRequestHeader("X-Session-Id", participantCode + "_S" + sessionNo.ToString(CultureInfo.InvariantCulture));
                }

                System.Diagnostics.Stopwatch latency = System.Diagnostics.Stopwatch.StartNew();
                yield return request.SendWebRequest();
                latency.Stop();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    string body = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                    bool canRetryBusy = retryComputationBusyResponses &&
                                        request.responseCode == 429 &&
                                        busyRetryCount < Mathf.Max(0, computationBusyMaxRetries);
                    if (canRetryBusy)
                    {
                        busyRetryCount++;
                        float retryDelay = GetComputationBusyRetryDelay(busyRetryCount);
                        OnSystemQuality?.Invoke(new SystemQualityRecord
                        {
                            event_type = "api_computation_busy_retry",
                            endpoint = endpoint,
                            http_status = request.responseCode,
                            latency_ms = latency.ElapsedMilliseconds,
                            retry_count = busyRetryCount,
                            detail = "retry_in_seconds=" + retryDelay.ToString("0.###", CultureInfo.InvariantCulture)
                        });
                        yield return new WaitForSecondsRealtime(retryDelay);
                        continue;
                    }

                    endpointFailureCounts.TryGetValue(endpoint, out int priorFailures);
                    int retryCount = priorFailures + busyRetryCount + 1;
                    endpointFailureCounts[endpoint] = retryCount;
                    ApiExchangeRecord failedRecord = new ApiExchangeRecord
                    {
                        request_seq = requestSeq,
                        request_id = requestId,
                        participant_id = participantCode,
                        session_no = sessionNo,
                        run_id = requestRunId,
                        game_no = requestGameNo,
                        move_no = requestMoveNo,
                        move_event_id = requestMoveEventId,
                        trial_id = requestTrialId,
                        endpoint = endpoint,
                        url = url,
                        board_hash = boardHash,
                        request_json = json ?? string.Empty,
                        response_raw = body,
                        latency_ms = latency.ElapsedMilliseconds,
                        http_status = request.responseCode,
                        success = false,
                        error = request.error,
                        retry_count = retryCount
                    };
                    OnRawApiResponse?.Invoke(failedRecord);
                    onFailure?.Invoke(failedRecord);
                    OnSystemQuality?.Invoke(new SystemQualityRecord
                    {
                        event_type = "network_request_failed",
                        endpoint = endpoint,
                        http_status = request.responseCode,
                        latency_ms = latency.ElapsedMilliseconds,
                        retry_count = retryCount,
                        detail = request.error + (string.IsNullOrEmpty(body) ? string.Empty : " | " + body)
                    });
                    ReportError($"API error at {url} ({request.responseCode}): {request.error}\n{body}");
                    yield break;
                }

                string responseText = request.downloadHandler.text;
                endpointFailureCounts.TryGetValue(endpoint, out int priorFailureCount);
                int recoveredRetryCount = priorFailureCount + busyRetryCount;
                if (recoveredRetryCount > 0)
                {
                    OnSystemQuality?.Invoke(new SystemQualityRecord
                    {
                        event_type = "network_retry_succeeded",
                        endpoint = endpoint,
                        http_status = request.responseCode,
                        latency_ms = latency.ElapsedMilliseconds,
                        retry_count = recoveredRetryCount,
                        detail = "request_succeeded_after_failures"
                    });
                    endpointFailureCounts.Remove(endpoint);
                }
                ApiExchangeRecord responseRecord = new ApiExchangeRecord
                {
                    request_seq = requestSeq,
                    request_id = requestId,
                    participant_id = participantCode,
                    session_no = sessionNo,
                    run_id = requestRunId,
                    game_no = requestGameNo,
                    move_no = requestMoveNo,
                    move_event_id = requestMoveEventId,
                    trial_id = requestTrialId,
                    endpoint = endpoint,
                    url = url,
                    board_hash = boardHash,
                    request_json = json ?? string.Empty,
                    response_raw = responseText,
                    latency_ms = latency.ElapsedMilliseconds,
                    http_status = request.responseCode,
                    success = true,
                    retry_count = recoveredRetryCount
                };
                OnRawApiResponse?.Invoke(responseRecord);

                onSuccess?.Invoke(responseText, responseRecord);
                yield break;
            }
        }
    }

    private float GetComputationBusyRetryDelay(int retryCount)
    {
        float initialDelay = Mathf.Max(0.1f, computationBusyRetrySeconds);
        float maxDelay = Mathf.Max(initialDelay, computationBusyMaxRetrySeconds);
        return Mathf.Min(maxDelay, initialDelay * Mathf.Pow(1.2f, Mathf.Max(0, retryCount - 1)));
    }

    private void ApplyExperimentHeaders(UnityWebRequest request)
    {
        request.SetRequestHeader("X-Experiment-Id", string.IsNullOrWhiteSpace(experimentId) ? "ExpUnassigned" : experimentId);
        request.SetRequestHeader("X-Block-Id", string.IsNullOrWhiteSpace(experimentBlockId) ? "unassigned" : experimentBlockId);
        request.SetRequestHeader("X-Log-Schema-Version", string.IsNullOrWhiteSpace(experimentSchemaVersion) ? "unknown" : experimentSchemaVersion);
        request.SetRequestHeader("X-Confidence-Group", string.IsNullOrWhiteSpace(confidenceGroup) ? "unassigned" : confidenceGroup);
        request.SetRequestHeader("X-Haptic-Order", string.IsNullOrWhiteSpace(hapticOrder) ? "unassigned" : hapticOrder);
        request.SetRequestHeader("X-Session2-Mode-Order", string.IsNullOrWhiteSpace(session2ModeOrder) ? "unassigned" : session2ModeOrder);
        request.SetRequestHeader("X-Run-Id", string.IsNullOrWhiteSpace(experimentRunId) ? "unavailable" : experimentRunId);
        request.SetRequestHeader("X-Game-No", Mathf.Max(1, experimentGameNo).ToString(CultureInfo.InvariantCulture));
        request.SetRequestHeader("X-Move-No", Mathf.Max(0, experimentMoveNo).ToString(CultureInfo.InvariantCulture));
        request.SetRequestHeader("X-Move-Event-Id", string.IsNullOrWhiteSpace(experimentMoveEventId) ? "unavailable" : experimentMoveEventId);
        request.SetRequestHeader("X-Trial-Id", string.IsNullOrWhiteSpace(experimentTrialId) ? "unavailable" : experimentTrialId);
        request.SetRequestHeader("X-Force-Min-N", mappedForceMinNewtons.ToString("0.######", CultureInfo.InvariantCulture));
        request.SetRequestHeader("X-Force-Max-N", mappedForceMaxNewtons.ToString("0.######", CultureInfo.InvariantCulture));
    }

    private IEnumerator ClockSyncLoop()
    {
        while (enabled)
        {
            yield return RequestClockSync();
            yield return new WaitForSecondsRealtime(Mathf.Max(5f, clockSyncIntervalSeconds));
        }
    }

    private IEnumerator RequestClockSync()
    {
        NormalizeServerUrl();
        string requestId = Guid.NewGuid().ToString("D");
        long sentMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        using (UnityWebRequest request = UnityWebRequest.Get(BuildUrl("/api/time")))
        {
            request.timeout = 3;
            request.SetRequestHeader("X-Request-Id", requestId);
            ApplyExperimentHeaders(request);
            string participantCode = string.IsNullOrWhiteSpace(experimentParticipantId)
                ? string.Empty
                : GomokuExperimentLogger.BuildParticipantCode(experimentParticipantId);
            int sessionNo = Mathf.Max(1, experimentSessionNo);
            if (!string.IsNullOrWhiteSpace(participantCode))
            {
                request.SetRequestHeader("X-Participant-Id", participantCode);
                request.SetRequestHeader("X-Session-No", sessionNo.ToString(CultureInfo.InvariantCulture));
                request.SetRequestHeader("X-Session-Id", participantCode + "_S" + sessionNo.ToString(CultureInfo.InvariantCulture));
            }
            yield return request.SendWebRequest();
            long receivedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (request.result != UnityWebRequest.Result.Success)
            {
                OnClockSync?.Invoke(new ClockSyncRecord
                {
                    request_id = requestId,
                    client_send_unix_ms = sentMs,
                    client_receive_unix_ms = receivedMs,
                    round_trip_ms = receivedMs - sentMs,
                    success = false,
                    error = request.error
                });
                yield break;
            }

            ClockSyncResponse response = JsonUtility.FromJson<ClockSyncResponse>(request.downloadHandler.text);
            long serverMs = response != null ? response.server_unix_ms : 0L;
            long midpointMs = sentMs + ((receivedMs - sentMs) / 2L);
            OnClockSync?.Invoke(new ClockSyncRecord
            {
                request_id = requestId,
                client_send_unix_ms = sentMs,
                client_receive_unix_ms = receivedMs,
                server_unix_ms = serverMs,
                round_trip_ms = receivedMs - sentMs,
                estimated_offset_ms = serverMs - midpointMs,
                success = serverMs > 0L,
                error = serverMs > 0L ? string.Empty : "invalid_server_time"
            });
        }
    }

    [Serializable]
    private class ClockSyncResponse
    {
        public long server_unix_ms;
        public string server_timestamp_local;
    }

    private IEnumerator PostJson<T>(string endpoint, string json, Action<T> onSuccess)
    {
        yield return PostJsonRaw(endpoint, json, (responseText, exchangeRecord) =>
        {
            T response = JsonUtility.FromJson<T>(responseText);
            if (response is SuggestionResponse suggestion && exchangeRecord != null)
                suggestion.request_id = exchangeRecord.request_id;

            onSuccess?.Invoke(response);
        });
    }

    private void ResetStatelessBoard()
    {
        EnforceFixedBoardSize();
        statelessBoard = new int[boardSize * boardSize];
        statelessGameOver = false;
        statelessWinner = 0;
        statelessEndReason = "";
        InvalidateStatelessMoveRequests();
        statelessMoveHistory.Clear();
        statelessRevision++;
    }

    private void InvalidateStatelessMoveRequests()
    {
        statelessMoveRequestGeneration++;
        statelessMoveRequesting = false;
        statelessAiMoveQueued = false;
        statelessSuggestionQueued = false;
    }

    private string ComputeBoardHash()
    {
        if (statelessBoard == null || statelessBoard.Length == 0)
            return "unavailable";

        unchecked
        {
            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < statelessBoard.Length; i++)
            {
                hash ^= (byte)(statelessBoard[i] & 0xff);
                hash *= 1099511628211UL;
            }

            hash ^= (uint)statelessRevision;
            hash *= 1099511628211UL;
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }
    }

    public string GetBoardSnapshotString()
    {
        EnsureStatelessBoard();
        StringBuilder sb = new StringBuilder(statelessBoard.Length + boardSize);
        for (int row = 0; row < boardSize; row++)
        {
            if (row > 0)
                sb.Append('/');

            for (int col = 0; col < boardSize; col++)
                sb.Append(statelessBoard[ToIndex(row, col)]);
        }

        return sb.ToString();
    }

    private void EnsureStatelessBoard()
    {
        EnforceFixedBoardSize();
        int cellCount = boardSize * boardSize;
        if (statelessBoard == null || statelessBoard.Length != cellCount)
            ResetStatelessBoard();
    }

    private BoardResponse CreateBoardResponse(int lastMove)
    {
        EnsureStatelessBoard();

        int[] boardCopy = new int[statelessBoard.Length];
        Array.Copy(statelessBoard, boardCopy, statelessBoard.Length);

        return new BoardResponse
        {
            board = boardCopy,
            last_move = lastMove,
            game_over = statelessGameOver,
            winner = statelessWinner,
            end_reason = statelessEndReason,
            cols = boardSize,
            rows = boardSize,
            n_in_row = nInRow,
            ai_label = "KATAGOMO",
            has_xai = true,
            model_type = "katagomo_mcts",
            az_size = boardSize
        };
    }

    private SuggestionResponse CreateSuggestionResponse(RapfiMoveResponse response)
    {
        int row = response.move != null ? response.move.y : -1;
        int col = response.move != null ? response.move.x : -1;
        return CreateSuggestionResponse(response, row, col);
    }

    private SuggestionResponse CreateSuggestionResponse(RapfiMoveResponse response, int fallbackRow, int fallbackCol)
    {
        int row = response.move != null ? response.move.y : fallbackRow;
        int col = response.move != null ? response.move.x : fallbackCol;

        return new SuggestionResponse
        {
            move = ToIndex(row, col),
            row = row,
            col = col,
            has_xai_move = response.explained_move != null,
            xai_row = response.explained_move != null ? response.explained_move.y : -1,
            xai_col = response.explained_move != null ? response.explained_move.x : -1,
            top1_prob = response.confidence,
            margin = response.advantage_margin,
            entropy_norm = response.uncertainty,
            confidence_D = response.confidence_D,
            confidence_S_lambda = response.confidence_S_lambda,
            confidence_raw_C = response.confidence_raw_C,
            confidence_actual_C = response.confidence_actual_C,
            confidence_display_C = response.confidence_display_C,
            mapped_force_magnitude_n = response.mapped_force_magnitude_n,
            win_rate = response.win_rate,
            candidate_win_rate = response.candidate_win_rate,
            ai_win_rate = response.ai_win_rate,
            current_player_win_rate = response.current_player_win_rate,
            has_candidate_win_rate = response.has_candidate_win_rate,
            has_ai_win_rate = response.has_ai_win_rate,
            has_current_player_win_rate = response.has_current_player_win_rate,
            strength = response.mock_mode ? "mock" : "katagomo",
            delegate_ = false,
            has_xai = true,
            forced_type = "katagomo",
            xai_text = response.xai_text ?? string.Empty,
            top5 = ConvertTopMoves(response.top5)
        };
    }

    private void HydrateRapfiResponseFromRawJson(
        RapfiMoveResponse response,
        string responseText,
        bool warnIfXaiTextIsNull)
    {
        if (response == null || string.IsNullOrEmpty(responseText))
            return;

        if (TryExtractRapfiMove(responseText, out int moveX, out int moveY))
            response.move = new RapfiMove { x = moveX, y = moveY };

        if (TryExtractJsonObjectField(
                responseText, "explained_move", out string explainedMoveJson) &&
            TryExtractJsonIntField(explainedMoveJson, "x", out int explainedX) &&
            TryExtractJsonIntField(explainedMoveJson, "y", out int explainedY))
        {
            response.explained_move = new RapfiMove
            {
                x = explainedX,
                y = explainedY
            };
        }

        if (TryExtractJsonFloatField(responseText, "confidence", out float confidence))
        {
            response.confidence = confidence;
        }
        else if (TryExtractJsonFloatField(responseText, "search_confidence", out float searchConfidence))
        {
            // KataGomo defines confidence as the selected move's share of
            // root visits. Older Flask responses expose only this field name.
            response.confidence = searchConfidence;
        }

        if (TryExtractJsonFloatField(responseText, "win_rate", out float winRate))
        {
            response.win_rate = winRate;
        }
        else if (TryExtractJsonFloatField(responseText, "comparison_recommended_winrate", out float recommendedWinRate))
        {
            response.win_rate = recommendedWinRate;
            response.current_player_win_rate = recommendedWinRate;
            response.has_current_player_win_rate = true;
        }
        else if (TryExtractJsonFloatField(responseText, "mover_winrate", out float moverWinRate))
        {
            response.win_rate = moverWinRate;
            response.current_player_win_rate = moverWinRate;
            response.has_current_player_win_rate = true;
        }
        else if (TryExtractJsonFloatField(responseText, "black_winrate", out float blackWinRate))
        {
            response.win_rate = blackWinRate;
        }

        if (TryExtractJsonFloatField(responseText, "candidate_win_rate", out float candidateWinRate) ||
            TryExtractJsonFloatField(responseText, "candidate_winrate", out candidateWinRate) ||
            TryExtractJsonFloatField(responseText, "comparison_played_winrate", out candidateWinRate))
        {
            response.candidate_win_rate = candidateWinRate;
            response.has_candidate_win_rate = true;
        }

        if (TryExtractJsonFloatField(responseText, "ai_win_rate", out float aiWinRate))
        {
            response.ai_win_rate = aiWinRate;
            response.has_ai_win_rate = true;
        }

        if (TryExtractJsonFloatField(responseText, "current_player_win_rate", out float currentPlayerWinRate) ||
            TryExtractJsonFloatField(responseText, "comparison_recommended_winrate", out currentPlayerWinRate) ||
            TryExtractJsonFloatField(responseText, "mover_winrate", out currentPlayerWinRate))
        {
            response.current_player_win_rate = currentPlayerWinRate;
            response.has_current_player_win_rate = true;
        }

        string rawXaiText = ExtractJsonStringField(responseText, "xai_text");
        if (rawXaiText != null)
        {
            response.xai_text = rawXaiText;
            return;
        }

        response.xai_text ??= string.Empty;

        if (warnIfXaiTextIsNull && responseText.IndexOf("\"xai_text\"", StringComparison.Ordinal) >= 0)
        {
            Debug.LogWarning(
                "[GomokuApiClient] /api/move returned xai_text as null. " +
                "Check that the active server generates a non-null xai_text value for move responses.");
        }
    }

    private bool TryExtractRapfiMove(string json, out int x, out int y)
    {
        x = 0;
        y = 0;

        if (!TryExtractJsonObjectField(json, "move", out string moveJson))
            return false;

        bool hasX = TryExtractJsonIntField(moveJson, "x", out x) ||
                    TryExtractJsonIntField(moveJson, "col", out x);
        bool hasY = TryExtractJsonIntField(moveJson, "y", out y) ||
                    TryExtractJsonIntField(moveJson, "row", out y);
        return hasX && hasY;
    }

    private bool TryExtractJsonObjectField(string json, string fieldName, out string objectJson)
    {
        objectJson = null;

        string pattern = "\"" + fieldName + "\"";
        int keyIndex = json.IndexOf(pattern, StringComparison.Ordinal);
        if (keyIndex < 0)
            return false;

        int colonIndex = json.IndexOf(':', keyIndex + pattern.Length);
        if (colonIndex < 0)
            return false;

        int objectStart = colonIndex + 1;
        while (objectStart < json.Length && char.IsWhiteSpace(json[objectStart]))
            objectStart++;

        if (objectStart >= json.Length || json[objectStart] != '{')
            return false;

        int depth = 0;
        bool inString = false;
        bool escaping = false;
        for (int i = objectStart; i < json.Length; i++)
        {
            char c = json[i];
            if (inString)
            {
                if (escaping)
                {
                    escaping = false;
                    continue;
                }

                if (c == '\\')
                {
                    escaping = true;
                    continue;
                }

                if (c == '"')
                    inString = false;

                continue;
            }

            if (c == '"')
            {
                inString = true;
                continue;
            }

            if (c == '{')
            {
                depth++;
                continue;
            }

            if (c != '}')
                continue;

            depth--;
            if (depth == 0)
            {
                objectJson = json.Substring(objectStart, i - objectStart + 1);
                return true;
            }
        }

        return false;
    }

    private string ExtractJsonStringField(string json, string fieldName)
    {
        string pattern = "\"" + fieldName + "\"";
        int keyIndex = json.IndexOf(pattern, StringComparison.Ordinal);
        if (keyIndex < 0)
            return null;

        int colonIndex = json.IndexOf(':', keyIndex + pattern.Length);
        if (colonIndex < 0)
            return null;

        int valueIndex = colonIndex + 1;
        while (valueIndex < json.Length && char.IsWhiteSpace(json[valueIndex]))
            valueIndex++;

        if (valueIndex >= json.Length)
            return null;

        if (valueIndex + 4 <= json.Length &&
            string.Compare(json, valueIndex, "null", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
        {
            return null;
        }

        if (json[valueIndex] != '"')
            return null;

        return ReadJsonString(json, valueIndex + 1);
    }

    private bool TryExtractJsonIntField(string json, string fieldName, out int value)
    {
        value = 0;

        if (!TryExtractJsonFloatField(json, fieldName, out float floatValue))
            return false;

        value = Mathf.RoundToInt(floatValue);
        return true;
    }

    private bool TryExtractJsonFloatField(string json, string fieldName, out float value)
    {
        value = 0f;

        string pattern = "\"" + fieldName + "\"";
        int keyIndex = json.IndexOf(pattern, StringComparison.Ordinal);
        if (keyIndex < 0)
            return false;

        int colonIndex = json.IndexOf(':', keyIndex + pattern.Length);
        if (colonIndex < 0)
            return false;

        int valueStart = colonIndex + 1;
        while (valueStart < json.Length && char.IsWhiteSpace(json[valueStart]))
            valueStart++;

        int valueEnd = valueStart;
        while (valueEnd < json.Length && "-+0123456789.eE".IndexOf(json[valueEnd]) >= 0)
            valueEnd++;

        if (valueEnd <= valueStart)
            return false;

        string rawValue = json.Substring(valueStart, valueEnd - valueStart);
        return float.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private string ReadJsonString(string json, int startIndex)
    {
        StringBuilder sb = new StringBuilder();

        for (int i = startIndex; i < json.Length; i++)
        {
            char c = json[i];
            if (c == '"')
                return sb.ToString();

            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }

            i++;
            if (i >= json.Length)
                break;

            char escaped = json[i];
            switch (escaped)
            {
                case '"':
                    sb.Append('"');
                    break;
                case '\\':
                    sb.Append('\\');
                    break;
                case '/':
                    sb.Append('/');
                    break;
                case 'b':
                    sb.Append('\b');
                    break;
                case 'f':
                    sb.Append('\f');
                    break;
                case 'n':
                    sb.Append('\n');
                    break;
                case 'r':
                    sb.Append('\r');
                    break;
                case 't':
                    sb.Append('\t');
                    break;
                case 'u':
                    if (i + 4 < json.Length && TryReadHexChar(json, i + 1, out char unicodeChar))
                    {
                        sb.Append(unicodeChar);
                        i += 4;
                    }
                    break;
                default:
                    sb.Append(escaped);
                    break;
            }
        }

        return sb.ToString();
    }

    private bool TryReadHexChar(string text, int startIndex, out char value)
    {
        value = '\0';
        int code = 0;

        for (int i = 0; i < 4; i++)
        {
            int digit = HexValue(text[startIndex + i]);
            if (digit < 0)
                return false;

            code = (code << 4) + digit;
        }

        value = (char)code;
        return true;
    }

    private int HexValue(char c)
    {
        if (c >= '0' && c <= '9')
            return c - '0';

        if (c >= 'a' && c <= 'f')
            return c - 'a' + 10;

        if (c >= 'A' && c <= 'F')
            return c - 'A' + 10;

        return -1;
    }

    private TopMove[] ConvertTopMoves(RapfiTopMove[] moves)
    {
        if (moves == null)
            return Array.Empty<TopMove>();

        TopMove[] converted = new TopMove[moves.Length];
        for (int i = 0; i < moves.Length; i++)
        {
            int row = moves[i].y;
            int col = moves[i].x;
            converted[i] = new TopMove
            {
                move = ToIndex(row, col),
                row = row,
                col = col,
                prob = moves[i].score / 100f,
                win_rate = 0f
            };
        }

        return converted;
    }

    private string BuildRapfiMoveJson(
        int currentPlayer,
        string aiRole,
        bool controlledScenario = false,
        string deterministicSeed = null)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("{\"board\":");
        AppendRapfiBoardJson(sb);
        sb.Append(",\"current_player\":");
        sb.Append(currentPlayer);
        sb.Append(",\"size\":");
        sb.Append(boardSize);
        sb.Append(",\"ai_role\":\"");
        sb.Append(aiRole);
        sb.Append('"');
        sb.Append(",\"text\":true");
        if (controlledScenario)
        {
            sb.Append(",\"controlled_scenario\":true");
            sb.Append(",\"deterministic_seed\":\"");
            sb.Append(EscapeJsonString(string.IsNullOrWhiteSpace(deterministicSeed)
                ? "controlled"
                : deterministicSeed));
            sb.Append('"');
        }
        sb.Append('}');
        return sb.ToString();
    }

    private static string EscapeJsonString(string value)
    {
        return (value ?? string.Empty)
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r", "\\r")
            .Replace("\n", "\\n");
    }

    private string BuildRapfiEvaluateMoveJson(
        int currentPlayer,
        int candidateRow,
        int candidateCol,
        float suggestionWinRate,
        bool requestText,
        int recommendationRow,
        int recommendationCol)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("{\"board\":");
        AppendRapfiBoardJson(sb);
        sb.Append(",\"current_player\":");
        sb.Append(currentPlayer);
        sb.Append(",\"size\":");
        sb.Append(boardSize);
        sb.Append(",\"candidate\":{\"x\":");
        sb.Append(candidateCol);
        sb.Append(",\"y\":");
        sb.Append(candidateRow);
        sb.Append('}');
        sb.Append(",\"evaluation_role\":\"user_intent\"");

        if (suggestionWinRate >= 0f)
        {
            sb.Append(",\"suggestion_win_rate\":");
            sb.Append(Mathf.Clamp01(suggestionWinRate).ToString("0.######", CultureInfo.InvariantCulture));
        }

        if (IsInBounds(recommendationRow, recommendationCol))
        {
            sb.Append(",\"recommended_move\":{\"x\":");
            sb.Append(recommendationCol);
            sb.Append(",\"y\":");
            sb.Append(recommendationRow);
            sb.Append('}');
        }

        sb.Append(",\"text\":");
        sb.Append(requestText ? "true" : "false");
        sb.Append('}');
        return sb.ToString();
    }

    private string BuildRapfiControlledExplanationJson(
        int currentPlayer,
        int candidateRow,
        int candidateCol,
        int recommendationRow,
        int recommendationCol,
        float recommendationWinRate,
        float candidateWinRate)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("{\"board\":");
        AppendRapfiBoardJson(sb);
        sb.Append(",\"current_player\":");
        sb.Append(currentPlayer);
        sb.Append(",\"size\":");
        sb.Append(boardSize);
        sb.Append(",\"candidate\":{\"x\":");
        sb.Append(candidateCol);
        sb.Append(",\"y\":");
        sb.Append(candidateRow);
        sb.Append('}');
        sb.Append(",\"recommended_move\":{\"x\":");
        sb.Append(recommendationCol);
        sb.Append(",\"y\":");
        sb.Append(recommendationRow);
        sb.Append('}');
        sb.Append(",\"recommendation_win_rate_pct\":");
        sb.Append((Mathf.Clamp01(recommendationWinRate) * 100f).ToString("0.###", CultureInfo.InvariantCulture));
        sb.Append(",\"candidate_win_rate_pct\":");
        sb.Append((Mathf.Clamp01(candidateWinRate) * 100f).ToString("0.###", CultureInfo.InvariantCulture));
        sb.Append(",\"controlled_scenario\":true}");
        return sb.ToString();
    }

    private void AppendRapfiBoardJson(StringBuilder sb)
    {
        sb.Append('[');

        for (int row = 0; row < boardSize; row++)
        {
            if (row > 0)
                sb.Append(',');

            sb.Append('[');
            for (int col = 0; col < boardSize; col++)
            {
                if (col > 0)
                    sb.Append(',');

                sb.Append(statelessBoard[ToIndex(row, col)]);
            }
            sb.Append(']');
        }

        sb.Append(']');
    }

    private void UpdateGameOver(int row, int col, int player)
    {
        if (HasNInRow(row, col, player))
        {
            statelessGameOver = true;
            statelessWinner = player;
            statelessEndReason = "five_in_row";
            return;
        }

        if (IsBoardFull())
        {
            statelessGameOver = true;
            statelessWinner = 0;
            statelessEndReason = "draw";
            return;
        }

        if (!IsWinStillPossibleForAnyPlayer())
        {
            statelessGameOver = true;
            statelessWinner = 0;
            statelessEndReason = "no_possible_five";
        }
    }

    private bool HasNInRow(int row, int col, int player)
    {
        return CountLine(row, col, 1, 0, player) >= nInRow ||
               CountLine(row, col, 0, 1, player) >= nInRow ||
               CountLine(row, col, 1, 1, player) >= nInRow ||
               CountLine(row, col, 1, -1, player) >= nInRow;
    }

    private bool HasNInRowOnBoard(int[] board, int player)
    {
        int[,] directions = { { 1, 0 }, { 0, 1 }, { 1, 1 }, { 1, -1 } };
        for (int row = 0; row < boardSize; row++)
        {
            for (int col = 0; col < boardSize; col++)
            {
                if (board[ToIndex(row, col)] != player)
                    continue;

                for (int direction = 0; direction < directions.GetLength(0); direction++)
                {
                    int endRow = row + directions[direction, 0] * (nInRow - 1);
                    int endCol = col + directions[direction, 1] * (nInRow - 1);
                    if (!IsInBounds(endRow, endCol))
                        continue;

                    bool complete = true;
                    for (int step = 1; step < nInRow; step++)
                    {
                        int checkRow = row + directions[direction, 0] * step;
                        int checkCol = col + directions[direction, 1] * step;
                        if (board[ToIndex(checkRow, checkCol)] != player)
                        {
                            complete = false;
                            break;
                        }
                    }

                    if (complete)
                        return true;
                }
            }
        }

        return false;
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

        while (IsInBounds(r, c))
        {
            if (statelessBoard[ToIndex(r, c)] != player)
                break;

            count++;
            r += dRow;
            c += dCol;
        }

        return count;
    }

    private bool IsBoardFull()
    {
        for (int i = 0; i < statelessBoard.Length; i++)
        {
            if (statelessBoard[i] == 0)
                return false;
        }

        return true;
    }

    private bool IsWinStillPossibleForAnyPlayer()
    {
        return HasPossibleNInRowWindow(humanPlayer) || HasPossibleNInRowWindow(aiPlayer);
    }

    private bool HasPossibleNInRowWindow(int player)
    {
        return HasPossibleNInRowWindow(player, 1, 0) ||
               HasPossibleNInRowWindow(player, 0, 1) ||
               HasPossibleNInRowWindow(player, 1, 1) ||
               HasPossibleNInRowWindow(player, 1, -1);
    }

    private bool HasPossibleNInRowWindow(int player, int dRow, int dCol)
    {
        for (int row = 0; row < boardSize; row++)
        {
            for (int col = 0; col < boardSize; col++)
            {
                if (IsPossibleNInRowWindow(row, col, dRow, dCol, player))
                    return true;
            }
        }

        return false;
    }

    private bool IsPossibleNInRowWindow(int row, int col, int dRow, int dCol, int player)
    {
        int endRow = row + dRow * (nInRow - 1);
        int endCol = col + dCol * (nInRow - 1);
        if (!IsInBounds(endRow, endCol))
            return false;

        for (int i = 0; i < nInRow; i++)
        {
            int cell = statelessBoard[ToIndex(row + dRow * i, col + dCol * i)];
            if (cell != 0 && cell != player)
                return false;
        }

        return true;
    }

    private int CountStatelessStones(int player)
    {
        EnsureStatelessBoard();
        int count = 0;
        for (int i = 0; i < statelessBoard.Length; i++)
        {
            if (statelessBoard[i] == player)
                count++;
        }

        return count;
    }

    private int CountOccupiedStatelessCells()
    {
        EnsureStatelessBoard();
        int count = 0;
        for (int i = 0; i < statelessBoard.Length; i++)
        {
            if (statelessBoard[i] != 0)
                count++;
        }

        return count;
    }

    private int GetLastStatelessMove()
    {
        if (statelessMoveHistory.Count == 0)
            return -1;

        return statelessMoveHistory[statelessMoveHistory.Count - 1];
    }

    private bool IsInBounds(int row, int col)
    {
        return row >= 0 && row < boardSize && col >= 0 && col < boardSize;
    }

    private int ToIndex(int row, int col)
    {
        return row * boardSize + col;
    }

    private string BuildUrl(string endpoint)
    {
        if (endpoint.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) &&
            serverUrl.EndsWith("/api", StringComparison.OrdinalIgnoreCase))
        {
            return serverUrl + endpoint.Substring(4);
        }

        return serverUrl + endpoint;
    }

    private void NormalizeServerUrl()
    {
        if (string.IsNullOrWhiteSpace(serverUrl))
            serverUrl = "http://127.0.0.1:5000";

        serverUrl = serverUrl.Trim().TrimEnd('/');
    }

    private void EnforceFixedBoardSize()
    {
        boardSize = FixedBoardSize;
    }

    private void ReportError(string error)
    {
        Debug.LogError(error);
        OnError?.Invoke(error);
    }
}
