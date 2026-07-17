using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public class DashedCircleGraphic : MaskableGraphic
{
    [Range(8, 32)] public int dashCount = 14;
    [Range(1f, 12f)] public float thickness = 4f;
    [Range(0.2f, 0.9f)] public float dashFill = 0.58f;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect rect = rectTransform.rect;
        Vector2 center = rect.center;
        float outerRadiusX = Mathf.Max(0f, rect.width * 0.5f);
        float outerRadiusY = Mathf.Max(0f, rect.height * 0.5f);
        float innerRadiusX = Mathf.Max(0f, outerRadiusX - thickness);
        float innerRadiusY = Mathf.Max(0f, outerRadiusY - thickness);
        int count = Mathf.Max(3, dashCount);
        float step = Mathf.PI * 2f / count;
        float halfDash = step * Mathf.Clamp01(dashFill) * 0.5f;

        for (int i = 0; i < count; i++)
        {
            float centerAngle = i * step;
            float startAngle = centerAngle - halfDash;
            float endAngle = centerAngle + halfDash;
            int start = vh.currentVertCount;

            AddVertex(vh, center + EllipsePoint(innerRadiusX, innerRadiusY, startAngle));
            AddVertex(vh, center + EllipsePoint(outerRadiusX, outerRadiusY, startAngle));
            AddVertex(vh, center + EllipsePoint(outerRadiusX, outerRadiusY, endAngle));
            AddVertex(vh, center + EllipsePoint(innerRadiusX, innerRadiusY, endAngle));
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
