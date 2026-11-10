using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 管理單一 Step 的顯示、音效、說明面板，並驅動 IStepHandler。
    /// </summary>
    public class StepController : MonoBehaviour
    {
        [Header("說明面板")]
        [SerializeField] private string titleText;
        [SerializeField, TextArea] private string bodyText;
        [SerializeField] private bool showPreviousButton = true;

        [Header("顯示控制")]
        [SerializeField] private GameObject[] showObjects;
        [SerializeField] private GameObject[] hideObjects;
        [SerializeField] private GameObject[] blinkObjects;

        [Header("音效")]
        [SerializeField] private AudioClip stepAudio;

        [Header("快照對象（選填，補充 Handler 未追蹤的物件）")]
        [SerializeField] private GameObject[] snapshotObjects;

        // ── 內部 ──────────────────────────────────────────────

        private IStepHandler _handler;
        private IStepCondition[] _conditions;
        private IStepLifecycle[] _lifecycles;

        private readonly Dictionary<GameObject, StepObjectState> _stateSnapshot = new();
        private bool _hasSnapshot;
        private bool _isComplete;

        public event Action StepCompleted;

        // ─────────────────────────────────────────────────────

        private void Awake()
        {
            _handler    = GetComponent<IStepHandler>();
            _conditions = GetComponents<IStepCondition>();

            // Lifecycle 元件可能同時是 Handler，排除重複呼叫
            var allLifecycles = GetComponents<IStepLifecycle>();
            var list = new List<IStepLifecycle>();
            foreach (var lc in allLifecycles)
            {
                if (lc is IStepHandler) continue;
                list.Add(lc);
            }
            _lifecycles = list.ToArray();

            // Handler 還原材質、WipeZone、互動邏輯等專屬狀態，初始化？
            _handler?.ResetState(0);
        }

        // ── 對外 API（由 TutorialPhase 呼叫）─────────────────

        /// <param name="canGoBack">Phase 內是否有上一步可回（每個 Phase 第一步為 false，不顯示上一步）</param>
        public void Enter(StepEnterMode mode, bool canGoBack = true)
        {
            _isComplete = false;

            // 先取消舊訂閱，再重新訂閱，避免重複觸發
            if (_handler != null)
            {
                _handler.OnComplete -= OnHandlerComplete;
                _handler.OnComplete += OnHandlerComplete;
            }

            // 若已有快照 → 還原通用狀態
            if (_hasSnapshot)
            {
                foreach (var kvp in _stateSnapshot)
                    if (kvp.Key != null)
                        RuntimeObjectState.Restore(kvp.Key, kvp.Value);
            }

            // Handler 還原材質、WipeZone、互動邏輯等專屬狀態
            _handler?.ResetState(mode);

            // 顯示控制
            foreach (var obj in showObjects) if (obj != null && !ExcludedByScenario(obj)) obj.SetActive(true);


            // 說明面板
            bool showNextButton = _handler is NextButtonHandler;
            string title = titleText, body = bodyText;
            var scenarioText = GetComponent<ScenarioStepText>();
            if (scenarioText != null && TutorialManager.Instance != null)
                scenarioText.GetText(TutorialManager.Instance.Scenario, out title, out body);
            InstructionPanel.Instance?.Show(title, body, showNextButton, showPreviousButton && canGoBack);

            // 音效
            if (stepAudio != null)
                AudioManager.Instance?.PlayClip(stepAudio);

            // 閃爍
            foreach (var obj in blinkObjects)
            {
                if (obj != null && !ExcludedByScenario(obj))
                {
                    obj.SetActive(true);
                    StartBlink(obj);
                }
            }

            // 若尚無快照 → 捕捉
            if (!_hasSnapshot)
            {
                CaptureSnapshot();
                _hasSnapshot = true;
            }

            // Lifecycle 元件進入（不含 Handler 本身）
            foreach (var lc in _lifecycles)
                lc.OnStepEnter(mode);

            // Handler 進入
            _handler?.OnStepEnter(mode);
        }

        public void Exit()
        {
            StopAllBlinks();

            _handler?.OnStepExit();
            if (_handler != null)
                _handler.OnComplete -= OnHandlerComplete;

            foreach (var obj in hideObjects) if (obj != null) obj.SetActive(false);
            foreach (var obj in blinkObjects) if (obj != null) obj.SetActive(false);

            foreach (var lc in _lifecycles)
                lc.OnStepExit();
        }

        public void RequestComplete() => _handler?.RequestComplete();

        /// <summary>由 RestartTutorial 清除，讓下次 Enter 重新捕捉快照。</summary>
        public void ClearSnapshot()
        {
            _stateSnapshot.Clear();
            _hasSnapshot = false;
        }

        /// <summary>由 RestartTutorial 呼叫，還原 Handler 專屬狀態（材質、WipeZone、警戒線等）。</summary>
        public void ResetHandlerState(StepEnterMode mode) => _handler?.ResetState(mode);

        /// <summary>此步驟是否適用於目前選擇的溢灑類型（沒掛 ScenarioStep 時一律適用）。</summary>
        public bool IsApplicable
        {
            get
            {
                var filter = GetComponent<ScenarioStep>();
                return filter == null || TutorialManager.Instance == null || filter.Matches(TutorialManager.Instance.Scenario);
            }
        }

        private static bool ExcludedByScenario(GameObject obj) =>
            TutorialManager.Instance != null && TutorialManager.Instance.IsExcludedByScenario(obj);

        /// <summary>按按鈕確認型的步驟（非實際操作完成），完成時不播放操作成功音效。</summary>
        public bool IsConfirmStep => _handler is NextButtonHandler || _handler is UIHandler;

        /// <summary>此 Step 會切換顯示狀態的物件，供 Restart 還原到教案開始時的顯示狀態。</summary>
        public IEnumerable<GameObject> GetDisplayObjects()
        {
            foreach (var obj in showObjects) if (obj != null) yield return obj;
            foreach (var obj in hideObjects) if (obj != null) yield return obj;
            foreach (var obj in blinkObjects) if (obj != null) yield return obj;
        }

        /// <summary>此 Step 會改動的物件（Handler 追蹤 + Inspector 補充）。</summary>
        public IEnumerable<GameObject> GetTrackedObjects()
        {
            if (_handler != null)
                foreach (var obj in _handler.GetTrackedObjects())
                    if (obj != null) yield return obj;

            foreach (var obj in snapshotObjects)
                if (obj != null) yield return obj;
        }

        // ── Handler 完成回呼 ──────────────────────────────────

        private void OnHandlerComplete()
        {
            if (_isComplete) return;

            foreach (var cond in _conditions)
                if (!cond.IsMet()) return;

            _isComplete = true;
            StepCompleted?.Invoke();
        }

        // ── 快照 ──────────────────────────────────────────────

        private void CaptureSnapshot()
        {
            _stateSnapshot.Clear();
            foreach (var obj in GetTrackedObjects())
                AddSnapshot(obj);
        }

        private void AddSnapshot(GameObject obj)
        {
            if (!_stateSnapshot.ContainsKey(obj))
            {
                _stateSnapshot[obj] = RuntimeObjectState.Capture(obj);
                RuntimeObjectState.MarkLegalPose(obj);
            }
        }

        // ── 閃爍（簡易 Coroutine）────────────────────────────

        private readonly Dictionary<GameObject, Coroutine> _blinkCoroutines = new();
        private readonly Dictionary<Renderer, bool> _blinkOriginalEnabled = new();

        private void StartBlink(GameObject obj)
        {
            if (_blinkCoroutines.TryGetValue(obj, out var existing) && existing != null)
                StopCoroutine(existing);
            var renderers = new List<Renderer>();
            foreach (var renderer in obj.GetComponentsInChildren<Renderer>(true))
            {
                // 模型外觀可位於子物件；不打開已停用的舊模型或碰撞代理。
                // 提示文字、粒子與繩線不跟著模型閃爍。
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    renderer is ParticleSystemRenderer || renderer is LineRenderer ||
                    renderer.GetComponent<TMPro.TMP_Text>() != null) continue;
                if (!_blinkOriginalEnabled.ContainsKey(renderer))
                    _blinkOriginalEnabled[renderer] = renderer.enabled;
                renderers.Add(renderer);
            }
            _blinkCoroutines[obj] = StartCoroutine(BlinkRoutine(renderers.ToArray()));
        }

        private void StopAllBlinks()
        {
            foreach (var kvp in _blinkCoroutines)
                if (kvp.Value != null) StopCoroutine(kvp.Value);
            _blinkCoroutines.Clear();

            // 停在「熄滅」那一拍時恢復原狀，否則物件之後再顯示會看不到
            foreach (var kvp in _blinkOriginalEnabled)
                if (kvp.Key != null) kvp.Key.enabled = kvp.Value;
            _blinkOriginalEnabled.Clear();
        }

        private System.Collections.IEnumerator BlinkRoutine(Renderer[] renderers)
        {
            if (renderers.Length == 0) yield break;
            bool visible = false;
            while (true)
            {
                foreach (var renderer in renderers)
                    if (renderer != null) renderer.enabled = visible;
                visible = !visible;
                yield return new WaitForSeconds(0.5f);
            }
        }
    }
}
