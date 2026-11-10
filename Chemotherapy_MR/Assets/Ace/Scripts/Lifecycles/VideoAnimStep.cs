using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Ace.Tutorial
{
    /// <summary>
    /// 步驟進入時播放指定影片，可選擇顯示 Avatar 動畫，離開時停止影片。
    /// 實作 IStepLifecycle，掛在 StepController 相同 GameObject 上即可自動被驅動。
    ///
    /// 連續幾個步驟共用一支完整影片時（例如 Phase6 脫內層手套＋換新手套）勾選 continueAcrossSteps：
    /// 前一步已在播同一支就接著播、不從頭開始（學員暫停或拖曳過的位置也保留）；
    /// 離開時先不停，同一幀若沒有其他步驟接手這台播放器才停止（上一步回到沒有影片的步驟、跳到別的 Phase 都會停）。
    /// </summary>
    public class VideoAnimStep : MonoBehaviour, IStepLifecycle
    {
        [SerializeField] private VideoPlayer videoPlayer;
        [SerializeField] private VideoClip clip;
        [Tooltip("和相鄰步驟共用同一支完整影片：已在播同一支就接著播，不從頭開始")]
        [SerializeField] private bool continueAcrossSteps;
        [Tooltip("目前以影片教學為主；備妥人物動畫後再開啟。")]
        [SerializeField] private bool showAvatar = false;
        [SerializeField] private Animator avatarAnimator;
        [SerializeField] private string animTrigger;

        // 每台播放器最後一次被步驟接手的幀；離開步驟時據此判斷要不要停止
        private static readonly Dictionary<VideoPlayer, int> s_claimedFrame = new();
        private int _pendingStopFrame = -1;

        public void OnStepEnter(StepEnterMode mode)
        {
            if (videoPlayer != null && clip != null)
            {
                s_claimedFrame[videoPlayer] = Time.frameCount;
                if (!IsContinuing())
                {
                    videoPlayer.clip = clip;
                    videoPlayer.Play();
                }
            }
            if (avatarAnimator != null)
            {
                // StepController 可能先啟用 showObjects，在此套用人物顯示設定。
                avatarAnimator.gameObject.SetActive(showAvatar);
                if (showAvatar && !string.IsNullOrEmpty(animTrigger))
                    avatarAnimator.SetTrigger(animTrigger);
            }
        }

        public void OnStepExit()
        {
            if (videoPlayer == null) return;
            if (continueAcrossSteps) _pendingStopFrame = Time.frameCount;
            else videoPlayer.Stop();
        }

        /// <summary>同一支影片已播過一段（播放中、暫停或播到結尾）時接著播。Stop 會把時間歸零。</summary>
        private bool IsContinuing() =>
            continueAcrossSteps && videoPlayer.clip == clip && videoPlayer.isActiveAndEnabled &&
            (videoPlayer.isPlaying || videoPlayer.time > 0.01);

        private void LateUpdate()
        {
            if (_pendingStopFrame < 0) return;
            // 換步驟時 Exit 與下一步 Enter 在同一個呼叫內完成，所以 LateUpdate 時已知道有沒有步驟接手
            bool claimed = videoPlayer != null && s_claimedFrame.TryGetValue(videoPlayer, out int frame) &&
                           frame >= _pendingStopFrame;
            _pendingStopFrame = -1;
            if (!claimed && videoPlayer != null) videoPlayer.Stop();
        }
    }
}
