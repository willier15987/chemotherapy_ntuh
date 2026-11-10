using System;
using TMPro;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>結訓回顧分頁，使用可手部／射線操作的 UI，平滑跟隨視線。</summary>
    public class CourseCompletionPanel : MonoBehaviour
    {
        [SerializeField] private UIStepController panel;
        [SerializeField] private RectTransform displayArea;
        [SerializeField] private TMP_Text actionLabel;
        [SerializeField] private Transform head;
        [SerializeField, Min(0.3f)] private float distance = 0.55f;
        [SerializeField] private float drop = 0.08f;
        [SerializeField, Min(1f)] private float followSpeed = 8f;

        private string[] _pages = Array.Empty<string>();
        private string _title;
        private string _restartLabel;
        private Action _restart;
        public int PageIndex { get; private set; }
        public int PageCount => _pages.Length;
        public bool IsOpen => panel != null && panel.gameObject.activeSelf;

        private void Awake() => Close();

        public void Open(string title, string body, string restartLabel, Action restart)
        {
            _title = title;
            _restartLabel = restartLabel;
            _restart = restart;
            _pages = (body ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (_pages.Length == 0) _pages = new[] { "本次課程已完成。" };
            PageIndex = 0;
            ShowPage();
            Follow(true);
        }

        public void Close()
        {
            _restart = null;
            panel?.Hide();
        }

        public void NextPage()
        {
            if (!IsOpen) return;
            if (PageIndex + 1 < _pages.Length)
            {
                PageIndex++;
                ShowPage();
                return;
            }
            var callback = _restart;
            Close();
            callback?.Invoke();
        }

        private void ShowPage()
        {
            if (panel == null) return;
            panel.Init($"{_title}｜回顧 {PageIndex + 1}/{_pages.Length}", _pages[PageIndex], NextPage);
            if (actionLabel != null)
                actionLabel.text = PageIndex + 1 == _pages.Length ? _restartLabel : "下一頁";
            panel.Show();
        }

        private void LateUpdate()
        {
            if (IsOpen) Follow(false);
        }

        private void Follow(bool snap)
        {
            if (panel == null || head == null || displayArea == null) return;
            Vector3 forward = head.forward;
            Vector3 up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.99f ? head.up : Vector3.up;
            Quaternion rotation = Quaternion.LookRotation(forward, up);
            Vector3 center = head.position + forward * distance + Vector3.down * drop;
            float t = snap ? 1f : 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            var root = panel.transform;
            root.rotation = Quaternion.Slerp(root.rotation, rotation, t);
            // 樣板的可見 Dialog 不一定就在根物件原點，使用實際顯示中心定位。
            Vector3 target = root.position + center - displayArea.TransformPoint(displayArea.rect.center);
            root.position = Vector3.Lerp(root.position, target, t);
        }
    }
}
