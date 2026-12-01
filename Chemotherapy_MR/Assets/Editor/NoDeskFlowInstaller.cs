using System;
using System.Collections.Generic;
using System.Linq;
using Ace.Tutorial;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 2026-11-26 使用者要求的流程調整（可重複執行）：
///   1. 拿掉桌子，所有物品一開始都放在地上的器材箱裡（SupplyBoxLayout；2026-11-27 起物品用物理自然堆放）。手套碰撞體壓扁成 5 cm。
///   2. 非本步驟的物品拿不起來（執行期 StepItemGate，不用設定）。
///   3. 取消器材拿出擺放：Phase3 擺放步驟只剩廢棄物袋，放在原本的袋架上（使用者要保留這一步）。
///   4. 播影片的步驟不播旁白（執行期 StepController）。
///   5. Phase5 脫除改成一件一步，每步只播影片的那一段，按下一步確認（仍不判定實際脫下）。
///   6. Phase6 換新手套改成從箱子拿出白色新手套實際戴上（內層藍、外層紫，新手套白色：使用者選定）。
///   7. Phase6 垃圾桶前脫 N95、脫手套拆成兩步各自確認（順序依 SOP「依序脫除 N95 口罩和手套」）。
/// 面板文字、確認面板文字以語音稿 CSV 為準：最後執行 Apply Voice Script Texts，再更新場景確認面板預覽。
/// </summary>
public static class NoDeskFlowInstaller
{
    // 脫除影片 PPE_Doffing.mp4（35.6 秒）：依畫面右側清單亮起、把該件丟進袋子的時間點切
    private static readonly (string step, float start, float end)[] DoffSteps =
    {
        ("Step1_DoffOuterGloves", 0f, 12.4f),  // 含開頭「脫除個人防護裝備」標題
        ("Step1b_DoffGoggles", 12.4f, 15.4f),
        ("Step1c_DoffHairCap", 15.4f, 18.4f),
        ("Step1d_DoffGown", 18.4f, 28.9f),
        ("Step1e_DoffShoeCovers", 28.9f, 0f), // 到結尾（含「脫除鞋套後，方可跨出汙染區」）
    };
    // InnerGloves_Change.mp4（16.6 秒）：5.6 秒前是脫內層手套，之後是「穿戴一副新手套」
    private const float NewGlovesVideoStart = 5.6f;
    // 純白在場景燈光下會過曝（看護墊同樣問題），用淺灰白
    private static readonly Color NewGloveColor = new(0.93f, 0.94f, 0.95f);

    private static readonly string[] DeskZones =
    {
        "AbsorbPad_placeZone", "Bleach_placeZone", "Water_placeZone", "Water_placeZone 2",
        "WipingCloth_placeZone", "WipingCloth_placeZone 2",
    };

    private static Transform Root(string name) =>
        EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == name)?.transform
        ?? throw new InvalidOperationException("場景沒有根物件 " + name);

    private static Transform Ace => Root("Ace");
    private static Transform Phase(string name) => Ace.Find("TutorialRoot/" + name)
        ?? throw new InvalidOperationException("找不到 " + name);

    private static Transform Need(Transform parent, string name) =>
        parent.Find(name) ?? throw new InvalidOperationException($"{parent.name} 底下沒有 {name}");

    private static void Set(Object target, string field, Action<SerializedProperty> apply)
    {
        var so = new SerializedObject(target);
        var property = so.FindProperty(field) ?? throw new InvalidOperationException($"{target.GetType().Name} 沒有欄位 {field}");
        apply(property);
        so.ApplyModifiedProperties();
    }

    private static void SetArray<T>(Object target, string field, IList<T> items) where T : Object =>
        Set(target, field, p =>
        {
            p.arraySize = items.Count;
            for (int i = 0; i < items.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        });

    [MenuItem("Tools/Ace/Install No-Desk Flow (2026-11-26)")]
    public static void Install()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        RemoveDesk();
        var newGloves = EnsureNewGloves();
        SupplyBoxLayout.Configure(Need(Ace, "Phase3/placeObjs/Container").gameObject);
        PlaceBagOnly();
        SplitDoffing();
        InstallNewGlovesStep(newGloves);
        SplitRemoveEquip();
        StepGuideInstaller.ApplyGuideModes();
        VoiceScriptSync.Apply();
        SceneConfirmPanelInstaller.Install();
        EditorSceneManager.MarkSceneDirty(Ace.gameObject.scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[NoDeskFlowInstaller] 桌子移除、器材入箱、脫除與脫裝備拆步、新手套實際穿戴已套用。");
    }

    /// <summary>桌子、桌上的標籤與方格、Phase3 桌上六個放置區（連同文字）。</summary>
    private static void RemoveDesk()
    {
        var doomed = new List<Transform> { Root("env").Find("Desk"), Ace.Find("Phase1/DeskMarkers"), Ace.Find("Phase2/PPEItems/Labels") };
        var phase3 = Need(Ace, "Phase3");
        doomed.AddRange(DeskZones.Select(phase3.Find));
        foreach (var t in doomed.Where(t => t != null)) Object.DestroyImmediate(t.gameObject);
    }

    private static WearableItem EnsureNewGloves()
    {
        var group = Need(Ace, "Phase2/PPEItems");
        foreach (var name in new[] { "PPE_InnerGloves", "PPE_OuterGloves", "PPE_NewGloves" })
        {
            var existing = group.Find(name);
            if (existing != null) PpeDonningInstaller.FlattenGloveCollider(existing.GetComponent<BoxCollider>());
        }
        var gloves = group.Find("PPE_NewGloves");
        if (gloves == null)
        {
            // 和內層手套同一個模型、同樣的兩手判定（一手拿著、另一手靠近），只換顏色
            gloves = Object.Instantiate(Need(group, "PPE_InnerGloves").gameObject, group).transform;
            gloves.name = "PPE_NewGloves";
        }
        var mat = PpeDonningInstaller.Mat("PPE_NewGloves_Tint", NewGloveColor, 0.35f);
        foreach (var r in Need(gloves, "RuntimeVisual").GetComponentsInChildren<Renderer>(true))
            r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
        var wearable = gloves.GetComponent<WearableItem>();
        Set(wearable, "OnWorn.m_PersistentCalls.m_Calls", p => p.arraySize = 0);
        return wearable;
    }

    /// <summary>Phase3 擺放步驟只剩廢棄物袋（器材要用時才從箱子拿）。</summary>
    private static void PlaceBagOnly()
    {
        var handler = Need(Phase("Phase3_MaterialPrep"), "Step1_PlaceItems").GetComponent<PlaceItemsHandler>();
        var zone = Need(Ace, "Phase3/WasteBag_placeZone").GetComponent<PlacementZone>();
        SetArray(handler, "zones", new[] { zone });
    }

    /// <summary>Phase5：開場 → 外層手套 → 護目鏡 → 髮帽 → 隔離衣 → 鞋套 → 完成；鞋套那步確認後才要求跨出警戒線。</summary>
    private static void SplitDoffing()
    {
        var phase = Phase("Phase5_PPEDoffing");
        var first = phase.Find(DoffSteps[0].step);
        if (first == null)
        {
            first = Need(phase, "Step1_DoffPPE");
            first.name = DoffSteps[0].step;
        }
        var steps = new List<StepController> { Need(phase, "Step0_Intro").GetComponent<StepController>() };
        var previous = first;
        foreach (var (name, start, end) in DoffSteps)
        {
            var step = phase.Find(name);
            if (step == null)
            {
                // 複製第一步：影片面板顯示、下一步確認、影片播放器設定都一樣
                step = Object.Instantiate(first.gameObject, phase).transform;
                step.name = name;
            }
            if (step != first) step.SetSiblingIndex(previous.GetSiblingIndex() + 1);
            previous = step;
            SetSegment(step, start, end);
            steps.Add(step.GetComponent<StepController>());
        }
        steps.Add(Need(phase, "Step2_Complete").GetComponent<StepController>());
        SetArray(phase.GetComponent<TutorialPhase>(), "steps", steps);

        var monitor = Object.FindAnyObjectByType<CordonBoundaryMonitor>(FindObjectsInactive.Include);
        Set(monitor, "releaseStep", p => p.objectReferenceValue = steps[^2]);
    }

    /// <summary>Phase6：脫內層手套與戴新手套各播影片的一段；戴新手套改成實際拿新手套戴上才前進。</summary>
    private static void InstallNewGlovesStep(WearableItem newGloves)
    {
        var phase = Phase("Phase6_FinalCleanup");
        SetSegment(Need(phase, "Step4_RemoveInnerGloves"), 0f, NewGlovesVideoStart);
        var wear = Need(phase, "Step5_WearNewGloves");
        SetSegment(wear, NewGlovesVideoStart, 0f);
        var next = wear.GetComponent<NextButtonHandler>();
        if (next != null) Object.DestroyImmediate(next);
        var handler = wear.GetComponent<WearItemHandler>();
        if (handler == null) handler = wear.gameObject.AddComponent<WearItemHandler>();
        Set(handler, "wearableItem", p => p.objectReferenceValue = newGloves);
    }

    /// <summary>Phase6：脫去裝備拆成脫 N95、脫手套兩步，各自的場景確認面板（複製原面板，位置相同）。</summary>
    private static void SplitRemoveEquip()
    {
        var phase = Phase("Phase6_FinalCleanup");
        var n95 = Rename(phase, "Step8_RemoveEquip", "Step8_RemoveN95");
        var gloves = phase.Find("Step8b_RemoveGloves");
        if (gloves == null)
        {
            gloves = Object.Instantiate(n95.gameObject, phase).transform;
            gloves.name = "Step8b_RemoveGloves";
        }
        gloves.SetSiblingIndex(n95.GetSiblingIndex() + 1);

        var panels = Need(Root("ContentRoot"), "SceneConfirmPanels");
        var n95Panel = Rename(panels, "UI_P6_8_RemoveEquip", "UI_P6_8_RemoveN95");
        Rename(panels, "UI_P6_9_WashHands", "UI_P6_10_WashHands");
        var glovesPanel = panels.Find("UI_P6_9_RemoveGloves");
        if (glovesPanel == null)
        {
            glovesPanel = Object.Instantiate(n95Panel.gameObject, panels).transform;
            glovesPanel.name = "UI_P6_9_RemoveGloves";
            glovesPanel.SetPositionAndRotation(n95Panel.position, n95Panel.rotation);
        }
        Set(n95.GetComponent<UIHandler>(), "uiTip", p => p.objectReferenceValue = n95Panel.GetComponent<UIStepController>());
        Set(gloves.GetComponent<UIHandler>(), "uiTip", p => p.objectReferenceValue = glovesPanel.GetComponent<UIStepController>());

        var tutorialPhase = phase.GetComponent<TutorialPhase>();
        var steps = new List<StepController>();
        var so = new SerializedObject(tutorialPhase).FindProperty("steps");
        for (int i = 0; i < so.arraySize; i++) steps.Add((StepController)so.GetArrayElementAtIndex(i).objectReferenceValue);
        var glovesStep = gloves.GetComponent<StepController>();
        steps.Remove(glovesStep);
        steps.Insert(steps.IndexOf(n95.GetComponent<StepController>()) + 1, glovesStep);
        SetArray(tutorialPhase, "steps", steps);
    }

    /// <summary>已改過名就直接回傳；否則把舊名稱的物件改名。</summary>
    private static Transform Rename(Transform parent, string oldName, string newName)
    {
        var t = parent.Find(newName);
        if (t != null) return t;
        t = Need(parent, oldName);
        t.name = newName;
        return t;
    }

    private static void SetSegment(Transform step, float start, float end)
    {
        var video = step.GetComponent<VideoAnimStep>();
        if (video == null) throw new InvalidOperationException(step.name + " 沒有 VideoAnimStep");
        Set(video, "startTime", p => p.floatValue = start);
        Set(video, "endTime", p => p.floatValue = end);
    }
}
