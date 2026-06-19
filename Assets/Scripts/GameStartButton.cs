using UnityEngine;

public class GameStartButton : MonoBehaviour
{
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private CrowdController crowdController;
    [SerializeField] private DistanceTracker distanceTracker;
    [SerializeField] private GameObject mainLogo;
    [SerializeField] private GameObject playButton;
    [SerializeField] private GameObject pauseCanvas;
    [SerializeField] private PauseButton pauseButton;

    private void Awake()
    {
        ResetToStart();
        // PauseButton lives inside the inactive pauseCanvas so its own Awake never runs at scene
        // load. Force-hide its menu buttons from here, which is always on an active object.
        FindAnyObjectByType<PauseButton>(FindObjectsInactive.Include)?.HideMenuButtons();
    }

    private void Start()
    {
        if (playerMovement == null)
            playerMovement = FindAnyObjectByType<PlayerMovement>();
        if (crowdController == null)
            crowdController = FindAnyObjectByType<CrowdController>();
        if (distanceTracker == null)
            distanceTracker = FindAnyObjectByType<DistanceTracker>();
        if (pauseButton == null)
            pauseButton = FindAnyObjectByType<PauseButton>(FindObjectsInactive.Include);
    }

    public void ResetToStart()
    {
        if (mainLogo != null) mainLogo.SetActive(true);
        if (playButton != null) playButton.SetActive(true);
        if (pauseCanvas != null) pauseCanvas.SetActive(false);
    }

    public void OnPlayClicked()
    {
        crowdController?.OnGameStart();
        playerMovement?.StartGame();
        distanceTracker?.StartTracking();

        if (mainLogo != null) mainLogo.SetActive(false);
        if (playButton != null) playButton.SetActive(false);
        if (pauseCanvas != null) pauseCanvas.SetActive(true);

        pauseButton?.OnGameStarted();
    }
}
