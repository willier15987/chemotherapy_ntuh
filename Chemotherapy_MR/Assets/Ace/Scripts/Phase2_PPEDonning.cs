using UnityEngine;
using UnityEngine.Video;
using System.Collections;

namespace Ace.Tutorial
{
    /// <summary>
    /// Phase 2：個人防護裝備（PPE）穿戴引導。
    ///
    /// 流程：
    ///   Intro → HairCap → Goggles → Gown → ShoeCovers → Gloves → Complete
    ///
    /// 每個穿戴步驟（HairCap～Gloves）顯示：
    ///   - 大螢幕影片（VideoPlayer 播放對應 VideoClip）
    ///   - Ghost Avatar 播放對應動畫
    ///   - InstructionPanel 模式 B（上一步 + 確認已穿戴）
    ///
    /// 學員可自由切換上一步/下一步回顧影片，直到 Gloves 步驟按確認才推進至 Phase 3。
    /// </summary>
    public class Phase2_PPEDonning : TutorialPhaseBase
    {
        // ── 步驟定義 ──────────────────────────────────────────

        /// <summary>
        /// Phase 2 的內部步驟列舉。
        /// 每個值同時對應 StepTitles/StepBodies/stepGroups/stepVideos/stepAnimationTriggers 的 index。
        /// </summary>
        private enum Step
        {
            Intro,       // 0：說明進入 PPE 流程，單一 Next 按鈕
            HairCap,     // 1：髮帽，導航模式（上一步 + 確認）
            Goggles,     // 2：護目鏡
            Gown,        // 3：防水隔離衣
            ShoeCovers,  // 4：鞋套
            Gloves,      // 5：雙層手套（特寫提示），最後一個穿戴步驟
            Complete     // 6：全部完成，自動切換 Phase 3
        }

        // ── 步驟物件群組 ──────────────────────────────────────

        

        [Header("各步驟物件群組（index 0~6 對應 Intro~Complete，共 7 項）")]
        [SerializeField] private StepGroup[] stepGroups;

        // ── 影片播放 ──────────────────────────────────────────

        [Header("影片播放")]
        [Tooltip("場景中的 VideoPlayer 元件（大螢幕）")]
        [SerializeField] private VideoPlayer videoPlayer;
        [Tooltip("各步驟對應的影片（index 對應 Step，Intro/Complete 可留 null）")]
        [SerializeField] private VideoClip[] stepVideos;
        [SerializeField] GameObject screenObj;

        // ── Ghost Avatar ──────────────────────────────────────

        [Header("Ghost Avatar")]
        [Tooltip("虛擬人體教練的 Animator 元件")]
        [SerializeField] private Animator avatarAnimator;
        [Tooltip("各步驟對應的 Animator Trigger 名稱（Intro/Complete 可留空）")]
        [SerializeField] private string[] stepAnimationTriggers;
        [SerializeField] GameObject avatarObj;

        [Header("閃爍設定")]
        [SerializeField] private float blinkInterval = 0.5f;

        // ── 步驟文字內容 ──────────────────────────────────────

        /// <summary>各步驟說明面板標題（共 7 項，index 對應 Step 枚舉值）</summary>
        private static readonly string[] StepTitles = new[]
        {
            "Phase 2：個人防護裝備穿戴",  // 0 - Intro
            "步驟 1：佩戴髮帽",            // 1 - HairCap
            "步驟 2：佩戴護目鏡",          // 2 - Goggles
            "步驟 3：穿著防水隔離衣",       // 3 - Gown
            "步驟 4：穿著鞋套",            // 4 - ShoeCovers
            "步驟 5：戴上雙層手套",        // 5 - Gloves
            "PPE 穿戴完成",               // 6 - Complete
        };

        /// <summary>各步驟說明面板內文（共 7 項，index 對應 Step 枚舉值）</summary>
        private static readonly string[] StepBodies = new[]
        {
            "請依序穿戴個人防護裝備。\n觀看示範影片後，按「下一步」開始。",                                     // 0 - Intro
            "請依照示範戴上髮帽。\n完成後按「確認已穿戴」繼續。",                                               // 1 - HairCap
            "請依照示範戴上護目鏡。\n完成後按「確認已穿戴」繼續。",                                             // 2 - Goggles
            "請依照示範穿上防水隔離衣。\n完成後按「確認已穿戴」繼續。",                                         // 3 - Gown
            "請依照示範穿上鞋套。\n完成後按「確認已穿戴」繼續。",                                               // 4 - ShoeCovers
            "請依照示範戴上雙層手套。\n注意：內層手套在袖口內，外層手套包覆袖口外。\n完成後按「確認已穿戴」繼續。", // 5 - Gloves
            "PPE 穿戴完成！\n即將進入溢灑處理階段。",                                                          // 6 - Complete
        };

        // ── 內部狀態 ──────────────────────────────────────────

        private Step currentStep = Step.Intro;
        private Coroutine blinkCoroutine;

        // ─────────────────────────────────────────────────────

        /// <summary>
        /// Phase 進入時：隱藏所有步驟物件，從 Intro 開始。
        /// </summary>
        public override void OnPhaseEnter()
        {
            //HideAllStepObjects();
            currentStep = Step.Intro;
            EnterStep(currentStep);
        }

        /// <summary>
        /// Phase 離開時：停止所有 Coroutine、隱藏所有步驟物件、停止影片、清除字幕。
        /// </summary>
        public override void OnPhaseExit()
        {
            StopAllCoroutines();
            //HideAllStepObjects();
            Manager.HideSubtitle();

            if (videoPlayer != null)
                videoPlayer.Stop();
        }

        /// <summary>
        /// 學員按下「確認已穿戴 / Next」時由 TutorialManager 呼叫。
        /// 永遠回傳 false（Phase 自行管理切換時機）。
        /// 在 Complete 步驟以外推進至下一步驟；Complete 步驟才呼叫 RequestNextPhase。
        /// </summary>
        public override bool OnNextRequested()
        {
            AdvanceStep();
            return false;
        }

        /// <summary>
        /// 學員按下「上一步」時由 TutorialManager 呼叫。
        /// Intro 步驟時無效（已在 InstructionPanel 隱藏按鈕，但保留防呆判斷）。
        /// </summary>
        public override void OnPreviousRequested()
        {
            if (currentStep <= Step.Intro) return;
            GoBackStep();
        }

        // ── 步驟推進 ──────────────────────────────────────────

        /// <summary>
        /// 前進至下一步驟（index + 1）。
        /// 若到達 Complete 步驟則延遲後自動切換 Phase 3。
        /// </summary>
        private void AdvanceStep()
        {
            ExitStep(currentStep);
            currentStep = (Step)((int)currentStep + 1);
            EnterStep(currentStep);
        }

        /// <summary>
        /// 回退至上一步驟（index - 1）。
        /// </summary>
        private void GoBackStep()
        {
            ExitStep(currentStep);
            currentStep = (Step)((int)currentStep - 1);
            EnterStep(currentStep);
        }

        /// <summary>
        /// 進入指定步驟：顯示對應物件群組、播放影片與 Avatar 動畫、更新說明面板。
        /// Intro 使用模式 A（單一 Next），HairCap～Gloves 使用模式 B（上一步 + 確認），
        /// Complete 隱藏所有按鈕並自動推進。
        /// </summary>
        /// <param name="step">要進入的步驟</param>
        private void EnterStep(Step step)
        {
            int idx = (int)step;

            Manager.ShowSubtitle(StepBodies[idx]);
            ShowStepObjects(step);
            PlayVideo(idx);
            PlayAvatarAnimation(idx);

            switch (step)
            {
                case Step.Intro:
                    // 模式 A：單一 Next，無上一步
                    Manager.SetInstruction(StepTitles[idx], StepBodies[idx], showNext: true);
                    screenObj.SetActive(false);
                    avatarObj.SetActive(false);
                    break;

                case Step.HairCap:
                    Manager.SetInstructionWithNavigation(StepTitles[idx], StepBodies[idx], showPrevious: true);
                    screenObj.SetActive(true);
                    avatarObj.SetActive(true);
                    break;
                case Step.Goggles:
                case Step.Gown:
                case Step.ShoeCovers:
                    // 模式 B：顯示上一步 + 確認
                    Manager.SetInstructionWithNavigation(StepTitles[idx], StepBodies[idx], showPrevious: true);
                    break;

                case Step.Gloves:
                    // 模式 B：顯示上一步 + 確認（手套為最後一個穿戴步驟）
                    Manager.SetInstructionWithNavigation(StepTitles[idx], StepBodies[idx], showPrevious: true);
                    screenObj.SetActive(true);
                    avatarObj.SetActive(true);
                    break;

                case Step.Complete:
                    screenObj.SetActive(false);
                    avatarObj.SetActive(false);
                    // 無按鈕：顯示完成訊息後自動切換 Phase 3
                    Manager.SetInstruction(StepTitles[idx], StepBodies[idx], showNext: false);
                    Manager.HideSubtitle();
                    StartCoroutine(CompletePhaseAfter(2f));
                    break;
            }
        }

        /// <summary>
        /// 離開指定步驟時的收尾：停止閃爍 Coroutine 並恢復 Renderer 可見性。
        /// </summary>
        /// <param name="step">即將離開的步驟</param>
        private void ExitStep(Step step)
        {
            if (blinkCoroutine != null)
            {
                StopCoroutine(blinkCoroutine);
                blinkCoroutine = null;
                RestoreStepRenderers(step);
            }
        }

        // ── 影片與 Avatar ─────────────────────────────────────

        /// <summary>
        /// 播放指定 index 的影片。
        /// stepVideos[idx] 為 null 時停止播放（Intro/Complete 步驟）。
        /// VideoPlayer 或 stepVideos 未設定時安全跳過。
        /// </summary>
        /// <param name="idx">步驟 index</param>
        private void PlayVideo(int idx)
        {
            if (videoPlayer == null) return;
            if (stepVideos == null || idx >= stepVideos.Length)
            {
                videoPlayer.Stop();
                return;
            }

            var clip = stepVideos[idx];
            if (clip == null)
            {
                videoPlayer.Stop();
                return;
            }

            videoPlayer.clip = clip;
            videoPlayer.Play();
        }

        /// <summary>
        /// 觸發 Avatar Animator 播放指定步驟的動畫。
        /// stepAnimationTriggers[idx] 為空字串或 Animator 未設定時安全跳過。
        /// </summary>
        /// <param name="idx">步驟 index</param>
        private void PlayAvatarAnimation(int idx)
        {
            if (avatarAnimator == null) return;
            if (stepAnimationTriggers == null || idx >= stepAnimationTriggers.Length) return;

            string trigger = stepAnimationTriggers[idx];
            if (string.IsNullOrEmpty(trigger)) return;

            avatarAnimator.SetTrigger(trigger);
        }

        // ── 步驟物件群組管理 ──────────────────────────────────

        /// <summary>
        /// 顯示指定步驟的物件群組，並隱藏其他所有步驟的物件。
        /// stepObj[] 直接 SetActive(true)；tipObj[] 啟動 Renderer 閃爍 Coroutine。
        /// </summary>
        /// <param name="step">要顯示的步驟</param>
        private void ShowStepObjects(Step step)
        {
            int idx = (int)step;

            // 先隱藏所有其他步驟的物件
            //HideAllStepObjectsExcept(idx);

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
        /// 隱藏所有步驟的全部物件（stepObj + tipObj）。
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

        /// <summary>
        /// 指定 index 以外的所有步驟物件 SetActive(false)。
        /// 在 ShowStepObjects 呼叫前執行，確保每次只有當前步驟的物件可見。
        /// </summary>
        /// <param name="currentIdx">要保留的步驟 index</param>
        private void HideAllStepObjectsExcept(int currentIdx)
        {
            if (stepGroups == null) return;
            for (int i = 0; i < stepGroups.Length; i++)
            {
                if (i == currentIdx) continue;
                var group = stepGroups[i];

                if (group.stepObj != null)
                    foreach (var obj in group.stepObj)
                        if (obj != null) obj.SetActive(false);

                if (group.tipObj != null)
                    foreach (var obj in group.tipObj)
                        if (obj != null) obj.SetActive(false);
            }
        }

        /// <summary>
        /// 停止閃爍後將指定步驟 tipObj[] 的所有 Renderer 恢復為可見。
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
        private System.Collections.IEnumerator BlinkRenderers(GameObject[] targets)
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
        /// 等待指定秒數後呼叫 CompletePhase()，直接跳轉到 Phase 3。
        /// 繞過 OnNextRequested() 的檢查，不需要在 Complete 步驟做特殊判斷。
        /// </summary>
        /// <param name="seconds">等待秒數</param>
        private IEnumerator CompletePhaseAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            CompletePhase();
        }

        /*private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space))
                AdvanceStep();
        }*/
    }
}
