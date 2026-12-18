using UnityEngine;

/// <summary>
/// Приёмник урона игрока. Реализует IDamageable и перенаправляет урон
/// в PlayerCombatService, где учитываются блок, парирование и стамина.
/// Вешается на корневой объект игрока.
/// </summary>
public class PlayerDamageReceiver : MonoBehaviour, IDamageable
{
    private ITriggerService _triggerService;
    private IPlayerCombatService _combatService;
    public Transform Transform => transform;
    public bool IsAlive => _combatService == null || !_combatService.IsDead;

    public void Start()
    {
        _triggerService = ServiceLocator.Instance.GetService<ITriggerService>();
        _combatService = ServiceLocator.Instance.GetService<IPlayerCombatService>();
    }

    public void ApplyDamage(DamageInfo damageInfo)
    {
        if (damageInfo.FinalDamage <= 0) return;

        // Навык Stronghold: урон по конечностям снижен на LimbDamageModifier
        var statsCalc = ServiceLocator.Instance.GetService<ICharacterStatsCalculator>();
        var stats = statsCalc?.CurrentStats;
        if (stats != null && stats.LimbDamageModifier != 0f
            && (damageInfo.HitboxType == HitboxType.Arms || damageInfo.HitboxType == HitboxType.Legs))
        {
            damageInfo.BaseDamage *= 1f + stats.LimbDamageModifier;
        }

        var combatService = ServiceLocator.Instance.GetService<IPlayerCombatService>();
        if (combatService != null)
        {
            var evt = new DamageTakenEvent { Amount = damageInfo.BaseDamage, Attacker = damageInfo.Attacker.gameObject, Type = damageInfo.DamageType };
            _triggerService.Dispatch(evt, gameObject);

            // Если есть триггер отмены урона и он сработал - отменить урон
            if (evt.Amount <= 0) return;
            combatService.ApplyDamage(damageInfo);
        }
        else
        {
            // Fallback: если боевой сервис по какой-то причине недоступен
            int finalDamage = Mathf.RoundToInt(damageInfo.FinalDamage);
            var profileService = ServiceLocator.Instance.GetService<IPlayerProfileService>();
            profileService?.ModifyHealth(-finalDamage);
            Debug.LogWarning($"[PlayerDamageReceiver] Боевой сервис не найден, урон {finalDamage} применён напрямую к здоровью.");
        }
    }
}
