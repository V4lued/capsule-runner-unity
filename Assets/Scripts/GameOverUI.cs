using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameOverUI : MonoBehaviour
{
    public static GameOverUI Instance { get; private set; }

    [SerializeField] private DistanceTracker distanceTracker;
    [SerializeField] private PauseButton pauseButton;
    [SerializeField] private GameObject highscorePanel;
    [SerializeField] private TMP_Text highscoreText;
    [SerializeField] private GameObject restartButton;

    private const string HighscoreKey = "Highscore";
    private Coroutine _blinkCoroutine;
    private bool _shown;

    private void Awake()
    {
        Instance = this;

        if (distanceTracker == null)
            distanceTracker = FindAnyObjectByType<DistanceTracker>(FindObjectsInactive.Include);

        if (pauseButton == null)
            pauseButton = FindAnyObjectByType<PauseButton>(FindObjectsInactive.Include);

        if (highscorePanel == null)
        {
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go.scene.IsValid() && (
                    go.name == "Highscore" ||
                    go.name == "HighscorePanel" ||
                    go.name == "Highscore Panel" ||
                    go.name.ToLower().Contains("highscore")))
                {
                    highscorePanel = go;
                    break;
                }
            }
        }

        if (highscorePanel == null)
            Debug.LogWarning("[GameOverUI] highscorePanel is not assigned and could not be found automatically. Assign it in the Inspector.", this);

        if (highscoreText == null && highscorePanel != null)
            highscoreText = highscorePanel.GetComponentInChildren<TMP_Text>(true);

        if (highscoreText == null)
            Debug.LogWarning("[GameOverUI] highscoreText is null — no TMP_Text found in highscorePanel children.", this);

        if (highscorePanel != null) highscorePanel.SetActive(false);
        if (restartButton != null) restartButton.SetActive(false);
    }

    public void ShowGameOver()
    {
        if (_shown) return;
        _shown = true;

        pauseButton?.Lock();

        int current = distanceTracker != null ? distanceTracker.CurrentDistance : 0;
        int saved = PlayerPrefs.GetInt(HighscoreKey, 0);
        bool isNew = current > saved;

        if (isNew)
        {
            PlayerPrefs.SetInt(HighscoreKey, current);
            PlayerPrefs.Save();
        }

        if (highscorePanel != null) highscorePanel.SetActive(true);
        if (restartButton != null) restartButton.SetActive(true);

        if (highscoreText == null) return;

        if (isNew)
        {
            highscoreText.text = "New Highscore!";
            if (_blinkCoroutine != null) StopCoroutine(_blinkCoroutine);
            _blinkCoroutine = StartCoroutine(BlinkYellow());
        }
        else
        {
            highscoreText.color = Color.white;
            highscoreText.text = $"Highscore: {saved}m";
        }
    }

    private IEnumerator BlinkYellow()
    {
        while (true)
        {
            highscoreText.color = Color.yellow;
            yield return new WaitForSeconds(0.35f);
            highscoreText.color = Color.clear;
            yield return new WaitForSeconds(0.35f);
        }
    }

    public void OnRestartClicked()
    {
        if (_blinkCoroutine != null)
        {
            StopCoroutine(_blinkCoroutine);
            _blinkCoroutine = null;
        }
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
