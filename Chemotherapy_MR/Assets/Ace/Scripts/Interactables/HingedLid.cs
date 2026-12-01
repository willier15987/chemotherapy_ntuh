using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 繞鉸鏈開合的蓋子（2026-11-18 腳踏式毒性廢棄物桶）。學員沒辦法用腳踩踏板，
    /// 改由需要丟東西的步驟（OpenLidStep）自動開蓋、離開步驟時蓋回去，平常保持蓋著。
    /// 蓋子本身沒有碰撞體，開合不會推到袋子。
    /// </summary>
    public class HingedLid : MonoBehaviour
    {
        [Tooltip("鉸鏈（蓋子的父物件，原點在轉軸上）")]
        [SerializeField] private Transform hinge;
        [Tooltip("鉸鏈本地座標的轉軸；正面朝本地 +Z 時，繞 +X 轉負角度是往後掀")]
        [SerializeField] private Vector3 axis = Vector3.right;
        [SerializeField] private float openAngle = 95f;
        [SerializeField] private float openDuration = 0.35f;
        [SerializeField] private float closeDuration = 0.6f;

        private Quaternion _closedRotation;
        private bool _initialized;
        private bool _open;
        private float _t;

        public bool IsOpen => _open;

        private void Awake() => Initialize();

        private void Initialize()
        {
            if (_initialized || hinge == null) return;
            _initialized = true;
            _closedRotation = hinge.localRotation;
            enabled = false;
        }

        public void SetOpen(bool open)
        {
            Initialize();
            _open = open;
            enabled = hinge != null;
        }

        private void Update()
        {
            float target = _open ? 1f : 0f;
            float duration = Mathf.Max(0.01f, _open ? openDuration : closeDuration);
            _t = Mathf.MoveTowards(_t, target, Time.deltaTime / duration);
            hinge.localRotation = _closedRotation * Quaternion.AngleAxis(-openAngle * Mathf.SmoothStep(0f, 1f, _t), axis);
            if (Mathf.Approximately(_t, target)) enabled = false;
        }
    }
}
