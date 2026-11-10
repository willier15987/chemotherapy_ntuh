using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using TMPro;

namespace Ace.Tutorial
{
    /// <summary>
    /// 倒數計時器。由 TimerHandler 在 Step 進入時呼叫 StartTimer()。
    /// Inspector 可設定正式時長與 Debug 快速時長。
    /// </summary>
    public class CountdownTimer : MonoBehaviour
    {
        [SerializeField] private float duration = 600f;
        [SerializeField] private float debugDuration = 5f;
        [SerializeField] private TextMeshProUGUI timerText;

        public UnityEvent OnTimerComplete;

        private Coroutine _timerCoroutine;
        private float _remainingSeconds;
        private bool _isRunning;

        public bool IsRunning => _isRunning;

        private void Awake()
        {
            _remainingSeconds = duration;
            UpdateDisplay(duration);
        }

        public void StartTimer(bool debugMode = false)
        {
            StopTimer();
            float target = debugMode ? debugDuration : duration;
            _remainingSeconds = target;
            UpdateDisplay(target);
            _timerCoroutine = StartCoroutine(RunTimer(target));
            _isRunning = true;
        }

        public void StopTimer()
        {
            if (_timerCoroutine != null)
            {
                StopCoroutine(_timerCoroutine);
                _timerCoroutine = null;
            }
            _isRunning = false;
        }

        public void ResetTimer()
        {
            StopTimer();
            _remainingSeconds = duration;
            UpdateDisplay(duration);
        }

        private IEnumerator RunTimer(float totalSeconds)
        {
            float remaining = totalSeconds;
            while (remaining > 0f)
            {
                remaining -= Time.deltaTime;
                _remainingSeconds = Mathf.Max(0f, remaining);
                UpdateDisplay(_remainingSeconds);
                yield return null;
            }
            _isRunning = false;
            _timerCoroutine = null;
            OnTimerComplete?.Invoke();
        }

        private void UpdateDisplay(float seconds)
        {
            if (timerText == null) return;
            int m = Mathf.FloorToInt(seconds / 60f);
            int s = Mathf.FloorToInt(seconds % 60f);
            timerText.SetText($"{m:D2}:{s:D2}");
        }
    }
}
