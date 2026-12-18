using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class EquipmentService : BaseService, IEquipmentService, ISaveModule
{
    [Header("Слоты экипировки")]
    [Tooltip("Список слотов. Если пуст, будет создана стандартная раскладка.")]
    [SerializeField] private List<EquipmentSlot> _slots = new List<EquipmentSlot>();
    [Tooltip("Индекс активного оружейного слота (0..2)")]
    [SerializeField] private int _activeWeaponSlotIndex = 0;
    private int _previousWeaponSlotIndex = 0;

    [Header("Боевая стойка")]
    [SerializeField] private int _activeStanceIndex = 0;
    private WeaponData _stanceWeapon; // оружие, для которого выбран индекс стойки
    private bool IsDead;
    [Header("Тестирование")]
    [SerializeField] private bool isDebuggeMode;
    private WeaponData _unarmedWeapon;

    public IReadOnlyList<EquipmentSlot> Slots => _slots;
    public int ActiveWeaponSlotIndex => _activeWeaponSlotIndex;

    public WeaponData CurrentWeapon
    {
        get
        {
            var activeSlot = GetSlot(EquipmentSlotType.Weapon1 + _activeWeaponSlotIndex);
            if (activeSlot != null && activeSlot.IsOccupied)
                return activeSlot.Item as WeaponData;

            // Если слот пуст, возвращаем кулаки
            return _unarmedWeapon;
        }
    }

    public WeaponData CurrentShield
    {
        get
        {
            foreach (var slot in _slots)
            {
                if (slot.slotType < EquipmentSlotType.Weapon1 || slot.slotType > EquipmentSlotType.Weapon3)
                    continue;

                if (slot.Item is WeaponData weapon && weapon.handling == WeaponHandling.OffHand)
                    return weapon;
            }
            return null;
        }
    }

    /// <summary>
    /// Активная стойка текущего оружия. null — у оружия нет стоек
    /// или оружие сменилось (индекс сбрасывается на 0).
    /// </summary>
    public WeaponStance ActiveStance
    {
        get
        {
            var weapon = CurrentWeapon;
            if (weapon == null || weapon.stances == null || weapon.stances.Count == 0)
                return null;
            if (_stanceWeapon != weapon)
                return weapon.GetStance(0); // оружие сменилось — базовая стойка
            return weapon.GetStance(_activeStanceIndex) ?? weapon.GetStance(0);
        }
    }

    public event Action<EquipmentSlotType, ItemData> OnEquipmentChanged;
    public event Action<WeaponData> OnWeaponChanged;
    public event Action<WeaponData> OnShieldChanged;
    public event Action OnCombatStyleChanged;
    private ICharacterStatsCalculator _characterStatsCalculator;
    private ICharacterStatsCalculator CharacterStatsCalculator => _characterStatsCalculator ??= ServiceLocator.Instance.GetService<ICharacterStatsCalculator>();
    private ISaveService _saveService;
    private ISaveService SaveService => _saveService ??= ServiceLocator.Instance.GetService<ISaveService>();

    protected override Type GetServiceType() => typeof(IEquipmentService);

    private void Awake()
    {
        base.Awake();
        InitializeSlots();

        // Загрузка кулаков, как виртуального и постоянного оружия
        _unarmedWeapon = Resources.Load<WeaponData>("Data/ScriptableObjects/Weapons/Unarmed");
        if (_unarmedWeapon == null)
        {
            Debug.LogWarning("[EquipmentService] Кулаки (Unarmed) не найдены!");
        }

        // Заглушка для теста смены оружия
        //var anotherWeapon = Resources.Load<WeaponData>("Data/ScriptableObjects/Weapons/Claymor");
        //if (anotherWeapon != null)
        //    Equip(anotherWeapon, EquipmentSlotType.Weapon2);
        //anotherWeapon = Resources.Load<WeaponData>("Data/ScriptableObjects/Weapons/Boardsword");
        //if (anotherWeapon != null)
        //    Equip(anotherWeapon, EquipmentSlotType.Weapon3);
    }

    private void Start()
    {
        var input = ServiceLocator.Instance.GetService<IInputService>();
        _characterStatsCalculator = ServiceLocator.Instance.GetService<ICharacterStatsCalculator>();
        ServiceLocator.Instance.GetService<ISaveService>()?.RegisterModule(this);
        if (input != null)
        {
            input.OnSwitchWeaponSlot += HandleSwitchWeaponSlot;
            input.OnChangeCombatStyle += HandleChangeCombatStyle;
        }
    }

    private void OnDestroy()
    {
        if (ServiceLocator.Instance != null)
        {
            var input = ServiceLocator.Instance.GetService<IInputService>();
            if (input != null)
            {
                input.OnSwitchWeaponSlot -= HandleSwitchWeaponSlot;
                input.OnChangeCombatStyle -= HandleChangeCombatStyle;
            }
        }
        base.OnDestroy();
    }

    private void HandleSwitchWeaponSlot(int slotIndex)
    {
        if(IsDead) return;
        SetActiveWeaponSlot(slotIndex);
    }

    private void HandleChangeCombatStyle()
    {
        CycleCombatStyle();
    }

    /// <summary>
    /// Переключает боевую стойку текущего оружия по кругу.
    /// Требует навык CombatStyle (Capability_CombatStyleChange) и ≥2 стоек у оружия.
    /// </summary>
    public void CycleCombatStyle()
    {
        if (IsDead) return;

        var weapon = CurrentWeapon;
        if (weapon == null || weapon.stances == null || weapon.stances.Count < 2)
            return;

        if (CharacterStatsCalculator?.CurrentStats == null
            || !CharacterStatsCalculator.CurrentStats.HasCapability(ModifierTarget.Capability_CombatStyleChange))
        {
            Debug.Log("[EquipmentService] Вы не умеете менять боевую стойку (нужен навык CombatStyle).");
            return;
        }

        _stanceWeapon = weapon;
        _activeStanceIndex = (_activeStanceIndex + 1) % weapon.stances.Count;
        OnCombatStyleChanged?.Invoke();
        Debug.Log($"[EquipmentService] Стойка оружия: {weapon.stances[_activeStanceIndex].stanceName} ({_activeStanceIndex + 1}/{weapon.stances.Count})");
    }

    private void InitializeSlots()
    {
        if (_slots != null && _slots.Count > 0)
            return;

        _slots = new List<EquipmentSlot>
        {
            new EquipmentSlot(EquipmentSlotType.Weapon1, ItemType.Weapon),
            new EquipmentSlot(EquipmentSlotType.Weapon2, ItemType.Weapon),
            new EquipmentSlot(EquipmentSlotType.Weapon3, ItemType.Weapon),
            new EquipmentSlot(EquipmentSlotType.Trinket1, ItemType.Trinket, true),
            new EquipmentSlot(EquipmentSlotType.Trinket2, ItemType.Trinket, true),
            new EquipmentSlot(EquipmentSlotType.Trinket3, ItemType.Trinket, false),
            new EquipmentSlot(EquipmentSlotType.Head, ItemType.Armor),
            new EquipmentSlot(EquipmentSlotType.Body, ItemType.Armor),
            new EquipmentSlot(EquipmentSlotType.Legs, ItemType.Armor),
        };
    }

    public bool Equip(ItemData item, EquipmentSlotType slotType)
    {
        if (item == null)
            return false;

        // Запрещаем экипировать кулаки - они всегда доступны виртуально
        if (item.itemId == "Unarmed" || item.name == "Unarmed")
        {
            Debug.LogWarning("[EquipmentService] Кулаки нельзя экипировать - они всегда доступны.");
            return false;
        }

        var slot = _slots.FirstOrDefault(s => s.slotType == slotType);
        if (slot == null)
        {
            Debug.LogWarning($"[EquipmentService] Слот {slotType} не найден.");
            return false;
        }

        if (item is WeaponData weaponData)
        {
            switch (weaponData.handling)
            {
                case WeaponHandling.OffHand:
                    if (slotType < EquipmentSlotType.Weapon1 || slotType > EquipmentSlotType.Weapon3)
                    {
                        Debug.LogWarning($"[EquipmentService] Щит {item.displayName} можно экипировать только в оружейный слот.");
                        return false;
                    }
                    break;
                case WeaponHandling.BothHands:
                    if(!CharacterStatsCalculator.CurrentStats.HasCapability(ModifierTarget.Capability_TwoHandWeapon))
                    {
                        Debug.LogWarning($"{item.displayName} - двуручное оружие. Вы не умеете его носить!");
                        return false;
                    }
                    break;
            }
        }

        var previousWeapon = CurrentWeapon;
        var previousShield = CurrentShield;

        if (!slot.Equip(item))
        {
            Debug.LogWarning($"[EquipmentService] Невозможно экипировать {item.displayName} в слот {slotType}.");
            return false;
        }

        if (isDebuggeMode)
            Debug.Log($"[EquipmentService] Экипировано {item.displayName} в слот {slotType}.");

        OnEquipmentChanged?.Invoke(slotType, item);

        var newWeapon = CurrentWeapon;
        if (newWeapon != previousWeapon)
            OnWeaponChanged?.Invoke(newWeapon);

        var newShield = CurrentShield;
        if (newShield != previousShield)
            OnShieldChanged?.Invoke(newShield);

        SaveService?.RequestSave();
        return true;
    }

    public bool Unequip(EquipmentSlotType slotType)
    {
        var slot = _slots.FirstOrDefault(s => s.slotType == slotType);
        if (slot == null || !slot.IsOccupied)
            return false;

        var previousWeapon = CurrentWeapon;
        var previousShield = CurrentShield;
        var removedItem = slot.Unequip();

        if (isDebuggeMode)
            Debug.Log($"[EquipmentService] Снято {removedItem.displayName} из слота {slotType}.");

        OnEquipmentChanged?.Invoke(slotType, null);

        var newWeapon = CurrentWeapon;
        if (newWeapon != previousWeapon)
            OnWeaponChanged?.Invoke(newWeapon);

        var newShield = CurrentShield;
        if (newShield != previousShield)
            OnShieldChanged?.Invoke(newShield);

        SaveService?.RequestSave();
        return true;
    }

    public void SetActiveWeaponSlot(int index)
    {
        if (index < 0 || index > 2)
        {
            Debug.LogWarning($"[EquipmentService] Неверный индекс оружейного слота: {index}. Допустимые значения: 0..2.");
            return;
        }

        var selectedItem = GetItemInSlot(EquipmentSlotType.Weapon1 + index);
        if (selectedItem is WeaponData selectedWeapon && selectedWeapon.handling == WeaponHandling.OffHand)
        {
            if (isDebuggeMode)
                Debug.Log("[EquipmentService] Слот со щитом нельзя сделать активным оружием.");
            return;
        }

        if (_activeWeaponSlotIndex == index)
            return;

        _previousWeaponSlotIndex = _activeWeaponSlotIndex;
        _activeWeaponSlotIndex = index;
        OnEquipmentChanged?.Invoke(EquipmentSlotType.Weapon1 + index, selectedItem);
        OnWeaponChanged?.Invoke(CurrentWeapon);
        OnShieldChanged?.Invoke(CurrentShield);
        SaveService?.RequestSave();
    }

    /// <summary>
    /// Снимает все предметы из всех слотов. Используется при смене персонажа.
    /// </summary>
    public void ClearAll()
    {
        foreach (var slot in _slots)
        {
            if (!slot.IsOccupied) continue;
            slot.Unequip();
            OnEquipmentChanged?.Invoke(slot.slotType, null);
        }

        _activeWeaponSlotIndex = 0;
        _previousWeaponSlotIndex = 0;
        SaveService?.RequestSave();
        Debug.Log("[EquipmentService] Вся экипировка очищена");
    }

    public ItemData GetItemInSlot(EquipmentSlotType slotType)
    {
        return GetSlot(slotType)?.Item;
    }

    /// <summary>
    /// Сериализует текущую экипировку в JSON.
    /// </summary>
    public string SaveToJson()
    {
        var saveData = new EquipmentSaveData
        {
            activeWeaponSlotIndex = _activeWeaponSlotIndex,
            previousWeaponSlotIndex = _previousWeaponSlotIndex,
            activeStanceIndex = _stanceWeapon == CurrentWeapon ? _activeStanceIndex : 0,
            slots = _slots.Select(s => new SlotSaveData
            {
                slotType = s.slotType,
                itemId = s.Item != null ? s.Item.itemId : string.Empty,
                isUnlocked = s.isUnlocked
            }).ToList()
        };

        return JsonUtility.ToJson(saveData, true);
    }

    /// <summary>
    /// Восстанавливает экипировку из JSON. Предметы ищутся по itemId среди всех ItemData в Resources.
    /// </summary>
    public void LoadFromJson(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            Debug.LogWarning("[EquipmentService] Пустая строка JSON, загрузка экипировки отменена.");
            return;
        }

        var saveData = JsonUtility.FromJson<EquipmentSaveData>(json);
        if (saveData == null)
        {
            Debug.LogWarning("[EquipmentService] Не удалось распарсить JSON экипировки.");
            return;
        }

        var allItems = Resources.LoadAll<ItemData>("");
        var itemById = allItems.ToDictionary(i => i.itemId, i => i);

        var previousWeapon = CurrentWeapon;
        var previousShield = CurrentShield;

        foreach (var slotSave in saveData.slots)
        {
            var slot = GetSlot(slotSave.slotType);
            if (slot == null)
                continue;

            slot.isUnlocked = slotSave.isUnlocked;
            slot.Unequip();

            if (!string.IsNullOrEmpty(slotSave.itemId) && itemById.TryGetValue(slotSave.itemId, out var item))
            {
                slot.Equip(item);
            }
        }

        _activeWeaponSlotIndex = Mathf.Clamp(saveData.activeWeaponSlotIndex, 0, 2);
        _previousWeaponSlotIndex = Mathf.Clamp(saveData.previousWeaponSlotIndex, 0, 2);
        _activeStanceIndex = Mathf.Max(0, saveData.activeStanceIndex);
        _stanceWeapon = CurrentWeapon;

        foreach (var slot in _slots)
            OnEquipmentChanged?.Invoke(slot.slotType, slot.Item);

        var newWeapon = CurrentWeapon;
        if (newWeapon != previousWeapon)
            OnWeaponChanged?.Invoke(newWeapon);

        var newShield = CurrentShield;
        if (newShield != previousShield)
            OnShieldChanged?.Invoke(newShield);
    }

    private EquipmentSlot GetSlot(EquipmentSlotType slotType)
    {
        return _slots.FirstOrDefault(s => s.slotType == slotType);
    }

    // ===== ISaveModule (секция "equipment") =====

    public string Key => "equipment";

    public string CaptureStateJson() => SaveToJson();

    public void RestoreStateJson(string json)
    {
        if (!string.IsNullOrEmpty(json))
            LoadFromJson(json);
    }

    public void SetPlayerStatus(bool deadStatus)
    {
        IsDead = deadStatus;
    }
}
