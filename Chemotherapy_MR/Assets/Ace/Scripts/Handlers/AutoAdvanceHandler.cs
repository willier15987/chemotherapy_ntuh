using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 進入 Step 後倒數 N 秒自動完成。
    /// </summary>
    public class AutoAdvanceHandler : MonoBehaviour, IStepHandler
    {
        [SerializeField] private float delay = 3f;

        public event Action OnComplete;

        private Coroutine _coroutine;

        public IEnumerable<GameObject> GetTrackedObjects() { yield break; }
        public void ResetState(StepEnterMode mode) { }
        public void RequestComplete() { }

        public void OnStepEnter(StepEnterMode mode)
        {
            _coroutine = StartCoroutine(AdvanceAfterDelay());
        }

        public void OnStepExit()
        {
            if (_coroutine != null) { StopCoroutine(_coroutine); _coroutine = null; }
        }

        private IEnumerator AdvanceAfterDelay()
        {
            yield return new WaitForSeconds(delay);
            OnComplete?.Invoke();
        }
    }
}
