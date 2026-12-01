using System;
using System.Collections.Generic;
using System.Linq;
using Ace.Tutorial;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 2026-11-18 使用者要求：Phase6 的毒性廢棄物垃圾桶（trashCan，原本附輪子、約 1 m 寬的大型垃圾車）
/// 改成腳踏式醫療桶（參考 80 L 醫療桶 47.5×41.5×68.5 cm），紅色。
/// 模型由 Models/prepare_waste_bin.py 產生（Optimized/CytotoxicWasteBin.glb）。
///   - 舊外觀（cap、trash_can_finish、wheel_1~4）停用保留；桶子放在原本收集區中心，正面（踏板、標籤）朝北：
///     學員從警戒區（西北方）走過來，步驟 8 的確認面板也在桶子北側
///   - 碰撞牆、整袋丟棄判定區（BagDisposalVolume）、袋子定位點（bagPosition）配合新桶身重新擺
///   - 桶蓋平常蓋著；「丟棄廢棄物袋」「脫去裝備」兩步自動開蓋（學員沒辦法踩踏板），離開步驟蓋回
///   - 正面白色標籤寫「毒性廢棄物」（與步驟文字「毒性廢棄物垃圾桶」一致）
/// 可重複執行。
/// </summary>
public static class WasteBinInstaller
{
    private const string ModelPath = "Assets/Ace/Models/Optimized/CytotoxicWasteBin.glb";
    private const string Materials = "Assets/Ace/Mat/RuntimeModels/";

    // 原本大桶收集區（BagDisposalVolume）的中心；桶底離地 2 mm（地板高度規範，同水槽）
    private static readonly Vector3 BinPosition = new(2.575f, 0f, -0.736f);
    private const float BinYaw = 0f;
    private const float FloorGap = 0.002f;

    // 以下尺寸取自 prepare_waste_bin.py（模型座標：原點桶底中心、正面 +Z）
    private const float RimHeight = 0.636f;
    // 內壁半寬：底 (0.1915, 0.1665)、頂 (0.213, 0.1855)；碰撞牆取平均，垂直立起（實際斜度約 1.9°，差不到 1 cm）
    private static readonly Vector2 InnerHalf = new(0.202f, 0.176f);
    private static readonly Vector2 OpeningHalf = new(0.213f, 0.1855f);
    private const float WallThickness = 0.02f;
    // 袋子中心在桶口正上方、高度在桶口上 25 cm 內（袋子 48 cm 高 → 袋底低於桶口）就算丟進去。
    // 新桶口 40×35 cm 比原本的大桶小很多：封好的袋子碰撞體是 34×29 cm 硬方塊，斜 45° 放下時會架在桶口
    // （中心停在桶口上 24 cm）。真的軟袋會塌進去，所以架在桶口也算
    private const float VolumeAboveRim = 0.25f;
    // 標籤底板：中心高 0.43 m、正面 z 0.1886（底板外表面），寬 20 × 高 14 cm，跟著桶面往外傾 1.85°
    private static readonly Vector3 LabelCenter = new(0f, 0.430f, 0.1886f);
    private const float LabelSlope = 1.85f;

    private static readonly string[] LegacyVisuals = { "cap", "trash_can_finish", "wheel_1", "wheel_2", "wheel_3", "wheel_4" };

    private static readonly Dictionary<string, (Color color, float smoothness)> MaterialSpecs = new()
    {
        ["BinRed"] = (new Color(0.78f, 0.09f, 0.09f), 0.55f),
        ["BinPedal"] = (new Color(0.60f, 0.07f, 0.07f), 0.45f),
        ["BinHinge"] = (new Color(0.42f, 0.06f, 0.06f), 0.40f),
        ["BinLabel"] = (new Color(0.94f, 0.94f, 0.92f), 0.25f),
    };

    private const float EmissionRatio = 0.35f;

    private static GameObject Find(string name) => Resources.FindObjectsOfTypeAll<GameObject>()
        .First(g => g.scene.IsValid() && g.name == name);

    private static void Set(Object target, string field, Action<SerializedProperty> apply)
    {
        var so = new SerializedObject(target);
        apply(so.FindProperty(field));
        so.ApplyModifiedProperties();
    }

    [MenuItem("Tools/Ace/Install Cytotoxic Waste Bin")]
    public static void Install()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        var root = Find("trashCan").transform;

        foreach (var name in LegacyVisuals)
        {
            var legacy = root.Find(name);
            if (legacy != null) legacy.gameObject.SetActive(false);
        }

        root.SetPositionAndRotation(BinPosition, Quaternion.Euler(0f, BinYaw, 0f));
        root.localScale = Vector3.one;
        var s = root.lossyScale;
        root.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);

        var lid = InstallVisual(root);
        InstallColliders(root);
        InstallLabel(root);
        InstallLidSteps(lid);

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[WasteBinInstaller] Cytotoxic waste bin installed.");
    }

    private static HingedLid InstallVisual(Transform root)
    {
        ConfigureImport();
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath)
            ?? throw new InvalidOperationException("Missing " + ModelPath + " (run Models/prepare_waste_bin.py)");
        var old = root.Find("RuntimeVisual");
        if (old != null) Object.DestroyImmediate(old.gameObject);

        var visual = new GameObject("RuntimeVisual").transform;
        visual.SetParent(root, false);
        visual.localPosition = new Vector3(0f, FloorGap, 0f);
        var model = Object.Instantiate(source, visual, false);
        model.name = "Model";
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        var materials = MaterialSpecs.ToDictionary(p => p.Key, p => BinMaterial("WasteBin_" + p.Key.Substring(3), p.Value.color, p.Value.smoothness));
        foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            renderer.sharedMaterials = renderer.sharedMaterials.Select(m =>
                materials.TryGetValue(m.name.Replace(" (Instance)", ""), out var mat) ? mat
                    : throw new InvalidOperationException("Unexpected bin material " + m.name)).ToArray();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // 桶蓋網格的原點在鉸鏈軸上：外面包一層與桶子同方向的 LidHinge，HingedLid 轉它
        var lidMesh = model.GetComponentsInChildren<Transform>(true).First(t => t.name == "Lid");
        var hinge = new GameObject("LidHinge").transform;
        hinge.SetParent(visual, false);
        hinge.position = lidMesh.position;
        lidMesh.SetParent(hinge, true);

        var lid = root.GetComponent<HingedLid>();
        if (lid == null) lid = root.gameObject.AddComponent<HingedLid>();
        Set(lid, "hinge", p => p.objectReferenceValue = hinge);
        Set(lid, "axis", p => p.vector3Value = Vector3.right);
        return lid;
    }

    private static void ConfigureImport()
    {
        var importer = AssetImporter.GetAtPath(ModelPath);
        if (importer == null) return;
        var settings = new SerializedObject(importer);
        settings.FindProperty("_readWriteEnabled").boolValue = false;
        settings.FindProperty("_enableGpuInstancing").boolValue = true;
        if (settings.ApplyModifiedPropertiesWithoutUndo()) importer.SaveAndReimport();
    }

    private static Material BinMaterial(string name, Color color, float smoothness)
    {
        var path = Materials + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", smoothness);
        // 場景兩盞主光都從南邊照，朝北的正面（學員看的那面）只有環境光，紅色變暗紅：加一點自發光補亮
        // （_EMISSION 關鍵字由 URP 依 GI 旗標重算：旗標要有 AnyEmissive 才會開，直接 EnableKeyword 會被材質驗證蓋掉；
        //  專案沒有即時 GI，RealtimeEmissive 只用來開關鍵字）
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        mat.SetColor("_EmissionColor", color * EmissionRatio);
        BaseShaderGUI.SetMaterialKeywords(mat);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void ResetLocal(Transform t, Vector3 position)
    {
        t.localPosition = position;
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;
    }

    private static void InstallColliders(Transform root)
    {
        // 四面牆（原本的 front/back/left/right）：內面貼齊新桶的內壁，往外 2 cm 厚，高到桶口
        float h = RimHeight, t = WallThickness;
        var walls = new (string name, Vector3 center, Vector3 size)[]
        {
            ("front", new Vector3(0f, h / 2, InnerHalf.y + t / 2), new Vector3(2 * (InnerHalf.x + t), h, t)),
            ("back", new Vector3(0f, h / 2, -(InnerHalf.y + t / 2)), new Vector3(2 * (InnerHalf.x + t), h, t)),
            ("left", new Vector3(-(InnerHalf.x + t / 2), h / 2, 0f), new Vector3(t, h, 2 * InnerHalf.y)),
            ("right", new Vector3(InnerHalf.x + t / 2, h / 2, 0f), new Vector3(t, h, 2 * InnerHalf.y)),
        };
        foreach (var (name, center, size) in walls)
        {
            var wall = root.Find(name) ?? throw new InvalidOperationException("Missing wall " + name);
            ResetLocal(wall, Vector3.zero);
            var box = wall.GetComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        // 整袋丟棄判定區：桶內空間，往上延伸到桶口上方 25 cm
        // 原點放在桶口中心：它是觸發區，步驟引導（StepGuide.TopOf）找不到實體碰撞體時用它的位置當標記點，
        // 拿著袋子時標記就浮在桶口上方（放桶底會藏在桶裡）
        var volume = root.Find("BagDisposalVolume");
        ResetLocal(volume, new Vector3(0f, RimHeight, 0f));
        var area = volume.GetComponent<BoxCollider>();
        float bottom = 0.02f, top = RimHeight + VolumeAboveRim;
        area.center = new Vector3(0f, (bottom + top) / 2 - RimHeight, 0f);
        area.size = new Vector3(2 * OpeningHalf.x, top - bottom, 2 * OpeningHalf.y);

        // 袋子定位點（步驟 7 wasteBagTarget，指定了判定區時只當參考點）：桶內中段，保持原本的世界尺寸
        var anchor = root.Find("bagPosition");
        anchor.localPosition = new Vector3(0f, 0.30f, 0f);
        anchor.localRotation = Quaternion.identity;
        anchor.localScale = new Vector3(0.667f, 0.027f, 0.667f);
    }

    private static void InstallLabel(Transform root)
    {
        var font = Object.FindAnyObjectByType<InstructionPanel>().GetComponentsInChildren<TMP_Text>(true).First().font;
        var old = root.Find("Label");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var label = new GameObject("Label").transform;
        label.SetParent(root, false);
        // 標籤面朝外（+Z）且上緣往外傾；TMP 要從正面讀，所以 TMP 的 forward 朝桶內（-法線）
        var normal = Quaternion.Euler(LabelSlope, 0f, 0f) * Vector3.forward;
        label.localPosition = LabelCenter + new Vector3(0f, FloorGap, 0f) + normal * 0.0008f;
        label.localRotation = Quaternion.LookRotation(-normal, Quaternion.Euler(LabelSlope, 0f, 0f) * Vector3.up);

        Text(label, "Title", "毒性廢棄物", new Vector2(0f, 0.016f), new Vector2(0.17f, 0.05f), 0.40f,
            new Color(0.70f, 0.04f, 0.04f), FontStyles.Bold, font);
        Text(label, "Subtitle", "Cytotoxic Waste", new Vector2(0f, -0.030f), new Vector2(0.15f, 0.026f), 0.20f,
            new Color(0.15f, 0.15f, 0.15f), FontStyles.Normal, font);
    }

    private static void Text(Transform parent, string name, string text, Vector2 position, Vector2 size, float maxSize,
        Color color, FontStyles style, TMP_FontAsset font)
    {
        // 定位交給外層一般 Transform，TMP 留在原點：TMP 的 RectTransform 掛在一般 Transform 底下時，
        // 存檔只留 anchoredPosition（0），設的 localPosition 重新載入後會遺失，兩行字疊在中心
        var anchor = new GameObject(name).transform;
        anchor.SetParent(parent, false);
        anchor.localPosition = position;
        var go = new GameObject("Text");
        go.transform.SetParent(anchor, false);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.font = font;
        tmp.text = text;
        tmp.color = color;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 0.05f;
        tmp.fontSizeMax = maxSize;
        tmp.rectTransform.sizeDelta = size;
    }

    private static void InstallLidSteps(HingedLid lid)
    {
        var phase = Find("Phase6_FinalCleanup").transform;
        foreach (var stepName in new[] { "Step7_DisposeBag", "Step8_RemoveN95", "Step8b_RemoveGloves" })
        {
            var step = phase.Find(stepName)?.gameObject ?? throw new InvalidOperationException("Missing step " + stepName);
            var lifecycle = step.GetComponent<OpenLidStep>();
            if (lifecycle == null) lifecycle = step.AddComponent<OpenLidStep>();
            Set(lifecycle, "lid", p => p.objectReferenceValue = lid);
        }
    }
}
