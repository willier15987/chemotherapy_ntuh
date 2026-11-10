using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Ace.Tutorial
{
    /// <summary>
    /// 警戒線系統管理器。
    /// 掛在場景中的 CordonSystem GameObject 上。
    ///
    /// 設立流程：
    ///   1. 學員抓起繩捲（CordonReel.IsHeld = true），線尾跟著繩捲走
    ///   2. 繩捲靠近目前目標樁（距離 ≤ triggerRadius）→ 該樁固定進線段，下一根樁發光
    ///   3. 依序繞過所有樁；closeLoopAtStart 時最後要回到第一根樁才算封閉
    ///   4. 觸發 onCordonComplete
    ///   放手或手部追蹤中斷時保留已繞過的樁，重新抓起即可接著拉
    ///
    /// 撤除流程：
    ///   收線器出現在第一根樁（封閉點），握著繩尾依反序收回各樁，第一根樁最後收；
    ///   全部收完觸發 onTeardownComplete
    ///
    /// LineRenderer positions 範例（4 根樁、closeLoopAtStart）：
    ///   拿起：[reel]
    ///   繞過 P1、P2：[P1, P2, reel]
    ///   回到 P1 封閉：[P1, P2, P3, P4, P1]
    /// </summary>
    public class CordonSystem : MonoBehaviour
    {
        [Header("場景物件")]
        [SerializeField] private CordonReel reel;
        [Tooltip("依觸碰順序排列，每根樁只放一次（第一個元素 = 第一個要觸碰的樁）")]
        [SerializeField] private CordonPost[] posts;
        [SerializeField] private LineRenderer lineRenderer;

        [Header("觸發設定")]
        [Tooltip("繩捲與樁的距離閾值（公尺），小於此值視為觸碰")]
        [SerializeField] private float triggerRadius = 0.25f;
        [Tooltip("觸碰樁後的冷卻時間（秒），防止同一根樁重複觸發或誤觸下一根")]
        [SerializeField] private float postCooldown = 0.5f;
        [Tooltip("勾選：繞完所有樁後需把繩捲帶回第一根樁才算封閉；不勾：最後一根樁完成時自動封閉")]
        [SerializeField] private bool closeLoopAtStart = true;

        [Header("撤除模式")]
        [Tooltip("撤除步驟時在第一根樁（封閉點）位置生成的可抓取收線器 Prefab")]
        [SerializeField] private GameObject teardownReelPrefab;
        [Tooltip("預先放置在場景中的警告帶球（初始 Inactive），撤除完成後移動至收線器位置並啟用）")]
        [SerializeField] private GameObject tapeBall;

        [Header("事件")]
        /// <summary>所有樁觸碰完成、警戒線封閉後觸發</summary>
        public UnityEvent onCordonComplete;
        /// <summary>撤除完成後觸發</summary>
        public UnityEvent onTeardownComplete;

        /// <summary>設立或撤除進度改變時觸發，供 CordonHandler 更新面板進度</summary>
        public event Action ProgressChanged;

        // ── 設立狀態 ──────────────────────────────────────────
        private readonly List<Vector3> fixedPoints = new();
        private int nextTarget;
        private bool isComplete;
        private bool isCoolingDown;
        private bool wasHeld;
        private bool isThisStep;

        // ── 撤除狀態 ──────────────────────────────────────────
        private bool isTeardownMode;
        private int teardownIndex = -1;
        private CordonReel teardownReel;
        private GameObject teardownReelInstance;
        private readonly List<Vector3> completedLine = new();
        private Transform tapeBallParent;
        private bool isTornDown;

        /// <summary>設立警戒線用的繩捲，供 CordonHandler 加入快照追蹤。</summary>
        public CordonReel Reel => reel;
        public int PostCount => posts.Length;
        /// <summary>設立中已繞過的樁數（不含回到起點的封閉動作）</summary>
        public int ActivatedPostCount => Mathf.Min(nextTarget, posts.Length);
        /// <summary>所有樁已繞過，等待回到第一根樁封閉</summary>
        public bool AwaitingClose => closeLoopAtStart && !isComplete && nextTarget == posts.Length;
        /// <summary>撤除中已收回的樁數</summary>
        public int CollectedPostCount => isTeardownMode || teardownIndex >= 0 ? posts.Length - 1 - teardownIndex : 0;
        /// <summary>警戒線已封閉且尚未撤除完成；進出限制由 CordonBoundaryMonitor 依 PPE 進度決定。</summary>
        public bool IsEnclosing => isComplete && !isTornDown;
        public Vector3 PostPosition(int index) => posts[index].transform.position;

        private int TargetCount => posts.Length + (closeLoopAtStart ? 1 : 0);
        private CordonPost TargetAt(int i) => posts[i % posts.Length];

        // ─────────────────────────────────────────────────────

        private void Awake()
        {
            if (tapeBall != null)
                tapeBallParent = tapeBall.transform.parent;
        }

        /// <summary>重置為尚未拉線的狀態並隱藏所有樁（進入拉線步驟、上一步、重來時呼叫）。</summary>
        public void Init()
        {
            ResetCordon();
            isThisStep = false;
            foreach (var post in posts)
                post.gameObject.SetActive(false);
        }

        public void StartLine()
        {
            foreach (var post in posts)
                post.gameObject.SetActive(true);
            if (!isComplete && nextTarget < TargetCount)
                TargetAt(nextTarget).SetState(CordonPostState.NextTarget);
            isThisStep = true;
        }

        private void Update()
        {
            if (!isThisStep)
                return;

            if (isTeardownMode)
            {
                UpdateTeardown();
                return;
            }

            bool isHeld = reel.IsHeld;
            if (isHeld && !wasHeld) OnReelPickedUp();
            if (!isHeld && wasHeld) OnReelDropped();
            wasHeld = isHeld;

            if (!isHeld || isComplete) return;

            if (!isCoolingDown && nextTarget < TargetCount)
            {
                float dist = Vector3.Distance(reel.transform.position, TargetAt(nextTarget).transform.position);
                if (dist <= triggerRadius)
                    StartCoroutine(ActivateNextTarget());
            }

            if (!isComplete)
                RenderLine(reel.transform);
        }

        private void OnReelPickedUp()
        {
            if (isComplete) return;
            // 接續先前進度：已繞過的樁保留，只把繩捲接回線尾
            if (nextTarget < TargetCount)
                TargetAt(nextTarget).SetState(CordonPostState.NextTarget);
            RenderLine(reel.transform);
        }

        /// <summary>放手或手部追蹤中斷：保留已繞過的樁，只收起跟著手的那段線。</summary>
        private void OnReelDropped()
        {
            StopAllCoroutines();
            isCoolingDown = false;
            if (!isComplete)
                RenderLine(null);
        }

        private IEnumerator ActivateNextTarget()
        {
            isCoolingDown = true;

            CordonPost post = TargetAt(nextTarget);
            fixedPoints.Add(post.transform.position);
            post.SetState(CordonPostState.Activated);
            nextTarget++;

            if (nextTarget >= TargetCount)
            {
                if (!closeLoopAtStart)
                    fixedPoints.Add(fixedPoints[0]);
                isComplete = true;
                isThisStep = false;
                isCoolingDown = false;
                RenderLine(null);
                ProgressChanged?.Invoke();
                onCordonComplete?.Invoke();
                yield break;
            }

            TargetAt(nextTarget).SetState(CordonPostState.NextTarget);
            ProgressChanged?.Invoke();

            yield return new WaitForSeconds(postCooldown);
            isCoolingDown = false;
        }

        /// <summary>固定點 + 跟隨物（繩捲）寫入 LineRenderer。逐點設定，不每幀配置陣列。</summary>
        private void RenderLine(Transform follow)
        {
            int count = fixedPoints.Count + (follow != null ? 1 : 0);
            lineRenderer.positionCount = count;
            for (int i = 0; i < fixedPoints.Count; i++)
                lineRenderer.SetPosition(i, fixedPoints[i]);
            if (follow != null)
                lineRenderer.SetPosition(count - 1, follow.position);
        }

        /// <summary>
        /// 重置整個警戒線系統回初始狀態。
        /// 由 Init() 呼叫（進入拉線步驟、上一步、重來）。
        /// </summary>
        public void ResetCordon()
        {
            StopAllCoroutines();
            fixedPoints.Clear();
            lineRenderer.positionCount = 0;
            nextTarget = 0;
            isComplete = false;
            isTornDown = false;
            isCoolingDown = false;
            wasHeld = false;

            foreach (var post in posts)
                post.SetState(CordonPostState.Inactive);
            ProgressChanged?.Invoke();
        }

        // ── 撤除 API ──────────────────────────────────────────

        /// <summary>
        /// 啟動撤除模式。
        /// 在第一根樁（封閉點）生成收線器，學員握著繩尾依反序收回各樁，第一根樁最後收。
        /// </summary>
        public void StartTeardown()
        {
            completedLine.Clear();
            completedLine.AddRange(fixedPoints);

            teardownReelInstance = Instantiate(teardownReelPrefab, posts[0].transform.position, Quaternion.identity);
            teardownReel = teardownReelInstance.GetComponent<CordonReel>();
            // 回復點沿用桌上繩捲的合法位置，避免收線器落地後無法撿取。
            var home = reel.GetComponent<RuntimeObjectStateHolder>();
            if (home != null && home.HasLegalPose)
            {
                Vector3 spawnPosition = teardownReelInstance.transform.position;
                var state = home.LastLegalState;
                teardownReelInstance.transform.position = state.parent != null
                    ? state.parent.TransformPoint(state.localPosition) : state.localPosition;
                RuntimeObjectState.MarkLegalPose(teardownReelInstance);
                teardownReelInstance.transform.position = spawnPosition;
            }

            teardownIndex = posts.Length - 1;
            posts[teardownIndex].SetState(CordonPostState.NextTarget);

            isTeardownMode = true;
            isThisStep = true;
            isCoolingDown = false;
            RenderTeardown();
            ProgressChanged?.Invoke();
        }

        /// <summary>重置撤除狀態，恢復封閉警戒線供重試。</summary>
        public void ResetTeardown()
        {
            StopAllCoroutines();
            isTeardownMode = false;
            isTornDown = false;
            teardownIndex = -1;
            isCoolingDown = false;
            isThisStep = false;

            if (teardownReelInstance != null)
            {
                // 撤除完成後警告帶球掛在收線器底下，銷毀前先移回原父物件，避免一起被銷毀
                if (tapeBall != null && tapeBall.transform.IsChildOf(teardownReelInstance.transform))
                    tapeBall.transform.SetParent(tapeBallParent, true);

                Destroy(teardownReelInstance);
                teardownReelInstance = null;
                teardownReel = null;
            }

            if (tapeBall != null)
                tapeBall.SetActive(false);

            // completedLine 為空代表尚未進行過撤除（例如場景啟動時），不動警戒線與樁
            if (completedLine.Count == 0) return;

            fixedPoints.Clear();
            fixedPoints.AddRange(completedLine);
            isComplete = true;
            nextTarget = TargetCount;
            RenderLine(null);

            foreach (var post in posts)
                if (post != null)
                {
                    post.gameObject.SetActive(true);
                    post.SetState(CordonPostState.Activated);
                }
        }

        private void UpdateTeardown()
        {
            if (teardownReel == null) return;

            RenderTeardown();

            if (!teardownReel.IsHeld || isCoolingDown || teardownIndex < 0) return;

            float dist = Vector3.Distance(teardownReel.transform.position, posts[teardownIndex].transform.position);
            if (dist <= triggerRadius)
                StartCoroutine(CollectPost());
        }

        /// <summary>尚未收回的樁（P1 起依序）+ 收線器。</summary>
        private void RenderTeardown()
        {
            int count = teardownIndex + 1 + (teardownReel != null ? 1 : 0);
            lineRenderer.positionCount = count;
            for (int i = 0; i <= teardownIndex; i++)
                lineRenderer.SetPosition(i, posts[i].transform.position);
            if (teardownReel != null)
                lineRenderer.SetPosition(count - 1, teardownReel.transform.position);
        }

        private IEnumerator CollectPost()
        {
            isCoolingDown = true;

            posts[teardownIndex].SetState(CordonPostState.Inactive);
            posts[teardownIndex].gameObject.SetActive(false);
            teardownIndex--;
            ProgressChanged?.Invoke();

            if (teardownIndex < 0)
            {
                CompleteTeardown();
                yield break;
            }

            posts[teardownIndex].SetState(CordonPostState.NextTarget);
            yield return new WaitForSeconds(postCooldown);
            isCoolingDown = false;
        }

        private void CompleteTeardown()
        {
            isTeardownMode = false;
            isTornDown = true;
            isThisStep = false;
            isCoolingDown = false;
            lineRenderer.positionCount = 0;
            fixedPoints.Clear();

            if (teardownReelInstance != null)
            {
                // 隱藏繩捲外觀，手部仍持有同一個 GameObject
                var mr = teardownReelInstance.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = false;

                if (tapeBall != null)
                {
                    tapeBall.transform.SetParent(teardownReelInstance.transform, false);
                    tapeBall.transform.localPosition = Vector3.zero;
                    tapeBall.transform.localRotation = Quaternion.identity;
                    tapeBall.transform.localScale = new Vector3(1, 2, 1);
                    tapeBall.SetActive(true);
                }
            }

            onTeardownComplete?.Invoke();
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
