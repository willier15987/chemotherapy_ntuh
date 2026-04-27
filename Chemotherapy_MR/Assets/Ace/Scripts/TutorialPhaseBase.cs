using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 每個教學 Phase 的抽象基底類別。
    /// 所有 Phase 腳本（Phase1～Phase6）都必須繼承此類別，
    /// 並覆寫對應的生命週期方法來實作各自的互動邏輯。
    /// </summary>
    public abstract class TutorialPhaseBase : MonoBehaviour
    {
        [Header("Phase Info")]
        [SerializeField] protected string phaseName;
        [TextArea(2, 4)]
        [SerializeField] protected string phaseDescription;

        /// <summary>
        /// 對 TutorialManager 的參考，由 Initialize() 注入。
        /// 子類別可透過此屬性呼叫 ShowSubtitle、SetInstruction 等便利方法。
        /// </summary>
        protected TutorialManager Manager { get; private set; }

        /// <summary>
        /// 由 TutorialManager 在場景啟動時呼叫，將自身參考注入給各 Phase。
        /// 子類別若需要在初始化時做額外設定，可覆寫此方法並呼叫 base.Initialize(manager)。
        /// </summary>
        /// <param name="manager">場景中的 TutorialManager 實例</param>
        public virtual void Initialize(TutorialManager manager)
        {
            Manager = manager;
        }

        /// <summary>
        /// 進入此 Phase 時由 TutorialManager 呼叫。
        /// 用於啟動視覺提示、顯示說明面板、初始化步驟狀態等。
        /// </summary>
        public virtual void OnPhaseEnter() { }

        /// <summary>
        /// 離開此 Phase 時由 TutorialManager 呼叫。
        /// 用於停止 Coroutine、隱藏場景物件、清除事件監聽等收尾工作。
        /// </summary>
        public virtual void OnPhaseExit() { }

        /// <summary>
        /// 每幀由 TutorialManager.Update() 驅動。
        /// 若 Phase 需要逐幀偵測（如手部距離、計時器更新），可在此覆寫。
        /// </summary>
        public virtual void OnPhaseUpdate() { }

        /// <summary>
        /// 學員按下說明面板的「下一步」按鈕時，由 TutorialManager 呼叫。
        /// 回傳 true：允許 TutorialManager 自動切換到下一個 Phase。
        /// 回傳 false：Phase 自行管理切換時機（例如步驟尚未完成，或由 Phase 在內部呼叫 Manager.RequestNextPhase()）。
        /// </summary>
        public virtual bool OnNextRequested() => true;

        /// <summary>
        /// 學員按下說明面板的「上一步」按鈕時，由 TutorialManager 呼叫。
        /// 預設空實作（大多數 Phase 不需要上一步功能）。
        /// 需要上一步的 Phase（如 Phase2）覆寫此方法實作內部 index - 1 的邏輯。
        /// </summary>
        public virtual void OnPreviousRequested() { }

        /// <summary>
        /// Phase 完成時由子類別呼叫，直接跳轉到下一個 Phase，繞過 OnNextRequested() 的檢查。
        /// 用於 CompletePhaseAfter Coroutine 等程式碼主動觸發的過場，
        /// 避免子類別需要在 OnNextRequested() 裡對 Complete 步驟做特殊判斷。
        /// </summary>
        protected void CompletePhase()
        {
            int nextIndex = (int)Manager.CurrentPhaseID + 1;
            Manager.GoToPhase((TutorialPhaseID)nextIndex);
        }

        /// <summary>此 Phase 的顯示名稱（Inspector 中設定）</summary>
        public string PhaseName => phaseName;
    }

}
