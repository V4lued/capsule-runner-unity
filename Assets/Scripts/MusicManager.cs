using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class MusicManager : MonoBehaviour
{
    [SerializeField] private AudioClip mainMusic;
    [SerializeField] [Range(0f, 1f)] private float volume = 1f;

    private AudioSource _audioSource;

    private void Awake()
    {
        _audioSource = gameObject.AddComponent<AudioSource>();
        _audioSource.clip = mainMusic;
        _audioSource.loop = true;
        _audioSource.volume = volume;
        _audioSource.playOnAwake = false;
    }

    private void Start()
    {
        if (mainMusic != null)
            _audioSource.Play();
    }

    public bool IsMuted => _audioSource != null && _audioSource.mute;

    public void SetMute(bool mute)
    {
        if (_audioSource != null)
            _audioSource.mute = mute;
    }
}
