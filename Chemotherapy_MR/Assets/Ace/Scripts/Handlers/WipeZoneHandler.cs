using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// WipeZone 完成後觸發 Step 完成。
    /// </summary>
    public class WipeZoneHandler : MonoBehaviour, IStepHandler, IStepGuide
    {
        [SerializeField] private WipeZone wipeZone;
        [Tooltip("選填：共用看護墊操作在粉末情境使用此區域；其他步驟留空")]
        [SerializeField] private WipeZone powderWipeZone;
        [SerializeField] private GameObject requiredWiper;
        private WipeZone _activeZone;

        public event Action OnComplete;

        public IEnumerable<GameObject> GetTrackedObjects()
        {
            if (requiredWiper != null) yield return requiredWiper;
        }

        public void ResetState(StepEnterMode mode)
        {
            wipeZone?.ResetZone();
            wipeZone?.SetWipeable(false);
            powderWipeZone?.ResetZone();
            powderWipeZone?.SetWipeable(false);
            // PlacementZone.Snap() 會鎖住 wiper 的 Grabbable，進入擦拭步驟時強制解鎖
            if (requiredWiper != null)
                RuntimeObjectState.UnlockInteraction(requiredWiper);
        }

        public void OnStepEnter(StepEnterMode mode)
        {
            _activeZone = powderWipeZone != null && TutorialManager.Instance != null &&
                TutorialManager.Instance.Scenario == SpillScenario.Powder ? powderWipeZone : wipeZone;
            if (_activeZone == null) return;
            _activeZone.SetRequiredWiper(requiredWiper);
            _activeZone.SetWipeable(true);
            _activeZone.onWipeComplete.AddListener(HandleWipeComplete);
            _activeZone.CellCleaned += HandleCellCleaned;
            UpdateProgress();
        }

        public void RequestComplete() { }

        public void OnStepExit()
        {
            if (_activeZone == null) return;
            _activeZone.SetWipeable(false);
            _activeZone.onWipeComplete.RemoveListener(HandleWipeComplete);
            _activeZone.CellCleaned -= HandleCellCleaned;
            _activeZone = null;
        }

        private void HandleCellCleaned(int index) => UpdateProgress();

        /// <summary>抹布／看護墊沒拿著就標它，拿著就標擦拭區。</summary>
        public void CollectGuideTargets(List<GuideTarget> targets)
        {
            if (_activeZone == null || _activeZone.IsComplete) return;
            if (requiredWiper == null) GuideUtil.Add(targets, _activeZone);
            else GuideUtil.ToolThenTarget(targets, requiredWiper, _activeZone);
        }

        private void UpdateProgress()
        {
            if (_activeZone != null)
                InstructionPanel.Instance?.SetProgress($"擦拭進度 {Mathf.RoundToInt(_activeZone.Progress * 100f)}%");
        }

        private void HandleWipeComplete()
        {
            OnComplete?.Invoke();
        }
    }
}
