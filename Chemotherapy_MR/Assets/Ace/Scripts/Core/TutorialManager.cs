using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 教案根管理器：Phase 切換、全局初始快照、Restart、Debug 入口。
    /// </summary>
    public class TutorialManager : MonoBehaviour
    {
        public static TutorialManager Instance { get; private set; }

        [Header("教案設定")]
        [SerializeField] private TutorialPhase[] phases;
        [Tooltip("額外追蹤的物件。各 Step Handler 追蹤的物件與 snapshotObjects 會自動納入，不必重複拖入。")]
        [SerializeField] private GameObject[] trackedItems;

        [Header("開課")]
        [Tooltip("開課面板（學號 + 溢灑類型），每次開始與重新練習都會出現。留空時直接以 defaultScenario 開始，不寫使用紀錄")]
        [SerializeField] private CourseStartPanel startPanel;
        [SerializeField] private SpillScenario defaultScenario = SpillScenario.Liquid;
        [Tooltip("只屬於液體溢灑的物件（溢灑模型、提示等）。選粉末時隱藏，且步驟的 show/blink 不會打開它")]
        [SerializeField] private GameObject[] liquidOnlyObjects;
        [Tooltip("只屬於粉末溢灑的物件（溢灑模型、提示等）。選液體時隱藏，且步驟的 show/blink 不會打開它")]
        [SerializeField] private GameObject[] powderOnlyObjects;

        [Header("結訓畫面")]
        [SerializeField] private CourseCompletionPanel completionPanel;
        [SerializeField] private string completionTitle = "課程完成";
        [SerializeField, TextArea(6, 14)] private string completionBody =
            "您已完成化療藥品溢灑處理的完整流程。重點回顧：\n" +
            "1. 立即戴上 N95，設立警示牌與警戒線，管制人員走動。\n" +
            "2. 在線外依序穿戴髮帽、護目鏡、防水隔離衣、鞋套、雙層手套（內層在袖口內，外層包覆袖口），全部完成後才可進入溢灑區。\n" +
            "3. 液體以乾看護墊直接吸附；粉末先沾濕看護墊再清除。用過的物品丟入毒性廢棄物雙層塑膠袋。\n" +
            "4. 先以清水、再以 2% 漂白水由外向內擦拭，保持濕潤靜置 10 分鐘去活性。\n" +
            "5. 依序脫除外層手套、護目鏡、髮帽、隔離衣、鞋套，之後才可跨出污染區。\n" +
            "6. 撤除警戒線、束緊雙層廢棄袋、洗手、撤除警示牌、聯絡清潔人員並完成異常事件通報；若有人員受傷，需另行完成職災通報。";
        [SerializeField] private string restartLabel = "重新練習";

        [Header("Debug")]
        [SerializeField] private bool isDebugMode;

        public bool IsDebugMode => isDebugMode;
        public TutorialPhase CurrentPhase { get; private set; }
        public bool IsCompleted { get; private set; }
        /// <summary>學員選擇的溢灑類型，決定 Phase3 走液體或粉末步驟（見 ScenarioStep）</summary>
        public SpillScenario Scenario { get; private set; }
        public string StudentId { get; private set; } = "";
        /// <summary>開課面板開著、練習尚未開始；此時不接受下一步 / 上一步</summary>
        public bool IsAwaitingStart { get; private set; }

        private readonly Dictionary<GameObject, StepObjectState> _initialSnapshots = new();
        private readonly Dictionary<GameObject, bool> _initialActive = new();
        private int _currentPhaseIndex = -1;

        private DateTime _courseStartTime;
        private float _courseStartRealtime;
        private bool _courseRunning; // 已寫入「開始」但尚未完成，用於記錄中斷

        // ── 生命週期 ──────────────────────────────────────────

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void Start()
        {
            CaptureInitialSnapshots();
            // 非本步驟的物品拿不起來（2026-11-26，見 StepItemGate）
            foreach (var phase in phases)
                if (phase != null) StepItemGate.Install(phase.GetHandlerItems());
            Scenario = defaultScenario;
            OpenStartPanel(StepEnterMode.Normal);
        }

        private void OnApplicationQuit() => LogInterruptedCourse(CourseRecordLog.Quit);

        private void Update()
        {
            if (!isDebugMode || IsAwaitingStart) return;
            if (Input.GetKeyDown(KeyCode.Space))
                DebugNextStep();
            if (Input.GetKeyDown(KeyCode.Backspace))
                RequestPrevious();
            if (Input.GetKeyDown(KeyCode.R))
                RestartTutorial();
        }

        // ── 公開 API ──────────────────────────────────────────

        /// <summary>面板的下一步按鈕。結訓畫面上的按鈕為「重新練習」。</summary>
        public void RequestNext()
        {
            if (IsAwaitingStart) return;
            if (IsCompleted) RestartTutorial();
            else CurrentPhase?.RequestCurrentStepComplete();
        }
        public void RequestPrevious()
        {
            if (!IsAwaitingStart) CurrentPhase?.PreviousStep();
        }

        public void DebugNextStep()   => CurrentPhase?.DebugNextStep();
        public void DebugGoToStep(int phaseIndex, int stepIndex)
        {
            // Debug 跳步略過開課面板，沿用目前的溢灑類型
            if (IsAwaitingStart)
            {
                startPanel.Close();
                IsAwaitingStart = false;
                ApplyScenarioObjects();
            }
            // 跨 Phase 跳轉前先離開目前步驟，避免舊步驟的事件訂閱與互動狀態殘留
            CurrentPhase?.Exit();
            IsCompleted = false;
            GoToPhase(phaseIndex, StepEnterMode.Jump);
            CurrentPhase?.DebugGoToStep(stepIndex);
        }

        public void RestartTutorial()
        {
            completionPanel?.Close();
            LogInterruptedCourse(CourseRecordLog.Restarted);
            CurrentPhase?.Exit();

            // 由最後一個 Phase 往前還原 Handler 專屬狀態（材質、WipeZone、警戒線等），
            // 最後被還原的是最前面的 Step，結果最接近教案起始狀態
            for (int i = phases.Length - 1; i >= 0; i--)
                phases[i]?.ResetAllSteps(StepEnterMode.Restart);

            // 還原所有物件至初始狀態（在 Handler 之後，確保位置與鎖定以初始快照為準）
            foreach (var kvp in _initialSnapshots)
                if (kvp.Key != null)
                {
                    RuntimeObjectState.Restore(kvp.Key, kvp.Value);
                    RuntimeObjectState.MarkLegalPose(kvp.Key);
                }

            // 還原各 Step 顯示/隱藏物件的初始狀態（影片面板、提示等不殘留到開場）
            foreach (var kvp in _initialActive)
                if (kvp.Key != null)
                    kvp.Key.SetActive(kvp.Value);

            // 清除所有 Step 快照
            foreach (var phase in phases)
                phase?.ClearAllSnapshots();

            IsCompleted = false;
            // 每次重新練習都要重新輸入學號與選擇溢灑類型
            OpenStartPanel(StepEnterMode.Restart);
        }

        /// <summary>選完溢灑類型後開始練習（開課面板回呼）。studentId 為空時不寫使用紀錄。</summary>
        public void BeginCourse(string studentId, SpillScenario scenario, StepEnterMode mode = StepEnterMode.Normal)
        {
            completionPanel?.Close();
            IsAwaitingStart = false;
            StudentId = studentId ?? "";
            Scenario = scenario;
            ApplyScenarioObjects();

            if (StudentId.Length > 0)
            {
                _courseStartTime = DateTime.Now;
                _courseStartRealtime = Time.realtimeSinceStartup;
                _courseRunning = true;
                CourseRecordLog.Append(StudentId, Scenario, CourseRecordLog.Started, _courseStartTime, 0f);
            }
            Debug.Log($"[TutorialManager] 開始練習：學號 {StudentId}，{Scenario.ToChinese()}");
            GoToPhase(0, mode);
        }

        // ── UI 便利方法 ────────────────────────────────────────

        public void SetInstruction(string title, string body, bool showNext = true, bool showPrevious = true)
            => InstructionPanel.Instance?.Show(title, body, showNext, showPrevious);

        public void ShowSubtitle(string text)
            => SubtitleDisplay.Instance?.ShowSubtitle(text);

        public void PlayStepDone()
            => AudioManager.Instance?.PlayStepDone();

        // ── 內部 ──────────────────────────────────────────────

        private void OpenStartPanel(StepEnterMode mode)
        {
            if (startPanel == null)
            {
                BeginCourse("", defaultScenario, mode);
                return;
            }
            IsAwaitingStart = true;
            InstructionPanel.Instance?.Hide();
            startPanel.Open((id, scenario) => BeginCourse(id, scenario, mode));
        }

        /// <summary>
        /// 練習是否已經走過 step（該步驟已完成、目前在它之後或已結訓）。
        /// 開課面板開著、還在該步驟或之前、step 不在任何 Phase 中時為 false。
        /// </summary>
        public bool HasPassed(StepController step)
        {
            if (IsCompleted) return true;
            if (step == null || IsAwaitingStart || CurrentPhase == null) return false;
            for (int p = 0; p < phases.Length; p++)
            {
                int s = phases[p] != null ? phases[p].IndexOf(step) : -1;
                if (s < 0) continue;
                return _currentPhaseIndex != p ? _currentPhaseIndex > p : CurrentPhase.CurrentIndex > s;
            }
            return false;
        }

        /// <summary>物品現在拿不拿得起來（StepItemGate）：練習進行中且目前步驟會用到它。</summary>
        public bool IsUsableNow(GameObject item)
        {
            if (IsAwaitingStart || IsCompleted) return false;
            var step = CurrentPhase != null ? CurrentPhase.CurrentStep : null;
            return step != null && step.UsesItem(item);
        }

        /// <summary>屬於另一種溢灑類型的物件：StepController 的 showObjects / blinkObjects 不會把它打開。</summary>
        public bool IsExcludedByScenario(GameObject obj) =>
            Array.IndexOf(Scenario == SpillScenario.Liquid ? powderOnlyObjects : liquidOnlyObjects, obj) >= 0;

        private void ApplyScenarioObjects()
        {
            foreach (var obj in liquidOnlyObjects) SetScenarioActive(obj, Scenario == SpillScenario.Liquid);
            foreach (var obj in powderOnlyObjects) SetScenarioActive(obj, Scenario == SpillScenario.Powder);
        }

        // 選中的類型回到開場時的顯示狀態（提示類物件仍由步驟決定何時出現），另一種一律隱藏
        private void SetScenarioActive(GameObject obj, bool chosen)
        {
            if (obj == null) return;
            obj.SetActive(chosen && (!_initialActive.TryGetValue(obj, out bool initial) || initial));
        }

        private float CourseElapsed => Time.realtimeSinceStartup - _courseStartRealtime;

        private void LogInterruptedCourse(string evt)
        {
            if (!_courseRunning) return;
            _courseRunning = false;
            CourseRecordLog.Append(StudentId, Scenario, evt, _courseStartTime, CourseElapsed);
        }

        private void CaptureInitialSnapshots()
        {
            _initialSnapshots.Clear();
            foreach (var item in trackedItems)
                AddInitialSnapshot(item);

            // 各 Step 會改動的物件自動納入，Restart 時一併還原
            foreach (var phase in phases)
                if (phase != null)
                    foreach (var item in phase.GetTrackedObjects())
                        AddInitialSnapshot(item);

            _initialActive.Clear();
            foreach (var phase in phases)
                if (phase != null)
                    foreach (var obj in phase.GetDisplayObjects())
                        _initialActive.TryAdd(obj, obj.activeSelf);
            // 情境物件也記下開場狀態：換另一種溢灑類型重新練習時要能恢復
            foreach (var obj in liquidOnlyObjects) if (obj != null) _initialActive.TryAdd(obj, obj.activeSelf);
            foreach (var obj in powderOnlyObjects) if (obj != null) _initialActive.TryAdd(obj, obj.activeSelf);
        }

        private void AddInitialSnapshot(GameObject item)
        {
            if (item == null || _initialSnapshots.ContainsKey(item)) return;
            _initialSnapshots[item] = RuntimeObjectState.Capture(item);
            RuntimeObjectState.MarkLegalPose(item);
        }

        private void GoToPhase(int index, StepEnterMode mode)
        {
            if (CurrentPhase != null)
            {
                CurrentPhase.PhaseCompleted -= OnPhaseCompleted;
                // Exit 已在呼叫端（如 RestartTutorial）處理，此處不重複呼叫
            }

            if (index < 0 || index >= phases.Length) return;

            _currentPhaseIndex = index;
            CurrentPhase = phases[index];
            CurrentPhase.PhaseCompleted += OnPhaseCompleted;
            CurrentPhase.Enter(mode);
        }

        private void OnPhaseCompleted()
        {
            int next = _currentPhaseIndex + 1;
            if (next < phases.Length)
                GoToPhase(next, StepEnterMode.Normal);
            else
                ShowCompletion();
        }

        /// <summary>結訓畫面：完成訊息 + 重點回顧，按鈕改為「重新練習」。</summary>
        private void ShowCompletion()
        {
            IsCompleted = true;
            if (_courseRunning)
            {
                _courseRunning = false;
                CourseRecordLog.Append(StudentId, Scenario, CourseRecordLog.Completed, _courseStartTime, CourseElapsed);
            }
            var panel = InstructionPanel.Instance;
            if (completionPanel != null)
            {
                panel?.Hide();
                completionPanel.Open(completionTitle, completionBody, restartLabel, RestartTutorial);
            }
            else if (panel != null)
            {
                panel.Show(completionTitle, completionBody, showNext: true, showPrevious: false);
                panel.SetNextLabel(restartLabel);
            }
            AudioManager.Instance?.OnPhaseDone();
            Debug.Log("[TutorialManager] 教案全部完成");
        }
    }
}
