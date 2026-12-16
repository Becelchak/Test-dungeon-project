using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovementService : BaseService, IPlayerMovementService
{

    [Header("НАСТРОЙКИ ПРЫЖКА")]
    // Перенести в модель игрока
    [SerializeField] private float jumpForce = 8f;
    [SerializeField] private float groundCheckDistance = 0.2f;
    [SerializeField] private LayerMask groundLayer;
    [SerializeField] private float gravity = -9.81f;
    private bool _jumpRequested;

    [Header("ССЫЛКИ")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private GameObject playerObject;
    [SerializeField] private Transform hips;

    private Vector3 moveDuraction;
    public CharacterController charController { get; set; }
    private IPlayerProfileService playerProfileService;

    private Vector3 _currentInput;
    private Vector2 _rawInput;
    private Vector3 _moveDirection;
    private Vector3 _lookDirection;
    public Vector3 LookDirection
    {
        get { return _lookDirection; }
        set { _lookDirection = value; }
    }

    private Vector3 _currentVelocity;
    public float _verticalVelocity
    { get; private set; }
    private Vector3 _horizontalMove;

    private bool _isGrounded;
    private bool _isMoving;
    private bool _isRunning;

    private readonly FootstepEmitter _footsteps = new FootstepEmitter();
    private PlayerStateMachine _stateMachine;
    private float _runSpeedReference = 7f;

    public Transform Hips 
    {
        get { return hips; }
        set { hips = value; }
    }

    private float _internalSpeed;
    public float _currentSpeed
    {
        get { return _internalSpeed; }
        set { _internalSpeed = value < 0 ? 0 : value; }
    }
    public Vector3 MoveDirection
    {
        get { return _moveDirection; }
        set { _moveDirection = value; }
    }

    private ICharacterStatsCalculator _characterStatsService;

    public bool IsRunning { get => _isRunning; set 
        {
            _isRunning = value;
        } 
    }

    protected override void Awake()
    {
        base.Awake();
    }

    public void Initialize()
    {
        charController = playerObject.GetComponent<CharacterController>();

        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }

        var input = ServiceLocator.Instance.GetService<IInputService>();
        input?.EnableAllInput();

        _stateMachine = playerObject.GetComponentInParent<PlayerStateMachine>();
        if (_stateMachine == null)
            _stateMachine = FindObjectOfType<PlayerStateMachine>();
    }

    public void Start()
    {
        playerProfileService = ServiceLocator.Instance.GetService<IPlayerProfileService>();
        _characterStatsService = ServiceLocator.Instance.GetService<ICharacterStatsCalculator>();
        jumpForce = _characterStatsService?.CurrentStats?.JumpForce ?? playerProfileService.CurrentProfile.jumpForce;
        _runSpeedReference = _characterStatsService?.CurrentStats?.RunSpeed
            ?? playerProfileService.CurrentProfile.speedRun;
    }

    public void Jump()
    {
        _jumpRequested = true;
    }

    public void StartRun()
    {
    }

    public void StopRun()
    {

    }

    public void StopMovement()
    {
        moveDuraction = Vector3.zero;
        _currentSpeed = 0;
        _horizontalMove = Vector3.zero;
        _verticalVelocity = 0;
    }

    public void UpdateLookDirection(Vector3 direction)
    {
        if (direction.magnitude > 0.01f)
            _lookDirection = direction.normalized;
    }

    public Vector2 GetLocalMovementInput(Transform reference)
    {
        Vector3 worldDir = _moveDirection;
        Vector3 localDir = reference.InverseTransformDirection(worldDir);
        return new Vector2(localDir.x, localDir.z);
    }

    public void SetMovement(float targetSpeed, float acceleration)
    {
        if (_moveDirection.magnitude > 0.01f)
        {
            var tempSpeed = Mathf.MoveTowards(_currentSpeed, targetSpeed, acceleration * Time.fixedDeltaTime);
            _currentSpeed = tempSpeed;
        }
        else
        {
            _currentSpeed = 0;
        }

        _horizontalMove = _moveDirection * _currentSpeed;
    }

    public void FixedUpdate()
    {
        // Гравитация по умолчанию
        _isGrounded = charController.isGrounded;
        if (_isGrounded && _verticalVelocity < 0)
            _verticalVelocity = -2f; // небольшое прижатие к земле

        if (_jumpRequested && _isGrounded)
        {
            _verticalVelocity = Mathf.Sqrt(jumpForce * -2f * gravity);
            _jumpRequested = false;
        }
        _verticalVelocity += gravity * Time.fixedDeltaTime;
        Vector3 finalMove = (_horizontalMove + Vector3.up * _verticalVelocity) * Time.fixedDeltaTime;
        charController.Move(finalMove);

        // Звуки шагов: только на земле, в состоянии движения и при реальном перемещении
        bool canStep = _isGrounded
            && _currentSpeed > _footsteps.minSpeed
            && _moveDirection.sqrMagnitude > 0.001f
            && (_stateMachine == null || _stateMachine.CurrentState is PlayerMoveState);
        _footsteps.Update(transform.position, _currentSpeed, _runSpeedReference * 1.75f,
            canStep, playerObject.transform);
    }

    protected override Type GetServiceType() => typeof(IPlayerMovementService);

    public void UpdateMovementInput(Vector2 input)
    {
        _rawInput = input;
        CalculateMovementDirection();
    }

    public void CalculateMovementDirection()
    {
        // Камера могла быть недоступна в момент Initialize (смена сцены)
        if (playerCamera == null)
            playerCamera = Camera.main;
        if (playerCamera == null)
        {
            _moveDirection = Vector3.zero;
            return;
        }

        Vector3 cameraForward = playerCamera.transform.forward;
        Vector3 cameraRight = playerCamera.transform.right;

        cameraForward.y = 0f;
        cameraRight.y = 0f;
        cameraForward.Normalize();
        cameraRight.Normalize();

        _moveDirection = (cameraForward * _rawInput.y + cameraRight * _rawInput.x).normalized;
    }

    public bool CheckGround()
    {
        RaycastHit hit;
        _isGrounded = Physics.Raycast(
            transform.position,
            Vector3.down,
            out hit,
            groundCheckDistance,
            groundLayer
        );

        Debug.DrawRay(transform.position, Vector3.down * groundCheckDistance,
            _isGrounded ? Color.green : Color.red);

        return _isGrounded;
    }

    public bool IsMoving()
    {
        return _currentInput.magnitude > 0.1f;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position + Vector3.down * groundCheckDistance, 0.2f);

        if (Application.isPlaying)
        {
            Gizmos.color = Color.blue;
            Gizmos.DrawRay(transform.position, _moveDirection * 2f);
        }
    }
}
