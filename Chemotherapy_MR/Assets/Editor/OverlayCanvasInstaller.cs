using Ace.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// 主講解面板改用 OVROverlayCanvas（合成層）顯示：面板另外畫成貼圖直接交給 Quest 合成，
/// 少一次眼睛畫面重新取樣，小字比一般 Canvas 清楚。
/// 做法是把面板的 UI 子物件移到主攝影機看不到的 "Overlay UI" 圖層（不然會畫兩次），
/// 拖曳把手是 3D 物件、維持原圖層由主攝影機照常畫。Remove 可還原成一般 Canvas。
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
        GameObject panel = FindPanel();
        if (panel == null) return;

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
        EditorUtility.SetDirty(overlay);

        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            cam.cullingMask &= ~(1 << hidden);
            EditorUtility.SetDirty(cam);
        }

        SetPassthroughDepth(PassthroughDepth);

        EditorSceneManager.MarkSceneDirty(panel.scene);
        Debug.Log($"[OverlayCanvasInstaller] {panel.name} 已改用 OVROverlayCanvas（圖層 {hidden}:{HiddenLayerName}）");
    }

    [MenuItem("Tools/Ace/Remove Overlay Canvas (Instruction Panel)")]
    public static void Remove()
    {
        GameObject panel = FindPanel();
        if (panel == null) return;

        var overlay = panel.GetComponent<OVROverlayCanvas>();
        if (overlay != null) Object.DestroyImmediate(overlay);
        SetPanelLayer(panel.transform, LayerMask.NameToLayer("UI"));

        int hidden = LayerMask.NameToLayer(HiddenLayerName);
        if (hidden >= 0)
        {
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                cam.cullingMask |= 1 << hidden;
                EditorUtility.SetDirty(cam);
            }
        }

        SetPassthroughDepth(0);

        EditorSceneManager.MarkSceneDirty(panel.scene);
        Debug.Log($"[OverlayCanvasInstaller] {panel.name} 已還原成一般 Canvas");
    }

    private static GameObject FindPanel()
    {
        var panel = Object.FindFirstObjectByType<InstructionPanel>(FindObjectsInactive.Include);
        if (panel == null) Debug.LogError("[OverlayCanvasInstaller] 場景中找不到 InstructionPanel");
        return panel != null ? panel.gameObject : null;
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
        foreach (var layer in Object.FindObjectsByType<OVRPassthroughLayer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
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
