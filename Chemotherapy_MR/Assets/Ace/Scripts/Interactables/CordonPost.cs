using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 警戒樁的視覺狀態列舉。
    /// Inactive    : 灰色，尚未輪到此樁
    /// NextTarget  : 閃爍發光，提示學員下一個要觸碰的目標
    /// Activated   : 綠色常亮，已成功觸碰完成
    /// </summary>
    public enum CordonPostState
    {
        Inactive,
        NextTarget,
        Activated
    }

    /// <summary>
    /// 警戒樁元件。
    /// 掛在每根警戒樁 GameObject 上，負責切換視覺狀態。
    /// 狀態的切換由 CordonSystem 統一管理，此腳本只負責視覺表現。
    ///
    /// Material 設定建議：
    ///   inactiveMaterial  → 灰白色，無 Emission
    ///   nextTargetMaterial → 亮黃色，有 Emission（搭配 PingPong 脈衝）
    ///   activatedMaterial  → 綠色，有 Emission（常亮）
    /// </summary>
    public class CordonPost : MonoBehaviour
    {
        [Header("視覺元件")]
        [SerializeField] private Renderer postRenderer;

        [Header("各狀態的 Material")]
        [SerializeField] private Material inactiveMaterial;
        [SerializeField] private Material nextTargetMaterial;
        [SerializeField] private Material activatedMaterial;

        [Header("NextTarget 脈衝設定")]
        [Tooltip("Emission 脈衝的速度，數值越大越快")]
        [SerializeField] private float pulseSpeed = 2f;

        /// <summary>目前的視覺狀態（唯讀）</summary>
        public CordonPostState State { get; private set; } = CordonPostState.Inactive;

        private float pulseTimer = 0f;

        private void Update()
        {
            // 只有 NextTarget 狀態需要每幀更新 Emission 脈衝
            if (State != CordonPostState.NextTarget) return;

            pulseTimer += Time.deltaTime * pulseSpeed;
            float intensity = Mathf.PingPong(pulseTimer, 1f);

            // 透過 HDR Emission Color 的亮度控制脈衝強度
            // 需要 Material 開啟 Emission 並勾選 GPU Instancing
            Color baseEmission = nextTargetMaterial.GetColor("_EmissionColor").linear;
            postRenderer.material.SetColor("_EmissionColor", baseEmission * intensity);
        }

        /// <summary>
        /// 切換此樁的視覺狀態。
        /// 由 CordonSystem 在適當時機呼叫。
        /// </summary>
        /// <param name="state">目標狀態</param>
        public void SetState(CordonPostState state)
        {
            State = state;
            pulseTimer = 0f;

            switch (state)
            {
                case CordonPostState.Inactive:
                    postRenderer.material = inactiveMaterial;
                    break;

                case CordonPostState.NextTarget:
                    // 複製 Material 以避免修改到共用資源
                    postRenderer.material = new Material(nextTargetMaterial);
                    break;

                case CordonPostState.Activated:
                    postRenderer.material = activatedMaterial;
                    break;
            }
        }
    }
}
