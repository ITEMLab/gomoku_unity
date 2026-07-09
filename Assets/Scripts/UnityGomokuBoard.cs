using System.Collections.Generic;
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

    private GameObject suggestionMarker;
    private GameObject opponentLastMoveMarker;
    private int[] localBoard;
    private int localCurrentPlayer = 1;
    private bool localGameOver;
    private int localLastMove = -1;
    private readonly List<int> localMoveHistory = new List<int>();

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
        if (useApi && api != null)
        {
            api.HumanMove(row, col);
            return;
        }

        PlaceLocalStone(row, col);
    }

    public void RequestSuggestion()
    {
        if (useApi && api != null)
        {
            api.RequestSuggestion();
        }
    }

    public void RequestMoveEvaluation(int row, int col, System.Action<GomokuApiClient.SuggestionResponse> onSuccess, float suggestionWinRate = -1f, bool requestText = false)
    {
        if (useApi && api != null)
            api.RequestMoveEvaluation(row, col, onSuccess, suggestionWinRate, requestText);
    }

    public bool IsHumanTurn
    {
        get
        {
            if (useApi && api != null)
                return api.IsHumanTurn();

            return true;
        }
    }

    public bool TryUndoLastMove()
    {
        ClearSuggestionMarker();

        if (useApi && api != null)
        {
            bool undone = api.TryUndoLastMove();
            if (undone)
            {
                gameStatus = "Playing";
                SetResultPopup(false, "");
            }

            return undone;
        }

        return TryUndoLocalLastMove();
    }

    public void NewGame()
    {
        gameStatus = "Playing";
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

    public void NewLocalGame()
    {
        EnsureLocalBoard();
        System.Array.Clear(localBoard, 0, localBoard.Length);
        localCurrentPlayer = 1;
        localGameOver = false;
        localLastMove = -1;
        localMoveHistory.Clear();
        gameStatus = "Playing";
        ClearOpponentLastMoveMarker();
        SetResultPopup(false, "");
        RenderLocalBoard();
    }

    private void RenderBoard(GomokuApiClient.BoardResponse res)
    {
        if (res.board == null)
            return;

        ApplyBoardSize(FixedBoardSize);
        ClearStones();

        gameStatus = FormatGameStatus(res.game_over, res.winner);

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
        if (!showApiSuggestionMarker || aiSuggestionPrefab == null || stonesParent == null)
        {
            ClearSuggestionMarker();
            return;
        }

        ClearSuggestionMarker();

        suggestionMarker = Instantiate(aiSuggestionPrefab, stonesParent);
        RectTransform rt = suggestionMarker.GetComponent<RectTransform>();
        rt.anchoredPosition = CellToAnchoredPosition(res.row, res.col);

        Debug.Log($"AI suggestion: row={res.row}, col={res.col}, win_rate={res.win_rate}");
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
            SetResultPopup(true, localCurrentPlayer == 1 ? "You Win!" : "AI Win!");
            Debug.Log($"[Gomoku] {gameStatus}.");
            return;
        }

        localCurrentPlayer = localCurrentPlayer == 1 ? 2 : 1;
    }

    private bool TryUndoLocalLastMove()
    {
        EnsureLocalBoard();
        if (localMoveHistory.Count == 0)
            return false;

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
        SetResultPopup(false, "");
        RenderLocalBoard();
        return true;
    }

    private void RenderLocalBoard()
    {
        ClearStones();

        if (localBoard == null)
            return;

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
