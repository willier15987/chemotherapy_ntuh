using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// CordonSystem 完成後觸發 Step 完成。
    /// </summary>
    public class CordonHandler : MonoBehaviour, IStepHandler, IStepGuide
    {
        [SerializeField] private CordonSystem cordonSystem;
        [Tooltip("勾選後進入撤除模式（Phase 6 使用）")]
        [SerializeField] private bool isTeardown = false;

        public event Action OnComplete;

        /// <summary>繩捲沒拿著就標繩捲（拉線時在桌上、撤除時在樁上），拿著就標下一根要繞過／收回的樁。</summary>
        public void CollectGuideTargets(List<GuideTarget> targets)
        {
            if (cordonSystem == null || cordonSystem.Reel == null) return;
            var post = cordonSystem.GuidePost;
            if (post == null) return;
            var reel = cordonSystem.Reel;
            if (reel.IsHeld || GuideUtil.IsHeld(reel.gameObject)) GuideUtil.Add(targets, post);
            else GuideUtil.Add(targets, reel);
        }

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            // 設立與撤除都用同一個繩捲（撤除時重新出現），上一步要還原它的顯示與位置
            if (cordonSystem != null && cordonSystem.Reel != null)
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
