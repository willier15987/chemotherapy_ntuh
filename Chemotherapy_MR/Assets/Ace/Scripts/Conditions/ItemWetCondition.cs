using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 檢查目標物件的材質是否為 wetMaterial。
    /// 只作為 IStepCondition，不控制 WipeZone 的開關（由 WipeZoneHandler 負責）。
    /// </summary>
    public class ItemWetCondition : MonoBehaviour, IStepCondition
    {
        [SerializeField] private Renderer targetRenderer;
        [SerializeField] private Material wetMaterial;
        [Tooltip("共用看護墊步驟：只有粉末情境需要先沾濕，液體直接用乾墊吸附")]
        [SerializeField] private bool onlyForPowder;

        public bool IsWet() =>
            targetRenderer != null && wetMaterial != null &&
            targetRenderer.sharedMaterial == wetMaterial;

        public bool IsMet()
        {
            if (onlyForPowder && TutorialManager.Instance != null &&
                TutorialManager.Instance.Scenario != SpillScenario.Powder) return true;
            return IsWet();
        }
    }
}
