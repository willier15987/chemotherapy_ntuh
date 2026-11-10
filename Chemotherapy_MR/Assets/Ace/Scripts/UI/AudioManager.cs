using UnityEngine;

namespace Ace.Tutorial
{

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    [SerializeField]
    AudioSource audioSource;

    [SerializeField]
    AudioClip uiClick;
    [SerializeField]
    AudioClip stepDone;
    [SerializeField]
    AudioClip phaseDone;


    // 音效用獨立音源：步驟語音切換時會 Stop() 語音音源，不能連帶切掉完成音效
    private AudioSource sfxSource;

    private void Awake()
    {
        Instance = this;
        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        sfxSource.outputAudioMixerGroup = audioSource.outputAudioMixerGroup;
        sfxSource.spatialBlend = audioSource.spatialBlend;
        sfxSource.volume = audioSource.volume;
    }

    public void OnUIBtnClick() => PlaySfx(uiClick);

    public void PlayStepDone() => OnStepDone();

    public void OnStepDone() => PlaySfx(stepDone);

    public void OnPhaseDone() => PlaySfx(phaseDone);

    private void PlaySfx(AudioClip clip)
    {
        if (clip != null)
            sfxSource.PlayOneShot(clip);
    }

    public void PlayClip(AudioClip clip)
    {
        audioSource.Stop();
        if (clip != null)
            audioSource.PlayOneShot(clip);
    }

    public void StopAudio()
    {
        if (audioSource != null)
            audioSource.Stop();
    }
}

} // namespace Ace.Tutorial
