using System;
using System.Collections.Generic;

public interface IEquipmentService
{
    /// <summary>
    /// Все слоты экипировки персонажа.
    /// </summary>
    IReadOnlyList<EquipmentSlot> Slots { get; }

    /// <summary>
    /// Индекс активного оружейного слота (0..2).
    /// </summary>
    int ActiveWeaponSlotIndex { get; }

    /// <summary>
    /// Текущее активное оружие из выбранного оружейного слота.
    /// </summary>
    WeaponData CurrentWeapon { get; }

    /// <summary>
    /// Текущий экипированный щит (OffHand) из любого оружейного слота.
    /// </summary>
    WeaponData CurrentShield { get; }

    /// <summary>
    /// Активная боевая стойка текущего оружия (null — у оружия нет стоек).
    /// </summary>
    WeaponStance ActiveStance { get; }

    /// <summary>
    /// Вызывается при смене боевая стойки оружия.
    /// </summary>
    event Action OnCombatStyleChanged;

    /// <summary>
    /// Вызывается при изменении любого слота экипировки.
    /// </summary>
    event Action<EquipmentSlotType, ItemData> OnEquipmentChanged;

    /// <summary>
    /// Вызывается при смене активного оружия.
    /// </summary>
    event Action<WeaponData> OnWeaponChanged;

    /// <summary>
    /// Вызывается при смене/снятии щита.
    /// </summary>
    event Action<WeaponData> OnShieldChanged;

    /// <summary>
    /// Выбрать активный оружейный слот (0..2).
    /// </summary>
    void SetActiveWeaponSlot(int index);

    /// <summary>
    /// Переключить боевую стойку текущего оружия на следующую (по кругу).
    /// Требует навык CombatStyle и наличие стоек у оружия.
    /// </summary>
    void CycleCombatStyle();

    /// <summary>
    /// Экипировать предмет в указанный слот.
    /// </summary>
    bool Equip(ItemData item, EquipmentSlotType slotType);

    /// <summary>
    /// Снять предмет из указанного слота.
    /// </summary>
    bool Unequip(EquipmentSlotType slotType);

    /// <summary>
    /// Получить предмет в указанном слоте.
    /// </summary>
    ItemData GetItemInSlot(EquipmentSlotType slotType);

    /// <summary>
    /// Сериализовать текущую экипировку в JSON.
    /// </summary>
    string SaveToJson();

    /// <summary>
    /// Восстановить экипировку из JSON.
    /// </summary>
    void LoadFromJson(string json);

    /// <summary>
    /// Снять все предметы из всех слотов (смена персонажа).
    /// </summary>
    void ClearAll();

    /// <summary>
    /// Определяет статус игрока: живой или мертвый.
    /// </summary>
    /// <param name="deadStatus">Переменная статуса</param>
    void SetPlayerStatus(bool deadStatus);
}
