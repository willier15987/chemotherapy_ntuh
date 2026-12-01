using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 布料物理（Unity Cloth）的共用設定，供抹布（RuntimeModelInstaller）與隔離衣（PpeDonningInstaller）使用。
/// Cloth 必須掛在 SkinnedMeshRenderer 上、網格要可讀，且外觀物件的世界縮放要等比（否則模擬會變形），
/// 所以這裡另存一份公尺單位的網格資產。每個布料頂點的 maxDistance（能離開原形狀多遠，0 = 固定）由呼叫端的規則決定。
/// 執行期由 HeldClothVisual 只在手持時開啟模擬。
/// </summary>
public static class ClothSetup
{
    /// <summary>把 source 套上 bake 矩陣後存成可讀網格資產；已存在就原地更新（保留 GUID，場景引用不斷）。</summary>
    public static Mesh MeshAsset(Mesh source, Matrix4x4 bake, string path, string name, Action<Mesh> process = null)
    {
        var mesh = Object.Instantiate(source);
        mesh.name = name;
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var normalMatrix = bake.inverse.transpose;
        for (int i = 0; i < vertices.Length; i++) vertices[i] = bake.MultiplyPoint3x4(vertices[i]);
        for (int i = 0; i < normals.Length; i++) normals[i] = normalMatrix.MultiplyVector(normals[i]).normalized;
        mesh.vertices = vertices;
        mesh.normals = normals;
        process?.Invoke(mesh);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();

        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        // 不用 EditorUtility.CopySerialized：頂點數改變時它只換掉序列化資料，已上傳的 GPU 緩衝不會更新，
        // 索引對到舊頂點，畫出一團亂三角形（2026-11-12 隔離衣重做後整件看不到就是這個原因）。用 Mesh API 重新寫入。
        CopyMesh(mesh, existing);
        existing.name = name;
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(mesh);
        return existing;
    }

    private static void CopyMesh(Mesh source, Mesh target)
    {
        target.Clear();
        target.indexFormat = source.indexFormat;
        target.vertices = source.vertices;
        target.normals = source.normals;
        target.tangents = source.tangents;
        if (source.colors.Length > 0) target.colors = source.colors;
        var uvs = new System.Collections.Generic.List<Vector4>();
        for (int channel = 0; channel < 8; channel++)
        {
            source.GetUVs(channel, uvs);
            if (uvs.Count > 0) target.SetUVs(channel, uvs);
        }
        target.subMeshCount = source.subMeshCount;
        for (int i = 0; i < source.subMeshCount; i++)
            target.SetIndices(source.GetIndices(i), source.GetTopology(i), i);
        target.RecalculateBounds();
    }

    /// <summary>GLB 匯入的網格預設不可讀（模型安裝工具會關閉 Read/Write），讀不到時暫時打開重新匯入。</summary>
    public static GameObject ReadableModel(string glbPath)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
        var filter = model.GetComponentInChildren<MeshFilter>(true);
        if (filter.sharedMesh.isReadable) return model;
        var importer = AssetImporter.GetAtPath(glbPath);
        var settings = new SerializedObject(importer);
        settings.FindProperty("_readWriteEnabled").boolValue = true;
        settings.ApplyModifiedPropertiesWithoutUndo();
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
    }

    /// <summary>
    /// 把 go 的外觀換成 SkinnedMeshRenderer＋Cloth（先移除 MeshFilter／MeshRenderer）。
    /// maxDistance(頂點本地座標) 回傳該頂點能離開原形狀的距離（公尺）。
    /// </summary>
    public static Cloth Setup(GameObject go, Mesh mesh, Material[] materials, Bounds localBounds,
                              Func<Vector3, float> maxDistance, float bendingStiffness, float damping)
    {
        var filter = go.GetComponent<MeshFilter>();
        var renderer = go.GetComponent<MeshRenderer>();
        if (renderer != null) Object.DestroyImmediate(renderer);
        if (filter != null) Object.DestroyImmediate(filter);

        var cloth = go.GetComponent<Cloth>();
        if (cloth != null) Object.DestroyImmediate(cloth);
        var skinned = go.GetComponent<SkinnedMeshRenderer>();
        if (skinned == null) skinned = go.AddComponent<SkinnedMeshRenderer>();
        skinned.sharedMesh = mesh;
        skinned.sharedMaterials = materials;
        skinned.localBounds = localBounds;
        skinned.updateWhenOffscreen = false;

        cloth = go.AddComponent<Cloth>();
        cloth.useGravity = true;
        cloth.stretchingStiffness = 1f;
        cloth.bendingStiffness = bendingStiffness;
        cloth.damping = damping;
        cloth.useTethers = true;
        cloth.worldVelocityScale = 0.5f;
        cloth.worldAccelerationScale = 0.8f;
        cloth.friction = 0.5f;
        cloth.sleepThreshold = 0.05f;

        var vertices = cloth.vertices;
        var coefficients = cloth.coefficients;
        for (int i = 0; i < coefficients.Length; i++)
        {
            coefficients[i].maxDistance = maxDistance(vertices[i]);
            coefficients[i].collisionSphereDistance = float.MaxValue;
        }
        cloth.coefficients = coefficients;
        cloth.enabled = false;   // 執行期由 HeldClothVisual 在手持時開啟
        return cloth;
    }

    /// <summary>
    /// 把網格裡互不相連的片（依位置焊接後以三角形相連判斷）沿 Y 軸錯開：依各片平均高度由低到高，
    /// 每往上一片多墊高 spacing。2026-11-12 摺疊抹布是 5 片層疊的布，幾片的底面高度完全相同，
    /// 重疊處互相搶深度，邊緣出現黑線、閃爍（使用者回報破圖、建議讓五片散開）。回傳片數。
    /// </summary>
    public static int SpreadIslands(Mesh mesh, float spacing)
    {
        var vertices = mesh.vertices;
        int n = vertices.Length;
        var parent = new int[n];
        for (int i = 0; i < n; i++) parent[i] = i;
        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        void Union(int a, int b) => parent[Root(a)] = Root(b);

        // 位置在 0.01 mm 內視為同一點（匯入時接縫處拆開的頂點座標不一定完全相等）
        var first = new System.Collections.Generic.Dictionary<Vector3Int, int>();
        for (int i = 0; i < n; i++)
        {
            var key = Vector3Int.RoundToInt(vertices[i] * 1e5f);
            if (first.TryGetValue(key, out int j)) Union(i, j);
            else first[key] = i;
        }
        var triangles = mesh.triangles;
        for (int t = 0; t < triangles.Length; t += 3)
        {
            Union(triangles[t], triangles[t + 1]);
            Union(triangles[t + 1], triangles[t + 2]);
        }

        var sum = new System.Collections.Generic.Dictionary<int, Vector2>();   // root -> (Σy, count)
        for (int i = 0; i < n; i++)
        {
            int r = Root(i);
            sum.TryGetValue(r, out var s);
            sum[r] = new Vector2(s.x + vertices[i].y, s.y + 1f);
        }
        var order = new System.Collections.Generic.List<int>(sum.Keys);
        order.Sort((a, b) => (sum[a].x / sum[a].y).CompareTo(sum[b].x / sum[b].y));
        var lift = new System.Collections.Generic.Dictionary<int, float>();
        for (int k = 0; k < order.Count; k++) lift[order[k]] = k * spacing;
        for (int i = 0; i < n; i++) vertices[i].y += lift[Root(i)];
        mesh.vertices = vertices;
        mesh.RecalculateBounds();
        return order.Count;
    }

    public static float Smoothstep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}
