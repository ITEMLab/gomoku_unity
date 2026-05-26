using UnityEngine;
using UnityEngine.UI;

public class UnityGomokuBoard : MonoBehaviour
{
    [Header("API")]
    public GomokuApiClient api;
    public bool useApi = false;

    [Header("Board")]
    public RectTransform boardRect;
    public RectTransform stonesParent;
    public RectTransform previewStone;
    public GameObject resultPopup;
    public Text resultPopupText;

    [Header("Prefabs")]
    public GameObject blackStonePrefab;
    public GameObject whiteStonePrefab;
    public GameObject aiSuggestionPrefab;

    [Header("Settings")]
    public int boardSize = 8;
    public bool localAiMove = false;
    public bool resetOnStart = true;
    public string gameStatus = "Playing";

    private GameObject suggestionMarker;
    private int[] localBoard;
    private int localCurrentPlayer = 1;
    private bool localGameOver;

    void Start()
    {
        if (api != null)
        {
            api.OnBoardUpdated += RenderBoard;
            api.OnSuggestionReceived += RenderSuggestion;
            api.boardSize = boardSize;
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

    public void NewGame()
    {
        gameStatus = "Playing";
        SetResultPopup(false, "");
        if (previewStone != null)
            previewStone.gameObject.SetActive(false);

        if (useApi && api != null)
        {
            api.boardSize = boardSize;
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
        gameStatus = "Playing";
        SetResultPopup(false, "");
        RenderLocalBoard();
    }

    private void RenderBoard(GomokuApiClient.BoardResponse res)
    {
        ClearStones();

        if (res.board == null)
            return;

        if (res.cols > 1)
            boardSize = res.cols;

        gameStatus = FormatGameStatus(res.game_over, res.winner);

        for (int i = 0; i < res.board.Length; i++)
        {
            int value = res.board[i];

            if (value == 0)
                continue;

            int row = i / boardSize;
            int col = i % boardSize;

            GameObject prefab = value == 1 ? blackStonePrefab : whiteStonePrefab;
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
    }

    private void RenderSuggestion(GomokuApiClient.SuggestionResponse res)
    {
        if (aiSuggestionPrefab == null)
            return;

        if (suggestionMarker != null)
            Destroy(suggestionMarker);

        suggestionMarker = Instantiate(aiSuggestionPrefab, stonesParent);
        RectTransform rt = suggestionMarker.GetComponent<RectTransform>();
        rt.anchoredPosition = CellToAnchoredPosition(res.row, res.col);

        Debug.Log($"AI suggestion: row={res.row}, col={res.col}, win_rate={res.win_rate}");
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
    }

    private string FormatGameStatus(bool gameOver, int winner)
    {
        if (!gameOver)
            return "Playing";

        if (winner == 1)
            return "Human wins";

        if (winner == 2)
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
