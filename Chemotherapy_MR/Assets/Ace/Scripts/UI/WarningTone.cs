using UnityEngine;

namespace Ace.Tutorial
{
    /// <summary>程式產生的提示音（正弦波串接），不需要額外音效檔。</summary>
    public static class WarningTone
    {
        private const int Rate = 44100;
        private const int Fade = 441; // 10 ms 淡入淡出，避免爆音

        /// <param name="gap">音與音之間的靜音（秒）</param>
        /// <param name="tones">依序播放的（頻率 Hz、長度 秒）</param>
        public static AudioClip Create(string name, float gap, params (float freq, float length)[] tones)
        {
            int gapSamples = (int)(Rate * gap);
            int total = gapSamples * Mathf.Max(0, tones.Length - 1);
            foreach (var tone in tones) total += (int)(Rate * tone.length);

            var data = new float[total];
            int start = 0;
            foreach (var tone in tones)
            {
                int length = (int)(Rate * tone.length);
                for (int i = 0; i < length; i++)
                {
                    float env = Mathf.Min(1f, Mathf.Min(i, length - 1 - i) / (float)Fade);
                    data[start + i] = Mathf.Sin(2f * Mathf.PI * tone.freq * i / Rate) * 0.5f * env;
                }
                start += length + gapSamples;
            }

            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
