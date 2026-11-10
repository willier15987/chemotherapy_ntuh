using TMPro;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 短暫跳出的提示面板：出現在視線前方並跟著轉頭，播放一次提示音，數秒後自動關閉。
    /// 掛在面板根物件上；平時停用，Show 時才啟用（所以初始化放在 Show，不靠 Awake）。
    /// </summary>
    public class TimedWarningPopup : MonoBehaviour
    {
        [SerializeField] private TMP_Text text;
        [Tooltip("CenterEyeAnchor")]
        [SerializeField] private Transform head;
        [SerializeField] private float distance = 0.55f;
        [Tooltip("比視線低多少（公尺），避免和警戒區警告面板重疊")]
        [SerializeField] private float drop = 0.12f;
        [SerializeField] private float followSpeed = 8f;
        [Tooltip("顯示秒數")]
        [SerializeField] private float duration = 2.5f;

        [Header("提示音")]
        [Tooltip("留空時使用程式產生的低音雙響（和警戒區的高音嗶聲區分）")]
        [SerializeField] private AudioClip clip;
        [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

        private AudioSource _audio;
        private float _hideTime;

        public bool IsShowing => gameObject.activeSelf;

        public void Show(string message)
        {
            if (text != null) text.text = message;
            gameObject.SetActive(true);
            Follow(true);
            _hideTime = Time.time + duration;

            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.playOnAwake = false;
                _audio.spatialBlend = 0f; // 不論面向哪裡都聽得到
            }
            if (clip == null) clip = WarningTone.Create("WrongOrderTone", 0.05f, (330f, 0.14f), (247f, 0.24f));
            _audio.PlayOneShot(clip, volume);
        }

        public void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void Update()
        {
            if (Time.time >= _hideTime)
            {
                Hide();
                return;
            }
            Follow(false);
        }

        private void Follow(bool snap)
        {
            if (head == null) return;
            Vector3 targetPos = head.position + head.forward * distance - head.up * drop;
            Quaternion targetRot = Quaternion.LookRotation(targetPos - head.position, Vector3.up);
            if (snap)
            {
                transform.SetPositionAndRotation(targetPos, targetRot);
                return;
            }
            float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, targetPos, t),
                                             Quaternion.Slerp(transform.rotation, targetRot, t));
        }
    }
}
