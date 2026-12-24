using EventBusSystem;
using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Реализация боевого сервиса игрока. Управляет блоком, идеальным блоком и получением урона.
/// </summary>
public class PlayerCombatService : BaseService, IPlayerCombatService
{
    [SerializeField] private bool isDebug;
    public bool IsDebug => isDebug;
    public bool IsBlocking { get; private set; }
    public float BlockStartTime { get; private set; }

    public bool IsParrying { get; private set; }
    public float ParryStartTime { get; private set; }
    public float ParryWindow { get; private set; }
    public bool IsDead { get; private set; }
    public bool IsGodMode { get; set; }

    // Nemesis: бонус к урону следующей атаки после парирования/идеального блока.
    // Сгорает при первой же атаке (без таймера).
    private bool _parryRipostePending;
    private bool _perfectBlockRipostePending;

    // ---- Rule-based melee swing (заменяет коллайдер оружия для персонажей) ----
    private AttackDefinition _swingAttack;
    private WeaponData _swingWeapon;
    private float _swingBaseDamage;
    private DamageType _swingDamageType;
    private float _swingRange;
    private float _swingArcDeg;
    private readonly HashSet<IDamageable> _swingHitTargets = new HashSet<IDamageable>();
    private readonly HashSet<HittableSurface> _swingHitSurfaces = new HashSet<HittableSurface>();
    private readonly Collider[] _swingHitBuffer = new Collider[32];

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
            _parryRipostePending = true;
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
            _perfectBlockRipostePending = true;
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

            // Стоимость блокирования урона (навык Stronghold снижает её на 50%)
            if (blocker is WeaponData blockerWeapon && blockerWeapon.Stats != null)
            {
                var stats = CharacterStatsCalculator?.CurrentStats;
                float blockCost = blockerWeapon.Stats.blockStaminaCost;
                if (stats != null)
                    blockCost *= Mathf.Max(0f, 1f + stats.StaminaDefenceCost);
                if (blockCost > 0f)
                    ProfileService?.ModifyStamina(-Mathf.RoundToInt(blockCost));
            }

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
        var playerStats = CharacterStatsCalculator?.CurrentStats;
        float cost = weapon?.Stats?.attackStaminaCost ?? 0f;

        // Модификаторы стоимости атаки (навык Acrobat и др.).
        // StaminaAttackCost/StaminaCostPercent — дробные модификаторы (напр. -0.25 = -25%).
        if (playerStats != null)
            cost *= Mathf.Max(0f, (1f + playerStats.StaminaAttackCost) * (1f + playerStats.StaminaCostPercent));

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
        if (source == null)
        {
            Debug.LogWarning("[PlayerCombatService] Не найден WeaponDamageSource на текущем runtime-оружии. Убедись, что на префабе оружия есть компонент WeaponDamageSource с триггер-коллайдером.");
            return;
        }

        ComputeMeleeDamage(EquipmentService?.CurrentWeapon, isWeakAttack,
            out float baseDamage, out DamageType damageType);
        source.BaseDamage = baseDamage;
        source.DamageType = damageType;

        if (isAttack)
            source.ResetHits();

        source.IsActive = isAttack;
    }

    /// <summary>
    /// Расчёт исходящего урона игрока: статы, тип оружия, стойка, тип урона,
    /// слабая атака, метательное оружие и riposte-бонус (Nemesis).
    /// Riposte-бонус сгорает при каждом вызове — вызывать ровно один раз на замах.
    /// </summary>
    private void ComputeMeleeDamage(WeaponData weapon, bool isWeakAttack,
        out float baseDamage, out DamageType damageType)
    {
        var playerStats = CharacterStatsCalculator?.CurrentStats;
        baseDamage = playerStats != null ? playerStats.AttackDamage : 0f;
        damageType = DamageType.True;
        float multiplier = playerStats != null ? 1f + playerStats.OutgoingDamagePercent : 1f;

        if (weapon != null)
        {
            switch (weapon.handling)
            {
                case WeaponHandling.RightHand:
                case WeaponHandling.LeftHand:
                    if (playerStats != null) baseDamage += playerStats.OneHandDamage;
                    break;
                case WeaponHandling.BothHands:
                    if (playerStats != null) baseDamage += playerStats.TwoHandDamage;
                    break;
                case WeaponHandling.OffHand:
                    break;
            }
            // Метательное оружие (навык Deathgrip): бонусный урон броска (TrowDamage — доля, напр. +0.20)
            if (weapon.isThrowable && playerStats != null)
                multiplier += playerStats.TrowDamage;
            // Тип урона от активной боевой стойки (если у оружия есть стойки)
            var stance = EquipmentService?.ActiveStance;
            if (stance != null)
                damageType = stance.damageType;
        }

        if (playerStats != null)
        {
            switch (damageType)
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
            if (isWeakAttack && weapon != null && weapon.Stats != null)
            {
                // LowStaminaOutgoingDamagePercent — доля снимаемого штрафа слабой атаки
                // (навык CorrectMove: -0.25 → штраф 50% снижается до 37.5%, итог 62.5% урона)
                float weakMult = weapon.Stats.weakAttackDamageMultiplier;
                float relief = Mathf.Clamp01(-playerStats.LowStaminaOutgoingDamagePercent);
                multiplier *= weakMult + (1f - weakMult) * relief;
            }
            // Nemesis: атака после парирования ×2, после идеального блока ×2.5.
            // Бонус одноразовый — сгорает на этой атаке.
            multiplier *= ConsumeRiposteMultiplier();
            baseDamage = baseDamage * multiplier + playerStats.OutgoingDamageFlat;
        }
    }

    /// <summary>
    /// Начало замаха: считает урон один раз, запоминает параметры атаки
    /// и включает коллайдер оружия только для поверхностей уровня.
    /// </summary>
    public void BeginMeleeSwing(AttackDefinition attack, WeaponData weapon, bool isWeakAttack)
    {
        _swingAttack = attack;
        _swingWeapon = weapon;
        _swingHitTargets.Clear();
        _swingHitSurfaces.Clear();
        ComputeMeleeDamage(weapon, isWeakAttack, out _swingBaseDamage, out _swingDamageType);
        _swingRange = weapon?.Stats?.range ?? 2f;
        _swingArcDeg = attack != null ? attack.hitArcAngle : 120f;

        // Коллайдер оружия не активируется: и персонажи, и поверхности уровня
        // обрабатываются rule-based проверкой в окне импакта (UpdateMeleeSwing)

        var pos = WeaponIK != null ? WeaponIK.transform.position : transform.position;
        var aiming = ServiceLocator.Instance.GetService<IAimingService>();
        Vector3 dir = aiming != null ? aiming.AimDirection : (WeaponIK != null ? WeaponIK.transform.forward : transform.forward);
        CombatDebugMarkers.SetSwingZone(pos + Vector3.up * 0.9f, _swingRange, _swingArcDeg, dir);
    }

    /// <summary>
    /// Тикает каждый кадр атаки с нормализованным прогрессом клипа (0..1).
    /// В окне импакта проверяет попадания по правилу: радиус + дуга + приоритет хитбокса.
    /// </summary>
    public void UpdateMeleeSwing(float normalizedProgress)
    {
        if (_swingAttack == null) return;
        if (!IsInImpactWindow(_swingAttack, normalizedProgress)) return;
        DoMeleeHitCheck();
    }

    /// <summary>Конец замаха: сброс состояния и отладочной зоны.</summary>
    public void EndMeleeSwing()
    {
        _swingAttack = null;
        _swingWeapon = null;
        _swingHitTargets.Clear();
        _swingHitSurfaces.Clear();
        CombatDebugMarkers.ClearSwingZone();

        var source = WeaponIK?.CurrentWeaponDamageSource;
        if (source != null) source.IsActive = false;
    }

    private static bool IsInImpactWindow(AttackDefinition attack, float t)
    {
        float start, end;
        if (attack.type == MeleeAttackType.Thrust)
        {
            start = attack.thrustImpactStart;
            end = attack.thrustImpactEnd;
        }
        else
        {
            start = attack.slashImpactStart;
            end = attack.slashImpactEnd;
        }
        return t >= start && t <= end;
    }

    /// <summary>
    /// Проверка попаданий в окне импакта: OverlapSphere радиуса оружия,
    /// фильтр по дистанции и дуге от направления прицела, приоритет хитбокса —
    /// прицеленный > торс (неточный прицел) > первый найденный.
    /// </summary>
    private void DoMeleeHitCheck()
    {
        var weaponIK = WeaponIK;
        if (weaponIK == null) return;

        Vector3 pos = weaponIK.transform.position;
        var aiming = ServiceLocator.Instance.GetService<IAimingService>();

        Vector3 aimDir = aiming != null ? aiming.AimDirection : weaponIK.transform.forward;
        aimDir.y = 0f;
        if (aimDir.sqrMagnitude < 0.001f) aimDir = weaponIK.transform.forward;
        aimDir.Normalize();

        Vector3 center = pos + Vector3.up * 0.9f;
        int count = Physics.OverlapSphereNonAlloc(center, _swingRange, _swingHitBuffer,
            ~0, QueryTriggerInteraction.Collide);
        Transform playerRoot = weaponIK.transform.root;
        Vector3 aimPoint = aiming != null ? aiming.AimPoint : (pos + aimDir * _swingRange);
        float maxDist = _swingRange + 0.2f;
        float halfArc = _swingArcDeg * 0.5f;

        for (int i = 0; i < count; i++)
        {
            var col = _swingHitBuffer[i];
            if (col == null) continue;

            // --- Персонажи (IDamageable): урон по правилу радиус+дуга+хитбокс ---
            var target = col.GetComponentInParent<IDamageable>();
            if (target != null && target.IsAlive)
            {
                Transform t = target.Transform;
                bool isSelf = t == playerRoot || t.IsChildOf(playerRoot) || playerRoot.IsChildOf(t);
                if (!isSelf && !_swingHitTargets.Contains(target))
                {
                    Vector3 toTarget = t.position - pos;
                    toTarget.y = 0f;
                    float dist = toTarget.magnitude;
                    bool inArc = _swingArcDeg >= 359f
                        || (dist > 0.001f && Vector3.Angle(aimDir, toTarget / dist) <= halfArc);
                    if (dist >= 0.001f && dist <= maxDist && inArc)
                    {
                        NpcHitbox hitbox = ResolveHitbox(target, aiming?.AimedHitbox, aimPoint);
                        Collider hbCol = hitbox != null ? hitbox.GetComponent<Collider>() : null;
                        Vector3 hitPoint = hbCol != null ? hbCol.ClosestPoint(aimPoint) : t.position + Vector3.up * 0.9f;

                        float hitMult = (hitbox != null ? hitbox.DamageMultiplier : 1f) * GetMeleeFalloff(_swingHitTargets.Count + 1);

                        var info = new DamageInfo
                        {
                            BaseDamage = _swingBaseDamage,
                            DamageMultiplier = hitMult,
                            DamageType = _swingDamageType,
                            Attacker = playerRoot,
                            HitboxType = hitbox != null ? hitbox.HitboxType : HitboxType.Torso,
                            HitPoint = hitPoint,
                        };
                        target.ApplyDamage(info);
                        _swingHitTargets.Add(target);

                        // Звук попадания — тот же cue-id, что был в WeaponDamageSource
                        AudioService?.PlayAt("combat_hit", hitPoint);

                        CombatDebugMarkers.AddHit(hitPoint, Color.red,
                            $"HIT {target.Transform.name} | {_swingBaseDamage * hitMult:F0} {_swingDamageType} | {(hitbox != null ? hitbox.HitboxType.ToString() : "?")} | {target.Transform.name}");
                    }
                }
                continue; // у damageable-коллайдера поверхность не проверяем
            }

            // --- Поверхности уровня (HittableSurface): тот же rule-based проход ---
            // Трубы, столы, ящики и пр. — один взмах = один удар по объекту.
            var surface = col.GetComponentInParent<HittableSurface>();
            if (surface == null) continue;
            if (surface.transform.IsChildOf(playerRoot)) continue;
            if (_swingHitSurfaces.Contains(surface)) continue;

            // Контрольная точка и маркер — от ПРИЦЕЛА (как у NPC-хитбоксов):
            // ближайшая точка коллайдера к AimPoint. Поверхность в зоне замаха
            // получает удар, а метка ложится туда, куда смотрел игрок.
            Vector3 surfPoint = col.ClosestPoint(aimPoint);
            Vector3 toSurf = surfPoint - pos;
            toSurf.y = 0f;
            float surfDist = toSurf.magnitude;
            if (surfDist < 0.001f || surfDist > maxDist) continue;
            if (_swingArcDeg < 359f && Vector3.Angle(aimDir, toSurf / surfDist) > halfArc) continue;

            _swingHitSurfaces.Add(surface);
            AudioService?.PlayAt(surface.ResolveCueId(), surfPoint);
            CombatDebugMarkers.AddHit(surfPoint, new Color(0.6f, 0.6f, 0.6f),
                $"SURFACE {surface.name}");
        }
    }

    /// <summary>
    /// Выбор хитбокса цели: прицеленный NpcHitbox этой цели > торс > первый.
    /// Неточный прицел (AimedHitbox == null или чужой) → торс, как в ТЗ:
    /// в спешке игрок бьёт по центруmass, а не по конечностям.
    /// </summary>
    private static NpcHitbox ResolveHitbox(IDamageable target, NpcHitbox aimed, Vector3 aimPoint)
    {
        if (aimed != null && IsHitboxOf(aimed, target))
            return aimed;

        var boxes = target.Transform.GetComponentsInChildren<NpcHitbox>();
        if (boxes.Length == 0) return null;
        foreach (var b in boxes)
            if (b.HitboxType == HitboxType.Torso)
                return b;
        return boxes[0];
    }

    private static bool IsHitboxOf(NpcHitbox hitbox, IDamageable target)
    {
        Transform ht = hitbox.transform;
        Transform tt = target.Transform;
        return ht == tt || ht.IsChildOf(tt) || tt.IsChildOf(ht);
    }

    /// <summary>Штраф за мультихит — та же формула, что в WeaponDamageSource.</summary>
    private float GetMeleeFalloff(int hitIndex)
    {
        if (hitIndex <= 1) return 1f;
        var stats = CharacterStatsCalculator?.CurrentStats;
        if (stats == null || stats.HasCapability(ModifierTarget.Capability_MultyTargetDamage)) return 1f;
        return Mathf.Pow(Mathf.Clamp(stats.MultiTargetDamageFalloff, 0f, 1f), hitIndex - 1);
    }

    /// <summary>
    /// Возвращает и сбрасывает накопленный riposte-бонус (навык Nemesis).
    /// Идеальный блок приоритетнее парирования.
    /// </summary>
    private float ConsumeRiposteMultiplier()
    {
        var stats = CharacterStatsCalculator?.CurrentStats;
        float mult = 1f;

        // Величины берутся из статов (ModifierTarget.RiposteDamageAfter*) —
        // навык Nemesis и снаряжение могут их менять
        if (_perfectBlockRipostePending
            && stats != null && stats.HasCapability(ModifierTarget.Capability_PerfectBlockDamageUp))
            mult += stats.RiposteDamageAfterPerfectBlock;
        else if (_parryRipostePending
            && stats != null && stats.HasCapability(ModifierTarget.Capability_ParryDamageUp))
            mult += stats.RiposteDamageAfterParry;

        _parryRipostePending = false;
        _perfectBlockRipostePending = false;
        return mult;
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
