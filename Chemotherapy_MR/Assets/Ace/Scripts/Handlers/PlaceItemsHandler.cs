using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 所有指定的 PlacementZone 都完成放置後，完成此步驟。
    /// </summary>
    public class PlaceItemsHandler : MonoBehaviour, IStepHandler
    {
        [SerializeField] private PlacementZone[] zones;

        public event Action OnComplete;

        private int _placedCount;
        private bool _isActive;

        private void Update()
        {
            if (!_isActive) return;
            foreach (var zone in zones)
                zone?.Tick();
        }

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            foreach (var zone in zones)
                if (zone != null)
                    foreach (var item in zone.ExpectedItem)
                        if (item != null) yield return item;
        }

        public void ResetState(StepEnterMode mode)
        {
            foreach (var zone in zones)
                zone?.ResetZone();
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            _placedCount = 0;
            _isActive = true;
            foreach (var zone in zones)
            {
                if (zone == null) continue;
                zone.ItemPlaced += OnZonePlaced;
                if (zone.IsPlaced)
                {
                    _placedCount++;
                    continue;
                }
                // 物品可能被先前步驟的其他放置區鎖住（例如 Phase1 擺好的警示牌到 Phase6 要收回），
                // 不能只靠本放置區的歷史紀錄解鎖
                foreach (var item in zone.ExpectedItem)
                    if (item != null) RuntimeObjectState.UnlockInteraction(item);
            }
            UpdateProgress();
            CheckAllPlaced();
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            _isActive = false;
            foreach (var zone in zones)
                if (zone != null) zone.ItemPlaced -= OnZonePlaced;
        }

        private void OnZonePlaced(PlacementZone zone, GameObject item)
        {
            _placedCount++;
            UpdateProgress();
            CheckAllPlaced();
        }

        private void UpdateProgress()
        {
            if (zones.Length > 1)
                InstructionPanel.Instance?.SetProgress($"已擺放 {Mathf.Min(_placedCount, zones.Length)} / {zones.Length}");
        }

        private void CheckAllPlaced()
        {
            if (_placedCount >= zones.Length)
                OnComplete?.Invoke();
        }
    }
}
