using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways]
public class GomokuGridDrawer : MonoBehaviour
{
    private const int FixedBoardSize = GomokuApiClient.FixedBoardSize;

    [Header("Board")]
    public RectTransform boardRect;
    public RectTransform lineParent;

    [Header("Grid Settings")]
    public int boardSize = FixedBoardSize;
    public float lineThickness = 3f;
    public Color lineColor = Color.black;

#if UNITY_EDITOR
    private bool editorDrawQueued;
#endif

    private void OnEnable()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            QueueEditorDraw();
            return;
        }
#endif

        DrawGrid();
    }

    private void OnValidate()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            QueueEditorDraw();
            return;
        }
#endif

        DrawGrid();
    }

#if UNITY_EDITOR
    private void QueueEditorDraw()
    {
        if (editorDrawQueued)
            return;

        editorDrawQueued = true;
        EditorApplication.delayCall += () =>
        {
            editorDrawQueued = false;
            if (this != null)
                DrawGrid();
        };
    }
#endif

    public void DrawGrid()
    {
        if (boardRect == null || lineParent == null)
            return;

        boardSize = FixedBoardSize;

        ClearOldLines();

        float width = boardRect.rect.width;
        float height = boardRect.rect.height;

        for (int i = 0; i < boardSize; i++)
        {
            float t = i / (float)(boardSize - 1);

            float x = Mathf.Lerp(-width / 2f, width / 2f, t);
            float y = Mathf.Lerp(-height / 2f, height / 2f, t);

            CreateVerticalLine(x, height);
            CreateHorizontalLine(y, width);
        }
    }

    private void CreateVerticalLine(float x, float height)
    {
        GameObject line = new GameObject("VerticalLine", typeof(RectTransform), typeof(Image));
        line.transform.SetParent(lineParent, false);

        RectTransform rt = line.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, 0);
        rt.sizeDelta = new Vector2(lineThickness, height);

        Image image = line.GetComponent<Image>();
        image.color = lineColor;
    }

    private void CreateHorizontalLine(float y, float width)
    {
        GameObject line = new GameObject("HorizontalLine", typeof(RectTransform), typeof(Image));
        line.transform.SetParent(lineParent, false);

        RectTransform rt = line.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0, y);
        rt.sizeDelta = new Vector2(width, lineThickness);

        Image image = line.GetComponent<Image>();
        image.color = lineColor;
    }

    private void ClearOldLines()
    {
        if (lineParent == null)
            return;

        for (int i = lineParent.childCount - 1; i >= 0; i--)
        {
            if (Application.isPlaying)
            {
                Destroy(lineParent.GetChild(i).gameObject);
            }
            else
            {
                DestroyImmediate(lineParent.GetChild(i).gameObject);
            }
        }
    }
}
