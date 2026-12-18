using EventBusSystem;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using UnityEngine;

public class PlayerProfileService : BaseService, IPlayerProfileService, IPerfectBlockEventSubscriber, IEquipmentRequestSubscriber, ISaveModule
{
    private const string PROFILE_KEY = "player_profile";
    private PlayerProfile _currentProfile;
    private IEquipmentService _equipmentService;
    private ICharacterStatsCalculator _characterStatsCalculator;

    public event Action<InventoryItem> OnItemAdded;
    public event Action<InventoryItem> OnItemRemoved;
    public event Action OnProfileChanged;

    private void Awake()
    {
        base.Awake();
        // Инициализация сервиса экипировки сразу при запуске
        _equipmentService = ServiceLocator.Instance.GetService<IEquipmentService>();
        if (_equipmentService == null)
        {
            Debug.LogWarning("[PlayerProfileService] IEquipmentService не найден при Awake. Будет инициализирован позже.");
        }
    }

    private void Start()
    {
        EventBus.Subscribe(this);
        _characterStatsCalculator = ServiceLocator.Instance.GetService<ICharacterStatsCalculator>();
        ServiceLocator.Instance.GetService<ISaveService>()?.RegisterModule(this);
        Debug.Log("[PlayerProfileService] Подписан на EventBus как IEquipmentRequestSubscriber");
    }

    public PlayerProfile CurrentProfile
    {
        get => _currentProfile ??= LoadProfile();
        set => _currentProfile = value;
    }

    private PlayerProfile LoadProfile()
    {
        PlayerProfile profile = null;

        // Инициализация сервиса экипировки до загрузки профиля
        if (_equipmentService == null)
        {
            _equipmentService = ServiceLocator.Instance.GetService<IEquipmentService>();
        }

        // Миграция со старого формата: профиль мог быть сохранён в PlayerPrefs.
        // При первом запуске с новой системой переносим его и очищаем ключ.
        if (PlayerPrefs.HasKey(PROFILE_KEY))
        {
            try
            {
                var json = PlayerPrefs.GetString(PROFILE_KEY);
                profile = JsonUtility.FromJson<PlayerProfile>(json);
                PlayerPrefs.DeleteKey(PROFILE_KEY);
                Debug.Log("Профиль игрока мигрирован из PlayerPrefs");
            }
            catch (Exception e)
            {
                Debug.LogError($"Ошибка миграции профиля из PlayerPrefs: {e.Message}");
            }
        }

        profile ??= CreateDefaultProfile();
        profile.LoadAvatar();
        EnsureStamina(profile);
        return profile;
    }

    /// <summary>
    /// Гарантирует, что у профиля есть поля стамины (для совместимости со старыми сохранениями).
    /// </summary>
    private void EnsureStamina(PlayerProfile profile)
    {
        if (profile.maxStamina <= 0)
            profile.maxStamina = 100;
        if (profile.stamina <= 0 || profile.stamina > profile.maxStamina)
            profile.stamina = profile.maxStamina;
    }

    public void ResetProfile()
    {
        PlayerPrefs.DeleteKey(PROFILE_KEY);
        _currentProfile = null;
        var _ = CurrentProfile;
        SaveService?.RequestSave();
        Debug.Log("Профиль игрока сброшен и создан заново");
    }

    // ===== ISaveModule (секция "profile") =====

    public string Key => "profile";

    public string CaptureStateJson()
    {
        // Newtonsoft.Json: корректно сериализует Dictionary (quests, attributes)
        // и DateTime (firstPlayDate), в отличие от JsonUtility.
        return JsonConvert.SerializeObject(CurrentProfile);
    }

    public void RestoreStateJson(string json)
    {
        if (string.IsNullOrEmpty(json)) return;

        try
        {
            var profile = JsonConvert.DeserializeObject<PlayerProfile>(json);
            if (profile == null) return;

            profile.LoadAvatar();
            EnsureStamina(profile);
            _currentProfile = profile;
            Debug.Log("Профиль игрока загружен из сохранения");
        }
        catch (Exception e)
        {
            Debug.LogError($"Ошибка загрузки профиля из сохранения: {e.Message}");
        }
    }

    private PlayerProfile CreateDefaultProfile()
    {
        var profile = new PlayerProfile();

        profile.stats = new PlayerStats { firstPlayDate = DateTime.Now };

        // Инициализация сервиса экипировки
        if (_equipmentService == null)
        {
            _equipmentService = ServiceLocator.Instance.GetService<IEquipmentService>();
        }

        // Рандомное определение параметров игрока
        CreateRandomParameters(profile);

        Debug.Log("Создан новый профиль игрока по умолчанию");
        return profile;
    }

    public void CreateRandomParameters(PlayerProfile profile)
    {
        profile.currentLevel = UnityEngine.Random.RandomRange(1, 40);
        profile.currentXP = 0;
        profile.unspentSkillPoints = 0;
        // Сначала максимумы, затем текущие значения — не выше максимума
        profile.maxHealth = UnityEngine.Random.RandomRange(10, 250);
        profile.health = UnityEngine.Random.RandomRange(1f, profile.maxHealth);
        profile.maxMana = UnityEngine.Random.RandomRange(10, 200);
        profile.mana = UnityEngine.Random.RandomRange(0f, profile.maxMana);
        profile.maxStamina = UnityEngine.Random.RandomRange(10, 200);
        profile.stamina = UnityEngine.Random.RandomRange(0f, profile.maxStamina);
        profile.strength = UnityEngine.Random.RandomRange(0, 20);
        profile.intelligence = UnityEngine.Random.RandomRange(0, 20);
        profile.agility = UnityEngine.Random.RandomRange(0, 20);

        profile.stats.goldCollected = UnityEngine.Random.RandomRange(0, 666);
        profile.stats.enemiesKilled = UnityEngine.Random.RandomRange(0, 50);
    }

    public void ModifyHealth(float delta)
    {
        var profile = CurrentProfile;
        var finalStats = _characterStatsCalculator.CurrentStats;
        if (finalStats == null)
        {
            profile.health = Mathf.Clamp(profile.health + delta, 0, profile.maxHealth);
        }
        else
        {
            profile.health = Mathf.Clamp(profile.health + delta, 0, finalStats.MaxHealth);
        }
        SaveProfile(profile);

        var maxHealth = finalStats?.MaxHealth ?? profile.maxHealth;
        EventBus.RaiseEvent<IHealthChangedEventSubscriber>(
            s => s.OnHealthChanged(new HealthChangedEvent(profile.health, maxHealth))
        );
    }

    public void ModifyStamina(float delta)
    {
        var profile = CurrentProfile;
        var finalStats = _characterStatsCalculator.CurrentStats;
        if (finalStats == null)
        {
            if (profile.stamina < profile.maxStamina && delta > 0) return;
            profile.stamina = Mathf.FloorToInt(Mathf.Clamp(profile.stamina + delta, 0, profile.maxStamina));
        }
        else
        {
            if (profile.stamina >= finalStats.MaxStamina && delta > 0) return;
            profile.stamina = Mathf.FloorToInt(Mathf.Clamp(profile.stamina + delta, 0, finalStats.MaxStamina));
        }
        SaveProfile(profile);

        var maxStamina = finalStats?.MaxStamina ?? profile.maxStamina;
        EventBus.RaiseEvent<IStaminaChangedEventSubscriber>(
            s => s.OnStaminaChanged(new StaminaChangedEvent(profile.stamina, maxStamina))
        );
    }
    public void ModifyMana(float delta)
    {
        var profile = CurrentProfile;
        var finalStats = _characterStatsCalculator.CurrentStats;
        profile.mana = Mathf.Clamp(profile.mana + delta, 0, finalStats.MaxMana);
        SaveProfile(profile);

        EventBus.RaiseEvent<IManaChangedEventSubscriber>(
            s => s.OnManaChanged(new ManaChangedEvent(profile.mana, finalStats.MaxMana))
        );
    }
    public void SetMaxStamina(float value)
    {
        var profile = CurrentProfile;
        profile.maxStamina = Mathf.FloorToInt(value);
        SaveProfile(profile);
    }

    private ISaveService _saveService;
    private ISaveService SaveService => _saveService ??= ServiceLocator.Instance.GetService<ISaveService>();

    public void SaveProfile(PlayerProfile profile)
    {
        try
        {
            _currentProfile = profile;
            SaveService?.RequestSave();
            OnProfileChanged?.Invoke();
        }
        catch (Exception e)
        {
            Debug.LogError($"Ошибка сохранения профиля: {e.Message}");
        }
    }

    public void UpdatePlayerStats(Action<PlayerStats> updateAction)
    {
        updateAction?.Invoke(CurrentProfile.stats);
        SaveProfile(CurrentProfile);
    }

    public void AddInventoryItem(InventoryItem item, bool isUnequipedItem = false)
    {
        if (string.IsNullOrWhiteSpace(item.itemId))
        {
            Debug.LogWarning($"[PlayerProfileService] Попытка добавить предмет без itemId ({item.itemName}). Предмет будет добавлен как отдельная запись, но это может привести к дублированию.");
            CurrentProfile.inventory.Add(item);
            OnItemAdded?.Invoke(item);
            SaveProfile(CurrentProfile);
            return;
        }

        var existingItem = CurrentProfile.inventory.Find(i => i.itemId == item.itemId);
        if (existingItem != null)
        {
            existingItem.quantity += item.quantity;
        }
        else
        {
            CurrentProfile.inventory.Add(item);
            OnItemAdded?.Invoke(item);
        }
        SaveProfile(CurrentProfile);
        if(!isUnequipedItem)
            EventBus.RaiseEvent<IInventoryChangedEventSubscriber>(
            s => s.OnInventoryChanged(new InventoryChangedEvent(InventoryChangedEvent.ChangeType.Added, item)));
        else
            EventBus.RaiseEvent<IInventoryChangedEventSubscriber>(
            s => s.OnInventoryChanged(new InventoryChangedEvent(InventoryChangedEvent.ChangeType.Unequiped, item)));
    }

    public void RemoveInventoryItem(InventoryItem item)
    {
        if (string.IsNullOrWhiteSpace(item.itemId))
        {
            Debug.LogWarning($"[PlayerProfileService] Предмета ({item.itemName}) нет в коллекции!");
            return;
        }
        var existingItem = CurrentProfile.inventory.Find(i => i.itemId == item.itemId);
        if (existingItem != null && existingItem.quantity > 1)
        {
            existingItem.quantity -= item.quantity;
        }
        else
        {
            var index = CurrentProfile.inventory.FindIndex(i => i.itemId == item.itemId);
            CurrentProfile.inventory.RemoveAt(index);
        }
        OnItemRemoved?.Invoke(item);
        SaveProfile(CurrentProfile);
        EventBus.RaiseEvent<IInventoryChangedEventSubscriber>(
        s => s.OnInventoryChanged(new InventoryChangedEvent(InventoryChangedEvent.ChangeType.Removed, item)));
    }

    public void ClearPlayerInventory()
    {
        foreach (var item in CurrentProfile.inventory) 
        {
            OnItemRemoved?.Invoke(item);
            EventBus.RaiseEvent<IInventoryChangedEventSubscriber>(
            s => s.OnInventoryChanged(new InventoryChangedEvent(InventoryChangedEvent.ChangeType.Removed, item)));
        }
        CurrentProfile.inventory.Clear();
        SaveProfile(CurrentProfile);
    }

    public void UpdateQuestProgress(string questId, QuestProgress progress)
    {
        if (CurrentProfile.quests.ContainsKey(questId))
        {
            CurrentProfile.quests[questId] = progress;
        }
        else
        {
            CurrentProfile.quests.Add(questId, progress);
        }
        SaveProfile(CurrentProfile);
    }
    public void OnPerfectBlock(PerfectBlockEvent evt)
    {
        // Идеальный блок восстанавливает стамину.
        // Величина — стат PerfectBlockStaminaRestore (ModifierTarget),
        // база 15, модифицируется навыками и снаряжением.
        var stats = _characterStatsCalculator?.CurrentStats;
        float restore = stats?.PerfectBlockStaminaRestore ?? 15f;
        if (restore > 0f)
            ModifyStamina(Mathf.RoundToInt(restore));
    }

    public void OnRequestEquipFromInventory(ItemData item, EquipmentSlotType targetSlot)
    {
        Debug.Log($"[ProfileService] Начало экипировки: {item.displayName} в слот {targetSlot}");

        // Проверка, точно ли сервис экипировки инициализирован
        if (_equipmentService == null)
        {
            _equipmentService = ServiceLocator.Instance.GetService<IEquipmentService>();
            if (_equipmentService == null)
            {
                Debug.LogError("[ProfileService] IEquipmentService не найден в ServiceLocator!");
                return;
            }
        }

        var itemInventory = new InventoryItem
        {
            itemId = item.itemId,
            itemName = item.name,
            quantity = 1,
            description = item.description,
            type = item.itemType
        };

        bool equipResult = _equipmentService.Equip(item, targetSlot);
        if (equipResult)
        {
            RemoveInventoryItem(itemInventory);
        }

        Debug.Log($"[ProfileService] Экипировка завершена. Результат: {equipResult}. Предмет {item.itemId} в слот {targetSlot}");
    }

    public void OnRequestUnequipToInventory(InventoryItem item, EquipmentSlotType slotType)
    {
        Debug.Log($"[ProfileService] Начало снятия: {item.itemName} из слота {slotType}");

        // Проверка, точно ли сервис экипировки инициализирован
        if (_equipmentService == null)
        {
            _equipmentService = ServiceLocator.Instance.GetService<IEquipmentService>();
            if (_equipmentService == null)
            {
                Debug.LogError("[ProfileService] IEquipmentService не найден в ServiceLocator!");
                return;
            }
        }

        bool unequipResult = _equipmentService.Unequip(slotType);

        if (unequipResult)
        {
            AddInventoryItem(item, true);
            Debug.Log($"[ProfileService] Снятие завершено. Предмет {item.itemName} возвращён в инвентарь");
        }
        else
        {
            Debug.LogWarning($"[ProfileService] Не удалось снять предмет из слота {slotType}");
        }
    }

    private void OnDestroy()
    {
        EventBus.Unsubscribe(this);
    }

    protected override Type GetServiceType() => typeof(IPlayerProfileService);

}