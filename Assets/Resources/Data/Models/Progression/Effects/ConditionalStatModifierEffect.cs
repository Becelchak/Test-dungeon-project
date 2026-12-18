using UnityEngine;

/// <summary>
/// Условный модификатор стата: пока watchedStat ниже threshold (доля от максимума),
/// к target применяется модификатор. При выходе из условия модификатор снимается.
/// Пример: «Вихрь» — AttackSpeed ×1.15 пока стамина < 30%.
/// </summary>
[CreateAssetMenu(menuName = "Progression/Effects/Conditional Stat Modifier")]
public class ConditionalStatModifierEffect : SkillEffectData
{
    [Header("Condition — стат должен быть НИЖЕ threshold (0..1 от максимума)")]
    public ModifierTarget watchedStat = ModifierTarget.CurrentStamina;
    [Range(0f, 1f)] public float threshold = 0.3f;

    [Header("Modifier — применяется пока условие выполнено")]
    public ModifierTarget target;
    public ModifierOp op = ModifierOp.Multiply;
    public float value = 1f;

    private IModifierService _modifierService;
    private IPlayerProfileService _profileService;
    private bool _applied;
    private bool _subscribed;

    public override void Apply(ICharacterStatsCalculator c)
    {
        _modifierService = ServiceLocator.Instance.GetService<IModifierService>();
        _profileService = ServiceLocator.Instance.GetService<IPlayerProfileService>();

        if (_profileService != null && !_subscribed)
        {
            _profileService.OnProfileChanged += Evaluate;
            _subscribed = true;
        }

        Evaluate();
    }

    public override void Remove(ICharacterStatsCalculator c)
    {
        if (_profileService != null && _subscribed)
        {
            _profileService.OnProfileChanged -= Evaluate;
            _subscribed = false;
        }

        if (_applied && _modifierService != null)
        {
            _modifierService.RemoveModifier(name);
            _applied = false;
        }
    }

    private void Evaluate()
    {
        if (_modifierService == null) return;

        bool conditionMet = IsBelowThreshold();

        if (conditionMet && !_applied)
        {
            _modifierService.AddModifier(new StatModifier
            {
                SourceId = name,
                Target = target,
                Op = op,
                Value = value
            });
            _applied = true;
        }
        else if (!conditionMet && _applied)
        {
            _modifierService.RemoveModifier(name);
            _applied = false;
        }
    }

    private bool IsBelowThreshold()
    {
        var profile = _profileService?.CurrentProfile;
        if (profile == null) return false;

        return watchedStat switch
        {
            ModifierTarget.CurrentHealth => profile.maxHealth > 0 && (float)profile.health / profile.maxHealth < threshold,
            ModifierTarget.CurrentMana => profile.maxMana > 0 && (float)profile.mana / profile.maxMana < threshold,
            ModifierTarget.CurrentStamina => profile.maxStamina > 0 && (float)profile.stamina / profile.maxStamina < threshold,
            _ => false
        };
    }
}
