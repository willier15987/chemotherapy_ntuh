using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ace.Tutorial
{
    /// <summary>
    /// 說明面板的內容控制器。
    /// 掛在 UI_Sample 或其子物件上。
    /// Meta 的 Panel Building Block 本身負責跟隨玩家與手部互動，此腳本只負責控制面板內文字與按鈕的顯示。
    ///
    /// 支援兩種按鈕模式：
    ///   模式 A（單一 Next）：只顯示「下一步」Toggle，適用於大多數 Phase。
    ///   模式 B（導航模式）：同時顯示「上一步」與「確認」兩個 Toggle，適用於 Phase 2 等需要回顧的 Phase。
    ///
    /// 所有按鈕使用 Toggle 而非 Button，以兼容 Meta ISDK 的手部 Poke/Ray 互動。
    /// </summary>
    public class InstructionPanel : MonoBehaviour
    {
        [Header("文字（從 Panel 內部拖入）")]
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI bodyText;

        [Header("模式 A：單一 Next 按鈕")]
        [SerializeField] private Toggle nextToggle;

        [Header("模式 B：上一步 + 確認 雙按鈕")]
        [Tooltip("上一步 Toggle，呼叫 TutorialManager.RequestPreviousStep()")]
        [SerializeField] private Toggle previousToggle;
        [Tooltip("確認已完成 Toggle，呼叫 TutorialManager.RequestNextPhase()")]
        [SerializeField] private Toggle confirmToggle;

        [Header("Panel Root（整個 UI_Sample，用來顯示/隱藏）")]
        [SerializeField] private GameObject panelRoot;

        private TutorialManager manager;

        /// <summary>
        /// Unity 生命週期：在 Awake 時註冊所有 Toggle 的值變更監聽。
        /// 使用 Awake（而非 Start）確保事件在第一幀前就綁定完成。
        /// </summary>
        private void Awake()
        {
            nextToggle.onValueChanged.AddListener(OnNextToggleChanged);
            previousToggle.onValueChanged.AddListener(OnPreviousToggleChanged);
            confirmToggle.onValueChanged.AddListener(OnConfirmToggleChanged);
        }

        /// <summary>
        /// Unity 生命週期：取得場景中的 TutorialManager 參考。
        /// 在 Start 取得（而非 Awake）是為了確保 TutorialManager 已初始化完成。
        /// </summary>
        private void Start()
        {
            manager = FindAnyObjectByType<TutorialManager>();
        }

        // ── 對外 API ──────────────────────────────────────────

        /// <summary>
        /// 【模式 A】更新面板內容並以單一 Next 按鈕顯示。
        /// 隱藏上一步與確認按鈕，只顯示 Next Toggle。
        /// </summary>
        /// <param name="title">面板標題文字</param>
        /// <param name="body">面板說明內文</param>
        /// <param name="showNext">是否顯示 Next Toggle（false 時隱藏，適用於自動推進的步驟）</param>
        public void SetContent(string title, string body, bool showNext = true)
        {
            titleText.text = title;
            bodyText.text = body;

            nextToggle.gameObject.SetActive(showNext);
            previousToggle.gameObject.SetActive(false);
            confirmToggle.gameObject.SetActive(false);

            panelRoot.SetActive(true);
        }

        /// <summary>
        /// 【模式 B】更新面板內容並以上一步 + 確認雙按鈕顯示。
        /// 隱藏單一 Next 按鈕，同時控制上一步是否可見（Intro 步驟不顯示上一步）。
        /// </summary>
        /// <param name="title">面板標題文字</param>
        /// <param name="body">面板說明內文</param>
        /// <param name="showPrevious">是否顯示上一步 Toggle</param>
        public void SetContentWithNavigation(string title, string body, bool showPrevious = true)
        {
            titleText.text = title;
            bodyText.text = body;

            nextToggle.gameObject.SetActive(false);
            previousToggle.gameObject.SetActive(showPrevious);
            confirmToggle.gameObject.SetActive(true);

            panelRoot.SetActive(true);
        }

        /// <summary>
        /// 設定 Next Toggle 是否可互動。
        /// 用於步驟條件未達成時鎖住按鈕（灰化），達成後再解鎖。
        /// </summary>
        /// <param name="interactable">true = 可點擊；false = 禁用（灰化）</param>
        public void SetNextInteractable(bool interactable)
        {
            nextToggle.interactable = interactable;
        }

        /// <summary>
        /// 隱藏整個面板（SetActive false）。
        /// Phase 結束或不需要面板時呼叫。
        /// </summary>
        public void Hide()
        {
            panelRoot.SetActive(false);
        }

        // ── Toggle 處理 ───────────────────────────────────────

        /// <summary>
        /// Next Toggle 值變更時的回呼（模式 A）。
        /// 只在 isOn = true 時觸發，立刻重置 Toggle 避免重複觸發，
        /// 並呼叫 TutorialManager.RequestNextPhase()。
        /// </summary>
        private void OnNextToggleChanged(bool isOn)
        {
            if (!isOn) return;
            nextToggle.SetIsOnWithoutNotify(false);
            manager?.RequestNextPhase();
        }

        /// <summary>
        /// 上一步 Toggle 值變更時的回呼（模式 B）。
        /// 呼叫 TutorialManager.RequestPreviousStep()，由目前 Phase 的 OnPreviousRequested() 處理。
        /// </summary>
        private void OnPreviousToggleChanged(bool isOn)
        {
            if (!isOn) return;
            previousToggle.SetIsOnWithoutNotify(false);
            manager?.RequestPreviousStep();
        }

        /// <summary>
        /// 確認 Toggle 值變更時的回呼（模式 B）。
        /// 語意上等同於 Next，呼叫 TutorialManager.RequestNextPhase()。
        /// </summary>
        private void OnConfirmToggleChanged(bool isOn)
        {
            if (!isOn) return;
            confirmToggle.SetIsOnWithoutNotify(false);
            manager?.RequestNextPhase();
        }
    }
}
