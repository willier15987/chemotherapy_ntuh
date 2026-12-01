using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace Ace.Tutorial
{
    /// <summary>
    /// 步驟進入時播放指定影片（或其中一段），可選擇顯示 Avatar 動畫，離開時停止影片。
    /// 實作 IStepLifecycle，掛在 StepController 相同 GameObject 上即可自動被驅動。
    /// 播影片的步驟不播旁白（StepController）。
    ///
    /// 一支完整影片分給相鄰幾個步驟時，各步驟設定自己的 startTime／endTime（2026-11-26 使用者要求每步只播該步驟的片段，
    /// 取代原本相鄰步驟接著播整支）。換到下一段時播放器不停止，直接跳到新段首，畫面不會閃黑：
    /// 離開時先不停，同一幀若沒有其他步驟接手這台播放器才停止（上一步回到沒有影片的步驟、跳到別的 Phase 都會停）。
    /// </summary>
    public class VideoAnimStep : MonoBehaviour, IStepLifecycle
    {
        [SerializeField] private VideoPlayer videoPlayer;
        [SerializeField] private VideoClip clip;
        [Tooltip("片段開始（秒）")]
        [SerializeField, Min(0f)] private float startTime;
        [Tooltip("片段結束（秒）；0 = 播到影片結尾")]
        [SerializeField, Min(0f)] private float endTime;
        [Tooltip("目前以影片教學為主；備妥人物動畫後再開啟。")]
        [SerializeField] private bool showAvatar = false;
        [SerializeField] private Animator avatarAnimator;
        [SerializeField] private string animTrigger;

        // 每台播放器最後一次被步驟接手的幀；離開步驟時據此判斷要不要停止
        private static readonly Dictionary<VideoPlayer, int> s_claimedFrame = new();
        private int _pendingStopFrame = -1;

        public bool HasVideo => videoPlayer != null && clip != null;

        public void OnStepEnter(StepEnterMode mode)
        {
            if (HasVideo)
            {
                s_claimedFrame[videoPlayer] = Time.frameCount;
                VideoSegmentPlayer.For(videoPlayer).Play(clip, startTime, endTime);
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
            if (HasVideo) _pendingStopFrame = Time.frameCount;
        }

        private void LateUpdate()
        {
            if (_pendingStopFrame < 0) return;
            // 換步驟時 Exit 與下一步 Enter 在同一個呼叫內完成，所以 LateUpdate 時已知道有沒有步驟接手
            bool claimed = s_claimedFrame.TryGetValue(videoPlayer, out int frame) && frame >= _pendingStopFrame;
            _pendingStopFrame = -1;
            if (!claimed) VideoSegmentPlayer.For(videoPlayer).Stop();
        }
    }
}
