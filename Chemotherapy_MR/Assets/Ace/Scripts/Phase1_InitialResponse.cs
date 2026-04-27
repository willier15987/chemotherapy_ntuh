using Oculus.Interaction;
using Oculus.Interaction.Samples;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static Oculus.Interaction.Samples.MRPassthrough;
using static OVRPlugin;

namespace Ace.Tutorial
{
    /// <summary>
    /// Phase 1：初始應變與場地管制。
    /// 學員依序完成以下步驟後，Phase 自動切換至 Phase 2：
    /// Intro → WearMask → MarkZone → PlaceWarning → PullCordon → Complete
    /// </summary>
    public class Phase1_InitialResponse : TutorialPhaseBase
    {
        // ── 步驟定義 ──────────────────────────────────────────

        /// <summary>
        /// Phase 1 的內部步驟列舉。
        /// 每個值同時對應 StepTitles/StepBodies 陣列的 index，
        /// 以及 stepGroups 陣列的 index。
        /// </summary>
        private enum Step
        {
            Intro,          // 0：說明情境，等待學員按 Next
            WearMask,       // 1：佩戴 N95 口罩（等待 WearableItem.OnWorn 事件）
            MarkZone,       // 2：顯示污染區平面，2.5 秒後自動推進
            PlaceWarning,   // 3：閃爍發光點，偵測警告牌放置後自動推進
            PullCordon,     // 4：啟動 CordonSystem，等待繩捲圍繞完成
            Complete        // 5：顯示屏障特效，3 秒後自動切換到 Phase 2
        }

        // ── 步驟物件群組 ──────────────────────────────────────

        /// <summary>
        /// 單一步驟的場景物件群組。
        /// show  : 進入此步驟時 SetActive(true) 靜態顯示的物件。
        /// blink : 進入此步驟時啟動閃爍的物件（使用 Renderer.enabled 切換，
        ///         物件保持 Active，Rigidbody 不受影響）。
        /// </summary>
        /*[System.Serializable]
        private class StepGroup
        {
            public string stepDescription;
            [Tooltip("進入步驟時靜態顯示的物件（SetActive true）")]
            public GameObject[] stepObj;
            [Tooltip("進入步驟時閃爍的物件（Renderer.enabled 切換，物件保持 Active）")]
            public GameObject[] tipObj;
            [Tooltip("步驟結束時需要隱藏的物件")]
            public GameObject[] hasHideObj;
            [Tooltip("步驟結束時需要凍結的物件")]
            public GameObject[] freezeObj;
        }*/

        [Header("各步驟物件群組（index 0~5 對應 Intro~Complete）")]
        [Tooltip("陣列長度必須等於 Step 枚舉的數量（6）")]
        [SerializeField] private StepGroup[] stepGroups;

        // ── 功能性物件（需要程式碼參考的特定元件）────────────

        [Header("功能性物件（Inspector 拖入）")]
        [Tooltip("N95 口罩上的 WearableItem 元件，偵測佩戴事件")]
        [SerializeField] private WearableItem n95Wearable;
        [Tooltip("警戒線系統管理器，PullCordon 步驟使用")]
        [SerializeField] private CordonSystem cordonSystem;

        [Header("閃爍設定")]
        [SerializeField] private float blinkInterval = 0.5f;

        // ── 步驟文字內容 ──────────────────────────────────────

        /// <summary>各步驟說明面板標題（index 對應 Step 枚舉值，共 6 項）</summary>
        private static readonly string[] StepTitles = new[]
        {
            "Phase 1：初始應變",        // 0 - Intro
            "步驟 1：佩戴 N95 口罩",    // 1 - WearMask
            "步驟 2：標記污染區",        // 2 - MarkZone
            "步驟 3：放置警告牌",        // 3 - PlaceWarning
            "步驟 4：拉起警戒線",        // 4 - PullCordon
            "場地管制完成",              // 5 - Complete
        };

        /// <summary>各步驟說明面板內文與字幕（index 對應 Step 枚舉值，共 6 項）</summary>
        private static readonly string[] StepBodies = new[]
        {
            "發生化療藥品溢灑，請立即採取行動。\n確認周圍人員安全後，按「下一步」繼續。",   // 0 - Intro
            "請拿起 N95 口罩並配戴至臉上。",                                               // 1 - WearMask
            "發現污染區（紅色區域）。\n請勿讓他人進入此區域。",                            // 2 - MarkZone
            "請將警告牌放置於發光位置。",                                                   // 3 - PlaceWarning
            "標示汙染區範圍，管制人員走動，避免擴大汙染。",                            // 4 - PullCordon
            "場地管制完成！\n防護屏障已建立，即將進入個人防護裝備穿戴階段。",                  // 5 - Complete
        };

        // ── 內部狀態 ──────────────────────────────────────────

        private Step currentStep = Step.Intro;
        private Coroutine blinkCoroutine;

        /// <summary>
        /// true = 目前步驟接受 Next 按鈕；
        /// false = 等待特定事件（佩戴、放置、圍繞完成），Next 按鈕無效。
        /// </summary>
        private bool waitingForNext = true;

        // ─────────────────────────────────────────────────────

        /// <summary>
        /// Phase 進入時：隱藏所有步驟物件，從 Intro 開始。
        /// </summary>
        public override void OnPhaseEnter()
        {
            //HideAllStepObjects();
            currentStep = Step.Intro;
            EnterStep(currentStep);
            cordonSystem.Init();

            PassThrough.IsPassThroughOn = true;
        }

        /// <summary>
        /// Phase 離開時：停止所有 Coroutine、隱藏所有步驟物件、清除字幕。
        /// </summary>
        public override void OnPhaseExit()
        {
            StopAllCoroutines();
            //HideAllStepObjects();
            Manager.HideSubtitle();
        }

        /// <summary>
        /// 學員按下「下一步」時由 TutorialManager 呼叫。
        /// waitingForNext = false 時（如 WearMask、PullCordon）拒絕推進。
        /// Phase 完成時改由 CompletePhaseAfter 呼叫 CompletePhase()，不走此路徑。
        /// </summary>
        public override bool OnNextRequested()
        {
            if (!waitingForNext) return false;
            AdvanceStep();
            return false;
        }

        // ── 步驟推進 ──────────────────────────────────────────

        /// <summary>
        /// 結束目前步驟，index +1 進入下一步驟。
        /// </summary>
        private void AdvanceStep()
        {
            Debug.Log("前往下一步");
            ExitStep(currentStep);
            currentStep = (Step)((int)currentStep + 1);
            EnterStep(currentStep);
        }

        /// <summary>
        /// 進入指定步驟：顯示對應物件群組、更新說明面板與字幕，並執行步驟專屬邏輯。
        /// </summary>
        /// <param name="step">要進入的步驟</param>
        private void EnterStep(Step step)
        {
            waitingForNext = true;
            int idx = (int)step;

            // 以下步驟不顯示 Next 按鈕（等待特定事件或自動推進）
            bool showNext = step != Step.WearMask
                         //&& step != Step.MarkZone
                         && step != Step.PlaceWarning
                         && step != Step.Complete;

            Manager.SetInstruction(StepTitles[idx], StepBodies[idx], showNext);
            Manager.ShowSubtitle(StepBodies[idx]);

            // 顯示此步驟的物件群組（stepObj 靜態顯示、tipObj 啟動閃爍）
            ShowStepObjects(step);

            switch (step)
            {
                case Step.Intro:
                    // 無額外邏輯，等待學員按 Next
                    break;

                case Step.WearMask:
                    // 禁用 Next：等待 WearableItem.OnWorn 事件（學員佩戴口罩）
                    waitingForNext = false;
                    if (n95Wearable != null)
                        n95Wearable.OnWorn.AddListener(OnMaskWorn);
                    break;

                case Step.MarkZone:
                    // 顯示污染區後 2.5 秒自動推進，無需學員操作
                    //StartCoroutine(AutoAdvanceAfter(2.5f));
                    break;

                case Step.PlaceWarning:
                    // 禁用 Next：等待外部呼叫 NotifyWarningSignPlaced()（警告牌放置到位）
                    signPlaceCount = 0;
                    signObjs.Clear();
                    waitingForNext = false;
                    break;

                case Step.PullCordon:
                    // 禁用 Next：等待 CordonSystem.onCordonComplete（繩捲圍繞完成）
                    waitingForNext = false;
                    cordonSystem.Init();
                    cordonSystem.StartLine();
                    if (cordonSystem != null)
                    {
                        cordonSystem.ResetCordon();
                        cordonSystem.onCordonComplete.AddListener(OnCordonComplete);
                    }
                    break;

                case Step.Complete:
                    // Next 按鈕已隱藏（showNext: false），不需要設 waitingForNext
                    // 3 秒後由 CompletePhase() 直接跳轉，繞過 OnNextRequested()
                    Manager.HideSubtitle();
                    Manager.SetInstruction(StepTitles[idx], StepBodies[idx], false);
                    StartCoroutine(CompletePhaseAfter(3f));
                    break;
            }
        }

        /// <summary>
        /// 離開指定步驟時的收尾：
        /// 停止閃爍 Coroutine 並確保物件 Renderer 恢復可見（不凍結在隱藏狀態），
        /// 清除尚未觸發的事件監聽（防止步驟重進時重複訂閱）。
        /// </summary>
        /// <param name="step">即將離開的步驟</param>
        private void ExitStep(Step step)
        {
            // 停止閃爍，恢復該步驟 tipObj 物件的 Renderer 可見性
            if (blinkCoroutine != null)
            {
                StopCoroutine(blinkCoroutine);
                blinkCoroutine = null;
                RestoreStepRenderers(step);
            }

            // 清除事件監聽
            if (step == Step.WearMask && n95Wearable != null)
                n95Wearable.OnWorn.RemoveListener(OnMaskWorn);

            if (step == Step.PullCordon && cordonSystem != null)
                cordonSystem.onCordonComplete.RemoveListener(OnCordonComplete);
        }

        // ── 外部事件回呼 ──────────────────────────────────────

        /// <summary>
        /// WearableItem.OnWorn 事件回呼：N95 口罩佩戴完成，推進至 MarkZone。
        /// </summary>
        private void OnMaskWorn()
        {
            if (n95Wearable != null)
                n95Wearable.OnWorn.RemoveListener(OnMaskWorn);
            AdvanceStep();
        }

        /// <summary>
        /// 警告牌放置完成時由外部呼叫（warningSignGlowPoint 上的觸發器腳本）。
        /// 只有目前在 PlaceWarning 步驟時才有效，防止誤觸。
        /// </summary>

        int signPlaceCount = 0;
        List<GameObject> signObjs = new List<GameObject>();
        public void NotifyWarningSignPlaced(GameObject _obj)
        {
            if (currentStep != Step.PlaceWarning) return;
            if (signObjs.Contains(_obj))
                return;

            signObjs.Add(_obj);
            signPlaceCount++;
            Debug.Log("告示牌已放置：" +  signPlaceCount.ToString());
            if (signPlaceCount == 2)
                AdvanceStep();
        }

        /// <summary>
        /// CordonSystem.onCordonComplete 事件回呼：繩捲圍繞完成，推進至 Complete。
        /// </summary>
        private void OnCordonComplete()
        {
            if (cordonSystem != null)
                cordonSystem.onCordonComplete.RemoveListener(OnCordonComplete);
            AdvanceStep();
        }

        // ── 步驟物件群組管理 ──────────────────────────────────

        /// <summary>
        /// 顯示指定步驟的物件群組：
        /// stepObj[] 直接 SetActive(true)；
        /// tipObj[] SetActive(true) 後啟動 Renderer 閃爍 Coroutine。
        /// </summary>
        /// <param name="step">要顯示的步驟</param>
        private void ShowStepObjects(Step step)
        {
            int idx = (int)step;
            if (stepGroups == null || idx >= stepGroups.Length) return;

            StepGroup group = stepGroups[idx];

            if (group.tipObj != null && group.tipObj.Length > 0)
            {
                foreach (var obj in group.tipObj)
                    if (obj != null) obj.SetActive(true);
                blinkCoroutine = StartCoroutine(BlinkRenderers(group.tipObj));
            }
        }

        /// <summary>
        /// 所有步驟的全部物件（stepObj + tipObj）一律 SetActive(false)。
        /// 在 OnPhaseEnter 與 OnPhaseExit 時呼叫，確保場景乾淨。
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

        void HideStepExceptCurrentStep(Step step)
        {
            int idx = (int)step;
            if (stepGroups == null || idx >= stepGroups.Length) return;

            for(int i = 0;i < stepGroups.Length;i++)
            {
                if(i != idx)
                {
                    
                    foreach (var obj in stepGroups[i].hasHideObj)
                    {
                        if (obj != null) obj.SetActive(false);
                    }
                }
            }
        }

        void FreezObj(Step _step)
        {
            int idx = (int)_step;
            if (stepGroups == null || idx >= stepGroups.Length) return;

            for (int i = 0; i < stepGroups.Length; i++)
            {
                if (i != idx)
                {

                    foreach (var obj in stepGroups[i].freezeObj)
                    {
                        if (obj != null)
                        {
                            obj.GetComponent<Rigidbody>().isKinematic = true;
                            obj.GetComponent<Grabbable>().enabled = false;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 停止閃爍後，將指定步驟 tipObj[] 中所有物件的 Renderer 恢復為可見。
        /// Coroutine 停止時 Renderer 可能處於 enabled=false 狀態，此方法強制還原。
        /// </summary>
        /// <param name="step">剛停止閃爍的步驟</param>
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

        // ── Coroutine ─────────────────────────────────────────

        /// <summary>
        /// 以 Renderer.enabled 切換實現閃爍效果。
        /// 物件本身保持 SetActive(true)，Rigidbody 仍正常運作，不會因隱藏而掉落。
        /// 啟動前預先取得所有子 Renderer 以避免每幀 GetComponent 的開銷。
        /// </summary>
        /// <param name="targets">要閃爍的物件陣列</param>
        private IEnumerator BlinkRenderers(GameObject[] targets)
        {
            // 預先快取所有子 Renderer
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
        /// 等待指定秒數後自動呼叫 AdvanceStep()。
        /// 用於不需學員操作、自動推進的步驟（如 MarkZone）。
        /// </summary>
        /// <param name="seconds">等待秒數</param>
        private IEnumerator AutoAdvanceAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            AdvanceStep();
        }

        /// <summary>
        /// 等待指定秒數後呼叫 CompletePhase()，直接跳轉到 Phase 2。
        /// 繞過 OnNextRequested() 的檢查，不需要在 Complete 步驟做特殊判斷。
        /// </summary>
        /// <param name="seconds">等待秒數</param>
        private IEnumerator CompletePhaseAfter(float seconds)
        {
            Debug.Log("三秒後前往下個教案");
            yield return new WaitForSeconds(seconds);
            CompletePhase();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space))
                AdvanceStep();
        }
    }
}
