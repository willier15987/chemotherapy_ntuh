using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// WearableItem.OnWorn 觸發後完成此步驟。
    /// </summary>
    public class WearItemHandler : MonoBehaviour, IStepHandler, IStepGuide
    {
        [SerializeField] private WearableItem wearableItem;

        public event Action OnComplete;

        /// <summary>還沒拿起就標這件；拿在手上時要戴到身上，不另外標示。</summary>
        public void CollectGuideTargets(List<GuideTarget> targets)
        {
            if (wearableItem != null && !wearableItem.IsWorn && !GuideUtil.IsHeld(wearableItem.gameObject))
                GuideUtil.Add(targets, wearableItem);
        }

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            if (wearableItem != null) yield return wearableItem.gameObject;
        }

        public void ResetState(StepEnterMode mode)
        {
            if (wearableItem == null) return;
            if (mode == StepEnterMode.Previous || mode == StepEnterMode.Restart)
                wearableItem.ResetWear();
            RuntimeObjectState.UnlockInteraction(wearableItem.gameObject);
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            if (wearableItem == null) return;
            wearableItem.OnWorn.AddListener(HandleWorn);
            // 只在本步驟開放穿戴：提早或跳順序戴上都不會生效，也就不會漏接 OnWorn
            wearableItem.CanWear = true;
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            if (wearableItem == null) return;
            wearableItem.OnWorn.RemoveListener(HandleWorn);
            wearableItem.CanWear = false;
        }

        private void HandleWorn()
        {
            RuntimeObjectState.LockInteraction(wearableItem.gameObject);
            OnComplete?.Invoke();
        }
    }
}
