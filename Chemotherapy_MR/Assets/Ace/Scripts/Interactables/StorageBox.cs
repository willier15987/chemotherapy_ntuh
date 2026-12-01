using System.Collections.Generic;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 器材箱的內部空間（2026-11-26 起所有物品一開始都放在地上的器材箱裡）。
    ///
    /// 1. 穿戴物還在箱子裡時不算穿上：箱子在地上，蹲下拿鞋套時腳邊錨點、伸雙手拿手套時兩手都可能已在判定距離內，
    ///    拿出箱子才開始判定穿戴與順序錯誤（WearableItem）。
    /// 2. 箱內物品停穩後固定（2026-11-27 物品改成物理自然堆放）：執行時整堆一直被喚醒，每醒一次就在斜靠處滑一點，
    ///    90 秒累積滑動近 6 cm（提高摩擦與阻尼也止不住，編輯器模擬卻是停穩的）。所以箱內靜止的物品改成 kinematic；
    ///    拿著東西伸進箱子時全部解除，可以被推動、底下被抽走時會掉下來，手離開且停穩後再固定。
    ///    放手的物品一律解除固定：ISDK 放手時會把剛體還原成拿起前的 kinematic，不解除會停在半空中。
    ///    鎖定中的物品（RuntimeObjectStateHolder.InteractionLocked：穿上、吸附、收起）不動。
    /// 3. 箱子可以搬（2026-11-30，SupplyBoxCarry）：箱內物品是箱子的子物件，箱子搬到哪就跟到哪；
    ///    快照、落地回復點記的是「父物件＋本地位置」，所以重新練習、上一步、掉地回復都會放回箱子現在的位置。
    ///    拿出箱子就改回原本的父物件，在箱內停穩固定時再掛回箱子；搬運中箱內物品一律固定。
    ///
    /// 不用 Trigger Collider：倒水、吸附貼合的射線會打到它。
    /// </summary>
    public class StorageBox : MonoBehaviour
    {
        [Tooltip("箱內空間大小（本物件座標，中心在本物件位置），高度含箱口上方一點")]
        [SerializeField] private Vector3 size = new(0.8f, 0.25f, 1f);
        [Tooltip("器材箱根物件（原本就掛在它底下的 Phase3 器材，拿出箱子時改掛到它的上一層）")]
        [SerializeField] private Transform boxRoot;
        [Tooltip("拿著的物品離箱內空間多近就算伸進箱子（公尺）")]
        [SerializeField] private float reachMargin = 0.05f;
        [Tooltip("速度低於這些值持續 settleTime 秒才固定")]
        [SerializeField] private float restSpeed = 0.02f;
        [SerializeField] private float restAngularSpeed = 0.5f;
        [SerializeField] private float settleTime = 0.5f;

        private static readonly List<StorageBox> s_boxes = new();

        private readonly List<Rigidbody> _contents = new();
        private readonly Dictionary<Rigidbody, Transform> _homeParent = new();
        private readonly Dictionary<Rigidbody, float> _restTime = new();
        // 箱子固定的物品與固定時在箱子座標下的位置；只解除這些。被別的程式搬走（固定中只有別人能動它，
        // 例如撤除時繩捲被搬到樁上、快照還原）就算對方接手，不再管，否則會把立在樁上的繩捲放掉
        private readonly Dictionary<Rigidbody, Vector3> _frozen = new();
        // 固定中被拿起的：放手時 ISDK 會還原成 kinematic，要解除
        private readonly HashSet<Rigidbody> _grabbedWhileFrozen = new();
        private SupplyBoxCarry _carry;

        public Vector3 Size
        {
            get => size;
            set => size = value;
        }

        public Transform BoxRoot
        {
            get => boxRoot;
            set => boxRoot = value;
        }

        public static bool AnyContains(Vector3 worldPoint)
        {
            foreach (var box in s_boxes)
                if (box.Contains(worldPoint)) return true;
            return false;
        }

        public bool Contains(Vector3 worldPoint) => Contains(worldPoint, 0f);

        private bool Contains(Vector3 worldPoint, float margin)
        {
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            // 本物件縮放是 1（安裝工具設定），margin 直接當公尺
            return Mathf.Abs(local.x) <= size.x * 0.5f + margin && Mathf.Abs(local.y) <= size.y * 0.5f + margin &&
                   Mathf.Abs(local.z) <= size.z * 0.5f + margin;
        }

        private void OnEnable() => s_boxes.Add(this);
        private void OnDisable() => s_boxes.Remove(this);

        /// <summary>
        /// 開場在箱子裡的可抓物品就是內容物（之後拿出去、再放回來的也算），掛到本物件底下。
        /// 在 Awake 做：TutorialManager.Start 記初始快照、Grabbable.Start 記縮放時，父物件必須已經是本物件。
        /// </summary>
        private void Awake()
        {
            if (boxRoot == null) boxRoot = transform.parent;
            _carry = boxRoot.GetComponent<SupplyBoxCarry>();
            // 箱子的把手（kinematic）不算；Phase3 器材原本就掛在箱子物件底下，拿出去時改掛到箱子的上一層
            foreach (var body in FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude))
            {
                if (body.isKinematic || body.GetComponent<Oculus.Interaction.Grabbable>() == null ||
                    !Contains(body.worldCenterOfMass)) continue;
                _contents.Add(body);
                var home = body.transform.parent == boxRoot ? boxRoot.parent : body.transform.parent;
                _homeParent[body] = home;
                // 換父物件時 localScale 要不變（見類別說明第 3 點），父物件縮放不同時拿出箱子會變大或變小
                if (!SameScale(home, transform))
                    Debug.LogError($"[StorageBox] {body.name} 原本的父物件 {(home == null ? "（場景根）" : home.name)} 世界縮放不是 1，" +
                                   "拿出箱子時 ISDK 會把它縮放錯", body);
                body.transform.SetParent(transform, true);
            }
        }

        private static bool SameScale(Transform a, Transform b)
        {
            Vector3 sa = a == null ? Vector3.one : a.lossyScale, sb = b.lossyScale;
            return (sa - sb).sqrMagnitude < 1e-6f;
        }

        private bool Carried => _carry != null && _carry.IsCarried;

        private void FixedUpdate()
        {
            bool carried = Carried;
            bool reachingIn = false;
            if (!carried)
                foreach (var body in _contents)
                    if (body != null && body.gameObject.activeInHierarchy && GuideUtil.IsHeld(body.gameObject) &&
                        Contains(body.worldCenterOfMass, reachMargin))
                        reachingIn = true;

            foreach (var body in _contents)
            {
                if (body == null || !body.gameObject.activeInHierarchy) continue;
                _restTime.TryGetValue(body, out float rest);
                _restTime[body] = 0f;
                if (GuideUtil.IsHeld(body.gameObject))
                {
                    if (_frozen.Remove(body)) _grabbedWhileFrozen.Add(body);
                    if (body.transform.parent == transform) body.transform.SetParent(_homeParent[body], true);
                    continue;
                }
                bool locked = IsLocked(body);
                if (_grabbedWhileFrozen.Remove(body) && !locked)
                {
                    Unfreeze(body);
                    continue;
                }
                bool inside = Contains(body.worldCenterOfMass);
                // 鎖定、被別的程式改回受重力（步驟開始解鎖、快照還原）或搬走：交給它們，不再當成箱子固定的
                if (locked || !body.isKinematic ||
                    (_frozen.TryGetValue(body, out var frozenAt) &&
                     (transform.InverseTransformPoint(body.transform.position) - frozenAt).sqrMagnitude > 1e-6f))
                    _frozen.Remove(body);
                if (locked) continue;
                if (_frozen.ContainsKey(body))
                {
                    if (!carried && (reachingIn || !inside))
                    {
                        _frozen.Remove(body);
                        Unfreeze(body);
                    }
                    continue;
                }
                if (!inside)
                {
                    // 在箱外（地上、拿出去放著）：回到原本的父物件，不跟著箱子走
                    if (body.transform.parent == transform) body.transform.SetParent(_homeParent[body], true);
                    continue;
                }
                // 箱內、沒鎖定、沒拿著卻是 kinematic：快照還原成固定時的狀態，當成箱子固定的。
                // 搬運中：箱內物品不等停穩，直接固定在箱子上一起走
                if (body.isKinematic || carried)
                {
                    Freeze(body);
                    continue;
                }
                if (reachingIn) continue;
                bool resting = body.linearVelocity.sqrMagnitude < restSpeed * restSpeed &&
                               body.angularVelocity.sqrMagnitude < restAngularSpeed * restAngularSpeed;
                _restTime[body] = resting ? rest + Time.fixedDeltaTime : 0f;
                if (_restTime[body] >= settleTime) Freeze(body);
            }
        }

        private void Freeze(Rigidbody body)
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
            if (body.transform.parent != transform) body.transform.SetParent(transform, true);
            _frozen[body] = transform.InverseTransformPoint(body.transform.position);
        }

        private static void Unfreeze(Rigidbody body)
        {
            body.isKinematic = false;
            body.WakeUp();
        }

        private static bool IsLocked(Rigidbody body)
        {
            var holder = body.GetComponent<RuntimeObjectStateHolder>();
            return holder != null && holder.InteractionLocked;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.6f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
#endif
    }
}
