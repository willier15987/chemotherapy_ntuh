using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ace.Tutorial
{
    /// <summary>
    /// 開課面板：輸入學號（只收數字）→ 選擇液體 / 粉末溢灑 → 回呼 TutorialManager.BeginCourse。
    /// 每次重新練習都會重開，學號不保留。
    ///
    /// 面板開著時會跟著視線：視線偏離超過 refollowAngle 或人走遠時才移回正前方，
    /// 避免開機時頭部追蹤尚未就緒，面板生成在看不到的地方；按鍵時頭部小幅移動不會讓面板跑掉。
    /// 按鈕事件在 Awake 以程式綁定，Inspector 只需要拖參照。
    /// </summary>
    public class CourseStartPanel : MonoBehaviour
    {
        [Header("面板")]
        [Tooltip("整個面板（EmptyUIBackplateWithCanvas）")]
        [SerializeField] private GameObject panel;
        [Tooltip("CenterEyeAnchor")]
        [SerializeField] private Transform head;
        [SerializeField] private TMP_Text titleText;
        [Tooltip("面板與眼睛的水平距離（公尺），需在手伸得到的範圍")]
        [SerializeField] private float panelDistance = 0.45f;
        [Tooltip("面板低於眼睛的距離（公尺）")]
        [SerializeField] private float panelDrop = 0.12f;
        [Tooltip("視線偏離面板超過此角度時，面板移回正前方")]
        [SerializeField] private float refollowAngle = 40f;
        [SerializeField] private float followSpeed = 5f;

        [Header("學號頁")]
        [SerializeField] private GameObject idPage;
        [SerializeField] private TMP_Text idText;
        [Tooltip("索引即數字：digitButtons[0] 是 0")]
        [SerializeField] private Button[] digitButtons = new Button[10];
        [SerializeField] private Button backspaceButton;
        [SerializeField] private Button confirmIdButton;
        [SerializeField] private int maxIdLength = 12;

        [Header("溢灑類型頁")]
        [SerializeField] private GameObject scenarioPage;
        [SerializeField] private TMP_Text scenarioInfoText;
        [SerializeField] private Button liquidButton;
        [SerializeField] private Button powderButton;
        [SerializeField] private Button backButton;

        public bool IsOpen => panel != null && panel.activeSelf;
        public string CurrentId => _id;

        private string _id = "";
        private Action<string, SpillScenario> _onDone;
        private bool _following;

        private void Awake()
        {
            for (int i = 0; i < digitButtons.Length; i++)
            {
                int digit = i;
                if (digitButtons[i] != null) digitButtons[i].onClick.AddListener(() => AppendDigit(digit));
            }
            Bind(backspaceButton, Backspace);
            Bind(confirmIdButton, ConfirmId);
            Bind(liquidButton, ChooseLiquid);
            Bind(powderButton, ChoosePowder);
            Bind(backButton, BackToId);

            if (panel != null) panel.SetActive(false);
        }

        private static void Bind(Button button, UnityEngine.Events.UnityAction action)
        {
            if (button != null) button.onClick.AddListener(action);
        }

        // ── 對外 API ──────────────────────────────────────────

        /// <summary>清空學號並開啟面板，學員選完溢灑類型後呼叫 onDone(學號, 類型)。</summary>
        public void Open(Action<string, SpillScenario> onDone)
        {
            _onDone = onDone;
            _id = "";
            ShowIdPage();
            panel.SetActive(true);
            SnapToView();
        }

        public void Close() => panel.SetActive(false);

        public void AppendDigit(int digit)
        {
            if (_id.Length >= maxIdLength) return;
            _id += (char)('0' + Mathf.Clamp(digit, 0, 9));
            RefreshId();
        }

        public void Backspace()
        {
            if (_id.Length == 0) return;
            _id = _id.Substring(0, _id.Length - 1);
            RefreshId();
        }

        public void ConfirmId()
        {
            if (_id.Length == 0) return;
            ShowScenarioPage();
        }

        public void ChooseLiquid() => Finish(SpillScenario.Liquid);
        public void ChoosePowder() => Finish(SpillScenario.Powder);
        public void BackToId() => ShowIdPage();

        // ── 內部 ──────────────────────────────────────────────

        private void Finish(SpillScenario scenario)
        {
            if (_id.Length == 0) { ShowIdPage(); return; }
            Close();
            var callback = _onDone;
            _onDone = null;
            callback?.Invoke(_id, scenario);
        }

        private void ShowIdPage()
        {
            if (titleText != null) titleText.text = "請輸入學號";
            idPage.SetActive(true);
            scenarioPage.SetActive(false);
            RefreshId();
        }

        private void ShowScenarioPage()
        {
            if (titleText != null) titleText.text = "請選擇溢灑類型";
            if (scenarioInfoText != null) scenarioInfoText.text = $"學號 {_id}";
            idPage.SetActive(false);
            scenarioPage.SetActive(true);
        }

        private void RefreshId()
        {
            if (idText != null)
                idText.text = _id.Length > 0 ? _id : "<color=#FFFFFF66>以下方數字鍵輸入</color>";
            if (confirmIdButton != null)
                confirmIdButton.interactable = _id.Length > 0;
        }

        private void LateUpdate()
        {
            if (!IsOpen || head == null) return;

            Vector3 toPanel = Vector3.ProjectOnPlane(panel.transform.position - head.position, Vector3.up);
            if (Vector3.Angle(FlatForward(), toPanel) > refollowAngle || toPanel.magnitude > panelDistance * 3f)
                _following = true;
            if (!_following) return;

            TargetPose(out Vector3 pos, out Quaternion rot);
            float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            panel.transform.SetPositionAndRotation(Vector3.Lerp(panel.transform.position, pos, t),
                                                   Quaternion.Slerp(panel.transform.rotation, rot, t));
            if (Vector3.Distance(panel.transform.position, pos) < 0.01f) _following = false;
        }

        private void SnapToView()
        {
            if (head == null) return;
            TargetPose(out Vector3 pos, out Quaternion rot);
            panel.transform.SetPositionAndRotation(pos, rot);
            _following = false;
        }

        private void TargetPose(out Vector3 pos, out Quaternion rot)
        {
            Vector3 forward = FlatForward();
            pos = head.position + forward * panelDistance + Vector3.down * panelDrop;
            rot = Quaternion.LookRotation(forward, Vector3.up);
        }

        private Vector3 FlatForward()
        {
            Vector3 f = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.ProjectOnPlane(head.up, Vector3.up).normalized;
        }

#if UNITY_EDITOR
        // Editor 測試：數字鍵輸入、Backspace 刪除、Enter 確認、L / P 選液體 / 粉末
        private void Update()
        {
            if (!IsOpen) return;
            if (idPage.activeSelf)
            {
                foreach (char c in Input.inputString)
                    if (c >= '0' && c <= '9') AppendDigit(c - '0');
                if (Input.GetKeyDown(KeyCode.Backspace)) Backspace();
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) ConfirmId();
            }
            else
            {
                if (Input.GetKeyDown(KeyCode.L)) ChooseLiquid();
                if (Input.GetKeyDown(KeyCode.P)) ChoosePowder();
            }
        }
#endif
    }
}
