using EventBusSystem;
using System;
using UnityEngine;

/// <summary>
/// Базовый абстрактный класс для всех состояний игрока
/// </summary>
public abstract class PlayerStateBase : MonoBehaviour
{
    protected PlayerStateMachine _stateMachine;
    protected IPlayerMovementService _movementService;
    protected PlayerProfileService _playerStats;
    protected IInputService _inputService;
    protected ICharacterStatsCalculator _characterStatsService;
    protected Vector3 _currentInput;
    protected PlayerAnimationController _animationController;

    protected float _timeEnteredState;

    /// <summary>
    /// Ленивая перерегистрация сервисов: при смене сцены состояние
    /// может создаться до того, как сервисы новой сцены зарегистрировались.
    /// </summary>
    protected IInputService InputService =>
        _inputService ??= ServiceLocator.Instance?.GetService<IInputService>();
    protected IPlayerMovementService MovementService =>
        _movementService ??= ServiceLocator.Instance?.GetService<IPlayerMovementService>();
    protected PlayerProfileService PlayerStats =>
        _playerStats ??= ServiceLocator.Instance?.GetService<IPlayerProfileService>() as PlayerProfileService;
    protected ICharacterStatsCalculator CharacterStats =>
        _characterStatsService ??= ServiceLocator.Instance?.GetService<ICharacterStatsCalculator>();

    public PlayerStateBase(PlayerStateMachine stateMachine, IPlayerMovementService movementService)
    {
        _stateMachine = stateMachine ?? throw new ArgumentNullException(nameof(stateMachine));
        _movementService = movementService ?? ServiceLocator.Instance?.GetService<IPlayerMovementService>();
        _inputService = ServiceLocator.Instance?.GetService<IInputService>();
        _playerStats = ServiceLocator.Instance?.GetService<IPlayerProfileService>() as PlayerProfileService;
        _characterStatsService = ServiceLocator.Instance?.GetService<ICharacterStatsCalculator>();
    }

    /// <summary>
    /// Повторное получение сервисов, если на момент создания состояния
    /// они ещё не были зарегистрированы (переход между сценами).
    /// Вызывается из Enter() — до любой логики состояния.
    /// </summary>
    protected void EnsureServices()
    {
        var locator = ServiceLocator.Instance;
        if (locator == null) return;
        _inputService ??= locator.GetService<IInputService>();
        _movementService ??= locator.GetService<IPlayerMovementService>();
        _playerStats ??= locator.GetService<IPlayerProfileService>() as PlayerProfileService;
        _characterStatsService ??= locator.GetService<ICharacterStatsCalculator>();
    }

    public virtual void Enter()
    {
        EnsureServices();
        _timeEnteredState = Time.time;
        Debug.Log($"Вошли в состояние: {GetType().Name}");

        EventBus.RaiseEvent<IPlayerStateSubscriber>(s => s.OnPlayerStateChanged(GetType().Name));
    }
    public virtual void Exit()
    {
        Debug.Log($"Вышли из состояния: {GetType().Name}");
    }

    public virtual void Update() { }

    public virtual void FixedUpdate() { }

    public virtual void HandleMoveInput(Vector3 direction) { }
    public virtual void HandleAttackInput() { }
    //public virtual void HandleInteractInput() { }

    public virtual void HandleJumpInput(Vector3 direction) { }
    public virtual void HandleDodgeInput(Vector3 direction) { }
    public virtual void HandleSprintInput(bool inputPressed) { }
    public virtual void HandleBlockInput(bool isBlocking) { }
    public virtual void HandleParryInput() { }
    public virtual void HandleMovement(Vector3 direction) { }
    public virtual void HandleInteractionInput() { }
    public virtual void TryRegenerateStamina() { }
}