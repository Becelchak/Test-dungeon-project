using EventBusSystem;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Сервис архетипов персонажа.
///
/// Ответственность:
///  - реестр архетипов (ArchetypeDatabase);
///  - назначение архетипа профилю;
///  - генерация нового персонажа при смерти (полный сброс прогрессии)
///    с роллом архетипа, характеристик и стартовой особенности.
///
/// Смерть -> PlayerDiedEvent -> флаг _pendingRegeneration.
/// При загрузке следующей сцены (возврат в лагерь) генерируется
/// новый персонаж.
/// </summary>
public class ArchetypeService : BaseService, IArchetypeService, IPlayerDiedEventSubscriber
{
    [Header("Данные")]
    [SerializeField] private ArchetypeDatabase database;
    [SerializeField] private TraitDatabase traitDatabase;
    [SerializeField] private ProgressionCurveData progressionCurve;

    private IPlayerProfileService _profileService;
    private IProgressionService _progressionService;
    private IEquipmentService _equipmentService;
    private IModifierService _modifierService;
    private ITriggerService _triggerService;
    private IPlayerCombatService _combatService;

    private ArchetypeData _current;
    private bool _pendingRegeneration;

    public ArchetypeData Current => _current;
    public IReadOnlyList<ArchetypeData> All => database != null ? database.All : new List<ArchetypeData>();

    public event Action<ArchetypeData> OnArchetypeChanged;

    protected override Type GetServiceType() => typeof(IArchetypeService);

    private void Start()
    {
        _profileService = ServiceLocator.Instance.GetService<IPlayerProfileService>();
        _progressionService = ServiceLocator.Instance.GetService<IProgressionService>();
        _equipmentService = ServiceLocator.Instance.GetService<IEquipmentService>();
        _modifierService = ServiceLocator.Instance.GetService<IModifierService>();
        _triggerService = ServiceLocator.Instance.GetService<ITriggerService>();
        _combatService = ServiceLocator.Instance.GetService<IPlayerCombatService>();

        EventBus.Subscribe(this);
        SceneManager.sceneLoaded += OnSceneLoaded;

        ResolveCurrentFromProfile();
    }

    private void OnDestroy()
    {
        EventBus.Unsubscribe(this);
        SceneManager.sceneLoaded -= OnSceneLoaded;
        base.OnDestroy();
    }

    // ===== Назначение архетипа =====

    public void SetArchetype(ArchetypeData data)
    {
        if (data == null) return;
        ApplyArchetype(data);
    }

    public bool SetArchetype(string archetypeId)
    {
        var data = GetArchetype(archetypeId);
        if (data == null)
        {
            Debug.LogWarning($"[ArchetypeService] Архетип '{archetypeId}' не найден");
            return false;
        }
        ApplyArchetype(data);
        return true;
    }

    public ArchetypeData GetArchetype(string archetypeId)
    {
        if (database != null)
        {
            var data = database.Get(archetypeId);
            if (data != null) return data;
        }
        // Fallback: загрузка по пути из Resources (архетип может быть не в базе)
        return Resources.Load<ArchetypeData>($"Data/ScriptableObjects/Progression/Archetypes/{archetypeId}");
    }

    private void ApplyArchetype(ArchetypeData data)
    {
        var profile = _profileService?.CurrentProfile;
        if (profile != null && profile.archetypeId != data.archetypeId)
        {
            profile.archetypeId = data.archetypeId;
            _profileService.SaveProfile(profile);
        }

        if (_current != data)
        {
            _current = data;
            OnArchetypeChanged?.Invoke(_current);
        }
        Debug.Log($"[ArchetypeService] Архетип установлен: {data.displayName} ({data.archetypeId})");
    }

    private void ResolveCurrentFromProfile()
    {
        var profile = _profileService?.CurrentProfile;
        if (profile == null) return;

        var data = GetArchetype(profile.archetypeId);
        if (data != null)
        {
            _current = data;
            Debug.Log($"[ArchetypeService] Текущий архетип из профиля: {data.displayName}");
        }
        else
        {
            Debug.LogWarning($"[ArchetypeService] Архетип '{profile.archetypeId}' не найден в базе");
        }
    }

    // ===== Генерация нового персонажа =====

    public void GenerateNewCharacter()
    {
        var archetypes = All;
        if (archetypes == null || archetypes.Count == 0)
        {
            Debug.LogError("[ArchetypeService] Нет доступных архетипов для генерации");
            return;
        }
        var pick = archetypes[UnityEngine.Random.Range(0, archetypes.Count)];
        GenerateNewCharacter(pick.archetypeId);
    }

    public void GenerateNewCharacter(string archetypeId)
    {
        var archetype = GetArchetype(archetypeId);
        if (archetype == null)
        {
            Debug.LogWarning($"[ArchetypeService] Архетип '{archetypeId}' не найден, генерация отменена");
            return;
        }

        // 1. Генерация профиля
        var profile = CharacterGenerator.Generate(archetype, traitDatabase, progressionCurve);
        string pendingTrait = profile.pendingTraitId;
        profile.pendingTraitId = null;

        // 2. Назначение профиля (сброс всех полей: уровень, xp, навыки, трейтсы, инвентарь)
        _profileService.CurrentProfile = profile;
        _profileService.SaveProfile(profile);

        // 3. Очистка производного состояния
        _equipmentService?.ClearAll();
        _modifierService?.ClearAll();
        _triggerService?.ClearAll();

        // 4. Применение стартовой особенности (добавляет эффекты через ProgressionService)
        if (!string.IsNullOrEmpty(pendingTrait) && _progressionService != null)
            _progressionService.AddTrait(pendingTrait);

        // 5. Воскрешение (новый персонаж жив)
        _combatService?.Revive();

        // 6. Архетип + событие
        ApplyArchetype(archetype);

        Debug.Log($"[ArchetypeService] Новый персонаж сгенерирован: {archetype.displayName}");
    }

    // ===== Смерть -> перегенерация =====

    public void OnPlayerDied(PlayerDiedEvent evt)
    {
        _pendingRegeneration = true;
        Debug.Log("[ArchetypeService] Игрок погиб — запланирована генерация нового персонажа при возврате в лагерь");
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!_pendingRegeneration) return;
        _pendingRegeneration = false;
        GenerateNewCharacter();
    }
}
