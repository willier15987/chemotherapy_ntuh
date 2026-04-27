using UnityEngine;
using UnityEngine.Events;

namespace Ace.Tutorial
{
    /// <summary>
    /// 通用穿戴元件。
    /// 掛在可抓取的 PPE 物件上（口罩、手套、防護衣等）。
    /// 每幀偵測物件與 targetAnchor 的距離，當距離小於 wearDistance 時，
    /// 自動貼附到錨點並觸發 OnWorn 事件通知外部（如 Phase1）。
    /// 需搭配 Meta ISDK 的 Grabbable / HandGrabInteractable 使用，
    /// 讓學員能用手部追蹤抓起物件並靠近臉部/身體。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class WearableItem : MonoBehaviour
    {
        [Header("穿戴設定")]
        [SerializeField] private Transform targetAnchor;       // 臉部/手部錨點（如 CenterEyeAnchor）
        [SerializeField] private float wearDistance = 0.15f;   // 觸發穿戴的距離（公尺）

        [Header("穿戴後位置（相對 targetAnchor 的 local offset）")]
        [SerializeField] private Vector3 wornLocalPosition = new Vector3(0f, -0.05f, 0.08f);
        [SerializeField] private Vector3 wornLocalRotation = new Vector3(0f, 0f, 0f);

        [Header("事件")]
        /// <summary>物件被成功穿戴後觸發一次，供 Phase 腳本訂閱以推進步驟</summary>
        public UnityEvent OnWorn;

        private Rigidbody rb;
        private bool isWorn = false;

        /// <summary>
        /// Unity 生命週期：快取 Rigidbody 元件。
        /// </summary>
        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
        }

        /// <summary>
        /// Unity 生命週期：每幀偵測物件與錨點的距離。
        /// 已穿戴（isWorn）或無錨點時直接跳過，避免重複觸發。
        /// </summary>
        private void Update()
        {
            if (isWorn) return;
            if (targetAnchor == null) return;

            float dist = Vector3.Distance(transform.position, targetAnchor.position);
            if (dist <= wearDistance)
            {
                Wear();
            }
        }

        /// <summary>
        /// 執行穿戴：停止物理模擬、將物件貼附到 targetAnchor，並觸發 OnWorn 事件。
        /// 只會執行一次（由 isWorn 旗標保護）。
        /// </summary>
        private void Wear()
        {
            isWorn = true;

            // 停止物理模擬，防止穿戴後仍受重力影響
            rb.isKinematic = true;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;

            // 貼附到 anchor 並套用 Inspector 設定的 local offset
            transform.SetParent(targetAnchor);
            transform.localPosition = wornLocalRotation == Vector3.zero
                ? wornLocalPosition
                : wornLocalPosition;
            transform.localRotation = Quaternion.Euler(wornLocalRotation);

            // 通知外部（Phase 腳本）穿戴完成
            OnWorn?.Invoke();
        }

        /// <summary>
        /// 重置穿戴狀態，將物件放回指定位置並重新啟用物理。
        /// 用於練習模式重來（Retry）時使用。
        /// </summary>
        /// <param name="resetPosition">物件重置後的世界座標位置</param>
        public void ResetWearable(Vector3 resetPosition)
        {
            isWorn = false;
            transform.SetParent(null);
            transform.position = resetPosition;
            rb.isKinematic = false;
        }

#if UNITY_EDITOR
        /// <summary>
        /// 在 Editor 中選取物件時，於 Scene View 畫出穿戴觸發範圍（青色圓球）。
        /// 僅在 Editor 模式下有效，不影響執行期效能。
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            if (targetAnchor == null) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(targetAnchor.position, wearDistance);
        }
#endif
    }
}
