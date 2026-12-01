using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>同一操作步驟依液體／粉末情境顯示對應說明。</summary>
    public class ScenarioStepText : MonoBehaviour
    {
        [SerializeField] private string liquidTitle;
        [SerializeField, TextArea] private string liquidBody;
        [SerializeField] private string powderTitle;
        [SerializeField, TextArea] private string powderBody;

        [Header("語音（液體／粉末各一段；空白時用 StepController 的 stepAudio）")]
        [SerializeField] private AudioClip liquidAudio;
        [SerializeField] private AudioClip powderAudio;

        public void GetText(SpillScenario scenario, out string title, out string body)
        {
            bool powder = scenario == SpillScenario.Powder;
            title = powder ? powderTitle : liquidTitle;
            body = powder ? powderBody : liquidBody;
        }

        public AudioClip GetAudio(SpillScenario scenario) =>
            scenario == SpillScenario.Powder ? powderAudio : liquidAudio;
    }
}
