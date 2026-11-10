using System.Reflection;
using Oculus.Interaction.UnityCanvas;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 修補 Meta ISDK <see cref="CanvasRenderTexture"/> 的生命週期 bug（SDK v85）。
    /// 面板在同一幀內先隱藏又顯示時（例如 Phase5 在步驟 1 按上一步回開場、再按下一步：開場離開時隱藏影片面板，
    /// 步驟 1 進入時又顯示），OnDisable 用 Destroy 排程刪除渲染攝影機，OnEnable 時它還沒真的被刪，
    /// SDK 以為攝影機還在就沿用；幀尾攝影機被刪後面板畫面停止更新，下次隱藏還會丟 MissingReferenceException。
    /// 這裡偵測到攝影機已被刪，就清掉參照請 SDK 重建，並把現有貼圖接回新攝影機
    /// （SDK 只在貼圖重建時才設定 targetTexture）。掛在 CanvasRenderTexture 同一物件上。
    /// </summary>
    [RequireComponent(typeof(CanvasRenderTexture))]
    public class CanvasRenderTextureGuard : MonoBehaviour
    {
        private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly FieldInfo CameraField = typeof(CanvasRenderTexture).GetField("_camera", Flags);
        private static readonly MethodInfo UpdateCameraMethod = typeof(CanvasRenderTexture).GetMethod("UpdateCamera", Flags);

        private CanvasRenderTexture _target;

        private void Awake()
        {
            _target = GetComponent<CanvasRenderTexture>();
            if (CameraField == null || UpdateCameraMethod == null)
            {
                Debug.LogWarning("[CanvasRenderTextureGuard] Meta SDK 的 CanvasRenderTexture 結構已改變，修補停用；" +
                                 "升級 SDK 後請確認原 bug 是否已修正", this);
                enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (!_target.isActiveAndEnabled) return;
            var cam = (Camera)CameraField.GetValue(_target);
            // 參照還在、但物件已被刪除（Unity 的 == null 為 true）才需要修補
            if (ReferenceEquals(cam, null) || cam != null) return;

            CameraField.SetValue(_target, null);
            UpdateCameraMethod.Invoke(_target, null);
            var fresh = (Camera)CameraField.GetValue(_target);
            if (fresh != null && fresh.targetTexture == null) fresh.targetTexture = _target.Texture as RenderTexture;
        }
    }
}
