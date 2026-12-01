using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 掛在要往桶裡丟東西的步驟上：進入步驟打開蓋子，離開步驟（下一步、上一步、重來）蓋回去。
    /// 連續兩步都掛時，離開與進入在同一幀，蓋子不會闔上再打開。
    /// </summary>
    public class OpenLidStep : MonoBehaviour, IStepLifecycle
    {
        [SerializeField] private HingedLid lid;

        public void OnStepEnter(StepEnterMode mode)
        {
            if (lid != null) lid.SetOpen(true);
        }

        public void OnStepExit()
        {
            if (lid != null) lid.SetOpen(false);
        }
    }
}
