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

        float radiusX = rect.width * 0.5f;
        float radiusY = rect.height * 0.5f;

        UIVertex vertex = UIVertex.simpleVert;
        vertex.color = color;

        vertex.position = Vector2.zero;
        vh.AddVert(vertex);

        for (int i = 0; i <= segments; i++)
        {
            float angle = 2f * Mathf.PI * i / segments;

            float x = Mathf.Cos(angle) * radiusX;
            float y = Mathf.Sin(angle) * radiusY;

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