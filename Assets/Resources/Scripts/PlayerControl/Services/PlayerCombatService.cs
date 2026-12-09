using EventBusSystem;
using System;
using UnityEngine;
using static Unity.VisualScripting.Member;

/// <summary>
/// Реализация боевого сервиса игрока. Управляет блоком, идеальным блоком и получением урона.
/// </summary>
public class PlayerCombatService : BaseService, IPlayerCombatService
{
    public bool IsBlocking { get; private set; }
    public float BlockStartTime { get; private set; }

    public bool IsParrying { get; private set; }
    public float ParryStartTime { get; private set; }
    public float ParryWindow { get; private set; }
    public bool IsDead { get; private set; }
    public bool IsGodMode { get; set; }

    private IPlayerProfileService _profileService;
    private IEquipmentService _equipmentService;
    private ICharacterStatsCalculator _characterStatsCalculator;
    private IAudioService _audioService;
    private IMusicService _musicService;
    private WeaponIKController _weaponIKController;
    private Animator _animatorController;
    private PlayerAnimationController _playerAnimationController;

    private IPlayerProfileService ProfileService => _profileService ??= ServiceLocator.Instance.GetService<IPlayerProfileService>();
    private IEquipmentService EquipmentService => _equipmentService ??= ServiceLocator.Instance.GetService<IEquipmentService>();
    private IAudioService AudioService => _audioService ??= ServiceLocator.Instance.GetService<IAudioService>();
    private IMusicService MusicService => _musicService ??= ServiceLocator.Instance.GetService<IMusicService>();
    private ICharacterStatsCalculator CharacterStatsCalculator => _characterStatsCalculator ??= ServiceLocator.Instance.GetService<ICharacterStatsCalculator>();
    private WeaponIKController WeaponIK => _weaponIKController ??= UnityEngine.Object.FindObjectOfType<WeaponIKController>();
    private Animator PlayerAnimator => WeaponIK?.PlayerAnimator;
    private PlayerAnimationController PlayerAnimController => _playerAnimationController ??= WeaponIK?.GetComponent<PlayerAnimationController>();

    protected override Type GetServiceType() => typeof(IPlayerCombatService);

    public void SetBlocking(bool isBlocking)
    {
        IsBlocking = isBlocking;
        if (isBlocking)
            BlockStartTime = Time.time;
    }

    /// <summary>
    /// Пытается начать парирование. Снимает стамину и открывает короткое окно,
    /// в течение которого полученный урон будет парирован.
    /// </summary>
    /// <returns>true, если парирование удалось начать.</returns>
    public bool TryStartParry()
    {
        if(!CharacterStatsCalculator.HasCapability(ModifierTarget.Capability_Parry))
        {
            Debug.LogWarning("[PlayerCombatService] Вы не умеете парировать!.");
            return false;
        }
        var blocker = GetActiveBlocker() as WeaponData;
        float cost = blocker?.Stats?.parryStaminaCost ?? 0f;
        float window = blocker?.Stats?.parryWindow ?? 0.2f;

        if (ProfileService?.CurrentProfile == null)
            return false;

        if (ProfileService.CurrentProfile.stamina < cost && !IsGodMode)
        {
            Debug.Log("[PlayerCombatService] Недостаточно стамины для парирования.");
            return false;
        }

        ProfileService.ModifyStamina(-Mathf.RoundToInt(cost));
        IsParrying = true;
        ParryStartTime = Time.time;
        ParryWindow = window;
        Debug.Log($"[PlayerCombatService] Парирование ({blocker?.displayName ?? "без оружия"})! Потрачено {cost} стамины, окно {window} сек.");
        return true;
    }

    public void ApplyDamage(DamageInfo damageInfo)
    {
        int damage = Mathf.RoundToInt(damageInfo.FinalDamage);
        if (damage <= 0 || IsDead) return;
        if (IsGodMode)
        {
            Debug.Log("[PlayerCombatService] GodMode: урон игнорирован.");
            return;
        }

        int finalDamage = damage;
        GameObject source = damageInfo.Attacker != null ? damageInfo.Attacker.gameObject : null;

        // Сначала проверяем парирование — оно приоритетнее и имеет меньшее окно
        if (IsParrying && Time.time - ParryStartTime <= ParryWindow)
        {
            IsParrying = false;
            Debug.Log("[PlayerCombatService] Парирование успешно! Урон нивелирован.");
            var playerRoot = WeaponIK != null ? WeaponIK.gameObject : gameObject;
            EventBus.RaiseEvent<IParryEventSubscriber>(x => x.OnParryEvent(new ParrySuccessEvent(playerRoot, source)));
            return;
        }

        if (IsBlocking)
        {
            CalculateBLockDamage(damage, damageInfo, source, ref finalDamage);
        }

        if (finalDamage > 0)
        {
            ProfileService?.ModifyHealth(-finalDamage);
            Debug.Log($"[PlayerCombatService] Игрок получил урон: {finalDamage}. Текущее здоровье {ProfileService.CurrentProfile.health}");

            // Звук получения урона + сигнал боевой активности для музыки
            var playerPos = WeaponIK != null ? WeaponIK.transform.position : transform.position;
            AudioService.PlayAt("player_hurt", playerPos);
            MusicService.NotifyCombatActivity();

            if (ProfileService.CurrentProfile.health <= 0)
            {
                Die(source);
                return;
            }

            PlayerAnimController?.PlayHitAnimation();
        }
    }

    private void CalculateBLockDamage(int damage, DamageInfo damageInfo, GameObject source, ref int finalDamage)
    {
        var blocker = GetActiveBlocker() as WeaponData;
        float window = blocker?.Stats?.perfectBlockWindow ?? 0.5f;
        float reduction = blocker?.Stats?.blockDamageReduction ?? 0.5f;
        float currentDamage = damage;

        // Проверка, была ли атака заблокирована щитом (направленный блок)
        if (!damageInfo.WasBlocked)
        {
            Debug.Log($"[PlayerCombatService] Атака не попала в щит! Блок не сработал.");
        }
        else if (Time.time - BlockStartTime <= window && CharacterStatsCalculator.HasCapability(ModifierTarget.Capability_PerfectBlock))
        {
            finalDamage = 0;
            Debug.Log($"[PlayerCombatService] Идеальный блок ({blocker?.displayName ?? "без оружия"})! Урон полностью нивелирован.");
            EventBus.RaiseEvent<IPerfectBlockEventSubscriber>(
                s => s.OnPerfectBlock(new PerfectBlockEvent(source, blocker))
            );
        }
        else
        {
            // Проценты поглощения
            var blockPercent = CharacterStatsCalculator.CurrentStats.BlockPercent;
            currentDamage *= (1f - blockPercent);

            // Плоское поглощение
            var blockFlat = CharacterStatsCalculator.CurrentStats.BlockFlat;
            currentDamage -= blockFlat;
            currentDamage = Math.Max(currentDamage, 0 );

            finalDamage = Mathf.RoundToInt(currentDamage * (1f - Mathf.Clamp01(reduction)));
            // Гарант того, что урон не будет полностью нивелирован
            finalDamage = Math.Max(finalDamage, 1);
            Debug.Log($"[PlayerCombatService] Обычный блок ({blocker?.displayName ?? "без оружия"}). Урон снижен с {damage} до {finalDamage}.");
        }
    }

    private void Die(GameObject source = null)
    {
        if (IsDead) return;
        IsDead = true;

        PlayerAnimController?.TriggerDeath();
        EventBus.RaiseEvent<IPlayerDiedEventSubscriber>(
            s => s.OnPlayerDied(new PlayerDiedEvent(Vector3.zero))
        );
        Debug.Log("[PlayerCombatService] Игрок погиб.");
    }

    public bool TryStartAttack(out bool isWeakAttack)
    {
        isWeakAttack = false;
        if (IsDead) return false;

        var weapon = EquipmentService.CurrentWeapon;
        float cost = weapon?.Stats?.attackStaminaCost ?? 0f;
        float stamina = ProfileService?.CurrentProfile?.stamina ?? 0;

        if (stamina >= cost)
        {
            ProfileService?.ModifyStamina(-Mathf.RoundToInt(cost));
            return true;
        }

        // Не хватает стамины: слабая атака
        if (stamina > 0)
            ProfileService?.ModifyStamina(-stamina);

        isWeakAttack = true;
        return true;
    }

    public void Revive()
    {
        IsDead = false;
        if (ProfileService?.CurrentProfile != null)
        {
            ProfileService.ModifyHealth(ProfileService.CurrentProfile.maxHealth);
            ProfileService.ModifyStamina(ProfileService.CurrentProfile.maxStamina);
        }
        Debug.Log("[PlayerCombatService] Игрок воскрешён.");
    }

    public void SetWeaponDamageSource(bool isAttack, bool isWeakAttack = false)
    {
        var source = WeaponIK?.CurrentWeaponDamageSource;
        var playerStats = CharacterStatsCalculator.CurrentStats;
        source.BaseDamage = playerStats.AttackDamage;
        if (source == null)
        {
            Debug.LogWarning("[PlayerCombatService] Не найден WeaponDamageSource на текущем runtime-оружии. Убедись, что на префабе оружия есть компонент WeaponDamageSource с триггер-коллайдером.");
            return;
        }

        var weapon = EquipmentService.CurrentWeapon;
        float multiplier = 1f + playerStats.OutgoingDamagePercent;
        switch (weapon.handling)
        {
            case WeaponHandling.RightHand:
            case WeaponHandling.LeftHand:
                source.BaseDamage += playerStats.OneHandDamage;
                break;
            case WeaponHandling.BothHands:
                source.BaseDamage += playerStats.TwoHandDamage;
                break;
            case WeaponHandling.OffHand:
                // Безоружным?
                //source.BaseDamage += playerStats.TrowDamage;
                break;
        }
        switch (source.DamageType)
        {
            case DamageType.Slashing:
                multiplier += playerStats.SlashDamageModifier;
                break;
            case DamageType.Piercing:
                multiplier += playerStats.PierceDamageModifier;
                break;
            case DamageType.Blunt:
                multiplier += playerStats.BluntDamageModifier;
                break;
        }
        if (weapon != null && weapon.Stats != null)
        {
            float damage = weapon.Stats.damage;
            if (isWeakAttack)
                multiplier *= weapon.Stats.weakAttackDamageMultiplier + playerStats.LowStaminaOutgoingDamagePercent;
        }

        if (isAttack)
            source.ResetHits();

        source.IsActive = isAttack;

        source.BaseDamage = source.BaseDamage * multiplier + playerStats.OutgoingDamageFlat;
    }

    /// <summary>
    /// Возвращает предмет, которым сейчас выполняется блок: щит (если экипирован и совместим с оружием),
    /// иначе активное оружие.
    /// </summary>
    private ItemData GetActiveBlocker()
    {
        var shield = EquipmentService?.CurrentShield;
        var weapon = EquipmentService?.CurrentWeapon;

        // Щит активен только с одноручным оружием
        if (shield != null && weapon != null && weapon.handling != WeaponHandling.BothHands)
            return shield;

        return weapon;
    }

    public void SetGodMode(bool isGodMode)
    {
        IsGodMode = isGodMode;
    }
}
