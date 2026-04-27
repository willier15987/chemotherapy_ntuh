using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Ace.Tutorial
{
    /// <summary>
    /// 教學流程的 Phase 識別碼。
    /// 對應 phases 清單的 index（0 = Phase1，依此類推）。
    /// None 代表尚未開始；Completed 代表全部完成。
    /// </summary>
    public enum TutorialPhaseID
    {
        None = -1,
        Phase1_InitialResponse   = 0,
        Phase2_PPEDonning        = 1,
        Phase3_MaterialPrep      = 2,
        Phase4_Cleaning          = 3,
        Phase5_PPERemoval        = 4,
        Phase6_FinalCleanup      = 5,
        Completed                = 6
    }

    /// <summary>
    /// 教學流程主控器。
    /// 掛在場景中的 TutorialManager GameObject 上。
    /// 負責依序驅動各 Phase 的生命週期（Enter / Update / Exit），
    /// 並提供字幕、說明面板的便利呼叫入口供各 Phase 使用。
    /// 各 Phase 腳本掛在子物件上，並依序拖入 Inspector 的 phases 清單。
    /// </summary>
    public class TutorialManager : MonoBehaviour
    {
        [SerializeField]
        bool isDebugMode = false;

        [Header("Phases（依序拖入 Phase1~6 的腳本）")]
        [SerializeField] private List<TutorialPhaseBase> phases = new();

        [Header("UI References")]
        [SerializeField] private SubtitleDisplay subtitleDisplay;
        [SerializeField] private InstructionPanel instructionPanel;

        [Header("Events")]
        /// <summary>每次切換 Phase 時觸發，參數為新 Phase 的 ID</summary>
        public UnityEvent<TutorialPhaseID> onPhaseChanged;
        /// <summary>所有 Phase 完成後觸發</summary>
        public UnityEvent onTutorialCompleted;

        /// <summary>目前正在執行的 Phase ID（唯讀）</summary>
        public TutorialPhaseID CurrentPhaseID { get; private set; } = TutorialPhaseID.None;

        /// <summary>目前正在執行的 Phase 腳本實例（唯讀）</summary>
        public TutorialPhaseBase CurrentPhase { get; private set; }

        // ── 對外 API ──────────────────────────────────────────

        /// <summary>字幕顯示器，供各 Phase 直接取用</summary>
        public SubtitleDisplay Subtitle => subtitleDisplay;

        /// <summary>說明面板，供各 Phase 直接取用</summary>
        public InstructionPanel Instruction => instructionPanel;

        // ─────────────────────────────────────────────────────

        /// <summary>
        /// Unity 生命週期：初始化所有 Phase 並啟動教學。
        /// 所有 Phase 腳本在此時接收到 Manager 的參考（Initialize）。
        /// </summary>
        private void Start()
        {
            foreach (var phase in phases)
                phase.Initialize(this);

            StartTutorial();
        }

        /// <summary>
        /// Unity 生命週期：每幀驅動目前 Phase 的 OnPhaseUpdate()。
        /// </summary>
        private void Update()
        {
            CurrentPhase?.OnPhaseUpdate();
        }

        // ── 流程控制 ──────────────────────────────────────────

        /// <summary>
        /// 從 Phase1 開始整個教學流程。
        /// 通常在 Start() 內自動呼叫，也可由外部（如重試按鈕）手動呼叫。
        /// </summary>
        public void StartTutorial()
        {
            GoToPhase(TutorialPhaseID.Phase1_InitialResponse);
        }

        /// <summary>
        /// 請求執行上一步，由說明面板的「上一步」按鈕呼叫。
        /// 直接轉發給目前 Phase 的 OnPreviousRequested()，由 Phase 自行決定行為。
        /// TutorialManager 不介入 Phase 內部的步驟管理。
        /// </summary>
        public void RequestPreviousStep()
        {
            CurrentPhase?.OnPreviousRequested();
        }

        /// <summary>
        /// 請求切換到下一個 Phase，由說明面板的「下一步」按鈕呼叫。
        /// 先詢問目前 Phase 是否同意切換（OnNextRequested），
        /// 若同意則自動跳到 index+1 的 Phase；若已是最後一個則完成教學。
        /// </summary>
        public void RequestNextPhase()
        {
            Debug.Log("前往下一個教案步驟");

            if (CurrentPhase != null && !CurrentPhase.OnNextRequested())
            {
                Debug.Log("被拒絕前往下一步");
                return; // Phase 拒絕切換（例如步驟未完成）
            }
                

            int next = (int)CurrentPhaseID + 1;
            if (next >= phases.Count)
            {

                Debug.Log("完成所有教案");
                CompleteTutorial();
                return;
            }

            GoToPhase((TutorialPhaseID)next);
        }

        /// <summary>
        /// 直接跳轉到指定的 Phase（支援跨 Phase 跳轉，例如重試某 Phase）。
        /// 會先呼叫舊 Phase 的 OnPhaseExit()，再呼叫新 Phase 的 OnPhaseEnter()。
        /// 若目標 ID 與目前相同則不做任何事。
        /// </summary>
        /// <param name="phaseID">要跳轉的目標 Phase ID</param>
        public void GoToPhase(TutorialPhaseID phaseID)
        {
            Debug.Log("前往Phase :" + ((int)phaseID).ToString());
            if (phaseID == CurrentPhaseID) return;

            // 離開舊 Phase
            CurrentPhase?.OnPhaseExit();

            // 進入新 Phase
            CurrentPhaseID = phaseID;
            int index = (int)phaseID;

            if (index < 0 || index >= phases.Count)
            {
                Debug.LogWarning($"[TutorialManager] Phase index {index} 超出範圍");
                return;
            }

            CurrentPhase = phases[index];
            CurrentPhase.OnPhaseEnter();
            onPhaseChanged?.Invoke(phaseID);

            Debug.Log($"[TutorialManager] → {phaseID}");
        }

        /// <summary>
        /// 所有 Phase 完成後呼叫。
        /// 清除目前 Phase 參考並觸發 onTutorialCompleted 事件。
        /// </summary>
        private void CompleteTutorial()
        {
            CurrentPhase?.OnPhaseExit();
            CurrentPhase = null;
            CurrentPhaseID = TutorialPhaseID.Completed;
            onPhaseChanged?.Invoke(TutorialPhaseID.Completed);
            onTutorialCompleted?.Invoke();
            Debug.Log("[TutorialManager] 教學完成！");
        }

        // ── 便利方法（供各 Phase 腳本呼叫）─────────────────────

        /// <summary>
        /// 顯示底部字幕文字。
        /// duration > 0 秒後自動淡出；= 0 則持續顯示直到呼叫 HideSubtitle()。
        /// </summary>
        /// <param name="text">要顯示的字幕內容</param>
        /// <param name="duration">自動隱藏的秒數（0 = 不自動隱藏）</param>
        public void ShowSubtitle(string text, float duration = 0f)
            => subtitleDisplay?.Show(text, duration);

        /// <summary>
        /// 隱藏字幕（淡出）。
        /// </summary>
        public void HideSubtitle()
            => subtitleDisplay?.Hide();

        /// <summary>
        /// 更新說明面板為模式 A（單一 Next 按鈕）。
        /// 呼叫後面板會自動顯示（SetActive true）。
        /// </summary>
        /// <param name="titleText">面板上方的大標題</param>
        /// <param name="bodyText">面板的說明內文</param>
        /// <param name="showNext">是否顯示「下一步」按鈕（預設 true）</param>
        public void SetInstruction(string titleText, string bodyText, bool showNext = true)
            => instructionPanel?.SetContent(titleText, bodyText, showNext || isDebugMode);

        /// <summary>
        /// 更新說明面板為模式 B（上一步 + 確認雙按鈕）。
        /// 供需要導航功能的 Phase（如 Phase2）呼叫。
        /// </summary>
        /// <param name="titleText">面板上方的大標題</param>
        /// <param name="bodyText">面板的說明內文</param>
        /// <param name="showPrevious">是否顯示「上一步」按鈕（Intro 步驟傳 false）</param>
        public void SetInstructionWithNavigation(string titleText, string bodyText, bool showPrevious = true)
            => instructionPanel?.SetContentWithNavigation(titleText, bodyText, showPrevious || isDebugMode);
    }
}


/// <summary>
/// 單一步驟的場景物件群組，與 Phase 1 相同架構。
/// stepObj[]：進入步驟時 SetActive(true) 靜態顯示。
/// tipObj[]：進入步驟時啟動 Renderer.enabled 閃爍（物件保持 Active）。
/// </summary>
[System.Serializable]
public class StepGroup
{
    public string stepDescription;
    [Tooltip("步驟操作物件")]
    public GameObject[] stepObj;
    [Tooltip("步驟提示")]
    public GameObject[] tipObj;
    [Tooltip("步驟結束時需要隱藏的物件")]
    public GameObject[] hasHideObj;
    [Tooltip("步驟結束時需要凍結的物件")]
    public GameObject[] freezeObj;
}
