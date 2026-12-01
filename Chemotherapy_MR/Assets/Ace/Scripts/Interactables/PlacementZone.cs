using UnityEngine;
using UnityEngine.Events;
using Oculus.Interaction;
using System;
using System.Collections.Generic;

namespace Ace.Tutorial
{
    /// <summary>
    /// 桌上某一指定擺放位置的吸附與狀態管理。
    ///
    /// 使用方式：
    ///   1. 在場景中每個擺放點放一個空物件，掛上此腳本。
    ///   2. 將對應的可抓取物件（expectedItem）拖入 Inspector。
    ///   3. 設定 snapDistance（吸附觸發距離）。
    ///   4. Tick()（由 PlaceItemsHandler 在步驟進行中逐幀呼叫）偵測物件是否靠近且已放開。
    ///
    /// 視覺狀態：
    ///   Waiting  → 閃爍提示（由外部控制，此腳本只負責材質切換）
    ///   Placed   → 停止閃爍，物件吸附定位並鎖定（isKinematic = true）
    /// </summary>
    public class PlacementZone : MonoBehaviour
    {
        [Header("配置")]
        [Tooltip("此位置預期放置的物件")]
        [SerializeField] private List<GameObject> expectedItem = new List<GameObject>();
        private GameObject currentZoneItme;
        [Tooltip("實際吸附位置。未指定時使用此 PlacementZone 物件自身 Transform。")]
        [SerializeField] private Transform placementAnchor;
        [Tooltip("放開手時觸發自動吸附的距離（公尺）")]
        [SerializeField] private float snapDistance = 0.15f;
        [Tooltip("吸附後往下貼合下方表面的最大距離（公尺）。0 = 不貼合，停在吸附點。避免吸附點略高於桌面時物件浮在空中")]
        [SerializeField] private float settleDistance = 0.15f;
        [Tooltip("選填：放開時在這個器材箱內就算放回，不吸附、不鎖定，讓它自然落在箱裡的物品堆上" +
                 "（2026-11-27 箱內物品改成自然堆放，沒有固定格位）。指定時不使用吸附距離")]
        [SerializeField] private StorageBox storageArea;

        [Header("視覺回饋")]
        [Tooltip("等待中的顯示物件（如發光框線），Placed 時自動隱藏")]
        [SerializeField] private GameObject waitingVisual;
        [Tooltip("已放置的顯示物件（如對勾圖示），Placed 時自動顯示")]
        [SerializeField] private GameObject placedVisual;

        [Header("事件")]
        /// <summary>物件成功吸附後觸發</summary>
        public UnityEvent onItemPlaced;
        public event Action<PlacementZone, GameObject> ItemPlaced;

        // ── 內部狀態 ──────────────────────────────────────────

        /// <summary>此位置是否已完成放置</summary>
        public bool IsPlaced { get; private set; }
        public List<GameObject> ExpectedItem => expectedItem;
        /// <summary>已吸附在此放置區的物件；尚未放置為 null。</summary>
        public GameObject PlacedItem => IsPlaced ? currentZoneItme : null;
        public Transform PlacementAnchor => placementAnchor != null ? placementAnchor : transform;

        [SerializeField]
        private Grabbable grabbable;
        private Rigidbody itemRigidbody;

        // ─────────────────────────────────────────────────────

        private void Awake()
        {
            CacheItemReferences();
        }

        private void Start()
        {
            RefreshVisuals();
        }

        // ── 對外 API（由 PlaceItemsHandler 逐幀呼叫）─────────
        /*
        public void Configure(GameObject item, Transform anchor)
        {
            expectedItem = item;
            placementAnchor = anchor;
            CacheItemReferences();
            RefreshVisuals();
        }*/

        /// <summary>
        /// 每幀偵測：物件靠近且剛放開手時觸發自動吸附。
        /// 由 PlaceItemsHandler.Update() 驅動，只在該 Step 進行中呼叫。
        /// </summary>
        public void Tick()
        {
            if (IsPlaced || expectedItem.Count == 0) return;

            for (int i = 0; i < expectedItem.Count; i++)
            {
                if (expectedItem[i] == null) continue;
                if (IsSpecificItemHeld(expectedItem[i])) continue;

                if (storageArea != null)
                {
                    if (storageArea.Contains(expectedItem[i].transform.position))
                    {
                        MarkPlaced(expectedItem[i]);
                        return;
                    }
                    continue;
                }

                float dist = Vector3.Distance(expectedItem[i].transform.position, PlacementAnchor.position);
                if (dist <= snapDistance)
                {
                    Snap(expectedItem[i]);
                    return;
                }
            }

        }

        private bool IsSpecificItemHeld(GameObject obj)
        {
            var g = obj.GetComponent<Grabbable>();
            if (g == null || !g.isActiveAndEnabled) return false;
            return g.SelectingPointsCount > 0;
        }

        /// <summary>
        /// 強制重置此放置區至初始狀態（PlaceItemsHandler.ResetState 呼叫）。
        /// </summary>
        public void ResetZone()
        {
            CacheItemReferences();
            IsPlaced = false;

            if (currentZoneItme != null) RuntimeObjectState.UnlockInteraction(currentZoneItme);
            else
            {
                if (itemRigidbody != null) RuntimeObjectState.UnlockInteraction(itemRigidbody.gameObject);
            }

            RefreshVisuals();
        }

        // ── 內部邏輯 ──────────────────────────────────────────

        /// <summary>
        /// 將 expectedItem 吸附至此位置並鎖定。
        /// </summary>
        private void Snap(GameObject _targetObj)
        {
            currentZoneItme = _targetObj;
            CacheItemReferences();
            if (expectedItem == null) return;

            IsPlaced = true;

            _targetObj.transform.position = PlacementAnchor.position;
            _targetObj.transform.rotation = PlacementAnchor.rotation;
            SettleOnSurface(_targetObj);

            // 鎖定物件：不受物理影響，不可再抓取；吸附位置記為合法位置供掉落回復使用
            RuntimeObjectState.LockInteraction(_targetObj);
            RuntimeObjectState.MarkLegalPose(_targetObj);

            RefreshVisuals();
            onItemPlaced?.Invoke();
            ItemPlaced?.Invoke(this, _targetObj);
        }

        /// <summary>放進器材箱：只記錄已放回，位置與物理交給箱內堆疊。</summary>
        private void MarkPlaced(GameObject item)
        {
            currentZoneItme = item;
            CacheItemReferences();
            IsPlaced = true;
            RefreshVisuals();
            onItemPlaced?.Invoke();
            ItemPlaced?.Invoke(this, item);
        }

        private readonly RaycastHit[] _settleHits = new RaycastHit[8];

        /// <summary>從物件底部往下找最近的非 Trigger 表面（排除自己），在 settleDistance 內就往下貼合。</summary>
        private void SettleOnSurface(GameObject obj)
        {
            if (settleDistance <= 0f) return;
            Physics.SyncTransforms();

            bool hasBounds = false;
            Bounds b = default;
            foreach (var col in obj.GetComponentsInChildren<Collider>())
            {
                if (!col.enabled || col.isTrigger) continue;
                if (!hasBounds) { b = col.bounds; hasBounds = true; }
                else b.Encapsulate(col.bounds);
            }
            if (!hasBounds)
                foreach (var r in obj.GetComponentsInChildren<Renderer>())
                {
                    if (!hasBounds) { b = r.bounds; hasBounds = true; }
                    else b.Encapsulate(r.bounds);
                }
            if (!hasBounds) return;

            const float lift = 0.002f;
            Vector3 origin = new Vector3(b.center.x, b.min.y + lift, b.center.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _settleHits, settleDistance + lift,
                                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (_settleHits[i].collider.transform.IsChildOf(obj.transform)) continue;
                nearest = Mathf.Min(nearest, _settleHits[i].distance);
            }
            if (nearest < float.MaxValue)
                obj.transform.position += Vector3.down * Mathf.Max(0f, nearest - lift);
        }

        /// <summary>
        /// 根據 grabbable 持有狀態判斷物件是否正被手持。
        /// Grabbable 元件不存在時視為未持有。
        /// </summary>
        private bool IsItemHeld()
        {
            if (grabbable == null || !grabbable.isActiveAndEnabled) return false;
            return grabbable.SelectingPointsCount > 0;
        }

        private void CacheItemReferences()
        {
            if (currentZoneItme == null)
                return;

            grabbable = currentZoneItme.GetComponent<Grabbable>();
            itemRigidbody = currentZoneItme.GetComponent<Rigidbody>();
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
