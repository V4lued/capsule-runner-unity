using UnityEngine;

public class CrowdUnit : MonoBehaviour
{
    private Vector3 _targetPosition;
    private Quaternion _targetRotation = Quaternion.identity;
    private Vector3 _targetScale = Vector3.one;
    private float _moveSharpness = 18f;
    private float _rotationSpeed = 14f;
    private float _scaleLerpSpeed = 18f;
    private bool _initialized;
    private bool _defeating;
    private float _defeatStartTime;
    private float _defeatDuration;
    private Vector3 _defeatFromPos;
    private Vector3 _defeatToPos;
    private Vector3 _defeatFromScale;
    private Rigidbody _rb;
    private Collider[] _colliders;

    public PlayerValue OwnerPlayerValue { get; private set; }

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _colliders = GetComponentsInChildren<Collider>();
        if (_rb != null)
        {
            // Non-kinematic Rigidbodies fight transform-based movement and cause jitter.
            // Kinematic lets us drive position cleanly via MovePosition.
            if (!_rb.isKinematic)
                _rb.isKinematic = true;
        }
    }

    public void Configure(
        float moveSharpness,
        float rotationSpeed,
        float scaleLerpSpeed,
        PlayerValue owner = null)
    {
        _moveSharpness = Mathf.Max(0.01f, moveSharpness);
        _rotationSpeed = Mathf.Max(0f, rotationSpeed);
        _scaleLerpSpeed = Mathf.Max(0f, scaleLerpSpeed);
        OwnerPlayerValue = owner;
        ConfigurePhysicsBody();
    }

    public void SnapTo(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        _targetPosition = position;
        _targetRotation = rotation;
        _targetScale = scale;
        transform.position = position;
        transform.rotation = rotation;
        transform.localScale = scale;
        if (_rb != null)
            _rb.position = position;
        _initialized = true;
    }

    public void SetTarget(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        if (_defeating) return;
        _targetPosition = position;
        _targetRotation = rotation;
        _targetScale = scale;
        if (!_initialized) SnapTo(position, rotation, scale);
    }

    public void BeginDefeat(Vector3 impactPoint, float duration)
    {
        if (_defeating) return;
        _defeating = true;
        _defeatStartTime = Time.time;
        _defeatDuration = Mathf.Max(0.05f, duration);
        _defeatFromPos = transform.position;
        _defeatFromScale = transform.localScale;

        Vector3 away = transform.position - impactPoint;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f) away = -transform.forward;
        _defeatToPos = _defeatFromPos + away.normalized * 0.25f + Vector3.up * 0.2f;

        for (int i = 0; i < _colliders.Length; i++) _colliders[i].enabled = false;

        if (_rb != null)
        {
            _rb.isKinematic = true;
        }
    }

    private void Update()
    {
        if (!_initialized) return;

        if (_defeating)
        {
            UpdateDefeat();
            return;
        }

        float moveLerp = 1f - Mathf.Exp(-_moveSharpness * Time.deltaTime);
        Vector3 nextPosition = Vector3.Lerp(transform.position, _targetPosition, moveLerp);

        transform.position = nextPosition;
        transform.rotation = Quaternion.Slerp(transform.rotation, _targetRotation, _rotationSpeed * Time.deltaTime);
        transform.localScale = Vector3.Lerp(transform.localScale, _targetScale, _scaleLerpSpeed * Time.deltaTime);
        if (_rb != null)
            _rb.position = nextPosition;
    }

    private void UpdateDefeat()
    {
        float t = Mathf.Clamp01((Time.time - _defeatStartTime) / _defeatDuration);
        float eased = t * t * (3f - 2f * t);
        transform.position = Vector3.Lerp(_defeatFromPos, _defeatToPos, eased);
        transform.localScale = Vector3.Lerp(_defeatFromScale, Vector3.zero, eased);
        if (t >= 1f) Destroy(gameObject);
    }

    private void ConfigurePhysicsBody()
    {
        if (_rb == null)
            return;

        _rb.isKinematic = true;
        _rb.useGravity = false;
        _rb.interpolation = RigidbodyInterpolation.Interpolate;
        // ContinuousSpeculative sweeps the kinematic body through triggers each frame so
        // fast-moving capsules can't tunnel past gate or segment trigger colliders.
        _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        _rb.constraints = RigidbodyConstraints.FreezeRotation;
    }
}
