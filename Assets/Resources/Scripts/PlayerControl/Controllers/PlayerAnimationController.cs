using System.Collections;
using UnityEngine;

public class PlayerAnimationController : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private PlayerMovementService movement;
    [SerializeField] private float walkSpeed = 4f;
    [SerializeField] private float runSpeed = 8f;
    private PlayerProfileService playerProfile;
    private CharacterRotator characterRotator;

    private IEquipmentService equipment;
    private WeaponData currentWeapon;
    private AnimatorOverrideController overrideController;

    private bool isRunning;

    private ICharacterStatsCalculator _characterStatsService;

    public IEquipmentService EquipmentService => equipment;

    private void Start()
    {
        playerProfile = (PlayerProfileService) ServiceLocator.Instance.GetService<IPlayerProfileService>();
        _characterStatsService = ServiceLocator.Instance.GetService<ICharacterStatsCalculator>();

        var stats = _characterStatsService?.CurrentStats;
        walkSpeed = stats?.MoveSpeed ?? playerProfile.CurrentProfile.speedMove;
        runSpeed = stats?.RunSpeed ?? playerProfile.CurrentProfile.speedRun;

        characterRotator = GetComponent<CharacterRotator>();
        equipment = (EquipmentService) ServiceLocator.Instance.GetService<IEquipmentService>();
        equipment.OnWeaponChanged += OnWeaponChanged;
        equipment.OnShieldChanged += OnShieldChanged;
        OnWeaponChanged(equipment.CurrentWeapon);
    }

    private void OnDestroy()
    {
        if (equipment != null)
        {
            equipment.OnWeaponChanged -= OnWeaponChanged;
            equipment.OnShieldChanged -= OnShieldChanged;
        }
    }

    private void FixedUpdate()
    {
        isRunning = movement._currentSpeed > walkSpeed;
        Vector2 localInput = movement.GetLocalMovementInput(characterRotator.rotationModel);
        float maxSpeed = isRunning ? runSpeed : walkSpeed;
        float forward = Mathf.Clamp(localInput.y / maxSpeed, -1f, 1f);
        float right = Mathf.Clamp(localInput.x / maxSpeed, -1f, 1f);

        animator.SetFloat("ForwardVelocity", forward);
        animator.SetFloat("RightVelocity", right);
        animator.SetFloat("Speed", Mathf.Clamp01(movement._currentSpeed / runSpeed));
    }

    private void OnWeaponChanged(WeaponData weapon)
    {
        overrideController = animator.runtimeAnimatorController as AnimatorOverrideController ;
        if (overrideController == null)
        {
            overrideController = new AnimatorOverrideController(animator.runtimeAnimatorController);
            animator.runtimeAnimatorController = overrideController;
        }
        TriggerRandomAttack(weapon);
        RefreshBlockAnimation();
        RefreshParryAnimation();
        RefreshHitAnimation();
        RefreshDeathAnimation();

        currentWeapon = weapon;
        animator.SetFloat("WeaponType", (int)weapon.weaponType);
        Debug.Log($"Текущее оружие {currentWeapon}");
    }

    private void OnShieldChanged(WeaponData shield)
    {
        RefreshBlockAnimation();
        RefreshParryAnimation();
    }

    /// <summary>
    /// Подменяет клип блока: щит (если активен), иначе активное оружие.
    /// </summary>
    private void RefreshBlockAnimation()
    {
        if (overrideController == null || equipment == null)
            return;

        Debug.Log($"{overrideController["Base_Block"].name}");
        var blocker = GetActiveBlocker();
        if (blocker != null && blocker.blockAnimationClip != null)
            overrideController["Base_Block"] = blocker.blockAnimationClip;
        Debug.Log($"{overrideController["Base_Block"].name}");
    }

    /// <summary>
    /// Подменяет клип парирования: щит (если активен), иначе активное оружие.
    /// </summary>
    private void RefreshParryAnimation()
    {
        if (overrideController == null || equipment == null)
            return;

        var blocker = GetActiveBlocker();
        if (blocker != null && blocker.parryAnimationClip != null)
            overrideController["Base_Parry"] = blocker.parryAnimationClip;
    }

    private WeaponData GetActiveBlocker()
    {
        var shield = equipment.CurrentShield;
        var weapon = equipment.CurrentWeapon;
        return (shield != null && weapon != null && weapon.handling != WeaponHandling.BothHands)
            ? shield
            : weapon;
    }

    /// <summary>
    /// Подменяет клип получения урона: щит (если активен), иначе активное оружие.
    /// </summary>
    private void RefreshHitAnimation()
    {
        if (overrideController == null || equipment == null)
            return;

        var blocker = GetActiveBlocker();
        if (blocker != null && blocker.hitAnimationClip != null)
            overrideController["Base_Hit"] = blocker.hitAnimationClip;
    }

    /// <summary>
    /// Подменяет клип смерти текущим оружием.
    /// </summary>
    private void RefreshDeathAnimation()
    {
        if (overrideController == null || equipment == null)
            return;

        var weapon = equipment.CurrentWeapon;
        if (weapon != null && weapon.deathAnimationClip != null)
            overrideController["Base_Death"] = weapon.deathAnimationClip;
    }

    /// <summary>
    /// Проигрывает анимацию получения урона.
    /// </summary>
    public void PlayHitAnimation()
    {
        if (animator == null)
            return;
        RefreshHitAnimation();
        animator.SetTrigger("GetHit");
    }

    /// <summary>
    /// Проигрывает триггер анимации парирования.
    /// </summary>
    public void TriggerParry()
    {
        if (animator != null)
            animator.SetTrigger("Parry");
    }

    /// <summary>
    /// Проигрывает анимацию смерти.
    /// </summary>
    public void TriggerDeath()
    {
        if (animator == null)
            return;
        RefreshDeathAnimation();

        // Сбрасываем триггер получения урона, чтобы он не перехватил переход в смерть
        animator.ResetTrigger("GetHit");
        animator.SetBool("IsAlive", false);
        animator.SetTrigger("Death");
    }

    /// <summary>
    /// Выбирает случайную атаку из WeaponData.attacks, подменяет Base_Attack,
    /// возвращает AttackDefinition (для SetAttackMode).
    /// </summary>
    public AttackDefinition TriggerRandomAttack(WeaponData weapon)
    {
        // Приоритет — атаки активной боевой стойки, иначе базовые WeaponData.attacks
        var stance = equipment?.ActiveStance;
        var attacks = (stance != null && stance.attacks != null && stance.attacks.Count > 0)
            ? stance.attacks
            : weapon?.attacks;

        if (weapon == null || attacks == null || attacks.Count == 0)
        {
            Debug.LogWarning($"[PlayerAnimationController] У оружия нет атак: {weapon?.name}");
            return null;
        }

        int randomIndex = Random.Range(0, attacks.Count);
        var attack = attacks[randomIndex];

        if (attack == null || attack.clip == null)
        {
            Debug.LogWarning($"[PlayerAnimationController] Атака без клипа у {weapon.name}");
            return null;
        }

        overrideController["Base_Attack"] = attack.clip;
        return attack;
    }

    public float GetCurrentAttackClipLength()
    {
        AnimatorOverrideController overrideController = animator.runtimeAnimatorController as AnimatorOverrideController;
        if (overrideController != null)
        {
            AnimationClip clip = overrideController["Base_Attack"];
            if (clip != null) return clip.length;
        }
        return 1f;
    }

    public float GetCurrentParryClipLength()
    {
        AnimatorOverrideController overrideController = animator.runtimeAnimatorController as AnimatorOverrideController;
        if (overrideController != null)
        {
            AnimationClip clip = overrideController["Base_Parry"];
            if (clip != null) return clip.length;
        }
        return 1f;
    }

    public float GetCurrentDodgeClipLenght()
    {
        AnimatorOverrideController overrideController = animator.runtimeAnimatorController as AnimatorOverrideController;
        if (overrideController != null)
        {
            AnimationClip clip = overrideController["Dodge"];
            if (clip != null) return clip.length;
        }
        return 1f;
    }

    /// <summary>
    /// Включает или выключает анимацию блока.
    /// </summary>
    public void SetBlocking(bool isBlocking)
    {
        if (animator == null)
            return;
        animator.SetBool("Block", isBlocking);
        

    }

    /// <summary>
    /// Проигрывает триггер анимации подбора предмета.
    /// </summary>
    public void TriggerPickup()
    {
        if (animator != null)
            animator.SetTrigger("Pickup");
    }
    public IEnumerator DodgeInvincibleWindow(IPlayerCombatService combat)
    {
        var delay = GetCurrentDodgeClipLenght();
        yield return new WaitForSeconds(delay);
        combat.SetGodMode(false);
        animator.SetBool("Dodge", false);
        Debug.Log($"GodMove in Cor {combat.IsGodMode}");
    }
}