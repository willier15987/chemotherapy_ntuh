using UnityEngine;
using UnityEngine.Events;
using Oculus.Interaction;

namespace Ace.Tutorial
{
    /// <summary>
    /// 傾斜倒水偵測。掛在水瓶/漂白錠罐上。
    /// - 傾斜超過閾值時：粒子播放（視覺回饋）
    /// - 傾斜 + 瓶口往下的射線打到指定 Collider 時：觸發 OnPourStart
    /// - 未設定 target 時：傾斜即觸發（向下相容）
    /// </summary>
    public class PourableBottle : MonoBehaviour
    {
        [SerializeField] private float pourAngleThreshold = 70f;
        [SerializeField] private ParticleSystem pourParticles;

        [Header("射線對準偵測")]
        [Tooltip("瓶口位置（射線起點）。未指定時以物件中心代替。")]
        [SerializeField] private Transform pourTip;
        [Tooltip("射線最大距離（公尺）。超過此距離視為沒有倒到目標。")]
        [SerializeField] private float maxPourDistance = 0.5f;

        public UnityEvent OnPourStart;
        public UnityEvent OnPourStop;

        private Grabbable _grabbable;
        private bool _isTilted;
        private bool _isPouring;
        private Collider _requiredTarget;
        private readonly RaycastHit[] _hits = new RaycastHit[8];

        /// <summary>
        /// 設定這次倒水的目標 Collider。射線必須打到此物件才觸發 OnPourStart。
        /// 傳入 null 則停用射線偵測（傾斜即觸發）。
        /// </summary>
        public void SetTarget(Collider target) => _requiredTarget = target;

        public void ClearRuntimeState()
        {
            _requiredTarget = null;
            SetTilted(false);
            SetPouring(false);
        }

        private void Awake()
        {
            _grabbable = GetComponent<Grabbable>();
        }

        private void Update()
        {
            if (_grabbable == null || _grabbable.SelectingPointsCount == 0)
            {
                SetTilted(false);
                SetPouring(false);
                return;
            }

            float angle = Vector3.Angle(transform.up, Vector3.up);
            bool tilted = angle > pourAngleThreshold;
            SetTilted(tilted);
            SetPouring(tilted && CheckRaycastTarget());
        }

        /// <summary>
        /// 從瓶口往正下方（水流方向）打射線，只要途中命中指定目標即算倒準。
        /// 用 RaycastAll 而非只看第一個命中，避免被手、容器邊緣等擋住而漏判。
        /// </summary>
        private bool CheckRaycastTarget()
        {
            if (_requiredTarget == null) return true;

            Vector3 origin = pourTip != null ? pourTip.position : transform.position;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, maxPourDistance,
                                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (_hits[i].collider == _requiredTarget)
                    return true;

            return false;
        }

        private void SetTilted(bool tilted)
        {
            if (tilted == _isTilted) return;
            _isTilted = tilted;

            if (pourParticles == null) return;
            if (tilted) pourParticles.Play();
            else pourParticles.Stop();
        }

        private void SetPouring(bool pouring)
        {
            if (pouring == _isPouring) return;
            _isPouring = pouring;

            if (pouring) OnPourStart?.Invoke();
            else OnPourStop?.Invoke();
        }

        private void OnDisable()
        {
            SetTilted(false);
            SetPouring(false);
        }
    }
}
