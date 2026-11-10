using UnityEngine;

public class LiquidController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Renderer liquidRenderer;
    [SerializeField] private MeshFilter liquidMeshFilter;

    [Header("Fill")]
    [Range(0f, 1f)]
    [SerializeField] private float fillPercent = 0.5f;

    [Header("Debug")]
    [SerializeField] private bool updateEveryFrame = true;

    private MaterialPropertyBlock propertyBlock;

    private static readonly int FillHeightID = Shader.PropertyToID("_FillHeight");

    private void Awake()
    {
        if (liquidRenderer == null)
            liquidRenderer = GetComponentInChildren<Renderer>();

        if (liquidMeshFilter == null)
            liquidMeshFilter = liquidRenderer.GetComponent<MeshFilter>();

        propertyBlock = new MaterialPropertyBlock();
    }

    private void Update()
    {
        if (updateEveryFrame)
        {
            UpdateLiquid();
        }
    }

    public void SetFillPercent(float value)
    {
        fillPercent = Mathf.Clamp01(value);
        UpdateLiquid();
    }

    public void AddFill(float value)
    {
        fillPercent = Mathf.Clamp01(fillPercent + value);
        UpdateLiquid();
    }

    private void UpdateLiquid()
    {
        if (liquidRenderer == null || liquidMeshFilter == null || liquidMeshFilter.sharedMesh == null)
            return;

        Bounds localBounds = liquidMeshFilter.sharedMesh.bounds;
        Transform liquidTransform = liquidRenderer.transform;

        Vector3 min = localBounds.min;
        Vector3 max = localBounds.max;

        Vector3[] corners =
        {
            new Vector3(min.x, min.y, min.z),
            new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z),
            new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, min.z),
            new Vector3(max.x, max.y, max.z)
        };

        float minWorldY = float.PositiveInfinity;
        float maxWorldY = float.NegativeInfinity;

        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 worldCorner = liquidTransform.TransformPoint(corners[i]);
            float worldY = worldCorner.y;

            if (worldY < minWorldY)
                minWorldY = worldY;

            if (worldY > maxWorldY)
                maxWorldY = worldY;
        }

        float fillHeight = Mathf.Lerp(minWorldY, maxWorldY, fillPercent);

        liquidRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetFloat(FillHeightID, fillHeight);
        liquidRenderer.SetPropertyBlock(propertyBlock);
    }
}