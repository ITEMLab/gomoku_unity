using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public class CircleGraphic : MaskableGraphic
{
    [Range(12, 128)]
    public int segments = 64;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = rectTransform.rect;

        Vector2 center = rect.center;
        float radiusX = rect.width * 0.5f;
        float radiusY = rect.height * 0.5f;

        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = color;

        vertex.position = center;
        vh.AddVert(vertex);

        for (int i = 0; i <= segments; i++)
        {
            float angle = 2f * Mathf.PI * i / segments;

            float x = center.x + Mathf.Cos(angle) * radiusX;
            float y = center.y + Mathf.Sin(angle) * radiusY;

            vertex.position = new Vector2(x, y);
            vh.AddVert(vertex);
        }

        for (int i = 1; i <= segments; i++)
        {
            vh.AddTriangle(0, i, i + 1);
        }
    }

    protected override void OnValidate()
    {
        base.OnValidate();
        SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        SetVerticesDirty();
    }
}

[RequireComponent(typeof(CanvasRenderer))]
public class RingGraphic : MaskableGraphic
{
    [Range(12, 128)] public int segments = 64;
    [Range(1f, 20f)] public float thickness = 5f;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = rectTransform.rect;
        Vector2 center = rect.center;
        float outerRadiusX = Mathf.Max(0f, rect.width * 0.5f);
        float outerRadiusY = Mathf.Max(0f, rect.height * 0.5f);
        float innerRadiusX = Mathf.Max(0f, outerRadiusX - Mathf.Max(1f, thickness));
        float innerRadiusY = Mathf.Max(0f, outerRadiusY - Mathf.Max(1f, thickness));
        int count = Mathf.Max(12, segments);

        for (int i = 0; i < count; i++)
        {
            float a0 = Mathf.PI * 2f * i / count;
            float a1 = Mathf.PI * 2f * (i + 1) / count;
            int start = vh.currentVertCount;
            AddVertex(vh, center + EllipsePoint(innerRadiusX, innerRadiusY, a0));
            AddVertex(vh, center + EllipsePoint(outerRadiusX, outerRadiusY, a0));
            AddVertex(vh, center + EllipsePoint(outerRadiusX, outerRadiusY, a1));
            AddVertex(vh, center + EllipsePoint(innerRadiusX, innerRadiusY, a1));
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }

    private static Vector2 EllipsePoint(float radiusX, float radiusY, float angle)
    {
        return new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
    }

    private void AddVertex(VertexHelper vh, Vector2 position)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = color;
        vertex.position = position;
        vh.AddVert(vertex);
    }

    protected override void OnValidate()
    {
        base.OnValidate();
        SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        SetVerticesDirty();
    }
}

[RequireComponent(typeof(CanvasRenderer))]
public class ArrowGraphic : MaskableGraphic
{
    public float shaftThickness = 12f;
    public float headLength = 36f;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = rectTransform.rect;
        float left = rect.xMin;
        float right = rect.xMax;
        float headBase = Mathf.Max(left, right - Mathf.Max(1f, headLength));
        float shaftHalf = Mathf.Min(rect.height * 0.5f, Mathf.Max(1f, shaftThickness) * 0.5f);
        float headHalf = rect.height * 0.5f;

        AddQuad(vh,
            new Vector2(left, -shaftHalf),
            new Vector2(headBase, -shaftHalf),
            new Vector2(headBase, shaftHalf),
            new Vector2(left, shaftHalf));

        AddTriangle(vh,
            new Vector2(headBase, -headHalf),
            new Vector2(right, 0f),
            new Vector2(headBase, headHalf));
    }

    private void AddQuad(VertexHelper vh, Vector2 bottomLeft, Vector2 bottomRight, Vector2 topRight, Vector2 topLeft)
    {
        int start = vh.currentVertCount;
        AddVertex(vh, bottomLeft);
        AddVertex(vh, bottomRight);
        AddVertex(vh, topRight);
        AddVertex(vh, topLeft);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start, start + 2, start + 3);
    }

    private void AddTriangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c)
    {
        int start = vh.currentVertCount;
        AddVertex(vh, a);
        AddVertex(vh, b);
        AddVertex(vh, c);
        vh.AddTriangle(start, start + 1, start + 2);
    }

    private void AddVertex(VertexHelper vh, Vector2 position)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = color;
        vertex.position = position;
        vh.AddVert(vertex);
    }

    protected override void OnValidate()
    {
        base.OnValidate();
        SetVerticesDirty();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        SetVerticesDirty();
    }
}
