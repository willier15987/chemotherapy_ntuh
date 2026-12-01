using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 面向學員的 UI 只轉 Y 軸（2026-11-12 使用者要求）：面板保持直立，不隨頭的高度前後仰，
    /// 近看時文字、圖片才不會呈梯形變形。位置仍可跟著視線上下移動，只有朝向限制在水平。
    /// </summary>
    public static class UiFacing
    {
        /// <param name="forward">面板 +Z 要指的方向（通常是「學員 → 面板」）</param>
        /// <param name="fallback">forward 幾乎垂直（低頭／抬頭直視）時改用它的水平分量，例如頭的 up</param>
        public static Quaternion Upright(Vector3 forward, Vector3 fallback)
        {
            Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.ProjectOnPlane(fallback, Vector3.up);
            if (flat.sqrMagnitude < 1e-6f) flat = Vector3.forward;
            return Quaternion.LookRotation(flat.normalized, Vector3.up);
        }
    }
}
