using System.Collections;
using TMPro;
using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>
    /// 字幕顯示控制器。
    /// 掛在 World Space Canvas 下的字幕面板物件上。
    /// 面板會平滑跟隨玩家視線，固定顯示在畫面下方。
    /// 支援淡入/淡出，以及指定秒數後自動隱藏。
    /// </summary>
    public class SubtitleDisplay : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private TextMeshProUGUI subtitleText;
        [SerializeField] private CanvasGroup canvasGroup;

        [Header("Follow Settings")]
        [SerializeField] private Transform cameraTransform;   // 拖入 CenterEyeAnchor
        [SerializeField] private float followDistance = 1.5f;
        [SerializeField] private float verticalOffset  = -0.35f;

        [Header("Fade Settings")]
        [SerializeField] private float fadeSpeed = 4f;

        public static SubtitleDisplay Instance { get; private set; }

        private float targetAlpha = 0f;
        private Coroutine autohideCoroutine;

        // ─────────────────────────────────────────────────────

        private void Awake()
        {
            Instance = this;
            if (canvasGroup == null)
                canvasGroup = GetComponent<CanvasGroup>();
        }

        /// <summary>新架構入口：顯示字幕，供 TutorialManager 呼叫。</summary>
        public void ShowSubtitle(string text) => Show(text);

        /// <summary>
        /// Unity 生命週期：每幀末端更新面板位置與透明度。
        /// 使用 LateUpdate 確保在 Camera 更新完畢後才計算跟隨位置，避免畫面抖動。
        /// 位置計算方式：以相機前方 followDistance 公尺處為基點，
        /// 再沿相機 local up 軸偏移 verticalOffset 公尺（負值＝往下）。
        /// </summary>
        private void LateUpdate()
        {
            // 平滑跟隨視線
            if (cameraTransform != null)
            {
                // 沿相機真實朝向（含仰俯角）定距，再沿相機 local up 下移
                Vector3 target = cameraTransform.position
                    + cameraTransform.forward * followDistance
                    + cameraTransform.up * verticalOffset;

                transform.position = Vector3.Lerp(transform.position, target, Time.deltaTime * 6f);
                // 只轉 Y 軸：字幕保持直立（原本 LookAt 後轉 180°＝正面背對相機方向）
                transform.rotation = UiFacing.Upright(transform.position - cameraTransform.position, cameraTransform.up);
            }

            // Fade：每幀朝 targetAlpha 平滑插值
            canvasGroup.alpha = Mathf.Lerp(canvasGroup.alpha, targetAlpha, Time.deltaTime * fadeSpeed);
        }

        // ── 對外 API ──────────────────────────────────────────

        /// <summary>
        /// 顯示字幕並淡入。
        /// 若上一次的自動隱藏計時器尚在執行，會先取消再重新計時。
        /// </summary>
        /// <param name="text">要顯示的字幕文字</param>
        /// <param name="duration">自動隱藏秒數；大於 0 則倒數後淡出，等於 0 則持續顯示</param>
        public void Show(string text, float duration = 0f)
        {
            if (autohideCoroutine != null)
                StopCoroutine(autohideCoroutine);

            subtitleText.text = text;
            targetAlpha = 1f;

            if (duration > 0f)
                autohideCoroutine = StartCoroutine(AutoHide(duration));
        }

        /// <summary>
        /// 立即開始淡出字幕（不等計時器）。
        /// 同時取消尚未完成的自動隱藏計時器。
        /// </summary>
        public void Hide()
        {
            Debug.Log("subtitle hide");
            if (autohideCoroutine != null)
            {
                StopCoroutine(autohideCoroutine);
                autohideCoroutine = null;
            }
            targetAlpha = 0f;
        }

        public void ResetImmediate()
        {
            if (autohideCoroutine != null)
            {
                StopCoroutine(autohideCoroutine);
                autohideCoroutine = null;
            }

            targetAlpha = 0f;
            if (canvasGroup != null)
                canvasGroup.alpha = 0f;
            if (subtitleText != null)
                subtitleText.text = string.Empty;
        }

        /// <summary>
        /// 等待 delay 秒後自動呼叫 Hide()。
        /// 由 Show() 在 duration > 0 時啟動。
        /// </summary>
        /// <param name="delay">等待秒數</param>
        private IEnumerator AutoHide(float delay)
        {
            yield return new WaitForSeconds(delay);
            Hide();
        }
    }
}
