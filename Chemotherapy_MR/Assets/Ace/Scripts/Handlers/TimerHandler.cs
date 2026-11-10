using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// CountdownTimer 結束後觸發完成。
    /// </summary>
    public class TimerHandler : MonoBehaviour, IStepHandler
    {
        [SerializeField] private CountdownTimer timer;

        public event Action OnComplete;

        public IEnumerable<GameObject> GetTrackedObjects() { yield break; }

        public void ResetState(StepEnterMode mode)
        {
            timer?.ResetTimer();
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            if (timer != null)
            {
                timer.OnTimerComplete.AddListener(HandleTimerComplete);
                timer.StartTimer();
            }
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            if (timer != null)
            {
                timer.OnTimerComplete.RemoveListener(HandleTimerComplete);
                timer.StopTimer();
            }
        }

        private void HandleTimerComplete()
        {
            OnComplete?.Invoke();
        }
    }
}
