using System;
using System.Collections.Generic;

/// <summary>
/// Сервис архетипов: реестр, назначение и генерация персонажа.
/// </summary>
public interface IArchetypeService
{
    /// <summary>Текущий архетип персонажа.</summary>
    ArchetypeData Current { get; }

    /// <summary>Все зарегистрированные архетипы.</summary>
    IReadOnlyList<ArchetypeData> All { get; }

    /// <summary>Назначить архетип по данным.</summary>
    void SetArchetype(ArchetypeData data);

    /// <summary>Назначить архетип по id. Возвращает false, если не найден.</summary>
    bool SetArchetype(string archetypeId);

    /// <summary>Найти архетип по id.</summary>
    ArchetypeData GetArchetype(string archetypeId);

    /// <summary>Сгенерировать нового персонажа со случайным архетипом
    /// (полный сброс: уровень, навыки, трейтсы, инвентарь, экипировка).</summary>
    void GenerateNewCharacter();

    /// <summary>Сгенерировать персонажа с конкретным архетипом (полный сброс).</summary>
    void GenerateNewCharacter(string archetypeId);

    event Action<ArchetypeData> OnArchetypeChanged;
}
