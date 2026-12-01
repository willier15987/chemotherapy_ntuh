using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEngine.EventSystems;
using TMPro;

namespace Ace.Tutorial
{
    /// <summary>
    /// 橋接 VideoPlayer 與影片播放器 UI（進度條、音量、播放/暫停）。
    /// 掛在 ContentUIExample-VideoPlayer/CanvasRoot/Controls 上。
    /// 步驟的 VideoAnimStep 負責切換影片與片段；進度條、時間、播放鍵都只對目前片段（VideoSegmentPlayer）。
    /// </summary>
    public class VideoPlayerUIController : MonoBehaviour
    {
        [Header("Video")]
        [SerializeField] private VideoPlayer videoPlayer;
        [SerializeField] private RawImage videoTexture;

        [Header("Controls")]
        [SerializeField] private Slider progressSlider;
        [SerializeField] private Slider volumeSlider;
        //[SerializeField] private Toggle playPauseToggle;
        [SerializeField] Image playPauseImg;
        [SerializeField]
        Sprite[] playPauseSprites;

        [Header("Labels")]
        [SerializeField] private TextMeshProUGUI timeLabel;
        [SerializeField] private TextMeshProUGUI durationLabel;

        private bool _isSeeking;
        private bool _suppressToggleCallback;
        private RenderTexture _rt;
        private VideoSegmentPlayer _segment;

        private VideoSegmentPlayer Segment =>
            _segment != null ? _segment : _segment = videoPlayer != null ? VideoSegmentPlayer.For(videoPlayer) : null;

        private void Start()
        {
            SetupRenderTexture();

            if (progressSlider != null)
            {
                var trigger = progressSlider.gameObject.GetComponent<EventTrigger>()
                              ?? progressSlider.gameObject.AddComponent<EventTrigger>();

                var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
                down.callback.AddListener(_ => _isSeeking = true);
                trigger.triggers.Add(down);

                var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
                up.callback.AddListener(_ => { OnSeekEnd(); });
                trigger.triggers.Add(up);
            }

            if (volumeSlider != null)
            {
                // 初始化為滿音量，並同步到 VideoPlayer（避免 clip 尚未載入時讀到 0）
                const float defaultVolume = 1f;
                volumeSlider.value = defaultVolume;
                videoPlayer?.SetDirectAudioVolume(0, defaultVolume);
                volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
            }

            /*if (playPauseToggle != null)
                playPauseToggle.onValueChanged.AddListener(OnPlayPauseToggled);*/

            if (videoPlayer != null)
                videoPlayer.loopPointReached += OnVideoEnd;
        }

        private void SetupRenderTexture()
        {
            if (videoPlayer == null || videoTexture == null) return;
            _rt = new RenderTexture(1920, 1080, 0);
            videoPlayer.targetTexture = _rt;
            videoTexture.texture = _rt;
        }

        private void LateUpdate()
        {
            if (videoPlayer == null || !videoPlayer.isPrepared) return;

            // 同步進度條（拖曳中或暫停時不更新）
            if (!_isSeeking && videoPlayer.isPlaying && Segment.Length > 0)
                progressSlider?.SetValueWithoutNotify((float)(Segment.Elapsed / Segment.Length));

            // 同步播放/暫停按鈕狀態（Phase2 外部呼叫 Play/Pause 時也能跟上）
            SyncPlayPauseToggle(videoPlayer.isPlaying);

            UpdateTimeLabels();
        }

        private void SyncPlayPauseToggle(bool isPlaying)
        {
            if (playPauseImg != null && playPauseSprites != null && playPauseSprites.Length >= 2)
                playPauseImg.sprite = isPlaying ? playPauseSprites[0] : playPauseSprites[1];

            //if (playPauseToggle == null) return;
            //if (playPauseToggle.isOn == isPlaying) return;
            _suppressToggleCallback = true;
            //playPauseToggle.isOn = isPlaying;
            _suppressToggleCallback = false;
        }

        private void UpdateTimeLabels()
        {
            if (Segment.Length <= 0) return;
            float elapsed = (float)Segment.Elapsed;
            float remaining = Mathf.Max(0f, (float)(Segment.Length - Segment.Elapsed));
            timeLabel?.SetText(FormatTime(elapsed));
            durationLabel?.SetText(FormatTime(remaining));
        }

        public void OnPlayPauseToggled()
        {
            bool willPlay = !videoPlayer.isPlaying;
            playPauseImg.sprite = playPauseSprites[willPlay ? 0 : 1];
            Segment.TogglePlay();
        }

        public void ResetPlayer()
        {
            _isSeeking = false;
            if (videoPlayer != null)
                Segment.Stop();

            progressSlider?.SetValueWithoutNotify(0f);
            SyncPlayPauseToggle(false);
            timeLabel?.SetText("0:00");
            durationLabel?.SetText("0:00");
        }

        private void OnVolumeChanged(float value)
        {
            videoPlayer?.SetDirectAudioVolume(0, value);
        }

        private void OnSeekEnd()
        {
            if (videoPlayer != null && progressSlider != null)
                Segment.SeekNormalized(progressSlider.value);
            _isSeeking = false;
        }

        private void OnVideoEnd(VideoPlayer vp)
        {
            _isSeeking = false;
            progressSlider?.SetValueWithoutNotify(1f);
            SyncPlayPauseToggle(false);
        }

        private static string FormatTime(float seconds)
        {
            int m = Mathf.FloorToInt(seconds / 60f);
            int s = (int)seconds % 60;
            return $"{m}:{s:D2}";
        }

        private void OnDestroy()
        {
            if (_rt != null)
            {
                if (videoPlayer != null) videoPlayer.targetTexture = null;
                _rt.Release();
                Destroy(_rt);
            }
        }
    }
}
