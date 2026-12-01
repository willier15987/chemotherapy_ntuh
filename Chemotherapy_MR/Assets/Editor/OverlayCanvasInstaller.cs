using System.Linq;
using Ace.Tutorial;
using Oculus.Interaction.UnityCanvas;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// 面板改用 OVROverlayCanvas（合成層）顯示：面板另外畫成貼圖直接交給 Quest 合成，
/// 少一次眼睛畫面重新取樣，小字與影片比一般 Canvas 清楚。
/// 做法是把面板的 UI 子物件移到主攝影機看不到的 "Overlay UI" 圖層（不然會畫兩次），
/// 拖曳把手是 3D 物件、維持原圖層由主攝影機照常畫。Remove 可還原成一般 Canvas。
///
/// 主講解面板 2026-11-06 套用；影片面板 2026-11-11 使用者確認主面板實機較清楚後也套用；
/// 確認面板與洗手海報 2026-11-18 使用者反映海報糊也套用（海報另有自己的 Canvas）。
/// OVROverlayCanvas 預設每幀重畫（manualRedraw 關閉、renderInterval 1），影片會持續更新。
/// </summary>
public static class OverlayCanvasInstaller
{
    private const string HiddenLayerName = "Overlay UI";
    private const string RenderLayerName = "OVROverlayCanvas Rendering";
    private const string SettingsPath = "Assets/Resources/OVROverlayCanvasSettings.asset";
    private const string HandleName = "PanelHandle";
    // Punch-A-Hole 是 underlay，要排在 Passthrough 之上。compositionDepth 越小越前面
    // （OVROverlay 新版註解寫「越小越後面」是錯的：OVROverlayCanvasManager 給最近的畫布最小值，
    // 2026-11-06 實機設 -10 時 Passthrough 蓋住面板）。畫布為 0、-1、-2…，Passthrough 要大於 0。
    private const int PassthroughDepth = 10;

    [MenuItem("Tools/Ace/Install Overlay Canvas (Instruction Panel)")]
    public static void Install()
    {
        var panel = FindInstructionPanel();
        if (panel != null) InstallOn(panel);
    }

    [MenuItem("Tools/Ace/Remove Overlay Canvas (Instruction Panel)")]
    public static void Remove()
    {
        var panel = FindInstructionPanel();
        if (panel != null) RemoveFrom(panel, LayerMask.NameToLayer("UI"));
    }

    [MenuItem("Tools/Ace/Install Overlay Canvas (Video Panel)")]
    public static void InstallVideo()
    {
        var canvas = FindVideoCanvas();
        if (canvas == null) return;
        // ISDK CanvasRenderTexture 把畫布畫到一張沒有任何物件顯示的貼圖，只是每幀多畫一次，合成層取代後移除。
        // 先移掉依賴它的 CanvasRenderTextureGuard（SDK 同幀隱藏再顯示的 bug 修補，腳本已刪除時是遺失腳本）。
        foreach (var behaviour in canvas.GetComponents<MonoBehaviour>())
            if (behaviour != null && behaviour.GetType().Name == "CanvasRenderTextureGuard")
                Undo.DestroyObjectImmediate(behaviour);
        GameObjectUtility.RemoveMonoBehavioursWithMissingScript(canvas);
        var renderTexture = canvas.GetComponent<CanvasRenderTexture>();
        if (renderTexture != null) Undo.DestroyObjectImmediate(renderTexture);
        InstallOn(canvas);
    }

    [MenuItem("Tools/Ace/Remove Overlay Canvas (Video Panel)")]
    public static void RemoveVideo()
    {
        var canvas = FindVideoCanvas();
        // 影片面板原本跟著根物件的圖層（Water）
        if (canvas != null) RemoveFrom(canvas, canvas.transform.parent.gameObject.layer);
    }

    // ── 確認面板（UI_NextBtn：束袋、脫裝備、洗手共用）＋洗手海報（2026-11-18）─────────────
    // 使用者反映七步洗手海報看起來糊，和主面板改合成層前的問題類似。海報浮在對話框上方、超出對話框 Canvas 的範圍，
    // 合成層只畫 Canvas 自己的矩形，所以海報另外放一個剛好圖片大小的 Canvas（PosterCanvas），兩個 Canvas 各自走合成層。
    private const string ConfirmPanelName = "UI_NextBtn";
    private const string PosterCanvasName = "PosterCanvas";

    [MenuItem("Tools/Ace/Install Overlay Canvas (Confirm Panel + Poster)")]
    public static void InstallConfirmPanel()
    {
        var tip = FindConfirmPanel();
        if (tip == null) return;
        var poster = EnsurePosterCanvas(tip);
        InstallOn(tip.transform.Find("CanvasRoot").gameObject);
        if (poster != null) InstallOn(poster.gameObject);
    }

    [MenuItem("Tools/Ace/Remove Overlay Canvas (Confirm Panel + Poster)")]
    public static void RemoveConfirmPanel()
    {
        var tip = FindConfirmPanel();
        if (tip == null) return;
        int ui = LayerMask.NameToLayer("UI");
        RemoveFrom(tip.transform.Find("CanvasRoot").gameObject, ui);
        var poster = tip.transform.Find(PosterCanvasName);
        if (poster != null) RemoveFrom(poster.gameObject, ui);
    }

    private static UIStepController FindConfirmPanel()
    {
        var tip = Resources.FindObjectsOfTypeAll<UIStepController>()
            .FirstOrDefault(c => c.gameObject.scene.IsValid() && c.name == ConfirmPanelName);
        if (tip == null) Debug.LogError("[OverlayCanvasInstaller] 場景中找不到 " + ConfirmPanelName);
        return tip;
    }

    /// <summary>
    /// 把對話框 Canvas 裡的海報圖片（illustration）移到自己的世界空間 Canvas：大小＝圖片、pivot 在底邊中央、
    /// 像素縮放與對話框 Canvas 相同（1 像素 = 1 mm）；UIStepController.illustrationRoot 指向它，由它定位與顯示／隱藏。可重複執行。
    /// </summary>
    private static RectTransform EnsurePosterCanvas(UIStepController tip)
    {
        var so = new SerializedObject(tip);
        var image = so.FindProperty("illustration").objectReferenceValue as UnityEngine.UI.Image;
        if (image == null) return null;
        var dialogCanvas = tip.transform.Find("CanvasRoot") as RectTransform;

        var poster = tip.transform.Find(PosterCanvasName) as RectTransform;
        if (poster == null)
        {
            var go = new GameObject(PosterCanvasName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "Create Poster Canvas");
            poster = (RectTransform)go.transform;
            poster.SetParent(tip.transform, false);
            poster.sizeDelta = image.rectTransform.rect.size;
        }
        poster.anchorMin = poster.anchorMax = new Vector2(0.5f, 0.5f);
        poster.pivot = new Vector2(0.5f, 0f);
        poster.localRotation = Quaternion.identity;
        poster.localScale = dialogCanvas.localScale;
        poster.localPosition = Vector3.zero;

        var canvas = poster.GetComponent<Canvas>();
        if (canvas == null) canvas = Undo.AddComponent<Canvas>(poster.gameObject);
        canvas.renderMode = RenderMode.WorldSpace;
        var scaler = poster.GetComponent<UnityEngine.UI.CanvasScaler>();
        if (scaler == null) scaler = Undo.AddComponent<UnityEngine.UI.CanvasScaler>(poster.gameObject);
        var source = dialogCanvas.GetComponent<UnityEngine.UI.CanvasScaler>();
        scaler.dynamicPixelsPerUnit = source.dynamicPixelsPerUnit;
        scaler.referencePixelsPerUnit = source.referencePixelsPerUnit;

        var rect = image.rectTransform;
        if (rect.parent != poster)
        {
            Undo.SetTransformParent(rect, poster, "Move Poster Image");
            rect.SetParent(poster, false);
        }
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
        image.gameObject.SetActive(true);
        // 只有呼叫端給圖時（洗手步驟）才顯示，平常隱藏
        poster.gameObject.SetActive(false);

        so.FindProperty("illustrationRoot").objectReferenceValue = poster;
        so.ApplyModifiedProperties();
        ConfigurePosterTexture(image.sprite != null ? image.sprite.texture : null);
        return poster;
    }

    /// <summary>
    /// 洗手海報貼圖：Android 改 ASTC 4×4（每像素 8 bit，壓縮後小字仍清楚；原本預設品質對字邊有色塊），
    /// 上限 4096，換高解析度原圖時不會被縮。保留 mipmap（合成層依距離動態解析度，遠看縮小時不閃）。
    /// </summary>
    private static void ConfigurePosterTexture(Texture2D texture)
    {
        const string path = "Assets/Ace/Images/HandWashing7Steps.jpg";
        if (texture != null && AssetDatabase.GetAssetPath(texture) != path) return;
        if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return;
        importer.maxTextureSize = 4096;
        importer.anisoLevel = 4;
        var android = importer.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = 4096;
        android.format = TextureImporterFormat.ASTC_4x4;
        importer.SetPlatformTextureSettings(android);
        importer.SaveAndReimport();
    }

    private static void InstallOn(GameObject panel)
    {
        int hidden = EnsureLayer(HiddenLayerName, 6);
        var settings = AssetDatabase.LoadAssetAtPath<OVROverlayCanvasSettings>(SettingsPath);
        if (hidden < 0 || settings == null)
        {
            Debug.LogError($"[OverlayCanvasInstaller] 找不到可用圖層或 {SettingsPath}");
            return;
        }
        ConfigureSettings(settings);

        foreach (var old in panel.GetComponents<OVROverlay>())
            Object.DestroyImmediate(old);

        SetPanelLayer(panel.transform, hidden);

        var overlay = panel.GetComponent<OVROverlayCanvas>();
        if (overlay == null) overlay = Undo.AddComponent<OVROverlayCanvas>(panel);
        overlay.rectTransform = panel.GetComponent<RectTransform>();
        overlay.layer = LayerMask.NameToLayer("UI");
        overlay.opacity = OVROverlayCanvas.DrawMode.Transparent;
        overlay.shape = OVROverlayCanvas.CanvasShape.Flat;
        overlay.compositionMode = OVROverlayCanvas.CompositionMode.PunchAHole;
        overlay.superSample = true;
        overlay.manualRedraw = false;
        overlay.renderInterval = 1;
        EditorUtility.SetDirty(overlay);

        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            cam.cullingMask &= ~(1 << hidden);
            EditorUtility.SetDirty(cam);
        }

        SetPassthroughDepth(PassthroughDepth);

        EditorSceneManager.MarkSceneDirty(panel.scene);
        Debug.Log($"[OverlayCanvasInstaller] {panel.name} 已改用 OVROverlayCanvas（圖層 {hidden}:{HiddenLayerName}）");
    }

    private static void RemoveFrom(GameObject panel, int restoreLayer)
    {
        var overlay = panel.GetComponent<OVROverlayCanvas>();
        if (overlay != null) Object.DestroyImmediate(overlay);
        SetPanelLayer(panel.transform, restoreLayer);

        // 另一個面板仍在用合成層時，隱藏圖層與 Passthrough 排序都要保留
        bool anyLeft = Object.FindAnyObjectByType<OVROverlayCanvas>(FindObjectsInactive.Include) != null;
        int hidden = LayerMask.NameToLayer(HiddenLayerName);
        if (!anyLeft && hidden >= 0)
        {
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                cam.cullingMask |= 1 << hidden;
                EditorUtility.SetDirty(cam);
            }
        }
        if (!anyLeft) SetPassthroughDepth(0);

        EditorSceneManager.MarkSceneDirty(panel.scene);
        Debug.Log($"[OverlayCanvasInstaller] {panel.name} 已還原成一般 Canvas");
    }

    private static GameObject FindInstructionPanel()
    {
        var panel = Object.FindAnyObjectByType<InstructionPanel>(FindObjectsInactive.Include);
        if (panel == null) Debug.LogError("[OverlayCanvasInstaller] 場景中找不到 InstructionPanel");
        return panel != null ? panel.gameObject : null;
    }

    private static GameObject FindVideoCanvas()
    {
        var player = Object.FindAnyObjectByType<VideoPlayerUIController>(FindObjectsInactive.Include);
        var canvas = player != null ? player.GetComponentInChildren<Canvas>(true) : null;
        if (canvas == null) Debug.LogError("[OverlayCanvasInstaller] 場景中找不到影片面板的 Canvas");
        return canvas != null ? canvas.gameObject : null;
    }

    // 面板與 UI 子物件換圖層；拖曳把手（含子物件）不動。
    private static void SetPanelLayer(Transform node, int layer)
    {
        if (node.name == HandleName) return;
        Undo.RecordObject(node.gameObject, "Set Layer");
        node.gameObject.layer = layer;
        foreach (Transform child in node)
            SetPanelLayer(child, layer);
    }

    private static void ConfigureSettings(OVROverlayCanvasSettings settings)
    {
        // 匯入時沒有存 shader 參考，打包後 Shader.Find 可能找不到，這裡直接寫進資產。
        // 編輯器載入時已在記憶體補上同樣的值，不算修改，要手動 SetDirty 才會存檔。
        bool builtIn = GraphicsSettings.currentRenderPipeline == null;
        var so = new SerializedObject(settings);
        so.FindProperty("_transparentImposterShader").objectReferenceValue =
            Shader.Find(builtIn ? "UI/Prerendered" : "URP/UI/Prerendered");
        so.FindProperty("_opaqueImposterShader").objectReferenceValue =
            Shader.Find(builtIn ? "UI/Prerendered Opaque" : "URP/UI/Prerendered Opaque");
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(settings);

        EnsureLayer(RenderLayerName, settings.CanvasRenderLayer);
        AssetDatabase.SaveAssetIfDirty(settings);
    }

    private static void SetPassthroughDepth(int depth)
    {
        foreach (var layer in Object.FindObjectsByType<OVRPassthroughLayer>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(layer);
            so.FindProperty("compositionDepth").intValue = depth;
            so.ApplyModifiedProperties();
        }
    }

    // 已有同名圖層就沿用，否則從 preferred 開始找空的使用者圖層命名。
    private static int EnsureLayer(string name, int preferred)
    {
        int existing = LayerMask.NameToLayer(name);
        if (existing >= 0) return existing;

        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("layers");
        for (int i = preferred; i < 32; i++)
        {
            var slot = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(slot.stringValue)) continue;
            slot.stringValue = name;
            tagManager.ApplyModifiedPropertiesWithoutUndo();
            return i;
        }
        return -1;
    }
}
