using UnityEngine;
using UnityEngine.Video;

namespace Ace.Tutorial
{
    /// <summary>
    /// 一支完整影片切成幾段給不同步驟播（2026-11-26 使用者要求：脫除 PPE 改成一件一步，每步只播該件的片段）。
    /// 播放範圍的唯一來源：VideoAnimStep 設定範圍，影片面板（VideoPlayerUIController）的進度條、時間、播放鍵都只看這一段。
    /// 播到段尾自動暫停；在段尾按播放從段首重播。end ≤ 0 表示播到影片結尾。
    /// </summary>
    [RequireComponent(typeof(VideoPlayer))]
    public class VideoSegmentPlayer : MonoBehaviour
    {
        // 暫停時可能已多播一幀，提早一點停，避免露出下一段的第一個畫面
        private const double EndMargin = 0.03;

        private VideoPlayer _player;
        private double _start, _end;
        private bool _seekWhenPrepared;
        // 設定 time 是非同步跳轉：跳完之前讀到的還是舊時間（例如從下一段按上一步回來，舊時間已超過本段結尾），
        // 這段期間不做段尾暫停，否則一跳回段首就被停住。
        // 不用 seekCompleted 判斷跳完：實測它比 time 更新早一幀觸發，那一幀仍讀到舊時間
        private const double SeekTolerance = 0.25;
        private const float SeekTimeout = 1f;
        private bool _seeking;
        private double _seekTarget;
        private float _seekStartedAt;

        public static VideoSegmentPlayer For(VideoPlayer player)
        {
            var segment = player.GetComponent<VideoSegmentPlayer>();
            return segment != null ? segment : player.gameObject.AddComponent<VideoSegmentPlayer>();
        }

        private VideoPlayer Player => _player != null ? _player : _player = GetComponent<VideoPlayer>();

        public double SegmentStart => _start;
        public double SegmentEnd => _end > 0 ? _end : Player.length;
        public double Length => System.Math.Max(0, SegmentEnd - _start);
        /// <summary>段內已播秒數</summary>
        public double Elapsed => System.Math.Clamp(Player.time - _start, 0, Length);
        public bool AtEnd => Player.time >= SegmentEnd - EndMargin - 0.01;

        /// <summary>從段首開始播 clip 的 [start, end]。</summary>
        public void Play(VideoClip clip, double start, double end)
        {
            var player = Player;
            _start = System.Math.Max(0, start);
            _end = end;
            if (player.clip != clip)
            {
                player.Stop();
                player.clip = clip;
            }
            Restart();
        }

        public void Restart()
        {
            var player = Player;
            if (player.isPrepared)
            {
                SeekTo(_start);
                player.Play();
                return;
            }
            // 影片還沒載入時設定時間會被忽略：等 prepareCompleted 再跳到段首
            if (!_seekWhenPrepared)
            {
                _seekWhenPrepared = true;
                player.prepareCompleted += SeekOnPrepared;
            }
            player.Play();
        }

        /// <summary>播放鍵：播放中就暫停；停在段尾時從段首重播。</summary>
        public void TogglePlay()
        {
            var player = Player;
            if (player.isPlaying) player.Pause();
            else if (AtEnd || player.time < _start) Restart();
            else player.Play();
        }

        /// <summary>進度條拖曳：0～1 對應段首～段尾。</summary>
        public void SeekNormalized(float value) => SeekTo(_start + Mathf.Clamp01(value) * Length);

        public void Stop()
        {
            ClearPendingSeek();
            Player.Stop();
        }

        private void SeekOnPrepared(VideoPlayer player)
        {
            ClearPendingSeek();
            SeekTo(_start);
        }

        private void SeekTo(double time)
        {
            _seeking = true;
            _seekTarget = time;
            _seekStartedAt = Time.realtimeSinceStartup;
            Player.time = time;
        }

        private void ClearPendingSeek()
        {
            if (!_seekWhenPrepared) return;
            _seekWhenPrepared = false;
            Player.prepareCompleted -= SeekOnPrepared;
        }

        private void LateUpdate()
        {
            var player = Player;
            if (_seeking && (System.Math.Abs(player.time - _seekTarget) < SeekTolerance ||
                             Time.realtimeSinceStartup - _seekStartedAt > SeekTimeout))
                _seeking = false;
            if (!_seeking && _end > 0 && player.isPlaying && player.time >= _end - EndMargin)
                player.Pause();
        }

        private void OnDestroy() => ClearPendingSeek();
    }
}
