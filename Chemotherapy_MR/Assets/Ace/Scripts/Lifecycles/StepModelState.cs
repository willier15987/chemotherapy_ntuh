using UnityEngine;

namespace Ace.Tutorial
{
    public class StepModelState : MonoBehaviour, IStepLifecycle
    {
        [SerializeField] private ModelStateController target;
        [SerializeField, Min(0)] private int state;
        [Tooltip("場景 UI 束口確認時固定袋子，待攜帶步驟再解鎖")]
        [SerializeField] private bool lockInteraction;

        public void OnStepEnter(StepEnterMode mode)
        {
            if (target == null) return;
            if (lockInteraction) RuntimeObjectState.LockInteraction(target.gameObject);
            target.ShowState(state);
        }
        public void OnStepExit() { }
    }
}
