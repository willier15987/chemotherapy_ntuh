using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 警戒線繩捲元件。
    /// 掛在學員可抓取的繩捲 GameObject 上。
    /// IsHeld 屬性決定 CordonSystem 是否開始追蹤。
    ///
    /// 接線方式（Inspector）：
    ///   將此 GameObject 上的 ISDK Grabbable 元件的
    ///   WhenPointerEventRaised 或 SelectEntered → 呼叫 SetHeld(true)
    ///   SelectExited → 呼叫 SetHeld(false)
    /// </summary>
    public class CordonReel : MonoBehaviour
    {
        [Header("Editor 測試")]
        [Tooltip("勾選後在 Editor 中強制視為已抓取，方便測試不需要 ISDK")]
        [SerializeField] private bool debugForceHeld = false;

        /// <summary>繩捲目前是否被學員抓取（唯讀）</summary>
        public bool IsHeld { get; private set; }

        private void Update()
        {
            // debugForceHeld 開啟時強制覆寫 IsHeld
            if (debugForceHeld)
                IsHeld = true;
        }

        /// <summary>
        /// 由 ISDK Grabbable 的 SelectEntered 事件呼叫（抓取）
        /// 或 SelectExited 事件呼叫（放開）。
        /// 也可由程式碼直接呼叫以手動控制狀態。
        /// </summary>
        /// <param name="held">true = 已抓取；false = 已放開</param>
        public void SetHeld(bool held)
        {
            IsHeld = held;
        }
    }
}
