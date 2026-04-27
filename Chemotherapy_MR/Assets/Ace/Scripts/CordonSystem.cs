using System.Collections;
using System.Collections.Generic;
using Unity.Android.Gradle;
using UnityEngine;
using UnityEngine.Events;

namespace Ace.Tutorial
{
    /// <summary>
    /// 警戒線系統管理器。
    /// 掛在場景中的 CordonSystem GameObject 上。
    ///
    /// 運作流程：
    ///   1. 學員抓起繩捲（CordonReel.IsHeld = true）→ 系統初始化，LineRenderer 起點設為繩捲位置
    ///   2. 每幀更新 LineRenderer 最後一個 position = 繩捲目前位置（視覺上線跟著手走）
    ///   3. 繩捲靠近下一根樁（距離 ≤ triggerRadius）→ 插入樁的位置，繩捲退為新的末端
    ///   4. 重複步驟 2~3 直到所有樁完成
    ///   5. 最後一根樁完成後，LineRenderer 末端連回第一根樁形成封閉圈
    ///   6. 觸發 onCordonComplete 事件通知 Phase1
    ///
    /// LineRenderer positions 範例（4 根樁）：
    ///   初始：[reelPos]
    ///   碰 Post1：[post1Pos, reelPos]
    ///   碰 Post2：[post1Pos, post2Pos, reelPos]
    ///   碰 Post3：[post1Pos, post2Pos, post3Pos, reelPos]
    ///   碰 Post4：[post1Pos, post2Pos, post3Pos, post4Pos, post1Pos] ← 封閉
    /// </summary>
    public class CordonSystem : MonoBehaviour
    {
        [Header("場景物件")]
        [SerializeField] private CordonReel reel;
        [Tooltip("依觸碰順序排列（第一個元素 = 第一個要觸碰的樁）")]
        [SerializeField] private CordonPost[] posts;
        [SerializeField] private LineRenderer lineRenderer;

        [Header("觸發設定")]
        [Tooltip("繩捲與樁的距離閾值（公尺），小於此值視為觸碰")]
        [SerializeField] private float triggerRadius = 0.25f;
        [Tooltip("觸碰樁後的冷卻時間（秒），防止同一根樁重複觸發或誤觸下一根")]
        [SerializeField] private float postCooldown = 0.5f;

        [Header("事件")]
        /// <summary>所有樁觸碰完成、警戒線封閉後觸發，Phase1 監聽此事件以推進步驟</summary>
        public UnityEvent onCordonComplete;

        // ── 內部狀態 ──────────────────────────────────────────
        private List<Vector3> linePositions = new List<Vector3>();
        private int nextPostIndex = 0;
        private bool isComplete = false;
        private bool isCoolingDown = false;
        private bool wasHeld = false;

        // ─────────────────────────────────────────────────────

        /// <summary>
        /// Unity 生命週期：初始化時隱藏 LineRenderer，所有樁設為 Inactive。
        /// </summary>
        private void Awake()
        {
            
        }

        public void Init()
        {
            lineRenderer.positionCount = 0;
            foreach (var post in posts)
            {
                post.gameObject.SetActive(false);
                post.SetState(CordonPostState.Inactive);
            }
                
        }

        public void StartLine()
        {
            foreach (var post in posts)
            {
                post.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// Unity 生命週期：每幀偵測繩捲抓取狀態，更新 LineRenderer 末端與樁觸發。
        /// </summary>
        private void Update()
        {
            bool isHeld = reel.IsHeld;

            // 偵測「剛抓起」的瞬間
            if (isHeld && !wasHeld)
                OnReelPickedUp();

            // 偵測「剛放開」的瞬間
            if (!isHeld && wasHeld)
                OnReelDropped();

            wasHeld = isHeld;

            // 未抓取或已完成則跳過後續邏輯
            if (!isHeld || isComplete) return;

            // 每幀將 LineRenderer 最後一個 position 更新為繩捲目前位置
            linePositions[linePositions.Count - 1] = reel.transform.position;

            // 偵測繩捲是否靠近下一根目標樁
            if (!isCoolingDown && nextPostIndex < posts.Length)
            {
                float dist = Vector3.Distance(reel.transform.position, posts[nextPostIndex].transform.position);
                if (dist <= triggerRadius)
                    StartCoroutine(ActivateNextPost());
            }

            ApplyToLineRenderer();
        }

        /// <summary>
        /// 學員抓起繩捲時呼叫。
        /// 重置所有狀態並初始化 LineRenderer，起點設為繩捲位置。
        /// 同時將第一根樁設為 NextTarget（發光提示）。
        /// </summary>
        private void OnReelPickedUp()
        {
            if (isComplete)
                return;
            linePositions.Clear();
            linePositions.Add(reel.transform.position); // 初始只有一個 point = 繩捲位置

            nextPostIndex = 0;
            isComplete = false;
            isCoolingDown = false;

            // 提示第一根目標樁
            if (posts.Length > 0)
                posts[0].SetState(CordonPostState.NextTarget);

            ApplyToLineRenderer();
        }

        /// <summary>
        /// 學員放開繩捲時呼叫。
        /// 清除 LineRenderer 並重置所有樁視覺狀態，等待學員重新抓取。
        /// </summary>
        private void OnReelDropped()
        {
            StopAllCoroutines();
            if (!isComplete)
            {
                lineRenderer.positionCount = 0;
                linePositions.Clear();
                nextPostIndex = 0;
            }
                

            foreach (var post in posts)
                post.SetState(CordonPostState.Inactive);

            
            isCoolingDown = false;
        }

        /// <summary>
        /// 觸發下一根樁的 Coroutine。
        /// 將目前末端（繩捲位置）替換為樁的固定位置，再重新加入繩捲位置作為新末端。
        /// 若是最後一根樁則封閉警戒圈並觸發完成事件。
        /// 觸發後進入 postCooldown 秒的冷卻，防止誤觸。
        /// </summary>
        private IEnumerator ActivateNextPost()
        {
            isCoolingDown = true;

            CordonPost post = posts[nextPostIndex];

            // 把目前末端（繩捲位置）換成樁的固定位置
            linePositions[linePositions.Count - 1] = post.transform.position;
            post.SetState(CordonPostState.Activated);
            nextPostIndex++;

            if (nextPostIndex >= posts.Length)
            {
                // 所有樁完成：加入第一根樁的位置形成封閉圈
                linePositions.Add(linePositions[0]);
                isComplete = true;                
                ApplyToLineRenderer();
                Complete();
                onCordonComplete?.Invoke();
            }
            else
            {
                // 還有下一根樁：繩捲位置再次加回作為新末端
                linePositions.Add(reel.transform.position);
                posts[nextPostIndex].SetState(CordonPostState.NextTarget);
            }

            yield return new WaitForSeconds(postCooldown);
            isCoolingDown = false;
        }

        /// <summary>
        /// 將 linePositions 列表的內容同步寫入 LineRenderer。
        /// 每次 positions 數量或內容改變時呼叫。
        /// </summary>
        private void ApplyToLineRenderer()
        {
            lineRenderer.positionCount = linePositions.Count;
            lineRenderer.SetPositions(linePositions.ToArray());
        }

        /// <summary>
        /// 重置整個警戒線系統回初始狀態。
        /// 供 Phase1 在練習重試（Retry）時呼叫。
        /// </summary>
        public void ResetCordon()
        {
            StopAllCoroutines();
            lineRenderer.positionCount = 0;
            linePositions.Clear();
            nextPostIndex = 0;
            isComplete = false;
            isCoolingDown = false;
            wasHeld = false;

            foreach (var post in posts)
                post.SetState(CordonPostState.Inactive);
        }

        void Complete()
        {
            lineRenderer.positionCount = 4;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor 輔助：在 Scene View 中畫出每根樁的觸發半徑（黃色圓球）。
        /// 方便在 Inspector 調整 triggerRadius 時即時預覽範圍。
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            if (posts == null) return;
            Gizmos.color = Color.yellow;
            foreach (var post in posts)
            {
                if (post != null)
                    Gizmos.DrawWireSphere(post.transform.position, triggerRadius);
            }
        }
#endif
    }
}
