using System;
using UnityEngine;
using UnityEngine.Events;
using Oculus.Interaction;

namespace Ace.Tutorial
{
    /// <summary>
    /// 格子式擦拭區域。
    /// 將溢灑範圍劃分為 columns × rows 個格子，
    /// 手持清潔物件（Grabbable.SelectingPointsCount > 0）在格子上移動時，
    /// 接觸到的格子標記為已清潔；達到 requiredRatio 後觸發 onWipeComplete。
    ///
    /// 使用方式：
    ///   1. 在場景中溢灑位置放一個空物件，掛上此腳本。
    ///   2. 設定 columns / rows / zoneSize 定義格子範圍。
    ///   3. 選填 cellPrefab：提供時在 Start 生成可見格子；不提供時邏輯仍正常運作。
    ///   4. 由 WipeZoneHandler 開關擦拭並訂閱 onWipeComplete。
    /// </summary>
    public class WipeZone : MonoBehaviour
    {
        [Header("格子設定")]
        [SerializeField] int columns = 3;
        [SerializeField] int rows = 3;
        [Tooltip("擦拭區域的 X / Z 尺寸（公尺）")]
        [SerializeField] Vector2 zoneSize = new Vector2(0.3f, 0.3f);
        [Tooltip("判定從格子表面向上延伸的高度（公尺），與貼地外觀分開設定")]
        [SerializeField, Min(0.01f)] private float interactionHeight = 0.16f;
        [Tooltip("需清潔的格子比例（1 = 全部，0.8 = 八成）")]
        [SerializeField, Range(0f, 1f)] float requiredRatio = 1f;

        [Header("視覺（選填）")]
        [Tooltip("每格的視覺 Prefab；為 null 時不生成格子視覺（邏輯仍運作）")]
        [SerializeField] GameObject cellPrefab;
        [Tooltip("勾選後格子只保留判定用的 Trigger，不顯示外觀（由 SpillVisual 呈現擦拭效果）")]
        [SerializeField] bool hideCellVisuals = false;

        [Header("擦拭物件")]
        [Tooltip("指定哪個物件才能擦拭此區域。留空則任何手持物件皆可。")]
        [SerializeField] private GameObject requiredWiper;

        [Header("由外向內模式")]
        [Tooltip("開啟後，內圈格子須等外圈全部擦拭完畢才可擦拭")]
        [SerializeField] private bool outsideInMode = false;

        [Header("事件")]
        public UnityEvent onWipeComplete;

        /// <summary>某格被擦掉時觸發，參數為格子索引（row * columns + col）</summary>
        public event Action<int> CellCleaned;
        /// <summary>ResetZone() 後觸發</summary>
        public event Action ZoneReset;

        public int Columns => columns;
        public int Rows => rows;
        public Vector2 ZoneSize => zoneSize;

        /// <summary>相對完成門檻的進度（0~1），達到 requiredRatio 即為 1。</summary>
        public float Progress =>
            cells == null || cells.Length == 0 ? 0f
            : Mathf.Clamp01(cleanedCount / (float)Mathf.CeilToInt(cells.Length * requiredRatio));

        /// <summary>擦拭是否已達到完成條件</summary>
        public bool IsComplete { get; private set; }

        /// <summary>目前是否允許擦拭偵測（格子也只在此為 true 時顯示）</summary>
        public bool IsWipeable { get; private set; }

        [SerializeField]
        private bool[] cells;
        private int cleanedCount;
        [SerializeField]
        private GameObject[] cellObjects;
        private BoxCollider zoneCollider;
        private bool initialized;

        // ── 由外向內狀態 ──────────────────────────────────────
        private int[] cellRingLevel;
        private int[] ringCleanedCount;
        private int[] ringTotalCount;

        private void Start()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;

            int total = columns * rows;
            cells = new bool[total];

            if (outsideInMode)
                InitRingData(total);

            /*zoneCollider = GetComponent<BoxCollider>();
            if (zoneCollider == null)
                zoneCollider = gameObject.AddComponent<BoxCollider>();
            zoneCollider.isTrigger = true;
            zoneCollider.size = new Vector3(zoneSize.x, 0.15f, zoneSize.y);
            zoneCollider.center = new Vector3(0, 0.05f, 0);*/

            GenerateCellVisuals(total);

        }

        private void InitRingData(int total)
        {
            int maxRing = (Mathf.Min(rows, columns) - 1) / 2;
            cellRingLevel    = new int[total];
            ringTotalCount   = new int[maxRing + 1];
            ringCleanedCount = new int[maxRing + 1];

            for (int r = 0; r < rows; r++)
                for (int c = 0; c < columns; c++)
                {
                    int idx  = r * columns + c;
                    int ring = Mathf.Min(r, c, rows - 1 - r, columns - 1 - c);
                    cellRingLevel[idx] = ring;
                    ringTotalCount[ring]++;
                }
        }

        private void GenerateCellVisuals(int total)
        {
            cellObjects = new GameObject[total];
            float cellW = zoneSize.x / columns;
            float cellH = zoneSize.y / rows;

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    int idx = r * columns + c;
                    float x = -zoneSize.x * 0.5f + cellW * (c + 0.5f);
                    float z = -zoneSize.y * 0.5f + cellH * (r + 0.5f);

                    GameObject cellObj = Instantiate(cellPrefab, transform);
                    WipeBox cell = cellObj.GetComponent<WipeBox>();
                    cell.Init(this, requiredWiper.transform, idx);
                    cellObj.name = $"WipeCell_{r}_{c}";
                    cellObj.transform.localPosition = new Vector3(x, 0, z);
                    cellObj.transform.localScale = new Vector3(
                        cellW * 0.92f,
                        cellObj.transform.localScale.y,
                        cellH * 0.92f);

                    // 外觀仍是薄格子；Trigger 往上延伸，手不必碰到實體地板。
                    var cellCollider = cellObj.GetComponent<BoxCollider>();
                    if (cellCollider != null)
                    {
                        float localHeight = interactionHeight / Mathf.Max(0.0001f, Mathf.Abs(cellObj.transform.lossyScale.y));
                        Vector3 size = cellCollider.size;
                        size.y = localHeight;
                        cellCollider.size = size;
                        Vector3 center = cellCollider.center;
                        center.y = localHeight * 0.5f;
                        cellCollider.center = center;
                    }

                    if (hideCellVisuals)
                        foreach (var cellRenderer in cellObj.GetComponentsInChildren<Renderer>(true))
                            cellRenderer.enabled = false;

                    cellObjects[idx] = cellObj;
                }
            }
        }

        public void Clean(WipeBox _wipeBox)
        {
            if (cells[_wipeBox.num]) return;

            if (outsideInMode && cellRingLevel != null)
            {
                int ring = cellRingLevel[_wipeBox.num];
                for (int r = 0; r < ring; r++)
                    if (ringCleanedCount[r] < ringTotalCount[r]) return;
                ringCleanedCount[ring]++;
            }

            cells[_wipeBox.num] = true;
            cleanedCount++;
            _wipeBox.gameObject.SetActive(false);
            CellCleaned?.Invoke(_wipeBox.num);

            if (cleanedCount >= Mathf.CeilToInt(cells.Length * requiredRatio))
            {
                IsComplete = true;
                onWipeComplete?.Invoke();
            }
        }

        /*private void OnTriggerStay(Collider other)
        {
            EnsureInitialized();
            if (!IsWipeable || IsComplete) return;

            var grabbable = other.GetComponent<Grabbable>();
            if (grabbable == null) return;
            if (!grabbable.isActiveAndEnabled) return;
            if (grabbable.SelectingPointsCount == 0) return;
            if (requiredWiper != null && grabbable.gameObject != requiredWiper) return;

            Vector3 localPos = transform.InverseTransformPoint(other.bounds.center);
            float cellW = zoneSize.x / columns;
            float cellH = zoneSize.y / rows;

            int col = Mathf.FloorToInt((localPos.x + zoneSize.x * 0.5f) / cellW);
            int row = Mathf.FloorToInt((localPos.z + zoneSize.y * 0.5f) / cellH);
            col = Mathf.Clamp(col, 0, columns - 1);
            row = Mathf.Clamp(row, 0, rows - 1);
            int idx = row * columns + col;

            if (!cells[idx])
            {
                cells[idx] = true;
                cleanedCount++;

                if (cellObjects != null && cellObjects[idx] != null)
                    cellObjects[idx].SetActive(false);

                if (cleanedCount >= Mathf.CeilToInt(cells.Length * requiredRatio))
                {
                    IsComplete = true;
                    onWipeComplete?.Invoke();
                }
            }
        }*/

        /// <summary>重置擦拭區域資料，並關閉擦拭偵測與格子顯示。</summary>
        public void ResetZone()
        {
            EnsureInitialized();
            IsComplete = false;
            cleanedCount = 0;

            if (cells != null)
                for (int i = 0; i < cells.Length; i++)
                    cells[i] = false;

            if (ringCleanedCount != null)
                for (int i = 0; i < ringCleanedCount.Length; i++)
                    ringCleanedCount[i] = 0;

            SetWipeable(false);
            ZoneReset?.Invoke();
        }

        /// <summary>執行期間動態指定允許擦拭的物件（null = 任何手持物件皆可）。</summary>
        public void SetRequiredWiper(GameObject wiper)
        {
            requiredWiper = wiper;
            if (cellObjects == null) return;
            Transform t = wiper != null ? wiper.transform : null;
            foreach (var obj in cellObjects)
                if (obj != null)
                    obj.GetComponent<WipeBox>()?.SetTarget(t);
        }

        /// <summary>
        /// 開啟或關閉擦拭偵測，同時顯示或隱藏格子視覺。
        /// 進入擦拭步驟時呼叫 SetWipeable(true)，離開時呼叫 SetWipeable(false)。
        /// </summary>
        public void SetWipeable(bool wipeable)
        {
            IsWipeable = wipeable;

            if (cellObjects == null) return;
            for (int i = 0; i < cellObjects.Length; i++)
            {
                if (cellObjects[i] != null)
                    cellObjects[i].SetActive(wipeable && (cells == null || !cells[i]));
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.1f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(new Vector3(0, 0.02f, 0), new Vector3(zoneSize.x, 0.01f, zoneSize.y));

            Gizmos.color = new Color(1f, 0.3f, 0.1f, 0.8f);
            float cellW = zoneSize.x / columns;
            float cellH = zoneSize.y / rows;
            for (int r = 0; r <= rows; r++)
                Gizmos.DrawLine(
                    new Vector3(-zoneSize.x * 0.5f, 0.02f, -zoneSize.y * 0.5f + r * cellH),
                    new Vector3( zoneSize.x * 0.5f, 0.02f, -zoneSize.y * 0.5f + r * cellH));
            for (int c = 0; c <= columns; c++)
                Gizmos.DrawLine(
                    new Vector3(-zoneSize.x * 0.5f + c * cellW, 0.02f, -zoneSize.y * 0.5f),
                    new Vector3(-zoneSize.x * 0.5f + c * cellW, 0.02f,  zoneSize.y * 0.5f));
        }
#endif
    }
}
