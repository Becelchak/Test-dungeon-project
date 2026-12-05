using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Эффект особенности «Надломленный»: случайный джиттер ±jitter
/// к каждой из ролевых характеристик (сила/разум/эквилибристика)
/// плюс процентное снижение стоимости ресурсов.
/// </summary>
[CreateAssetMenu(menuName = "Progression/Effects/Random Stat Jitter")]
public class RandomStatJitterEffect : SkillEffectData
{
    [Tooltip("Максимальный модуль отклонения характеристики")]
    public int jitter = 3;

    [Tooltip("Снижение стоимости ресурсов, % (отрицательное значение)")]
    public float resourceCostPercent = -5f;

    private static readonly ModifierTarget[] RoleStats =
    {
        ModifierTarget.Strength,
        ModifierTarget.Intelligence,
        ModifierTarget.Agility
    };

    private IModifierService _modifierService;

    public override void Apply(ICharacterStatsCalculator calc)
    {
        _modifierService ??= ServiceLocator.Instance.GetService<IModifierService>();
        if (_modifierService == null) return;

        foreach (var target in RoleStats)
        {
            int delta = Random.Range(-jitter, jitter + 1);
            if (delta == 0) continue;
            _modifierService.AddModifier(new StatModifier
            {
                SourceId = name,
                Target = target,
                Op = ModifierOp.Add,
                Value = delta
            });
        }

        if (resourceCostPercent != 0f)
        {
            // Стоимость всех ресурсов: мана, здоровье, стамина
            foreach (var costTarget in new[]
            {
                ModifierTarget.ManaCostPercent,
                ModifierTarget.HealthCostPercent,
                ModifierTarget.StaminaCostPercent
            })
            {
                _modifierService.AddModifier(new StatModifier
                {
                    SourceId = name,
                    Target = costTarget,
                    Op = ModifierOp.Percent,
                    Value = resourceCostPercent
                });
            }
        }
    }

    public override void Remove(ICharacterStatsCalculator calc)
    {
        _modifierService?.RemoveModifier(name);
    }
}
