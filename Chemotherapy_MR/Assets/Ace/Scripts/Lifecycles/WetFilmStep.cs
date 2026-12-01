using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 掛在擦拭步驟上：這一步進行中，擦過的格子會在指定的濕潤層（WetFilm）上浮現。
    /// Phase4 清水擦拭 → 無色水痕；漂白水擦拭 → 淡黃濕潤層（2026-11-18）。
    /// </summary>
    public class WetFilmStep : MonoBehaviour, IStepLifecycle
    {
        [SerializeField] private WetFilm film;

        public void OnStepEnter(StepEnterMode mode)
        {
            if (film != null) film.SetRevealing(true);
        }

        public void OnStepExit()
        {
            if (film != null) film.SetRevealing(false);
        }
    }
}
