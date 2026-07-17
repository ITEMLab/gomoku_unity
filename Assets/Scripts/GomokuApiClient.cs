using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public class GomokuApiClient : MonoBehaviour
{
    public const int FixedBoardSize = 12;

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

    public Action<BoardResponse> OnBoardUpdated;
    public Action<BoardResponse> OnHumanMoveUpdated;
    public Action<BoardResponse> OnAiMoveUpdated;
    public Action<SuggestionResponse> OnSuggestionReceived;
    public Action<ApiExchangeRecord> OnRawApiRequest;
    public Action<ApiExchangeRecord> OnRawApiResponse;
    public Action<string> OnError;
    public UndoRecord LastUndoRecord { get; private set; }

    private int[] statelessBoard;
    private bool statelessGameOver;
    private int statelessWinner;
    private string statelessEndReason = "";
    private bool statelessMoveRequesting;
    private bool statelessAiMoveQueued;
    private bool statelessSuggestionQueued;
    private int statelessRevision;
    private int apiRequestSequence;
    private readonly List<int> statelessMoveHistory = new List<int>();

    private void Awake()
    {
        EnforceFixedBoardSize();
        NormalizeServerUrl();
        EnsureStatelessBoard();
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
        public float top1_prob;
        public float margin;
        public float entropy_norm;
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
        public string endpoint;
        public string url;
        public string board_hash;
        public string request_json;
        public string response_raw;
        public long latency_ms;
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
        public float win_rate;
        public float candidate_win_rate;
        public float ai_win_rate;
        public float current_player_win_rate;
        public float confidence;
        public float uncertainty;
        public float advantage_margin;
        public RapfiTopMove[] top5;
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

    public void RequestSuggestion()
    {
        EnforceFixedBoardSize();

        if (apiMode == ApiMode.RapfiStateless)
        {
            if (!IsHumanTurn())
            {
                ReportError("[GomokuApiClient] Suggestion request ignored because the current board state is the AI turn.");
                return;
            }

            StartCoroutine(RequestRapfiMove(humanPlayer, false, null));
            return;
        }

        StartCoroutine(PostJson<SuggestionResponse>("/suggest", "{}", res =>
        {
            OnSuggestionReceived?.Invoke(res);
        }));
    }

    public void RequestMoveEvaluation(int row, int col, Action<SuggestionResponse> onSuccess, float suggestionWinRate = -1f, bool requestText = false)
    {
        EnforceFixedBoardSize();

        if (apiMode == ApiMode.RapfiStateless)
        {
            if (!IsHumanTurn())
            {
                ReportError("[GomokuApiClient] Move evaluation ignored because the current board state is the AI turn.");
                return;
            }

            StartCoroutine(EvaluateRapfiMove(row, col, onSuccess, suggestionWinRate, requestText));
            return;
        }

        ReportError("[GomokuApiClient] Move evaluation is only implemented for RapfiStateless mode.");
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
        statelessAiMoveQueued = false;
        statelessSuggestionQueued = false;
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
        yield return SyncRapfiConfig();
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

    private IEnumerator RequestRapfiMove(int currentPlayer, bool applyToBoard, Action<RapfiMoveResponse> onSuccess)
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
        statelessMoveRequesting = true;

        string json = BuildRapfiMoveJson(currentPlayer, applyToBoard ? "opponent" : "assistant");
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

    private IEnumerator EvaluateRapfiMove(int row, int col, Action<SuggestionResponse> onSuccess, float suggestionWinRate, bool requestText)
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
        string json = BuildRapfiEvaluateMoveJson(humanPlayer, row, col, suggestionWinRate, requestText);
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
            // app.py intentionally returns xai_text: null from /api/evaluate_move.
            // This endpoint evaluates numeric move data; a null text value is not a server error.
            HydrateRapfiResponseFromRawJson(response, responseText, warnIfXaiTextIsNull: false);
            onSuccess?.Invoke(CreateSuggestionResponse(response, row, col));
        });
    }

    private IEnumerator PostJsonRaw(string endpoint, string json, Action<string, ApiExchangeRecord> onSuccess)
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

        OnRawApiRequest?.Invoke(new ApiExchangeRecord
        {
            request_seq = requestSeq,
            request_id = requestId,
            participant_id = participantCode,
            session_no = sessionNo,
            endpoint = endpoint,
            url = url,
            board_hash = boardHash,
            request_json = json ?? string.Empty
        });

        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(json);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("X-Request-Id", requestId);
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
                ReportError($"API error at {url} ({request.responseCode}): {request.error}\n{body}");
                yield break;
            }

            string responseText = request.downloadHandler.text;
            ApiExchangeRecord responseRecord = new ApiExchangeRecord
            {
                request_seq = requestSeq,
                request_id = requestId,
                participant_id = participantCode,
                session_no = sessionNo,
                endpoint = endpoint,
                url = url,
                board_hash = boardHash,
                request_json = json ?? string.Empty,
                response_raw = responseText,
                latency_ms = latency.ElapsedMilliseconds
            };
            OnRawApiResponse?.Invoke(responseRecord);

            onSuccess?.Invoke(responseText, responseRecord);
        }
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
        statelessMoveRequesting = false;
        statelessAiMoveQueued = false;
        statelessSuggestionQueued = false;
        statelessMoveHistory.Clear();
        statelessRevision++;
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
            ai_label = "Rapfi",
            has_xai = true,
            model_type = "rapfi_stateless",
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
            top1_prob = response.confidence,
            margin = response.advantage_margin,
            entropy_norm = response.uncertainty,
            win_rate = response.win_rate,
            candidate_win_rate = response.candidate_win_rate,
            ai_win_rate = response.ai_win_rate,
            current_player_win_rate = response.current_player_win_rate,
            has_candidate_win_rate = response.has_candidate_win_rate,
            has_ai_win_rate = response.has_ai_win_rate,
            has_current_player_win_rate = response.has_current_player_win_rate,
            strength = response.mock_mode ? "mock" : "rapfi",
            delegate_ = false,
            has_xai = true,
            forced_type = "rapfi",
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

        if (TryExtractJsonFloatField(responseText, "candidate_win_rate", out float candidateWinRate))
        {
            response.candidate_win_rate = candidateWinRate;
            response.has_candidate_win_rate = true;
        }

        if (TryExtractJsonFloatField(responseText, "ai_win_rate", out float aiWinRate))
        {
            response.ai_win_rate = aiWinRate;
            response.has_ai_win_rate = true;
        }

        if (TryExtractJsonFloatField(responseText, "current_player_win_rate", out float currentPlayerWinRate))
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

    private string BuildRapfiMoveJson(int currentPlayer, string aiRole)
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
        sb.Append('}');
        return sb.ToString();
    }

    private string BuildRapfiEvaluateMoveJson(int currentPlayer, int candidateRow, int candidateCol, float suggestionWinRate, bool requestText)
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

        if (suggestionWinRate >= 0f)
        {
            sb.Append(",\"suggestion_win_rate\":");
            sb.Append(Mathf.Clamp01(suggestionWinRate).ToString("0.######", CultureInfo.InvariantCulture));
        }

        sb.Append(",\"text\":");
        sb.Append(requestText ? "true" : "false");
        sb.Append('}');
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
