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
    ///   4. 繩捲從手上消失（收回桌上原位並隱藏），觸發 onCordonComplete
    ///   放手或手部追蹤中斷時保留已繞過的樁，重新抓起即可接著拉
    ///
    /// 撤除流程：
    ///   繩捲出現在第一根樁（封閉點）上，學員拿起它依反序收回各樁，第一根樁最後收；
    ///   四根都收完觸發 onTeardownComplete，下一步放回桌上原位（PlaceItemsHandler）。收到一半放手，繩捲回到最後收回的那根樁上
    ///   2026-11-11 使用者要求：拉完線手上的繩捲要消失；收完線不再用球代表警戒帶，改成原本的繩捲並放回原處
    ///   2026-11-12 使用者更正：撤除要從樁那邊開始收（不是拿桌上的繩捲）
    ///   2026-11-18 使用者更正：收線一開始拿的就是繩捲，不換成警戒帶末端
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
        [Tooltip("撤除與歸還繩捲時，繩捲掉到地上的回復點（桌上、歸還位置旁）。" +
                 "不能就是歸還位置，否則落地回復後會被放置區自動判定放回")]
        [SerializeField] private Transform reelRecoveryPoint;
        [Tooltip("撤除時繩捲立在樁上：繩捲中心相對樁中心的高度（公尺）。樁頂離樁中心 2.5 cm＋繩捲半高 7.65 cm＋間隙")]
        [SerializeField] private float reelHeightOnPost = 0.104f;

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
        private readonly List<Vector3> completedLine = new();
        private bool isTornDown;
        private bool teardownReelWasHeld;
        // 收完時繩捲還在手上：ISDK 放手會把剛體還原成拿起前的 kinematic（收線時繩捲是固定在樁上的），放手後要恢復重力
        private bool restorePhysicsOnRelease;

        // 繩捲在場景中的原位（桌上），拉完線收回、撤除時重新出現都用這個位置
        private Vector3 reelHomePosition;
        private Quaternion reelHomeRotation;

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

        /// <summary>現在要繞過／收回的樁（步驟引導用）；沒有進行中的拉線或撤除時為 null。</summary>
        public Transform GuidePost
        {
            get
            {
                if (!isThisStep) return null;
                if (isTeardownMode) return teardownIndex >= 0 ? posts[teardownIndex].transform : null;
                return !isComplete && nextTarget < TargetCount ? TargetAt(nextTarget).transform : null;
            }
        }

        private int TargetCount => posts.Length + (closeLoopAtStart ? 1 : 0);
        private CordonPost TargetAt(int i) => posts[i % posts.Length];

        // ─────────────────────────────────────────────────────

        private void Awake()
        {
            if (reel != null)
            {
                reelHomePosition = reel.transform.position;
                reelHomeRotation = reel.transform.rotation;
            }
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
                StowReel();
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
            restorePhysicsOnRelease = false;
            teardownReelWasHeld = false;

            foreach (var post in posts)
                post.SetState(CordonPostState.Inactive);
            ProgressChanged?.Invoke();
        }

        /// <summary>繩捲立在樁上（kinematic，不受重力、不會被地板回復搬走），朝向警戒區中央。</summary>
        private void PlaceReelOnPost(int postIndex)
        {
            Vector3 post = posts[postIndex].transform.position;
            Vector3 center = Vector3.zero;
            foreach (var p in posts) center += p.transform.position;
            center /= posts.Length;
            Vector3 inward = Vector3.ProjectOnPlane(center - post, Vector3.up);
            var body = reel.GetComponent<Rigidbody>();
            if (body != null) body.isKinematic = true;
            MoveReel(post + Vector3.up * reelHeightOnPost,
                     inward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(inward, Vector3.up) : Quaternion.identity);
        }

        private void LateUpdate()
        {
            if (!restorePhysicsOnRelease || reel == null || reel.IsHeld) return;
            restorePhysicsOnRelease = false;
            var holder = reel.GetComponent<RuntimeObjectStateHolder>();
            var body = reel.GetComponent<Rigidbody>();
            // 放進歸還位置時放置區會鎖定並設 kinematic，不能蓋掉
            if (body != null && (holder == null || !holder.InteractionLocked))
                body.isKinematic = false;
        }

        // ── 撤除 API ──────────────────────────────────────────

        /// <summary>拉線封閉後繩捲從手上消失：放開、移回桌上原位並隱藏，撤除時再拿出來。</summary>
        private void StowReel()
        {
            var go = reel.gameObject;
            // 先放開並固定（取消手持），再移位與隱藏；停用互動元件不一定會送出放開事件，手動清掉手持狀態
            RuntimeObjectState.LockInteraction(go);
            reel.SetHeld(false);
            wasHeld = false;
            MoveReel(reelHomePosition, reelHomeRotation);
            go.SetActive(false);
        }

        private void MoveReel(Vector3 position, Quaternion rotation)
        {
            reel.transform.SetPositionAndRotation(position, rotation);
            var body = reel.GetComponent<Rigidbody>();
            if (body == null) return;
            body.position = position;
            body.rotation = rotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        /// <summary>
        /// 啟動撤除模式。
        /// 繩捲立在第一根樁（封閉點）上，學員拿起它依反序收回各樁，第一根樁最後收。
        /// </summary>
        public void StartTeardown()
        {
            completedLine.Clear();
            completedLine.AddRange(fixedPoints);

            var go = reel.gameObject;
            go.SetActive(true);
            reel.SetHeld(false);
            // 掉落回復點設在桌上歸還位置旁（收完後拿著繩捲掉到地上，回到這裡）：
            // 避免落地後撿不到，也避免回復到歸還位置被自動判定放回
            if (reelRecoveryPoint != null)
            {
                MoveReel(reelRecoveryPoint.position, reelRecoveryPoint.rotation);
                RuntimeObjectState.MarkLegalPose(go);
            }
            RuntimeObjectState.UnlockInteraction(go);
            restorePhysicsOnRelease = false;
            teardownReelWasHeld = false;
            PlaceReelOnPost(0);
            teardownReel = reel;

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
            // 繩捲的位置與顯示由步驟快照（上一步）或初始快照（重來）還原，這裡只結束撤除模式
            teardownReel = null;
            teardownReelWasHeld = false;
            restorePhysicsOnRelease = false;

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

            bool held = teardownReel.IsHeld;
            // 收到一半放手：繩捲回到最後收回的那根樁上（還沒收任何一根就是第一根樁）
            if (!held && teardownReelWasHeld)
                PlaceReelOnPost(teardownIndex + 1 < posts.Length ? teardownIndex + 1 : 0);
            teardownReelWasHeld = held;

            RenderTeardown();

            if (!held || isCoolingDown || teardownIndex < 0) return;

            float dist = Vector3.Distance(teardownReel.transform.position, posts[teardownIndex].transform.position);
            if (dist <= triggerRadius)
                StartCoroutine(CollectPost());
        }

        /// <summary>尚未收回的樁（P1 起依序）+ 繩捲。</summary>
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
            // 四根都收完：繩捲仍在手上，下一步丟入雙層袋（2026-11-20 改回 SOP；原本是放回桌上原位）。放手時恢復物理才會落進袋裡
            teardownReel = null;
            teardownReelWasHeld = false;
            restorePhysicsOnRelease = true;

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
