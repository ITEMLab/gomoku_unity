using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

public class GomokuApiClient : MonoBehaviour
{
    [Header("Server")]
    public string serverUrl = "http://163.180.160.225:5000";

    [Header("Game")]
    public int boardSize = 9;
    public int playout = 400;

    public Action<BoardResponse> OnBoardUpdated;
    public Action<BoardResponse> OnHumanMoveUpdated;
    public Action<BoardResponse> OnAiMoveUpdated;
    public Action<SuggestionResponse> OnSuggestionReceived;
    public Action<string> OnError;

    private void Awake()
    {
        NormalizeServerUrl();
    }

    private void OnValidate()
    {
        NormalizeServerUrl();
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
        public int move;
        public int row;
        public int col;
        public float top1_prob;
        public float margin;
        public float entropy_norm;
        public float win_rate;
        public string strength;
        public bool delegate_;
        public bool has_xai;
        public string forced_type;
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

    public void NewGame()
    {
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
        StartCoroutine(PostJson<SuggestionResponse>("/suggest", "{}", res =>
        {
            OnSuggestionReceived?.Invoke(res);
        }));
    }

    public void HumanMove(int row, int col)
    {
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

    public void AiMove()
    {
        StartCoroutine(PostJson<BoardResponse>("/ai_move", "{}", res =>
        {
            OnBoardUpdated?.Invoke(res);
            OnAiMoveUpdated?.Invoke(res);
        }));
    }

    private IEnumerator PostJson<T>(string endpoint, string json, Action<T> onSuccess)
    {
        NormalizeServerUrl();
        string url = serverUrl + endpoint;

        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(json);
            request.uploadHandler = new UploadHandlerRaw(bodyRaw);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");

            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                string body = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                string error = $"API error at {url} ({request.responseCode}): {request.error}\n{body}";
                Debug.LogError(error);
                OnError?.Invoke(error);
                yield break;
            }

            string responseText = request.downloadHandler.text;
            T response = JsonUtility.FromJson<T>(responseText);
            onSuccess?.Invoke(response);
        }
    }

    private void NormalizeServerUrl()
    {
        if (string.IsNullOrWhiteSpace(serverUrl))
            serverUrl = "http://163.180.160.225:5000";

        serverUrl = serverUrl.Trim().TrimEnd('/');

        if (serverUrl.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
            serverUrl = "http://127.0.0.1" + serverUrl.Substring("http://localhost".Length);

        if (serverUrl.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase))
            serverUrl = "http://163.180.160.225" + serverUrl.Substring("http://127.0.0.1".Length);
    }
}
