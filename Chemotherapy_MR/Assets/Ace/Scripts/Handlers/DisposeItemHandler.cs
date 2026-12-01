using System;
using System.Collections.Generic;
using UnityEngine;
using Oculus.Interaction;

namespace Ace.Tutorial
{
    /// <summary>
    /// 放手後，物件中心進入指定收集區，或根座標靠近袋口時完成丟棄。
    /// </summary>
    public class DisposeItemHandler : MonoBehaviour, IStepHandler, IStepGuide
    {
        [SerializeField] private GameObject item;
        [Tooltip("袋口的定位點；指定 disposalArea 時改用收集區，不使用此單點距離")]
        [SerializeField] private Transform wasteBagTarget;
        [SerializeField] private float snapDistance = 0.2f;
        [Tooltip("選填：以物件實體碰撞範圍的中心是否進入此區域判定。整袋丟桶使用；未指定時沿用袋口距離判定")]
        [SerializeField] private Collider disposalArea;
        [Tooltip("進入步驟前是否鎖定物件互動（Phase 6 廢棄袋需勾選；Phase 3 等步驟不需要）")]
        [SerializeField] private bool lockOnReset = false;

        public event Action OnComplete;

        private Grabbable _grabbable;
        private Collider[] _itemColliders;
        private Rigidbody _itemBody;
        private bool _listening;

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            if (item != null) yield return item;
        }

        /// <summary>物品沒拿著就標物品，拿著就標袋口（或整袋丟棄時的收集區）。</summary>
        public void CollectGuideTargets(List<GuideTarget> targets)
        {
            if (!_listening) return;
            Component bin = disposalArea != null ? disposalArea : wasteBagTarget;
            GuideUtil.ToolThenTarget(targets, item, bin);
        }

        public void ResetState(StepEnterMode mode)
        {
            if (item == null) return;
            if (!lockOnReset) return;

            bool isHeld = false;
            try
            {
                var grabbable = item.GetComponent<Grabbable>();
                isHeld = grabbable != null && grabbable.SelectingPointsCount > 0;
            }
            catch { }

            if (!isHeld)
                RuntimeObjectState.LockInteraction(item);
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            if (item != null)
            {
                RuntimeObjectState.UnlockInteraction(item);
                item.SetActive(true);
                _grabbable = item.GetComponent<Grabbable>();
                _itemBody = item.GetComponent<Rigidbody>();
                _itemColliders = item.GetComponentsInChildren<Collider>(true);
            }
               
            _listening = true;
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            _listening = false;
        }

        // 與剛體同步判定，避免低幀率時連續物理更新讓物件落過袋口後才檢查。
        private void FixedUpdate()
        {
            if (!_listening || item == null || !item.activeInHierarchy) return;
            if (_grabbable != null && _grabbable.isActiveAndEnabled && _grabbable.SelectingPointsCount > 0) return;

            if (IsInsideDisposalTarget())
                Dispose();
        }

        private bool IsInsideDisposalTarget()
        {
            if (disposalArea == null)
                return wasteBagTarget != null &&
                    Vector3.Distance(item.transform.position, wasteBagTarget.position) <= snapDistance;

            if (!disposalArea.enabled || !disposalArea.gameObject.activeInHierarchy) return false;
            bool hasBounds = false;
            Bounds bounds = default;
            foreach (var collider in _itemColliders)
            {
                if (collider == null || !collider.enabled || collider.isTrigger ||
                    !collider.gameObject.activeInHierarchy || collider.attachedRigidbody != _itemBody) continue;
                if (!hasBounds) { bounds = collider.bounds; hasBounds = true; }
                else bounds.Encapsulate(collider.bounds);
            }
            Vector3 center = hasBounds ? bounds.center : item.transform.position;
            // ClosestPoint 支援旋轉後的收集區；不因物件 pivot 位於袋底而漏判。
            return (disposalArea.ClosestPoint(center) - center).sqrMagnitude <= 0.000001f;
        }

        private void Dispose()
        {
            _listening = false;
            item.SetActive(false);
            OnComplete?.Invoke();
        }
    }
}
