using UnityEngine;

/// <summary>
/// Эффект особенности: бонусные очки навыков при получении.
/// Применяется через ProgressionService.GrantSkillPoints.
/// Снятие не отменяет уже выданные очки (они могли быть потрачены) —
/// при Remove выводится предупреждение.
/// </summary>
[CreateAssetMenu(menuName = "Progression/Effects/Bonus Skill Points")]
public class BonusSkillPointsEffect : SkillEffectData
{
    [Tooltip("Сколько очков навыков выдать")]
    public int bonusPoints = 1;

    public override void Apply(ICharacterStatsCalculator calc)
    {
        var progression = ServiceLocator.Instance.GetService<IProgressionService>();
        if (progression != null)
        {
            progression.GrantSkillPoints(bonusPoints);
            Debug.Log($"[BonusSkillPointsEffect] Выдано {bonusPoints} очков навыков ({name})");
        }
        else
        {
            Debug.LogWarning($"[BonusSkillPointsEffect] IProgressionService не найден, очки не выданы ({name})");
        }
    }

    public override void Remove(ICharacterStatsCalculator calc)
    {
        // Выданные очки не отзываем: они могли быть уже потрачены.
        Debug.LogWarning($"[BonusSkillPointsEffect] Снятие особенности '{name}': бонусные очки навыков не отзываются");
    }
}
