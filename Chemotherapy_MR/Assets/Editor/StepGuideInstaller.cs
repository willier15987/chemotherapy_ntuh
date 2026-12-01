using System;
using System.Linq;
using Ace.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 2026-11-18 使用者要求：
///   1. 步驟引導（StepGuide）：目標標記＋視線外方向箭頭，一直顯示，有總開關。
///   2. Phase4 擦拭後的濕潤層（WetFilm）：清水擦拭留無色水痕、擦完幾秒後乾；
///      漂白水擦拭留更淡的黃色濕潤層，保留到 P6_0（「去除活性」等待時看得到表面保持濕潤；原本到 Phase4 結束，同日改）。
///   3. 已有箭頭或清楚標示的步驟只留方向箭頭、溢灑擦拭步驟不提示（GuideModes）。
/// 可重複執行。
/// </summary>
public static class StepGuideInstaller
{
    private const string Materials = "Assets/Ace/Mat/RuntimeModels/";
    private static readonly Color GuideColor = new(0.2f, 0.9f, 1f, 0.95f);
    // 清水：無色水痕＝地面稍微變暗＋反光（濕地板的樣子；淺色半透明在 Editor 試看像一層白霧）；
    // 漂白水：比搖勻後的漂白水（0.85, 0.82, 0.61）更淡的黃（使用者要求），不透明度 0.30 試看偏厚 → 0.24
    private static readonly Color WaterFilmColor = new(0.30f, 0.33f, 0.36f, 0.20f);
    private static readonly Color BleachFilmColor = new(1f, 0.97f, 0.80f, 0.24f);
    // 擦拭紋 0.3 試看成一條條明顯橫紋，減弱
    private const float FilmStreakStrength = 0.15f;

    private static GameObject Find(string name) => Resources.FindObjectsOfTypeAll<GameObject>()
        .First(g => g.scene.IsValid() && g.name == name);

    private static void Set(Object target, string field, Action<SerializedProperty> apply)
    {
        var so = new SerializedObject(target);
        apply(so.FindProperty(field));
        so.ApplyModifiedProperties();
    }

    [MenuItem("Tools/Ace/Install Step Guide And Wet Films")]
    public static void Install()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        InstallGuide();
        InstallWetFilms();
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Debug.Log("[StepGuideInstaller] Step guide and wet films installed.");
    }

    // ── 步驟引導 ─────────────────────────────────────────

    private static void InstallGuide()
    {
        var shader = Shader.Find("Ace/Guide") ?? throw new InvalidOperationException("Missing shader Ace/Guide");
        var marker = GuideMaterial("GuideMarker", shader, 0.35f, UnityEngine.Rendering.CompareFunction.LessEqual, 3100);
        var arrow = GuideMaterial("GuideArrow", shader, 0f, UnityEngine.Rendering.CompareFunction.Always, 3200);

        var root = Find("TutorialRoot").transform;
        var guideTransform = root.Find("StepGuide");
        if (guideTransform == null)
        {
            guideTransform = new GameObject("StepGuide").transform;
            guideTransform.SetParent(root, false);
        }
        var guide = guideTransform.GetComponent<StepGuide>();
        if (guide == null) guide = guideTransform.gameObject.AddComponent<StepGuide>();
        var head = Find("[BuildingBlock] Camera Rig").transform.Find("TrackingSpace/CenterEyeAnchor");
        Set(guide, "head", p => p.objectReferenceValue = head);
        Set(guide, "markerMaterial", p => p.objectReferenceValue = marker);
        Set(guide, "arrowMaterial", p => p.objectReferenceValue = arrow);
        // Editor 試看：3.5 cm 標記在 0.8 m 外偏小；離物件 7 cm 時往下看箱內會像標在後面的物品上，拉近到 4 cm；5 cm 箭頭也偏小
        Set(guide, "markerSize", p => p.floatValue = 0.05f);
        Set(guide, "markerGap", p => p.floatValue = 0.04f);
        Set(guide, "arrowLength", p => p.floatValue = 0.06f);

        ApplyGuideModes();
    }

    /// <summary>
    /// 各步驟的引導方式以 GuideModes 為準：清單裡的步驟用指定方式，其餘一律「標記＋方向箭頭」。
    /// 2026-11-18 使用者：已有箭頭或標示很清楚的步驟不要再加標記（會重疊），只留視線外方向箭頭；
    /// 溢灑擦拭（吸附）步驟場景已有 3D 箭頭，方向箭頭也不要。
    /// </summary>
    public static void ApplyGuideModes()
    {
        foreach (var (phase, step, _) in GuideModes)
            if (Find(phase).transform.Find(step)?.GetComponent<StepController>() == null)
                throw new InvalidOperationException("Missing step " + phase + "/" + step);
        foreach (var controller in Resources.FindObjectsOfTypeAll<StepController>())
        {
            if (!controller.gameObject.scene.IsValid()) continue;
            var phase = controller.transform.parent != null ? controller.transform.parent.name : "";
            var mode = GuideModes.Where(g => g.phase == phase && g.step == controller.name)
                .Select(g => g.mode).DefaultIfEmpty(StepGuideMode.MarkerAndArrow).First();
            Set(controller, "guideMode", p => p.enumValueIndex = (int)mode);
        }
    }

    // 2026-11-26 桌子拿掉：擺器材（只剩廢棄物袋）、收警示牌原本因桌上有方格＋文字只留方向箭頭，
    // 現在物品都在箱子裡、沒有方格，改回一般引導（標記告訴學員箱裡哪一件、放回箱內哪裡）
    private static readonly (string phase, string step, StepGuideMode mode)[] GuideModes =
    {
        ("Phase1_InitialResponse", "Step3_PlaceWarning", StepGuideMode.ArrowOnly), // 警示牌擺放位置會閃爍
        ("Phase3_MaterialPrep", "Step4_AbsorbSpill", StepGuideMode.None),          // 溢灑區上有 3D 箭頭（liquid／poeder_spill_tip）
    };

    private static Material GuideMaterial(string name, Shader shader, float shade, UnityEngine.Rendering.CompareFunction zTest, int queue)
    {
        var path = Materials + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;
        mat.SetColor("_BaseColor", GuideColor);
        mat.SetFloat("_Shade", shade);
        mat.SetFloat("_ZTest", (float)zTest);
        mat.renderQueue = queue;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ── 濕潤層 ───────────────────────────────────────────

    private static void InstallWetFilms()
    {
        var zone = Find("clean_wipeZone").GetComponent<WipeZone>();
        var visuals = zone.transform.parent;
        var phaseObject = Find("Phase4_Decontamination");
        // 2026-11-18 使用者要求漂白水保留到 P6_0（原本 Phase4 結束就淡出）
        var keepUntil = Find("Phase6_FinalCleanup").transform.Find("Step0_Timer").GetComponent<StepController>();

        // 清水：擦完 3 秒後開始乾，4 秒乾完；漂白水：保留到 P6_0，3 秒淡出。漂白水那層高 1 mm，兩層同時存在時不互搶
        var water = Film(visuals, zone, "WetFilm_Water", FilmMaterial("WetFilm_Water", WaterFilmColor), 0.005f);
        Set(water, "dryDelay", p => p.floatValue = 3f);
        Set(water, "dryDuration", p => p.floatValue = 4f);
        Set(water, "keepUntilStep", p => p.objectReferenceValue = null);
        Set(water, "seed", p => p.intValue = 11);
        var bleach = Film(visuals, zone, "WetFilm_Bleach", FilmMaterial("WetFilm_Bleach", BleachFilmColor), 0.006f);
        Set(bleach, "dryDelay", p => p.floatValue = -1f);
        Set(bleach, "dryDuration", p => p.floatValue = 3f);
        Set(bleach, "keepUntilStep", p => p.objectReferenceValue = keepUntil);
        Set(bleach, "seed", p => p.intValue = 23);

        Step(phaseObject.transform, "Step2_WipeClean", water);
        Step(phaseObject.transform, "Step7_WipeBleach", bleach);
    }

    private static WetFilm Film(Transform parent, WipeZone zone, string name, Material material, float height)
    {
        var t = parent.Find(name);
        if (t == null)
        {
            t = new GameObject(name).transform;
            t.SetParent(parent, false);
        }
        var go = t.gameObject;
        var filter = go.GetComponent<MeshFilter>();
        if (filter == null) filter = go.AddComponent<MeshFilter>();
        filter.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var renderer = go.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        // 平放朝上（Quad 正面朝 -Z，繞 X 轉 90° 後朝 +Y），比擦拭區大 25%，留給不規則邊緣
        var size = zone.ZoneSize;
        t.SetPositionAndRotation(new Vector3(zone.transform.position.x, height, zone.transform.position.z),
            Quaternion.Euler(90f, zone.transform.eulerAngles.y, 0f));
        t.localScale = Vector3.one;
        var s = t.lossyScale;
        t.localScale = new Vector3(size.x * 1.25f / s.x, size.y * 1.25f / s.y, 1f);

        var film = go.GetComponent<WetFilm>();
        if (film == null) film = go.AddComponent<WetFilm>();
        Set(film, "zone", p => p.objectReferenceValue = zone);
        Set(film, "streakStrength", p => p.floatValue = FilmStreakStrength);
        return film;
    }

    /// <summary>URP Lit 半透明、高光澤（保留高光：透明度低時反光仍亮，看起來是濕的）。形狀由 WetFilm 執行期貼圖決定。</summary>
    private static Material FilmMaterial(string name, Color color)
    {
        var path = Materials + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", 0.92f);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_BlendModePreserveSpecular", 1f);
        BaseShaderGUI.SetMaterialKeywords(mat);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void Step(Transform phase, string stepName, WetFilm film)
    {
        var step = phase.Find(stepName).gameObject;
        var lifecycle = step.GetComponent<WetFilmStep>();
        if (lifecycle == null) lifecycle = step.AddComponent<WetFilmStep>();
        Set(lifecycle, "film", p => p.objectReferenceValue = film);
    }
}
