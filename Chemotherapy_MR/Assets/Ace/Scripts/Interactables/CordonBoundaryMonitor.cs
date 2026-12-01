using TMPro;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 警戒線封閉後，完成 PPE 穿戴前須留在線外；穿戴完成可進入，
    /// 首次進入後直到脫除鞋套完成前須留在線內；鞋套脫除後必須離開，直到警戒線撤除前不可再待在線內
    /// （2026-11-11 使用者要求，SOP「脫除鞋套後方可跨出污染區」）。
    /// 頭部越界超過容錯距離與持續時間時，顯示警告並重複播放警示音。
    ///
    /// 直接輪詢 CordonSystem 與教案進度，不依賴步驟事件，上一步、重來、Debug 跳步都會自動正確。
    /// </summary>
    public class CordonBoundaryMonitor : MonoBehaviour
    {
        [Header("參照")]
        [SerializeField] private CordonSystem cordon;
        [Tooltip("CenterEyeAnchor")]
        [SerializeField] private Transform head;

        [Tooltip("完成這一步後才可進入警戒區（Phase2 依序穿戴 PPE）")]
        [SerializeField] private StepController entryStep;
        [Tooltip("完成這一步（Phase5 依序脫除 PPE，鞋套最後脫）之後必須離開警戒區，撤除警戒線前不可再留在線內。" +
                 "留空 = 撤除警戒線前都不可離開")]
        [SerializeField] private StepController releaseStep;

        [Header("判定")]
        [Tooltip("頭部越過警戒線多少公尺才警告；進入或離開皆保留前傾與追蹤容錯")]
        [SerializeField] private float margin = 0.3f;
        [Tooltip("連續在線外多久（秒）才開始警告，避免追蹤抖動造成閃爍")]
        [SerializeField] private float exitDelay = 0.5f;
        [Tooltip("脫除步驟按下一步後，給學員跨出警戒線的時間（秒）；之後還在線內才警告")]
        [SerializeField] private float exitGrace = 3f;

        [Header("警告面板")]
        [SerializeField] private GameObject warningPanel;
        [SerializeField] private TMP_Text warningText;
        [SerializeField] private float panelDistance = 0.6f;
        [SerializeField] private float followSpeed = 8f;
        [SerializeField, TextArea(2, 4)] private string warningMessage =
            "您已離開警戒區！\n脫除鞋套前不可離開，請立即回到警戒線內。";
        [SerializeField, TextArea(2, 4)] private string entryWarningMessage =
            "PPE 尚未依序穿戴完成，請勿進入溢灑區！\n請先退回警戒線外，完成全部穿戴步驟後再進入。";
        [SerializeField, TextArea(2, 4)] private string exitRequiredMessage =
            "鞋套已脫除，不可再留在警戒區內！\n請立即跨出警戒線。";

        [Header("警示音")]
        [Tooltip("留空時使用程式產生的雙音嗶聲")]
        [SerializeField] private AudioClip warningClip;
        [Tooltip("在線外時每隔幾秒重播一次")]
        [SerializeField] private float repeatInterval = 2f;
        [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

        public bool IsWarning { get; private set; }

        private bool MonitoringActive => cordon != null && cordon.IsEnclosing &&
            TutorialManager.Instance != null && !TutorialManager.Instance.IsAwaitingStart &&
            !TutorialManager.Instance.IsCompleted;

        /// <summary>警戒線已封閉，但 PPE 穿戴尚未完成，須留在線外。</summary>
        public bool IsEntryRestricted => MonitoringActive && entryStep != null &&
            !TutorialManager.Instance.HasPassed(entryStep);

        /// <summary>目前是否必須留在警戒線內</summary>
        public bool IsConfined => MonitoringActive && !IsEntryRestricted && _hasEntered && !ReleasePassed;

        /// <summary>鞋套已脫除、警戒線尚未撤除：必須留在線外</summary>
        public bool IsExitRequired => MonitoringActive && ReleasePassed;

        private bool ReleasePassed => releaseStep != null && TutorialManager.Instance.HasPassed(releaseStep);

        // 規則：0 無限制、1 未穿完須在線外、2 須留在線內、3 鞋套已脫須在線外
        private const int RuleNone = 0, RuleStayOutBeforePpe = 1, RuleStayIn = 2, RuleStayOutAfterDoffing = 3;

        private AudioSource _audio;
        private float _outsideTime;
        private float _nextBeepTime;
        private int _shownDecimeters = -1;
        private Vector3[] _corners;
        private bool _hasEntered;
        private int _lastRule;
        private float _ruleSince;

        private void Awake()
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f; // 不論面向哪裡都聽得到
            if (warningClip == null) warningClip = CreateBeep();
            if (warningPanel != null) warningPanel.SetActive(false);
        }

        private void OnDisable()
        {
            _hasEntered = false;
            _outsideTime = 0f;
            _lastRule = 0;
            SetWarning(false);
        }

        private void Update()
        {
            if (!MonitoringActive || IsEntryRestricted) _hasEntered = false;

            bool inside = false;
            float distance = head != null ? DistanceToBoundary(head.position, out inside) : 0f;
            // 穿戴完成後先允許從線外走入，不把「還沒進入」當成「已離開」。
            // 脫除鞋套後保留歷史，回退步驟時可恢復不得離開的限制。
            if (MonitoringActive && !IsEntryRestricted && inside && distance > margin) _hasEntered = true;

            int rule = IsEntryRestricted ? RuleStayOutBeforePpe
                     : IsConfined ? RuleStayIn
                     : IsExitRequired ? RuleStayOutAfterDoffing
                     : RuleNone;
            if (rule != _lastRule)
            {
                _lastRule = rule;
                _ruleSince = Time.time;
                _outsideTime = 0f;
                SetWarning(false);
            }
            bool mustBeOutside = rule == RuleStayOutBeforePpe || rule == RuleStayOutAfterDoffing;
            bool violation = head != null && (mustBeOutside ? inside : rule == RuleStayIn && !inside);
            // 脫除步驟剛確認時學員多半還站在線內，先給時間跨出去
            if (rule == RuleStayOutAfterDoffing && Time.time - _ruleSince < exitGrace) violation = false;
            _outsideTime = violation && distance > margin ? _outsideTime + Time.deltaTime : 0f;

            bool warn = _outsideTime >= exitDelay;
            if (warn != IsWarning) SetWarning(warn);
            if (!IsWarning) return;

            UpdateText(distance, rule);
            FollowView(false);
            if (Time.time >= _nextBeepTime)
            {
                _audio.PlayOneShot(warningClip, volume);
                _nextBeepTime = Time.time + repeatInterval;
            }
        }

        private void SetWarning(bool on)
        {
            IsWarning = on;
            _shownDecimeters = -1;
            if (warningPanel != null)
            {
                warningPanel.SetActive(on);
                if (on) FollowView(true);
            }
            if (on) _nextBeepTime = Time.time; // 一離開立刻響
            else if (_audio != null) _audio.Stop();
        }

        private void UpdateText(float distance, int rule)
        {
            if (warningText == null) return;
            int dm = Mathf.CeilToInt(distance * 10f);
            if (dm == _shownDecimeters) return;
            _shownDecimeters = dm;
            var message = rule == RuleStayOutBeforePpe ? entryWarningMessage
                        : rule == RuleStayOutAfterDoffing ? exitRequiredMessage
                        : warningMessage;
            warningText.text = $"{message}\n<size=80%>（距離警戒線約 {dm / 10f:0.0} 公尺）</size>";
        }

        /// <summary>警告面板位置跟著視線（含上下），學員往哪看都看得到；朝向只轉 Y 軸，面板保持直立。</summary>
        private void FollowView(bool snap)
        {
            if (warningPanel == null || head == null) return;
            Vector3 targetPos = head.position + head.forward * panelDistance;
            Quaternion targetRot = UiFacing.Upright(targetPos - head.position, head.up);
            if (snap)
            {
                warningPanel.transform.SetPositionAndRotation(targetPos, targetRot);
                return;
            }
            float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            warningPanel.transform.SetPositionAndRotation(Vector3.Lerp(warningPanel.transform.position, targetPos, t),
                                                          Quaternion.Slerp(warningPanel.transform.rotation, targetRot, t));
        }

        // ── 幾何 ──────────────────────────────────────────────

        /// <summary>回傳到最近警戒線的水平距離，並判定頭部在線內或線外。</summary>
        private float DistanceToBoundary(Vector3 point, out bool inside)
        {
            inside = false;
            int n = cordon.PostCount;
            if (n < 3) return 0f;
            if (_corners == null || _corners.Length != n) _corners = new Vector3[n];
            for (int i = 0; i < n; i++) _corners[i] = cordon.PostPosition(i);

            float nearest = float.MaxValue;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = new(_corners[j].x, _corners[j].z);
                Vector2 b = new(_corners[i].x, _corners[i].z);
                Vector2 p = new(point.x, point.z);

                if ((b.y > p.y) != (a.y > p.y) && p.x < (a.x - b.x) * (p.y - b.y) / (a.y - b.y) + b.x)
                    inside = !inside;

                Vector2 ab = a - b;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - b, ab) / ab.sqrMagnitude) : 0f;
                nearest = Mathf.Min(nearest, Vector2.Distance(p, b + ab * t));
            }
            return nearest;
        }

        /// <summary>兩聲高低交替的短嗶聲（約 0.4 秒），不需要額外音效檔。</summary>
        private static AudioClip CreateBeep() =>
            WarningTone.Create("CordonWarningBeep", 0.06f, (988f, 0.18f), (740f, 0.18f));
    }
}
