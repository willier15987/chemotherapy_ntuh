using System;
using System.Collections.Generic;
using System.Linq;
using Ace.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 2026-11-18 漂白錠罐換成使用者提供的模型（Models/prepare_bleach_bottle.py → Optimized/BleachTabletBottle.glb，
/// 院內實際標籤），並把倒出漂白錠的特效改成一顆顆立體錠片掉落。
/// 只換外觀與特效，原地替換：不動器材箱與其他器材（擺位由 SupplyBoxLayout 負責）。
/// 可重複執行。
/// </summary>
public static class BleachBottleInstaller
{
    private const string Models = "Assets/Ace/Models/Optimized/";
    private const string Materials = "Assets/Ace/Mat/RuntimeModels/";
    private const string TabletMeshPath = Models + "BleachTablet.asset";

    // 標籤「漂白錠 7 顆（2.5g）泡 500ml 清水」：倒一次掉 7 顆。2.5 g 二氯異氰尿酸鈉錠約直徑 2 cm、厚 5～6 mm
    private const int TabletCount = 7;
    private const float TabletInterval = 0.16f;
    private const float TabletDiameter = 0.02f;
    // 錠片網格直徑 1、厚 0.28（乘上粒子大小 0.02 → 厚 5.6 mm）
    private const float TabletThickness = 0.28f;
    // 發射點在瓶蓋頂外 1.5 cm：傾斜超過 100°（PourableBottle 門檻）時錠片一路都在瓶口平面外側，不會撞到罐子自己的碰撞體就消失
    private const float EmitOffset = 0.015f;

    private static GameObject Find(string name) => Resources.FindObjectsOfTypeAll<GameObject>()
        .First(g => g.scene.IsValid() && g.name == name);

    private static Bounds BoundsOf(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>(true)
            .Where(r => r.enabled && r is not ParticleSystemRenderer).ToArray();
        var b = renderers[0].bounds;
        foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
        return b;
    }

    [MenuItem("Tools/Ace/Install Bleach Tablet Bottle")]
    public static void InstallMenu()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        Install(Find("bleach"));
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[BleachBottleInstaller] Bleach tablet bottle and tablet effect installed.");
    }

    public static void Install(GameObject bleach)
    {
        var root = bleach.transform;
        var box = bleach.GetComponent<BoxCollider>();
        var old = box.bounds;
        var bottom = new Vector3(old.center.x, old.min.y, old.center.z);

        // 放到漂白錠放置區時會套用放置區角度（偏航 0），以這個角度讓「漂白錠 勿食」骷髏框朝東（警戒區內的學員）；
        // 箱子裡也先轉成同角度，開場就看得到
        root.rotation = Quaternion.identity;
        var oldVisual = root.Find("RuntimeVisual");
        if (oldVisual != null) Object.DestroyImmediate(oldVisual.gameObject);

        ConfigureImport();
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Models + "BleachTabletBottle.glb")
            ?? throw new InvalidOperationException("Missing " + Models + "BleachTabletBottle.glb (run Models/prepare_bleach_bottle.py)");
        var visual = new GameObject("RuntimeVisual").transform;
        visual.SetParent(root, false);
        var s = root.lossyScale;
        visual.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        // 模型 +Z 是骷髏框（prepare_bleach_bottle.py 轉到 Blender -Y），轉向世界 +X
        visual.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
        var model = Object.Instantiate(source, visual, false);
        model.name = "Model";
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        var b = BoundsOf(visual.gameObject);
        visual.position += bottom - new Vector3(b.center.x, b.min.y, b.center.z);
        b = BoundsOf(visual.gameObject);
        FitCollider(box, b);

        // 倒出點（射線起點）＝瓶蓋頂中心。top 身上的膠囊碰撞體是舊藥罐瓶蓋的形狀，移過來會凸出新瓶蓋 1.3 cm，
        // 錠片一出來就撞到它消失；新瓶蓋已包在根物件的 BoxCollider 裡，關掉
        var capTop = new Vector3(b.center.x, b.max.y, b.center.z);
        var tip = root.Find("top");
        tip.position = capTop;
        foreach (var c in tip.GetComponents<Collider>()) c.enabled = false;
        InstallTabletParticles(bleach, capTop);
    }

    private static void FitCollider(BoxCollider collider, Bounds world)
    {
        var t = collider.transform;
        var local = new Bounds(t.InverseTransformPoint(world.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
            local.Encapsulate(t.InverseTransformPoint(world.center + Vector3.Scale(world.extents,
                new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        collider.center = local.center;
        collider.size = local.size;
    }

    /// <summary>同其他執行期模型：關閉讀寫、GPU instancing、貼圖壓縮。</summary>
    private static void ConfigureImport()
    {
        var importer = AssetImporter.GetAtPath(Models + "BleachTabletBottle.glb");
        if (importer == null) return;
        var settings = new SerializedObject(importer);
        settings.FindProperty("_readWriteEnabled").boolValue = false;
        settings.FindProperty("_texturesReadWriteEnabled").boolValue = false;
        settings.FindProperty("_enableGpuInstancing").boolValue = true;
        settings.FindProperty("_textureCompression").intValue = 50;
        if (settings.ApplyModifiedPropertiesWithoutUndo()) importer.SaveAndReimport();
    }

    /// <summary>
    /// 原本是一片白色方形看板粒子往下飄（看不出是什麼）。改成網格粒子：白色圓角錠片，隨機翻滾、受重力自由落下，
    /// 每次傾倒依序掉 7 顆；碰到任何碰撞體（倒準時是水瓶）就消失，看起來像掉進瓶裡。
    /// </summary>
    private static void InstallTabletParticles(GameObject bleach, Vector3 capTop)
    {
        var root = bleach.transform;
        var pourable = bleach.GetComponent<PourableBottle>();
        var so = new SerializedObject(pourable);
        var oldParticles = so.FindProperty("pourParticles").objectReferenceValue as ParticleSystem;
        if (oldParticles != null) Object.DestroyImmediate(oldParticles.gameObject);
        var existing = root.Find("TabletParticles");
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        var go = new GameObject("TabletParticles");
        go.transform.SetParent(root, false);
        var s = root.lossyScale;
        go.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        go.transform.position = capTop + root.up * EmitOffset;
        // 發射方向（粒子系統 +Z）＝罐子的上方（瓶口朝向）
        go.transform.rotation = Quaternion.LookRotation(root.up, -root.forward);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = TabletCount * TabletInterval + 0.2f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = 1.5f;
        // 錠片是從瓶口滑出來，出口速度低；太快（0.18～0.32）會往前飛 4 cm、掉到瓶子外面，和「瓶口正下方對準」的判定不一致
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        main.startSize = new ParticleSystem.MinMaxCurve(TabletDiameter * 0.95f, TabletDiameter * 1.05f);
        main.startRotation3D = true;
        var anyAngle = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
        main.startRotationX = anyAngle;
        main.startRotationY = anyAngle;
        main.startRotationZ = anyAngle;
        main.startColor = Color.white;
        main.gravityModifier = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        // 錠片大小、速度用世界單位，不受罐子的 0.07 縮放影響
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.maxParticles = TabletCount * 2;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1, 1, TabletCount, TabletInterval) });

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 8f;
        shape.radius = 0.006f;
        shape.radiusThickness = 1f;

        // 翻滾：三軸各自隨機角速度（弧度／秒）
        var spin = ps.rotationOverLifetime;
        spin.enabled = true;
        spin.separateAxes = true;
        var spinRange = new ParticleSystem.MinMaxCurve(-9f, 9f);
        spin.x = spinRange;
        spin.y = spinRange;
        spin.z = spinRange;

        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.quality = ParticleSystemCollisionQuality.High;
        collision.lifetimeLoss = 1f;
        collision.bounce = 0f;
        collision.radiusScale = 0.5f;
        collision.enableDynamicColliders = true;
        collision.collidesWith = Physics.DefaultRaycastLayers & ~(1 << LayerMask.NameToLayer("UI")) & ~(1 << LayerMask.NameToLayer("Overlay UI"));

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = TabletMesh();
        renderer.alignment = ParticleSystemRenderSpace.World;
        renderer.sharedMaterial = TabletMaterial();
        renderer.enableGPUInstancing = true;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        so.FindProperty("pourParticles").objectReferenceValue = ps;
        so.ApplyModifiedProperties();
    }

    private static Material TabletMaterial()
    {
        var path = Materials + "BleachTablet.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        // 白色、微光澤的壓錠表面
        mat.SetColor("_BaseColor", new Color(0.96f, 0.96f, 0.93f, 1f));
        mat.SetFloat("_Smoothness", 0.3f);
        mat.SetFloat("_Surface", 0f);
        BaseShaderGUI.SetMaterialKeywords(mat);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>圓角錠片：直徑 1、厚 TabletThickness，上下面平、邊緣 1/4 圓倒角，24 等分。</summary>
    private static Mesh TabletMesh()
    {
        const int segments = 24;
        const float radius = 0.5f, bevel = 0.07f;
        float half = TabletThickness / 2f;
        // 側面輪廓（半徑, 高度, 法線水平分量, 法線垂直分量）：上倒角 90°→0°、下倒角 0°→-90°
        var profile = new List<Vector4>();
        for (int i = 0; i <= 3; i++)
        {
            float a = Mathf.PI / 2f * (1f - i / 3f);
            profile.Add(new Vector4(radius - bevel + bevel * Mathf.Cos(a), half - bevel + bevel * Mathf.Sin(a), Mathf.Cos(a), Mathf.Sin(a)));
        }
        for (int i = 0; i <= 3; i++)
        {
            float a = -Mathf.PI / 2f * i / 3f;
            profile.Add(new Vector4(radius - bevel + bevel * Mathf.Cos(a), -half + bevel + bevel * Mathf.Sin(a), Mathf.Cos(a), Mathf.Sin(a)));
        }

        var vertices = new List<Vector3> { new(0f, half, 0f) };
        var normals = new List<Vector3> { Vector3.up };
        foreach (var p in profile)
            for (int s = 0; s < segments; s++)
            {
                float t = 2f * Mathf.PI * s / segments;
                var dir = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
                vertices.Add(dir * p.x + Vector3.up * p.y);
                normals.Add((dir * p.z + Vector3.up * p.w).normalized);
            }
        int bottomCenter = vertices.Count;
        vertices.Add(new Vector3(0f, -half, 0f));
        normals.Add(Vector3.down);

        int Ring(int k, int s) => 1 + k * segments + (s % segments);
        var triangles = new List<int>();
        for (int s = 0; s < segments; s++)
        {
            triangles.AddRange(new[] { 0, Ring(0, s + 1), Ring(0, s) });
            for (int k = 0; k < profile.Count - 1; k++)
            {
                int a = Ring(k, s), b = Ring(k, s + 1), c = Ring(k + 1, s), d = Ring(k + 1, s + 1);
                triangles.AddRange(new[] { a, b, d, a, d, c });
            }
            int last = profile.Count - 1;
            triangles.AddRange(new[] { bottomCenter, Ring(last, s), Ring(last, s + 1) });
        }

        // 已存在就原地清空重寫（不用 CopySerialized，頂點數變了 GPU 緩衝不會更新）
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(TabletMeshPath);
        if (mesh == null)
        {
            mesh = new Mesh();
            AssetDatabase.CreateAsset(mesh, TabletMeshPath);
        }
        mesh.Clear();
        mesh.name = "BleachTablet";
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        return mesh;
    }
}
