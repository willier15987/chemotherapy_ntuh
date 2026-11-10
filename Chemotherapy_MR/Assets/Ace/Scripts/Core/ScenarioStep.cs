using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 掛在 Step GameObject 上（與 StepController 同一物件）：此步驟只在指定的溢灑類型執行，
    /// 其他類型時 TutorialPhase 會直接跳過（前進與上一步皆然）。沒掛此元件的步驟兩種類型都會執行。
    /// </summary>
    public class ScenarioStep : MonoBehaviour
    {
        [SerializeField] private SpillScenario scenario;

        public bool Matches(SpillScenario current) => current == scenario;
    }
}
