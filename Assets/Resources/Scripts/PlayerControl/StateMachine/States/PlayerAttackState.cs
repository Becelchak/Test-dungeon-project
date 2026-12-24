using Unity.VisualScripting;
using UnityEngine;

public class PlayerAttackState : PlayerStateBase
{
    private IEquipmentService _equipment;
    private AttackDefinition _currentAttack;
    private float _attackTimer;
    private float _attackDuration;
    private bool _hasAttacked;
    private bool _isWeakAttack;
    private bool _idleReturnStarted;
    private float _attackMoveSpeedMultiplier = 0.5f;

    // Вариант ног фиксируется на весь замах: стоячая атака — полный клип
    // (широкий замах), атака в движении — ноги из locomotion (узкая).
    // Переключение только на старте атаки — без рывков посреди клипа.
    private const float LegsMoveThreshold = 0.1f;

    public PlayerAttackState(PlayerStateMachine stateMachine, IPlayerMovementService movementService, bool isWeakAttack = false)
        : base(stateMachine, movementService)
    {
        _equipment = ServiceLocator.Instance.GetService<IEquipmentService>();
        _isWeakAttack = isWeakAttack;
    }

    public override void Enter()
    {
        base.Enter();

        var weapon = _equipment.CurrentWeapon;
        if (weapon == null)
        {
            Debug.LogError("[PlayerAttackState] Нет текущего оружия!");
            _stateMachine.TransitionToState(new PlayerIdleState(_stateMachine, _movementService));
            return;
        }

        // 1. Выбирается атака (клип + тип + вес IK)
        _currentAttack = _stateMachine.playerAnimationController.TriggerRandomAttack(weapon);
        if (_currentAttack == null)
        {
            Debug.LogWarning("[PlayerAttackState] Нет валидной AttackDefinition — прерываем атаку");
            _stateMachine.TransitionToState(new PlayerIdleState(_stateMachine, _movementService));
            return;
        }

        // Проверка AimIKController
        if (_stateMachine.aimIKController == null)
        {
            Debug.LogError("[PlayerAttackState] AimIKController не назначен! Атака без IK.");
        }

        // Активация aim-слой для ОБЕИХ типов:
        // Slash — там работает pitch корпуса, Thrust — position/rotation IK.
        if (_stateMachine.aimIKController != null)
        {
            _stateMachine.aimIKController.SetAttackMode(_currentAttack);
            _stateMachine.aimIKController.SetAimActive(true);
            _stateMachine.aimIKController.SetAttackProgress(0f);
        }

        if (_stateMachine.weaponIKController != null)
            _stateMachine.weaponIKController.SetPose(WeaponIKController.WeaponPose.Attack, instantly: true);

        _stateMachine.CombatService.BeginMeleeSwing(_currentAttack, weapon, _isWeakAttack);

        _attackDuration = weapon.Stats.attackDuration * (_isWeakAttack ? weapon.Stats.weakAttackSpeedMultiplier : 1f);

        // AttackSpeed: 1 = норма, >1 — быстрее (навык Maelstorm и др.)
        var stats = _characterStatsService?.CurrentStats;
        if (stats != null && stats.AttackSpeed > 0.01f)
            _attackDuration /= stats.AttackSpeed;
        float nativeClipLength = _stateMachine.playerAnimationController.GetCurrentAttackClipLength();
        float calculatedSpeed = nativeClipLength / Mathf.Max(_attackDuration, 0.001f);

        _stateMachine.playerAnimator.SetFloat("AttackDuraction", calculatedSpeed);
        _stateMachine.playerAnimator.SetTrigger("Attack");
        _stateMachine.playerAnimator.SetInteger("WeaponType", (int)weapon.weaponType);
        _stateMachine.playerAnimator.SetBool("Block", false);

        // Звук замаха — только при реальном старте атаки (не на каждый ввод)
        ServiceLocator.Instance.GetService<IAudioService>()?.Play("weapon_swing");

        // Ноги: вариант выбирается один раз по вводу на старте атаки
        // и держится до конца замаха — mid-swing переключений нет
        float moveMag = _inputService.GetMovementInput().magnitude;
        _stateMachine.playerAnimationController.SetLegsLayerWeight(
            moveMag > LegsMoveThreshold ? 1f : 0f);

        _attackTimer = 0f;
        _hasAttacked = false;
        _idleReturnStarted = false;
    }

    public override void Update()
    {
        _attackTimer += Time.deltaTime;

        // Пуш прогресса в AimIKController каждый кадр
        float progress = _attackDuration > 0.0001f
            ? Mathf.Clamp01(_attackTimer / _attackDuration)
            : 1f;
        _stateMachine.aimIKController.SetAttackProgress(progress);
        _stateMachine.CombatService.UpdateMeleeSwing(progress);

        // Сразу после окна импакта оружие начинает плавный возврат к idle-оффсетам —
        // «садится» в руку во время follow-through, не дожидаясь конца клипа
        if (!_idleReturnStarted && progress >= _currentAttack.ImpactEnd)
        {
            _idleReturnStarted = true;
            _stateMachine.weaponIKController?.BeginIdleReturn();
        }

        if (!_hasAttacked && _attackTimer > _attackDuration * 0.7f)
            _hasAttacked = true;

        if (_attackTimer >= _attackDuration)
        {
            Vector2 input = _inputService.GetMovementInput();
            if (input.magnitude > 0.1f)
                _stateMachine.TransitionToState(new PlayerMoveState(_stateMachine, _movementService, input));
            else
                _stateMachine.TransitionToState(new PlayerIdleState(_stateMachine, _movementService));
        }
    }

    public override void Exit()
    {
        base.Exit();

        var ikController = _stateMachine.weaponIKController;
        var weapon = _equipment.CurrentWeapon;
        var combatService = _stateMachine.CombatService;

        if (ikController != null && weapon != null)
        {
            if (combatService != null && combatService.IsBlocking)
                ikController.SetPose(WeaponIKController.WeaponPose.Block, instantly: true);
            else
                ikController.SetPose(WeaponIKController.WeaponPose.Idle, instantly: false);
        }

        _stateMachine.playerAnimator.SetBool("Block", combatService.IsBlocking);
        combatService.EndMeleeSwing();

        // Сброс IK-слоя атаки и веса слоя ног
        _stateMachine.aimIKController.SetAimActive(false);
        _stateMachine.aimIKController.SetAttackMode(null);
        _stateMachine.aimIKController.SetAttackProgress(0f);
        _stateMachine.playerAnimationController.SetLegsLayerWeight(0f);

        _currentAttack = null;
    }

    public override void HandleMovement(Vector3 direction)
    {
        _currentInput = direction;
        _movementService.UpdateMovementInput(direction);
        CallMove();
    }

    public override void HandleMoveInput(Vector3 direction)
    {
        _currentInput = direction;
        _movementService.UpdateMovementInput(direction);
        CallMove();
    }

    public override void HandleAttackInput()
    {

    }

    private void CallMove()
    {
        var stats = _characterStatsService?.CurrentStats;
        if (stats == null)
        {
            _movementService.SetMovement(0f, 0f);
            return;
        }

        float targetSpeed = _movementService.IsRunning ? stats.RunSpeed : stats.MoveSpeed;
        targetSpeed *= _attackMoveSpeedMultiplier;

        float acceleration = stats.Acceleration;
        _movementService.SetMovement(targetSpeed, acceleration);
    }
}