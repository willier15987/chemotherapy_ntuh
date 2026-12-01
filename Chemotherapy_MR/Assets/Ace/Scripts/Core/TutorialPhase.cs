using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 管理一條步驟序列，支援 Next / Previous / GoToStep。
    /// TutorialPhase 是唯一負責訂閱 StepCompleted 並推進流程的地方。
    /// </summary>
    public class TutorialPhase : MonoBehaviour
    {
        [SerializeField] private StepController[] steps;

        public int CurrentIndex { get; private set; } = -1;
        /// <summary>目前進行中的步驟（步驟引導 StepGuide 用）</summary>
        public StepController CurrentStep =>
            steps != null && CurrentIndex >= 0 && CurrentIndex < steps.Length ? steps[CurrentIndex] : null;
        public event Action PhaseCompleted;

        // ── 對外 API（由 TutorialManager 呼叫）───────────────

        public void Enter(StepEnterMode mode) => GoToStep(0, mode);

        public void Exit()
        {
            if (CurrentIndex >= 0 && CurrentIndex < steps.Length)
            {
                UnsubscribeStep(steps[CurrentIndex]);
                steps[CurrentIndex].Exit();
            }
            // 避免下次 Enter 時對已離開的 Step 重複呼叫 Exit
            CurrentIndex = -1;
        }

        public void RequestCurrentStepComplete()
        {
            if (CurrentIndex >= 0 && CurrentIndex < steps.Length)
                steps[CurrentIndex].RequestComplete();
        }

        public void PreviousStep()
        {
            int prev = PreviousApplicable(CurrentIndex - 1);
            if (prev < 0) return;
            GoToStep(prev, StepEnterMode.Previous);
        }

        public void DebugNextStep()
        {
            int next = NextApplicable(CurrentIndex + 1);
            if (next < steps.Length)
                GoToStep(next, StepEnterMode.Jump);
        }

        public void DebugGoToStep(int index)
        {
            if (index >= 0 && index < steps.Length)
                GoToStep(index, StepEnterMode.Jump);
        }

        public void ClearAllSnapshots()
        {
            foreach (var step in steps)
                if (step != null) step.ClearSnapshot();
        }

        /// <summary>由後往前還原所有 Step 的 Handler 狀態，讓 Phase 回到起點。</summary>
        public void ResetAllSteps(StepEnterMode mode)
        {
            for (int i = steps.Length - 1; i >= 0; i--)
                if (steps[i] != null) steps[i].ResetHandlerState(mode);
        }

        /// <summary>step 在此 Phase 的索引，不屬於此 Phase 回傳 -1。</summary>
        public int IndexOf(StepController step) => Array.IndexOf(steps, step);

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            foreach (var step in steps)
                if (step != null)
                    foreach (var obj in step.GetTrackedObjects())
                        yield return obj;
        }

        public IEnumerable<GameObject> GetHandlerItems()
        {
            foreach (var step in steps)
                if (step != null)
                    foreach (var obj in step.GetHandlerItems())
                        yield return obj;
        }

        public IEnumerable<GameObject> GetDisplayObjects()
        {
            foreach (var step in steps)
                if (step != null)
                    foreach (var obj in step.GetDisplayObjects())
                        yield return obj;
        }

        // ── 內部流程 ──────────────────────────────────────────

        private void GoToStep(int index, StepEnterMode mode)
        {
            // 退出目前步驟
            if (CurrentIndex >= 0 && CurrentIndex < steps.Length)
            {
                UnsubscribeStep(steps[CurrentIndex]);
                steps[CurrentIndex].Exit();
            }

            // 跳過不屬於目前溢灑類型的步驟（上一步已由 PreviousStep 往回找好，這裡不會再跳）
            index = NextApplicable(index);
            CurrentIndex = index;

            if (index >= steps.Length)
            {
                PhaseCompleted?.Invoke();
                return;
            }

            SubscribeStep(steps[index]);
            // 上一步不跨 Phase，Phase 內前面沒有可回的步驟時不顯示上一步按鈕
            steps[index].Enter(mode, canGoBack: PreviousApplicable(index - 1) >= 0);
        }

        private bool IsApplicable(int i) => steps[i] != null && steps[i].IsApplicable;

        /// <summary>從 from 往後找第一個適用的步驟；都不適用時回傳 steps.Length（Phase 結束）。</summary>
        private int NextApplicable(int from)
        {
            int i = Mathf.Max(from, 0);
            while (i < steps.Length && !IsApplicable(i)) i++;
            return i;
        }

        /// <summary>從 from 往前找第一個適用的步驟；找不到回傳 -1。</summary>
        private int PreviousApplicable(int from)
        {
            int i = Mathf.Min(from, steps.Length - 1);
            while (i >= 0 && !IsApplicable(i)) i--;
            return i;
        }

        private void OnStepCompleted()
        {
            // 實際操作完成（放好、擦完、倒準…）給短促的成功音效；按鈕確認型步驟不播
            if (!steps[CurrentIndex].IsConfirmStep)
                AudioManager.Instance?.PlayStepDone();
            GoToStep(CurrentIndex + 1, StepEnterMode.Normal);
        }

        private void SubscribeStep(StepController step)
        {
            if (step != null) step.StepCompleted += OnStepCompleted;
        }

        private void UnsubscribeStep(StepController step)
        {
            if (step != null) step.StepCompleted -= OnStepCompleted;
        }
    }
}
