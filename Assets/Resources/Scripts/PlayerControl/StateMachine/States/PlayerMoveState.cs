using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

public class PlayerMoveState : PlayerStateBase
{
    private const float BLOCK_MOVE_MULTIPLIER = 0.8f;
    private float speedMove;
    private bool _isBlocking;

    public PlayerMoveState(PlayerStateMachine stateMachine, IPlayerMovementService movementService, Vector3 direction) : base(stateMachine, movementService)
    {}

    public override void Enter()
    {
        base.Enter();
        // Защита IK слоя от зависания
        _stateMachine.aimIKController?.SetAimActive(false);
        _stateMachine.aimIKController?.SetAttackMode(null);
        _isBlocking = _stateMachine.CombatService.IsBlocking;
        _stateMachine.playerAnimator.SetBool("Block", _isBlocking);
        speedMove = PlayerStats?.CurrentProfile?.speedMove ?? 0f;
        var cameraService = ServiceLocator.Instance?.GetService<ICameraService>();
        cameraService?.SetFollowMode();
        Vector2 input = InputService?.GetMovementInput() ?? Vector2.zero;
        MovementService?.UpdateMovementInput(input);
        if (MovementService != null) MovementService.IsRunning = false;
    }

    public override void Update()
    {
        base.Update();
    }

    public override void FixedUpdate()
    {
        base.FixedUpdate();
        CallMove();
    }

    public void CallMove()
    {
        var stats = _characterStatsService?.CurrentStats;
        if (stats == null)
        {
            _movementService.SetMovement(0f, 0f);
            return;
        }

        float targetSpeed = _movementService.IsRunning ? stats.RunSpeed : stats.MoveSpeed;
        if (_isBlocking)
            targetSpeed *= BLOCK_MOVE_MULTIPLIER;
        float acceleration = stats.Acceleration;

        _movementService.SetMovement(targetSpeed, acceleration);
    }

    public override void HandleMoveInput(Vector3 direction)
    {

        _currentInput = Vector3.Lerp(_currentInput, 
            direction, 
            _playerStats.CurrentProfile.acceleration * Time.deltaTime);
        _movementService.UpdateMovementInput(direction);
        CallMove();

        if (direction.magnitude < 0.1f && !_stateMachine.playerAnimator.GetBool("Dodge"))
        {
            var idleState = new PlayerIdleState(_stateMachine, _movementService);
            _stateMachine.TransitionToState(idleState);
        }
    }

    public override void HandleJumpInput(Vector3 direction)
    {
        if (_movementService.CheckGround()) // можно прыгать только с земли
        {
            var jumpState = new PlayerJumpState(_stateMachine, _movementService, direction);
            _stateMachine.TransitionToState(jumpState);
        }
    }

    public override void HandleSprintInput(bool sprintInpitPressed)
    {
        _movementService.IsRunning = sprintInpitPressed;
    }

    public override void HandleBlockInput(bool isBlocking)
    {
        _isBlocking = isBlocking;
        _stateMachine.playerAnimator.SetBool("Block", isBlocking);
        CallMove();
    }

    public override void HandleInteractionInput()
    {
        Debug.Log("MOVE INTERACT");
        _stateMachine.interactor.TryInteract();
    }

    public override void HandleMovement(Vector3 direction)
    {
        if (_stateMachine.playerAnimator.GetBool("Dodge"))
        {
            Debug.Log($"Input {_currentInput}");
            _movementService.UpdateMovementInput(_currentInput);
            CallMove();
            return;
        }

        _currentInput = direction;
        _movementService.UpdateMovementInput(direction);

        if (direction.magnitude > 0.1f)
        {
            CallMove();
            TryRegenerateStamina();
        }
        else
        {
            var idleState = new PlayerIdleState(_stateMachine, _movementService);
            _stateMachine.TransitionToState(idleState);
        }
    }

    public override void HandleDodgeInput(Vector3 direction)
    {
        _currentInput = Vector3.Lerp(_currentInput,
        direction,
        _playerStats.CurrentProfile.acceleration * Time.deltaTime);
        _stateMachine.playerAnimator.SetBool("Dodge", true);
        _playerStats.ModifyStamina((int)-_playerStats.CurrentProfile.dodgeCost);
        _stateMachine.CombatService.SetGodMode(true);


        _movementService.UpdateMovementInput(direction);
        CallMove();

        if (direction.magnitude < 0.1f && !_stateMachine.playerAnimator.GetBool("Dodge"))
        {
            var idleState = new PlayerIdleState(_stateMachine, _movementService);
            _stateMachine.TransitionToState(idleState);
        }
    }

    public override void HandleAttackInput()
    {
        var combatService = _stateMachine.CombatService;
        if (combatService == null || combatService.IsDead) return;

        if (combatService.TryStartAttack(out bool isWeakAttack))
        {
            var attackState = new PlayerAttackState(_stateMachine, _movementService, isWeakAttack);
            _stateMachine.TransitionToState(attackState);
        }
    }

    public override void TryRegenerateStamina()
    {
        var profile = _playerStats.CurrentProfile;
        if (profile == null || profile.stamina >= profile.maxStamina)
            return;

        profile.staminaRegenAccumulation += Time.deltaTime * (profile.staminaRegenRate * 0.55f);
        if (profile.staminaRegenAccumulation >= 1)
        {
            _playerStats.ModifyStamina(profile.staminaRegenAccumulation);
            profile.staminaRegenAccumulation = 0;
        }
    }
}
