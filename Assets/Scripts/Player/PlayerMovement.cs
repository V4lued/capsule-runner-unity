using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    [SerializeField] private float forwardSpeed = 8f;
    [SerializeField] private float maxForwardSpeed = 18f;
    [SerializeField] private float speedIncreaseRate = 0.04f;
    [SerializeField] private float swipeSensitivity = 1.2f;
    [SerializeField] private float horizontalLimit = 3f;
    [SerializeField] private float horizontalMoveSpeed = 18f;
    [SerializeField] private float speedChangeRate = 20f;
    [SerializeField] private float encounterAdvanceMultiplier = 0.6f;
    [SerializeField] private float encounterSlowdownRate = 4f;
    [SerializeField] private float recenterSpeed = 8f;
    [SerializeField] private CrowdController crowdController;
    [SerializeField] private PlayerValue playerValue;

    private bool _isDragging;
    private bool _isEnemyEncounterActive;
    private bool _movementLocked;
    private bool _waitingForStart = true;
    private bool _isPaused;
    private readonly HashSet<int> _activeEnemyEncounters = new HashSet<int>();
    private Vector2 _lastPointerPosition;
    private float _speedMultiplier = 1f;
    private float _targetSpeedMultiplier = 1f;
    private float _targetHorizontalPosition;

    private void Start()
    {
        if (crowdController == null)
            crowdController = GetComponent<CrowdController>();
        crowdController ??= FindAnyObjectByType<CrowdController>();

        if (playerValue == null)
            playerValue = GetComponent<PlayerValue>();
        playerValue ??= FindAnyObjectByType<PlayerValue>();

        if (playerValue != null)
            playerValue.PlayerDefeated += StopAfterDefeat;

        _targetHorizontalPosition = ClampRootX(transform.position.x);
    }

    private void OnDestroy()
    {
        if (playerValue != null)
            playerValue.PlayerDefeated -= StopAfterDefeat;
    }

    private void Update()
    {
        if (_isPaused) return;

        if (_movementLocked || _waitingForStart)
        {
            _targetSpeedMultiplier = 0f;
            UpdateSpeedMultiplier();
            ApplyMovement();
            return;
        }

        UpdateBaseSpeed();
        UpdateSpeedMultiplier();
        UpdateHorizontalTarget();
        ApplyMovement();
        _targetSpeedMultiplier = 1f;
    }

    private void UpdateBaseSpeed()
    {
        forwardSpeed = Mathf.Min(forwardSpeed + speedIncreaseRate * Time.deltaTime, maxForwardSpeed);
    }

    private void UpdateSpeedMultiplier()
    {
        float targetSpeed = _isEnemyEncounterActive
            ? Mathf.Min(_targetSpeedMultiplier, encounterAdvanceMultiplier)
            : _targetSpeedMultiplier;

        float changeRate = targetSpeed < _speedMultiplier ? encounterSlowdownRate : speedChangeRate;
        _speedMultiplier = Mathf.MoveTowards(_speedMultiplier, targetSpeed, Time.deltaTime * changeRate);
    }

    private void UpdateHorizontalTarget()
    {
        if (_isEnemyEncounterActive)
        {
            _targetHorizontalPosition = Mathf.MoveTowards(
                _targetHorizontalPosition, 0f, recenterSpeed * Time.deltaTime
            );
        }
        else
        {
            _targetHorizontalPosition = Mathf.Clamp(
                ClampRootX(_targetHorizontalPosition + ReadPointerDeltaX()),
                GetRootMinX(),
                GetRootMaxX()
            );
        }
    }

    private void ApplyMovement()
    {
        Vector3 pos = transform.position;
        pos.x = Mathf.MoveTowards(pos.x, _targetHorizontalPosition, horizontalMoveSpeed * Time.deltaTime);
        pos.x = ClampRootX(pos.x);
        pos.z += forwardSpeed * _speedMultiplier * Time.deltaTime;
        transform.position = pos;
    }

    private float ReadPointerDeltaX()
    {
        if (Touchscreen.current != null)
        {
            var touch = Touchscreen.current.primaryTouch;
            return HandlePointer(
                touch.position.ReadValue(),
                touch.press.wasPressedThisFrame,
                touch.press.isPressed,
                touch.press.wasReleasedThisFrame
            );
        }

        if (Mouse.current != null)
        {
            return HandlePointer(
                Mouse.current.position.ReadValue(),
                Mouse.current.leftButton.wasPressedThisFrame,
                Mouse.current.leftButton.isPressed,
                Mouse.current.leftButton.wasReleasedThisFrame
            );
        }

        return 0f;
    }

    private float HandlePointer(Vector2 currentPos, bool pressed, bool held, bool released)
    {
        if (pressed)
        {
            _isDragging = true;
            _lastPointerPosition = currentPos;
            return 0f;
        }

        if (held && _isDragging)
        {
            float deltaX = currentPos.x - _lastPointerPosition.x;
            _lastPointerPosition = currentPos;
            float screenWidth = Mathf.Max(1f, Screen.width);
            return deltaX / screenWidth * horizontalLimit * 2f * swipeSensitivity;
        }

        if (released) _isDragging = false;
        return 0f;
    }

    public float ForwardSpeed => forwardSpeed;

    public void ApplySpeedMultiplier(float multiplier)
    {
        _targetSpeedMultiplier = Mathf.Min(_targetSpeedMultiplier, Mathf.Clamp01(multiplier));
    }

    public void BeginEnemyEncounter(int encounterId)
    {
        _activeEnemyEncounters.Add(encounterId);
        SetEncounterActive(true);
    }

    public void EndEnemyEncounter(int encounterId)
    {
        _activeEnemyEncounters.Remove(encounterId);
        SetEncounterActive(_activeEnemyEncounters.Count > 0);
    }

    public void StartGame()
    {
        _waitingForStart = false;
    }

    public void StopAfterDefeat()
    {
        _movementLocked = true;
        _isDragging = false;
        _targetSpeedMultiplier = 0f;
        GameOverUI.Instance?.ShowGameOver();
    }

    public void Pause()
    {
        _isPaused = true;
        _isDragging = false;
    }

    public void Resume()
    {
        _isPaused = false;
    }

    private void SetEncounterActive(bool active)
    {
        _isEnemyEncounterActive = active;

        if (active)
        {
            _isDragging = false;
            _targetSpeedMultiplier = Mathf.Min(_targetSpeedMultiplier, encounterAdvanceMultiplier);
        }
    }

    private void OnValidate()
    {
        swipeSensitivity = Mathf.Max(0f, swipeSensitivity);
        horizontalMoveSpeed = Mathf.Max(0.01f, horizontalMoveSpeed);
    }

    private float GetRootMinX()
    {
        if (crowdController == null)
            return -horizontalLimit;

        crowdController.GetHorizontalReach(out float leftReach, out _);
        return -horizontalLimit + leftReach;
    }

    private float GetRootMaxX()
    {
        if (crowdController == null)
            return horizontalLimit;

        crowdController.GetHorizontalReach(out _, out float rightReach);
        return horizontalLimit - rightReach;
    }

    private float ClampRootX(float x)
    {
        float minX = GetRootMinX();
        float maxX = GetRootMaxX();
        if (minX > maxX)
            return (minX + maxX) * 0.5f;

        return Mathf.Clamp(x, minX, maxX);
    }
}
