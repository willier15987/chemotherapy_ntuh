using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 按下 Next 按鈕後完成此步驟。
    /// </summary>
    public class NextButtonHandler : MonoBehaviour, IStepHandler, IStepGuide
    {
        public event Action OnComplete;

        /// <summary>只要按下一步：引導指向說明面板的「下一步」按鈕（只出方向箭頭，不加標記）。</summary>
        public void CollectGuideTargets(List<GuideTarget> targets)
        {
            var button = InstructionPanel.Instance != null ? InstructionPanel.Instance.NextButton : null;
            if (button != null) targets.Add(new GuideTarget(button, marker: false));
        }

        public IEnumerable<GameObject> GetTrackedObjects() { yield break; }
        public void ResetState(StepEnterMode mode) { }
        public void OnStepEnter(StepEnterMode mode) { }
        public void OnStepExit() { }

        public void RequestComplete() => OnComplete?.Invoke();
    }
}
