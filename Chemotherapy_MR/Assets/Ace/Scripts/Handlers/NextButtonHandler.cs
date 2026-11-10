using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 按下 Next 按鈕後完成此步驟。
    /// </summary>
    public class NextButtonHandler : MonoBehaviour, IStepHandler
    {
        public event Action OnComplete;

        public IEnumerable<GameObject> GetTrackedObjects() { yield break; }
        public void ResetState(StepEnterMode mode) { }
        public void OnStepEnter(StepEnterMode mode) { }
        public void OnStepExit() { }

        public void RequestComplete() => OnComplete?.Invoke();
    }
}
