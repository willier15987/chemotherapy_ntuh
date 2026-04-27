using System.Collections;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// Phase 3：準備溢灑處理材料。
    ///
    /// 流程：
    ///   Intro → PlaceItems → AbsorbSpill → DisposeWaste → Complete
    ///
    /// PlaceItems：
    ///   桌上 5 個位置（PlacementZone）已各自有對應物件，
    ///   學員將物件拿起放回正確位置（放開手自動吸附），全部完成後自動推進。
    ///
    /// AbsorbSpill：
    ///   學員拿起吸水看護墊，靠近溢灑區域（absorbTarget），觸發吸附效果後推進。
    ///
    /// DisposeWaste：
    ///   學員將吸水看護墊（或廢棄物）靠近毒性廢棄物雙層袋（wasteBagTarget），推進。
    ///
    /// Complete：
    ///   顯示完成訊息，2 秒後自動切換 Phase 4。
    /// </summary>
    public class Phase3_MaterialPrep : TutorialPhaseBase
    {
        // ── 步驟定義 ──────────────────────────────────────────

        /// <summary>Phase 3 的內部步驟列舉</summary>
        private enum Step
        {
            Intro,        // 0：說明準備材料流程
            PlaceItems,   // 1：將 5 項器材擺放到正確位置
            AbsorbSpill,  // 2：用吸水看護墊吸附溢灑區域
            DisposeWaste, // 3：將廢棄物投入毒性廢棄物袋
            Complete      // 4：全部完成，自動切換 Phase 4
        }

        // ── 步驟物件群組 ──────────────────────────────────────

        [Header("各步驟物件群組（index 0~4 對應 Intro~Complete，共 5 項）")]
        [SerializeField] private StepGroup[] stepGroups;

        // ── PlaceItems 設定 ───────────────────────────────────

        [Header("PlaceItems：放置區")]
        [Tooltip("桌上 5 個 PlacementZone 元件（吸水看護墊、抹布、雙層袋、清水、漂白錠）")]
        [SerializeField] private PlacementZone[] placementZones;

        // ── AbsorbSpill 設定 ──────────────────────────────────

        [Header("AbsorbSpill：吸附溢灑")]
        [Tooltip("學員用來吸附的吸水看護墊物件（需有 Grabbable）")]
        [SerializeField] private GameObject absorbPad;
        [Tooltip("溢灑污染區偵測點（Transform，靠近即觸發）")]
        [SerializeField] private Transform absorbTarget;
        [Tooltip("吸附觸發距離（公尺）")]
        [SerializeField] private float absorbDistance = 0.2f;

        // ── DisposeWaste 設定 ─────────────────────────────────

        [Header("DisposeWaste：丟入廢棄物袋")]
        [Tooltip("毒性廢棄物雙層袋偵測點（Transform，靠近即觸發）")]
        [SerializeField] private Transform wasteBagTarget;
        [Tooltip("投入廢棄物袋的觸發距離（公尺）")]
        [SerializeField] private float disposeDistance = 0.25f;

        [Header("閃爍設定")]
        [SerializeField] private float blinkInterval = 0.5f;

        // ── 步驟文字內容 ──────────────────────────────────────

        /// <summary>各步驟說明面板標題（共 5 項）</summary>
        private static readonly string[] StepTitles = new[]
        {
            "Phase 3：準備溢灑處理材料",   // 0 - Intro
            "步驟 1：擺放器材",             // 1 - PlaceItems
            "步驟 2：吸附溢灑區域",         // 2 - AbsorbSpill
            "步驟 3：丟入毒性廢棄物袋",     // 3 - DisposeWaste
            "材料準備完成",                 // 4 - Complete
        };

        /// <summary>各步驟說明面板內文（共 5 項）</summary>
        private static readonly string[] StepBodies = new[]
        {
            "請準備溢灑處理所需的器材。\n確認器材齊全後，按「下一步」繼續。",                          // 0 - Intro
            "請將桌上的器材一一拿起，放置到對應的標示位置。\n全部放置完成後會自動進入下一步驟。",       // 1 - PlaceItems
            "請拿起吸水看護墊，靠近溢灑區域將藥品吸附。",                                             // 2 - AbsorbSpill
            "請將使用過的吸水看護墊靠近毒性廢棄物雙層袋，將其投入袋中。",                              // 3 - DisposeWaste
            "材料處理完成！\n即將進入化療溢灑清潔階段。",                                              // 4 - Complete
        };

        // ── 內部狀態 ──────────────────────────────────────────

        private Step currentStep = Step.Intro;
        private int placedCount;
        private Coroutine blinkCoroutine;

        // ─────────────────────────────────────────────────────

        /// <summary>
        /// Phase 進入時：重置所有放置區與計數，從 Intro 開始。
        /// </summary>
        public override void OnPhaseEnter()
        {
            HideAllStepObjects();
            ResetAllZones();
            placedCount = 0;
            currentStep = Step.Intro;
            EnterStep(currentStep);
        }

        /// <summary>
        /// Phase 離開時：停止所有 Coroutine、隱藏物件、清除字幕。
        /// </summary>
        public override void OnPhaseExit()
        {
            StopAllCoroutines();
            HideAllStepObjects();
            Manager.HideSubtitle();
        }

        /// <summary>
        /// 逐幀驅動：在需要偵測的步驟呼叫對應的偵測方法。
        /// </summary>
        public override void OnPhaseUpdate()
        {
            switch (currentStep)
            {
                case Step.PlaceItems:
                    TickPlacementZones();
                    break;
                case Step.AbsorbSpill:
                    CheckAbsorb();
                    break;
                case Step.DisposeWaste:
                    CheckDispose();
                    break;
            }
        }

        /// <summary>
        /// 學員按下「下一步」時由 TutorialManager 呼叫。
        /// 只有 Intro 步驟允許透過按鈕推進；其餘步驟由事件或距離偵測自動推進。
        /// </summary>
        public override bool OnNextRequested()
        {
            if (currentStep == Step.Intro)
            {
                AdvanceStep();
            }
            return false;
        }

        // ── 步驟推進 ──────────────────────────────────────────

        /// <summary>前進至下一步驟（index + 1）</summary>
        private void AdvanceStep()
        {
            ExitStep(currentStep);
            currentStep = (Step)((int)currentStep + 1);
            EnterStep(currentStep);
        }

        /// <summary>
        /// 進入指定步驟：顯示物件群組、更新說明面板與字幕，並執行步驟專屬邏輯。
        /// </summary>
        private void EnterStep(Step step)
        {
            int idx = (int)step;

            Manager.ShowSubtitle(StepBodies[idx]);
            ShowStepObjects(step);
            HideStepExceptCurrent(step);

            switch (step)
            {
                case Step.Intro:
                    Manager.SetInstruction(StepTitles[idx], StepBodies[idx], showNext: true);
                    break;

                case Step.PlaceItems:
                    // 等待所有 PlacementZone 完成，不顯示 Next 按鈕
                    Manager.SetInstruction(StepTitles[idx], StepBodies[idx], showNext: false);
                    // 訂閱各放置區的完成事件
                    if (placementZones != null)
                        foreach (var zone in placementZones)
                            if (zone != null) zone.onItemPlaced.AddListener(OnItemPlaced);
                    break;

                case Step.AbsorbSpill:
                    // 等待距離偵測，不顯示 Next 按鈕
                    Manager.SetInstruction(StepTitles[idx], StepBodies[idx], showNext: false);
                    break;

                case Step.DisposeWaste:
                    // 等待距離偵測，不顯示 Next 按鈕
                    Manager.SetInstruction(StepTitles[idx], StepBodies[idx], showNext: false);
                    break;

                case Step.Complete:
                    Manager.SetInstruction(StepTitles[idx], StepBodies[idx], showNext: false);
                    Manager.HideSubtitle();
                    StartCoroutine(CompletePhaseAfter(2f));
                    break;
            }
        }

        /// <summary>
        /// 離開指定步驟時的收尾：停止閃爍、清除事件監聽。
        /// </summary>
        private void ExitStep(Step step)
        {
            if (blinkCoroutine != null)
            {
                StopCoroutine(blinkCoroutine);
                blinkCoroutine = null;
                RestoreStepRenderers(step);
            }

            if (step == Step.PlaceItems && placementZones != null)
                foreach (var zone in placementZones)
                    if (zone != null) zone.onItemPlaced.RemoveListener(OnItemPlaced);
        }

        // ── PlaceItems 邏輯 ───────────────────────────────────

        /// <summary>
        /// 逐幀驅動所有 PlacementZone 的 Tick()。
        /// </summary>
        private void TickPlacementZones()
        {
            if (placementZones == null) return;
            foreach (var zone in placementZones)
                zone?.Tick();
        }

        /// <summary>
        /// PlacementZone.onItemPlaced 事件回呼：計數 +1，全部完成後推進。
        /// </summary>
        private void OnItemPlaced()
        {
            placedCount++;
            if (placementZones != null && placedCount >= placementZones.Length)
                AdvanceStep();
        }

        // ── AbsorbSpill 邏輯 ──────────────────────────────────

        /// <summary>
        /// 每幀偵測吸水看護墊是否靠近溢灑污染區。
        /// </summary>
        private void CheckAbsorb()
        {
            if (absorbPad == null || absorbTarget == null) return;
            float dist = Vector3.Distance(absorbPad.transform.position, absorbTarget.position);
            if (dist <= absorbDistance)
                AdvanceStep();
        }

        // ── DisposeWaste 邏輯 ─────────────────────────────────

        /// <summary>
        /// 每幀偵測吸水看護墊是否靠近毒性廢棄物袋。
        /// </summary>
        private void CheckDispose()
        {
            if (absorbPad == null || wasteBagTarget == null) return;
            float dist = Vector3.Distance(absorbPad.transform.position, wasteBagTarget.position);
            if (dist <= disposeDistance)
                AdvanceStep();
        }

        // ── 步驟物件群組管理 ──────────────────────────────────

        /// <summary>
        /// 顯示指定步驟的物件群組（stepObj 靜態顯示，tipObj 啟動閃爍）。
        /// </summary>
        private void ShowStepObjects(Step step)
        {
            int idx = (int)step;
            if (stepGroups == null || idx >= stepGroups.Length) return;

            StepGroup group = stepGroups[idx];

            if (group.stepObj != null)
                foreach (var obj in group.stepObj)
                    if (obj != null) obj.SetActive(true);

            if (group.tipObj != null && group.tipObj.Length > 0)
            {
                foreach (var obj in group.tipObj)
                    if (obj != null) obj.SetActive(true);
                blinkCoroutine = StartCoroutine(BlinkRenderers(group.tipObj));
            }
        }

        /// <summary>
        /// 隱藏所有步驟的全部物件。在 OnPhaseEnter / OnPhaseExit 時呼叫。
        /// </summary>
        private void HideAllStepObjects()
        {
            if (stepGroups == null) return;
            foreach (var group in stepGroups)
            {
                if (group.stepObj != null)
                    foreach (var obj in group.stepObj)
                        if (obj != null) obj.SetActive(false);

                if (group.tipObj != null)
                    foreach (var obj in group.tipObj)
                        if (obj != null) obj.SetActive(false);
            }
        }

        /// <summary>
        /// 將非當前步驟的 hasHideObj 物件隱藏。
        /// </summary>
        private void HideStepExceptCurrent(Step step)
        {
            int idx = (int)step;
            if (stepGroups == null) return;

            for (int i = 0; i < stepGroups.Length; i++)
            {
                if (i == idx) continue;
                if (stepGroups[i].hasHideObj == null) continue;
                foreach (var obj in stepGroups[i].hasHideObj)
                    if (obj != null) obj.SetActive(false);
            }
        }

        /// <summary>
        /// 停止閃爍後將指定步驟 tipObj[] 的 Renderer 恢復為可見。
        /// </summary>
        private void RestoreStepRenderers(Step step)
        {
            int idx = (int)step;
            if (stepGroups == null || idx >= stepGroups.Length) return;
            if (stepGroups[idx].tipObj == null) return;

            foreach (var obj in stepGroups[idx].tipObj)
            {
                if (obj == null) continue;
                foreach (var r in obj.GetComponentsInChildren<Renderer>())
                    r.enabled = true;
            }
        }

        /// <summary>
        /// 重置所有 PlacementZone 至初始狀態。
        /// </summary>
        private void ResetAllZones()
        {
            if (placementZones == null) return;
            foreach (var zone in placementZones)
                zone?.ResetZone();
        }

        // ── Coroutine ─────────────────────────────────────────

        /// <summary>
        /// 以 Renderer.enabled 切換實現閃爍效果。
        /// </summary>
        private IEnumerator BlinkRenderers(GameObject[] targets)
        {
            var rendererGroups = new Renderer[targets.Length][];
            for (int i = 0; i < targets.Length; i++)
                rendererGroups[i] = targets[i] != null
                    ? targets[i].GetComponentsInChildren<Renderer>()
                    : new Renderer[0];

            bool visible = true;
            while (true)
            {
                visible = !visible;
                foreach (var renderers in rendererGroups)
                    foreach (var r in renderers)
                        r.enabled = visible;
                yield return new WaitForSeconds(blinkInterval);
            }
        }

        /// <summary>
        /// 等待指定秒數後呼叫 CompletePhase()，直接跳轉到 Phase 4。
        /// </summary>
        private IEnumerator CompletePhaseAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            CompletePhase();
        }

        /*private void Update()
        {
            if(Input.GetKeyDown(KeyCode.Space))
                AdvanceStep();
        }*/
    }
}
