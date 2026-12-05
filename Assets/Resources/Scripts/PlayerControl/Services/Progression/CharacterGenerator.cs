using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Генерация нового персонажа по архетипу: ролл характеристик
/// в диапазонах архетипа, базовые показатели класса, выбор особенности.
/// </summary>
public static class CharacterGenerator
{
    /// <summary>
    /// Создаёт свежий профиль персонажа для указанного архетипа.
    /// Не применяет эффекты особенности — это делает ProgressionService.AddTrait
    /// после назначения профиля.
    /// </summary>
    /// <param name="archetype">Архетип</param>
    /// <param name="traitDatabase">База особенностей для взвешенного выбора</param>
    /// <param name="progressionCurve">Кривая прогрессии (для XP стартового уровня)</param>
    public static PlayerProfile Generate(ArchetypeData archetype, TraitDatabase traitDatabase, ProgressionCurveData progressionCurve)
    {
        var profile = new PlayerProfile
        {
            playerId = "player",
            archetypeId = archetype != null ? archetype.archetypeId : "knight",
            stats = new PlayerStats { firstPlayDate = System.DateTime.Now },
            currentLevel = 1,
            currentXP = 0,
            unspentSkillPoints = 0,
            inventory = new List<InventoryItem>(),
            quests = new Dictionary<string, QuestProgress>(),
            specialMechanics = new List<MechanicState>(),
            activeTraitIds = new List<string>(),
            unlockedSkillIds = new List<string>()
        };

        if (archetype == null)
        {
            Debug.LogWarning("[CharacterGenerator] Архетип не назначен — сгенерирован профиль по умолчанию");
            return profile;
        }

        // === Ролевые характеристики (Прозрение/Стойкость/Разум/Эквилибристика) ===
        // «Прозрение» — это уровень персонажа (L в формулах контент-плана)
        profile.currentLevel = RollInclusive(archetype.insightRange, 1);
        profile.strength = RollInclusive(archetype.strengthRange, 1);
        profile.intelligence = RollInclusive(archetype.intelligenceRange, 1);
        profile.agility = RollInclusive(archetype.agilityRange, 1);

        // XP для стартового уровня (как в ResetToLevel: XP = порог текущего уровня)
        if (progressionCurve != null && profile.currentLevel > 1)
        {
            int xpForLevel = progressionCurve.GetXPForLevel(profile.currentLevel);
            if (xpForLevel >= 0)
                profile.currentXP = xpForLevel;
        }
        if (progressionCurve != null)
            profile.unspentSkillPoints = Mathf.Max(0, (profile.currentLevel - 1) * progressionCurve.skillPointsPerLevel);

        // === Базовые показатели класса ===
        var cls = archetype.classData;
        if (cls != null)
        {
            profile.maxHealth = cls.ClassBaseHP;
            // Excel: ClassBaseMana + 15 * ln(Int+1) * 2
            profile.maxMana = cls.ClassBaseMana + Mathf.RoundToInt(30f * Mathf.Log(profile.intelligence + 1));
            profile.maxStamina = cls.ClassBaseStamina;
            if (cls.baseJumpHeight > 0f)
                profile.jumpForce = cls.baseJumpHeight;
        }

        // Текущие значения = максимум
        profile.health = profile.maxHealth;
        profile.mana = profile.maxMana;
        profile.stamina = profile.maxStamina;

        // Стартовая особенность: ровно одна, взвешенный рандом
        // среди подходящих архетипу (allowedArchetypes пуст = для всех)
        string traitId = PickRandomTrait(traitDatabase, archetype.archetypeId);
        profile.pendingTraitId = traitId;

        Debug.Log($"[CharacterGenerator] Персонаж создан: {archetype.displayName} ({archetype.archetypeId}), " +
                  $"уровень {profile.currentLevel}, STR={profile.strength} INT={profile.intelligence} AGI={profile.agility}, " +
                  $"особенность: {traitId ?? "нет"}");
        return profile;
    }

    /// <summary>
    /// Взвешенный выбор особенности, доступной архетипу.
    /// Пустой allowedArchetypes = доступна всем типажам.
    /// </summary>
    public static string PickRandomTrait(TraitDatabase traitDatabase, string archetypeId)
    {
        if (traitDatabase == null) return null;

        var candidates = new List<TraitData>();
        var weights = new List<float>();
        float totalWeight = 0f;

        foreach (var trait in traitDatabase.Database.Values)
        {
            if (trait == null) continue;
            if (trait.allowedArchetypes != null && trait.allowedArchetypes.Count > 0
                && !trait.allowedArchetypes.Contains(archetypeId))
                continue;

            float w = Mathf.Max(0.01f, trait.weight);
            candidates.Add(trait);
            weights.Add(w);
            totalWeight += w;
        }

        if (candidates.Count == 0) return null;

        float roll = Random.value * totalWeight;
        for (int i = 0; i < candidates.Count; i++)
        {
            roll -= weights[i];
            if (roll <= 0f) return candidates[i].traitId;
        }
        return candidates[candidates.Count - 1].traitId;
    }

    private static int RollInclusive(MinMaxInt range, int fallback)
    {
        if (range.max <= 0) return fallback;
        int min = Mathf.Min(range.min, range.max);
        int max = Mathf.Max(range.min, range.max);
        return Random.Range(min, max + 1);
    }
}
