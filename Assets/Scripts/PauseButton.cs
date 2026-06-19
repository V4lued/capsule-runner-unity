using UnityEngine;
using UnityEngine.SceneManagement;

public class PauseButton : MonoBehaviour
{
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private CameraHolder cameraHolder;
    [SerializeField] private GameStartButton gameStartButton;
    [SerializeField] private GameObject restartButton;
    [SerializeField] private GameObject resumeButton;

    private bool _isPaused;
    private bool _locked;

    private void Awake()
    {
        HideMenuButtons();
    }

    private void Start()
    {
        if (playerMovement == null)
            playerMovement = FindAnyObjectByType<PlayerMovement>();
        if (cameraHolder == null)
            cameraHolder = FindAnyObjectByType<CameraHolder>();
        if (gameStartButton == null)
            gameStartButton = FindAnyObjectByType<GameStartButton>();
    }

    public void OnGameStarted()
    {
        HideMenuButtons();
    }

    public void Lock()
    {
        _locked = true;
        // If the game was paused when game over hit, force-unpause cleanly.
        if (_isPaused)
        {
            _isPaused = false;
            ApplyPauseState(false);
        }
    }

    public void OnPauseClicked()
    {
        if (_locked) return;
        _isPaused = !_isPaused;
        ApplyPauseState(_isPaused);
    }

    public void OnResumeClicked()
    {
        _isPaused = false;
        ApplyPauseState(false);
    }

    public void OnRestartClicked()
    {
        _isPaused = false;
        ApplyPauseState(false);
        gameStartButton?.ResetToStart();
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void HideMenuButtons()
    {
        if (restartButton != null) restartButton.SetActive(false);
        if (resumeButton != null) resumeButton.SetActive(false);
    }

    private void ApplyPauseState(bool paused)
    {
        if (paused)
        {
            Time.timeScale = 0f;
            playerMovement?.Pause();
            cameraHolder?.Pause();
        }
        else
        {
            Time.timeScale = 1f;
            playerMovement?.Resume();
            cameraHolder?.Resume();
        }

        if (restartButton != null) restartButton.SetActive(paused);
        if (resumeButton != null) resumeButton.SetActive(paused);
    }
}
