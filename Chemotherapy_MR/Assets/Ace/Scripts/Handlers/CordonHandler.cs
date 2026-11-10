using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// CordonSystem 完成後觸發 Step 完成。
    /// </summary>
    public class CordonHandler : MonoBehaviour, IStepHandler
    {
        [SerializeField] private CordonSystem cordonSystem;
        [Tooltip("勾選後進入撤除模式（Phase 6 使用）")]
        [SerializeField] private bool isTeardown = false;

        public event Action OnComplete;

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            // 撤除模式的收線器是執行期生成的，只追蹤設立用的繩捲
            if (!isTeardown && cordonSystem != null && cordonSystem.Reel != null)
                yield return cordonSystem.Reel.gameObject;
        }

        public void ResetState(StepEnterMode mode)
        {
            if (isTeardown)
                cordonSystem?.ResetTeardown();
            else
                cordonSystem?.Init();
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            if (cordonSystem == null) return;
            if (isTeardown)
            {
                cordonSystem.StartTeardown();
                cordonSystem.onTeardownComplete.AddListener(HandleComplete);
            }
            else
            {
                cordonSystem.StartLine();
                cordonSystem.onCordonComplete.AddListener(HandleComplete);
            }
            cordonSystem.ProgressChanged += UpdateProgress;
            UpdateProgress();
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            if (cordonSystem == null) return;
            cordonSystem.onCordonComplete.RemoveListener(HandleComplete);
            cordonSystem.onTeardownComplete.RemoveListener(HandleComplete);
            cordonSystem.ProgressChanged -= UpdateProgress;
        }

        private void UpdateProgress()
        {
            string text = isTeardown
                ? $"已收回支柱 {cordonSystem.CollectedPostCount} / {cordonSystem.PostCount}"
                : cordonSystem.AwaitingClose
                    ? "請把繩捲帶回第一根支柱，封閉警戒線"
                    : $"已繞過支柱 {cordonSystem.ActivatedPostCount} / {cordonSystem.PostCount}";
            InstructionPanel.Instance?.SetProgress(text);
        }

        private void HandleComplete()
        {
            OnComplete?.Invoke();
        }
    }
}
