using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 多件穿戴物合併成一個步驟：每件都拿得起來，但只有輪到的那一件戴得上，依序全部戴妥才完成。
    /// 學員把還沒輪到的物品拿到穿戴位置時，跳出順序錯誤提示並播放提示音（物品不會戴上）。
    /// 面板只顯示件數，不提示下一件是什麼；順序寫在開場說明，影片也有示範。
    /// </summary>
    public class WearSequenceHandler : MonoBehaviour, IStepHandler, IStepGuide
    {
        /// <summary>
        /// 標出所有還沒穿上的裝備（不只下一件）：2026-11-10 使用者決定穿戴中不提示下一件是什麼，
        /// 順序是學習重點，引導只告訴學員裝備在哪裡。拿在手上的不標。
        /// </summary>
        public void CollectGuideTargets(List<GuideTarget> targets)
        {
            if (!_listening || items == null) return;
            foreach (var item in items)
                if (item != null && !item.IsWorn && !GuideUtil.IsHeld(item.gameObject)) GuideUtil.Add(targets, item);
        }

        [Tooltip("依正確穿戴順序排列")]
        [SerializeField] private WearableItem[] items;

        [Header("順序錯誤提示")]
        [SerializeField] private TimedWarningPopup orderWarning;
        [SerializeField, TextArea(2, 4)] private string orderWarningMessage =
            "穿戴順序不正確！\n請依正確順序穿戴防護裝備。";
        [Tooltip("還沒輪到的物品在穿戴位置停留多久（秒）才提示，避免拿取、搬動時路過就誤報")]
        [SerializeField] private float warnDelay = 0.4f;
        [Tooltip("兩次提示的最短間隔（秒）")]
        [SerializeField] private float warnCooldown = 2f;

        public event Action OnComplete;

        private int _next;
        private bool _listening;
        // 還沒輪到的物品停在穿戴位置的累計秒數；-1 表示這次已提示過，拿開後才重新計算
        private float[] _atPoseTime;
        private float _nextWarnTime;

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            if (items == null) yield break;
            foreach (var item in items)
                if (item != null) yield return item.gameObject;
        }

        public void ResetState(StepEnterMode mode)
        {
            if (items == null) return;
            foreach (var item in items)
            {
                if (item == null) continue;
                item.CanWear = false;
                // 正常進入也要清：在本步按上一步回到開場時，戴上的旗標不會被別的步驟清掉。
                // 只有 Debug 跳步保留，讓跳進來時已戴的物品照樣算數。
                if (mode != StepEnterMode.Jump) item.ResetWear();
                if (!item.IsWorn) RuntimeObjectState.UnlockInteraction(item.gameObject);
            }
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            if (items == null || items.Length == 0) return;
            _atPoseTime = new float[items.Length];
            _nextWarnTime = 0f;
            foreach (var item in items)
            {
                if (item == null) continue;
                item.OnWorn.AddListener(HandleWorn);
                if (!item.IsWorn) RuntimeObjectState.UnlockInteraction(item.gameObject);
            }

            _next = 0;
            SkipWorn();
            _listening = true;
            OpenNext();
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            _listening = false;
            if (orderWarning != null) orderWarning.Hide();
            if (items == null) return;
            foreach (var item in items)
            {
                if (item == null) continue;
                item.OnWorn.RemoveListener(HandleWorn);
                item.CanWear = false;
            }
        }

        private void Update()
        {
            if (!_listening || orderWarning == null) return;
            for (int i = _next + 1; i < items.Length; i++)
            {
                var item = items[i];
                if (item == null || item.IsWorn) continue;
                if (!item.IsAtWearPose)
                {
                    _atPoseTime[i] = 0f;
                    continue;
                }
                if (_atPoseTime[i] < 0f) continue;

                _atPoseTime[i] += Time.deltaTime;
                if (_atPoseTime[i] < warnDelay || Time.time < _nextWarnTime) continue;
                _atPoseTime[i] = -1f;
                _nextWarnTime = Time.time + warnCooldown;
                orderWarning.Show(orderWarningMessage);
            }
        }

        /// <summary>只有 CanWear 的那一件會觸發 OnWorn，也就是輪到的那一件。</summary>
        private void HandleWorn()
        {
            if (!_listening || _next >= items.Length || !items[_next].IsWorn) return;
            _next++;
            SkipWorn();
            if (orderWarning != null) orderWarning.Hide();
            // 每戴好一件給成功音效；最後一件由 Phase 完成步驟時播放，避免連響兩次
            if (_next < items.Length) AudioManager.Instance?.PlayStepDone();
            OpenNext();
        }

        private void SkipWorn()
        {
            // Debug 跳步進來時前面幾件可能已經戴上
            while (_next < items.Length && (items[_next] == null || items[_next].IsWorn)) _next++;
        }

        private void OpenNext()
        {
            for (int i = 0; i < items.Length; i++)
                if (items[i] != null) items[i].CanWear = i == _next;
            InstructionPanel.Instance?.SetProgress($"已穿戴 {_next} / {items.Length}");
            if (_next < items.Length) return;

            _listening = false;
            OnComplete?.Invoke();
        }
    }
}
