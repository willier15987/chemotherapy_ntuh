using UnityEngine;
using UnityEngine.Events;
using Oculus.Interaction;

namespace Ace.Tutorial
{
    /// <summary>
    /// 通用穿戴元件。
    /// 掛在可抓取的 PPE 物件上（口罩、手套、防護衣等）。
    /// 每幀偵測物件與 targetAnchor 的距離，當距離小於 wearDistance 時，
    /// 自動貼附到錨點並觸發 OnWorn 事件通知外部（如 WearItemHandler）。
    /// 需搭配 Meta ISDK 的 Grabbable / HandGrabInteractable 使用，
    /// 讓學員能用手部追蹤抓起物件並靠近臉部/身體。
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class WearableItem : MonoBehaviour
    {
        [Header("穿戴設定")]
        [SerializeField] private Transform targetAnchor;       // 臉部/手部錨點（如 CenterEyeAnchor）
        [SerializeField] private float wearDistance = 0.15f;   // 觸發穿戴的距離（公尺）

        [Tooltip("其他可穿戴的錨點（例如左右手）；預設任一錨點在距離內即穿戴")]
        [SerializeField] private Transform[] extraAnchors;
        [Tooltip("所有錨點都要在距離內才穿戴（手套：一手拿著、另一手靠近）")]
        [SerializeField] private bool requireAllAnchors;
        [Tooltip("必須拿在手上才算穿戴，避免放在桌上時被靠近的頭或手觸發")]
        [SerializeField] private bool requireHeld;
        [Tooltip("穿戴後隱藏物件（護目鏡貼在眼前會擋住視線；手套、隔離衣、鞋套不會跟著身體變形）")]
        [SerializeField] private bool hideWhenWorn;

        [Header("穿戴後位置（相對 targetAnchor 的 local offset）")]
        [SerializeField] private Vector3 wornLocalPosition = new Vector3(0f, -0.05f, 0.08f);
        [SerializeField] private Vector3 wornLocalRotation = new Vector3(0f, 0f, 0f);

        [Header("事件")]
        /// <summary>物件被成功穿戴後觸發一次，供 WearItemHandler 訂閱以推進步驟</summary>
        public UnityEvent OnWorn;

        /// <summary>
        /// 只有所屬步驟進行中才允許穿戴（由 WearItemHandler 開關）。
        /// 否則學員在說明頁先戴上時，步驟還沒訂閱 OnWorn，進入步驟後會永遠等不到穿戴事件。
        /// </summary>
        public bool CanWear { get; set; }
        public bool IsWorn => isWorn;

        /// <summary>
        /// 已拿到穿戴位置（穿戴條件都成立），不論是否輪到它。
        /// 供 WearSequenceHandler 判斷學員是否在穿還沒輪到的物品。
        /// </summary>
        public bool IsAtWearPose =>
            !isWorn && targetAnchor != null && (!requireHeld || IsHeld()) && !InStorage && MatchAnchor() != null;

        /// <summary>還在器材箱裡（箱子在地上，拿取時手、腳邊錨點都可能已在判定距離內）不算穿戴。</summary>
        private bool InStorage => StorageBox.AnyContains(transform.position);

        private Rigidbody rb;
        private Grabbable grabbable;
        private bool isWorn = false;
        private Transform wornAnchor;

        /// <summary>
        /// Unity 生命週期：快取 Rigidbody 元件。
        /// </summary>
        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            grabbable = GetComponent<Grabbable>();
        }

        /// <summary>
        /// Unity 生命週期：每幀偵測物件與錨點的距離。
        /// 已穿戴（isWorn）或無錨點時直接跳過，避免重複觸發。
        /// </summary>
        private void Update()
        {
            if (isWorn || !CanWear) return;
            if (targetAnchor == null) return;
            if (requireHeld && !IsHeld()) return;
            if (InStorage) return;

            Transform anchor = MatchAnchor();
            if (anchor != null)
            {
                Wear(anchor);
            }
        }

        private bool IsHeld() =>
            grabbable != null && grabbable.isActiveAndEnabled && grabbable.SelectingPointsCount > 0;

        /// <summary>回傳要貼附的錨點；未達穿戴條件時回傳 null。</summary>
        private Transform MatchAnchor()
        {
            Transform nearest = null;
            float nearestDist = float.MaxValue;
            int count = 1 + (extraAnchors != null ? extraAnchors.Length : 0);
            for (int i = 0; i < count; i++)
            {
                Transform anchor = i == 0 ? targetAnchor : extraAnchors[i - 1];
                if (anchor == null) continue;
                float dist = Vector3.Distance(transform.position, anchor.position);
                if (dist > wearDistance)
                {
                    if (requireAllAnchors) return null;
                    continue;
                }
                if (dist < nearestDist)
                {
                    nearest = anchor;
                    nearestDist = dist;
                }
            }
            return nearest;
        }

        /// <summary>
        /// 執行穿戴：停止物理模擬、將物件貼附到錨點，並觸發 OnWorn 事件。
        /// 只會執行一次（由 isWorn 旗標保護）。
        /// </summary>
        private void Wear(Transform anchor)
        {
            isWorn = true;
            wornAnchor = anchor;

            // 停止物理模擬，防止穿戴後仍受重力影響
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            RuntimeObjectState.LockInteraction(gameObject);

            // 貼附到 anchor 並套用 Inspector 設定的 local offset
            transform.SetParent(anchor);
            transform.localPosition = wornLocalPosition;
            transform.localRotation = Quaternion.Euler(wornLocalRotation);
            if (hideWhenWorn) gameObject.SetActive(false);

            // 通知外部（WearItemHandler）穿戴完成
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
            wornAnchor = null;
            transform.SetParent(null);
            transform.position = resetPosition;
            RuntimeObjectState.UnlockInteraction(gameObject);
        }

        /// <summary>重置穿戴狀態但不更改位置（由 StepController 快照負責還原位置）。</summary>
        public void ResetWear()
        {
            // 上一步會先還原快照（父物件已回到原處），只有仍掛在錨點上才拆下來
            if (wornAnchor != null && transform.parent == wornAnchor)
                transform.SetParent(null);
            isWorn = false;
            wornAnchor = null;
            RuntimeObjectState.UnlockInteraction(gameObject);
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
