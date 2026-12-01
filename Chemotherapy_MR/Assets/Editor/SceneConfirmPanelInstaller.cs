using System;
using System.Linq;
using Ace.Tutorial;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// 2026-11-18 使用者要求：場景確認面板直接放在場景裡（編輯器看得到、直接拖移調整），不要開始練習時才搬過去；
/// 非該步驟時隱藏，進入步驟才出現。
///
/// 原本四個 UIHandler 步驟共用一個 <c>UI_NextBtn</c>，進入步驟時才移到定位點（stepN_UI_position）並每幀轉向學員。
/// 改成每個步驟一個面板（<c>ContentRoot/SceneConfirmPanels/UI_P6_*</c>，由 UI_NextBtn 複製），
/// UIHandler 不再搬動、不再轉向（uiPosition 清空、faceUser 關閉）：場景裡擺的位置與角度就是學員看到的。
/// 開始時由 UIHandler.Start 藏起來。原本的 UI_NextBtn 停用保留，當作重跑時的複製來源。
///
/// 可重複執行：面板已存在時只更新文字、海報與接線，不動位置與角度（保留使用者在場景裡的調整）。
/// 文字來源仍是步驟上 UIHandler 的 Tip 標題／內文（執行時會再套一次），改文字請改那裡再重跑本工具更新預覽。
/// </summary>
public static class SceneConfirmPanelInstaller
{
    private const string GroupName = "SceneConfirmPanels";
    // 同說明面板的斜面：面板在胸口以下時手指是往前下方按（見 ARCHITECTURE「場景確認面板好按度」）
    private const float Tilt = 35f;

    // 面板 +Z 朝向（學員 → 面板）：束袋時學員在袋子南側、脫裝備在垃圾桶北側、洗手在洗手台西側（正面）
    // 2026-11-26 脫裝備拆成脫 N95、脫手套兩步，各一個面板（NoDeskFlowInstaller 由原面板複製，位置相同）
    private static readonly (string step, string panel, float yaw)[] Panels =
    {
        ("Step3_SealInnerBag", "UI_P6_3_SealInnerBag", 0f),
        ("Step6_SealOuterBag", "UI_P6_6_SealOuterBag", 0f),
        ("Step8_RemoveN95", "UI_P6_8_RemoveN95", 180f),
        ("Step8b_RemoveGloves", "UI_P6_9_RemoveGloves", 180f),
        ("Step9_WashHands", "UI_P6_10_WashHands", 90f),
    };

    private static GameObject Find(string name) => Resources.FindObjectsOfTypeAll<GameObject>()
        .First(g => g.scene.IsValid() && g.name == name);

    [MenuItem("Tools/Ace/Place Scene Confirm Panels")]
    public static void Install()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Exit Play Mode first.");
        var template = Find("UI_NextBtn");
        var phase = Find("Phase6_FinalCleanup").transform;

        var group = template.transform.parent.Find(GroupName);
        if (group == null)
        {
            group = new GameObject(GroupName).transform;
            group.SetParent(template.transform.parent, false);
        }

        foreach (var (stepName, panelName, yaw) in Panels)
        {
            var handler = phase.Find(stepName)?.GetComponent<UIHandler>()
                ?? throw new InvalidOperationException("Missing UIHandler on " + stepName);
            var handlerSo = new SerializedObject(handler);

            var existing = group.Find(panelName);
            GameObject panel;
            if (existing != null)
            {
                panel = existing.gameObject;
            }
            else
            {
                // 第一次：放在原本的定位點，固定朝向學員站的那一側並往後仰
                var anchor = handlerSo.FindProperty("uiPosition").objectReferenceValue as Transform
                    ?? throw new InvalidOperationException(stepName + " has no uiPosition");
                template.SetActive(true);
                panel = Object.Instantiate(template, group);
                panel.name = panelName;
                panel.transform.SetPositionAndRotation(anchor.position, Quaternion.Euler(Tilt, yaw, 0f));
            }
            panel.SetActive(true);

            var ui = panel.GetComponent<UIStepController>();
            Preview(ui, handlerSo.FindProperty("tipTitle").stringValue, handlerSo.FindProperty("tipContent").stringValue,
                handlerSo.FindProperty("tipImage").objectReferenceValue as Sprite);

            handlerSo.FindProperty("uiTip").objectReferenceValue = ui;
            handlerSo.FindProperty("uiPosition").objectReferenceValue = null;
            handlerSo.FindProperty("faceUser").boolValue = false;
            handlerSo.ApplyModifiedProperties();
        }

        // 原本共用的面板不再使用，停用保留當複製來源
        template.SetActive(false);

        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log("[SceneConfirmPanelInstaller] Scene confirm panels placed under " + GroupName + ".");
    }

    /// <summary>編輯器預覽：套上與執行時相同的文字與海報，海報對齊到對話框上方（執行時由 UIStepController.LateUpdate 對齊）。</summary>
    private static void Preview(UIStepController ui, string title, string content, Sprite image)
    {
        var so = new SerializedObject(ui);
        var titleText = so.FindProperty("title").objectReferenceValue as TMP_Text;
        var contentText = so.FindProperty("content").objectReferenceValue as TMP_Text;
        Undo.RecordObjects(new Object[] { titleText, contentText }, "Preview confirm panel");
        titleText.text = title;
        contentText.text = content;
        EditorUtility.SetDirty(titleText);
        EditorUtility.SetDirty(contentText);

        var illustration = so.FindProperty("illustration").objectReferenceValue as Image;
        var root = so.FindProperty("illustrationRoot").objectReferenceValue as RectTransform;
        var anchor = so.FindProperty("illustrationAnchor").objectReferenceValue as RectTransform;
        float gap = so.FindProperty("illustrationGap").floatValue;
        if (illustration == null) return;
        if (root == null) root = illustration.rectTransform;
        illustration.sprite = image;
        EditorUtility.SetDirty(illustration);
        root.gameObject.SetActive(image != null);
        if (image == null || anchor == null) return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)anchor.GetComponentInParent<Canvas>().transform);
        var corners = new Vector3[4];
        anchor.GetWorldCorners(corners);
        Vector3 top = (corners[1] + corners[2]) * 0.5f;
        root.position = top + root.up * (gap * root.lossyScale.y);
    }
}
