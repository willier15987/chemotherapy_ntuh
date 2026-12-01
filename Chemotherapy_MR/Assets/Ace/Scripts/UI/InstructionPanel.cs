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

        [Header("按鈕容器")]
        [Tooltip("只有下一步時顯示的容器")]
        [SerializeField] private GameObject nextBtnRoot;
        [Tooltip("上一步 + 下一步時顯示的容器")]
        [SerializeField] private GameObject twoBtnsRoot;

        [Header("按鈕 Toggle（僅用於事件訂閱）")]
        [SerializeField] private Toggle nextToggle;
        [SerializeField] private Toggle previousToggle;
        [SerializeField] private Toggle confirmToggle;

        [Header("Panel Root（整個 UI_Sample，用來顯示/隱藏）")]
        [SerializeField] private GameObject panelRoot;

        public static InstructionPanel Instance { get; private set; }

        /// <summary>「下一步」按鈕（步驟引導的方向箭頭用）；面板或按鈕隱藏時為 null。</summary>
        public Transform NextButton =>
            nextToggle != null && nextToggle.gameObject.activeInHierarchy ? nextToggle.transform : null;

        private string _body = "";
        private TMP_Text _nextLabel;
        private string _defaultNextLabel;

        private void Awake()
        {
            Instance = this;
            nextToggle.onValueChanged.AddListener(OnNextToggleChanged);
            previousToggle.onValueChanged.AddListener(OnPreviousToggleChanged);
            confirmToggle.onValueChanged.AddListener(OnConfirmToggleChanged);

            _nextLabel = nextToggle.GetComponentInChildren<TMP_Text>(true);
            if (_nextLabel != null) _defaultNextLabel = _nextLabel.text;
        }

        /// <summary>新架構入口：等同於 SetContent，供 StepController 呼叫。</summary>
        public void Show(string title, string body, bool showNext = true, bool showPrevious = false)
            => SetContent(title, body, showNext, showPrevious);

        // ── 對外 API ──────────────────────────────────────────

        /// <summary>
        /// 【模式 A】更新面板內容並以單一 Next 按鈕顯示。
        /// 隱藏上一步與確認按鈕，只顯示 Next Toggle。
        /// </summary>
        /// <param name="title">面板標題文字</param>
        /// <param name="body">面板說明內文</param>
        /// <param name="showNext">是否顯示 Next Toggle（false 時隱藏，適用於自動推進的步驟）</param>
        public void SetContent(string title, string body, bool showNext = true, bool showPrevious = false)
        {
            titleText.text = title;
            _body = body;
            bodyText.text = body;
            SetNextLabel(null);

            Debug.Log("是否顯示next:" + showNext);

            nextToggle.gameObject.SetActive(showNext);
            previousToggle.gameObject.SetActive(showPrevious);


            /*if (showPrevious)
            {
                nextBtnRoot?.SetActive(false);
                twoBtnsRoot?.SetActive(true);
            }
            else
            {
                nextBtnRoot?.SetActive(showNext);
                twoBtnsRoot?.SetActive(false);
            }*/

            panelRoot.SetActive(true);
        }

        /// <summary>
        /// 【模式 B】以上一步 + 下一步雙按鈕顯示。
        /// </summary>
        public void SetContentWithNavigation(string title, string body, bool showPrevious = true)
            => SetContent(title, body, showNext: false, showPrevious: showPrevious);

        /// <summary>
        /// 在內文下方顯示目前步驟的進度（如「已擺放 3 / 8」）。傳入 null 或空字串清除。
        /// 換步驟（SetContent）時會自動清除。
        /// </summary>
        public void SetProgress(string progress)
        {
            bodyText.text = string.IsNullOrEmpty(progress) ? _body : $"{_body}\n\n<b>{progress}</b>";
        }

        /// <summary>替換 Next 按鈕文字（如「重新練習」）。傳入 null 恢復預設。</summary>
        public void SetNextLabel(string label)
        {
            if (_nextLabel != null)
                _nextLabel.text = string.IsNullOrEmpty(label) ? _defaultNextLabel : label;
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
            TutorialManager.Instance?.RequestNext();
        }

        private void OnPreviousToggleChanged(bool isOn)
        {
            if (!isOn) return;
            previousToggle.SetIsOnWithoutNotify(false);
            TutorialManager.Instance?.RequestPrevious();
        }

        private void OnConfirmToggleChanged(bool isOn)
        {
            if (!isOn) return;
            confirmToggle.SetIsOnWithoutNotify(false);
            TutorialManager.Instance?.RequestNext();
        }
    }
}
