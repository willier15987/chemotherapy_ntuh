using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 掛在可互動物件上，保存該物件的執行期狀態（合法位置、鎖定狀態）。
    /// 由 RuntimeObjectState 自動附加，不需手動掛載。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RuntimeObjectStateHolder : MonoBehaviour
    {
        public bool HasLegalPose { get; private set; }
        public StepObjectState LastLegalState { get; private set; }
        public bool InteractionLocked { get; private set; }

        internal void SetLegalPose(StepObjectState state)
        {
            LastLegalState = state;
            HasLegalPose = true;
        }

        internal void SetInteractionLocked(bool locked)
        {
            InteractionLocked = locked;
        }
    }
}
