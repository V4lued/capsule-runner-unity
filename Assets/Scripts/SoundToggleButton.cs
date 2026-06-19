using UnityEngine;
using UnityEngine.UI;

public class SoundToggleButton : MonoBehaviour
{
    [SerializeField] private MusicManager musicManager;
    [SerializeField] private Image buttonImage;
    [SerializeField] private Sprite soundOnSprite;
    [SerializeField] private Sprite soundOffSprite;

    private void Start()
    {
        if (musicManager == null)
            musicManager = FindAnyObjectByType<MusicManager>();

        RefreshImage();
    }

    public void OnButtonClick()
    {
        if (musicManager == null) return;
        musicManager.SetMute(!musicManager.IsMuted);
        RefreshImage();
    }

    private void RefreshImage()
    {
        if (buttonImage == null) return;
        bool muted = musicManager != null && musicManager.IsMuted;
        buttonImage.sprite = muted ? soundOffSprite : soundOnSprite;
    }
}
