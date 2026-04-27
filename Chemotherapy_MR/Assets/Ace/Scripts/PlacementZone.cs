using UnityEngine;
using UnityEngine.Events;
using Oculus.Interaction;

namespace Ace.Tutorial
{
    /// <summary>
    /// 桌上某一指定擺放位置的吸附與狀態管理。
    ///
    /// 使用方式：
    ///   1. 在場景中每個擺放點放一個空物件，掛上此腳本。
    ///   2. 將對應的可抓取物件（expectedItem）拖入 Inspector。
    ///   3. 設定 snapDistance（吸附觸發距離）。
    ///   4. OnPhaseUpdate（由 Phase3 逐幀驅動）偵測物件是否靠近且已放開。
    ///
    /// 視覺狀態：
    ///   Waiting  → 閃爍提示（由外部控制，此腳本只負責材質切換）
    ///   Placed   → 停止閃爍，物件吸附定位並鎖定（isKinematic = true）
    /// </summary>
    public class PlacementZone : MonoBehaviour
    {
        [Header("配置")]
        [Tooltip("此位置預期放置的物件")]
        [SerializeField] private GameObject expectedItem;
        [Tooltip("放開手時觸發自動吸附的距離（公尺）")]
        [SerializeField] private float snapDistance = 0.15f;

        [Header("視覺回饋")]
        [Tooltip("等待中的顯示物件（如發光框線），Placed 時自動隱藏")]
        [SerializeField] private GameObject waitingVisual;
        [Tooltip("已放置的顯示物件（如對勾圖示），Placed 時自動顯示")]
        [SerializeField] private GameObject placedVisual;

        [Header("事件")]
        /// <summary>物件成功吸附後觸發，供 Phase3 計數用</summary>
        public UnityEvent onItemPlaced;

        // ── 內部狀態 ──────────────────────────────────────────

        /// <summary>此位置是否已完成放置</summary>
        public bool IsPlaced { get; private set; }

        private Grabbable grabbable;
        private Rigidbody itemRigidbody;
        private bool wasHeld;

        // ─────────────────────────────────────────────────────

        private void Awake()
        {
            if (expectedItem == null) return;

            grabbable = expectedItem.GetComponent<Grabbable>();
            itemRigidbody = expectedItem.GetComponent<Rigidbody>();
        }

        private void Start()
        {
            RefreshVisuals();
        }

        // ── 對外 API（由 Phase3 逐幀呼叫）────────────────────

        /// <summary>
        /// 每幀偵測：物件靠近且剛放開手時觸發自動吸附。
        /// 由 Phase3_MaterialPrep.OnPhaseUpdate() 驅動，只在 PlaceItems 步驟呼叫。
        /// </summary>
        public void Tick()
        {
            if (IsPlaced || expectedItem == null) return;

            bool isHeld = IsItemHeld();

            // 偵測「從持有 → 放開」的邊緣，且距離夠近
            if (wasHeld && !isHeld)
            {
                float dist = Vector3.Distance(expectedItem.transform.position, transform.position);
                if (dist <= snapDistance)
                    Snap();
            }

            wasHeld = isHeld;
        }

        /// <summary>
        /// 強制重置此放置區至初始狀態（重進 Phase 時使用）。
        /// </summary>
        public void ResetZone()
        {
            IsPlaced = false;
            wasHeld = false;

            if (itemRigidbody != null) itemRigidbody.isKinematic = false;
            if (grabbable != null) grabbable.enabled = true;

            RefreshVisuals();
        }

        // ── 內部邏輯 ──────────────────────────────────────────

        /// <summary>
        /// 將 expectedItem 吸附至此位置並鎖定。
        /// </summary>
        private void Snap()
        {
            IsPlaced = true;

            expectedItem.transform.position = transform.position;
            expectedItem.transform.rotation = transform.rotation;

            // 鎖定物件：不受物理影響，不可再抓取
            if (itemRigidbody != null) itemRigidbody.isKinematic = true;
            if (grabbable != null) grabbable.enabled = false;

            RefreshVisuals();
            onItemPlaced?.Invoke();
        }

        /// <summary>
        /// 根據 grabbable 持有狀態判斷物件是否正被手持。
        /// Grabbable 元件不存在時視為未持有。
        /// </summary>
        private bool IsItemHeld()
        {
            if (grabbable == null) return false;
            // SelectingPointsCount > 0 表示目前有互動點（手）正抓著此物件
            return grabbable.SelectingPointsCount > 0;
        }

        /// <summary>
        /// 根據 IsPlaced 切換 waitingVisual / placedVisual 的顯示狀態。
        /// </summary>
        private void RefreshVisuals()
        {
            if (waitingVisual != null) waitingVisual.SetActive(!IsPlaced);
            if (placedVisual != null) placedVisual.SetActive(IsPlaced);
        }
    }
}
